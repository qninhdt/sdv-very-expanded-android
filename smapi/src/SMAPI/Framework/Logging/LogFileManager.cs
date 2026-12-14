using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace StardewModdingAPI.Framework.Logging;

/// <summary>Manages reading and writing to log file.</summary>
internal class LogFileManager : IDisposable
{
    /*********
    ** Fields
    *********/
    /// <summary>The underlying stream writer.</summary>
    private readonly StreamWriter Stream;

    /// <summary>
    /// WriteLine() safe thread
    /// </summary>
    private readonly object _lock_WriteLine = new();

#if SMAPI_FOR_ANDROID
    private const int BackgroundFlushIntervalMs = 500;
    private readonly System.Threading.Timer BackgroundFlushTimer;
    private volatile bool HasUnflushedData;
    private volatile bool IsDisposed;
#endif


    /*********
    ** Accessors
    *********/
    /// <summary>The full path to the log file being written.</summary>
    public string Path { get; }


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="path">The log file to write.</param>
    public LogFileManager(string path)
    {
        this.Path = path;

        // create log directory if needed
        string? logDir = System.IO.Path.GetDirectoryName(path);
        if (logDir == null)
            throw new ArgumentException($"The log path '{path}' is not valid.");
        Directory.CreateDirectory(logDir);

        // open log file stream
#if SMAPI_FOR_ANDROID
        // Avoid main-thread FUSE write()/flush() stalls during gameplay & boot:
        // periodic flushes run on a background timer while Warn/Error/Crash/Dispose flush immediately.
        this.Stream = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 32768) { AutoFlush = false };
        this.BackgroundFlushTimer = new System.Threading.Timer(_ => this.Flush(), null, BackgroundFlushIntervalMs, BackgroundFlushIntervalMs);
#else
        this.Stream = new StreamWriter(path, append: false) { AutoFlush = true };
#endif
    }

    /// <summary>Write a message to the log.</summary>
    /// <param name="message">The message to log.</param>
    public void WriteLine(string message) => this.WriteLine(message, flushNow: false);

    /// <summary>Write a message to the log, optionally flushing immediately.</summary>
    /// <param name="message">The message to log.</param>
    /// <param name="flushNow">Whether to flush the buffer to disk immediately (e.g. for warnings/errors).</param>
    public void WriteLine(string message, bool flushNow)
    {
        // always use Windows-style line endings for convenience
        // (Linux/macOS editors are fine with them, Windows editors often require them)
#if SMAPI_FOR_ANDROID
        long t0 = StardewModdingAPI.Mobile.Optimizer.DeepLoadProfiler.Enabled ? Stopwatch.GetTimestamp() : 0;
        lock (this._lock_WriteLine)
        {
            if (this.IsDisposed)
                return;
            this.Stream.Write(message);
            this.Stream.Write("\r\n");
            this.HasUnflushedData = true;
            if (flushNow)
            {
                this.Stream.Flush();
                this.HasUnflushedData = false;
            }
        }
        if (StardewModdingAPI.Mobile.Optimizer.DeepLoadProfiler.Enabled)
            StardewModdingAPI.Mobile.Optimizer.DeepLoadProfiler.RecordLogWrite(Stopwatch.GetTimestamp() - t0);
#else
        this.Stream.Write(message + "\r\n");
#endif
    }

    /// <summary>Flush any buffered log entries to disk.</summary>
    public void Flush()
    {
#if SMAPI_FOR_ANDROID
        if (!this.HasUnflushedData || this.IsDisposed)
            return;
        lock (this._lock_WriteLine)
        {
            if (!this.IsDisposed && this.HasUnflushedData)
            {
                this.Stream.Flush();
                this.HasUnflushedData = false;
            }
        }
#else
        this.Stream.Flush();
#endif
    }

    /// <summary>Release all resources.</summary>
    public void Dispose()
    {
#if SMAPI_FOR_ANDROID
        this.IsDisposed = true;
        this.BackgroundFlushTimer.Dispose();
        lock (this._lock_WriteLine)
        {
            if (this.HasUnflushedData)
            {
                this.Stream.Flush();
                this.HasUnflushedData = false;
            }
            this.Stream.Dispose();
        }
#else
        this.Stream.Dispose();
#endif
    }
}
