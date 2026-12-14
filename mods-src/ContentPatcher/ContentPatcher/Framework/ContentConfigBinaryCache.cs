using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ContentPatcher.Framework.ConfigModels;
using Newtonsoft.Json.Linq;
using Pathoschild.Stardew.Common.Utilities;
using StardewModdingAPI;

namespace ContentPatcher.Framework;

/// <summary>
/// Lossless per-content-pack binary cache for parsed <see cref="ContentConfig"/> files (<c>content.json</c> and
/// <c>Include</c> targets), stored in fast internal app cache storage (<see cref="Path.GetTempPath"/>).
/// <para>
/// Supports both physical files on disk (validated by size + mtime) and APK-streamed content pack files
/// (validated by exact size + 128-bit SHA-256 fingerprint from <c>.svve-content-index.json</c>, with physical
/// disk overrides always taking precedence). Each cache hit constructs fresh mutable model instances so in-place
/// migrations, <c>SplitPatches</c>, and GMCM config reloads behave identically to JSON parsing.
/// </para>
/// </summary>
internal static class ContentConfigBinaryCache
{
    /*********
    ** Constants
    *********/
    private const uint Magic = 0x43504243; // "CPBC"
    private const uint SeedMagic = 0x43505331; // "CPS1"
    private const ushort FormatVersion = 3;
    private const string InstalledIndexName = ".svve-content-index.json";

    private const byte TokenNullRef = 0;
    private const byte TokenJNull = 1;
    private const byte TokenBool = 2;
    private const byte TokenInt64 = 3;
    private const byte TokenDouble = 4;
    private const byte TokenString = 5;
    private const byte TokenArray = 6;
    private const byte TokenObject = 7;
    private const byte TokenRawJson = 8;

    private static readonly Lazy<string?> CacheDir = new(InitCacheDir);
    private static readonly ConcurrentDictionary<string, PackCacheState> PackStates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, string> KnownPackCachePaths = new(StringComparer.OrdinalIgnoreCase);

    private static readonly object StreamedIndexLock = new();
    private static volatile bool StreamedIndexLoaded;
    private static string? StreamedIndexRoot;
    private static Dictionary<string, (long Size, long StampA, long StampB)>? StreamedIndex;

    private static readonly object SeedBundleLock = new();
    private static volatile bool SeedBundleLoaded;
    private static Dictionary<string, byte[]>? SeedPackArchives;

    private static int PreparedHits;
    private static long CacheHits;
    private static long CacheMisses;
    private static long CacheBypasses;


    /*********
    ** Internal state
    *********/
    private readonly struct SourceIdentity
    {
        public readonly long FileLength;
        public readonly long StampA;
        public readonly long StampB;
        public readonly bool IsStreamed;

        public SourceIdentity(long fileLength, long stampA, long stampB, bool isStreamed)
        {
            this.FileLength = fileLength;
            this.StampA = stampA;
            this.StampB = stampB;
            this.IsStreamed = isStreamed;
        }

        public bool Matches(in EntrySlice slice)
            => this.FileLength == slice.FileLength
               && this.StampA == slice.StampA
               && this.StampB == slice.StampB
               && this.IsStreamed == slice.IsStreamed;
    }

    private readonly struct EntrySlice
    {
        public readonly long FileLength;
        public readonly long StampA;
        public readonly long StampB;
        public readonly bool IsStreamed;
        public readonly bool IsInGameOnly;
        public readonly int IncludeWeight;
        public readonly int Offset;
        public readonly int Length;

        public EntrySlice(long fileLength, long stampA, long stampB, bool isStreamed, bool isInGameOnly, int includeWeight, int offset, int length)
        {
            this.FileLength = fileLength;
            this.StampA = stampA;
            this.StampB = stampB;
            this.IsStreamed = isStreamed;
            this.IsInGameOnly = isInGameOnly;
            this.IncludeWeight = includeWeight;
            this.Offset = offset;
            this.Length = length;
        }
    }

    private sealed class PackCacheState
    {
        public readonly string UniqueId;
        public readonly string CacheFilePath;
        public readonly ConcurrentDictionary<string, ContentConfig> Prepared = new(StringComparer.OrdinalIgnoreCase);
        public readonly ConcurrentDictionary<string, int> Weights = new(StringComparer.OrdinalIgnoreCase);
        public readonly ConcurrentDictionary<string, bool> InGameOnlyFlags = new(StringComparer.OrdinalIgnoreCase);
        public volatile bool Finished;
        public byte[]? LoadedArchiveBytes;
        public Dictionary<string, EntrySlice>? LoadedIndex;
        public readonly ConcurrentDictionary<string, (SourceIdentity Identity, int IncludeWeight, byte[] Payload)> DirtyEntries = new(StringComparer.OrdinalIgnoreCase);
        public volatile bool LoadedFromDisk;
        public volatile bool HasDirtyChanges;

        public PackCacheState(string uniqueId, string cacheFilePath)
        {
            this.UniqueId = uniqueId;
            this.CacheFilePath = cacheFilePath;
        }
    }


    /*********
    ** Public methods
    *********/
    /// <summary>Pre-read existing pack cache archives from internal flash in background during Mod.Entry.</summary>
    public static void StartBackgroundPreload(IEnumerable<IContentPack> packs)
    {
        string? dir = CacheDir.Value;
        if (dir == null)
            return;

        var packList = new List<(string Key, IContentPack Pack)>();
        foreach (IContentPack pack in packs)
        {
            string key = GetPackKey(pack);
            string path = GetPackCachePath(dir, key);
            PackStates.TryAdd(key, new PackCacheState(pack.Manifest.UniqueID, path));
            packList.Add((key, pack));
        }

        if (packList.Count == 0)
            return;

        int workers = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
        _ = Task.Run(() =>
        {
            try
            {
                EnsureStreamedIndexLoaded(packList[0].Pack.DirectoryPath);
                Parallel.ForEach(
                    packList,
                    new ParallelOptions { MaxDegreeOfParallelism = workers },
                    item =>
                    {
                        if (PackStates.TryGetValue(item.Key, out PackCacheState? state))
                        {
                            EnsureLoaded(state);
                            PrepareIncludes(item.Pack, state, "content.json", new(StringComparer.OrdinalIgnoreCase), 0);
                        }
                    }
                );
            }
            catch
            {
                // non-fatal preload failure
            }
        });
    }

    // Pre-decode content.json and static Include subtrees via .cpbin (or JSON on cold miss) in the background,
    // snapshotting child paths before publishing each mutable model to a single consumer.
    private static (int Weight, bool IsInGameOnly) PrepareIncludes(IContentPack pack, PackCacheState state, string path, HashSet<string> seen, int depth)
    {
        if (state.Finished || depth > 32 || !seen.Add(path))
            return (0, false);
        try
        {
            if (!pack.HasFile(path))
                return (0, false);

            var model = ReadContentConfigCore(pack, state, path);
            if (model == null)
                return (0, false);

            int weight = model.Changes.Length;
            bool isInGameOnly = model.Changes.Length > 0
                && model.CustomLocations.Length == 0
                && model.DynamicTokens.Length == 0
                && model.AliasTokenNames.Count == 0;
            var children = new List<string>();
            foreach (var patch in model.Changes)
            {
                if (string.Equals(patch.Action, "Include", StringComparison.OrdinalIgnoreCase))
                {
                    if (patch.FromFile is { Length: > 0 } from && !from.Contains("{{", StringComparison.Ordinal))
                    {
                        foreach (string child in from.Split(','))
                            children.Add(NormalizeRelativePath(child.Trim()));
                    }
                    else
                    {
                        isInGameOnly = false;
                    }
                }
                else if (isInGameOnly && !InGameTargetClassifier.IsStrictlyInGameTarget(patch.Target))
                {
                    isInGameOnly = false;
                }
            }
            state.Prepared.TryAdd(path, model);
            foreach (string child in children)
            {
                var (childWeight, childInGameOnly) = PrepareIncludes(pack, state, child, seen, depth + 1);
                weight += childWeight;
                isInGameOnly &= childInGameOnly;
            }
            state.Weights[path] = weight;
            state.InGameOnlyFlags[path] = isInGameOnly;
            return (weight, isInGameOnly);
        }
        catch (Exception)
        {
            // Optional or invalid includes are diagnosed by the normal loader if enabled.
            return (0, false);
        }
    }

    internal static int GetIncludeWeight(IContentPack pack, string path)
    {
        string packKey = GetPackKey(pack);
        if (!PackStates.TryGetValue(packKey, out var state))
            return 0;

        if (!state.LoadedFromDisk)
            EnsureLoaded(state);

        return state.Weights.TryGetValue(NormalizeRelativePath(path), out int weight) ? weight : 0;
    }

    internal static bool IsIncludeStrictlyInGame(IContentPack pack, string path)
    {
        string packKey = GetPackKey(pack);
        if (!PackStates.TryGetValue(packKey, out var state))
            return false;

        if (!state.LoadedFromDisk)
            EnsureLoaded(state);

        return state.InGameOnlyFlags.TryGetValue(NormalizeRelativePath(path), out bool flag) && flag;
    }

    /// <summary>
    /// Load a <see cref="ContentConfig"/> from binary cache if up-to-date, otherwise parse via
    /// <see cref="IContentPack.ReadJsonFile{TModel}"/> and queue the raw parsed model for background cache write.
    /// </summary>
    public static ContentConfig? ReadContentConfig(IContentPack pack, string relativePath)
    {
        string? dir = CacheDir.Value;
        if (dir == null)
            return pack.ReadJsonFile<ContentConfig>(relativePath);

        string normRel = NormalizeRelativePath(relativePath);
        string packKey = GetPackKey(pack);
        PackCacheState state = PackStates.GetOrAdd(packKey, static (k, arg) => new PackCacheState(arg.Uid, GetPackCachePath(arg.Dir, k)), (Uid: pack.Manifest.UniqueID, Dir: dir));
        KnownPackCachePaths[pack.Manifest.UniqueID] = state.CacheFilePath;

        if (state.Prepared.TryRemove(normRel, out var prepared))
        {
            Interlocked.Increment(ref PreparedHits);
            return prepared;
        }

        return ReadContentConfigCore(pack, state, normRel);
    }

    private static ContentConfig? ReadContentConfigCore(IContentPack pack, PackCacheState state, string normRel)
    {
        if (!TryGetSourceIdentity(pack, normRel, out SourceIdentity identity))
        {
            Interlocked.Increment(ref CacheBypasses);
            return pack.ReadJsonFile<ContentConfig>(normRel);
        }

        if (!state.LoadedFromDisk)
            EnsureLoaded(state);

        // 1. Check in-memory archive hit
        byte[]? archiveBytes = state.LoadedArchiveBytes;
        Dictionary<string, EntrySlice>? index = state.LoadedIndex;
        if (archiveBytes != null && index != null && index.TryGetValue(normRel, out EntrySlice slice))
        {
            if (identity.Matches(in slice)
                && slice.Offset >= 0 && slice.Length > 0 && slice.Offset + slice.Length <= archiveBytes.Length)
            {
                try
                {
                    ContentConfig decoded = DeserializeContentConfig(archiveBytes, slice.Offset, slice.Length);
                    Interlocked.Increment(ref CacheHits);
                    return decoded;
                }
                catch
                {
                    // Corrupt entry — fall back cleanly to JSON parse & rewrite
                }
            }
        }

        // 2. Check newly-populated dirty cache in current boot (e.g. if same file read twice before flush)
        if (state.DirtyEntries.TryGetValue(normRel, out var dirty)
            && dirty.Identity.FileLength == identity.FileLength
            && dirty.Identity.StampA == identity.StampA
            && dirty.Identity.StampB == identity.StampB
            && dirty.Identity.IsStreamed == identity.IsStreamed)
        {
            try
            {
                ContentConfig decoded = DeserializeContentConfig(dirty.Payload, 0, dirty.Payload.Length);
                Interlocked.Increment(ref CacheHits);
                return decoded;
            }
            catch { }
        }

        // 3. Cache miss: parse raw JSON via SMAPI's JsonHelper
        Interlocked.Increment(ref CacheMisses);
        ContentConfig? parsed = pack.ReadJsonFile<ContentConfig>(normRel);
        if (parsed != null)
        {
            try
            {
                byte[] payload = SerializeContentConfig(parsed);
                int weight = state.Weights.TryGetValue(normRel, out int w) ? w : parsed.Changes.Length;
                state.DirtyEntries[normRel] = (identity, weight, payload);
                state.HasDirtyChanges = true;
            }
            catch
            {
                // Non-fatal; skip caching this entry
            }
        }

        return parsed;
    }

    /// <summary>
    /// Flush any newly parsed entries to disk on a background thread and release all loaded archive buffers
    /// so zero cache memory is retained during gameplay.
    /// </summary>
    public static void FlushAndReleaseInBackground(IMonitor monitor)
    {
        var statesSnapshot = SnapshotAndReleaseStats(monitor);
        _ = Task.Run(() => FlushStates(statesSnapshot));
    }

    /// <summary>Synchronous flush variant used by desktop benchmarks/precompilers to guarantee archive persistence before exit.</summary>
    internal static void FlushAndReleaseSync(IMonitor monitor)
    {
        var statesSnapshot = SnapshotAndReleaseStats(monitor);
        FlushStates(statesSnapshot);
    }

    private static List<PackCacheState> SnapshotAndReleaseStats(IMonitor monitor)
    {
        int prepared = Interlocked.Exchange(ref PreparedHits, 0);
        long hits = Interlocked.Exchange(ref CacheHits, 0);
        long misses = Interlocked.Exchange(ref CacheMisses, 0);
        long bypasses = Interlocked.Exchange(ref CacheBypasses, 0);
        monitor.Log($"ContentConfigBinaryCache: hits={hits}, misses={misses}, prepared={prepared}, bypasses={bypasses}.", LogLevel.Trace);

        var statesSnapshot = new List<PackCacheState>(PackStates.Values);
        foreach (var state in statesSnapshot)
        {
            state.Finished = true;
            state.Prepared.Clear();
        }
        PackStates.Clear();
        SeedPackArchives = null;
        return statesSnapshot;
    }

    private static void FlushStates(List<PackCacheState> statesSnapshot)
    {
        foreach (PackCacheState state in statesSnapshot)
        {
            try
            {
                if (state.HasDirtyChanges && !state.DirtyEntries.IsEmpty)
                    WriteMergedArchiveAtomic(state);
            }
            catch
            {
                // Non-fatal
            }
            finally
            {
                state.LoadedArchiveBytes = null;
                state.LoadedIndex = null;
                state.DirtyEntries.Clear();
                state.Weights.Clear();
            }
        }
    }

    private static void EnsureStreamedIndexLoaded(string samplePackDir)
    {
        if (StreamedIndexLoaded)
            return;

        lock (StreamedIndexLock)
        {
            if (StreamedIndexLoaded)
                return;

            try
            {
                // Fast path: reuse the streamed inventory already published by Launcher (avoids 3rd parse of 2.96 MB JSON!).
                if (AppContext.GetData("SVVE.StreamedAssets") is ValueTuple<string, Dictionary<string, (string AssetName, long Size, string Sha256)>> shared
                    && !string.IsNullOrWhiteSpace(shared.Item1)
                    && shared.Item2 is { Count: > 0 } sharedMap)
                {
                    var map = new Dictionary<string, (long Size, long StampA, long StampB)>(2048, StringComparer.OrdinalIgnoreCase);
                    foreach (var (path, info) in sharedMap)
                    {
                        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (info.Sha256 is null || info.Sha256.Length < 32)
                            continue;

                        byte[] digestPrefix = Convert.FromHexString(info.Sha256.AsSpan(0, 32));
                        long stampA = BitConverter.ToInt64(digestPrefix, 0);
                        long stampB = BitConverter.ToInt64(digestPrefix, 8);
                        map[path.Replace('\\', '/')] = (info.Size, stampA, stampB);
                    }

                    StreamedIndexRoot = Path.GetFullPath(shared.Item1);
                    StreamedIndex = map;
                    return;
                }

                string? indexPath = Environment.GetEnvironmentVariable("SVVE_CONTENT_INDEX_PATH");
                string? rootDir = Environment.GetEnvironmentVariable("SVVE_CONTENT_INDEX_ROOT");

                if (string.IsNullOrWhiteSpace(indexPath) || !File.Exists(indexPath))
                {
                    indexPath = null;
                    string? cur = Path.GetFullPath(samplePackDir);
                    for (int depth = 0; depth < 5 && !string.IsNullOrEmpty(cur); depth++)
                    {
                        string candidate = Path.Combine(cur, InstalledIndexName);
                        if (File.Exists(candidate))
                        {
                            indexPath = candidate;
                            rootDir = cur;
                            break;
                        }
                        cur = Path.GetDirectoryName(cur);
                    }
                }
                else if (string.IsNullOrWhiteSpace(rootDir))
                {
                    rootDir = Path.GetDirectoryName(Path.GetFullPath(indexPath));
                }

                if (indexPath != null && !string.IsNullOrWhiteSpace(rootDir))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllBytes(indexPath));
                    if (doc.RootElement.TryGetProperty("files", out JsonElement filesEl) && filesEl.ValueKind == JsonValueKind.Object)
                    {
                        var map = new Dictionary<string, (long Size, long StampA, long StampB)>(2048, StringComparer.OrdinalIgnoreCase);
                        foreach (JsonProperty prop in filesEl.EnumerateObject())
                        {
                            if (!prop.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (!prop.Value.TryGetProperty("size", out JsonElement sizeEl)
                                || !prop.Value.TryGetProperty("sha256", out JsonElement shaEl))
                                continue;

                            string? sha = shaEl.GetString();
                            if (sha is null || sha.Length < 32)
                                continue;

                            byte[] digestPrefix = Convert.FromHexString(sha.AsSpan(0, 32));
                            long stampA = BitConverter.ToInt64(digestPrefix, 0);
                            long stampB = BitConverter.ToInt64(digestPrefix, 8);
                            map[prop.Name.Replace('\\', '/')] = (sizeEl.GetInt64(), stampA, stampB);
                        }

                        StreamedIndexRoot = Path.GetFullPath(rootDir);
                        StreamedIndex = map;
                    }
                }
            }
            catch
            {
                // Non-fatal; fall back cleanly to physical-only caching or raw JSON reads.
            }
            finally
            {
                StreamedIndexLoaded = true;
            }
        }
    }

    private static bool TryGetSourceIdentity(IContentPack pack, string normRel, out SourceIdentity identity)
    {
        string fullPath = Path.Combine(pack.DirectoryPath, normRel.Replace('/', Path.DirectorySeparatorChar));
        try
        {
            var fi = new FileInfo(fullPath);
            if (fi.Exists)
            {
                // Physical file on disk always wins over streamed APK entries (supports manual overrides/updates).
                identity = new SourceIdentity(fi.Length, fi.LastWriteTimeUtc.Ticks, 0, isStreamed: false);
                return true;
            }
        }
        catch
        {
            identity = default;
            return false;
        }

        if (!StreamedIndexLoaded)
            EnsureStreamedIndexLoaded(pack.DirectoryPath);

        var index = StreamedIndex;
        string? root = StreamedIndexRoot;
        if (index != null && root != null)
        {
            string relFromRoot = Path.GetRelativePath(root, fullPath).Replace('\\', '/');
            if (!relFromRoot.StartsWith("..", StringComparison.Ordinal)
                && index.TryGetValue(relFromRoot, out var entry))
            {
                identity = new SourceIdentity(entry.Size, entry.StampA, entry.StampB, isStreamed: true);
                return true;
            }
        }

        identity = default;
        return false;
    }


    /*********
    ** Archive I/O
    *********/
    private static string? InitCacheDir()
    {
        try
        {
            string? overrideDir = Environment.GetEnvironmentVariable("CONTENTPATCHER_CPBIN_DIR");
            if (!string.IsNullOrWhiteSpace(overrideDir))
            {
                string full = Path.GetFullPath(overrideDir);
                Directory.CreateDirectory(full);
                return full;
            }
            string baseDir = Path.GetTempPath();
            if (string.IsNullOrEmpty(baseDir))
                return null;
            string dir = Path.Combine(baseDir, "smapi-cp-config-cache-v1");
            Directory.CreateDirectory(dir);
            return dir;
        }
        catch
        {
            return null;
        }
    }

    private static string GetPackKey(IContentPack pack)
    {
        return $"{pack.Manifest.UniqueID}|{pack.DirectoryPath}";
    }

    private static string GetPackCachePath(string cacheDir, string packKey)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(packKey));
        return Path.Combine(cacheDir, Convert.ToHexString(hash, 0, 8).ToLowerInvariant() + ".cpbin");
    }

    private static string NormalizeRelativePath(string relativePath)
    {
        return relativePath.Replace('\\', '/').TrimStart('/');
    }

    private static void EnsureLoaded(PackCacheState state)
    {
        if (state.LoadedFromDisk)
            return;

        lock (state)
        {
            if (state.LoadedFromDisk)
                return;

            try
            {
                byte[]? bytes = null;
                if (File.Exists(state.CacheFilePath))
                {
                    bytes = File.ReadAllBytes(state.CacheFilePath);
                    if (!TryParseIndex(bytes, out Dictionary<string, EntrySlice> diskIndex))
                    {
                        try { File.Delete(state.CacheFilePath); } catch { }
                        bytes = null;
                    }
                    else
                    {
                        ApplyLoadedArchive(state, bytes, diskIndex);
                    }
                }

                // Fallback to pre-built APK seed bundle on fresh install / post-update (0 JSON misses!)
                if (bytes == null)
                {
                    EnsureSeedBundleLoaded();
                    if (SeedPackArchives != null
                        && SeedPackArchives.TryGetValue(state.UniqueId, out byte[]? seedBytes)
                        && TryParseIndex(seedBytes, out Dictionary<string, EntrySlice> seedIndex))
                    {
                        ApplyLoadedArchive(state, seedBytes, seedIndex);
                    }
                }
            }
            catch
            {
                // Ignore corrupt/unreadable archive; will regenerate cleanly
            }
            finally
            {
                state.LoadedFromDisk = true;
            }
        }
    }

    private static void ApplyLoadedArchive(PackCacheState state, byte[] bytes, Dictionary<string, EntrySlice> index)
    {
        state.LoadedArchiveBytes = bytes;
        state.LoadedIndex = index;
        foreach (var kv in index)
        {
            if (kv.Value.IncludeWeight > 0)
                state.Weights.TryAdd(kv.Key, kv.Value.IncludeWeight);
            state.InGameOnlyFlags.TryAdd(kv.Key, kv.Value.IsInGameOnly);
        }
    }

    private static void EnsureSeedBundleLoaded()
    {
        if (SeedBundleLoaded)
            return;
        lock (SeedBundleLock)
        {
            if (SeedBundleLoaded)
                return;
            try
            {
                Stream? stream = null;
                if (AppContext.GetData("SVVE.CpbinSeedOpener") is Func<Stream?> opener)
                    stream = opener();
                else if (Environment.GetEnvironmentVariable("SVVE_CPBIN_SEED_PATH") is { Length: > 0 } seedPath && File.Exists(seedPath))
                    stream = File.OpenRead(seedPath);

                if (stream != null)
                {
                    using (stream)
                    using (var br = new BinaryReader(stream, Encoding.UTF8, leaveOpen: false))
                    {
                        if (br.ReadUInt32() == SeedMagic && br.ReadUInt16() == FormatVersion)
                        {
                            int packCount = br.ReadInt32();
                            if (packCount > 0 && packCount <= 10_000)
                            {
                                var map = new Dictionary<string, byte[]>(packCount, StringComparer.OrdinalIgnoreCase);
                                for (int i = 0; i < packCount; i++)
                                {
                                    string uid = br.ReadString();
                                    int len = br.ReadInt32();
                                    if (len <= 0 || len > 32 * 1024 * 1024)
                                        break;
                                    map[uid] = br.ReadBytes(len);
                                }
                                SeedPackArchives = map;
                            }
                        }
                    }
                }
            }
            catch
            {
                // Non-fatal: fall back cleanly to normal JSON parsing
            }
            finally
            {
                SeedBundleLoaded = true;
            }
        }
    }

    /// <summary>Export all active pack caches into a single portable seed bundle keyed by UniqueID.</summary>
    internal static int ExportSeedBundle(string outputPath)
    {
        foreach (var state in PackStates.Values)
        {
            if (state.HasDirtyChanges && !state.DirtyEntries.IsEmpty)
                WriteMergedArchiveAtomic(state);
        }
        var entries = new List<(string UniqueId, byte[] Bytes)>();
        foreach (var (uid, cachePath) in KnownPackCachePaths)
        {
            if (File.Exists(cachePath))
                entries.Add((uid, File.ReadAllBytes(cachePath)));
        }
        entries.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.UniqueId, b.UniqueId));
        string? dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        string tmp = outputPath + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
        using (var bw = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false))
        {
            bw.Write(SeedMagic);
            bw.Write(FormatVersion);
            bw.Write(entries.Count);
            foreach (var (uid, data) in entries)
            {
                bw.Write(uid);
                bw.Write(data.Length);
                bw.Write(data);
            }
        }
        File.Move(tmp, outputPath, overwrite: true);
        return entries.Count;
    }

    private static bool TryParseIndex(byte[] bytes, out Dictionary<string, EntrySlice> index)
    {
        index = new Dictionary<string, EntrySlice>(StringComparer.OrdinalIgnoreCase);
        if (bytes.Length < 10)
            return false;

        using var ms = new MemoryStream(bytes, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);

        if (br.ReadUInt32() != Magic || br.ReadUInt16() != FormatVersion)
            return false;

        int count = br.ReadInt32();
        if (count < 0 || count > 50_000)
            return false;

        for (int i = 0; i < count; i++)
        {
            string relPath = br.ReadString();
            long fileLen = br.ReadInt64();
            long stampA = br.ReadInt64();
            long stampB = br.ReadInt64();
            byte flags = br.ReadByte();
            bool isStreamed = (flags & 1) != 0;
            bool isInGameOnly = (flags & 2) != 0;
            int includeWeight = br.ReadInt32();
            int offset = br.ReadInt32();
            int length = br.ReadInt32();
            if (offset < 0 || length < 0 || offset + length > bytes.Length)
                return false;
            index[relPath] = new EntrySlice(fileLen, stampA, stampB, isStreamed, isInGameOnly, includeWeight, offset, length);
        }

        return true;
    }

    private static void WriteMergedArchiveAtomic(PackCacheState state)
    {
        // Merge existing valid entries with newly parsed dirty entries
        var merged = new Dictionary<string, (SourceIdentity Identity, int Weight, byte[] Payload)>(StringComparer.OrdinalIgnoreCase);

        if (state.LoadedArchiveBytes is { } oldBytes && state.LoadedIndex is { } oldIndex)
        {
            foreach (var kv in oldIndex)
            {
                if (state.DirtyEntries.ContainsKey(kv.Key))
                    continue;
                if (kv.Value.Offset >= 0 && kv.Value.Length > 0 && kv.Value.Offset + kv.Value.Length <= oldBytes.Length)
                {
                    byte[] copy = new byte[kv.Value.Length];
                    Buffer.BlockCopy(oldBytes, kv.Value.Offset, copy, 0, kv.Value.Length);
                    var id = new SourceIdentity(kv.Value.FileLength, kv.Value.StampA, kv.Value.StampB, kv.Value.IsStreamed);
                    int weight = state.Weights.TryGetValue(kv.Key, out int w) && w > 0 ? w : kv.Value.IncludeWeight;
                    merged[kv.Key] = (id, weight, copy);
                }
            }
        }

        foreach (var kv in state.DirtyEntries)
        {
            int weight = state.Weights.TryGetValue(kv.Key, out int w) && w > 0 ? w : kv.Value.IncludeWeight;
            merged[kv.Key] = (kv.Value.Identity, weight, kv.Value.Payload);
        }

        if (merged.Count == 0)
            return;

        // First pass: measure exact header size
        var ordered = new List<(string Key, SourceIdentity Identity, int Weight, byte[] Payload)>(merged.Count);
        foreach (var kv in merged)
            ordered.Add((kv.Key, kv.Value.Identity, kv.Value.Weight, kv.Value.Payload));

        int headerSize = 4 + 2 + 4; // Magic + Version + Count
        foreach (var item in ordered)
        {
            int strBytes = Encoding.UTF8.GetByteCount(item.Key);
            headerSize += Get7BitEncodedIntSize(strBytes) + strBytes + 8 + 8 + 8 + 1 + 4 + 4 + 4;
        }

        string tmpPath = state.CacheFilePath + ".tmp";
        using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
        using (var bw = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false))
        {
            bw.Write(Magic);
            bw.Write(FormatVersion);
            bw.Write(ordered.Count);

            int curOffset = headerSize;
            foreach (var item in ordered)
            {
                bw.Write(item.Key);
                bw.Write(item.Identity.FileLength);
                bw.Write(item.Identity.StampA);
                bw.Write(item.Identity.StampB);
                bool isInGameOnly = state.InGameOnlyFlags.TryGetValue(item.Key, out bool ig) && ig;
                byte flags = (byte)((item.Identity.IsStreamed ? 1 : 0) | (isInGameOnly ? 2 : 0));
                bw.Write(flags);
                bw.Write(item.Weight);
                bw.Write(curOffset);
                bw.Write(item.Payload.Length);
                curOffset += item.Payload.Length;
            }

            foreach (var item in ordered)
                bw.Write(item.Payload);
        }

        File.Move(tmpPath, state.CacheFilePath, overwrite: true);
    }

    private static int Get7BitEncodedIntSize(int value)
    {
        uint v = (uint)value;
        int bytes = 1;
        while (v >= 0x80)
        {
            v >>= 7;
            bytes++;
        }
        return bytes;
    }


    /*********
    ** Binary Codec (100% lossless ContentConfig <-> byte[])
    *********/
    private static byte[] SerializeContentConfig(ContentConfig cfg)
    {
        using var ms = new MemoryStream(4096);
        using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        // Format
        WriteNullableString(bw, cfg.Format?.ToString());

        // DynamicTokens
        bw.Write(cfg.DynamicTokens.Length);
        foreach (DynamicTokenConfig dt in cfg.DynamicTokens)
        {
            WriteNullableString(bw, dt.Name);
            WriteNullableString(bw, dt.Value);
            WriteStringDict(bw, dt.When);
        }

        // AliasTokenNames
        WriteStringDict(bw, cfg.AliasTokenNames);

        // CustomLocations
        bw.Write(cfg.CustomLocations.Length);
        foreach (CustomLocationConfig? loc in cfg.CustomLocations)
        {
            if (loc == null)
            {
                bw.Write(false);
                continue;
            }
            bw.Write(true);
            WriteNullableString(bw, loc.Name);
            WriteNullableString(bw, loc.FromMapFile);
            bw.Write(loc.MigrateLegacyNames.Length);
            foreach (string? legacy in loc.MigrateLegacyNames)
                WriteNullableString(bw, legacy);
        }

        // ConfigSchema
        bw.Write(cfg.ConfigSchema.Count);
        foreach (var kv in cfg.ConfigSchema)
        {
            bw.Write(kv.Key);
            if (kv.Value == null)
            {
                bw.Write(false);
                continue;
            }
            bw.Write(true);
            WriteNullableString(bw, kv.Value.AllowValues);
            WriteNullableString(bw, kv.Value.Default);
            bw.Write(kv.Value.AllowBlank);
            bw.Write(kv.Value.AllowMultiple);
            WriteNullableString(bw, kv.Value.Description);
            WriteNullableString(bw, kv.Value.Section);
        }

        // Changes
        bw.Write(cfg.Changes.Length);
        foreach (PatchConfig p in cfg.Changes)
            WritePatchConfig(bw, p);

        bw.Flush();
        return ms.ToArray();
    }

    private static ContentConfig DeserializeContentConfig(byte[] buffer, int offset, int length)
    {
        using var ms = new MemoryStream(buffer, offset, length, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);

        // Format
        string? formatStr = ReadNullableString(br);
        ISemanticVersion? format = formatStr != null ? new SemanticVersion(formatStr) : null;

        // DynamicTokens
        int dtCount = br.ReadInt32();
        var dynamicTokens = dtCount == 0 ? Array.Empty<DynamicTokenConfig>() : new DynamicTokenConfig[dtCount];
        for (int i = 0; i < dtCount; i++)
        {
            string? name = ReadNullableString(br);
            string? val = ReadNullableString(br);
            var when = ReadStringDict(br);
            dynamicTokens[i] = new DynamicTokenConfig(name!, val!, when);
        }

        // AliasTokenNames
        var aliasTokenNames = ReadStringDict(br);

        // CustomLocations
        int locCount = br.ReadInt32();
        var customLocations = locCount == 0 ? Array.Empty<CustomLocationConfig?>() : new CustomLocationConfig?[locCount];
        for (int i = 0; i < locCount; i++)
        {
            if (!br.ReadBoolean())
            {
                customLocations[i] = null;
                continue;
            }
            string? name = ReadNullableString(br);
            string? fromMap = ReadNullableString(br);
            int legCount = br.ReadInt32();
            var legacy = legCount == 0 ? Array.Empty<string>() : new string[legCount];
            for (int j = 0; j < legCount; j++)
                legacy[j] = ReadNullableString(br)!;
            customLocations[i] = new CustomLocationConfig(name, fromMap, legacy);
        }

        // ConfigSchema
        int schemaCount = br.ReadInt32();
        var configSchema = new InvariantDictionary<ConfigSchemaFieldConfig?>();
        for (int i = 0; i < schemaCount; i++)
        {
            string key = br.ReadString();
            if (!br.ReadBoolean())
            {
                configSchema[key] = null;
                continue;
            }
            configSchema[key] = new ConfigSchemaFieldConfig(
                allowValues: ReadNullableString(br)!,
                @default: ReadNullableString(br)!,
                allowBlank: br.ReadBoolean(),
                allowMultiple: br.ReadBoolean(),
                description: ReadNullableString(br)!,
                section: ReadNullableString(br)!
            );
        }

        // Changes
        int patchCount = br.ReadInt32();
        var changes = patchCount == 0 ? Array.Empty<PatchConfig>() : new PatchConfig[patchCount];
        for (int i = 0; i < patchCount; i++)
            changes[i] = ReadPatchConfig(br);

        return new ContentConfig(format, dynamicTokens, aliasTokenNames, customLocations, changes, configSchema);
    }

    private static void WritePatchConfig(BinaryWriter bw, PatchConfig p)
    {
        WriteNullableString(bw, p.LogName);
        WriteNullableString(bw, p.Action);
        WriteNullableString(bw, p.Target);
        WriteNullableString(bw, p.TargetLocale);
        WriteNullableString(bw, p.Update);
        WriteNullableString(bw, p.FromFile);
        WriteNullableString(bw, p.Enabled);
        WriteStringDict(bw, p.When);
        WriteNullableString(bw, p.Priority);

        if (p.LocalTokens == null)
        {
            bw.Write(false);
        }
        else
        {
            bw.Write(true);
            WriteStringDict(bw, p.LocalTokens);
        }

        // TextOperations
        bw.Write(p.TextOperations.Count);
        foreach (TextOperationConfig? op in p.TextOperations)
        {
            if (op == null)
            {
                bw.Write(false);
                continue;
            }
            bw.Write(true);
            WriteNullableString(bw, op.Operation);
            bw.Write(op.Target.Length);
            foreach (string? t in op.Target)
                WriteNullableString(bw, t);
            WriteNullableString(bw, op.Value);
            WriteNullableString(bw, op.Delimiter);
            WriteNullableString(bw, op.Search);
            WriteNullableString(bw, op.ReplaceMode);
        }

        // EditImage
        WriteRect(bw, p.FromArea);
        WriteRect(bw, p.ToArea);
        WriteNullableString(bw, p.PatchMode);

        // EditData: Entries
        bw.Write(p.Entries.Count);
        foreach (var kv in p.Entries)
        {
            bw.Write(kv.Key);
            WriteJToken(bw, kv.Value);
        }

        // EditData: Fields
        bw.Write(p.Fields.Count);
        foreach (var kv in p.Fields)
        {
            bw.Write(kv.Key);
            if (kv.Value == null)
            {
                bw.Write(-1);
                continue;
            }
            bw.Write(kv.Value.Count);
            foreach (var inner in kv.Value)
            {
                bw.Write(inner.Key);
                WriteJToken(bw, inner.Value);
            }
        }

        // EditData: MoveEntries
        bw.Write(p.MoveEntries.Count);
        foreach (PatchMoveEntryConfig? mv in p.MoveEntries)
        {
            if (mv == null)
            {
                bw.Write(false);
                continue;
            }
            bw.Write(true);
            WriteNullableString(bw, mv.ID);
            WriteNullableString(bw, mv.BeforeId);
            WriteNullableString(bw, mv.AfterId);
            WriteNullableString(bw, mv.ToPosition);
        }

        // EditData: TargetField
        bw.Write(p.TargetField.Count);
        foreach (string tf in p.TargetField)
            bw.Write(tf);

        // EditMap
        WriteStringDict(bw, p.MapProperties);
        bw.Write(p.AddNpcWarps.Count);
        foreach (string? w in p.AddNpcWarps)
            WriteNullableString(bw, w);
        bw.Write(p.AddWarps.Count);
        foreach (string? w in p.AddWarps)
            WriteNullableString(bw, w);
        bw.Write(p.MapTiles.Count);
        foreach (PatchMapTileConfig? tile in p.MapTiles)
        {
            if (tile == null)
            {
                bw.Write(false);
                continue;
            }
            bw.Write(true);
            WriteNullableString(bw, tile.Layer);
            if (tile.Position == null)
            {
                bw.Write(false);
            }
            else
            {
                bw.Write(true);
                WriteNullableString(bw, tile.Position.X);
                WriteNullableString(bw, tile.Position.Y);
            }
            WriteNullableString(bw, tile.SetTilesheet);
            WriteNullableString(bw, tile.SetIndex);
            WriteStringDict(bw, tile.SetProperties);
            WriteNullableString(bw, tile.Remove);
        }
    }

    private static PatchConfig ReadPatchConfig(BinaryReader br)
    {
        var p = new PatchConfig
        {
            LogName = ReadNullableString(br),
            Action = ReadNullableString(br),
            Target = ReadNullableString(br),
            TargetLocale = ReadNullableString(br),
            Update = ReadNullableString(br),
            FromFile = ReadNullableString(br),
            Enabled = ReadNullableString(br)
        };
        ReadStringDictInto(br, p.When);
        p.Priority = ReadNullableString(br);
        if (br.ReadBoolean())
            p.LocalTokens = ReadStringDict(br);

        // TextOperations
        int opCount = br.ReadInt32();
        for (int i = 0; i < opCount; i++)
        {
            if (!br.ReadBoolean())
            {
                p.TextOperations.Add(null);
                continue;
            }
            string? op = ReadNullableString(br);
            int tLen = br.ReadInt32();
            var target = tLen == 0 ? Array.Empty<string?>() : new string?[tLen];
            for (int j = 0; j < tLen; j++)
                target[j] = ReadNullableString(br);
            p.TextOperations.Add(new TextOperationConfig(
                operation: op,
                target: target,
                value: ReadNullableString(br),
                delimiter: ReadNullableString(br),
                search: ReadNullableString(br),
                replaceMode: ReadNullableString(br)
            ));
        }

        // EditImage
        p.FromArea = ReadRect(br);
        p.ToArea = ReadRect(br);
        p.PatchMode = ReadNullableString(br);

        // EditData: Entries
        int entryCount = br.ReadInt32();
        for (int i = 0; i < entryCount; i++)
        {
            string k = br.ReadString();
            p.Entries[k] = ReadJToken(br);
        }

        // EditData: Fields
        int fieldCount = br.ReadInt32();
        for (int i = 0; i < fieldCount; i++)
        {
            string k = br.ReadString();
            int innerCount = br.ReadInt32();
            if (innerCount < 0)
            {
                p.Fields[k] = null;
                continue;
            }
            var dict = new InvariantDictionary<JToken?>();
            for (int j = 0; j < innerCount; j++)
            {
                string ik = br.ReadString();
                dict[ik] = ReadJToken(br);
            }
            p.Fields[k] = dict;
        }

        // EditData: MoveEntries
        int mvCount = br.ReadInt32();
        for (int i = 0; i < mvCount; i++)
        {
            if (!br.ReadBoolean())
            {
                p.MoveEntries.Add(null);
                continue;
            }
            p.MoveEntries.Add(new PatchMoveEntryConfig(
                id: ReadNullableString(br),
                beforeId: ReadNullableString(br),
                afterId: ReadNullableString(br),
                toPosition: ReadNullableString(br)
            ));
        }

        // EditData: TargetField
        int tfCount = br.ReadInt32();
        for (int i = 0; i < tfCount; i++)
            p.TargetField.Add(br.ReadString());

        // EditMap
        ReadStringDictInto(br, p.MapProperties);
        int npcWarpCount = br.ReadInt32();
        for (int i = 0; i < npcWarpCount; i++)
            p.AddNpcWarps.Add(ReadNullableString(br));
        int warpCount = br.ReadInt32();
        for (int i = 0; i < warpCount; i++)
            p.AddWarps.Add(ReadNullableString(br));
        int tileCount = br.ReadInt32();
        for (int i = 0; i < tileCount; i++)
        {
            if (!br.ReadBoolean())
            {
                p.MapTiles.Add(null);
                continue;
            }
            string? layer = ReadNullableString(br);
            PatchPositionConfig? pos = br.ReadBoolean()
                ? new PatchPositionConfig(ReadNullableString(br), ReadNullableString(br))
                : null;
            string? tilesheet = ReadNullableString(br);
            string? setIndex = ReadNullableString(br);
            var setProps = ReadStringDict(br);
            string? remove = ReadNullableString(br);
            p.MapTiles.Add(new PatchMapTileConfig(layer, pos, tilesheet, setIndex, setProps, remove));
        }

        return p;
    }

    private static void WriteRect(BinaryWriter bw, PatchRectangleConfig? rect)
    {
        if (rect == null)
        {
            bw.Write(false);
            return;
        }
        bw.Write(true);
        WriteNullableString(bw, rect.X);
        WriteNullableString(bw, rect.Y);
        WriteNullableString(bw, rect.Width);
        WriteNullableString(bw, rect.Height);
    }

    private static PatchRectangleConfig? ReadRect(BinaryReader br)
    {
        if (!br.ReadBoolean())
            return null;
        return new PatchRectangleConfig(
            x: ReadNullableString(br),
            y: ReadNullableString(br),
            width: ReadNullableString(br),
            height: ReadNullableString(br)
        );
    }

    private static void WriteNullableString(BinaryWriter bw, string? value)
    {
        if (value == null)
        {
            bw.Write(false);
        }
        else
        {
            bw.Write(true);
            bw.Write(value);
        }
    }

    private static string? ReadNullableString(BinaryReader br)
    {
        return br.ReadBoolean() ? br.ReadString() : null;
    }

    private static void WriteStringDict(BinaryWriter bw, InvariantDictionary<string?> dict)
    {
        bw.Write(dict.Count);
        foreach (var kv in dict)
        {
            bw.Write(kv.Key);
            WriteNullableString(bw, kv.Value);
        }
    }

    private static InvariantDictionary<string?> ReadStringDict(BinaryReader br)
    {
        var dict = new InvariantDictionary<string?>();
        ReadStringDictInto(br, dict);
        return dict;
    }

    private static void ReadStringDictInto(BinaryReader br, InvariantDictionary<string?> dict)
    {
        int count = br.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            string k = br.ReadString();
            dict[k] = ReadNullableString(br);
        }
    }

    private static void WriteJToken(BinaryWriter bw, JToken? token)
    {
        if (token == null)
        {
            bw.Write(TokenNullRef);
            return;
        }

        switch (token.Type)
        {
            case JTokenType.Null:
                bw.Write(TokenJNull);
                break;

            case JTokenType.Boolean:
                bw.Write(TokenBool);
                bw.Write(token.Value<bool>());
                break;

            case JTokenType.Integer:
                if (token is JValue jvInt && jvInt.Value is long lval)
                {
                    bw.Write(TokenInt64);
                    bw.Write(lval);
                }
                else
                {
                    bw.Write(TokenRawJson);
                    bw.Write(token.ToString(Newtonsoft.Json.Formatting.None));
                }
                break;

            case JTokenType.Float:
                if (token is JValue jvFlt && jvFlt.Value is double dval)
                {
                    bw.Write(TokenDouble);
                    bw.Write(dval);
                }
                else
                {
                    bw.Write(TokenRawJson);
                    bw.Write(token.ToString(Newtonsoft.Json.Formatting.None));
                }
                break;

            case JTokenType.String:
                bw.Write(TokenString);
                bw.Write(token.Value<string>() ?? string.Empty);
                break;

            case JTokenType.Array:
                var arr = (JArray)token;
                bw.Write(TokenArray);
                bw.Write(arr.Count);
                for (int i = 0; i < arr.Count; i++)
                    WriteJToken(bw, arr[i]);
                break;

            case JTokenType.Object:
                var obj = (JObject)token;
                bw.Write(TokenObject);
                bw.Write(obj.Count);
                foreach (JProperty prop in obj.Properties())
                {
                    bw.Write(prop.Name);
                    WriteJToken(bw, prop.Value);
                }
                break;

            default:
                bw.Write(TokenRawJson);
                bw.Write(token.ToString(Newtonsoft.Json.Formatting.None));
                break;
        }
    }

    private static JToken? ReadJToken(BinaryReader br)
    {
        byte tag = br.ReadByte();
        switch (tag)
        {
            case TokenNullRef:
                return null;
            case TokenJNull:
                return JValue.CreateNull();
            case TokenBool:
                return new JValue(br.ReadBoolean());
            case TokenInt64:
                return new JValue(br.ReadInt64());
            case TokenDouble:
                return new JValue(br.ReadDouble());
            case TokenString:
                return new JValue(br.ReadString());
            case TokenArray:
                int count = br.ReadInt32();
                var arr = new JArray();
                for (int i = 0; i < count; i++)
                    arr.Add(ReadJToken(br) ?? JValue.CreateNull());
                return arr;
            case TokenObject:
                int propCount = br.ReadInt32();
                var obj = new JObject();
                for (int i = 0; i < propCount; i++)
                {
                    string name = br.ReadString();
                    obj.Add(name, ReadJToken(br) ?? JValue.CreateNull());
                }
                return obj;
            case TokenRawJson:
                return JToken.Parse(br.ReadString());
            default:
                throw new InvalidDataException($"Unknown JToken binary tag {tag}.");
        }
    }
}
