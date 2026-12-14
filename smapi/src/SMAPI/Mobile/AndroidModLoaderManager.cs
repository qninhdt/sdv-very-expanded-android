using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;

namespace StardewModdingAPI.Mobile;

internal static class AndroidModLoaderManager
{
    public enum LoadStatus
    {
        None = 0,
        Starting = 1,
        LoadedAndNeedToConfirm = 2,
        LoadedConfirm = 3,
    }
    static object _lock = new();
    static LoadStatus _loadStatus = LoadStatus.None;
    public static LoadStatus CurrentStatus
    {
        get
        {
            lock (_lock)
            {
                return _loadStatus;
            }
        }
        set
        {
            lock (_lock)
            {
                _loadStatus = value;
            }
        }
    }


    static readonly AutoResetEvent modEntryWakeEvent = new(false);

    internal static void TickUpdate()
    {
        // While the native Android StardewLoadingOverlay covers the screen (animating independently on
        // the Android UI thread at 60 FPS), drain queued Mod.Entry() calls aggressively with a generous
        // budget & wake wait instead of burning 16.67ms GL VSync swap frames between mods.
        bool overlayActive = Progress >= 0;
        double budgetMs = overlayActive ? 1500.0 : 150.0;
        int waitMs = overlayActive ? 25 : 2;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed.TotalMilliseconds < budgetMs)
        {
            Task? taskModEntry;
            lock (_lock_queueTaskStartModEntry)
            {
                queueTaskStartModEntry.TryDequeue(out taskModEntry);
            }
            if (taskModEntry != null)
            {
                try
                {
                    taskModEntry.RunSynchronously();
                }
                catch (Exception ex)
                {
                    Console.WriteLine("exception on task: " + ex);
                }
                continue;
            }

            // If SMAPI is still loading/launching mods on the loader thread, wait for the next mod's Entry()
            // instead of burning a 16.67ms VSync render frame between each mod.
            if (CurrentStatus == LoadStatus.Starting)
            {
                if (!modEntryWakeEvent.WaitOne(waitMs))
                    break;
            }
            else
            {
                break;
            }
        }
    }
    static Queue<Task> queueTaskStartModEntry = new();
    static object _lock_queueTaskStartModEntry = new();
    internal static void TryStartModEntry(IMod mod)
    {
        long queued = Stopwatch.GetTimestamp();
        Task taskModEntry = new Task(() =>
        {
            long start = Stopwatch.GetTimestamp();
            mod.Entry(mod.Helper);
            long entered = Stopwatch.GetTimestamp();
            AndroidModFixManager.Instance.OnPostfixModEntry(mod);
            long end = Stopwatch.GetTimestamp();
            if (Optimizer.DeepLoadProfiler.Enabled)
            {
                Optimizer.DeepLoadProfiler.RecordModEntry(mod.ModManifest.Name, end - start);
                SCore.Instance.SMAPIMonitor.Log($"[Entry] {mod.ModManifest.UniqueID} queue={Stopwatch.GetElapsedTime(queued, start).TotalMilliseconds:F1}ms entry={Stopwatch.GetElapsedTime(start, entered).TotalMilliseconds:F1}ms postfix={Stopwatch.GetElapsedTime(entered, end).TotalMilliseconds:F1}ms");
            }
        });

        lock (_lock_queueTaskStartModEntry)
        {
            queueTaskStartModEntry.Enqueue(taskModEntry);
        }
        modEntryWakeEvent.Set();

        // log
        //Console.WriteLine("task id: " + taskModEntry.Id + ", mod name: " + mod.GetType());
        //Console.WriteLine("taskModEntry.Wait()...");

        try
        {
            taskModEntry.Wait();
        }
        catch (Exception ex)
        {
            throw taskModEntry.Exception;
        }
        finally
        {
            //Console.WriteLine("finally taskModEntry.Wait()");
            //Console.WriteLine(" task exception: " + taskModEntry.Exception);
            //Console.WriteLine(" task IsCompleted: " + taskModEntry.IsCompleted);
            //Console.WriteLine(" task IsCompletedSuccessfully: " + taskModEntry.IsCompletedSuccessfully);
            //Console.WriteLine(" task IsFaulted: " + taskModEntry.IsFaulted);
            //Console.WriteLine(" task IsCanceled: " + taskModEntry.IsCanceled);
        }
    }

    internal static Action<int>? ReportProgress;
    static int progress = -1;
    static int loadingSessionId;
    static int hideAfterDrawRegistered;
    static int hideTargetSession;

    internal static int Progress
    {
        get => Volatile.Read(ref progress);
        set
        {
            if (Interlocked.Exchange(ref progress, value) != value)
                ReportProgress?.Invoke(value);
        }
    }

    /// <summary>Advance progress monotonically within the active loading session (never jumps backwards).</summary>
    internal static void AdvanceProgress(int value)
    {
        int clamped = Math.Clamp(value, 1, 100);
        while (true)
        {
            int cur = Volatile.Read(ref progress);
            if (cur >= clamped)
                return;
            if (Interlocked.CompareExchange(ref progress, clamped, cur) == cur)
            {
                ReportProgress?.Invoke(clamped);
                return;
            }
        }
    }

    internal static void StartLoadingScreen(int initialProgress = 10)
    {
        Interlocked.Increment(ref loadingSessionId);
        // Cancel any stale HideAfterDraw pending from a previous session.
        if (Interlocked.Exchange(ref hideAfterDrawRegistered, 0) != 0)
            SGameRunner.UnregisterOnDraw(HideAfterDraw);

        AppContext.SetData("SVVE.ContentPatcherProgress", (Action<int, int>)OnContentPatcherBootProgress);
        int clamped = Math.Clamp(initialProgress, 1, 100);
        Interlocked.Exchange(ref progress, clamped);
        ReportProgress?.Invoke(clamped);
    }

    internal static void StartSaveLoadingScreen()
    {
        Interlocked.Increment(ref loadingSessionId);
        if (Interlocked.Exchange(ref hideAfterDrawRegistered, 0) != 0)
            SGameRunner.UnregisterOnDraw(HideAfterDraw);

        // Start cleanly at determinate 2% (never flashes stale 100% or indeterminate glitch).
        Interlocked.Exchange(ref progress, 2);
        ReportProgress?.Invoke(2);
    }

    internal static void StopLoadingScreen()
    {
        int session = Volatile.Read(ref loadingSessionId);
        Volatile.Write(ref hideTargetSession, session);
        if (Interlocked.Exchange(ref hideAfterDrawRegistered, 1) == 0)
            SGameRunner.RegisterOnDraw(HideAfterDraw);
    }

    static void OnContentPatcherBootProgress(int completedWeight, int totalWeight)
    {
        if (totalWeight <= 0)
            return;
        // Map ContentPatcher's parallel patch loading cleanly into 73%..94% of the boot bar
        // (eliminating the 6-15 second stall at 95%).
        int pct = 73 + (int)Math.Clamp((long)completedWeight * 21 / totalWeight, 0, 21);
        AdvanceProgress(pct);
    }

    static void HideAfterDraw(GameTime time)
    {
        Interlocked.Exchange(ref hideAfterDrawRegistered, 0);
        SGameRunner.UnregisterOnDraw(HideAfterDraw);
        if (Volatile.Read(ref loadingSessionId) != Volatile.Read(ref hideTargetSession))
            return;
        Progress = -1;
    }
}
