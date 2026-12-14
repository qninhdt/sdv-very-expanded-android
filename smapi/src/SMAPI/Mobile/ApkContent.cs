#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text.Json;
using Android.App;
using Launcher.Provisioning;
using Microsoft.Win32.SafeHandles;
using StardewModdingAPI.Toolkit.Serialization;

namespace StardewModdingAPI.Mobile;

/// <summary>Resolves the active content files still supplied by the installed APK.</summary>
internal static class ApkContent
{
    private static readonly string DataRoot = EarlyConstants.InternalFilesDir + Path.DirectorySeparatorChar;
    private static readonly Lazy<Dictionary<string, string>> Assets = new(ReadAssets);

    private static Dictionary<string, string> ReadAssets()
    {
        // Fast path: reuse the inventory already prepared by Launcher's BundleProvisioner,
        // storing only AssetName strings (zero 16k PackagedFile object allocations) so SCore can
        // drop SVVE.StreamedAssets (and its 16k SHA-256 strings) after Tick 2.
        if (AppContext.GetData("SVVE.StreamedAssets") is ValueTuple<string, Dictionary<string, (string AssetName, long Size, string Sha256)>> shared
            && shared.Item2 is { Count: > 0 } sharedMap)
        {
            var reused = new Dictionary<string, string>(sharedMap.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (path, info) in sharedMap)
                reused.Add(path, info.AssetName);
            return reused;
        }

        var assets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string indexPath = Path.Combine(DataRoot, ContentLayout.InstalledIndexName);
        if (!File.Exists(indexPath))
            return assets;

        using var activeStream = File.OpenRead(indexPath);
        var active = JsonSerializer.Deserialize<ContentIndex>(activeStream, ContentLayout.Json);
        if (active?.Layout is null)
            return assets;

        ContentLayout? layout = null;
        try
        {
            using var binStream = Application.Context.Assets!.Open(ContentLayout.BinaryAssetPath);
            ContentLayout.TryReadBinary(binStream, buildContentLayout: true, out _, out layout, out _);
        }
        catch { }

        if (layout == null)
        {
            using var layoutStream = Application.Context.Assets!.Open(ContentLayout.AssetPath);
            layout = JsonSerializer.Deserialize<ContentLayout>(layoutStream, ContentLayout.Json);
        }

        if (layout?.Id != active.Layout)
            throw new InvalidDataException("The active SVVE inventory does not match the APK layout.");

        foreach (var (path, file) in active.Files)
        {
            if (layout.TryGetStreamed(path, file, out var asset))
                assets.Add(path, asset.Name);
        }
        return assets;
    }

    internal static void Preload() => _ = Assets.Value;

    internal static bool TryGet(string fullPath, [NotNullWhen(true)] out PackagedFile? asset)
    {
        if (fullPath.StartsWith(DataRoot, StringComparison.Ordinal)
            && Assets.Value.TryGetValue(fullPath[DataRoot.Length..], out string? assetName))
        {
            asset = new PackagedFile(assetName, true);
            return true;
        }
        asset = null;
        return false;
    }

    internal static bool Exists(string path)
    {
        if (path.StartsWith(DataRoot, StringComparison.Ordinal)
            && Assets.Value.ContainsKey(path[DataRoot.Length..]))
            return true;
        return File.Exists(path);
    }

    internal static IEnumerable<string> EnumeratePackagedFiles(string relativePrefix)
    {
        foreach (string path in Assets.Value.Keys)
        {
            if (path.StartsWith(relativePrefix, StringComparison.Ordinal))
                yield return Path.Combine(DataRoot, path);
        }
    }

    internal static Stream OpenRead(string path)
    {
        return TryGet(path, out var asset) ? OpenRead(asset) : File.OpenRead(path);
    }

    internal static Stream OpenRead(PackagedFile asset)
    {
        var context = Application.Context;
        string name = $"bundle/{asset.Name}";
        if (asset.Name.EndsWith(".png", StringComparison.Ordinal)
            || asset.Name.EndsWith(".ogg", StringComparison.Ordinal)
            || asset.Name.EndsWith(".wav", StringComparison.Ordinal)
            || asset.Name.EndsWith(".bin", StringComparison.Ordinal))
        {
            using var descriptor = context.Assets!.OpenFd(name)!;
            var sharedHandle = BinaryI18nStore.GetSharedApkHandle();
            if (sharedHandle != null)
                return new SharedAssetSlice(sharedHandle, descriptor.StartOffset, descriptor.Length);
            return new AssetSlice(context.ApplicationInfo!.SourceDir!, descriptor.StartOffset, descriptor.Length);
        }
        return context.Assets!.Open(name);
    }

    internal static bool ReadJsonFileIfExists<T>(JsonHelper json, string path, out T? value)
    {
        if (!TryGet(path, out var asset) || File.Exists(path))
            return json.ReadJsonFileIfExists(path, out value);

        return json.ReadJsonAsset(path, () => OpenRead(asset), out value);
    }

    /// <summary>
    /// Exposes a stored APK entry as a seekable stream backed by a single shared read-only APK handle
    /// using <see cref="RandomAccess.Read"/> (pread64), eliminating per-asset open()/close() syscalls.
    /// </summary>
    private sealed class SharedAssetSlice : Stream
    {
        private readonly SafeFileHandle Handle;
        private readonly long Start;
        private readonly long Size;
        private long Offset;

        internal SharedAssetSlice(SafeFileHandle handle, long start, long size)
        {
            this.Handle = handle;
            this.Start = start;
            this.Size = size;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => this.Size;
        public override long Position
        {
            get => this.Offset;
            set
            {
                if (value < 0 || value > this.Size)
                    throw new IOException("The seek would leave the APK asset.");
                this.Offset = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => this.Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            long remaining = this.Size - this.Offset;
            if (remaining <= 0 || buffer.IsEmpty)
                return 0;
            int toRead = (int)Math.Min(buffer.Length, remaining);
            int read = RandomAccess.Read(this.Handle, buffer[..toRead], this.Start + this.Offset);
            this.Offset += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            this.Position = checked(offset + (origin switch
            {
                SeekOrigin.Begin => 0,
                SeekOrigin.Current => this.Offset,
                SeekOrigin.End => this.Size,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            }));
            return this.Position;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Exposes a stored APK entry as a seekable stream bounded to that entry.</summary>
    private sealed class AssetSlice : Stream
    {
        private readonly FileStream File;
        private readonly long Start;
        private readonly long Size;

        internal AssetSlice(string apk, long start, long size)
        {
            this.File = System.IO.File.OpenRead(apk);
            this.Start = start;
            this.Size = size;
            this.File.Position = start;
        }

        public override bool CanRead => this.File.CanRead;
        public override bool CanSeek => this.File.CanSeek;
        public override bool CanWrite => false;
        public override long Length => this.Size;
        public override long Position
        {
            get => this.File.Position - this.Start;
            set
            {
                if (value < 0 || value > this.Size)
                    throw new IOException("The seek would leave the APK asset.");
                this.File.Position = this.Start + value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => this.Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer) => this.File.Read(buffer[..(int)Math.Min(buffer.Length, this.Size - this.Position)]);
        public override long Seek(long offset, SeekOrigin origin)
        {
            this.Position = checked(offset + (origin switch
            {
                SeekOrigin.Begin => 0,
                SeekOrigin.Current => this.Position,
                SeekOrigin.End => this.Size,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            }));
            return this.Position;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                this.File.Dispose();
            base.Dispose(disposing);
        }
    }
}
#endif
