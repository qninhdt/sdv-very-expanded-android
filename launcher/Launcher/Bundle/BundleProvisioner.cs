using Android.App;
using Android.Content;
using Java.Util.Zip;
using Launcher.Tool;
using Launcher.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using IOPath = System.IO.Path;

namespace Launcher.Provisioning;

/// <summary>Prepares the files that need a physical path before opening the game.</summary>
internal static class BundleProvisioner
{
    const string ManifestAssetPath = "bundle/bundle-manifest.json";
    const string CpbinSeedAssetPath = "bundle/cpbin-seed.bin";
    const string StateFileName = ".ve-bundle-state.json";

    internal sealed record BundledManifestInfo(string BundleId, string SmapiSha256);
    internal sealed record InstalledStateInfo(
        string? BundleId,
        string? SmapiSha256,
        string? Layout,
        long? MinimumAppCode,
        long? IndexLength,
        long? IndexTicks);

    static string StateFilePath => IOPath.Combine(FileTool.InternalFilesDir, StateFileName);
    static readonly Lazy<ContentLayout> Layout = new(() => ReadLayout(Application.Context));
    static readonly Lazy<ContentUpdateStore> Store = new(() => new(FileTool.InternalFilesDir, Layout.Value));
    internal static readonly RuntimeStore Runtime = new(IOPath.Combine(FileTool.InternalFilesDir, ".svve-runtime"), ApkTool.LauncherBuildCode);
    internal static bool HasPending => ContentStore.PendingVersion.HasValue || Runtime.PendingVersion > 0;

    static BundledManifestInfo? cachedManifest;
    static bool manifestLoaded;
    static string? binaryLayoutId;
    static Dictionary<string, (string AssetName, long Size, string Sha256)>? binaryStreamedAssets;
    static bool binaryLayoutAttempted;
    static bool fastWarmBootVerified;

    internal static Stream OpenRuntime(string name)
    {
        if (Runtime.DirectoryPath is string slot && File.Exists(IOPath.Combine(slot, name)))
            return File.OpenRead(IOPath.Combine(slot, name));
        return Application.Context.Assets!.Open($"bundle/{name}");
    }

    internal static ContentUpdateStore ContentStore => Store.Value;

    internal static BundledManifestInfo? TryReadBundledManifest(Context context)
    {
        if (manifestLoaded)
            return cachedManifest;

        manifestLoaded = true;
        try
        {
            using var stream = context.Assets?.Open(ManifestAssetPath);
            if (stream is null)
                return null;
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;
            string bundleId = root.TryGetProperty("bundleId", out var bProp) ? bProp.GetString() ?? "unknown" : "unknown";
            string smapiSha = root.TryGetProperty("smapi", out var smapiObj)
                && smapiObj.ValueKind == JsonValueKind.Object
                && smapiObj.TryGetProperty("sha256", out var shaProp)
                ? shaProp.GetString() ?? ""
                : "";
            cachedManifest = new BundledManifestInfo(bundleId, smapiSha);
            return cachedManifest;
        }
        catch
        {
            cachedManifest = null;
            return null;
        }
    }

    internal static InstalledStateInfo? ReadInstalledState()
    {
        try
        {
            if (!File.Exists(StateFilePath))
                return null;
            using var stream = File.OpenRead(StateFilePath);
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;
            string? bundleId = root.TryGetProperty("bundleId", out var p1) ? p1.GetString() : null;
            string? smapiSha = root.TryGetProperty("smapiSha256", out var p2) ? p2.GetString() : null;
            string? layout = root.TryGetProperty("layout", out var p3) ? p3.GetString() : null;
            long? minAppCode = root.TryGetProperty("minimumAppCode", out var p4) && p4.TryGetInt64(out long v4) ? v4 : null;
            long? indexLen = root.TryGetProperty("indexLength", out var p5) && p5.TryGetInt64(out long v5) ? v5 : null;
            long? indexTicks = root.TryGetProperty("indexTicks", out var p6) && p6.TryGetInt64(out long v6) ? v6 : null;
            return new InstalledStateInfo(bundleId, smapiSha, layout, minAppCode, indexLen, indexTicks);
        }
        catch
        {
            return null;
        }
    }

    internal static string? ReadInstalledBundleId()
    {
        return ReadInstalledState()?.BundleId;
    }

    static bool TryEnsureBinaryStreamedAssets(Context context)
    {
        if (binaryLayoutAttempted)
            return binaryLayoutId != null && binaryStreamedAssets != null;

        binaryLayoutAttempted = true;
        try
        {
            using var stream = TryOpenAsset(context, ContentLayout.BinaryAssetPath);
            if (stream is null)
                return false;
            if (ContentLayout.TryReadBinary(stream, buildContentLayout: false, out string? id, out _, out var streamed)
                && !string.IsNullOrEmpty(id)
                && streamed is { Count: > 0 })
            {
                binaryLayoutId = id;
                binaryStreamedAssets = streamed;
                return true;
            }
        }
        catch
        {
            // Fall back to JSON layout cleanly.
        }
        return false;
    }

    static ContentLayout ReadLayout(Context context)
    {
        try
        {
            using var binStream = TryOpenAsset(context, ContentLayout.BinaryAssetPath);
            if (binStream != null
                && ContentLayout.TryReadBinary(binStream, buildContentLayout: true, out string? id, out ContentLayout? layout, out var streamed)
                && layout != null)
            {
                binaryLayoutAttempted = true;
                binaryLayoutId = id;
                binaryStreamedAssets = streamed;
                return layout;
            }
        }
        catch
        {
            // Fall back to JSON layout cleanly.
        }

        return ReadAsset<ContentLayout>(context, ContentLayout.AssetPath);
    }

    static Stream? TryOpenAsset(Context context, string path)
    {
        try
        {
            return context.Assets?.Open(path);
        }
        catch
        {
            return null;
        }
    }

    internal static bool NeedsProvisioning(Context context)
    {
        fastWarmBootVerified = false;
        var manifest = TryReadBundledManifest(context);
        if (manifest is null)
            return false;

        var state = ReadInstalledState();
        if (!SMAPIInstaller.IsInstalled
            || state?.SmapiSha256 != manifest.SmapiSha256
            || !Directory.Exists(ModInstaller.ModsDirPath))
            return true;

        // Fast warm-boot path: when bundle/content-layout.bin is present and the installed
        // .svve-content-index.json has the exact (length, mtime) recorded right after baseline
        // provisioning (i.e. no delta update mutated it), skip parsing 5.9 MiB of JSON completely.
        if (TryEnsureBinaryStreamedAssets(context)
            && state.Layout == binaryLayoutId
            && state.MinimumAppCode is long minAppCode && minAppCode <= ApkTool.LauncherBuildCode
            && state.IndexLength is long expectedLen
            && state.IndexTicks is long expectedTicks)
        {
            string indexPath = IOPath.Combine(FileTool.InternalFilesDir, ContentLayout.InstalledIndexName);
            var fi = new FileInfo(indexPath);
            if (fi.Exists && fi.Length == expectedLen && fi.LastWriteTimeUtc.Ticks == expectedTicks)
            {
                fastWarmBootVerified = true;
                return false;
            }
        }

        return state.Layout != Layout.Value.Id
            || ContentStore.Installed?.Layout != Layout.Value.Id
            || ContentStore.Installed.MinimumAppCode > ApkTool.LauncherBuildCode;
    }

    /// <summary>
    /// Publish the already-parsed streamed asset inventory into AppContext so SMAPI (<c>ApkContent</c>) and
    /// Content Patcher (<c>ContentConfigBinaryCache</c>) do not re-parse 6.2 MB of JSON 2 more times on boot.
    /// Also publishes the portable <c>cpbin-seed.bin</c> opener for cold-start Content Patcher seeding.
    /// </summary>
    internal static void PublishSharedStreamedInventory()
    {
        try
        {
            AppContext.SetData("SVVE.CpbinSeedOpener", (Func<Stream?>)(() => TryOpenAsset(Application.Context, CpbinSeedAssetPath)));

            if (fastWarmBootVerified && binaryStreamedAssets is { Count: > 0 } fastStreamed)
            {
                AppContext.SetData("SVVE.StreamedAssets", (FileTool.InternalFilesDir, fastStreamed));
                // Drop static reference so SCore can free SVVE.StreamedAssets after Tick 2.
                binaryStreamedAssets = null;
                return;
            }

            var active = ContentStore.Installed;
            var layout = Layout.Value;
            if (active?.Layout is null || layout?.Id != active.Layout)
                return;

            var streamed = new Dictionary<string, (string AssetName, long Size, string Sha256)>(
                active.Files.Count,
                StringComparer.OrdinalIgnoreCase
            );
            foreach (var (path, file) in active.Files)
            {
                if (layout.TryGetStreamed(path, file, out var asset))
                    streamed[path] = (asset.Name, file.Size, file.Sha256);
            }

            AppContext.SetData("SVVE.StreamedAssets", (FileTool.InternalFilesDir, streamed));
            binaryStreamedAssets = null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"SVVE shared inventory publish skipped: {ex.Message}");
        }
    }

    static T ReadAsset<T>(Context context, string path)
    {
        using var stream = context.Assets!.Open(path);
        return JsonSerializer.Deserialize<T>(stream, ContentUpdateStore.Json)
            ?? throw new InvalidDataException($"Missing embedded SVVE data at {path}.");
    }

    internal static void ProvisionIfNeeded(Activity activity, Action? onCompleted = null)
    {
        if (!NeedsProvisioning(activity))
        {
            onCompleted?.Invoke();
            return;
        }

        TaskTool.Run(activity, async () =>
        {
            ProvisionInsideTask(activity);
            TaskTool.RunMainThread(() =>
            {
                SMAPIInstaller.OnInstalledSMAPI?.Invoke();
                onCompleted?.Invoke();
            });
            await Task.CompletedTask;
        });
    }

    internal static void ProvisionInsideTask(Context context)
    {
        var manifest = TryReadBundledManifest(context);
        if (manifest is null)
            return;

        string bundleId = manifest.BundleId;
        string smapiSha = manifest.SmapiSha256;
        var state = ReadInstalledState();
        var timer = System.Diagnostics.Stopwatch.StartNew();

        if (!SMAPIInstaller.IsInstalled || state?.SmapiSha256 != smapiSha)
            ExtractSmapiFromAsset();

        bool ranBaseline = false;
        if (state?.Layout != Layout.Value.Id
            || ContentStore.Installed?.Layout != Layout.Value.Id
            || ContentStore.Installed.MinimumAppCode > ApkTool.LauncherBuildCode
            || !Directory.Exists(ModInstaller.ModsDirPath))
        {
            TaskTool.SetProgress(10);
            var embedded = ReadAsset<ContentIndex>(context, $"bundle/{ContentUpdateStore.IndexName}");
            ContentStore.PrepareBaseline(embedded, ApkTool.LauncherBuildCode,
                name => context.Assets!.Open($"bundle/{name}"));
            ranBaseline = true;
        }

        long? indexLen = null;
        long? indexTicks = null;
        long? minAppCode = ContentStore.Installed?.MinimumAppCode;
        // Only record fast warm-boot stat fingerprint when the installed content index matches the
        // APK baseline (or right after PrepareBaseline when no delta overrides exist).
        if (ranBaseline || ContentStore.Installed?.Layout == Layout.Value.Id)
        {
            // Verify every file in Installed matches the APK baseline before enabling fast warm-boot,
            // so a preserved newer delta update never gets masked by the APK's baseline binary layout.
            bool matchesBaseline = true;
            if (TryEnsureBinaryStreamedAssets(context) && binaryStreamedAssets != null && ContentStore.Installed != null)
            {
                int streamedMatches = 0;
                foreach (var (path, file) in ContentStore.Installed.Files)
                {
                    if (Layout.Value.TryGetStreamed(path, file, out _))
                    {
                        if (!binaryStreamedAssets.TryGetValue(path, out var bin)
                            || bin.Size != file.Size
                            || !bin.Sha256.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                        {
                            matchesBaseline = false;
                            break;
                        }
                        streamedMatches++;
                    }
                }
                if (streamedMatches != binaryStreamedAssets.Count)
                    matchesBaseline = false;
            }
            else
            {
                matchesBaseline = false;
            }

            if (matchesBaseline)
            {
                var fi = new FileInfo(ContentStore.IndexPath);
                if (fi.Exists)
                {
                    indexLen = fi.Length;
                    indexTicks = fi.LastWriteTimeUtc.Ticks;
                    fastWarmBootVerified = true;
                }
            }
        }

        var nextState = new InstalledStateInfo(
            bundleId,
            smapiSha,
            Layout.Value.Id,
            minAppCode,
            indexLen,
            indexTicks);
        FileTool.MakeSureFilePath(StateFilePath);
        string serialized = JsonSerializer.Serialize(nextState, ContentUpdateStore.Json);
        File.WriteAllText(StateFilePath + ".new", serialized);
        File.Move(StateFilePath + ".new", StateFilePath, overwrite: true);

        TaskTool.SetProgress(100);
        Console.WriteLine($"SVVE bootstrap complete in {timer.Elapsed.TotalSeconds:F2}s");
    }

    static void ExtractSmapiFromAsset()
    {
        string targetDir = GameAssemblyManager.AssembliesDirPath;
        FileTool.MakeSureDirectory(targetDir);

        using var rawStream = OpenRuntime("smapi.zip");
        using var buffered = new BufferedStream(rawStream, 64 * 1024);
        using var zis = new ZipInputStream(buffered);
        byte[] buffer = new byte[64 * 1024];

        ZipEntry? entry;
        while ((entry = zis.NextEntry) != null)
        {
            if (entry.IsDirectory)
                continue;

            string fullName = entry.Name.Replace('\\', '/');
            int slash = fullName.IndexOf('/');
            string relPath = slash >= 0 ? fullName.Substring(slash + 1) : fullName;
            if (string.IsNullOrEmpty(relPath))
                continue;

            string destPath = FileTool.SafeJoin(targetDir, relPath);
            FileTool.MakeSureFilePath(destPath);
            using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024))
            {
                int read;
                while ((read = zis.Read(buffer, 0, buffer.Length)) > 0)
                    fs.Write(buffer, 0, read);
            }
            if (entry.Time > 0)
            {
                try { File.SetLastWriteTimeUtc(destPath, DateTimeOffset.FromUnixTimeMilliseconds(entry.Time).UtcDateTime); } catch { }
            }
            zis.CloseEntry();
        }
    }

}
