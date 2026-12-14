using System.Buffers;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StardewModdingAPI.Mobile.Optimizer;

internal static partial class FastMapCache
{
    // A proxy workload only. CP conditions may resolve to a different file than its asset name.
    internal static void Replay(string apkPath, string trace, bool verify = false)
    {
        using var apk = ZipFile.OpenRead(apkPath);
        using var layout = JsonDocument.Parse(apk.GetEntry("assets/bundle/content-layout.json").Open());
        var files = layout.RootElement.GetProperty("files").EnumerateObject()
            .Where(p => Path.GetExtension(p.Name) is ".tmx" or ".tbin")
            .ToLookup(p => Path.GetFileNameWithoutExtension(p.Name), p => p.Value.GetProperty("name").GetString(), StringComparer.OrdinalIgnoreCase);
        var lines = File.ReadAllLines(trace);
        int start = Array.FindLastIndex(lines, l => l.Contains("Starting Task On Background id: 'Load_LoadForNewGame'"));
        if (start < 0) throw new InvalidDataException("No world load in trace");
        int end = Array.FindIndex(lines, start, l => l.Contains("Completed Task On Background id: Load_LoadForNewGame"));
        if (end < 0) throw new InvalidDataException("Incomplete world load");
        var names = lines[start..end].Select(l => Regex.Match(l, "loaded asset 'Maps/([^']+)'"))
            .Where(m => m.Success).Select(m => m.Groups[1].Value).ToArray();
        var entries = names.Where(name => files[name].Count() == 1)
            .Select(name => apk.GetEntry("assets/bundle/" + files[name].Single() + AssetSuffix))
            .Where(entry => entry != null).ToArray();
        if (entries.Length == 0) throw new InvalidDataException("No matching maps");
        int layers = 0;
        long alloc = GC.GetTotalAllocatedBytes(precise: true);
        var gc = Enumerable.Range(0, 3).Select(GC.CollectionCount).ToArray();
        var timer = Stopwatch.StartNew();
        var maps = new List<xTile.Map>(entries.Length);
        foreach (var entry in entries)
        {
            using var input = entry.Open();
            byte[] rented = ReadStreamPooled(input, out int length);
            try
            {
                var map = DecodeMap(rented.AsSpan(0, length));
                maps.Add(map);
                layers += map.Layers.Count;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
        timer.Stop();
        long allocMiB = (GC.GetTotalAllocatedBytes(precise: true) - alloc) / 1048576;
        string gcSummary = string.Join('/', gc.Select((v, g) => GC.CollectionCount(g) - v));
        long peakMiB = Process.GetCurrentProcess().PeakWorkingSet64 / 1048576;
        if (verify)
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "svve-map-verify-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                int mismatch = 0;
                for (int i = 0; i < entries.Length; i++)
                {
                    using var origStream = entries[i].Open();
                    using var origMs = new MemoryStream();
                    origStream.CopyTo(origMs);
                    string tmpFile = Path.Combine(tmpDir, $"{i}.xmap");
                    WriteMapAtomic(tmpFile, maps[i]);
                    byte[] reencoded = File.ReadAllBytes(tmpFile);
                    if (!origMs.ToArray().AsSpan().SequenceEqual(reencoded))
                        mismatch++;
                }
                Console.WriteLine($"verify mismatch={mismatch}/{entries.Length}");
                if (mismatch > 0)
                    throw new InvalidDataException($"Map round-trip mismatch: {mismatch}/{entries.Length}");
            }
            finally
            {
                try { Directory.Delete(tmpDir, recursive: true); } catch { }
            }
        }
        GC.KeepAlive(maps);
        Console.WriteLine($"matches={maps.Count}/{names.Length} layers={layers} ms={timer.ElapsedMilliseconds} alloc={allocMiB} gc={gcSummary} peak={peakMiB}");
    }
}
