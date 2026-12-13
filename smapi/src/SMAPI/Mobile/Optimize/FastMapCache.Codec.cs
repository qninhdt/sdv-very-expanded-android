#if SMAPI_FOR_ANDROID || MAP_COMPILER
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
                            if (st.BlendMode == BlendMode.Alpha && st.Properties.Count == 0)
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
                                WriteProperties(pw, st.Properties, Intern);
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
                                WriteProperties(pw, ft.Properties, Intern);
                            }
                            WriteProperties(pw, at.Properties, Intern);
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
        return DecodeMap(File.ReadAllBytes(cachePath));
    }

    private static Map DecodeMap(ReadOnlySpan<byte> bytes)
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

            map.AddTileSheet(ts);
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

            TileArray tiles = layer.Tiles;
            int total = w * h;
            int pos = 0;
            while (pos < total)
            {
                byte tag = r.ReadByte();
                if (tag == TileTagNullRun)
                {
                    pos += r.ReadInt32();
                    continue;
                }

                int y = pos / w;
                int x = pos - y * w;
                pos++;

                if (tag == TileTagStaticSimple)
                {
                    short sIdx = r.ReadInt16();
                    int tIdx = r.ReadInt32();
                    tiles[x, y] = new StaticTile(layer, sheets[sIdx], BlendMode.Alpha, tIdx);
                }
                else if (tag == TileTagStaticFull)
                {
                    short sIdx = r.ReadInt16();
                    int tIdx = r.ReadInt32();
                    var blend = (BlendMode)r.ReadByte();
                    var st = new StaticTile(layer, sheets[sIdx], blend, tIdx);
                    ReadPropertiesFast(ref r, st.Properties, strings);
                    tiles[x, y] = st;
                }
                else if (tag == TileTagAnimated)
                {
                    long interval = r.ReadInt64();
                    short frameCount = r.ReadInt16();
                    var frames = new StaticTile[frameCount];
                    for (int f = 0; f < frameCount; f++)
                    {
                        short sIdx = r.ReadInt16();
                        int tIdx = r.ReadInt32();
                        var blend = (BlendMode)r.ReadByte();
                        var ft = new StaticTile(layer, sheets[sIdx], blend, tIdx);
                        ReadPropertiesFast(ref r, ft.Properties, strings);
                        frames[f] = ft;
                    }
                    var at = new AnimatedTile(layer, frames, interval);
                    ReadPropertiesFast(ref r, at.Properties, strings);
                    tiles[x, y] = at;
                }
                else
                {
                    throw new InvalidDataException($"Unknown tile tag: {tag}");
                }
            }

            map.AddLayer(layer);
        }

        return map;
    }

    private static void WriteProperties(BinaryWriter w, IPropertyCollection props, Func<string?, int> intern)
    {
        w.Write(props.Count);
        foreach (KeyValuePair<string, PropertyValue> kv in props)
        {
            w.Write(intern(kv.Key));
            PropertyValue pv = kv.Value;
            Type t = pv.Type;
            if (t == typeof(bool))
            {
                w.Write(PropTypeBool);
                w.Write((bool)pv);
            }
            else if (t == typeof(int))
            {
                w.Write(PropTypeInt);
                w.Write((int)pv);
            }
            else if (t == typeof(float))
            {
                w.Write(PropTypeFloat);
                w.Write((float)pv);
            }
            else
            {
                w.Write(PropTypeString);
                w.Write(intern((string)pv));
            }
        }
    }

    private static void ReadPropertiesFast(ref SpanReader r, IPropertyCollection props, string[] strings)
    {
        int count = r.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            string key = strings[r.ReadInt32()];
            byte typeTag = r.ReadByte();
            PropertyValue val = typeTag switch
            {
                PropTypeBool => new PropertyValue(r.ReadBoolean()),
                PropTypeInt => new PropertyValue(r.ReadInt32()),
                PropTypeFloat => new PropertyValue(r.ReadSingle()),
                PropTypeString => new PropertyValue(strings[r.ReadInt32()]),
                _ => throw new InvalidDataException($"Unknown property type tag: {typeTag}")
            };
            props[key] = val;
        }
    }
}
#endif
