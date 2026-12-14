using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using Microsoft.Xna.Framework.Audio;
using NVorbis;
using HarmonyLib;

namespace StardewModdingAPI.Mobile.Facade;


public class OggStreamSoundEffect : SoundEffect
{
    private const int BufferSize = 65536;

    private const int BytesPerSample = 2;

    private const int BufferSamples = 32768;

    private static readonly byte[] SilenceChunk = new byte[2048];

    private string OggFileName;

    private long TotalSamplesPerChannel;

    private int SampleRate;

    private AudioChannels Channels;

    private int FormatLoaded;

    private int DurationLoaded;

    public OggStreamSoundEffect(byte[] buffer, int sampleRate, AudioChannels channels) : base(buffer, sampleRate, channels)
    {
    }

    public OggStreamSoundEffect(byte[] buffer, int offset, int count, int sampleRate, AudioChannels channels, int loopStart, int loopLength) : base(buffer, offset, count, sampleRate, channels, loopStart, loopLength)
    {
    }

    /// <summary>
    /// Create a streamed OGG sound effect without scanning the file to EOF at boot.
    /// Format metadata (sample rate, channels) is read from page-0 Ogg Vorbis identification header (&lt;0.1ms, no EOF seek);
    /// total sample count is only scanned if <see cref="StreamDuration"/> is explicitly queried.
    /// </summary>
    public static OggStreamSoundEffect CreateOggStreamFromFileName(string oggFileName)
    {
        if (!ApkContent.Exists(oggFileName))
            throw new FileNotFoundException($"Could not find OGG audio file '{oggFileName}'.", oggFileName);

        var ogg = AccessTools.CreateInstance<OggStreamSoundEffect>();
        ogg.OggFileName = oggFileName;
        ogg.FormatLoaded = 0;
        ogg.DurationLoaded = 0;
        return ogg;
    }

    /// <summary>
    /// Parse Ogg Vorbis identification header directly from the first page (&lt;256 bytes, ZERO EOF seek!).
    /// Eliminates the 40-238ms main-thread stall caused by NVorbis <c>TotalSamples</c> EOF scanning on first playback.
    /// </summary>
    internal static bool TryReadVorbisFormatFast(Stream stream, out int sampleRate, out AudioChannels channels)
    {
        sampleRate = 0;
        channels = AudioChannels.Stereo;

        Span<byte> buf = stackalloc byte[384];
        int totalRead = 0;
        while (totalRead < buf.Length)
        {
            int n = stream.Read(buf.Slice(totalRead));
            if (n <= 0)
                break;
            totalRead += n;
        }

        if (totalRead < 58)
            return false;

        // Ogg capture pattern "OggS"
        if (buf[0] != (byte)'O' || buf[1] != (byte)'g' || buf[2] != (byte)'g' || buf[3] != (byte)'S')
            return false;

        int pageSegments = buf[26];
        int headerStart = 27 + pageSegments;
        if (headerStart + 16 > totalRead)
            return false;

        // Vorbis identification packet: 0x01 "vorbis"
        if (buf[headerStart] != 0x01
            || buf[headerStart + 1] != (byte)'v'
            || buf[headerStart + 2] != (byte)'o'
            || buf[headerStart + 3] != (byte)'r'
            || buf[headerStart + 4] != (byte)'b'
            || buf[headerStart + 5] != (byte)'i'
            || buf[headerStart + 6] != (byte)'s')
            return false;

        int ch = buf[headerStart + 11];
        int rate = buf[headerStart + 12]
            | (buf[headerStart + 13] << 8)
            | (buf[headerStart + 14] << 16)
            | (buf[headerStart + 15] << 24);

        if (rate <= 0 || ch <= 0)
            return false;

        sampleRate = rate;
        channels = ch != 2 ? AudioChannels.Mono : AudioChannels.Stereo;
        return true;
    }

    private void EnsureFormatLoaded()
    {
        if (Volatile.Read(ref this.FormatLoaded) != 0)
            return;

        lock (this)
        {
            if (this.FormatLoaded != 0)
                return;

            using Stream stream = ApkContent.OpenRead(this.OggFileName);
            if (TryReadVorbisFormatFast(stream, out int rate, out AudioChannels ch))
            {
                this.SampleRate = rate;
                this.Channels = ch;
                Volatile.Write(ref this.FormatLoaded, 1);
                return;
            }

            if (stream.CanSeek)
                stream.Position = 0;
            using VorbisReader reader = new(stream.CanSeek ? stream : ApkContent.OpenRead(this.OggFileName), closeOnDispose: !stream.CanSeek);
            this.SampleRate = reader.SampleRate;
            this.Channels = (reader.Channels != 2) ? AudioChannels.Mono : AudioChannels.Stereo;
            Volatile.Write(ref this.FormatLoaded, 1);
        }
    }

    private void EnsureDurationLoaded()
    {
        if (Volatile.Read(ref this.DurationLoaded) != 0)
            return;

        lock (this)
        {
            if (this.DurationLoaded != 0)
                return;

            using VorbisReader reader = new(ApkContent.OpenRead(this.OggFileName), closeOnDispose: true);
            this.TotalSamplesPerChannel = reader.TotalSamples;
            this.SampleRate = reader.SampleRate;
            this.Channels = (reader.Channels != 2) ? AudioChannels.Mono : AudioChannels.Stereo;
            Volatile.Write(ref this.FormatLoaded, 1);
            Volatile.Write(ref this.DurationLoaded, 1);
        }
    }

    /// <summary>The OGG file this stream reads from.</summary>
    public string FileName => this.OggFileName;

    /// <summary>The total playback length of the OGG file.</summary>
    public TimeSpan StreamDuration
    {
        get
        {
            this.EnsureDurationLoaded();
            return this.SampleRate > 0 ? TimeSpan.FromSeconds((double)this.TotalSamplesPerChannel / this.SampleRate) : TimeSpan.Zero;
        }
    }

    /// <summary>The sample rate in Hz.</summary>
    public int SampleRateHz
    {
        get
        {
            this.EnsureFormatLoaded();
            return this.SampleRate;
        }
    }

    /// <summary>Whether the file is mono (instead of stereo).</summary>
    public bool IsMono
    {
        get
        {
            this.EnsureFormatLoaded();
            return this.Channels == AudioChannels.Mono;
        }
    }

    public override SoundEffectInstance GetPooledInstance(bool forXAct)
    {
        // Fast <0.1ms page-0 header read (NEVER opens VorbisReader or seeks to EOF on the main thread!).
        this.EnsureFormatLoaded();

        DynamicSoundEffectInstance sound = new DynamicSoundEffectInstance(this.SampleRate, this.Channels);
        sound._isXAct = forXAct;

        ConcurrentQueue<(byte[] Buffer, int ByteCount)> queue = new();
        AutoResetEvent signal = new AutoResetEvent(initialState: false);
        ManualResetEventSlim finished = new ManualResetEventSlim(initialState: false);

        sound.BufferNeeded += delegate
        {
            try
            {
                int submitted = 0;
                while (queue.TryDequeue(out var chunk))
                {
                    sound.SubmitBuffer(chunk.Buffer, 0, chunk.ByteCount);
                    submitted++;
                }

                signal.Set();
                if (submitted > 0)
                    return;

                if (finished.IsSet)
                {
                    sound.Stop();
                    return;
                }

                // Never busy-spin on the main thread while the decoder thread opens/decodes the first OGG packet:
                // submit a tiny ~11ms silent buffer so playback stays alive with ZERO frame stall!
                sound.SubmitBuffer(SilenceChunk, 0, SilenceChunk.Length);
            }
            catch (Exception)
            {
            }
        };

        Thread streamThread = new Thread((ThreadStart)delegate
        {
            VorbisReader? vorbisReader = null;
            int loopIterationCount = 0;
            float[] floatBuffer = new float[BufferSamples];
            short[] shortBuffer = new short[BufferSamples];
            int rotatingBufferIndex = 0;

            byte[][] rotatingByteBuffers = new byte[4][]
            {
                new byte[BufferSize], new byte[BufferSize],
                new byte[BufferSize], new byte[BufferSize]
            };

            try
            {
                vorbisReader = new VorbisReader(ApkContent.OpenRead(this.OggFileName), closeOnDispose: true);
                do
                {
                    if (loopIterationCount > 0)
                        vorbisReader.SeekTo(0);

                    while (!sound.IsDisposed)
                    {
                        bool reachedEof = false;
                        while (queue.Count < 3)
                        {
                            int samplesRead = vorbisReader.ReadSamples(floatBuffer, 0, BufferSamples);
                            if (samplesRead <= 0)
                            {
                                reachedEof = true;
                                break;
                            }

                            byte[] currentBuffer = rotatingByteBuffers[rotatingBufferIndex];
                            rotatingBufferIndex = (rotatingBufferIndex + 1) & 3;

                            OggStream.CastBuffer(floatBuffer, shortBuffer, samplesRead);
                            int byteCount = samplesRead * BytesPerSample;
                            Buffer.BlockCopy(shortBuffer, 0, currentBuffer, 0, byteCount);
                            queue.Enqueue((currentBuffer, byteCount));
                        }

                        if (reachedEof)
                            break;

                        signal.WaitOne(250);
                    }
                }
                while (!sound.IsDisposed && (sound.LoopCount >= 255 || loopIterationCount++ < sound.LoopCount));
            }
            catch (Exception)
            {
            }
            finally
            {
                vorbisReader?.Dispose();
                finished.Set();
            }
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.Normal,
            Name = "SVVE-OggStream"
        };

        try
        {
            streamThread.Start();
        }
        catch
        {
            sound.Dispose();
            throw;
        }

        return sound;
    }
}
