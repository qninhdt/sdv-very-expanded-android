using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Launcher.Provisioning;

internal sealed record ContentFile(long Size, string Sha256);
internal sealed record ContentIndex(int Version, long MinimumAppCode, Dictionary<string, ContentFile> Files, string? Layout = null);
internal sealed record PackagedFile(string Name, bool Streamed);

internal sealed record ContentLayout(string Id, Dictionary<string, PackagedFile> Files)
{
    internal const string AssetPath = "bundle/content-layout.json";
    internal const string BinaryAssetPath = "bundle/content-layout.bin";
    internal const string InstalledIndexName = ".svve-content-index.json";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private const uint BinaryMagic = 0x4C435653; // "SVCL"
    private const ushort BinaryVersion = 1;

    internal bool TryGetStreamed(string path, ContentFile file, [NotNullWhen(true)] out PackagedFile? asset)
    {
        return Files.TryGetValue(path, out asset) && asset.Streamed
            && Path.GetFileNameWithoutExtension(asset.Name).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads the compact binary layout (<c>bundle/content-layout.bin</c>, format <c>SVCL</c> v1),
    /// returning both the <see cref="ContentLayout"/> (when requested) and the pre-filtered streamed
    /// asset dictionary (<c>path -&gt; (AssetName, Size, Sha256)</c>) in ~5-10ms with zero JSON reflection.
    /// </summary>
    internal static bool TryReadBinary(
        Stream stream,
        bool buildContentLayout,
        [NotNullWhen(true)] out string? layoutId,
        out ContentLayout? contentLayout,
        out Dictionary<string, (string AssetName, long Size, string Sha256)>? streamedAssets)
    {
        layoutId = null;
        contentLayout = null;
        streamedAssets = null;

        try
        {
            byte[] data;
            if (stream.CanSeek)
            {
                int remaining = checked((int)(stream.Length - stream.Position));
                if (remaining < 12)
                    return false;
                data = new byte[remaining];
                stream.ReadExactly(data);
            }
            else
            {
                using var ms = new MemoryStream(capacity: 2 * 1024 * 1024);
                stream.CopyTo(ms);
                data = ms.ToArray();
            }

            if (data.Length < 12)
                return false;

            ReadOnlySpan<byte> span = data;
            int pos = 0;

            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(pos, 4));
            pos += 4;
            if (magic != BinaryMagic)
                return false;

            ushort version = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos, 2));
            pos += 2;
            if (version != BinaryVersion)
                return false;

            ushort idLen = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos, 2));
            pos += 2;
            if (pos + idLen + 4 > span.Length)
                return false;
            layoutId = Encoding.UTF8.GetString(span.Slice(pos, idLen));
            pos += idLen;

            int entryCount = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(pos, 4));
            pos += 4;
            if (entryCount < 0)
                return false;

            var layoutFiles = buildContentLayout
                ? new Dictionary<string, PackagedFile>(entryCount, StringComparer.Ordinal)
                : null;
            var streamed = new Dictionary<string, (string AssetName, long Size, string Sha256)>(
                entryCount,
                StringComparer.OrdinalIgnoreCase);

            Span<char> hexBuf = stackalloc char[64];

            for (int i = 0; i < entryCount; i++)
            {
                if (pos + 5 > span.Length)
                    return false;

                byte flags = span[pos++];
                bool isStreamed = (flags & 1) != 0;

                ushort pathLen = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos, 2));
                pos += 2;
                if (pos + pathLen + 2 > span.Length)
                    return false;
                string path = Encoding.UTF8.GetString(span.Slice(pos, pathLen));
                pos += pathLen;

                ushort assetLen = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos, 2));
                pos += 2;
                if (pos + assetLen + 9 > span.Length)
                    return false;
                string assetName = Encoding.UTF8.GetString(span.Slice(pos, assetLen));
                pos += assetLen;

                long size = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(pos, 8));
                pos += 8;

                byte shaLen = span[pos++];
                if (pos + shaLen > span.Length)
                    return false;

                if (layoutFiles != null)
                    layoutFiles[path] = new PackagedFile(assetName, isStreamed);

                if (isStreamed && size >= 0 && shaLen == 32)
                {
                    string shaHex = FormatHexLower(span.Slice(pos, 32), hexBuf);
                    streamed[path] = (assetName, size, shaHex);
                }

                pos += shaLen;
            }

            if (layoutFiles != null)
                contentLayout = new ContentLayout(layoutId, layoutFiles);
            streamedAssets = streamed;
            return true;
        }
        catch
        {
            layoutId = null;
            contentLayout = null;
            streamedAssets = null;
            return false;
        }
    }

    private static string FormatHexLower(ReadOnlySpan<byte> bytes, Span<char> hexBuf)
    {
        const string Hex = "0123456789abcdef";
        for (int i = 0; i < 32; i++)
        {
            byte b = bytes[i];
            hexBuf[i * 2] = Hex[b >> 4];
            hexBuf[i * 2 + 1] = Hex[b & 0xF];
        }
        return new string(hexBuf);
    }
}
