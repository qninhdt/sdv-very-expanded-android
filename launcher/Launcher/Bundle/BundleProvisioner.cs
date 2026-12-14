using Android.App;
using Android.Content;
using Java.Util.Zip;
using Launcher.Tool;
using Launcher.UI;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using IOPath = System.IO.Path;

namespace Launcher.Provisioning;

/// <summary>Prepares the files that need a physical path before opening the game.</summary>
internal static class BundleProvisioner
{
    const string ManifestAssetPath = "bundle/bundle-manifest.json";
    const string StateFileName = ".ve-bundle-state.json";

    static string StateFilePath => IOPath.Combine(FileTool.InternalFilesDir, StateFileName);
    static readonly Lazy<ContentLayout> Layout = new(() => ReadAsset<ContentLayout>(Application.Context, ContentLayout.AssetPath));
    static readonly Lazy<ContentUpdateStore> Store = new(() => new(FileTool.InternalFilesDir, Layout.Value));
    internal static readonly RuntimeStore Runtime = new(IOPath.Combine(FileTool.InternalFilesDir, ".svve-runtime"), ApkTool.LauncherBuildCode);
    internal static bool HasPending => ContentStore.PendingVersion.HasValue || Runtime.PendingVersion > 0;

    internal static Stream OpenRuntime(string name)
    {
        if (Runtime.DirectoryPath is string slot && File.Exists(IOPath.Combine(slot, name)))
            return File.OpenRead(IOPath.Combine(slot, name));
        return Application.Context.Assets!.Open($"bundle/{name}");
    }

    internal static ContentUpdateStore ContentStore => Store.Value;

    internal static JObject? TryReadBundledManifest(Context context)
    {
        try
        {
            using var stream = context.Assets?.Open(ManifestAssetPath);
            if (stream is null)
                return null;
            using var reader = new StreamReader(stream);
            return JObject.Parse(reader.ReadToEnd());
        }
        catch
        {
            return null;
        }
    }

    internal static JObject? ReadInstalledState()
    {
        try
        {
            if (!File.Exists(StateFilePath))
                return null;
            return JObject.Parse(File.ReadAllText(StateFilePath));
        }
        catch
        {
            return null;
        }
    }

    internal static string? ReadInstalledBundleId()
    {
        return ReadInstalledState()?["bundleId"]?.ToString();
    }

    internal static bool NeedsProvisioning(Context context)
    {
        var manifest = TryReadBundledManifest(context);
        if (manifest is null)
            return false;

        var state = ReadInstalledState();
        return !SMAPIInstaller.IsInstalled
            || state?["smapiSha256"]?.ToString() != manifest["smapi"]?["sha256"]?.ToString()
            || state?["layout"]?.ToString() != Layout.Value.Id
            || ContentStore.Installed?.Layout != Layout.Value.Id
            || ContentStore.Installed.MinimumAppCode > ApkTool.LauncherBuildCode
            || !Directory.Exists(ModInstaller.ModsDirPath);
    }

    /// <summary>
    /// Publish the already-parsed streamed asset inventory into AppContext so SMAPI (<c>ApkContent</c>) and
    /// Content Patcher (<c>ContentConfigBinaryCache</c>) do not re-parse 6.2 MB of JSON 2 more times on boot.
    /// </summary>
    internal static void PublishSharedStreamedInventory()
    {
        try
        {
            var active = ContentStore.Installed;
            var layout = Layout.Value;
            if (active?.Layout is null || layout?.Id != active.Layout)
                return;

            var streamed = new System.Collections.Generic.Dictionary<string, (string AssetName, long Size, string Sha256)>(
                active.Files.Count,
                StringComparer.OrdinalIgnoreCase
            );
            foreach (var (path, file) in active.Files)
            {
                if (layout.TryGetStreamed(path, file, out var asset))
                    streamed[path] = (asset.Name, file.Size, file.Sha256);
            }

            AppContext.SetData("SVVE.StreamedAssets", (FileTool.InternalFilesDir, streamed));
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

        string bundleId = manifest["bundleId"]?.ToString() ?? "unknown";
        string smapiSha = manifest["smapi"]?["sha256"]?.ToString() ?? "";
        var state = ReadInstalledState();
        var timer = System.Diagnostics.Stopwatch.StartNew();

        if (!SMAPIInstaller.IsInstalled || state?["smapiSha256"]?.ToString() != smapiSha)
            ExtractSmapiFromAsset();

        if (state?["layout"]?.ToString() != Layout.Value.Id
            || ContentStore.Installed?.Layout != Layout.Value.Id
            || ContentStore.Installed.MinimumAppCode > ApkTool.LauncherBuildCode
            || !Directory.Exists(ModInstaller.ModsDirPath))
        {
            TaskTool.SetProgress(10);
            var embedded = ReadAsset<ContentIndex>(context, $"bundle/{ContentUpdateStore.IndexName}");
            ContentStore.PrepareBaseline(embedded, ApkTool.LauncherBuildCode,
                name => context.Assets!.Open($"bundle/{name}"));
        }

        var nextState = new JObject
        {
            ["bundleId"] = bundleId,
            ["smapiSha256"] = smapiSha,
            ["layout"] = Layout.Value.Id
        };
        FileTool.MakeSureFilePath(StateFilePath);
        File.WriteAllText(StateFilePath + ".new", nextState.ToString());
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
