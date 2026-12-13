using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Launcher.Provisioning;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Release = Launcher.Game.UpdateManifest.Release;
using FileProvider = AndroidX.Core.Content.FileProvider;

namespace Launcher.Game;

internal static class ReleaseUpdater
{
    const string Repository = "qninhdt/sdv-very-expanded-android";
    const string ReleasesUrl = $"https://api.github.com/repos/{Repository}/releases/latest";
    const string NotificationSetting = "svve_update_notifications";
    const string NotifiedTagSetting = "svve_notified_release";
    const string ChannelId = "svve-updates";
    const int NotificationId = 1151;
    static readonly SemaphoreSlim CheckLock = new(1);
    static readonly SemaphoreSlim DownloadLock = new(1);
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    static readonly string? QaUrl = ReadAsset("qa-release-url.txt")?.Trim();
    static readonly string? PublicKey = ReadAsset("update-public.pem");
    static DateTime lastCheckUtc;
    static bool hasPublishedRelease;
    static volatile Release? available;

    static ReleaseUpdater()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("SVVE-Android");
    }

    internal static string? ReleaseNotes { get; private set; }
    internal static Release? Available => available;
    internal static bool NotificationsEnabled
    {
        get => Preferences.Get(NotificationSetting, false);
        set
        {
            Preferences.Set(NotificationSetting, value);
            if (!value)
            {
                Preferences.Remove(NotifiedTagSetting);
                NotificationManager.FromContext(Application.Context).Cancel(NotificationId);
            }
        }
    }

    static string? ReadAsset(string name)
    {
        try
        {
            using var stream = Application.Context.Assets.Open($"bundle/{name}");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception error) when (error is Java.IO.FileNotFoundException or FileNotFoundException)
        {
            return null;
        }
    }

    internal static async Task<bool> CheckAsync(bool refresh, CancellationToken cancellationToken)
    {
        await CheckLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!refresh && DateTime.UtcNow - lastCheckUtc < TimeSpan.FromMinutes(5))
                return hasPublishedRelease;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            cancellationToken = timeout.Token;
            using var response = await Http.GetAsync(QaUrl ?? ReleasesUrl, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                available = null;
                hasPublishedRelease = false;
            }
            else
            {
                response.EnsureSuccessStatusCode();
                var json = JObject.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                var assets = json["assets"] as JArray ?? throw new InvalidDataException("Invalid release.");
                if (PublicKey is null)
                    throw new InvalidDataException(L10nTool.T("This build has no update verification key."));

                byte[] manifest = await ReadReleaseAsset(assets, "svve-update.json", 64 * 1024, cancellationToken).ConfigureAwait(false);
                byte[] signature = await ReadReleaseAsset(assets, "svve-update.sig", 1024, cancellationToken).ConfigureAwait(false);
                var verified = UpdateManifest.Verify(manifest, signature, PublicKey);
                string? arch = RuntimeInformation.ProcessArchitecture switch
                {
                    Architecture.Arm64 => "arm64",
                    Architecture.X64 => "x64",
                    _ => null
                };
                available = verified.PickUpdate(BundleProvisioner.ContentStore.Installed?.Version ?? 0, ApkTool.LauncherBuildCode, arch, BundleProvisioner.Runtime.Version);
                ReleaseNotes = ((string?)json["body"])?.Trim();
                hasPublishedRelease = true;
            }

            lastCheckUtc = DateTime.UtcNow;
            return hasPublishedRelease;
        }
        finally
        {
            CheckLock.Release();
        }
    }

    static async Task<byte[]> ReadReleaseAsset(JArray assets, string name, int maxSize, CancellationToken cancellationToken)
    {
        var asset = assets.OfType<JObject>().FirstOrDefault(item => (string?)item["name"] == name);
        if (asset is null)
            throw new InvalidDataException($"Release asset missing: {name}");

        using var response = await Http.GetAsync(AssetUri((string?)asset["browser_download_url"] ?? ""),
            HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[maxSize + 1];
        int size = await source.ReadAtLeastAsync(buffer, buffer.Length, false, cancellationToken).ConfigureAwait(false);
        if (size == 0 || size > maxSize)
            throw new InvalidDataException($"Invalid release asset size: {name}");
        return buffer[..size];
    }

    static Uri AssetUri(string value)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var url) && url.UserInfo.Length == 0)
        {
            if (url.Scheme == Uri.UriSchemeHttps && url.Host == "github.com"
                && url.AbsolutePath.StartsWith($"/{Repository}/releases/download/", StringComparison.Ordinal))
                return url;

            if (Uri.TryCreate(QaUrl, UriKind.Absolute, out var qa) && qa.IsLoopback && url.IsLoopback
                && url.Scheme == qa.Scheme && url.Authority == qa.Authority)
                return url;
        }
        throw new InvalidDataException("Invalid SVVE release URL.");
    }

    internal static void NotifyIfAvailable()
    {
        var release = available;
        var context = Application.Context;
        if (!NotificationsEnabled || release is null || IsDownloaded(release) || Preferences.Get(NotifiedTagSetting, "") == release.Id)
            return;
        var manager = NotificationManager.FromContext(context);
        if (!manager.AreNotificationsEnabled())
            return;
        var channel = new NotificationChannel(ChannelId, L10nTool.T("SVVE updates"), NotificationImportance.Default);
        manager.CreateNotificationChannel(channel);
        if (manager.GetNotificationChannel(ChannelId)?.Importance == NotificationImportance.None)
            return;

        using var intent = context.PackageManager.GetLaunchIntentForPackage(context.PackageName);
        using var pending = PendingIntent.GetActivity(context, 0, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        using var notification = new Notification.Builder(context, ChannelId)
            .SetSmallIcon(Android.Resource.Drawable.StatSysDownloadDone)
            .SetContentTitle(L10nTool.T("SVVE update available"))
            .SetContentText($"{L10nTool.T("Version")} {release.Version}")
            .SetContentIntent(pending)
            .SetAutoCancel(true)
            .Build();
        manager.Notify(NotificationId, notification);
        Preferences.Set(NotifiedTagSetting, release.Id);
    }

    static string DownloadDir => Path.Combine(Application.Context.CacheDir.AbsolutePath, ChannelId);
    static string ApkPath(Release release) => Path.Combine(DownloadDir, $"{release.AppCode}-{(release.FullApk ?? release.Asset).Sha256}.apk");

    internal static bool IsDownloaded(Release release)
        => release.IsApk
            ? new FileInfo(ApkPath(release)) is { Exists: true } file && file.Length == (release.FullApk ?? release.Asset).Size
            : release.RuntimeVersion.HasValue ? BundleProvisioner.Runtime.PendingVersion == release.RuntimeVersion
            : BundleProvisioner.ContentStore.PendingVersion == release.ContentVersion;

    internal static async Task DownloadAsync(Release release, IProgress<long> bytes, Action verifying, CancellationToken cancellationToken)
    {
        await DownloadLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsDownloaded(release))
                return;

            Directory.CreateDirectory(DownloadDir);
            foreach (string old in Directory.EnumerateFiles(DownloadDir, "*.apk"))
                File.Delete(old);
            string temp = Path.Combine(DownloadDir, "download.part");
            string apk = temp + ".apk";
            try
            {
                await DownloadFile(release.Asset, temp, bytes, cancellationToken).ConfigureAwait(false);
                verifying();
                if (release.IsApk)
                {
                    if (release.FullApk is { } target)
                        ApkPatch.Apply(Application.Context.ApplicationInfo.SourceDir, temp, apk, target, cancellationToken);
                    else
                        File.Move(temp, apk, true);
                    VerifyPackage(apk, release);
                    File.Move(apk, ApkPath(release), overwrite: true);
                }
                else if (release.RuntimeVersion is int version)
                {
                    BundleProvisioner.Runtime.Stage(temp, version, cancellationToken);
                }
                else
                {
                    BundleProvisioner.ContentStore.Stage(temp, release.ContentVersion!.Value, release.SourceVersion,
                        ApkTool.LauncherBuildCode, cancellationToken);
                }
            }
            finally
            {
                File.Delete(temp);
                File.Delete(apk);
            }
        }
        finally
        {
            DownloadLock.Release();
        }
    }

    static async Task DownloadFile(UpdateAsset asset, string temp, IProgress<long> progress, CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(AssetUri(asset.Url), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            throw new FileNotFoundException("The release asset is no longer available.");
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long downloaded = 0;
        int lastPercent = -1;
        byte[] buffer = new byte[128 * 1024];
        await using (var output = File.Create(temp))
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            while (true)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                int count = await source.ReadAsync(buffer, timeout.Token).ConfigureAwait(false);
                if (count == 0)
                    break;
                downloaded += count;
                if (downloaded > asset.Size)
                    throw new InvalidDataException(L10nTool.T("Update verification failed."));

                hash.AppendData(buffer, 0, count);
                await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                int percent = (int)(100d * downloaded / asset.Size);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress.Report(downloaded);
                }
            }
        }

        if (downloaded != asset.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L10nTool.T("Update verification failed."));
    }

    static void VerifyPackage(string path, Release release)
    {
        var context = Application.Context;
        var pm = context.PackageManager;
        var flags = PackageInfoFlags.SigningCertificates;
        var installed = pm.GetPackageInfo(context.PackageName, flags);
        var candidate = pm.GetPackageArchiveInfo(path, flags);
        if (candidate?.PackageName != context.PackageName || candidate.LongVersionCode <= installed.LongVersionCode
            || candidate.LongVersionCode != release.AppCode || candidate.VersionName != release.Version
            || !HasSameSigners(installed.SigningInfo, candidate.SigningInfo))
            throw new InvalidDataException(L10nTool.T("APK package, version or signature does not match SVVE."));
    }

    static bool HasSameSigners(SigningInfo installed, SigningInfo candidate)
    {
        var trusted = installed?.GetApkContentsSigners();
        var actual = candidate?.GetApkContentsSigners();
        return trusted is { Length: > 0 } && actual?.Length == trusted.Length
            && trusted.All(signer => actual.Any(signature => signer.Equals(signature)));
    }

    internal static void CleanInstalledApks()
    {
        if (!Directory.Exists(DownloadDir))
            return;
        foreach (string path in Directory.EnumerateFiles(DownloadDir, "*.apk"))
        {
            if (!long.TryParse(Path.GetFileName(path).Split('-')[0], out long code) || code <= ApkTool.LauncherBuildCode)
                File.Delete(path);
        }
        File.Delete(Path.Combine(DownloadDir, "download.part"));
    }

    internal static bool Install(Activity activity, Release release)
    {
        if (!activity.PackageManager.CanRequestPackageInstalls())
        {
            using var settings = new Intent(Settings.ActionManageUnknownAppSources,
                Android.Net.Uri.Parse($"package:{activity.PackageName}"));
            activity.StartActivity(settings);
            return false;
        }
        string path = ApkPath(release);
        try
        {
            VerifyPackage(path, release);
        }
        catch (InvalidDataException)
        {
            File.Delete(path);
            throw;
        }
        var uri = FileProvider.GetUriForFile(activity, $"{activity.PackageName}.svve-update", new Java.IO.File(path));
        using var intent = new Intent(Intent.ActionView);
        intent.SetDataAndType(uri, "application/vnd.android.package-archive");
        intent.AddFlags(ActivityFlags.GrantReadUriPermission);
        activity.StartActivity(intent);
        return true;
    }
}
