using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI.Framework;
using StardewValley.Menus;

namespace StardewModdingAPI.Mobile;

/// <summary>
/// Bridges Stardew Mobile's native backup UX (Settings "Save Backup" button, background OnPause
/// auto-backup, and TitleMenu "Continue where you left off?" dialog) to the bundled QuickSave engine.
/// </summary>
static class ModQuickSaveOptionPage
{
    static bool m_isQuickSaveModAvailable = false;
    static Assembly? modAssembly;
    static Type? MainType;
    static MethodInfo? TrySaveManualMethod;
    static MethodInfo? TrySavePauseMethod;
    static MethodInfo? HasValidEmergencyMethod;
    static MethodInfo? DiscardEmergencyMethod;
    static MethodInfo? TryLoadFromTitleMethod;
    static IMonitor? Monitor;

    internal static bool IsAvailable => m_isQuickSaveModAvailable;

    internal static void Init(AndroidModFixManager modFix)
    {
        Monitor = SCore.Instance.GetMonitorForGame();
        modFix.RegisterOnModLoaded("QuickSave.dll", (asm) =>
        {
            modAssembly = asm;
            MainType = modAssembly.GetType("QuickSave.Lib.Main");
            TrySaveManualMethod = AccessTools.Method(MainType, "TrySaveManualBackup")
                ?? AccessTools.Method(MainType, "TrySave", Type.EmptyTypes);
            TrySavePauseMethod = AccessTools.Method(MainType, "TrySaveForAndroidPause");
            HasValidEmergencyMethod = AccessTools.Method(MainType, "HasValidEmergencyBackup");
            DiscardEmergencyMethod = AccessTools.Method(MainType, "DiscardEmergencyBackup");
            TryLoadFromTitleMethod = AccessTools.Method(MainType, "TryLoadFromTitle");
            m_isQuickSaveModAvailable = TrySaveManualMethod is not null;

            RegisterPauseHook();
        });
    }

    static void RegisterPauseHook()
    {
        if (TrySavePauseMethod is null)
            return;

        try
        {
            var activity = SMAPIActivityTool.MainActivity;
            var hookField = AccessTools.Field(activity.GetType(), "OnWorkerThreadPausing");
            if (hookField is not null)
            {
                Action callback = TrySaveForAndroidPause;
                hookField.SetValue(null, callback);
                Monitor?.Log("Registered QuickSave worker-thread pause backup hook.", LogLevel.Trace);
            }
        }
        catch (Exception ex)
        {
            Monitor?.Log($"Failed to register QuickSave pause hook: {ex.Message}", LogLevel.Warn);
        }
    }

    internal static void SetupOptionPage(OptionsPage page, ref List<OptionsElement> options)
    {
        // Intentionally keep Stardew Mobile's native "Save Backup" button clean without inserting
        // extra QuickSave/QuickLoad buttons; DisableSaveBackup redirects Save Backup -> TrySaveManualBackup().
    }

    internal static bool TrySaveManualBackup()
    {
        if (!m_isQuickSaveModAvailable || TrySaveManualMethod is null)
            return false;

        try
        {
            object? res = TrySaveManualMethod.Invoke(null, null);
            return res is bool b ? b : true;
        }
        catch (Exception ex)
        {
            Monitor?.Log($"Error invoking QuickSave manual backup: {ex}", LogLevel.Error);
            return false;
        }
    }

    internal static void TrySaveForAndroidPause()
    {
        if (!m_isQuickSaveModAvailable || TrySavePauseMethod is null)
            return;

        try
        {
            TrySavePauseMethod.Invoke(null, null);
        }
        catch (Exception ex)
        {
            Monitor?.Log($"Error invoking QuickSave pause backup: {ex}", LogLevel.Warn);
        }
    }

    internal static bool HasValidEmergencyBackup()
    {
        if (!m_isQuickSaveModAvailable || HasValidEmergencyMethod is null)
            return false;

        try
        {
            return HasValidEmergencyMethod.Invoke(null, null) is bool b && b;
        }
        catch (Exception ex)
        {
            Monitor?.Log($"Error checking QuickSave emergency backup: {ex}", LogLevel.Warn);
            return false;
        }
    }

    internal static void DiscardEmergencyBackup()
    {
        if (!m_isQuickSaveModAvailable || DiscardEmergencyMethod is null)
            return;

        try
        {
            DiscardEmergencyMethod.Invoke(null, null);
        }
        catch (Exception ex)
        {
            Monitor?.Log($"Error discarding QuickSave emergency backup: {ex}", LogLevel.Warn);
        }
    }

    internal static bool TryLoadFromTitle()
    {
        if (!m_isQuickSaveModAvailable || TryLoadFromTitleMethod is null)
            return false;

        try
        {
            return TryLoadFromTitleMethod.Invoke(null, null) is bool b && b;
        }
        catch (Exception ex)
        {
            Monitor?.Log($"Error loading QuickSave emergency backup from title: {ex}", LogLevel.Error);
            return false;
        }
    }
}
