using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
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
/// Every entry is validated against exact source file size and last-write timestamp before use, so any manual edit
/// or modpack update invalidates affected entries automatically. Each cache hit constructs fresh mutable model
/// instances so in-place migrations, <c>SplitPatches</c>, and GMCM config reloads behave identically to JSON parsing.
/// </para>
/// </summary>
internal static class ContentConfigBinaryCache
{
    /*********
    ** Constants
    *********/
    private const uint Magic = 0x43504243; // "CPBC"
    private const ushort FormatVersion = 1;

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

    private static int PreparedHits;
    private static long CacheHits;
    private static long CacheMisses;


    /*********
    ** Internal state
    *********/
    private readonly struct EntrySlice
    {
        public readonly long FileLength;
        public readonly long LastWriteTicks;
        public readonly int Offset;
        public readonly int Length;

        public EntrySlice(long fileLength, long lastWriteTicks, int offset, int length)
        {
            this.FileLength = fileLength;
            this.LastWriteTicks = lastWriteTicks;
            this.Offset = offset;
            this.Length = length;
        }
    }

    private sealed class PackCacheState
    {
        public readonly string CacheFilePath;
        public readonly ConcurrentDictionary<string, ContentConfig> Prepared = new(StringComparer.OrdinalIgnoreCase);
        public readonly ConcurrentDictionary<string, int> Weights = new(StringComparer.OrdinalIgnoreCase);
        public volatile bool Finished;
        public byte[]? LoadedArchiveBytes;
        public Dictionary<string, EntrySlice>? LoadedIndex;
        public readonly ConcurrentDictionary<string, (long Length, long Ticks, byte[] Payload)> DirtyEntries = new(StringComparer.OrdinalIgnoreCase);
        public volatile bool LoadedFromDisk;
        public volatile bool HasDirtyChanges;

        public PackCacheState(string cacheFilePath)
        {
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
            PackStates.TryAdd(key, new PackCacheState(path));
            packList.Add((key, pack));
        }

        if (packList.Count == 0)
            return;

        _ = Task.Run(() =>
        {
            try
            {
                Parallel.ForEach(
                    packList,
                    new ParallelOptions { MaxDegreeOfParallelism = 2 },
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

    // Streamed JSON has no FileInfo and bypasses the disk archive. Snapshot child paths before
    // publishing the mutable model to a single consumer. Never resolve game tokens on a worker.
    private static int PrepareIncludes(IContentPack pack, PackCacheState state, string path, HashSet<string> seen, int depth)
    {
        if (state.Finished || depth > 32 || !seen.Add(path))
            return 0;
        try
        {
            if (!pack.HasFile(path) || File.Exists(pack.GetFullPath(path)))
                return 0;

            var model = pack.ReadJsonFile<ContentConfig>(path);
            if (model == null)
                return 0;

            int weight = model.Changes.Length;
            var children = new List<string>();
            foreach (var patch in model.Changes)
            {
                if (string.Equals(patch.Action, "Include", StringComparison.OrdinalIgnoreCase)
                    && patch.FromFile is { Length: > 0 } from && !from.Contains("{{", StringComparison.Ordinal))
                {
                    foreach (string child in from.Split(','))
                        children.Add(NormalizeRelativePath(child.Trim()));
                }
            }
            state.Prepared.TryAdd(path, model);
            foreach (string child in children)
                weight += PrepareIncludes(pack, state, child, seen, depth + 1);
            state.Weights[path] = weight;
            return weight;
        }
        catch (Exception)
        {
            // Optional or invalid includes are diagnosed by the normal loader if enabled.
            return 0;
        }
    }

    internal static int GetIncludeWeight(IContentPack pack, string path)
    {
        return PackStates.TryGetValue(GetPackKey(pack), out var state)
            && state.Weights.TryGetValue(NormalizeRelativePath(path), out int weight) ? weight : 0;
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
        string fullPath = Path.Combine(pack.DirectoryPath, normRel.Replace('/', Path.DirectorySeparatorChar));

        FileInfo fi;
        try
        {
            fi = new FileInfo(fullPath);
            if (!fi.Exists)
            {
                if (PackStates.TryGetValue(GetPackKey(pack), out var preparedState)
                    && preparedState.Prepared.TryRemove(normRel, out var prepared))
                {
                    Interlocked.Increment(ref PreparedHits);
                    return prepared;
                }
                // Case-insensitive fallback on Android/Linux (handled by SMAPI's FileLookup inside ReadJsonFile)
                return pack.ReadJsonFile<ContentConfig>(relativePath);
            }
        }
        catch
        {
            return pack.ReadJsonFile<ContentConfig>(relativePath);
        }

        long fileLen = fi.Length;
        long fileTicks = fi.LastWriteTimeUtc.Ticks;

        string packKey = GetPackKey(pack);
        PackCacheState state = PackStates.GetOrAdd(packKey, static (k, d) => new PackCacheState(GetPackCachePath(d, k)), dir);

        if (!state.LoadedFromDisk)
            EnsureLoaded(state);

        // 1. Check in-memory archive hit
        byte[]? archiveBytes = state.LoadedArchiveBytes;
        Dictionary<string, EntrySlice>? index = state.LoadedIndex;
        if (archiveBytes != null && index != null && index.TryGetValue(normRel, out EntrySlice slice))
        {
            if (slice.FileLength == fileLen && slice.LastWriteTicks == fileTicks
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
            && dirty.Length == fileLen && dirty.Ticks == fileTicks)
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
        ContentConfig? parsed = pack.ReadJsonFile<ContentConfig>(relativePath);
        if (parsed != null)
        {
            try
            {
                byte[] payload = SerializeContentConfig(parsed);
                state.DirtyEntries[normRel] = (fileLen, fileTicks, payload);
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
        int prepared = Interlocked.Exchange(ref PreparedHits, 0);
        monitor.Log($"Content Patcher consumed {prepared} preloaded configs.", LogLevel.Trace);
        long hits = Interlocked.Exchange(ref CacheHits, 0);
        long misses = Interlocked.Exchange(ref CacheMisses, 0);
        if (hits + misses > 0)
            monitor.Log($"ContentConfigBinaryCache: {hits} hits, {misses} misses.", LogLevel.Trace);

        var statesSnapshot = new List<PackCacheState>(PackStates.Values);
        foreach (var state in statesSnapshot)
        {
            state.Finished = true;
            state.Prepared.Clear();
            state.Weights.Clear();
        }
        PackStates.Clear();

        _ = Task.Run(() =>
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
                }
            }
        });
    }


    /*********
    ** Archive I/O
    *********/
    private static string? InitCacheDir()
    {
        try
        {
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
                if (File.Exists(state.CacheFilePath))
                {
                    byte[] bytes = File.ReadAllBytes(state.CacheFilePath);
                    if (TryParseIndex(bytes, out Dictionary<string, EntrySlice> index))
                    {
                        state.LoadedArchiveBytes = bytes;
                        state.LoadedIndex = index;
                    }
                    else
                    {
                        try { File.Delete(state.CacheFilePath); } catch { }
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
            long fileTicks = br.ReadInt64();
            int offset = br.ReadInt32();
            int length = br.ReadInt32();
            if (offset < 0 || length < 0 || offset + length > bytes.Length)
                return false;
            index[relPath] = new EntrySlice(fileLen, fileTicks, offset, length);
        }

        return true;
    }

    private static void WriteMergedArchiveAtomic(PackCacheState state)
    {
        // Merge existing valid entries with newly parsed dirty entries
        var merged = new Dictionary<string, (long Length, long Ticks, byte[] Payload)>(StringComparer.OrdinalIgnoreCase);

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
                    merged[kv.Key] = (kv.Value.FileLength, kv.Value.LastWriteTicks, copy);
                }
            }
        }

        foreach (var kv in state.DirtyEntries)
            merged[kv.Key] = kv.Value;

        if (merged.Count == 0)
            return;

        // Compute header table size first so payload offsets are exact
        using var headerMs = new MemoryStream(merged.Count * 64);
        using var headerBw = new BinaryWriter(headerMs, Encoding.UTF8, leaveOpen: true);

        // First pass: measure header size with dummy offsets
        var ordered = new List<(string Key, long Len, long Ticks, byte[] Payload)>(merged.Count);
        foreach (var kv in merged)
            ordered.Add((kv.Key, kv.Value.Length, kv.Value.Ticks, kv.Value.Payload));

        int headerSize = 4 + 2 + 4; // Magic + Version + Count
        foreach (var item in ordered)
        {
            int strBytes = Encoding.UTF8.GetByteCount(item.Key);
            headerSize += Get7BitEncodedIntSize(strBytes) + strBytes + 8 + 8 + 4 + 4;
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
                bw.Write(item.Len);
                bw.Write(item.Ticks);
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
