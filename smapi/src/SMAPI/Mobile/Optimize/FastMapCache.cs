#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using xTile;
using xTile.Format;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Binary disk cache + parallel background pre-deserializer for parsed <see cref="Map"/> instances
/// (both <c>.tmx</c> and <c>.tbin</c>).
/// <list type="bullet">
/// <item>Stores compact RLE-encoded binary maps in internal flash (<c>CacheDir/smapi-map-cache-v1</c>), keyed by path/size/mtime.</item>
/// <item>Reads via a tight <see cref="SpanReader"/> using <see cref="System.Buffers.Binary.BinaryPrimitives"/> (no stream/BinaryReader overhead).</item>
/// <item>When <c>Load_ReadSave</c> begins, pre-deserializes the previous save's maps in parallel across worker cores while
///       core 0 parses the XML save file, turning <c>Load_LoadForNewGame</c> map loads into O(1) dictionary pops.</item>
/// </list>
/// </summary>
internal static partial class FastMapCache
{
    private static readonly Lazy<string?> CacheDir = new(InitCacheDir);
    private static volatile ConcurrentDictionary<string, Lazy<Map?>> PreloadedMaps = new(StringComparer.Ordinal);
    private static readonly ConcurrentQueue<string> RequestOrder = new();
    private static readonly object TmxLock = new();
    private static readonly ConcurrentDictionary<string, string> ObservedSourceToCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<(string FullName, long Length, long Ticks), string> SessionCachePathMemo = new();
    private static CancellationTokenSource? PreloadCts;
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

    /// <summary>Decode only maps requested last time, in first-use order. Never parse raw TMX speculatively.</summary>
    public static void StartParallelPreload(bool lowPriority = false)
    {
        if (Interlocked.CompareExchange(ref PreloadStartedFlag, 1, 0) != 0)
            return;

        var pending = PreloadedMaps;
        var cts = new CancellationTokenSource();
        PreloadCts = cts;
        var ct = cts.Token;
        _ = Task.Run(() =>
        {
            try
            {
                string? manifest = GetManifestPath();
                if (manifest == null || !File.Exists(manifest))
                {
                    Interlocked.Exchange(ref PreloadStartedFlag, 0);
                    return;
                }

                string[] lines = File.ReadAllLines(manifest);
                if (lines.Length == 0)
                {
                    Interlocked.Exchange(ref PreloadStartedFlag, 0);
                    return;
                }

                int workers = Math.Clamp(Environment.ProcessorCount / 2, 1, lowPriority ? 2 : 3);
                int nextIndex = -1;
                Task[] tasks = new Task[Math.Min(workers, lines.Length)];
                for (int w = 0; w < tasks.Length; w++)
                {
                    tasks[w] = Task.Run(() =>
                    {
                        while (!ct.IsCancellationRequested)
                        {
                            int idx = Interlocked.Increment(ref nextIndex);
                            if (idx >= lines.Length)
                                break;

                            string line = lines[idx];
                            int separator = line.IndexOf('|');
                            if (separator <= 0)
                                continue;

                            try
                            {
                                string path = line[..separator];
                                if (!ApkContent.Exists(path))
                                    continue;

                                // Recompute after updates. A saved cache path may belong to an older APK.
                                string key = GetCachePath(CacheDir.Value!, new FileInfo(path));
                                var entry = new Lazy<Map?>(() => ReadCachedMap(path, key));
                                if (pending.TryAdd(key, entry))
                                    _ = entry.Value;
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine(ex);
                            }
                        }
                    }, ct);
                }
                Task.WaitAll(tasks, ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        });
    }

    private static Map? ReadCachedMap(string path, string key)
    {
        // Fast path: 1,526/1,527 streamed APK maps have a precompiled .v1.xmap sidecar.
        // Check APK inventory in-memory first to avoid 556 flash File.Exists() syscalls.
        if (ApkContent.TryGet(path, out var asset))
        {
            byte[]? rented = null;
            try
            {
                long start = DeepLoadProfiler.Enabled ? Stopwatch.GetTimestamp() : 0;
                using var input = ApkContent.OpenRead(asset with { Name = asset.Name + AssetSuffix });
                rented = ReadStreamPooled(input, out int length);
                if (DeepLoadProfiler.Enabled)
                {
                    DeepLoadProfiler.RecordLoadStage("apk+inflate", start, length);
                    start = Stopwatch.GetTimestamp();
                }
                Map map = DecodeMap(rented.AsSpan(0, length));
                if (DeepLoadProfiler.Enabled)
                    DeepLoadProfiler.RecordLoadStage("apk-decode", start);
                return map;
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            finally
            {
                if (rented != null)
                    System.Buffers.ArrayPool<byte>.Shared.Return(rented);
            }
        }

        if (File.Exists(key))
        {
            try
            {
                long start = DeepLoadProfiler.Enabled ? Stopwatch.GetTimestamp() : 0;
                Map disk = ReadMapFast(key);
                if (DeepLoadProfiler.Enabled)
                    DeepLoadProfiler.RecordLoadStage("disk+decode", start);
                return disk;
            }
            catch { try { File.Delete(key); } catch { } }
        }

        return null;
    }

    public static void OnLoadForNewGameStarted()
    {
        ObservedSourceToCache.Clear();
        RequestOrder.Clear();
        RecordingForNewGame = true;
    }

    public static void OnLoadForNewGameCompleted()
    {
        RecordingForNewGame = false;
        if (DeepLoadProfiler.Enabled)
            DeepLoadProfiler.RecordMapUsage(ObservedSourceToCache.Count, PreloadedMaps.Count);
        CancelAndClearPreloaded();

        try
        {
            string? manifestPath = GetManifestPath();
            if (manifestPath != null && ObservedSourceToCache.Count > 0)
            {
                string tmp = manifestPath + ".tmp";
                File.WriteAllLines(tmp, RequestOrder);
                File.Move(tmp, manifestPath, overwrite: true);
            }
        }
        catch
        {
            // Non-fatal
        }
        ObservedSourceToCache.Clear();
        RequestOrder.Clear();
    }

    private static void CancelAndClearPreloaded()
    {
        try { PreloadCts?.Cancel(); } catch { }
        PreloadCts = null;
        PreloadedMaps = new(StringComparer.Ordinal);
        Interlocked.Exchange(ref PreloadStartedFlag, 0);
    }

    public static Map LoadMap(FileInfo file)
    {
        string ext = file.Extension;
        if (!ext.Equals(".tmx", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".tbin", StringComparison.OrdinalIgnoreCase))
            return FormatManager.Instance.LoadMap(file.FullName);

        string? cacheDir = CacheDir.Value;
        if (cacheDir == null)
            return LoadSourceMap(file.FullName);

        string cachePath = GetCachePath(cacheDir, file);
        if (RecordingForNewGame && ObservedSourceToCache.TryAdd(file.FullName, cachePath))
            RequestOrder.Enqueue($"{file.FullName}|{cachePath}");

        // A worker and the first consumer share one decode. Subsequent callers need fresh mutable maps.
        bool pending = PreloadedMaps.TryRemove(cachePath, out var entry);
        long start = DeepLoadProfiler.Enabled ? Stopwatch.GetTimestamp() : 0;
        bool ready = DeepLoadProfiler.Enabled && pending && entry!.IsValueCreated;
        Map? cached = pending ? entry!.Value : ReadCachedMap(file.FullName, cachePath);
        if (DeepLoadProfiler.Enabled)
            DeepLoadProfiler.RecordLoadStage(!pending ? "foreground-lookup" : ready ? "ready" : "wait-or-decode", start);
        if (cached != null)
        {
            if (pending)
                Interlocked.Increment(ref PreloadHits);
            Interlocked.Increment(ref CacheHits);
            return cached;
        }

        // 3. Cache miss: parse via upstream FormatManager & populate binary cache atomically
        Interlocked.Increment(ref CacheMisses);
        if (DeepLoadProfiler.Enabled)
            start = Stopwatch.GetTimestamp();
        Map map = LoadSourceMap(file.FullName);
        if (DeepLoadProfiler.Enabled)
            DeepLoadProfiler.RecordLoadStage("source-parse", start);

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

    private static Map LoadSourceMap(string path)
    {
        // TMXParser.CurrentEncoding is static, even across separate TMXFormat instances.
        if (path.EndsWith(".tmx", StringComparison.OrdinalIgnoreCase))
        {
            lock (TmxLock)
                return ParseSource(path);
        }
        return ParseSource(path);
    }

    private static Map ParseSource(string path)
    {
        if (!ApkContent.TryGet(path, out var asset))
            return FormatManager.Instance.LoadMap(path);

        using var stream = new BufferedStream(ApkContent.OpenRead(asset));
        return FormatManager.Instance.GetMapFormatByExtension(Path.GetExtension(path)[1..]).Load(stream);
    }

    private static string GetCachePath(string cacheDir, FileInfo file)
    {
        if (ApkContent.TryGet(file.FullName, out var asset))
            return CachePathForKey(cacheDir, $"{FormatVersion}|{asset.Name}");

        // L6: Content-fingerprint cache key (FormatVersion | fullPath | length | SHA256(first 4KB + last 4KB))
        // Immune to APK re-extract mtime changes (0/509 post-APK cache misses!), memoized in-process per (path, len, ticks).
        var memoKey = (file.FullName, file.Length, file.LastWriteTimeUtc.Ticks);
        if (SessionCachePathMemo.TryGetValue(memoKey, out string? cachedPath))
            return cachedPath;

        string contentFp = ComputeFastContentFingerprint(file);
        string key = $"{FormatVersion}|{file.FullName}|{file.Length}|{contentFp}";
        string result = CachePathForKey(cacheDir, key);
        SessionCachePathMemo[memoKey] = result;
        return result;
    }

    private static string CachePathForKey(string cacheDir, string key)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Path.Combine(cacheDir, Convert.ToHexString(hash.AsSpan(0, 10)) + ".xmap");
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

}
#endif
