using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal;
using StardewValley.Extensions;

namespace StardewModdingAPI.Mobile;

[HarmonyPatch]
internal static class AndroidSModHooks
{
    static IMonitor Monitor => SCore.Instance.SMAPIMonitor;

    static readonly Action? monoGameThreadingRun;
    static readonly IList? monoGameQueuedActions;
    static readonly AutoResetEvent mainThreadWakeEvent = new(false);
    static int activeBackgroundTaskCount;

    internal static bool HasActiveBackgroundTasks => Volatile.Read(ref activeBackgroundTaskCount) > 0;

    static AndroidSModHooks()
    {
        try
        {
            Type? threadingType = typeof(Game).Assembly.GetType("Microsoft.Xna.Framework.Threading");
            if (threadingType != null)
            {
                MethodInfo? runMethod = threadingType.GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (runMethod != null)
                    monoGameThreadingRun = (Action)Delegate.CreateDelegate(typeof(Action), runMethod);

                FieldInfo? queuedField = threadingType.GetField("_queuedActions", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                monoGameQueuedActions = queuedField?.GetValue(null) as IList;
            }
        }
        catch
        {
            // fallback gracefully if MonoGame internals differ
        }
    }

    static bool TryPumpMonoGameUIQueue()
    {
        if (monoGameThreadingRun == null || monoGameQueuedActions == null)
            return false;

        bool hasWork;
        lock (monoGameQueuedActions)
            hasWork = monoGameQueuedActions.Count > 0;

        if (!hasWork)
            return false;

        long start = Optimizer.DeepLoadProfiler.Enabled ? Stopwatch.GetTimestamp() : 0;
        monoGameThreadingRun();
        if (Optimizer.DeepLoadProfiler.Enabled)
            Optimizer.DeepLoadProfiler.RecordLoadStage("MonoGame-UI-batch", start);
        return true;
    }

    internal static void Init()
    {
        AndroidGameLoopManager.RegisterOnGameUpdating(OnGameUpdating_TaskUpdate);
    }

    internal static bool OnGameUpdating_TaskUpdate(GameTime time)
    {
        bool markSkipGameUpdating = false;
        bool hasBgTasks = HasActiveBackgroundTasks;

        // While background loading tasks (e.g. Load_LoadForNewGame, Load_Locations) are running,
        // pump both SMAPI's main-thread queue AND MonoGame's Threading.BlockOnUIThread queue
        // continuously for up to 150ms per frame instead of sleeping 16.67ms VSync per GL call.
        // Every ~150ms we still return so MonoGame renders a loading frame (no ANR).
        double budgetMs = hasBgTasks ? 150.0 : 32.0;
        long started = Stopwatch.GetTimestamp();
        int idleSpins = 0;

        while (true)
        {
            bool didWork = false;

            while (queueTaskNeedToStartOnMainThread.TryDequeue(out var task))
            {
                didWork = true;
                bool shouldShowLogTask = task.name is not null;
                markSkipGameUpdating = true;

                if (shouldShowLogTask)
                {
                    var stopwatch = Stopwatch.StartNew();
                    task.task.RunSynchronously();
                    stopwatch.Stop();
                    Monitor.Log($"Done taskOnMainThread: '{task.name}' in {stopwatch.Elapsed.TotalMilliseconds}ms");
                    if (stopwatch.Elapsed.TotalMilliseconds > 2000)
                    {
                        Monitor.Log($"Warn!!, current task MainThread '{task.name}' " +
                            $"it's very long time in {stopwatch.Elapsed.TotalMilliseconds:F3}ms", LogLevel.Warn);
                    }
                }
                else
                {
                    task.task.RunSynchronously();
                }

                if (Stopwatch.GetElapsedTime(started).TotalMilliseconds > budgetMs)
                    break;
            }

            if (TryPumpMonoGameUIQueue())
            {
                didWork = true;
                markSkipGameUpdating = true;
            }

            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds >= budgetMs)
                break;

            if (!HasActiveBackgroundTasks)
            {
                // No background tasks left; exit once both queues are empty.
                if (queueTaskNeedToStartOnMainThread.IsEmpty)
                    break;
                continue;
            }

            markSkipGameUpdating = true;

            if (didWork)
            {
                idleSpins = 0;
            }
            else if (idleSpins < 40)
            {
                idleSpins++;
                Thread.Yield();
            }
            else
            {
                // Brief wait: wakes immediately on AddTaskRunOnMainThread or task completion,
                // and checks MonoGame's _queuedActions every <=1ms instead of 16.67ms VSync.
                mainThreadWakeEvent.WaitOne(1);
            }
        }

        //process task background thread
        lock (listTaskOnThreadBackground)
        {
            if (listTaskOnThreadBackground.Count > 0)
            {
                listTaskOnThreadBackground.RemoveAll(task => task.IsCompleted);
            }
            if (listTaskOnThreadBackground.Count > 0)
            {
                markSkipGameUpdating = true;
            }
        }

        return markSkipGameUpdating;
    }
    internal class TaskOnMainThread
    {
        public readonly string? name;
        public readonly Task task;
        public TaskOnMainThread(Task task, string? name)
        {
            this.task = task;
            this.name = name;
        }
    }
    static List<Task> listTaskOnThreadBackground = new();
    static ConcurrentQueue<TaskOnMainThread> queueTaskNeedToStartOnMainThread = new();

    internal static Task AddTaskRunOnMainThread(Action callback, string name)
        => AddTaskRunOnMainThread(new Task(callback), name);

    internal static Task AddTaskRunOnMainThread(Task yourTask, string? taskName)
    {
        var taskOnMainThread = new TaskOnMainThread(yourTask, taskName);
        queueTaskNeedToStartOnMainThread.Enqueue(taskOnMainThread);
        mainThreadWakeEvent.Set();
        return yourTask;
    }
    internal static Task StartTaskBackground(Action callback, string nameID)
    {
        return StartTaskBackground(new Task(callback), nameID);
    }
    internal static Task StartTaskBackground(Task gameTask, string nameID)
    {
        long queued = Stopwatch.GetTimestamp();
        Monitor.Log($"Try StartTask name: '{nameID}' on Android SModHook");

        Interlocked.Increment(ref activeBackgroundTaskCount);

        //setup
        var currentModHookTask = new Task(() =>
        {
            long started = Stopwatch.GetTimestamp();
            bool deferReadSave = nameID == "Load_ReadSave";
            try
            {
                if (deferReadSave)
                {
                    Optimizer.LazyTilesheetOptimizer.EnterDefer();
                    Optimizer.FastMapCache.StartParallelPreload();
                }
                else if (nameID == "Load_LoadForNewGame")
                {
                    Optimizer.FastMapCache.OnLoadForNewGameStarted();
                }

                var st = Stopwatch.StartNew();
                Monitor.Log($"Starting Task On Background id: '{nameID}' queue={Stopwatch.GetElapsedTime(queued, started).TotalMilliseconds:F1}ms setup={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1}ms");
                gameTask.RunSynchronously();
                st.Stop();
                Monitor.Log($"Completed Task On Background id: {nameID} in {st.Elapsed.TotalMilliseconds}ms");
            }
            catch (Exception ex)
            {
                Monitor.Log($"Exception on task id: {nameID}");
                Monitor.Log($"{ex.GetLogSummary()}");
            }
            finally
            {
                if (deferReadSave)
                    Optimizer.LazyTilesheetOptimizer.ExitDefer();
                if (nameID == "Load_LoadForNewGame")
                    Optimizer.FastMapCache.OnLoadForNewGameCompleted();

                Interlocked.Decrement(ref activeBackgroundTaskCount);
                mainThreadWakeEvent.Set();
            }
        });

        lock (listTaskOnThreadBackground)
        {
            listTaskOnThreadBackground.Add(currentModHookTask);
        }

        //ready
        currentModHookTask.Start();

        return currentModHookTask;
    }

}
