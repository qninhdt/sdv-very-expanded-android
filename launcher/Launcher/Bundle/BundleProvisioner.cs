using Android.App;
using Android.Content;
using Java.Util.Zip;
using Launcher.Tool;
using Launcher.UI;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Threading.Tasks;
using IOPath = System.IO.Path;

namespace Launcher.Provisioning;

/// <summary>
/// Provisions the SMAPI runtime and Very Expanded modpack embedded inside APK assets
/// (Assets/bundle/smapi.zip + Assets/bundle/modpack.zip + Assets/bundle/bundle-manifest.json).
/// Streams directly from APK assets using Java.Util.Zip.ZipInputStream (~256 KB RAM, zero temp zip copy)
/// and never touches user Saves/.
/// </summary>
internal static class BundleProvisioner
{
    const string ManifestAssetPath = "bundle/bundle-manifest.json";
    const string SmapiAssetPath = "bundle/smapi.zip";
    const string ModpackAssetPath = "bundle/modpack.zip";
    const string StateFileName = ".ve-bundle-state.json";

    static string StateFilePath => IOPath.Combine(FileTool.ExternalFilesDir, StateFileName);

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

    internal static string? ReadInstalledBundleId()
    {
        try
        {
            if (!File.Exists(StateFilePath))
                return null;
            var obj = JObject.Parse(File.ReadAllText(StateFilePath));
            return obj["bundleId"]?.ToString();
        }
        catch
        {
            return null;
        }
    }

    internal static bool NeedsProvisioning(Context context)
    {
        var manifest = TryReadBundledManifest(context);
        if (manifest is null)
            return false;

        string? expectedId = manifest["bundleId"]?.ToString();
        if (string.IsNullOrWhiteSpace(expectedId))
            return false;

        if (!SMAPIInstaller.IsInstalled)
            return true;

        if (!Directory.Exists(ModInstaller.ModsDirPath))
            return true;

        string? installedId = ReadInstalledBundleId();
        return !string.Equals(installedId, expectedId, StringComparison.Ordinal);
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
        string smapiVer = manifest["smapi"]?["version"]?.ToString() ?? "4.5.2.1";
        int totalFiles = manifest["modpack"]?["fileCount"]?.Value<int>() ?? 14000;
        int modCount = manifest["modpack"]?["modCount"]?.Value<int>() ?? 0;

        TaskTool.SetTitle("Installing Very Expanded Bundle");
        TaskTool.SetProgress(1);
        TaskTool.NewLine($"Bundle: {bundleId}");
        TaskTool.NewLine($"[1/2] Installing SMAPI {smapiVer}...");

        ExtractSmapiFromAsset(context);
        TaskTool.SetProgress(5);
        TaskTool.NewLine($"[2/2] Extracting {modCount} mods ({totalFiles} files)...");

        ExtractModpackFromAssetAtomic(context, totalFiles);

        var state = new JObject
        {
            ["bundleId"] = bundleId,
            ["smapiVersion"] = smapiVer,
            ["modCount"] = modCount,
            ["installedAtUtc"] = DateTime.UtcNow.ToString("O"),
        };
        FileTool.MakeSureFilePath(StateFilePath);
        File.WriteAllText(StateFilePath, state.ToString());

        TaskTool.SetProgress(100);
        TaskTool.NewLine("Bundle installation complete! Saves preserved.");
    }

    static void ExtractSmapiFromAsset(Context context)
    {
        string targetDir = GameAssemblyManager.AssembliesDirPath;
        FileTool.MakeSureDirectory(targetDir);

        using var rawStream = context.Assets!.Open(SmapiAssetPath);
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
            zis.CloseEntry();
        }
    }

    static void ExtractModpackFromAssetAtomic(Context context, int expectedTotalFiles)
    {
        string modsDir = ModInstaller.ModsDirPath;
        string stagingDir = modsDir + ".new";
        string backupDir = modsDir + ".old";

        if (Directory.Exists(stagingDir))
            Directory.Delete(stagingDir, recursive: true);
        if (Directory.Exists(backupDir))
            Directory.Delete(backupDir, recursive: true);
        Directory.CreateDirectory(stagingDir);

        int extracted = 0;
        int lastPercent = 5;

        using (var rawStream = context.Assets!.Open(ModpackAssetPath))
        using (var buffered = new BufferedStream(rawStream, 256 * 1024))
        using (var zis = new ZipInputStream(buffered))
        {
            byte[] buffer = new byte[128 * 1024];
            ZipEntry? entry;
            while ((entry = zis.NextEntry) != null)
            {
                if (entry.IsDirectory)
                    continue;

                string relPath = entry.Name.Replace('\\', '/');
                if (string.IsNullOrEmpty(relPath))
                    continue;

                string destPath = FileTool.SafeJoin(stagingDir, relPath);
                FileTool.MakeSureFilePath(destPath);
                using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024))
                {
                    int read;
                    while ((read = zis.Read(buffer, 0, buffer.Length)) > 0)
                        fs.Write(buffer, 0, read);
                }
                zis.CloseEntry();

                extracted++;
                if (expectedTotalFiles > 0 && (extracted % 150 == 0 || extracted == expectedTotalFiles))
                {
                    int pct = 5 + (int)(Math.Min(1.0, (double)extracted / expectedTotalFiles) * 90.0);
                    if (pct > lastPercent)
                    {
                        lastPercent = pct;
                        TaskTool.SetProgress(pct);
                    }
                }
            }
        }

        TaskTool.NewLine($"Extracted {extracted} files. Activating Mods folder...");
        TaskTool.SetProgress(97);

        if (Directory.Exists(modsDir))
            Directory.Move(modsDir, backupDir);
        Directory.Move(stagingDir, modsDir);

        if (Directory.Exists(backupDir))
        {
            try
            {
                Directory.Delete(backupDir, recursive: true);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Non-fatal: failed to clean Mods.old: " + ex.Message);
            }
        }
    }
}
