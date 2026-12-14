#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;

namespace StardewModdingAPI.Mobile.Optimizer;

internal static class DeepLoadProfiler
{
    public static readonly bool Enabled = InitEnabled();

    private static bool InitEnabled()
    {
        try
        {
            string marker = System.IO.Path.Combine(StardewModdingAPI.EarlyConstants.ExternalFilesDir, "enable-load-profile");
            return System.IO.File.Exists(marker);
        }
        catch
        {
            return false;
        }
    }

    private static readonly ConcurrentDictionary<string, long> ModEntryTicks = new();
    private static readonly ConcurrentDictionary<string, long> EventHandlerTicks = new();
    private static readonly ConcurrentDictionary<string, (long Count, long LoaderTicks, long RawTicks, long EditorTicks)> AssetPrefixStats = new();
    private static readonly ConcurrentDictionary<string, long> ImagePrefixTicks = new();
    private static readonly ConcurrentDictionary<string, int> ImagePrefixCounts = new();
    private static readonly ConcurrentDictionary<string, long> SlowMaps = new();

    private static readonly ConcurrentDictionary<string, (long Count, long Ticks, long Bytes)> LoadStages = new();
    private static int UniqueMapPaths;
    private static int PendingAtCancel;

    public static void RecordMapUsage(int unique, int pending)
    {
        UniqueMapPaths = unique;
        PendingAtCancel = pending;
    }

    public static void RecordLoadStage(string stage, long start, long bytes = 0)
    {
        long ticks = Stopwatch.GetTimestamp() - start;
        LoadStages.AddOrUpdate(stage, (1, ticks, bytes),
            (_, old) => (old.Count + 1, old.Ticks + ticks, old.Bytes + bytes));
    }

    private static long MapLoadCount;
    private static long MapGetFileTicks;
    private static long MapFormatTicks;
    private static long MapFixTilesheetTicks;
    private static long ModTrackAssetTicks;

    private static long ImageLoadCount;
    private static long ImageDecodeTicks;
    private static long ImageUploadTicks;

    private static long LogWriteCount;
    private static long LogWriteTicks;

    private static double ToMs(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    public static void RecordModEntry(string modName, long ticks)
    {
        if (!Enabled) return;
        ModEntryTicks.AddOrUpdate(modName, ticks, (_, old) => old + ticks);
    }

    public static void RecordEventHandler(string eventName, string modName, long ticks)
    {
        if (!Enabled) return;
        string key = $"{eventName}::{modName}";
        EventHandlerTicks.AddOrUpdate(key, ticks, (_, old) => old + ticks);
    }

    public static void RecordMapLoad(string assetName, long formatTicks, long fixTicks)
    {
        if (!Enabled) return;
        Interlocked.Increment(ref MapLoadCount);
        Interlocked.Add(ref MapFormatTicks, formatTicks);
        Interlocked.Add(ref MapFixTilesheetTicks, fixTicks);
        SlowMaps[assetName] = formatTicks + fixTicks;
    }

    public static void RecordImageLoad(string assetName, long decodeTicks, long uploadTicks)
    {
        if (!Enabled) return;
        Interlocked.Increment(ref ImageLoadCount);
        Interlocked.Add(ref ImageDecodeTicks, decodeTicks);
        Interlocked.Add(ref ImageUploadTicks, uploadTicks);
        int slash = assetName.IndexOfAny(new[] { '/', '\\' });
        string prefix = slash > 0 ? assetName[..slash] : "(root)";
        ImagePrefixTicks.AddOrUpdate(prefix, decodeTicks + uploadTicks, (_, old) => old + decodeTicks + uploadTicks);
        ImagePrefixCounts.AddOrUpdate(prefix, 1, (_, old) => old + 1);
    }

    public static void RecordModContentOverhead(long getFileTicks, long trackAssetTicks)
    {
        if (!Enabled) return;
        Interlocked.Add(ref MapGetFileTicks, getFileTicks);
        Interlocked.Add(ref ModTrackAssetTicks, trackAssetTicks);
    }

    public static void RecordAssetExact(string assetName, long loaderTicks, long rawTicks, long editorTicks)
    {
        if (!Enabled) return;
        int slash = assetName.IndexOfAny(new[] { '/', '\\' });
        string prefix = slash > 0 ? assetName[..slash] : "(root)";
        AssetPrefixStats.AddOrUpdate(
            prefix,
            (1, loaderTicks, rawTicks, editorTicks),
            (_, old) => (old.Count + 1, old.LoaderTicks + loaderTicks, old.RawTicks + rawTicks, old.EditorTicks + editorTicks)
        );
    }

    public static void RecordLogWrite(long ticks)
    {
        if (!Enabled) return;
        Interlocked.Increment(ref LogWriteCount);
        Interlocked.Add(ref LogWriteTicks, ticks);
    }

    public static void DumpAndReset(IMonitor monitor, string phaseName, long jsonCalls, long jsonTicks, long jsonPreloadedHits)
    {
        if (!Enabled) return;

        var sb = new StringBuilder();
        sb.AppendLine($"========== DEEP PROFILE: {phaseName} ==========");

        if (phaseName == "BOOT_TO_TITLE")
        {
            try
            {
                var aotLibs = new SortedSet<string>(StringComparer.Ordinal);
                foreach (string line in System.IO.File.ReadLines("/proc/self/maps"))
                {
                    int idx = line.IndexOf("libaot-", StringComparison.Ordinal);
                    if (idx >= 0)
                    {
                        int end = line.IndexOf(".so", idx, StringComparison.Ordinal);
                        if (end > idx)
                            aotLibs.Add(line.Substring(idx, end - idx + 3));
                    }
                }
                sb.AppendLine($"[AOT] Mapped {aotLibs.Count} libaot-*.so: {string.Join(", ", aotLibs.Take(8))}{(aotLibs.Count > 8 ? "..." : "")}");
            }
            catch { }
        }

        if (ModEntryTicks.Count > 0)
        {
            double totalEntry = ToMs(ModEntryTicks.Values.Sum());
            sb.AppendLine($"[Mod.Entry] Total={totalEntry:F1}ms across {ModEntryTicks.Count} mods. Top 15:");
            foreach (var kv in ModEntryTicks.OrderByDescending(p => p.Value).Take(15))
                sb.AppendLine($"   {ToMs(kv.Value),7:F1}ms  {kv.Key}");
        }

        if (EventHandlerTicks.Count > 0)
        {
            var byEvent = EventHandlerTicks
                .GroupBy(kv => kv.Key.Split("::")[0])
                .OrderByDescending(g => g.Sum(x => x.Value));
            foreach (var g in byEvent)
            {
                double totalEv = ToMs(g.Sum(x => x.Value));
                sb.AppendLine($"[Event:{g.Key}] Total={totalEv:F1}ms. Top 10:");
                foreach (var kv in g.OrderByDescending(x => x.Value).Take(10))
                {
                    if (ToMs(kv.Value) < 15.0) break;
                    sb.AppendLine($"   {ToMs(kv.Value),7:F1}ms  {kv.Key.Split("::")[1]}");
                }
            }
        }

        sb.AppendLine($"[JsonHelper] Calls={jsonCalls}, PreloadedHits={jsonPreloadedHits}, Total={ToMs(jsonTicks):F1}ms");
        sb.AppendLine($"[LogFile] Writes={Interlocked.Read(ref LogWriteCount)}, Total={ToMs(Interlocked.Read(ref LogWriteTicks)):F1}ms");
        sb.AppendLine($"[ModContent.LoadMap] Count={Interlocked.Read(ref MapLoadCount)}, TMXFormat={ToMs(Interlocked.Read(ref MapFormatTicks)):F1}ms, FixTilesheets={ToMs(Interlocked.Read(ref MapFixTilesheetTicks)):F1}ms, AllModGetFile={ToMs(Interlocked.Read(ref MapGetFileTicks)):F1}ms, AllModTrack={ToMs(Interlocked.Read(ref ModTrackAssetTicks)):F1}ms, MapCacheHits={Interlocked.Exchange(ref FastMapCache.CacheHits, 0)}, PreloadHits={Interlocked.Exchange(ref FastMapCache.PreloadHits, 0)}, Misses={Interlocked.Exchange(ref FastMapCache.CacheMisses, 0)}");
        if (!LoadStages.IsEmpty)
        {
            sb.AppendLine($"[Loading stages] unique world paths={UniqueMapPaths}, unclaimed at cancel={PendingAtCancel}. Overlapping times, including preload workers:");
            foreach (var (stage, stats) in LoadStages.OrderByDescending(pair => pair.Value.Ticks))
                sb.AppendLine($"   {stage} n={stats.Count} total={ToMs(stats.Ticks):F1}ms bytes={stats.Bytes}");
            LoadStages.Clear();
            UniqueMapPaths = PendingAtCancel = 0;
        }
        if (SlowMaps.Count > 0)
        {
            sb.AppendLine("   Top 10 slowest LoadMap:");
            foreach (var kv in SlowMaps.OrderByDescending(p => p.Value).Take(10))
                sb.AppendLine($"   {ToMs(kv.Value),7:F1}ms  {kv.Key}");
        }
        sb.AppendLine($"[ModContent.LoadImage] Count={Interlocked.Read(ref ImageLoadCount)}, Decode={ToMs(Interlocked.Read(ref ImageDecodeTicks)):F1}ms, GpuUpload={ToMs(Interlocked.Read(ref ImageUploadTicks)):F1}ms");
        if (ImagePrefixTicks.Count > 0)
        {
            sb.AppendLine("   Top 8 Image prefixes:");
            foreach (var kv in ImagePrefixTicks.OrderByDescending(p => p.Value).Take(8))
                sb.AppendLine($"   {ToMs(kv.Value),7:F1}ms  n={ImagePrefixCounts.GetValueOrDefault(kv.Key),4}  {kv.Key}");
        }

        if (AssetPrefixStats.Count > 0)
        {
            sb.AppendLine("[GameContent.LoadExact by Prefix] (Count | Loader | RawLoad | Editors | Total):");
            foreach (var kv in AssetPrefixStats.OrderByDescending(p => p.Value.LoaderTicks + p.Value.RawTicks + p.Value.EditorTicks).Take(12))
            {
                var v = kv.Value;
                double l = ToMs(v.LoaderTicks), r = ToMs(v.RawTicks), e = ToMs(v.EditorTicks);
                sb.AppendLine($"   {kv.Key,-18} n={v.Count,4} | L={l,7:F1}ms | R={r,7:F1}ms | E={e,7:F1}ms | Tot={l + r + e,7:F1}ms");
            }
        }

        sb.AppendLine($"========== END DEEP PROFILE: {phaseName} ==========");
        monitor.Log(sb.ToString(), LogLevel.Info);

        // reset
        ModEntryTicks.Clear();
        EventHandlerTicks.Clear();
        AssetPrefixStats.Clear();
        ImagePrefixTicks.Clear();
        ImagePrefixCounts.Clear();
        SlowMaps.Clear();
        Interlocked.Exchange(ref MapLoadCount, 0);
        Interlocked.Exchange(ref MapGetFileTicks, 0);
        Interlocked.Exchange(ref ModTrackAssetTicks, 0);
        Interlocked.Exchange(ref MapFormatTicks, 0);
        Interlocked.Exchange(ref MapFixTilesheetTicks, 0);
        Interlocked.Exchange(ref ImageLoadCount, 0);
        Interlocked.Exchange(ref ImageDecodeTicks, 0);
        Interlocked.Exchange(ref ImageUploadTicks, 0);
        Interlocked.Exchange(ref LogWriteCount, 0);
        Interlocked.Exchange(ref LogWriteTicks, 0);
    }
}
#endif
