#if SMAPI_FOR_ANDROID || MAP_COMPILER
using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using xTile;
using xTile.Dimensions;
using xTile.Format;
using xTile.Layers;
using xTile.ObjectModel;
using xTile.Tiles;

namespace StardewModdingAPI.Mobile.Optimizer;

internal static partial class FastMapCache
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_tileSheets")]
    private static extern ref List<TileSheet> GetMapTileSheets(Map map);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_id")]
    private static extern ref string GetComponentId(Component component);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_propertyCollection")]
    private static extern ref PropertyCollection GetComponentProperties(Component component);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_layer")]
    private static extern ref Layer GetTileLayer(Tile tile);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_blendMode")]
    private static extern ref BlendMode GetStaticTileBlendMode(StaticTile tile);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_tileSheet")]
    private static extern ref TileSheet GetStaticTileSheet(StaticTile tile);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_tileIndex")]
    private static extern ref int GetStaticTileIndex(StaticTile tile);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_tileFrames")]
    private static extern ref StaticTile[] GetAnimatedTileFrames(AnimatedTile tile);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_frameInterval")]
    private static extern ref long GetAnimatedTileFrameInterval(AnimatedTile tile);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_animationInterval")]
    private static extern ref long GetAnimatedTileAnimationInterval(AnimatedTile tile);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_value")]
    private static extern ref object? GetPropertyValueObject(PropertyValue value);

    /// <summary>
    /// When enabled (after Harmony patches <see cref="Component.Properties"/> getter on Android), empty-property tiles
    /// keep <c>m_propertyCollection == null</c> until first accessed, saving ~90 MiB across 440 maps without breaking mods.
    /// </summary>
    internal static bool LazyTilePropertiesEnabled;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryGetNonEmptyProperties(Component? component, out PropertyCollection? props)
    {
        if (component == null)
        {
            props = null;
            return false;
        }
        props = GetComponentProperties(component);
        return props != null && props.Count > 0;
    }

#if SMAPI_FOR_ANDROID
    internal static void EnableLazyTileProperties(HarmonyLib.Harmony harmony)
    {
        if (LazyTilePropertiesEnabled)
            return;

        var getter = typeof(Component).GetProperty(nameof(Component.Properties))?.GetGetMethod();
        if (getter != null)
        {
            harmony.Patch(
                original: getter,
                prefix: new HarmonyLib.HarmonyMethod(typeof(FastMapCache), nameof(Prefix_Component_GetProperties))
            );
            LazyTilePropertiesEnabled = true;
        }
    }

    private static bool Prefix_Component_GetProperties(Component __instance, ref IPropertyCollection __result)
    {
        ref PropertyCollection props = ref GetComponentProperties(__instance);
        if (props == null)
            Interlocked.CompareExchange(ref props!, new PropertyCollection(), null);
        __result = props!;
        return false;
    }
#endif

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static StaticTile CreateStaticTileFast(Layer layer, TileSheet sheet, BlendMode blend, int tileIndex, PropertyCollection? props = null)
    {
        var tile = (StaticTile)RuntimeHelpers.GetUninitializedObject(typeof(StaticTile));
        GetComponentId(tile) = string.Empty;
        GetComponentProperties(tile) = props ?? (LazyTilePropertiesEnabled ? null! : new PropertyCollection());
        GetTileLayer(tile) = layer;
        GetStaticTileBlendMode(tile) = blend;
        GetStaticTileSheet(tile) = sheet;
        GetStaticTileIndex(tile) = tileIndex;
        return tile;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static AnimatedTile CreateAnimatedTileFast(Layer layer, StaticTile[] frames, long frameInterval, PropertyCollection? props = null)
    {
        if (frameInterval <= 0)
            throw new InvalidDataException("Frame interval must be strictly positive.");

        var tile = (AnimatedTile)RuntimeHelpers.GetUninitializedObject(typeof(AnimatedTile));
        GetComponentId(tile) = string.Empty;
        GetComponentProperties(tile) = props ?? (LazyTilePropertiesEnabled ? null! : new PropertyCollection());
        GetTileLayer(tile) = layer;
        GetAnimatedTileFrames(tile) = frames;
        GetAnimatedTileFrameInterval(tile) = frameInterval;
        GetAnimatedTileAnimationInterval(tile) = frameInterval * frames.Length;
        return tile;
    }

    private readonly struct AnimFrameArrayKey : IEquatable<AnimFrameArrayKey>
    {
        public readonly StaticTile[] Frames;
        public readonly int Length;
        public readonly int Hash;

        public AnimFrameArrayKey(StaticTile[] frames, int length)
        {
            this.Frames = frames;
            this.Length = length;
            unchecked
            {
                int h = 17;
                for (int i = 0; i < length; i++)
                    h = (h * 31) + RuntimeHelpers.GetHashCode(frames[i]);
                this.Hash = h;
            }
        }

        public bool Equals(AnimFrameArrayKey other)
        {
            if (this.Hash != other.Hash || this.Length != other.Length)
                return false;
            for (int i = 0; i < this.Length; i++)
            {
                if (!ReferenceEquals(this.Frames[i], other.Frames[i]))
                    return false;
            }
            return true;
        }

        public override bool Equals(object? obj) => obj is AnimFrameArrayKey other && this.Equals(other);
        public override int GetHashCode() => this.Hash;
    }

    internal static byte[] ReadStreamPooled(Stream input, out int length)
    {
        int capacity = 65536;
        if (input.CanSeek)
        {
            long remaining = input.Length - input.Position;
            if (remaining > 0 && remaining <= int.MaxValue)
                capacity = (int)remaining;
        }

        byte[] buffer = ArrayPool<byte>.Shared.Rent(capacity);
        length = 0;
        try
        {
            while (true)
            {
                if (length == buffer.Length)
                {
                    byte[] next = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                    Buffer.BlockCopy(buffer, 0, next, 0, length);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = next;
                }

                int read = input.Read(buffer, length, buffer.Length - length);
                if (read == 0)
                    return buffer;
                length += read;
            }
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);
            throw;
        }
    }

    internal const string AssetSuffix = ".v1.xmap";
    private const uint Magic = 0x50414D58; // "XMAP"
    private const ushort FormatVersion = 1;

    private const byte TileTagNullRun = 0;
    private const byte TileTagStaticSimple = 1;
    private const byte TileTagStaticFull = 2;
    private const byte TileTagAnimated = 3;

    private const byte PropTypeBool = 1;
    private const byte PropTypeInt = 2;
    private const byte PropTypeFloat = 3;
    private const byte PropTypeString = 4;

    private static void WriteMapAtomic(string cachePath, Map map)
    {
        var strings = new List<string>(64);
        var stringMap = new Dictionary<string, int>(64, StringComparer.Ordinal);

        int Intern(string? s)
        {
            if (s == null) return -1;
            if (!stringMap.TryGetValue(s, out int idx))
            {
                idx = strings.Count;
                strings.Add(s);
                stringMap[s] = idx;
            }
            return idx;
        }

        using var payloadMs = new MemoryStream(16384);
        using (var pw = new BinaryWriter(payloadMs, Encoding.UTF8, leaveOpen: true))
        {
            pw.Write(Intern(map.Id));
            pw.Write(Intern(map.Description));
            WriteProperties(pw, map.Properties, Intern);

            var sheetIndex = new Dictionary<TileSheet, short>(map.TileSheets.Count);
            pw.Write(map.TileSheets.Count);
            for (int i = 0; i < map.TileSheets.Count; i++)
            {
                TileSheet ts = map.TileSheets[i];
                sheetIndex[ts] = (short)i;
                pw.Write(Intern(ts.Id));
                pw.Write(Intern(ts.Description));
                pw.Write(Intern(ts.ImageSource));
                pw.Write(ts.SheetSize.Width);
                pw.Write(ts.SheetSize.Height);
                pw.Write(ts.TileSize.Width);
                pw.Write(ts.TileSize.Height);
                pw.Write(ts.Margin.Width);
                pw.Write(ts.Margin.Height);
                pw.Write(ts.Spacing.Width);
                pw.Write(ts.Spacing.Height);
                WriteProperties(pw, ts.Properties, Intern);
            }

            pw.Write(map.Layers.Count);
            for (int li = 0; li < map.Layers.Count; li++)
            {
                Layer layer = map.Layers[li];
                pw.Write(Intern(layer.Id));
                pw.Write(Intern(layer.Description));
                pw.Write(layer.Visible);
                int w = layer.LayerWidth;
                int h = layer.LayerHeight;
                pw.Write(w);
                pw.Write(h);
                pw.Write(layer.TileWidth);
                pw.Write(layer.TileHeight);
                WriteProperties(pw, layer.Properties, Intern);

                TileArray tiles = layer.Tiles;
                int nullRun = 0;

                void FlushNullRun()
                {
                    if (nullRun > 0)
                    {
                        pw.Write(TileTagNullRun);
                        pw.Write(nullRun);
                        nullRun = 0;
                    }
                }

                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        Tile? tile = tiles[x, y];
                        if (tile == null)
                        {
                            nullRun++;
                            continue;
                        }

                        FlushNullRun();

                        if (tile is StaticTile st)
                        {
                            short sIdx = sheetIndex[st.TileSheet];
                            if (st.BlendMode == BlendMode.Alpha && CountEffectiveTileProperties(st.Properties) == 0)
                            {
                                pw.Write(TileTagStaticSimple);
                                pw.Write(sIdx);
                                pw.Write(st.TileIndex);
                            }
                            else
                            {
                                pw.Write(TileTagStaticFull);
                                pw.Write(sIdx);
                                pw.Write(st.TileIndex);
                                pw.Write((byte)st.BlendMode);
                                WriteTileProperties(pw, st.Properties, Intern);
                            }
                        }
                        else if (tile is AnimatedTile at)
                        {
                            pw.Write(TileTagAnimated);
                            pw.Write(at.FrameInterval);
                            StaticTile[] frames = at.TileFrames;
                            pw.Write((short)frames.Length);
                            for (int f = 0; f < frames.Length; f++)
                            {
                                StaticTile ft = frames[f];
                                pw.Write(sheetIndex[ft.TileSheet]);
                                pw.Write(ft.TileIndex);
                                pw.Write((byte)ft.BlendMode);
                                WriteTileProperties(pw, ft.Properties, Intern);
                            }
                            WriteTileProperties(pw, at.Properties, Intern);
                        }
                        else
                        {
                            throw new NotSupportedException($"Unsupported xTile Tile type: {tile.GetType().FullName}");
                        }
                    }
                }

                FlushNullRun();
            }
        }

        string tmpPath = $"{cachePath}.tmp.{Environment.CurrentManagedThreadId}";
        using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 32768))
        using (var w = new BinaryWriter(fs, Encoding.UTF8))
        {
            w.Write(Magic);
            w.Write(FormatVersion);
            w.Write(strings.Count);
            for (int i = 0; i < strings.Count; i++)
                w.Write(strings[i]);

            payloadMs.Position = 0;
            payloadMs.CopyTo(fs);
        }

        File.Move(tmpPath, cachePath, overwrite: true);
    }

    private ref struct SpanReader
    {
        private readonly ReadOnlySpan<byte> Data;
        private int Pos;

        public SpanReader(ReadOnlySpan<byte> data)
        {
            this.Data = data;
            this.Pos = 0;
        }

        public byte ReadByte() => this.Data[this.Pos++];
        public bool ReadBoolean() => this.Data[this.Pos++] != 0;

        public ushort ReadUInt16()
        {
            ushort v = BinaryPrimitives.ReadUInt16LittleEndian(this.Data.Slice(this.Pos, 2));
            this.Pos += 2;
            return v;
        }

        public short ReadInt16()
        {
            short v = BinaryPrimitives.ReadInt16LittleEndian(this.Data.Slice(this.Pos, 2));
            this.Pos += 2;
            return v;
        }

        public uint ReadUInt32()
        {
            uint v = BinaryPrimitives.ReadUInt32LittleEndian(this.Data.Slice(this.Pos, 4));
            this.Pos += 4;
            return v;
        }

        public int ReadInt32()
        {
            int v = BinaryPrimitives.ReadInt32LittleEndian(this.Data.Slice(this.Pos, 4));
            this.Pos += 4;
            return v;
        }

        public long ReadInt64()
        {
            long v = BinaryPrimitives.ReadInt64LittleEndian(this.Data.Slice(this.Pos, 8));
            this.Pos += 8;
            return v;
        }

        public float ReadSingle()
        {
            int bits = BinaryPrimitives.ReadInt32LittleEndian(this.Data.Slice(this.Pos, 4));
            this.Pos += 4;
            return BitConverter.Int32BitsToSingle(bits);
        }

        public string Read7BitString()
        {
            // Matches BinaryWriter.Write(string) 7-bit encoded UTF-8 byte length
            int len = 0;
            int shift = 0;
            byte b;
            do
            {
                b = this.Data[this.Pos++];
                len |= (b & 0x7F) << shift;
                shift += 7;
            } while ((b & 0x80) != 0);

            if (len == 0)
                return string.Empty;

            string s = Encoding.UTF8.GetString(this.Data.Slice(this.Pos, len));
            this.Pos += len;
            return s;
        }
    }

    private static Map ReadMapFast(string cachePath)
    {
        using var fs = new FileStream(cachePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
        int len = checked((int)fs.Length);
        byte[] rented = ArrayPool<byte>.Shared.Rent(len);
        try
        {
            fs.ReadExactly(rented, 0, len);
            return DecodeMap(rented.AsSpan(0, len));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    internal static Map DecodeMap(ReadOnlySpan<byte> bytes)
    {
        var r = new SpanReader(bytes);

        if (r.ReadUInt32() != Magic)
            throw new InvalidDataException("Bad XMAP magic.");
        if (r.ReadUInt16() != FormatVersion)
            throw new InvalidDataException("Unsupported XMAP version.");

        int strCount = r.ReadInt32();
        string[] strings = new string[strCount];
        for (int i = 0; i < strCount; i++)
            strings[i] = r.Read7BitString();

        string? Str(int idx) => idx < 0 ? null : strings[idx];

        string? mapId = Str(r.ReadInt32());
        string? mapDesc = Str(r.ReadInt32());
        var map = mapId != null ? new Map(mapId) : new Map();
        if (mapDesc != null)
            map.Description = mapDesc;
        ReadPropertiesFast(ref r, map.Properties, strings);

        int sheetCount = r.ReadInt32();
        var sheets = new TileSheet[sheetCount];
        List<TileSheet> mapSheets = GetMapTileSheets(map);
        mapSheets.EnsureCapacity(sheetCount);
        for (int i = 0; i < sheetCount; i++)
        {
            string? id = Str(r.ReadInt32());
            string? desc = Str(r.ReadInt32());
            string img = Str(r.ReadInt32()) ?? "";
            int sw = r.ReadInt32(), sh = r.ReadInt32();
            int tw = r.ReadInt32(), th = r.ReadInt32();
            int mw = r.ReadInt32(), mh = r.ReadInt32();
            int spw = r.ReadInt32(), sph = r.ReadInt32();

            var ts = id != null
                ? new TileSheet(id, map, img, new Size(sw, sh), new Size(tw, th))
                : new TileSheet(map, img, new Size(sw, sh), new Size(tw, th));
            if (desc != null)
                ts.Description = desc;
            if (mw != 0 || mh != 0)
                ts.Margin = new Size(mw, mh);
            if (spw != 0 || sph != 0)
                ts.Spacing = new Size(spw, sph);
            ReadPropertiesFast(ref r, ts.Properties, strings);

            // Preserve exact serialized tilesheet order (including duplicate-ID sheets) without per-sheet re-sorting.
            mapSheets.Add(ts);
            sheets[i] = ts;
        }

        int layerCount = r.ReadInt32();
        for (int li = 0; li < layerCount; li++)
        {
            string id = Str(r.ReadInt32()) ?? "";
            string? desc = Str(r.ReadInt32());
            bool visible = r.ReadBoolean();
            int w = r.ReadInt32(), h = r.ReadInt32();
            int tw = r.ReadInt32(), th = r.ReadInt32();

            var layer = new Layer(id, map, new Size(w, h), new Size(tw, th));
            if (desc != null)
                layer.Description = desc;
            layer.Visible = visible;
            ReadPropertiesFast(ref r, layer.Properties, strings);

            Tile[,] tileGrid = layer.Tiles.Array;
            int total = w * h;
            int pos = 0;
            int x = 0;
            int y = 0;
            int lastDirtyRow = -1;
            Dictionary<(short SheetIdx, int TileIdx, byte Blend), StaticTile>? animFramePool = null;
            Dictionary<AnimFrameArrayKey, StaticTile[]>? animArrayPool = null;
            StaticTile[]? scratchFrames = null;
            while (pos < total)
            {
                byte tag = r.ReadByte();
                if (tag == TileTagNullRun)
                {
                    int skip = r.ReadInt32();
                    pos += skip;
                    x += skip;
                    if (x >= w)
                    {
                        y += x / w;
                        x %= w;
                    }
                    continue;
                }

                Tile tile;
                if (tag == TileTagStaticSimple)
                {
                    short sIdx = r.ReadInt16();
                    int tIdx = r.ReadInt32();
                    tile = CreateStaticTileFast(layer, sheets[sIdx], BlendMode.Alpha, tIdx);
                }
                else if (tag == TileTagStaticFull)
                {
                    short sIdx = r.ReadInt16();
                    int tIdx = r.ReadInt32();
                    var blend = (BlendMode)r.ReadByte();
                    PropertyCollection? tileProps = ReadTilePropertiesLazy(ref r, strings);
                    tile = CreateStaticTileFast(layer, sheets[sIdx], blend, tIdx, tileProps);
                }
                else if (tag == TileTagAnimated)
                {
                    long interval = r.ReadInt64();
                    short frameCount = r.ReadInt16();
                    animFramePool ??= new Dictionary<(short, int, byte), StaticTile>(16);
                    animArrayPool ??= new Dictionary<AnimFrameArrayKey, StaticTile[]>(8);
                    if (scratchFrames == null || scratchFrames.Length < frameCount)
                        scratchFrames = new StaticTile[Math.Max((int)frameCount, 16)];

                    bool allEmptyFrameProps = true;
                    for (int f = 0; f < frameCount; f++)
                    {
                        short sIdx = r.ReadInt16();
                        int tIdx = r.ReadInt32();
                        byte blendByte = r.ReadByte();
                        PropertyCollection? frameProps = ReadTilePropertiesLazy(ref r, strings);
                        if (frameProps == null)
                        {
                            var fKey = (sIdx, tIdx, blendByte);
                            if (!animFramePool.TryGetValue(fKey, out StaticTile? sharedFrame))
                            {
                                sharedFrame = CreateStaticTileFast(layer, sheets[sIdx], (BlendMode)blendByte, tIdx);
                                animFramePool[fKey] = sharedFrame;
                            }
                            scratchFrames[f] = sharedFrame;
                        }
                        else
                        {
                            allEmptyFrameProps = false;
                            scratchFrames[f] = CreateStaticTileFast(layer, sheets[sIdx], (BlendMode)blendByte, tIdx, frameProps);
                        }
                    }

                    StaticTile[] frames;
                    if (allEmptyFrameProps)
                    {
                        var lookupKey = new AnimFrameArrayKey(scratchFrames, frameCount);
                        if (!animArrayPool.TryGetValue(lookupKey, out frames!))
                        {
                            frames = new StaticTile[frameCount];
                            Array.Copy(scratchFrames, frames, frameCount);
                            animArrayPool[new AnimFrameArrayKey(frames, frameCount)] = frames;
                        }
                    }
                    else
                    {
                        frames = new StaticTile[frameCount];
                        Array.Copy(scratchFrames, frames, frameCount);
                    }

                    PropertyCollection? animProps = ReadTilePropertiesLazy(ref r, strings);
                    tile = CreateAnimatedTileFast(layer, frames, interval, animProps);
                }
                else
                {
                    throw new InvalidDataException($"Unknown tile tag: {tag}");
                }

                tileGrid[x, y] = tile;
                if (y != lastDirtyRow)
                {
                    layer.MarkRowDirty(y);
                    lastDirtyRow = y;
                }

                pos++;
                if (++x == w)
                {
                    x = 0;
                    y++;
                }
            }

            map.AddLayer(layer);
        }

        return map;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsDefaultNoOpTileTransform(string key, object? raw)
    {
        if (key != "@Flip" && key != "@Rotation")
            return false;
        return raw is int iv ? iv == 0 : raw is string sv && sv == "0";
    }

    private static int CountEffectiveTileProperties(IPropertyCollection props)
    {
        int count = props.Count;
        if (count == 0)
            return 0;
        int effective = 0;
        foreach (KeyValuePair<string, PropertyValue> kv in props)
        {
            object? raw = kv.Value != null ? GetPropertyValueObject(kv.Value) : null;
            if (!IsDefaultNoOpTileTransform(kv.Key, raw))
                effective++;
        }
        return effective;
    }

    private static void WriteTileProperties(BinaryWriter w, IPropertyCollection props, Func<string?, int> intern)
    {
        int effective = CountEffectiveTileProperties(props);
        w.Write(effective);
        if (effective == 0)
            return;
        foreach (KeyValuePair<string, PropertyValue> kv in props)
        {
            object? raw = kv.Value != null ? GetPropertyValueObject(kv.Value) : null;
            if (IsDefaultNoOpTileTransform(kv.Key, raw))
                continue;
            w.Write(intern(kv.Key));
            if (raw is bool b)
            {
                w.Write(PropTypeBool);
                w.Write(b);
            }
            else if (raw is int iv)
            {
                w.Write(PropTypeInt);
                w.Write(iv);
            }
            else if (raw is float fv)
            {
                w.Write(PropTypeFloat);
                w.Write(fv);
            }
            else
            {
                w.Write(PropTypeString);
                w.Write(intern(raw?.ToString()));
            }
        }
    }

    private static PropertyCollection? ReadTilePropertiesLazy(ref SpanReader r, string[] strings)
    {
        int count = r.ReadInt32();
        if (count == 0)
            return null;

        // 99.3% of modded TMX tiles only carry no-op @Flip=0 / @Rotation=0 properties.
        // Returning null avoids allocating a PropertyCollection Dictionary until a real property exists!
        PropertyCollection? props = null;
        for (int i = 0; i < count; i++)
        {
            string key = strings[r.ReadInt32()];
            byte typeTag = r.ReadByte();
            bool isTransformKey = key.Length is 5 or 9 && (key == "@Flip" || key == "@Rotation");
            PropertyValue val;
            switch (typeTag)
            {
                case PropTypeBool:
                    val = new PropertyValue(r.ReadBoolean());
                    break;
                case PropTypeInt:
                {
                    int iv = r.ReadInt32();
                    if (isTransformKey && iv == 0)
                        continue;
                    val = new PropertyValue(iv);
                    break;
                }
                case PropTypeFloat:
                    val = new PropertyValue(r.ReadSingle());
                    break;
                case PropTypeString:
                {
                    int sIdx = r.ReadInt32();
                    string? sv = sIdx < 0 ? null : strings[sIdx];
                    if (isTransformKey && sv == "0")
                        continue;
                    val = new PropertyValue(sv);
                    break;
                }
                default:
                    throw new InvalidDataException($"Unknown property type tag: {typeTag}");
            }
            if (props == null)
            {
                props = new PropertyCollection();
                props.EnsureCapacity(count - i);
            }
            props[key] = val;
        }
        return props;
    }

    private static void WriteProperties(BinaryWriter w, IPropertyCollection props, Func<string?, int> intern)
    {
        w.Write(props.Count);
        foreach (KeyValuePair<string, PropertyValue> kv in props)
        {
            w.Write(intern(kv.Key));
            object? raw = kv.Value != null ? GetPropertyValueObject(kv.Value) : null;
            if (raw is bool b)
            {
                w.Write(PropTypeBool);
                w.Write(b);
            }
            else if (raw is int iv)
            {
                w.Write(PropTypeInt);
                w.Write(iv);
            }
            else if (raw is float fv)
            {
                w.Write(PropTypeFloat);
                w.Write(fv);
            }
            else
            {
                w.Write(PropTypeString);
                w.Write(intern(raw?.ToString()));
            }
        }
    }

    private static void ReadPropertiesFast(ref SpanReader r, IPropertyCollection props, string[] strings)
    {
        int count = r.ReadInt32();
        if (count == 0)
            return;

        if (props is PropertyCollection dict)
            dict.EnsureCapacity(count);

        for (int i = 0; i < count; i++)
        {
            string key = strings[r.ReadInt32()];
            byte typeTag = r.ReadByte();
            PropertyValue val;
            switch (typeTag)
            {
                case PropTypeBool:
                    val = new PropertyValue(r.ReadBoolean());
                    break;
                case PropTypeInt:
                    val = new PropertyValue(r.ReadInt32());
                    break;
                case PropTypeFloat:
                    val = new PropertyValue(r.ReadSingle());
                    break;
                case PropTypeString:
                    int sIdx = r.ReadInt32();
                    val = new PropertyValue(sIdx < 0 ? (string?)null : strings[sIdx]);
                    break;
                default:
                    throw new InvalidDataException($"Unknown property type tag: {typeTag}");
            }
            props[key] = val;
        }
    }
}
#endif
