using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;

namespace Launcher.Game;

internal static class ApkPatch
{
    internal static void Apply(string installed, string patch, string destination, UpdateAsset target, CancellationToken token)
    {
        using var source = File.OpenRead(installed);
        using var input = new BinaryReader(new GZipStream(File.OpenRead(patch), CompressionMode.Decompress));
        if (!input.ReadBytes(5).AsSpan().SequenceEqual("SVVE1"u8))
            throw new InvalidDataException("Invalid APK patch.");

        using var output = File.Create(destination);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[128 * 1024];
        while (output.Position < target.Size)
        {
            long offset = input.ReadInt64();
            long count = input.ReadInt64();
            if (count <= 0 || count > target.Size - output.Position || offset < -1
                || (offset >= 0 && offset > source.Length - count))
                throw new InvalidDataException("Invalid APK patch range.");

            if (offset >= 0)
                source.Position = offset;
            Stream data = offset < 0 ? input.BaseStream : source;
            while (count > 0)
            {
                token.ThrowIfCancellationRequested();
                int length = (int)Math.Min(count, buffer.Length);
                data.ReadExactly(buffer, 0, length);
                hash.AppendData(buffer, 0, length);
                output.Write(buffer, 0, length);
                count -= length;
            }
        }
        if (input.BaseStream.ReadByte() != -1 ||
            !Convert.ToHexString(hash.GetHashAndReset()).Equals(target.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Update verification failed.");
    }
}
