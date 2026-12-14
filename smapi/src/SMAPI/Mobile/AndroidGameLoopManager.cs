using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Android.App;
using Android.OS;
using HarmonyLib;
using Java.Util;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;
using StardewValley;

namespace StardewModdingAPI.Mobile;

[HarmonyPatch]
internal static class AndroidGameLoopManager
{
    internal delegate bool OnGameUpdatingDelegate(GameTime gameTime);
    static HashSet<OnGameUpdatingDelegate> listOnGameUpdating = new();
    static Queue<(bool IsAdd, OnGameUpdatingDelegate Callback)> pendingQueueChanges = new();

    /// <summary>
    /// Register On Main Thread Only!!
    /// </summary>
    /// <param name="onGameUpdate"></param>
    internal static void RegisterOnGameUpdating(OnGameUpdatingDelegate onGameUpdate)
    {
        pendingQueueChanges.Enqueue((true, onGameUpdate));
    }

    /// <summary>
    /// Unregister On Main Thread Only!!
    /// </summary>
    /// <param name="onGameUpdate"></param>
    internal static void UnregisterOnGameUpdating(OnGameUpdatingDelegate onGameUpdate)
    {
        pendingQueueChanges.Enqueue((false, onGameUpdate));
    }

    private static long audioOnlySince;

    public static bool IsSkipOriginalGameUpdating { get; private set; } = false;
    internal static void UpdateFrame_OnGameUpdating(GameTime gameTime)
    {
        // Estimate frame intervals where audio was the only callback holding back game updates.
        if (audioOnlySince != 0)
        {
            Optimizer.DeepLoadProfiler.RecordLoadStage("audio-only-frame-interval", audioOnlySince);
            audioOnlySince = 0;
        }

        //reset
        IsSkipOriginalGameUpdating = false;

        // Apply add/remove mutations in exact FIFO registration order so Unregister followed by Register
        // in the same frame never drops the newly registered callback.
        while (pendingQueueChanges.TryDequeue(out var change))
        {
            if (change.IsAdd)
                listOnGameUpdating.Add(change.Callback);
            else
                listOnGameUpdating.Remove(change.Callback);
        }

        //Console.WriteLine("Android Looper OnGameUpdating...");
        foreach (var callback in listOnGameUpdating)
        {
            if (callback(gameTime))
            {
                if (Optimizer.DeepLoadProfiler.Enabled)
                    audioOnlySince = !IsSkipOriginalGameUpdating && callback.Target is Audio.CustomAudioCueModificationManager
                        ? Stopwatch.GetTimestamp()
                        : 0;
                IsSkipOriginalGameUpdating = true;
            }
        }
    }


    [HarmonyPrefix]
    [HarmonyPatch(typeof(Game1), nameof(Game1.IsOnMainThread))]
    static bool Prefix_IsOnMainThread(ref bool __result)
    {
        __result = AndroidMainThread.IsOnMainThread;
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GraphicsDeviceManager), "ForceSetFullScreen")]
    static bool Prefix_ForceSetFullScreen(GraphicsDeviceManager __instance, System.Reflection.MethodBase __originalMethod)
    {
        if (Looper.MainLooper!.IsCurrentThread)
            return true;

        SMAPIActivityTool.MainActivity.RunOnUiThread(() => __originalMethod.Invoke(__instance, null));
        return false;
    }

    static Stopwatch TimerLogMemory = Stopwatch.StartNew();
    private static void PrintMemory()
    {
        const int refreshTime = 1000;
        if (TimerLogMemory.Elapsed.TotalMilliseconds < refreshTime)
            return;

        TimerLogMemory.Restart();

        var mainActivity = SMAPIActivityTool.MainActivity;
        ActivityManager activityManager = mainActivity.GetSystemService(Service.ActivityService) as ActivityManager;
        var memoryInfo = new ActivityManager.MemoryInfo();
        activityManager.GetMemoryInfo(memoryInfo);


        StringBuilder log = new();
        log.AppendLine("====== Log Mem Info ======");
        log.AppendLine($"Total Mem: {memoryInfo.TotalMem.KbToMB():F3} MB");
        log.AppendLine($"Available  Mem: {memoryInfo.AvailMem.KbToMB():F3} MB");
        log.AppendLine($"Is Low Mem: {memoryInfo.LowMemory}");
        var monitor = SCore.Instance?.SMAPIMonitor;
        if (monitor != null)
            monitor.Log(log.ToString(), LogLevel.Trace);
    }
    static float KbToMB(this long val) => (float)val / (1024f * 1024f);
}
