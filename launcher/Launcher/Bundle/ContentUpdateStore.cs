using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;

namespace Launcher.Provisioning;

internal sealed record ContentDelta(int Version, long MinimumAppCode, int From, Dictionary<string, ContentFile> Files, string[] Removed);

internal sealed class ContentUpdateStore(string root, ContentLayout? layout = null)
{
    internal static JsonSerializerOptions Json => ContentLayout.Json;
    internal const string IndexName = "content-index.json";
    internal string IndexPath => Path.Combine(root, ContentLayout.InstalledIndexName);
    string Transaction => Path.Combine(root, ".svve-content-update");
    string PlanPath => Path.Combine(Transaction, "plan.json");
    string ApplyingPath => Path.Combine(Transaction, "applying");
    string Staging => Path.Combine(Transaction, "new");
    string Backup => Path.Combine(Transaction, "original");
    string PreviousIndexPath => Path.Combine(Transaction, "previous.json");
    string NextIndexPath => Path.Combine(Transaction, IndexName);

    internal sealed record Change(string Path, bool HadOriginal, bool Remove);
    internal sealed record Plan(int? From, int Target, Change[] Changes, bool Baseline = false);

    ContentIndex? installed;
    internal ContentIndex? Installed => installed ??= File.Exists(IndexPath) ? Read<ContentIndex>(IndexPath) : null;
    internal int? PendingVersion => !File.Exists(ApplyingPath) && File.Exists(PlanPath) && Read<Plan>(PlanPath) is { Baseline: false } pending ? pending.Target : null;

    internal void SetInstalled(ContentIndex index)
    {
        WriteAtomic(IndexPath, index);
        installed = index;
    }

    bool IsStreamed(string path, ContentFile file) => layout?.TryGetStreamed(path, file, out _) == true;

    internal void PrepareBaseline(ContentIndex embedded, long appCode, Func<string, Stream> open)
    {
        if (layout is null)
            throw new InvalidOperationException("The APK content layout is missing.");
        ValidateInventory(embedded);
        if (embedded.MinimumAppCode > appCode)
            throw new InvalidDataException("The APK's embedded content requires a newer app.");

        var current = Installed;
        if (current is not null)
            ValidateInventory(current);

        // Keep newer content only when every file can still be provided after replacing the APK.
        var target = current is not null && current.Version > embedded.Version && current.MinimumAppCode <= appCode
            && current.Files.All(item => embedded.Files.TryGetValue(item.Key, out var bundled) && bundled == item.Value
                || File.Exists(LocalPath(root, item.Key)))
            ? current
            : embedded;
        target = target with { Layout = layout.Id };

        ClearTransaction();
        try
        {
            var changes = new List<Change>();
            foreach (var (path, file) in target.Files)
            {
                bool exists = File.Exists(LocalPath(root, path));
                if (IsStreamed(path, file))
                {
                    if (exists)
                        changes.Add(new Change(path, HadOriginal: true, Remove: true));
                }
                else if (!exists || current?.Files.GetValueOrDefault(path) != file)
                {
                    string staged = LocalPath(Staging, path);
                    Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
                    using var source = open(layout.Files[path].Name);
                    using var output = File.Create(staged);
                    source.CopyTo(output);
                    changes.Add(new Change(path, exists, Remove: false));
                }
            }
            if (current is not null)
            {
                foreach (string path in current.Files.Keys.Except(target.Files.Keys, StringComparer.Ordinal))
                    AddRemoval(changes, path);
            }

            Directory.CreateDirectory(Transaction);
            WriteAtomic(NextIndexPath, target);
            var plan = new Plan(current?.Version, target.Version, Ordered(changes), Baseline: true);
            WriteAtomic(PlanPath, plan);
            Commit(plan, target);
        }
        catch
        {
            Recover();
            throw;
        }

        foreach (var (path, asset) in layout.Files)
        {
            if (!IsConfig(path))
                continue;
            string destination = LocalPath(root, path);
            if (File.Exists(destination))
                continue;
            // Don't recreate a pack that the active content removed.
            string manifest = path[..(path.LastIndexOf('/') + 1)] + "manifest.json";
            if (!target.Files.ContainsKey(manifest) && !Directory.Exists(Path.GetDirectoryName(destination)))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using (var source = open(asset.Name))
            using (var output = File.Create(destination + ".new"))
                source.CopyTo(output);
            File.Move(destination + ".new", destination, overwrite: true);
        }
    }

    internal void Stage(string archivePath, int expectedTarget, int? expectedSource, long appCode, CancellationToken cancellation)
    {
        if (File.Exists(ApplyingPath))
            throw new InvalidOperationException("A content update is being applied.");

        ContentIndex current = Installed ?? throw new InvalidDataException("SVVE content is missing.");
        if (expectedSource is int source && current.Version != source)
            throw new InvalidDataException("The delta does not match the installed content.");

        using var zip = ZipFile.OpenRead(archivePath);
        var metadata = zip.GetEntry(expectedSource.HasValue ? "content-delta.json" : IndexName);
        if (metadata is null || metadata.Length > 16 * 1024 * 1024)
            throw new InvalidDataException("Invalid content inventory.");

        ContentIndex target;
        HashSet<string> changed;
        using (var stream = metadata.Open())
        {
            if (expectedSource.HasValue)
            {
                var delta = JsonSerializer.Deserialize<ContentDelta>(stream, Json);
                if (delta is null || delta.From != expectedSource || delta.Files is null || delta.Removed is null)
                    throw new InvalidDataException("Invalid content delta.");
                var files = new Dictionary<string, ContentFile>(current.Files, StringComparer.Ordinal);
                foreach (string path in delta.Removed)
                {
                    if (!files.Remove(path) || delta.Files.ContainsKey(path))
                        throw new InvalidDataException($"Invalid removed file: {path}");
                }
                foreach (var (path, file) in delta.Files)
                    files[path] = file;
                changed = delta.Files.Keys.ToHashSet(StringComparer.Ordinal);
                target = new ContentIndex(delta.Version, delta.MinimumAppCode, files);
            }
            else
            {
                target = JsonSerializer.Deserialize<ContentIndex>(stream, Json) ?? throw new InvalidDataException("Invalid content inventory.");
                ValidateInventory(target);
                changed = target.Files
                    .Where(item => !current.Files.TryGetValue(item.Key, out var old) || old != item.Value
                        || (!IsStreamed(item.Key, item.Value) && !File.Exists(LocalPath(root, item.Key))))
                    .Select(item => item.Key)
                    .ToHashSet(StringComparer.Ordinal);
            }
        }

        if (target.Version != expectedTarget || target.Version <= current.Version || target.MinimumAppCode > appCode)
            throw new InvalidDataException("This content update is incompatible.");
        ValidateInventory(target);
        ValidateInventory(current);
        target = target with { Layout = current.Layout };

        var removed = current.Files.Keys.Except(target.Files.Keys, StringComparer.Ordinal);
        var entries = new HashSet<string>(StringComparer.Ordinal);
        var verified = new HashSet<string>(StringComparer.Ordinal);
        var paths = new List<Change>();
        byte[] buffer = new byte[128 * 1024];
        ClearTransaction();
        try
        {
            Directory.CreateDirectory(Staging);
            foreach (var entry in zip.Entries)
            {
                cancellation.ThrowIfCancellationRequested();
                if (entry == metadata)
                    continue;
                if (!entries.Add(entry.FullName) || !target.Files.TryGetValue(entry.FullName, out var file) || entry.Length != file.Size)
                    throw new InvalidDataException($"Invalid archive entry: {entry.FullName}");

                if (changed.Contains(entry.FullName))
                {
                    bool fromApk = IsStreamed(entry.FullName, file);
                    string? staged = fromApk ? null : LocalPath(Staging, entry.FullName);
                    if (staged is not null)
                        Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
                    CopyVerified(entry, file, staged, buffer, cancellation);
                    verified.Add(entry.FullName);
                    if (fromApk)
                        AddRemoval(paths, entry.FullName);
                    else
                        paths.Add(new Change(entry.FullName, File.Exists(LocalPath(root, entry.FullName)), Remove: false));
                }
                else if (expectedSource.HasValue)
                    throw new InvalidDataException($"Unexpected delta entry: {entry.FullName}");
            }
            if (verified.Count != changed.Count || (!expectedSource.HasValue && entries.Count != target.Files.Count))
                throw new InvalidDataException("The content archive is incomplete.");

            foreach (string path in removed)
                AddRemoval(paths, path);

            WriteAtomic(NextIndexPath, target);
            cancellation.ThrowIfCancellationRequested();
            WriteAtomic(PlanPath, new Plan(current.Version, target.Version, Ordered(paths)));
        }
        catch
        {
            ClearTransaction();
            throw;
        }
    }

    internal void Recover()
    {
        if (!File.Exists(ApplyingPath))
        {
            if (!File.Exists(PlanPath) || Read<Plan>(PlanPath).Baseline)
                ClearTransaction();
            return;
        }

        var plan = Read<Plan>(PlanPath);
        if (File.Exists(PreviousIndexPath) || (File.Exists(NextIndexPath) && (plan.Baseline || Installed?.Version != plan.Target)))
        {
            foreach (Change change in plan.Changes.Reverse())
            {
                string target = LocalPath(root, change.Path);
                string backup = LocalPath(Backup, change.Path);
                if (File.Exists(backup))
                {
                    DeleteEmptyDirectory(target);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Move(backup, target, overwrite: true);
                }
                else if (!change.Remove && !change.HadOriginal && File.Exists(target))
                    File.Delete(target);
            }
            if (File.Exists(PreviousIndexPath))
            {
                File.Move(PreviousIndexPath, IndexPath, overwrite: true);
                installed = null;
            }
        }
        ClearTransaction();
    }

    internal void ConfirmLaunch()
    {
        if (File.Exists(PreviousIndexPath))
            ClearTransaction();
    }

    internal bool ApplyPending(long appCode)
    {
        Recover();
        if (!File.Exists(PlanPath))
        {
            ClearTransaction();
            return false;
        }

        var plan = Read<Plan>(PlanPath);
        var next = Read<ContentIndex>(NextIndexPath);
        if (Installed?.Version != plan.From || (layout != null && next.Layout != layout.Id) || next.MinimumAppCode > appCode || next.Version != plan.Target)
        {
            ClearTransaction();
            return false;
        }

        Commit(plan, next);
        return true;
    }

    void Commit(Plan plan, ContentIndex next)
    {
        // Keep the rollback journal until the updated mods reach the title screen.
        if (!plan.Baseline)
            WriteAtomic(PreviousIndexPath, Installed);
        WriteAtomic(ApplyingPath, true);
        try
        {
            // Remove old files first, so a release can replace a file with a directory.
            foreach (var change in plan.Changes)
            {
                string target = LocalPath(root, change.Path);
                string backup = LocalPath(Backup, change.Path);
                if (change.HadOriginal)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Move(target, backup);
                }
                if (!change.Remove)
                {
                    DeleteEmptyDirectory(target);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Move(LocalPath(Staging, change.Path), target);
                }
            }

            File.Move(NextIndexPath, IndexPath, overwrite: true);
            installed = next;
        }
        catch
        {
            Recover();
            throw;
        }

        if (plan.Baseline)
            ClearTransaction();
    }

    void AddRemoval(List<Change> changes, string path)
    {
        if (File.Exists(LocalPath(root, path)))
            changes.Add(new Change(path, HadOriginal: true, Remove: true));
    }

    static Change[] Ordered(List<Change> changes) => changes.OrderByDescending(change => change.Remove).ToArray();

    static void DeleteEmptyDirectory(string path)
    {
        if (!Directory.Exists(path))
            return;
        foreach (string child in Directory.EnumerateDirectories(path))
            DeleteEmptyDirectory(child);
        Directory.Delete(path);
    }

    void ClearTransaction()
    {
        string garbage = Transaction + ".discard";
        if (Directory.Exists(garbage))
            Directory.Delete(garbage, recursive: true);
        if (Directory.Exists(Transaction))
        {
            // Remove the entire journal from view atomically before deleting its files.
            Directory.Move(Transaction, garbage);
            Directory.Delete(garbage, recursive: true);
        }
    }

    static void CopyVerified(ZipArchiveEntry entry, ContentFile file, string? staged, byte[] buffer, CancellationToken cancellation)
    {
        using var source = entry.Open();
        using var target = staged is null ? null : File.Create(staged);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long bytes = 0;
        int count;
        while ((count = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            bytes += count;
            if (bytes > file.Size)
                throw new InvalidDataException($"Invalid size: {entry.FullName}");
            sha.AppendData(buffer, 0, count);
            target?.Write(buffer, 0, count);
        }
        if (bytes != file.Size || !Convert.ToHexString(sha.GetHashAndReset()).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Content hash mismatch: {entry.FullName}");
        target?.Flush(flushToDisk: true);
    }

    static bool IsConfig(string path)
    {
        string name = Path.GetFileName(path);
        return path.StartsWith("Mods/", StringComparison.Ordinal)
            && (name.Equals("config.json", StringComparison.OrdinalIgnoreCase)
                || name.Equals("smapi-config.json", StringComparison.OrdinalIgnoreCase));
    }

    static void ValidateInventory(ContentIndex index)
    {
        if (index.Version < 1 || index.MinimumAppCode < 1 || index.Files is null)
            throw new InvalidDataException("Invalid content inventory.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, file) in index.Files)
        {
            if (!paths.Add(path)
                || !(path.StartsWith("Mods/", StringComparison.Ordinal) || path.StartsWith("i18n/", StringComparison.Ordinal))
                || path.Contains('\\') || path.Contains(':')
                || path.Split('/').Any(piece => piece is "" or "." or ".." || piece.Any(char.IsControl))
                || IsConfig(path)
                || file is null || file.Size < 0 || file.Sha256 is not { Length: 64 } || !file.Sha256.All(Uri.IsHexDigit))
                throw new InvalidDataException($"Invalid managed content: {path}");
        }
        foreach (string path in paths)
            for (int slash = path.LastIndexOf('/'); slash >= 0; slash = path.LastIndexOf('/', slash - 1))
                if (paths.Contains(path[..slash]))
                    throw new InvalidDataException($"Conflicting managed content: {path}");
    }

    static string LocalPath(string directory, string relative)
    {
        string path = Path.GetFullPath(Path.Combine(directory, relative));
        if (!path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException($"Invalid content path: {relative}");
        return path;
    }

    static T Read<T>(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(stream, Json) ?? throw new InvalidDataException($"Invalid update state: {path}");
    }

    static void WriteAtomic<T>(string path, T value)
    {
        string temp = path + ".tmp";
        using (var stream = File.Create(temp))
        {
            JsonSerializer.Serialize(stream, value, Json);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }
}
