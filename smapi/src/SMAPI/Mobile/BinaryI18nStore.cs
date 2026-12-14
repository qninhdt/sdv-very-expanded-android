#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Android.App;
using Microsoft.Win32.SafeHandles;

namespace StardewModdingAPI.Mobile;

/// <summary>
/// Reads precompiled per-locale binary i18n packs (<c>assets/bundle/i18n-&lt;locale&gt;.bin</c>, STORED in APK)
/// via direct <see cref="RandomAccess"/> reads on a single shared APK file handle — zero JNI per-file calls,
/// zero DEFLATE decompression, and O(1) lazy per-mod block loading on first <c>ITranslationHelper</c> access.
/// </summary>
internal static class BinaryI18nStore
{
    private const uint Magic = 0x38495653; // "SVI8"
    private const ushort FormatVersion = 1;

    internal readonly struct ModBlock
    {
        public readonly int Offset;
        public readonly int Length;
        public readonly bool CoversDefault100;

        public ModBlock(int offset, int length, bool coversDefault100)
        {
            this.Offset = offset;
            this.Length = length;
            this.CoversDefault100 = coversDefault100;
        }
    }

    internal sealed class LocalePack
    {
        public readonly string Locale;
        public readonly long ApkBaseOffset;
        public readonly bool IsCompleteAgainstDefault;
        public readonly Dictionary<string, ModBlock> Blocks;

        public LocalePack(string locale, long apkBaseOffset, bool isCompleteAgainstDefault, Dictionary<string, ModBlock> blocks)
        {
            this.Locale = locale;
            this.ApkBaseOffset = apkBaseOffset;
            this.IsCompleteAgainstDefault = isCompleteAgainstDefault;
            this.Blocks = blocks;
        }
    }

    private static readonly object ApkHandleLock = new();
    private static SafeFileHandle? ApkHandle;
    private static readonly ConcurrentDictionary<string, LocalePack?> LoadedPacks = new(StringComparer.OrdinalIgnoreCase);

    internal static SafeFileHandle? GetSharedApkHandle()
    {
        if (ApkHandle != null && !ApkHandle.IsInvalid && !ApkHandle.IsClosed)
            return ApkHandle;

        lock (ApkHandleLock)
        {
            if (ApkHandle != null && !ApkHandle.IsInvalid && !ApkHandle.IsClosed)
                return ApkHandle;

            try
            {
                string? apkPath = Application.Context?.ApplicationInfo?.SourceDir;
                if (!string.IsNullOrEmpty(apkPath) && File.Exists(apkPath))
                    ApkHandle = File.OpenHandle(apkPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
            catch
            {
                ApkHandle = null;
            }
            return ApkHandle;
        }
    }

    internal static LocalePack? TryGetLocalePack(string locale)
    {
        if (string.IsNullOrWhiteSpace(locale))
            locale = "en";
        return LoadedPacks.GetOrAdd(locale, LoadLocalePackHeader);
    }

    private static LocalePack? LoadLocalePackHeader(string locale)
    {
        try
        {
            var context = Application.Context;
            var assets = context?.Assets;
            SafeFileHandle? handle = GetSharedApkHandle();
            if (assets == null || handle == null)
                return null;

            string assetName = $"bundle/i18n-{locale.ToLowerInvariant()}.bin";
            long baseOffset;
            long totalLength;
            try
            {
                using var fd = assets.OpenFd(assetName);
                if (fd == null)
                    return null;
                baseOffset = fd.StartOffset;
                totalLength = fd.Length;
            }
            catch
            {
                return null;
            }

            if (totalLength < 11)
                return null;

            // Read header prefix (magic + version + flags + headerByteLen + modCount)
            Span<byte> prefix = stackalloc byte[15];
            if (RandomAccess.Read(handle, prefix, baseOffset) < 15)
                return null;

            uint magic = BitConverter.ToUInt32(prefix[0..4]);
            ushort version = BitConverter.ToUInt16(prefix[4..6]);
            byte flags = prefix[6];
            int headerBytesLen = BitConverter.ToInt32(prefix[7..11]);
            int modCount = BitConverter.ToInt32(prefix[11..15]);
            if (magic != Magic || version != FormatVersion || headerBytesLen <= 0 || headerBytesLen > totalLength || modCount < 0 || modCount > 10_000)
                return null;

            byte[] headerBuf = new byte[headerBytesLen];
            int read = RandomAccess.Read(handle, headerBuf, baseOffset + 15);
            if (read < headerBytesLen)
                return null;

            using var ms = new MemoryStream(headerBuf, writable: false);
            using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false);
            var blocks = new Dictionary<string, ModBlock>(modCount, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < modCount; i++)
            {
                string targetId = br.ReadString();
                int offset = br.ReadInt32();
                int length = br.ReadInt32();
                byte modFlags = br.ReadByte();
                if (offset >= 0 && length >= 0 && (long)offset + length <= totalLength)
                    blocks[targetId] = new ModBlock(offset, length, (modFlags & 1) != 0);
            }

            return new LocalePack(locale, baseOffset, (flags & 1) != 0, blocks);
        }
        catch
        {
            return null;
        }
    }

    internal static Dictionary<string, string>? ReadModBlock(LocalePack pack, string targetId)
    {
        if (!pack.Blocks.TryGetValue(targetId, out ModBlock block) || block.Length <= 0)
            return null;

        SafeFileHandle? handle = GetSharedApkHandle();
        if (handle == null)
            return null;

        byte[] rented = System.Buffers.ArrayPool<byte>.Shared.Rent(block.Length);
        try
        {
            int totalRead = 0;
            while (totalRead < block.Length)
            {
                int n = RandomAccess.Read(handle, rented.AsSpan(totalRead, block.Length - totalRead), pack.ApkBaseOffset + block.Offset + totalRead);
                if (n <= 0)
                    break;
                totalRead += n;
            }
            if (totalRead < block.Length)
                return null;

            using var ms = new MemoryStream(rented, 0, block.Length, writable: false);
            using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false);
            int keyCount = br.ReadInt32();
            if (keyCount < 0 || keyCount > 500_000)
                return null;

            var dict = new Dictionary<string, string>(keyCount, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < keyCount; i++)
            {
                string k = br.ReadString();
                string v = br.ReadString();
                dict[k] = v;
            }
            return dict;
        }
        catch
        {
            return null;
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Load translations dictionary map (smapiLocale -&gt; key/value) for a single mod lazily from binary packs.</summary>
    internal static IDictionary<string, IDictionary<string, string>> LoadModTranslations(string targetId, string activeLocale)
    {
        var result = new Dictionary<string, IDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        string normLocale = string.IsNullOrWhiteSpace(activeLocale) ? "en" : activeLocale.ToLowerInvariant().Trim();

        LocalePack? activePack = normLocale != "en" ? TryGetLocalePack(normLocale) : null;
        bool activeCoversDefault = false;

        if (activePack != null && activePack.Blocks.TryGetValue(targetId, out ModBlock activeBlock))
        {
            var dict = ReadModBlock(activePack, targetId);
            if (dict != null && dict.Count > 0)
            {
                result[normLocale] = dict;
                activeCoversDefault = activeBlock.CoversDefault100;
            }
        }

        // Skip loading English fallback completely when the active locale covers 100% of this mod's keys!
        if (!activeCoversDefault)
        {
            LocalePack? enPack = TryGetLocalePack("en");
            if (enPack != null)
            {
                var enDict = ReadModBlock(enPack, targetId);
                if (enDict != null && enDict.Count > 0)
                    result["default"] = enDict;
            }
        }

        return result;
    }
}
#endif
