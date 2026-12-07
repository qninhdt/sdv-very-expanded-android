using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Reflection;
using System.Threading;

namespace Launcher.Game;

/// <summary>
/// Prevents <see cref="MonoGameAndroidGameView.Pause"/> from deadlocking the Android main UI thread
/// when <see cref="AndroidGameActivity.RenderOnUIThread"/> is <c>false</c>.
///
/// Stock MonoGame calls unbounded <c>_waitForResumedStateProcessed.WaitOne()</c> and
/// <c>_waitForPausedStateProcessed.WaitOne()</c> on the UI thread during <c>Activity.OnPause()</c>.
/// During SMAPI boot (20-40s) or save load (10-30s), the worker thread is busy inside a single
/// <c>RunIteration()</c> frame and may also dispatch work to <c>RunOnUiThread</c>, causing a
/// permanent white-screen freeze and Broadcast/Input ANR if the user opens Recents or presses Home.
/// </summary>
[HarmonyPatch]
internal static class MonoGamePauseFix
{
    const int MaxPauseWaitMs = 150;

    // MonoGameAndroidGameView.InternalState enum values
    const int StatePausingUIThread = 0;
    const int StateResumingUIThread = 1;
    const int StatePausedGameThread = 3;
    const int StateRunningGameThread = 4;

    // Tracks whether the Activity is currently resumed so a delayed processStatePausing()
    // finishing concurrently with Resume() cannot leave _internalState stuck in Paused_GameThread.
    static volatile bool _wantResume = true;

    static readonly Type ViewType = typeof(MonoGameAndroidGameView);
    static readonly MethodInfo EnsureUndisposedMethod = AccessTools.Method(ViewType, "EnsureUndisposed");
    static readonly FieldInfo InternalStateField = AccessTools.Field(ViewType, "_internalState");
    static readonly FieldInfo WaitForResumedField = AccessTools.Field(ViewType, "_waitForResumedStateProcessed");
    static readonly FieldInfo WaitForPausedField = AccessTools.Field(ViewType, "_waitForPausedStateProcessed");
    static readonly FieldInfo WaitForMainLoopField = AccessTools.Field(ViewType, "_waitForMainGameLoop");
    static readonly FieldInfo LockObjectField = AccessTools.Field(ViewType, "_lockObject");
    static readonly FieldInfo AndroidSurfaceAvailableField = AccessTools.Field(ViewType, "androidSurfaceAvailable");
    static readonly FieldInfo GlSurfaceAvailableField = AccessTools.Field(ViewType, "glSurfaceAvailable");
    static readonly FieldInfo NeedForceRecreateField = AccessTools.Field(ViewType, "needToForceRecreateSurface");

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MonoGameAndroidGameView), nameof(MonoGameAndroidGameView.Pause))]
    static bool Prefix_Pause(MonoGameAndroidGameView __instance)
    {
        try
        {
            _wantResume = false;
            EnsureUndisposedMethod?.Invoke(__instance, null);

            int state = Convert.ToInt32(InternalStateField.GetValue(__instance));
            if (state != StateRunningGameThread)
                return false;

            bool renderOnUi = __instance.RenderOnUIThread;
            var waitResumed = (ManualResetEvent)WaitForResumedField.GetValue(__instance);
            var waitPaused = (ManualResetEvent)WaitForPausedField.GetValue(__instance);
            var waitMainLoop = (AutoResetEvent)WaitForMainLoopField.GetValue(__instance);
            var lockObj = LockObjectField.GetValue(__instance);

            if (!renderOnUi && waitResumed is not null)
            {
                // Bounded wait instead of infinite WaitOne() so UI thread never deadlocks during boot/load.
                waitResumed.WaitOne(MaxPauseWaitMs);
            }

            waitMainLoop?.Reset();

            bool surfaceAvailable;
            lock (lockObj)
            {
                surfaceAvailable = (bool)AndroidSurfaceAvailableField.GetValue(__instance);
                if (!surfaceAvailable)
                {
                    InternalStateField.SetValue(__instance, Enum.ToObject(InternalStateField.FieldType, StatePausedGameThread));
                }
                else
                {
                    waitPaused?.Reset();
                    InternalStateField.SetValue(__instance, Enum.ToObject(InternalStateField.FieldType, StatePausingUIThread));
                }
            }

            if (!renderOnUi && surfaceAvailable && waitPaused is not null)
            {
                // Normal 60fps gameplay completes in ~8-16ms; heavy boot/load times out cleanly after 150ms
                // and marks surface for safe recreation upon resume.
                if (!waitPaused.WaitOne(MaxPauseWaitMs))
                {
                    lock (lockObj)
                    {
                        NeedForceRecreateField.SetValue(__instance, true);
                    }
                    Console.WriteLine("MonoGamePauseFix: worker busy during Pause (boot/load), skipped UI block & flagged surface recreation");
                }
            }

            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine("MonoGamePauseFix.Prefix_Pause fallback: " + ex.Message);
            return true;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MonoGameAndroidGameView), nameof(MonoGameAndroidGameView.Resume))]
    static void Prefix_Resume()
    {
        _wantResume = true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MonoGameAndroidGameView), "processStatePausing")]
    static void Prefix_processStatePausing()
    {
        try
        {
            SMAPIActivity.OnWorkerThreadPausing?.Invoke();
        }
        catch (Exception ex)
        {
            Console.WriteLine("MonoGamePauseFix.Prefix_processStatePausing backup hook error: " + ex.Message);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MonoGameAndroidGameView), "processStatePausing")]
    static void Postfix_processStatePausing(MonoGameAndroidGameView __instance)
    {
        if (!_wantResume)
            return;

        try
        {
            var lockObj = LockObjectField.GetValue(__instance);
            var waitMainLoop = (AutoResetEvent)WaitForMainLoopField.GetValue(__instance);
            lock (lockObj)
            {
                if (_wantResume && Convert.ToInt32(InternalStateField.GetValue(__instance)) == StatePausedGameThread)
                {
                    InternalStateField.SetValue(__instance, Enum.ToObject(InternalStateField.FieldType, StateResumingUIThread));
                }
            }
            waitMainLoop?.Set();
            Console.WriteLine("MonoGamePauseFix: recovered concurrent Resume during processStatePausing");
        }
        catch (Exception ex)
        {
            Console.WriteLine("MonoGamePauseFix.Postfix_processStatePausing error: " + ex.Message);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MonoGameAndroidGameView), "SurfaceCreated")]
    static void Postfix_SurfaceCreated(MonoGameAndroidGameView __instance)
    {
        try
        {
            var lockObj = LockObjectField.GetValue(__instance);
            var waitMainLoop = (AutoResetEvent)WaitForMainLoopField.GetValue(__instance);
            lock (lockObj)
            {
                // If Android recreated the native ANativeWindow while a GL surface was still bound
                // (e.g. Pause timed out mid-boot before DestroyGLSurface ran), force clean recreation.
                if ((bool)GlSurfaceAvailableField.GetValue(__instance))
                {
                    NeedForceRecreateField.SetValue(__instance, true);
                }

                if (_wantResume && Convert.ToInt32(InternalStateField.GetValue(__instance)) == StatePausedGameThread)
                {
                    InternalStateField.SetValue(__instance, Enum.ToObject(InternalStateField.FieldType, StateResumingUIThread));
                }
            }
            waitMainLoop?.Set();
        }
        catch (Exception ex)
        {
            Console.WriteLine("MonoGamePauseFix.Postfix_SurfaceCreated error: " + ex.Message);
        }
    }
}
