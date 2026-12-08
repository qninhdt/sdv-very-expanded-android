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
    const string I18nAssetPath = "bundle/i18n.zip";
    const string StateFileName = ".ve-bundle-state.json";

    static string StateFilePath => IOPath.Combine(FileTool.ExternalFilesDir, StateFileName);
    static string I18nDirPath => IOPath.Combine(FileTool.ExternalFilesDir, "i18n");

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

        string? expectedId = manifest["bundleId"]?.ToString();
        if (string.IsNullOrWhiteSpace(expectedId))
            return false;

        if (!SMAPIInstaller.IsInstalled)
            return true;

        if (!Directory.Exists(ModInstaller.ModsDirPath))
            return true;

        string? expectedI18nSha = manifest["i18n"]?["sha256"]?.ToString();
        if (!string.IsNullOrEmpty(expectedI18nSha) && !Directory.Exists(I18nDirPath))
            return true;

        var state = ReadInstalledState();
        if (state is null)
            return true;

        string? expectedSmapiSha = manifest["smapi"]?["sha256"]?.ToString();
        string? expectedModpackSha = manifest["modpack"]?["sha256"]?.ToString();
        string? installedSmapiSha = state["smapiSha256"]?.ToString();
        string? installedModpackSha = state["modpackSha256"]?.ToString();
        string? installedI18nSha = state["i18nSha256"]?.ToString();

        // If split SHAs are tracked, check each independently; otherwise fall back to combined bundleId
        if (!string.IsNullOrEmpty(expectedSmapiSha) && !string.IsNullOrEmpty(expectedModpackSha)
            && !string.IsNullOrEmpty(installedSmapiSha) && !string.IsNullOrEmpty(installedModpackSha))
        {
            bool i18nChanged = !string.IsNullOrEmpty(expectedI18nSha)
                && !string.Equals(installedI18nSha, expectedI18nSha, StringComparison.Ordinal);
            return !string.Equals(installedSmapiSha, expectedSmapiSha, StringComparison.Ordinal)
                || !string.Equals(installedModpackSha, expectedModpackSha, StringComparison.Ordinal)
                || i18nChanged;
        }

        string? installedId = state["bundleId"]?.ToString();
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
        string smapiSha = manifest["smapi"]?["sha256"]?.ToString() ?? "";
        string modpackSha = manifest["modpack"]?["sha256"]?.ToString() ?? "";
        string i18nSha = manifest["i18n"]?["sha256"]?.ToString() ?? "";
        int totalFiles = manifest["modpack"]?["fileCount"]?.Value<int>() ?? 14000;
        int modCount = manifest["modpack"]?["modCount"]?.Value<int>() ?? 0;
        int i18nFiles = manifest["i18n"]?["fileCount"]?.Value<int>() ?? 0;

        var prevState = ReadInstalledState();
        string? prevSmapiSha = prevState?["smapiSha256"]?.ToString();
        string? prevModpackSha = prevState?["modpackSha256"]?.ToString();
        string? prevI18nSha = prevState?["i18nSha256"]?.ToString();

        bool needSmapi = !SMAPIInstaller.IsInstalled
            || string.IsNullOrEmpty(smapiSha)
            || !string.Equals(prevSmapiSha, smapiSha, StringComparison.Ordinal);
        bool needModpack = !Directory.Exists(ModInstaller.ModsDirPath)
            || string.IsNullOrEmpty(modpackSha)
            || !string.Equals(prevModpackSha, modpackSha, StringComparison.Ordinal);
        bool needI18n = !string.IsNullOrEmpty(i18nSha)
            && (!Directory.Exists(I18nDirPath) || !string.Equals(prevI18nSha, i18nSha, StringComparison.Ordinal));

        TaskTool.SetTitle(L10nTool.T("Installing Very Expanded Bundle"));
        TaskTool.SetProgress(1);
        TaskTool.NewLine($"Bundle: {bundleId}");

        if (needSmapi)
        {
            TaskTool.NewLine(string.Format(L10nTool.T("[1/3] Installing SMAPI {0}..."), smapiVer));
            ExtractSmapiFromAsset(context);
        }
        else
        {
            TaskTool.NewLine(string.Format(L10nTool.T("[1/3] SMAPI {0} up-to-date (skipped)."), smapiVer));
        }
        TaskTool.SetProgress(5);

        if (needModpack)
        {
            TaskTool.NewLine(string.Format(L10nTool.T("[2/3] Extracting {0} mods ({1} files)..."), modCount, totalFiles));
            ExtractModpackFromAssetAtomic(context, totalFiles);
        }
        else
        {
            TaskTool.NewLine(string.Format(L10nTool.T("[2/3] Modpack ({0} mods) up-to-date (skipped)."), modCount));
            TaskTool.SetProgress(92);
        }

        if (needI18n)
        {
            TaskTool.NewLine(string.Format(L10nTool.T("[3/3] Extracting translations ({0} files)..."), i18nFiles));
            ExtractDirectoryFromAssetAtomic(context, I18nAssetPath, I18nDirPath);
        }
        else if (!string.IsNullOrEmpty(i18nSha))
        {
            TaskTool.NewLine(L10nTool.T("[3/3] Translations up-to-date (skipped)."));
        }
        TaskTool.SetProgress(99);

        var state = new JObject
        {
            ["bundleId"] = bundleId,
            ["smapiSha256"] = smapiSha,
            ["modpackSha256"] = modpackSha,
            ["i18nSha256"] = i18nSha,
            ["smapiVersion"] = smapiVer,
            ["modCount"] = modCount,
            ["installedAtUtc"] = DateTime.UtcNow.ToString("O"),
        };
        FileTool.MakeSureFilePath(StateFilePath);
        File.WriteAllText(StateFilePath, state.ToString());

        TaskTool.SetProgress(100);
        TaskTool.NewLine(L10nTool.T("Bundle installation complete! Saves preserved."));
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
            if (entry.Time > 0)
            {
                try { File.SetLastWriteTimeUtc(destPath, DateTimeOffset.FromUnixTimeMilliseconds(entry.Time).UtcDateTime); } catch { }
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
                if (entry.Time > 0)
                {
                    try { File.SetLastWriteTimeUtc(destPath, DateTimeOffset.FromUnixTimeMilliseconds(entry.Time).UtcDateTime); } catch { }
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

    static void ExtractDirectoryFromAssetAtomic(Context context, string assetPath, string targetDir)
    {
        string stagingDir = targetDir + ".new";
        string backupDir = targetDir + ".old";

        if (Directory.Exists(stagingDir))
            Directory.Delete(stagingDir, recursive: true);
        if (Directory.Exists(backupDir))
            Directory.Delete(backupDir, recursive: true);
        Directory.CreateDirectory(stagingDir);

        using (var rawStream = context.Assets!.Open(assetPath))
        using (var buffered = new BufferedStream(rawStream, 64 * 1024))
        using (var zis = new ZipInputStream(buffered))
        {
            byte[] buffer = new byte[64 * 1024];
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
                if (entry.Time > 0)
                {
                    try { File.SetLastWriteTimeUtc(destPath, DateTimeOffset.FromUnixTimeMilliseconds(entry.Time).UtcDateTime); } catch { }
                }
                zis.CloseEntry();
            }
        }

        if (Directory.Exists(targetDir))
            Directory.Move(targetDir, backupDir);
        Directory.Move(stagingDir, targetDir);

        if (Directory.Exists(backupDir))
        {
            try { Directory.Delete(backupDir, recursive: true); } catch { }
        }
    }
}
