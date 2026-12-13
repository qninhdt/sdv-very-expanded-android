using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text.Json;

namespace Launcher.Provisioning;

internal sealed record ContentFile(long Size, string Sha256);
internal sealed record ContentIndex(int Version, long MinimumAppCode, Dictionary<string, ContentFile> Files, string? Layout = null);
internal sealed record PackagedFile(string Name, bool Streamed);

internal sealed record ContentLayout(string Id, Dictionary<string, PackagedFile> Files)
{
    internal const string AssetPath = "bundle/content-layout.json";
    internal const string InstalledIndexName = ".svve-content-index.json";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal bool TryGetStreamed(string path, ContentFile file, [NotNullWhen(true)] out PackagedFile? asset)
    {
        return Files.TryGetValue(path, out asset) && asset.Streamed
            && Path.GetFileNameWithoutExtension(asset.Name).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase);
    }
}
