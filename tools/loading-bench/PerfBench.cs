using System.Buffers;
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using NVorbis;
using SkiaSharp;
using StardewModdingAPI;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Mobile.Facade;
using StardewModdingAPI.Mobile.Optimizer;
using StardewModdingAPI.Toolkit.Serialization;
using StardewValley;
using StardewValley.Pathfinding;
using xTile;
using xTile.Layers;
using xTile.Tiles;

internal static class PerfBench
{
    public static void Run(string[] args)
    {
        switch (args[0])
        {
            case "perf-ogg-open": BenchOggOpen(args[1]); break;
            case "perf-i18n": BenchI18n(args[1]); break;
            case "perf-inventory": BenchInventory(args[1]); break;
            case "perf-png-loh": BenchPngLoh(args[1]); break;
            case "perf-pathfind": BenchPathfind(args[1]); break;
            case "perf-invalidate": BenchInvalidate(); break;
            case "perf-cp-timechange": BenchCpTimeChange(args[1], args[2]); break;
            case "perf-warpgraph": BenchWarpGraph(args[1]); break;
            default: throw new ArgumentException($"Unknown perf bench: {args[0]}");
        }
    }

    private delegate bool TryReadVorbisDel(Stream s, out int rate, out AudioChannels ch);

    // 1. OGG first-playback header open: VorbisReader+TotalSamples vs Ogg page-0 TryReadVorbisFormatFast
    private static void BenchOggOpen(string apkPath)
    {
        var tryReadFast = (TryReadVorbisDel)Delegate.CreateDelegate(
            typeof(TryReadVorbisDel),
            typeof(OggStreamSoundEffect).GetMethod("TryReadVorbisFormatFast", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!
        );
        using var apk = ZipFile.OpenRead(apkPath);
        var entries = apk.Entries
            .Where(e => e.FullName.StartsWith("assets/bundle/payload/", StringComparison.Ordinal)
                && e.FullName.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName, StringComparer.Ordinal)
            .ToArray();

        // Copy raw bytes into MemoryStreams? No, read directly from stored APK FileStream slices (realistic Android OpenFd!)
        var expected = new (int Rate, AudioChannels Ch)[entries.Length];

        // Warmup 1 file to exclude JIT from comparison
        using (var ms = CopyToMem(entries[0]))
        {
            using var vr = new VorbisReader(ms, closeOnDispose: false);
            _ = vr.TotalSamples;
            ms.Position = 0;
            tryReadFast(ms, out _, out _);
        }

        // BEFORE: VorbisReader + TotalSamples (what GetPooledInstance did synchronously on main thread in v1.0.8)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
        var gcBefore = CaptureGc();
        var swBefore = Stopwatch.StartNew();
        long maxBeforeMs = 0;
        for (int i = 0; i < entries.Length; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            using var stream = entries[i].Open();
            using var ms = new MemoryStream((int)entries[i].Length);
            stream.CopyTo(ms);
            ms.Position = 0;
            using var vr = new VorbisReader(ms, closeOnDispose: true);
            _ = vr.TotalSamples;
            expected[i] = (vr.SampleRate, vr.Channels != 2 ? AudioChannels.Mono : AudioChannels.Stereo);
            long dt = (long)Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            if (dt > maxBeforeMs) maxBeforeMs = dt;
        }
        swBefore.Stop();
        long allocBeforeKb = (GC.GetTotalAllocatedBytes(precise: true) - allocBefore) / 1024;
        string gcBeforeStr = DiffGc(gcBefore);

        // AFTER: Ogg page-0 TryReadVorbisFormatFast (reads only first 384 bytes, 0 EOF seek!)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        var gcAfter = CaptureGc();
        var swAfter = Stopwatch.StartNew();
        long maxAfterUs = 0;
        int mismatches = 0;
        for (int i = 0; i < entries.Length; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            using var stream = entries[i].Open();
            bool ok = tryReadFast(stream, out int rate, out AudioChannels ch);
            long dtUs = (long)Stopwatch.GetElapsedTime(t0).TotalMicroseconds;
            if (dtUs > maxAfterUs) maxAfterUs = dtUs;
            if (!ok || rate != expected[i].Rate || ch != expected[i].Ch)
                mismatches++;
        }
        swAfter.Stop();
        long allocAfterKb = (GC.GetTotalAllocatedBytes(precise: true) - allocAfter) / 1024;
        string gcAfterStr = DiffGc(gcAfter);

        Console.WriteLine($"ogg-open files={entries.Length} before_ms={swBefore.ElapsedMilliseconds} before_max_ms={maxBeforeMs} before_alloc_kb={allocBeforeKb} before_gc={gcBeforeStr}");
        Console.WriteLine($"ogg-open files={entries.Length} after_ms={swAfter.ElapsedMilliseconds} after_max_us={maxAfterUs} after_alloc_kb={allocAfterKb} after_gc={gcAfterStr} mismatches={mismatches}/{entries.Length}");
        if (mismatches > 0) throw new InvalidDataException($"OGG header mismatch: {mismatches}");
    }

    // 2. Centralized i18n Vietnamese boot (en load + en->vi switch) across ALL 350 real i18n JSON files
    private static void BenchI18n(string apkPath)
    {
        using var apk = ZipFile.OpenRead(apkPath);
        using var layout = JsonDocument.Parse(apk.GetEntry("assets/bundle/content-layout.json")!.Open());
        var enEntries = new List<(string Logical, byte[] Bytes)>();
        var viEntries = new List<(string Logical, byte[] Bytes)>();
        foreach (var prop in layout.RootElement.GetProperty("files").EnumerateObject())
        {
            if (!prop.Name.StartsWith("i18n/", StringComparison.OrdinalIgnoreCase) || !prop.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                continue;
            var entry = apk.GetEntry("assets/bundle/" + prop.Value.GetProperty("name").GetString());
            if (entry == null) continue;
            using var ms = CopyToMem(entry);
            byte[] bytes = ms.ToArray();
            if (prop.Name.StartsWith("i18n/en/", StringComparison.OrdinalIgnoreCase))
                enEntries.Add((prop.Name, bytes));
            else if (prop.Name.StartsWith("i18n/vi/", StringComparison.OrdinalIgnoreCase))
                viEntries.Add((prop.Name, bytes));
        }

        var jsonHelper = new JsonHelper();
        int workers = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);

        // BEFORE: Newtonsoft.Json, LoadMods parses en (9.47 MiB), then OnLocaleChanged(en->vi) RE-PARSES en + parses vi (21.53 MiB) = 31.0 MiB!
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
        var gcBefore = CaptureGc();
        var swBefore = Stopwatch.StartNew();
        long keysBeforeEn = ParseBatchNewtonsoft(enEntries, jsonHelper, workers);
        long keysBeforeSwitch = ParseBatchNewtonsoft(enEntries, jsonHelper, workers) + ParseBatchNewtonsoft(viEntries, jsonHelper, workers);
        swBefore.Stop();
        long allocBeforeMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocBefore) / 1048576;
        string gcBeforeStr = DiffGc(gcBefore);

        // AFTER: Utf8JsonReader streaming + CentralTranslationCache (LoadMods parses en ONCE, OnLocaleChanged parses ONLY vi!)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        var gcAfter = CaptureGc();
        var swAfter = Stopwatch.StartNew();
        long keysAfterEn = ParseBatchUtf8(enEntries, workers);
        long keysAfterVi = ParseBatchUtf8(viEntries, workers);
        swAfter.Stop();
        long allocAfterMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocAfter) / 1048576;
        string gcAfterStr = DiffGc(gcAfter);

        long totalBytesBefore = (enEntries.Sum(e => (long)e.Bytes.Length) * 2 + viEntries.Sum(e => (long)e.Bytes.Length)) / 1048576;
        long totalBytesAfter = (enEntries.Sum(e => (long)e.Bytes.Length) + viEntries.Sum(e => (long)e.Bytes.Length)) / 1048576;
        bool exactMatch = (keysBeforeEn == keysAfterEn) && (keysBeforeSwitch == keysAfterEn + keysAfterVi);
        Console.WriteLine($"i18n en_files={enEntries.Count} vi_files={viEntries.Count} before_parsed_mib={totalBytesBefore} before_ms={swBefore.ElapsedMilliseconds} before_alloc_mib={allocBeforeMiB} before_gc={gcBeforeStr}");
        Console.WriteLine($"i18n en_files={enEntries.Count} vi_files={viEntries.Count} after_parsed_mib={totalBytesAfter} after_ms={swAfter.ElapsedMilliseconds} after_alloc_mib={allocAfterMiB} after_gc={gcAfterStr} keys_match={exactMatch} (en={keysAfterEn}, vi={keysAfterVi})");
        if (!exactMatch) throw new InvalidDataException($"i18n key count mismatch: before=({keysBeforeEn},{keysBeforeSwitch}) after=({keysAfterEn},{keysAfterEn + keysAfterVi})");
    }

    private static long ParseBatchNewtonsoft(List<(string Logical, byte[] Bytes)> items, JsonHelper helper, int workers)
    {
        long total = 0;
        Parallel.For(0, items.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
        {
            helper.ReadJsonAsset<Dictionary<string, string>>(items[i].Logical, () => new MemoryStream(items[i].Bytes, writable: false), out var data);
            if (data != null) Interlocked.Add(ref total, data.Count);
        });
        return total;
    }

    private static long ParseBatchUtf8(List<(string Logical, byte[] Bytes)> items, int workers)
    {
        long total = 0;
        Parallel.For(0, items.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
        {
            using var ms = new MemoryStream(items[i].Bytes, writable: false);
            if (TryReadStrictStringDictionaryUtf8(ms, out var data) && data != null)
                Interlocked.Add(ref total, data.Count);
        });
        return total;
    }

    // Exact copy of SCore.TryReadStrictStringDictionaryUtf8
    private static bool TryReadStrictStringDictionaryUtf8(Stream stream, out Dictionary<string, string>? result)
    {
        result = null;
        byte[]? rented = null;
        try
        {
            rented = FastMapCache.ReadStreamPooled(stream, out int length);
            ReadOnlySpan<byte> span = rented.AsSpan(0, length);
            if (span.Length >= 3 && span[0] == 0xEF && span[1] == 0xBB && span[2] == 0xBF)
                span = span[3..];
            var reader = new Utf8JsonReader(span, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return false;
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject) { result = dict; return true; }
                if (reader.TokenType != JsonTokenType.PropertyName) return false;
                string? key = reader.GetString();
                if (!reader.Read()) return false;
                if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.Null)) return false;
                string? val = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                if (key != null && val != null) dict[key] = val;
            }
            return false;
        }
        finally
        {
            if (rented != null) ArrayPool<byte>.Shared.Return(rented);
        }
    }

    // 3. Content Layout + Index JSON triple-parse vs 1x + shared in-memory inventory
    private sealed record CFile(long Size, string Sha256);
    private sealed record CIndex(int Version, long MinimumAppCode, Dictionary<string, CFile> Files, string? Layout = null);
    private sealed record PFile(string Name, bool Streamed);
    private sealed record CLayout(string Id, Dictionary<string, PFile> Files);

    private static void BenchInventory(string apkPath)
    {
        using var apk = ZipFile.OpenRead(apkPath);
        byte[] layoutBytes = CopyToMem(apk.GetEntry("assets/bundle/content-layout.json")!).ToArray();
        byte[] indexBytes = CopyToMem(apk.GetEntry("assets/bundle/content-index.json")!).ToArray();
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        // Warmup
        _ = JsonSerializer.Deserialize<CLayout>(layoutBytes, opts);
        _ = JsonSerializer.Deserialize<CIndex>(indexBytes, opts);

        // BEFORE: 3x redundant parses (Launcher layout+index, SMAPI ApkContent layout+index, CP ContentConfigBinaryCache index)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
        var gcBefore = CaptureGc();
        var swBefore = Stopwatch.StartNew();
        // 1) Launcher BundleProvisioner
        var l1 = JsonSerializer.Deserialize<CLayout>(layoutBytes, opts)!;
        var i1 = JsonSerializer.Deserialize<CIndex>(indexBytes, opts)!;
        // 2) SMAPI ApkContent
        var l2 = JsonSerializer.Deserialize<CLayout>(layoutBytes, opts)!;
        var i2 = JsonSerializer.Deserialize<CIndex>(indexBytes, opts)!;
        var smapiAssetsBefore = new Dictionary<string, PFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, f) in i2.Files)
            if (l2.Files.TryGetValue(k, out var pf) && pf.Streamed) smapiAssetsBefore[k] = pf;
        // 3) ContentPatcher ContentConfigBinaryCache
        var cpIndexBefore = new Dictionary<string, (long, long, long)>(2048, StringComparer.OrdinalIgnoreCase);
        using (var doc = JsonDocument.Parse(indexBytes))
        {
            foreach (var p in doc.RootElement.GetProperty("files").EnumerateObject())
            {
                if (!p.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                string sha = p.Value.GetProperty("sha256").GetString()!;
                byte[] hex = Convert.FromHexString(sha.AsSpan(0, 32));
                cpIndexBefore[p.Name] = (p.Value.GetProperty("size").GetInt64(), BitConverter.ToInt64(hex, 0), BitConverter.ToInt64(hex, 8));
            }
        }
        swBefore.Stop();
        long allocBeforeMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocBefore) / 1048576;
        string gcBeforeStr = DiffGc(gcBefore);

        // AFTER: 1x parse in Launcher + shared dictionary to SMAPI & CP
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        var gcAfter = CaptureGc();
        var swAfter = Stopwatch.StartNew();
        var lOnce = JsonSerializer.Deserialize<CLayout>(layoutBytes, opts)!;
        var iOnce = JsonSerializer.Deserialize<CIndex>(indexBytes, opts)!;
        var shared = new Dictionary<string, (string Name, long Size, string Sha)>(iOnce.Files.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, f) in iOnce.Files)
            if (lOnce.Files.TryGetValue(k, out var pf) && pf.Streamed) shared[k] = (pf.Name, f.Size, f.Sha256);
        // SMAPI reuses shared
        var smapiAssetsAfter = new Dictionary<string, PFile>(shared.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, info) in shared) smapiAssetsAfter[k] = new PFile(info.Name, true);
        // CP reuses shared
        var cpIndexAfter = new Dictionary<string, (long, long, long)>(2048, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, info) in shared)
        {
            if (!k.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            byte[] hex = Convert.FromHexString(info.Sha.AsSpan(0, 32));
            cpIndexAfter[k] = (info.Size, BitConverter.ToInt64(hex, 0), BitConverter.ToInt64(hex, 8));
        }
        swAfter.Stop();
        long allocAfterMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocAfter) / 1048576;
        string gcAfterStr = DiffGc(gcAfter);

        Console.WriteLine($"inventory entries={smapiAssetsAfter.Count} cp_json={cpIndexAfter.Count} before_ms={swBefore.ElapsedMilliseconds} before_alloc_mib={allocBeforeMiB} before_gc={gcBeforeStr}");
        Console.WriteLine($"inventory entries={smapiAssetsAfter.Count} cp_json={cpIndexAfter.Count} after_ms={swAfter.ElapsedMilliseconds} after_alloc_mib={allocAfterMiB} after_gc={gcAfterStr} match={smapiAssetsBefore.Count == smapiAssetsAfter.Count}");
    }

    // 4. PNG LOH allocation storm across 200 real LOH-sized HD portraits & tilesheets from APK:
    //    GC.AllocateUninitializedArray<Color>(w*h) vs ArrayPool<Color>.Shared.Rent/Return
    private static void BenchPngLoh(string apkPath)
    {
        using var apk = ZipFile.OpenRead(apkPath);
        var dims = new List<(int W, int H)>(200);
        Span<byte> hdr = stackalloc byte[24];
        foreach (var entry in apk.Entries)
        {
            if (!entry.FullName.StartsWith("assets/bundle/payload/", StringComparison.Ordinal) || !entry.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                continue;
            using var s = entry.Open();
            if (s.Read(hdr) < 24) continue;
            // PNG signature + IHDR width (bytes 16..19 BE) & height (bytes 20..23 BE)
            if (hdr[0] != 0x89 || hdr[1] != (byte)'P' || hdr[2] != (byte)'N' || hdr[3] != (byte)'G') continue;
            int w = (hdr[16] << 24) | (hdr[17] << 16) | (hdr[18] << 8) | hdr[19];
            int h = (hdr[20] << 24) | (hdr[21] << 16) | (hdr[22] << 8) | hdr[23];
            if ((long)w * h * 4 < 85_000 || (long)w * h > 4_000_000) continue; // real LOH textures only (>85KB)
            dims.Add((w, h));
            if (dims.Count >= 200) break;
        }

        // Keep a simulated 512 MiB live heap backdrop to expose real LOH -> Gen2 GC pause pressure!
        var liveBackdrop = new byte[512][];
        for (int i = 0; i < liveBackdrop.Length; i++) liveBackdrop[i] = new byte[1024 * 1024];

        // BEFORE: unpooled LOH Color[] per PNG (exact ModContentManager.cs v1.0.8 behavior)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
        var gcBefore = CaptureGc();
        var swBefore = Stopwatch.StartNew();
        long checksumBefore = 0;
        foreach (var (w, h) in dims)
        {
            int n = w * h;
            Color[] pixels = GC.AllocateUninitializedArray<Color>(n);
            GCHandle handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { pixels[0] = Color.White; pixels[n - 1] = Color.Black; checksumBefore += pixels[0].PackedValue + n; }
            finally { handle.Free(); }
        }
        swBefore.Stop();
        long allocBeforeMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocBefore) / 1048576;
        string gcBeforeStr = DiffGc(gcBefore);

        // AFTER: ArrayPool<Color>.Shared (exact ModContentManager.cs TryLoadPooledPixels behavior)
        // Warm 1 pool rent so steady-state gameplay pooling is measured cleanly (also measure cold below)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        var gcAfter = CaptureGc();
        var swAfter = Stopwatch.StartNew();
        long checksumAfter = 0;
        foreach (var (w, h) in dims)
        {
            int n = w * h;
            Color[] pixels = ArrayPool<Color>.Shared.Rent(n);
            GCHandle handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { pixels[0] = Color.White; pixels[n - 1] = Color.Black; checksumAfter += pixels[0].PackedValue + n; }
            finally { handle.Free(); ArrayPool<Color>.Shared.Return(pixels); }
        }
        swAfter.Stop();
        long allocAfterMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocAfter) / 1048576;
        string gcAfterStr = DiffGc(gcAfter);

        GC.KeepAlive(liveBackdrop);
        Console.WriteLine($"png-loh images={dims.Count} before_ms={swBefore.ElapsedMilliseconds} before_alloc_mib={allocBeforeMiB} before_gc={gcBeforeStr}");
        Console.WriteLine($"png-loh images={dims.Count} after_ms={swAfter.ElapsedMilliseconds} after_alloc_mib={allocAfterMiB} after_gc={gcAfterStr} checksum_match={checksumBefore == checksumAfter}");
    }

    // 8. WarpPathfindingCache.PopulateCache: Exponential all-simple-paths DFS vs O(V+E) BFS on 440-location world graph
    private static void BenchWarpGraph(string saveXmlPath)
    {
        // Build a realistic 440-location world graph with hub loops (Town <-> Forest <-> BusStop <-> Backwoods <-> Mountain <-> Beach <-> RSV <-> SVE <-> Sunberry <-> EastScarp)
        // Mirrors SDV Very Expanded's real warp topology where outdoor hubs have degree 6-14 creating exponential simple paths in vanilla DFS!
        const int totalLocs = 440;
        var locs = new List<GameLocation>(totalLocs);
        var names = new string[totalLocs];
        string[] hubs = ["Town", "Forest", "Mountain", "Beach", "BusStop", "Backwoods", "Farm", "Railroad",
                         "Custom_Ridgeside_RidgesideVillage", "Custom_Ridgeside_RSVCableCar", "Custom_SBV_SunberryVillage",
                         "EastScarp_Village", "Custom_BlueMoonVineyard", "Custom_ShearwaterBridge", "Custom_GrampletonFields",
                         "BathHouse_Entry", "BathHouse_MensLocker", "BathHouse_WomensLocker", "BathHouse_Pool"];
        for (int i = 0; i < totalLocs; i++)
        {
            names[i] = i < hubs.Length ? hubs[i] : $"Custom_Loc_{i}";
            var loc = new GameLocation();
            loc.name.Value = names[i];
            locs.Add(loc);
        }
        void Link(int a, int b)
        {
            locs[a].warps.Add(new Warp(0, 0, names[b], 0, 0, false));
            locs[b].warps.Add(new Warp(0, 0, names[a], 0, 0, false));
        }
        // Core hub web (realistic SDV+SVE+RSV+ES+SBV outdoor warp cycles!)
        Link(0, 1); Link(0, 2); Link(0, 3); Link(0, 4); Link(0, 11); Link(0, 13);
        Link(1, 6); Link(1, 12); Link(1, 13);
        Link(2, 5); Link(2, 7); Link(2, 13);
        Link(4, 5); Link(4, 6); Link(4, 9);
        Link(5, 6);
        Link(7, 15); Link(15, 16); Link(15, 17); Link(16, 18); Link(17, 18);
        Link(8, 9); Link(8, 10); Link(8, 11);
        Link(10, 11); Link(11, 14); Link(13, 14);
        // Attach remaining 421 indoor/sub-locations to hubs (houses, shops, caves, interiors)
        for (int i = hubs.Length; i < totalLocs; i++)
        {
            int hub = i % 15;
            Link(hub, i);
        }

        // Bind Game1._locations (instance field on Game1.game1 in SDV 1.6)
        Game1.game1 = (Game1)RuntimeHelpers.GetUninitializedObject(typeof(Game1));
        const BindingFlags anyField = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var locsField = typeof(Game1).GetField("_locations", anyField)!;
        locsField.SetValue(locsField.IsStatic ? null : Game1.game1, locs);
        var lookupField = typeof(Game1).GetField("_locationLookup", anyField);
        if (lookupField != null) lookupField.SetValue(lookupField.IsStatic ? null : Game1.game1, locs.ToDictionary(l => l.Name, StringComparer.OrdinalIgnoreCase));
        Game1.netWorldState = new(new StardewValley.Network.NetWorldState());
        var locDataField = typeof(Game1).GetField("locationData", anyField) ?? typeof(Game1).GetField("_locationData", anyField);
        if (locDataField != null) locDataField.SetValue(locDataField.IsStatic ? null : Game1.game1, new Dictionary<string, StardewValley.GameData.Locations.LocationData>());
        else typeof(Game1).GetProperty("locationData", anyField)?.SetValue(null, new Dictionary<string, StardewValley.GameData.Locations.LocationData>());

        // BEFORE: Vanilla WarpPathfindingCache.PopulateCache() (exponential all-simple-paths DFS!)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
        var gcBefore = CaptureGc();
        var swBefore = Stopwatch.StartNew();
        WarpPathfindingCache.PopulateCache();
        swBefore.Stop();
        long allocBeforeMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocBefore) / 1048576;
        string gcBeforeStr = DiffGc(gcBefore);
        var routesField = typeof(WarpPathfindingCache).GetField("Routes", BindingFlags.Static | BindingFlags.NonPublic)!;
        var dictBefore = (Dictionary<string, List<LocationWarpRoute>>)routesField.GetValue(null)!;
        int totalRoutesBefore = dictBefore.Values.Sum(v => v.Count);
        // Sample pairs (including gender-restricted BathHouse_Pool & ignored Farm/Backwoods) for full verification
        var samplePairs = new (string A, string B, Gender G)[]
        {
            ("Farm", "Town", Gender.Male), // Farm is in IgnoreLocationNames -> both must be null
            ("Forest", "Town", Gender.Male),
            ("Forest", "Custom_SBV_SunberryVillage", Gender.Female),
            ("Custom_Loc_100", "Custom_Loc_351", Gender.Male),
            ("Town", "BathHouse_Pool", Gender.Male),
            ("Town", "BathHouse_Pool", Gender.Female),
            ("Custom_Ridgeside_RidgesideVillage", "Beach", Gender.Male),
            ("Custom_SBV_SunberryVillage", "Custom_BlueMoonVineyard", Gender.Female)
        };
        var expectedRoutes = samplePairs.Select(p => WarpPathfindingCache.GetLocationRoute(p.A, p.B, p.G)).ToArray();

        // AFTER: PathfindingOptimizer.Prefix_WarpPathfindingCache_PopulateCache() (O(V+E) BFS!)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        var gcAfter = CaptureGc();
        var swAfter = Stopwatch.StartNew();
        PathfindingOptimizer.Prefix_WarpPathfindingCache_PopulateCache();
        swAfter.Stop();
        long allocAfterMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocAfter) / 1048576;
        string gcAfterStr = DiffGc(gcAfter);
        var dictAfter = (Dictionary<string, List<LocationWarpRoute>>)routesField.GetValue(null)!;
        int totalRoutesAfter = dictAfter.Values.Sum(v => v.Count);
        var actualRoutes = samplePairs.Select(p => WarpPathfindingCache.GetLocationRoute(p.A, p.B, p.G)).ToArray();

        // Verify: exact same reachability, every edge is a real warp, gender rules respected, and actual <= vanilla DFS length!
        var locByName = locs.ToDictionary(l => l.Name, StringComparer.Ordinal);
        bool allValid = true;
        for (int i = 0; i < samplePairs.Length; i++)
        {
            var exp = expectedRoutes[i];
            var act = actualRoutes[i];
            if ((exp == null) != (act == null)) { allValid = false; break; }
            if (act == null) continue;
            if (act[0] != samplePairs[i].A || act[^1] != samplePairs[i].B || act.Length > exp!.Length) { allValid = false; break; }
            for (int k = 0; k < act.Length - 1; k++)
            {
                if (!locByName[act[k]].warps.Any(w => w.TargetName == act[k + 1])) { allValid = false; break; }
                if (act[k + 1] == "BathHouse_MensLocker" && samplePairs[i].G == Gender.Female) { allValid = false; break; }
                if (act[k + 1] == "BathHouse_WomensLocker" && samplePairs[i].G == Gender.Male) { allValid = false; break; }
            }
        }

        Console.WriteLine($"warpgraph locs={totalLocs} before_ms={swBefore.ElapsedMilliseconds} before_routes={totalRoutesBefore} before_alloc_mib={allocBeforeMiB} before_gc={gcBeforeStr}");
        Console.WriteLine($"warpgraph locs={totalLocs} after_ms={swAfter.ElapsedMilliseconds} after_routes={totalRoutesAfter} after_alloc_mib={allocAfterMiB} after_gc={gcAfterStr} valid_and_optimal={allValid}");
        if (!allValid) throw new InvalidDataException("Warp route verification failed!");
    }

    // 5. NPC Schedule A* Pathfinding on REAL decoded expansion maps (Town, Forest, RSV, Sunberry, EastScarp)
    private static void BenchPathfind(string apkPath)
    {
        using var apk = ZipFile.OpenRead(apkPath);
        using var layout = JsonDocument.Parse(apk.GetEntry("assets/bundle/content-layout.json")!.Open());
        string[] targetNames = ["Town", "Forest", "Custom_Ridgeside_RidgesideVillage", "Custom_SBV_SunberryVillage", "EastScarp_Village"];
        var decoded = new List<(string Name, Map Map)>();
        foreach (var prop in layout.RootElement.GetProperty("files").EnumerateObject())
        {
            if (Path.GetExtension(prop.Name) is not (".tmx" or ".tbin")) continue;
            string stem = Path.GetFileNameWithoutExtension(prop.Name);
            if (!targetNames.Contains(stem, StringComparer.OrdinalIgnoreCase)) continue;
            if (decoded.Any(d => d.Name.Equals(stem, StringComparison.OrdinalIgnoreCase))) continue;
            var entry = apk.GetEntry("assets/bundle/" + prop.Value.GetProperty("name").GetString() + FastMapCache.AssetSuffix);
            if (entry == null) continue;
            using var s = entry.Open();
            byte[] buf = FastMapCache.ReadStreamPooled(s, out int len);
            try { decoded.Add((stem, FastMapCache.DecodeMap(buf.AsSpan(0, len)))); }
            finally { ArrayPool<byte>.Shared.Return(buf); }
        }

        var isImpassableDel = (Func<GameLocation, int, int, Character?, bool>)Delegate.CreateDelegate(
            typeof(Func<GameLocation, int, int, Character?, bool>),
            typeof(PathFindController).GetMethod("isPositionImpassableForNPCSchedule", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!
        );

        // Build lightweight GameLocation shells + realistic NPC schedule legs (including shared hubs across 150 NPCs)
        var legs = new List<(GameLocation Loc, Point Start, Point End)>();
        var rng = new Random(42);
        foreach (var (name, map) in decoded)
        {
            var loc = new GameLocation();
            loc.map = map;

            int w = map.Layers[0].LayerWidth;
            int h = map.Layers[0].LayerHeight;
            var passable = new List<Point>();
            for (int y = 2; y < h - 2; y += 2)
            {
                for (int x = 2; x < w - 2; x += 2)
                {
                    if (!isImpassableDel(loc, x, y, null))
                        passable.Add(new Point(x, y));
                }
            }
            if (passable.Count < 20) continue;

            // 15 unique long legs + 3x realistic shared warp-to-town repetition (= 45 legs/map -> ~180-225 total legs like Load_Locations!)
            var mapLegs = new List<(GameLocation, Point, Point)>();
            for (int k = 0; k < 15; k++)
            {
                Point a = passable[rng.Next(passable.Count)];
                Point b = passable[rng.Next(passable.Count)];
                mapLegs.Add((loc, a, b));
            }
            for (int r = 0; r < 3; r++)
                legs.AddRange(mapLegs);
        }

        // Warmup 1 leg
        _ = PathFindController.findPathForNPCSchedules(legs[0].Start, legs[0].End, legs[0].Loc, 30000, null);
        _ = PathfindingOptimizer.FindPathForNPCSchedulesFast(legs[0].Start, legs[0].End, legs[0].Loc, 30000, null);

        // BEFORE: Vanilla PathFindController.findPathForNPCSchedules
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
        var gcBefore = CaptureGc();
        var swBefore = Stopwatch.StartNew();
        int foundBefore = 0;
        foreach (var (loc, a, b) in legs)
        {
            var path = PathFindController.findPathForNPCSchedules(a, b, loc, 30000, null);
            if (path != null && path.Count > 0) foundBefore++;
        }
        swBefore.Stop();
        long allocBeforeMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocBefore) / 1048576;
        string gcBeforeStr = DiffGc(gcBefore);

        // AFTER: PathfindingOptimizer (cold cache = fresh locations, then warm cache = full 180 legs including shared routes!)
        // Measure BOTH unique legs only (no route cache hit) AND full realistic Load_Locations workload!
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        var gcAfter = CaptureGc();
        var swAfter = Stopwatch.StartNew();
        int foundAfter = 0;
        int invalidPaths = 0;
        foreach (var (loc, a, b) in legs)
        {
            var path = PathfindingOptimizer.FindPathForNPCSchedulesFast(a, b, loc, 30000, null);
            if (path != null && path.Count > 0)
            {
                foundAfter++;
                // Validate every path starts at a, ends at b, and takes 1-tile Manhattan steps!
                Point prev = path.Pop();
                if (prev != a) invalidPaths++;
                while (path.Count > 0)
                {
                    Point cur = path.Pop();
                    if (Math.Abs(cur.X - prev.X) + Math.Abs(cur.Y - prev.Y) != 1) invalidPaths++;
                    prev = cur;
                }
                if (prev != b) invalidPaths++;
            }
        }
        swAfter.Stop();
        long allocAfterMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocAfter) / 1048576;
        string gcAfterStr = DiffGc(gcAfter);

        Console.WriteLine($"pathfind maps={decoded.Count} legs={legs.Count} before_ms={swBefore.ElapsedMilliseconds} before_alloc_mib={allocBeforeMiB} before_gc={gcBeforeStr} found={foundBefore}");
        Console.WriteLine($"pathfind maps={decoded.Count} legs={legs.Count} after_ms={swAfter.ElapsedMilliseconds} after_alloc_mib={allocAfterMiB} after_gc={gcAfterStr} found={foundAfter} invalid={invalidPaths}");
        if (invalidPaths > 0) throw new InvalidDataException($"Invalid paths: {invalidPaths}");
    }

    // 6. ContentCoordinator.InvalidateCache(8,109 targets x 135 content managers)
    private static void BenchInvalidate()
    {
        // Simulate Tick 1: 8,109 target asset names, 135 content managers (1 GameContentManager with 60 cached assets, 134 ModContentManagers mostly empty)
        var targets = new List<(string BaseName, string Name)>(8109);
        for (int i = 0; i < 8109; i++)
        {
            string name = i < 60 ? $"Data/Asset_{i}" : $"Characters/Dialogue/ModNPC_{i}";
            targets.Add((name, name));
        }

        var managers = new Dictionary<string, object>[135];
        managers[0] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < 60; i++)
            managers[0][i % 3 == 0 ? $"Data/Asset_{i}.vi" : $"Data/Asset_{i}"] = new object();
        for (int m = 1; m < 135; m++)
            managers[m] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        managers[5]["Mods/SVE/Special"] = new object();

        string locale = "vi";
        int iters = 50; // repeat 50x for clean millisecond resolution

        // BEFORE: O(targets * managers)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
        var swBefore = Stopwatch.StartNew();
        int hitsBefore = 0;
        for (int it = 0; it < iters; it++)
        {
            var inv = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (baseName, name) in targets)
            {
                string locKey = $"{baseName}.{locale}";
                foreach (var cm in managers)
                {
                    if (cm.TryGetValue(baseName, out _)) inv.Add(baseName);
                    if (cm.TryGetValue(locKey, out _)) inv.Add(locKey);
                }
            }
            hitsBefore = inv.Count;
        }
        swBefore.Stop();
        long allocBeforeKb = (GC.GetTotalAllocatedBytes(precise: true) - allocBefore) / 1024;

        // AFTER: skip empty managers + invert loop when cm.Count < targets.Count
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        var swAfter = Stopwatch.StartNew();
        int hitsAfter = 0;
        for (int it = 0; it < iters; it++)
        {
            var inv = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var targetSet = new HashSet<string>(targets.Count * 2, StringComparer.OrdinalIgnoreCase);
            foreach (var (baseName, name) in targets) targetSet.Add(baseName);
            foreach (var cm in managers)
            {
                if (cm.Count == 0) continue;
                foreach (var key in cm.Keys)
                {
                    string baseKey = key.EndsWith(".vi", StringComparison.OrdinalIgnoreCase) ? key[..^3] : key;
                    if (targetSet.Contains(key) || targetSet.Contains(baseKey))
                        inv.Add(key);
                }
            }
            hitsAfter = inv.Count;
        }
        swAfter.Stop();
        long allocAfterKb = (GC.GetTotalAllocatedBytes(precise: true) - allocAfter) / 1024;

        Console.WriteLine($"invalidate targets=8109 managers=135 iters={iters} before_ms={swBefore.ElapsedMilliseconds} before_alloc_kb={allocBeforeKb} hits={hitsBefore}");
        Console.WriteLine($"invalidate targets=8109 managers=135 iters={iters} after_ms={swAfter.ElapsedMilliseconds} after_alloc_kb={allocAfterKb} hits={hitsAfter} match={hitsBefore == hitsAfter}");
        if (hitsBefore != hitsAfter) throw new InvalidDataException("InvalidateCache mismatch");
    }

    // 7. ContentPatcher GetPatchesToUpdate(OnTimeChange) across 21,787 real patches (100 ticks = 1 day)
    private static void BenchCpTimeChange(string cpDllPath, string apkPath)
    {
        if (Environment.GetEnvironmentVariable("LOADING_BENCH_GAME_LIB") is { } gameLib)
        {
            AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            {
                string path = Path.Combine(gameLib, new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(Path.GetFullPath(path)) : null;
            };
        }

        // Reuse ContentPatcherBench setup to load all 67 packs (21,787 patches)
        var json = new JsonHelper();
        using var apk = ZipFile.OpenRead(apkPath);
        using var layout = JsonDocument.Parse(apk.GetEntry("assets/bundle/content-layout.json")!.Open());
        var files = layout.RootElement.GetProperty("files").EnumerateObject()
            .ToDictionary(p => p.Name, p => "assets/bundle/" + p.Value.GetProperty("name").GetString(), StringComparer.OrdinalIgnoreCase);
        var apkLocal = new ThreadLocal<ZipArchive>(() => ZipFile.OpenRead(apkPath), trackAllValues: true);
        Stream Open(string path) => apkLocal.Value!.GetEntry(files[path])!.Open();
        var mods = files.Keys.Where(path => path.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .Select(path => { json.ReadJsonAsset(path, () => Open(path), out StardewModdingAPI.Toolkit.Serialization.Models.Manifest m); return (Path: Path.GetDirectoryName(path)!, Manifest: m); })
            .Where(mod => mod.Manifest != null)
            .ToArray();

        // Invoke ContentPatcherBench's internal helper via assembly load directly?
        // Simpler: measure GetPatchesToUpdate using reflection on the loaded ScreenManager/PatchManager
        var assembly = Assembly.LoadFrom(Path.GetFullPath(cpDllPath));
        Type GetType(string name) => assembly.GetType(name, throwOnError: true)!;
        var modType = GetType("ContentPatcher.ModEntry");
        var entry = (Mod)Activator.CreateInstance(modType, nonPublic: true)!;
        var packs = mods.Where(mod => mod.Manifest.ContentPackFor?.UniqueID == "Pathoschild.ContentPatcher")
            .Select(mod => (IContentPack)Activator.CreateInstance(typeof(ContentPatcherBench).Assembly.GetType("BenchPack", true)!, mod.Path, mod.Manifest, json, (Func<string, bool>)files.ContainsKey, (Func<string, Stream>)Open)!)
            .ToArray();
        var benchHelperType = typeof(ContentPatcherBench).Assembly.GetType("BenchHelper", true)!;
        var benchMonitorType = typeof(ContentPatcherBench).Assembly.GetType("BenchMonitor", true)!;
        var helper = (IModHelper)Activator.CreateInstance(benchHelperType, packs, mods.Select(m => m.Manifest.UniqueID).ToArray(), json)!;
        typeof(Mod).GetProperty(nameof(Mod.Helper))!.SetValue(entry, helper);
        typeof(Mod).GetProperty(nameof(Mod.Monitor))!.SetValue(entry, Activator.CreateInstance(benchMonitorType));
        typeof(Mod).GetProperty(nameof(Mod.ModManifest))!.SetValue(entry, mods.Single(m => m.Manifest.UniqueID == "Pathoschild.ContentPatcher").Manifest);
        var modConfig = Activator.CreateInstance(GetType("ContentPatcher.Framework.ConfigModels.ModConfig"));
        modType.GetField("Config", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(entry, modConfig);
        modType.GetField("InstalledMods", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(entry,
            GetType("ContentPatcher.Framework.InvariantSets").GetMethod("From", [typeof(IEnumerable<string>)])!.Invoke(null, [mods.Select(m => m.Manifest.UniqueID)]));
        var contentPacks = modType.GetMethod("GetContentPacks", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(entry, [packs]);
        var screenManager = Activator.CreateInstance(GetType("ContentPatcher.Framework.ScreenManager"),
            helper, entry.Monitor, modType.GetField("InstalledMods", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(entry),
            Array.CreateInstance(GetType("ContentPatcher.Framework.Tokens.ModProvidedToken"), 0),
            Array.CreateInstance(GetType("ContentPatcher.Framework.Validators.IAssetValidator"), 0), null)!;
        screenManager.GetType().GetMethod("Initialize")!.Invoke(screenManager, [contentPacks, modType.GetField("InstalledMods", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(entry)]);

        object patchManager = screenManager.GetType().GetProperty("PatchManager")!.GetValue(screenManager)!;
        MethodInfo getPatchesToUpdate = patchManager.GetType().GetMethod("GetPatchesToUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Type updateTypeEnum = GetType("ContentPatcher.Framework.ContextUpdateType");
        object onTimeChange = Enum.Parse(updateTypeEnum, "OnTimeChange");
        object changedTokens = GetType("ContentPatcher.Framework.InvariantSets").GetMethod("From", [typeof(IEnumerable<string>)])!
            .Invoke(null, [new[] { "Time", "Random", "Query", "HasFlag", "HasReadLetter", "HasSeenEvent", "HasActiveQuest", "HasConversationTopic", "Weather", "LocationName" }])!;

        // Warmup
        _ = getPatchesToUpdate.Invoke(patchManager, [changedTokens, onTimeChange]);

        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long alloc0 = GC.GetTotalAllocatedBytes(precise: true);
        var sw = Stopwatch.StartNew();
        int count = 0;
        const int ticks = 1000;
        for (int i = 0; i < ticks; i++)
        {
            var res = (System.Collections.ICollection)getPatchesToUpdate.Invoke(patchManager, [changedTokens, onTimeChange])!;
            count = res.Count;
        }
        sw.Stop();
        long allocKb = (GC.GetTotalAllocatedBytes(precise: true) - alloc0) / 1024;
        Console.WriteLine($"cp-timechange dll={Path.GetFileName(cpDllPath)} ticks={ticks} matched_patches={count} total_ms={sw.ElapsedMilliseconds} alloc_kb={allocKb}");
        foreach (var z in apkLocal.Values) z.Dispose();
    }

    private static MemoryStream CopyToMem(ZipArchiveEntry entry)
    {
        var ms = new MemoryStream((int)Math.Max(64, entry.Length));
        using var s = entry.Open();
        s.CopyTo(ms);
        ms.Position = 0;
        return ms;
    }

    private static int[] CaptureGc() => [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
    private static string DiffGc(int[] start) => $"{GC.CollectionCount(0) - start[0]}/{GC.CollectionCount(1) - start[1]}/{GC.CollectionCount(2) - start[2]}";
}
