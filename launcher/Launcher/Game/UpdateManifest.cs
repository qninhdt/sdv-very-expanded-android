using Launcher.Provisioning;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Launcher.Game;

internal sealed record UpdateAsset(string Url, long Size, string Sha256);
internal sealed record AppRelease(string Version, long VersionCode, Dictionary<string, UpdateAsset> Apks,
    Dictionary<long, UpdateAsset>? Patches = null, int EmbeddedContent = 0);
internal sealed record RuntimeRelease(int Version, long AppCode, UpdateAsset Asset);
internal sealed record ContentRelease(int Version, long MinimumAppCode, UpdateAsset Full, Dictionary<int, UpdateAsset> Deltas);
internal sealed record UpdateManifest(int Schema, string PackageId, AppRelease App, ContentRelease Content, RuntimeRelease? Runtime = null)
{
    internal sealed record Release(UpdateAsset Asset, string Version, long? AppCode, int? ContentVersion, int? SourceVersion, int? RuntimeVersion = null, UpdateAsset? FullApk = null)
    {
        internal bool IsApk => AppCode.HasValue;
        internal string Id => RuntimeVersion.HasValue ? $"runtime-{Asset.Sha256}" : IsApk ? $"app-{AppCode}" : $"content-{ContentVersion}";
    }

    internal Release? PickUpdate(int contentVersion, long appCode, string? arch, int runtimeVersion = 0)
    {
        if (Runtime is not null && Runtime.AppCode == appCode && Runtime.Version > runtimeVersion)
            return new Release(Runtime.Asset, Runtime.Version.ToString(), null, null, null, Runtime.Version);

        if (Content.Version > contentVersion && Content.MinimumAppCode <= appCode
            && (App.VersionCode <= appCode || App.EmbeddedContent < Content.Version && Runtime is null))
        {
            if (Content.Deltas.TryGetValue(contentVersion, out var delta) && delta.Size < Content.Full.Size)
                return new Release(delta, Content.Version.ToString(), null, Content.Version, contentVersion);
            return new Release(Content.Full, Content.Version.ToString(), null, Content.Version, null);
        }

        if (App.VersionCode <= appCode)
            return null;

        if (arch is null || !App.Apks.TryGetValue(arch, out var apk))
            throw new InvalidDataException("This release has no APK for this device.");
        if (arch == "arm64" && App.Patches?.TryGetValue(appCode, out var patch) == true && patch.Size < apk.Size)
            return new Release(patch, App.Version, App.VersionCode, null, null, FullApk: apk);
        return new Release(apk, App.Version, App.VersionCode, null, null);
    }

    internal static UpdateManifest Verify(byte[] manifest, byte[] signature, string pem)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(pem);
        if (!rsa.VerifyData(manifest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new InvalidDataException("Invalid SVVE release signature.");

        var result = JsonSerializer.Deserialize<UpdateManifest>(manifest, ContentUpdateStore.Json);
        if (result is null || result.Schema != 1 || result.PackageId != "com.qninhdt.svve"
            || result.App is not { VersionCode: > 0, Apks.Count: > 0 }
            || !Version.TryParse(result.App.Version, out _)
            || result.Content is not { Version: > 0, MinimumAppCode: > 0, Full: not null, Deltas: not null }
            || result.Content.MinimumAppCode > result.App.VersionCode
            || result.Content.Deltas.Keys.Any(version => version < 1 || version >= result.Content.Version)
            || result.Runtime is { } runtime && (runtime.AppCode != result.App.VersionCode || runtime.Version < 1 || runtime.Asset is null)
            || result.App.Patches?.Keys.Any(code => code < 1 || code >= result.App.VersionCode) == true
            || result.App.Apks.Values.Append(result.Content.Full).Concat(result.Content.Deltas.Values)
                .Concat(result.App.Patches?.Values.AsEnumerable() ?? [])
                .Concat(result.Runtime is null ? [] : new[] { result.Runtime.Asset }).Any(asset =>
                asset is null || asset.Size <= 0 || asset.Sha256 is not { Length: 64 } || !asset.Sha256.All(Uri.IsHexDigit)
                || !Uri.TryCreate(asset.Url, UriKind.Absolute, out _)))
            throw new InvalidDataException("Invalid SVVE release manifest.");

        return result;
    }
}
