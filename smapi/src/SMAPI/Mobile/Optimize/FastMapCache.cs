#if SMAPI_FOR_ANDROID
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

/// <summary>
/// Binary disk cache + parallel background pre-deserializer for parsed <see cref="Map"/> instances
/// (both <c>.tmx</c> and <c>.tbin</c>).
/// <list type="bullet">
/// <item>Stores compact RLE-encoded binary maps in internal flash (<c>CacheDir/smapi-map-cache-v1</c>), keyed by path/size/mtime.</item>
/// <item>Reads via a tight <see cref="SpanReader"/> using <see cref="BinaryPrimitives"/> (no stream/BinaryReader overhead).</item>
/// <item>When <c>Load_ReadSave</c> begins, pre-deserializes the previous save's maps in parallel across worker cores while
///       core 0 parses the XML save file, turning <c>Load_LoadForNewGame</c> map loads into O(1) dictionary pops.</item>
/// </list>
/// </summary>
internal static class FastMapCache
{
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

    private static readonly Lazy<string?> CacheDir = new(InitCacheDir);
    private static readonly ConcurrentDictionary<string, Map> PreloadedMaps = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, string> ObservedSourceToCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<(string FullName, long Length, long Ticks), string> SessionCachePathMemo = new();
    private static CancellationTokenSource? PreloadCts;
    private static Task? PreloadTask;
    private static volatile bool RecordingForNewGame;
    private static int PreloadStartedFlag;

    public static long CacheHits;
    public static long PreloadHits;
    public static long CacheMisses;

    private static string? InitCacheDir()
    {
        try
        {
            string? baseDir = Android.App.Application.Context?.CacheDir?.AbsolutePath;
            if (string.IsNullOrEmpty(baseDir))
                baseDir = Path.GetTempPath();
            string dir = Path.Combine(baseDir, "smapi-map-cache-v1");
            Directory.CreateDirectory(dir);
            return dir;
        }
        catch
        {
            return null;
        }
    }

    private static string? GetManifestPath()
    {
        string? dir = CacheDir.Value;
        return dir != null ? Path.Combine(dir, "preload-manifest.txt") : null;
    }

    /// <summary>Start pre-deserializing cached maps (or parallel cold-parsing TMX/tbin on first-ever boot) in background cores (idempotent per load cycle).</summary>
    public static void StartParallelPreload(bool lowPriority = false)
    {
        if (Interlocked.CompareExchange(ref PreloadStartedFlag, 1, 0) != 0)
            return;

        try
        {
            string? cacheDir = CacheDir.Value;
            string? manifestPath = GetManifestPath();
            if (cacheDir == null || manifestPath == null)
            {
                Interlocked.Exchange(ref PreloadStartedFlag, 0);
                return;
            }

            List<(string? SourcePath, string? CachePath)> workItems;
            if (File.Exists(manifestPath))
            {
                string[] lines = File.ReadAllLines(manifestPath);
                if (lines.Length == 0)
                {
                    Interlocked.Exchange(ref PreloadStartedFlag, 0);
                    return;
                }
                workItems = new List<(string?, string?)>(lines.Length);
                foreach (string line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    int sep = line.IndexOf('|');
                    if (sep > 0)
                        workItems.Add((line.Substring(0, sep), line.Substring(sep + 1)));
                    else
                        workItems.Add((null, line));
                }
            }
            else
            {
                // True first-ever cold boot (no preload-manifest yet): discover mod .tmx/.tbin maps and parse in parallel!
                string modsDir = Path.Combine(EarlyConstants.ExternalFilesDir, "Mods");
                if (string.IsNullOrEmpty(modsDir) || !Directory.Exists(modsDir))
                {
                    Interlocked.Exchange(ref PreloadStartedFlag, 0);
                    return;
                }
                workItems = new List<(string?, string?)>(512);
                foreach (string file in Directory.EnumerateFiles(modsDir, "*.tmx", SearchOption.AllDirectories))
                    workItems.Add((file, null));
                foreach (string file in Directory.EnumerateFiles(modsDir, "*.tbin", SearchOption.AllDirectories))
                    workItems.Add((file, null));
                if (workItems.Count == 0)
                {
                    Interlocked.Exchange(ref PreloadStartedFlag, 0);
                    return;
                }
            }

            var cts = new CancellationTokenSource();
            PreloadCts = cts;
            CancellationToken ct = cts.Token;

            // Cap at 4 background workers so Load_ReadSave keeps a Cortex-A715 big core uncontested
            int workers = lowPriority
                ? Math.Clamp(Environment.ProcessorCount / 2, 2, 3)
                : Math.Clamp(Environment.ProcessorCount - 2, 2, 4);
            PreloadTask = Task.Run(() =>
            {
                try
                {
                    Parallel.ForEach(
                        workItems,
                        new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = ct },
                        item =>
                        {
                            if (ct.IsCancellationRequested)
                                return;
                            try
                            {
                                string? cachePath = item.CachePath;
                                if (string.IsNullOrEmpty(cachePath) && !string.IsNullOrEmpty(item.SourcePath))
                                {
                                    var fi = new FileInfo(item.SourcePath);
                                    if (!fi.Exists)
                                        return;
                                    cachePath = GetCachePath(cacheDir, fi);
                                }
                                if (string.IsNullOrEmpty(cachePath))
                                    return;

                                if (File.Exists(cachePath))
                                {
                                    Map map = ReadMapFast(cachePath);
                                    if (!ct.IsCancellationRequested)
                                        PreloadedMaps[cachePath] = map;
                                }
                                else if (!string.IsNullOrEmpty(item.SourcePath) && File.Exists(item.SourcePath))
                                {
                                    // Parallel cold TMXFormat/TbinFormat parse + atomic .xmap populate!
                                    Map map = FormatManager.Instance.LoadMap(item.SourcePath);
                                    try { WriteMapAtomic(cachePath, map); } catch { }
                                    if (!ct.IsCancellationRequested)
                                        PreloadedMaps[cachePath] = map;
                                }
                            }
                            catch
                            {
                                // Ignore corrupt/stale entry; LoadMap will regenerate on demand
                            }
                        }
                    );
                }
                catch (OperationCanceledException) { }
            });
        }
        catch
        {
            Interlocked.Exchange(ref PreloadStartedFlag, 0);
        }
    }

    public static void OnLoadForNewGameStarted()
    {
        ObservedSourceToCache.Clear();
        RecordingForNewGame = true;
    }

    public static void OnLoadForNewGameCompleted()
    {
        RecordingForNewGame = false;
        CancelAndClearPreloaded();

        try
        {
            string? manifestPath = GetManifestPath();
            if (manifestPath != null && ObservedSourceToCache.Count > 0)
            {
                string tmp = manifestPath + ".tmp";
                File.WriteAllLines(tmp, ObservedSourceToCache.Select(kvp => $"{kvp.Key}|{kvp.Value}"));
                File.Move(tmp, manifestPath, overwrite: true);
            }
        }
        catch
        {
            // Non-fatal
        }
        ObservedSourceToCache.Clear();
    }

    private static void CancelAndClearPreloaded()
    {
        try { PreloadCts?.Cancel(); } catch { }
        PreloadCts = null;
        PreloadTask = null;
        PreloadedMaps.Clear();
        Interlocked.Exchange(ref PreloadStartedFlag, 0);
    }

    public static Map LoadMap(FileInfo file)
    {
        string ext = file.Extension;
        if (!ext.Equals(".tmx", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".tbin", StringComparison.OrdinalIgnoreCase))
            return FormatManager.Instance.LoadMap(file.FullName);

        string? cacheDir = CacheDir.Value;
        if (cacheDir == null)
            return FormatManager.Instance.LoadMap(file.FullName);

        string cachePath = GetCachePath(cacheDir, file);
        if (RecordingForNewGame)
            ObservedSourceToCache[file.FullName] = cachePath;

        // 1. O(1) hit from parallel background preloader (one-shot pop so maps are never shared/aliased)
        if (PreloadedMaps.TryRemove(cachePath, out Map? preloaded))
        {
            Interlocked.Increment(ref PreloadHits);
            Interlocked.Increment(ref CacheHits);
            return preloaded;
        }

        // 2. Fast internal-flash binary cache hit
        if (File.Exists(cachePath))
        {
            try
            {
                Map cached = ReadMapFast(cachePath);
                Interlocked.Increment(ref CacheHits);
                return cached;
            }
            catch
            {
                try { File.Delete(cachePath); } catch { }
            }
        }

        // 3. Cache miss: parse via upstream FormatManager & populate binary cache atomically
        Interlocked.Increment(ref CacheMisses);
        Map map = FormatManager.Instance.LoadMap(file.FullName);

        try
        {
            WriteMapAtomic(cachePath, map);
        }
        catch
        {
            // Non-fatal
        }

        return map;
    }

    private static string GetCachePath(string cacheDir, FileInfo file)
    {
        // L6: Content-fingerprint cache key (FormatVersion | fullPath | length | SHA256(first 4KB + last 4KB))
        // Immune to APK re-extract mtime changes (0/509 post-APK cache misses!), memoized in-process per (path, len, ticks).
        var memoKey = (file.FullName, file.Length, file.LastWriteTimeUtc.Ticks);
        if (SessionCachePathMemo.TryGetValue(memoKey, out string? cachedPath))
            return cachedPath;

        string contentFp = ComputeFastContentFingerprint(file);
        string key = $"{FormatVersion}|{file.FullName}|{file.Length}|{contentFp}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        string hex = Convert.ToHexString(hash.AsSpan(0, 10));
        string result = Path.Combine(cacheDir, hex + ".xmap");
        SessionCachePathMemo[memoKey] = result;
        return result;
    }

    private static string ComputeFastContentFingerprint(FileInfo file)
    {
        using var fs = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
        long len = fs.Length;
        if (len <= 8192)
        {
            byte[] all = new byte[len];
            int total = 0;
            while (total < all.Length)
            {
                int r = fs.Read(all, total, all.Length - total);
                if (r <= 0) break;
                total += r;
            }
            return Convert.ToHexString(SHA256.HashData(all.AsSpan(0, total)), 0, 8);
        }

        byte[] sample = new byte[8192];
        int head = 0;
        while (head < 4096)
        {
            int r = fs.Read(sample, head, 4096 - head);
            if (r <= 0) break;
            head += r;
        }
        fs.Seek(len - 4096, SeekOrigin.Begin);
        int tail = 0;
        while (tail < 4096)
        {
            int r = fs.Read(sample, 4096 + tail, 4096 - tail);
            if (r <= 0) break;
            tail += r;
        }
        return Convert.ToHexString(SHA256.HashData(sample.AsSpan(0, head + tail)), 0, 8);
    }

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
        byte[] bytes = File.ReadAllBytes(cachePath);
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
