using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using NVorbis;
using StardewModdingAPI.Mobile.Facade;

internal static class AudioBench
{
    public static void Run(string[] args)
    {
        string apkPath = Path.GetFullPath(args[1]);
        string mode = args.Length > 2 ? args[2] : "both";
        using var apk = ZipFile.OpenRead(apkPath);
        using var layout = JsonDocument.Parse(apk.GetEntry("assets/bundle/content-layout.json")!.Open());

        var oggEntries = layout.RootElement.GetProperty("files").EnumerateObject()
            .Where(p => p.Name.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
            .Select(p => (Logical: p.Name, Entry: apk.GetEntry("assets/bundle/" + p.Value.GetProperty("name").GetString())!))
            .Where(x => x.Entry != null)
            .ToArray();

        // Extract to a temp dir so VorbisReader can seek (same as ApkContent.AssetSlice on Android)
        string tmpDir = Path.Combine(Path.GetTempPath(), "svve-audio-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            var localFiles = new string[oggEntries.Length];
            long totalBytes = 0;
            for (int i = 0; i < oggEntries.Length; i++)
            {
                string dest = Path.Combine(tmpDir, $"{i:D4}.ogg");
                using (var src = oggEntries[i].Entry.Open())
                using (var dst = File.Create(dest))
                    src.CopyTo(dst);
                totalBytes += new FileInfo(dest).Length;
                localFiles[i] = dest;
            }

            if (mode is "eager" or "both")
            {
                long alloc = GC.GetTotalAllocatedBytes(precise: true);
                var sw = Stopwatch.StartNew();
                double sumSec = 0;
                int rateSum = 0;
                foreach (string f in localFiles)
                {
                    using var reader = new VorbisReader(File.OpenRead(f), closeOnDispose: true);
                    long samples = reader.TotalSamples;
                    int sr = reader.SampleRate;
                    sumSec += sr > 0 ? (double)samples / sr : 0;
                    rateSum += sr;
                }
                sw.Stop();
                long allocMiB = (GC.GetTotalAllocatedBytes(precise: true) - alloc) / 1048576;
                Console.WriteLine($"audio mode=eager files={localFiles.Length} bytes={totalBytes / 1048576}MiB ms={sw.ElapsedMilliseconds} alloc={allocMiB}MiB totalSec={sumSec:F1} rateSum={rateSum}");
            }

            if (mode is "lazy" or "both")
            {
                long alloc = GC.GetTotalAllocatedBytes(precise: true);
                var sw = Stopwatch.StartNew();
                var effects = new OggStreamSoundEffect[localFiles.Length];
                for (int i = 0; i < localFiles.Length; i++)
                    effects[i] = OggStreamSoundEffect.CreateOggStreamFromFileName(localFiles[i]);
                sw.Stop();
                long allocKiB = (GC.GetTotalAllocatedBytes(precise: true) - alloc) / 1024;
                Console.WriteLine($"audio mode=lazy files={localFiles.Length} bytes={totalBytes / 1048576}MiB ms={sw.ElapsedMilliseconds} alloc={allocKiB}KiB");

                // Spot-check 5 tracks to prove lazy header properties match eager NVorbis exactly,
                // and verify missing file still throws FileNotFoundException.
                for (int i = 0; i < Math.Min(5, localFiles.Length); i++)
                {
                    using var eager = new VorbisReader(File.OpenRead(localFiles[i]), closeOnDispose: true);
                    double expectedSec = eager.SampleRate > 0 ? (double)eager.TotalSamples / eager.SampleRate : 0;
                    double actualSec = effects[i].StreamDuration.TotalSeconds;
                    if (Math.Abs(expectedSec - actualSec) > 0.001 || effects[i].SampleRateHz != eager.SampleRate || effects[i].IsMono != (eager.Channels != 2))
                        throw new InvalidDataException($"Lazy OGG header mismatch on {localFiles[i]}");
                }
                bool threwMissing = false;
                try { OggStreamSoundEffect.CreateOggStreamFromFileName(Path.Combine(tmpDir, "does-not-exist.ogg")); }
                catch (FileNotFoundException) { threwMissing = true; }
                if (!threwMissing)
                    throw new InvalidDataException("Missing OGG did not throw FileNotFoundException");
                Console.WriteLine("audio lazy-verify=PASS");
            }
        }
        finally
        {
            try { Directory.Delete(tmpDir, recursive: true); } catch { }
        }
    }
}
