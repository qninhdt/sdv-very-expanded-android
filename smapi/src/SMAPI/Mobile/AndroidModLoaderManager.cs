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
        // Drain queued Mod.Entry() calls in a 150ms time-budgeted loop instead of strictly 1 mod per 16.67ms frame.
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed.TotalMilliseconds < 150.0)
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

            // If SMAPI is still loading/launching mods on the loader thread, wait briefly for the next mod's Entry()
            // instead of burning a 16.67ms VSync render frame between each mod.
            if (CurrentStatus == LoadStatus.Starting)
            {
                if (!modEntryWakeEvent.WaitOne(2))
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
    internal static int Progress
    {
        set
        {
            if (Interlocked.Exchange(ref progress, value) != value)
                ReportProgress?.Invoke(value);
        }
    }

    internal static void StartLoadingScreen() => Progress = 2;

    internal static void StopLoadingScreen() => SGameRunner.RegisterOnDraw(HideAfterDraw);

    static void HideAfterDraw(GameTime time)
    {
        SGameRunner.UnregisterOnDraw(HideAfterDraw);
        Progress = -1;
    }
}
