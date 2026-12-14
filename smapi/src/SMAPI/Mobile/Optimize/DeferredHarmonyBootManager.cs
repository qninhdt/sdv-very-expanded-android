#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI.Framework;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Intercepts purely in-game Harmony patches applied by mods during boot (<c>Mod.Entry</c> and <c>GameLaunched</c>)
/// and defers MonoMod detour + RyuJIT compilation until after the Title Screen is visible (staggered per frame,
/// and 100% flushed synchronously before <c>SaveGame.Load</c> / <c>NewGame</c>).
/// </summary>
internal static class DeferredHarmonyBootManager
{
    private static readonly FieldInfo? InstanceField = AccessTools.Field(typeof(PatchProcessor), "instance");
    private static readonly FieldInfo? OriginalField = AccessTools.Field(typeof(PatchProcessor), "original");
    private static readonly FieldInfo? PrefixField = AccessTools.Field(typeof(PatchProcessor), "prefix");
    private static readonly FieldInfo? PostfixField = AccessTools.Field(typeof(PatchProcessor), "postfix");
    private static readonly FieldInfo? TranspilerField = AccessTools.Field(typeof(PatchProcessor), "transpiler");
    private static readonly FieldInfo? FinalizerField = AccessTools.Field(typeof(PatchProcessor), "finalizer");
    private static readonly FieldInfo? InnerPrefixField = AccessTools.Field(typeof(PatchProcessor), "innerprefix");
    private static readonly FieldInfo? InnerPostfixField = AccessTools.Field(typeof(PatchProcessor), "innerpostfix");

    private static readonly object QueueLock = new();
    private static readonly Queue<PatchProcessor> DeferredQueue = new();

    private static volatile bool IsInstalled;
    private static volatile bool IsDeferring;
    [ThreadStatic]
    private static bool IsFlushingOnThisThread;

    private static int DeferredCount;
    private static int AppliedCount;
    private static int CancelledCount;

    private static readonly HashSet<string> StrictlyInGameMenuTypes = new(StringComparer.Ordinal)
    {
        "StardewValley.Menus.ShopMenu",
        "StardewValley.Menus.InventoryPage",
        "StardewValley.Menus.CraftingPage",
        "StardewValley.Menus.GameMenu",
        "StardewValley.Menus.DialogueBox",
        "StardewValley.Menus.BobberBar",
        "StardewValley.Menus.ForgeMenu",
        "StardewValley.Menus.SocialPage",
        "StardewValley.Menus.SkillsPage",
        "StardewValley.Menus.CollectionsPage",
        "StardewValley.Menus.MapPage",
        "StardewValley.Menus.ShippingMenu",
        "StardewValley.Menus.ItemGrabMenu",
        "StardewValley.Menus.CarpenterMenu",
        "StardewValley.Menus.PurchaseAnimalsMenu",
        "StardewValley.Menus.AnimalQueryMenu",
        "StardewValley.Menus.LetterViewerMenu",
        "StardewValley.Menus.Billboard",
        "StardewValley.Menus.QuestLog",
        "StardewValley.Menus.SpecialOrdersBoard",
        "StardewValley.Menus.MuseumMenu",
        "StardewValley.Menus.GeodeMenu",
        "StardewValley.Menus.TailoringMenu",
        "StardewValley.Menus.DyeMenu",
        "StardewValley.Menus.PondQueryMenu",
        "StardewValley.Menus.BuffsDisplay",
        "StardewValley.Menus.DayTimeMoneyBox",
        "StardewValley.Menus.Toolbar",
        "StardewValley.Menus.JunimoNoteMenu",
        "StardewValley.Menus.MineElevatorMenu",
        "StardewValley.Menus.FieldOfficeMenu",
        "StardewValley.Menus.RenovateMenu",
        "StardewValley.Menus.FishTankFurniture",
        "StardewValley.Menus.PowersTab",
        "StardewValley.Menus.AnimalsPage",
        "StardewValley.Menus.OptionsPage"
    };

    private static readonly string[] StrictlyInGameTypeNames =
    [
        "StardewValley.GameLocation",
        "StardewValley.Farm",
        "StardewValley.NPC",
        "StardewValley.FarmAnimal",
        "StardewValley.Object",
        "StardewValley.Item",
        "StardewValley.Tool",
        "StardewValley.Crop",
        "StardewValley.Buff",
        "StardewValley.Event",
        "StardewValley.Dialogue",
        "StardewValley.CraftingRecipe",
        "StardewValley.FishingRod",
        "StardewValley.SlimeHutch"
    ];

    private static readonly string[] StrictlyInGameNamespacePrefixes =
    [
        "StardewValley.Locations.",
        "StardewValley.Characters.",
        "StardewValley.Monsters.",
        "StardewValley.Objects.",
        "StardewValley.Tools.",
        "StardewValley.TerrainFeatures.",
        "StardewValley.Buildings.",
        "StardewValley.Projectiles.",
        "StardewValley.SpecialOrders.",
        "StardewValley.Quests.",
        "StardewValley.Buffs.",
        "StardewValley.Pathfinding.",
        "StardewValley.Enchantments.",
        "StardewValley.BellsAndWhistles.",
        "StardewValley.Companions."
    ];

    internal static bool HasPending
    {
        get
        {
            lock (QueueLock)
                return DeferredQueue.Count > 0;
        }
    }

    internal static void InstallAndBeginDeferral(Harmony harmony)
    {
        if (IsInstalled || InstanceField == null || OriginalField == null)
            return;

        try
        {
            MethodInfo? patchMethod = AccessTools.Method(typeof(PatchProcessor), nameof(PatchProcessor.Patch));
            MethodInfo? prefix = AccessTools.Method(typeof(DeferredHarmonyBootManager), nameof(Prefix_PatchProcessor_Patch));
            if (patchMethod == null || prefix == null)
                return;

            IsDeferring = false;
            harmony.Patch(patchMethod, prefix: new HarmonyMethod(prefix));

            // Also intercept Harmony unpatch calls while deferred patches exist in the queue so
            // mod fixes (e.g. UnlockableBundlesModFix) or mods unpatching a deferred patch don't
            // have it silently re-applied after Title Screen.
            MethodInfo? unpatchByMethod = AccessTools.Method(typeof(PatchProcessor), nameof(PatchProcessor.Unpatch), [typeof(MethodInfo)]);
            MethodInfo? unpatchByMethodPrefix = AccessTools.Method(typeof(DeferredHarmonyBootManager), nameof(Prefix_PatchProcessor_UnpatchMethod));
            if (unpatchByMethod != null && unpatchByMethodPrefix != null)
                harmony.Patch(unpatchByMethod, prefix: new HarmonyMethod(unpatchByMethodPrefix));

            MethodInfo? unpatchByType = AccessTools.Method(typeof(PatchProcessor), nameof(PatchProcessor.Unpatch), [typeof(HarmonyPatchType), typeof(string)]);
            MethodInfo? unpatchByTypePrefix = AccessTools.Method(typeof(DeferredHarmonyBootManager), nameof(Prefix_PatchProcessor_UnpatchType));
            if (unpatchByType != null && unpatchByTypePrefix != null)
                harmony.Patch(unpatchByType, prefix: new HarmonyMethod(unpatchByTypePrefix));

            MethodInfo? unpatchAll = AccessTools.Method(typeof(Harmony), nameof(Harmony.UnpatchAll), [typeof(string)]);
            MethodInfo? unpatchAllPrefix = AccessTools.Method(typeof(DeferredHarmonyBootManager), nameof(Prefix_Harmony_UnpatchAll));
            if (unpatchAll != null && unpatchAllPrefix != null)
                harmony.Patch(unpatchAll, prefix: new HarmonyMethod(unpatchAllPrefix));

            IsInstalled = true;
            IsDeferring = true;
        }
        catch (Exception ex)
        {
            SCore.Instance?.SMAPIMonitor.Log($"DeferredHarmonyBootManager: failed to install ({ex.Message}); running eager.", LogLevel.Trace);
        }
    }

    /// <summary>Stop deferring new patches once the Title Screen is visible; begin draining queued patches.</summary>
    internal static void EndBootDeferralWindow()
    {
        if (!IsDeferring)
            return;
        IsDeferring = false;
        SCore.Instance?.SMAPIMonitor.Log($"DeferredHarmonyBootManager: deferred {DeferredCount} purely in-game Harmony patch(es) past Title Screen (cancelled={CancelledCount}).", LogLevel.Trace);
    }

    /// <summary>Apply up to <paramref name="maxPerFrame"/> deferred patches on the Title Screen without hitching.</summary>
    internal static void DrainBatch(int maxPerFrame = 8)
    {
        int applied = 0;
        while (applied < maxPerFrame)
        {
            PatchProcessor? proc;
            lock (QueueLock)
            {
                if (!DeferredQueue.TryDequeue(out proc))
                    break;
            }
            ApplyProcessor(proc);
            applied++;
        }
    }

    /// <summary>Synchronously apply all remaining deferred patches before save load or new game creation.</summary>
    internal static void EnsureAllApplied()
    {
        IsDeferring = false;
        int flushed = 0;
        var sw = Stopwatch.StartNew();
        while (true)
        {
            PatchProcessor? proc;
            lock (QueueLock)
            {
                if (!DeferredQueue.TryDequeue(out proc))
                    break;
            }
            ApplyProcessor(proc);
            flushed++;
        }
        sw.Stop();
        if (flushed > 0)
            SCore.Instance?.SMAPIMonitor.Log($"DeferredHarmonyBootManager: flushed {flushed} remaining deferred Harmony patch(es) in {sw.ElapsedMilliseconds}ms (total applied={AppliedCount}).", LogLevel.Trace);
    }

    private static void ApplyProcessor(PatchProcessor proc)
    {
        bool prev = IsFlushingOnThisThread;
        IsFlushingOnThisThread = true;
        try
        {
            proc.Patch();
            AppliedCount++;
        }
        catch (Exception ex)
        {
            MethodBase? orig = OriginalField?.GetValue(proc) as MethodBase;
            SCore.Instance?.SMAPIMonitor.Log($"DeferredHarmonyBootManager: failed applying deferred patch on '{orig?.DeclaringType?.FullName}.{orig?.Name}': {ex.Message}", LogLevel.Warn);
        }
        finally
        {
            IsFlushingOnThisThread = prev;
        }
    }

    private static bool Prefix_PatchProcessor_Patch(PatchProcessor __instance, ref MethodInfo? __result)
    {
        if (!IsDeferring || IsFlushingOnThisThread)
            return true;

        try
        {
            Harmony? owner = InstanceField?.GetValue(__instance) as Harmony;
            string? id = owner?.Id;
            if (id is nameof(AndroidPatcher) or "Launcher" or "AndroidCoreClrFix")
                return true;

            MethodBase? original = OriginalField?.GetValue(__instance) as MethodBase;
            if (original == null || !IsStrictlyInGameTarget(original))
                return true;

            lock (QueueLock)
                DeferredQueue.Enqueue(__instance);
            DeferredCount++;
            __result = null;
            return false;
        }
        catch
        {
            return true;
        }
    }

    private static void Prefix_PatchProcessor_UnpatchMethod(PatchProcessor __instance, MethodInfo patch)
    {
        if (patch == null)
            return;

        MethodBase? original = OriginalField?.GetValue(__instance) as MethodBase;
        if (original == null)
            return;

        CancelDeferredByMethod(original, patch);
    }

    private static void Prefix_PatchProcessor_UnpatchType(PatchProcessor __instance, HarmonyPatchType type, string harmonyID)
    {
        MethodBase? original = OriginalField?.GetValue(__instance) as MethodBase;
        if (original == null)
            return;

        CancelDeferredByType(original, type, harmonyID);
    }

    private static void Prefix_Harmony_UnpatchAll(string? harmonyID)
    {
        CancelDeferredById(harmonyID);
    }

    private static bool ClearFieldIfMatches(PatchProcessor proc, FieldInfo? field, MethodInfo target)
    {
        if (field?.GetValue(proc) is HarmonyMethod hm && hm.method == target)
        {
            field.SetValue(proc, null);
            return true;
        }
        return false;
    }

    private static bool HasAnyPatch(PatchProcessor proc)
    {
        return PrefixField?.GetValue(proc) != null
            || PostfixField?.GetValue(proc) != null
            || TranspilerField?.GetValue(proc) != null
            || FinalizerField?.GetValue(proc) != null
            || InnerPrefixField?.GetValue(proc) != null
            || InnerPostfixField?.GetValue(proc) != null;
    }

    internal static void CancelDeferredByMethod(MethodBase original, MethodInfo patch)
    {
        lock (QueueLock)
        {
            int count = DeferredQueue.Count;
            if (count == 0)
                return;

            for (int i = 0; i < count; i++)
            {
                PatchProcessor proc = DeferredQueue.Dequeue();
                MethodBase? procOrig = OriginalField?.GetValue(proc) as MethodBase;
                if (procOrig == original)
                {
                    bool removed = false;
                    removed |= ClearFieldIfMatches(proc, PrefixField, patch);
                    removed |= ClearFieldIfMatches(proc, PostfixField, patch);
                    removed |= ClearFieldIfMatches(proc, TranspilerField, patch);
                    removed |= ClearFieldIfMatches(proc, FinalizerField, patch);
                    removed |= ClearFieldIfMatches(proc, InnerPrefixField, patch);
                    removed |= ClearFieldIfMatches(proc, InnerPostfixField, patch);
                    if (removed)
                    {
                        CancelledCount++;
                        if (!HasAnyPatch(proc))
                            continue;
                    }
                }
                DeferredQueue.Enqueue(proc);
            }
        }
    }

    internal static void CancelDeferredByType(MethodBase original, HarmonyPatchType type, string? harmonyID)
    {
        bool matchAllIds = string.IsNullOrEmpty(harmonyID) || harmonyID == "*";
        lock (QueueLock)
        {
            int count = DeferredQueue.Count;
            if (count == 0)
                return;

            for (int i = 0; i < count; i++)
            {
                PatchProcessor proc = DeferredQueue.Dequeue();
                MethodBase? procOrig = OriginalField?.GetValue(proc) as MethodBase;
                Harmony? owner = InstanceField?.GetValue(proc) as Harmony;
                if (procOrig == original && (matchAllIds || string.Equals(owner?.Id, harmonyID, StringComparison.Ordinal)))
                {
                    bool removed = false;
                    if (type is HarmonyPatchType.All or HarmonyPatchType.Prefix)
                    {
                        if (PrefixField?.GetValue(proc) != null) { PrefixField.SetValue(proc, null); removed = true; }
                        if (InnerPrefixField?.GetValue(proc) != null) { InnerPrefixField.SetValue(proc, null); removed = true; }
                    }
                    if (type is HarmonyPatchType.All or HarmonyPatchType.Postfix)
                    {
                        if (PostfixField?.GetValue(proc) != null) { PostfixField.SetValue(proc, null); removed = true; }
                        if (InnerPostfixField?.GetValue(proc) != null) { InnerPostfixField.SetValue(proc, null); removed = true; }
                    }
                    if (type is HarmonyPatchType.All or HarmonyPatchType.Transpiler)
                    {
                        if (TranspilerField?.GetValue(proc) != null) { TranspilerField.SetValue(proc, null); removed = true; }
                    }
                    if (type is HarmonyPatchType.All or HarmonyPatchType.Finalizer)
                    {
                        if (FinalizerField?.GetValue(proc) != null) { FinalizerField.SetValue(proc, null); removed = true; }
                    }
                    if (removed)
                    {
                        CancelledCount++;
                        if (!HasAnyPatch(proc))
                            continue;
                    }
                }
                DeferredQueue.Enqueue(proc);
            }
        }
    }

    internal static void CancelDeferredById(string? harmonyID)
    {
        bool matchAllIds = string.IsNullOrEmpty(harmonyID) || harmonyID == "*";
        lock (QueueLock)
        {
            int count = DeferredQueue.Count;
            if (count == 0)
                return;

            for (int i = 0; i < count; i++)
            {
                PatchProcessor proc = DeferredQueue.Dequeue();
                Harmony? owner = InstanceField?.GetValue(proc) as Harmony;
                if (matchAllIds || string.Equals(owner?.Id, harmonyID, StringComparison.Ordinal))
                {
                    CancelledCount++;
                    continue;
                }
                DeferredQueue.Enqueue(proc);
            }
        }
    }

    internal static bool IsStrictlyInGameTarget(MethodBase original)
    {
        Type? declaring = original.DeclaringType;
        if (declaring == null)
            return false;

        string? fullName = declaring.FullName;
        if (string.IsNullOrEmpty(fullName))
            return false;

        // Farmer.ctor and Farmer.initNetFields run during Game1.resetPlayer() in AfterLoadContent — keep eager!
        if (fullName == "StardewValley.Farmer")
        {
            string name = original.Name;
            return name is not ".ctor" and not ".cctor" and not "initNetFields" and not "resetFriendshipsForNewDay";
        }

        if (StrictlyInGameMenuTypes.Contains(fullName))
            return true;

        for (int i = 0; i < StrictlyInGameTypeNames.Length; i++)
        {
            if (fullName == StrictlyInGameTypeNames[i])
                return true;
        }

        for (int i = 0; i < StrictlyInGameNamespacePrefixes.Length; i++)
        {
            if (fullName.StartsWith(StrictlyInGameNamespacePrefixes[i], StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
#endif
