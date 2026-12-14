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

    private static readonly object QueueLock = new();
    private static readonly Queue<PatchProcessor> DeferredQueue = new();

    private static volatile bool IsInstalled;
    private static volatile bool IsDeferring;
    [ThreadStatic]
    private static bool IsFlushingOnThisThread;

    private static int DeferredCount;
    private static int AppliedCount;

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
        SCore.Instance?.SMAPIMonitor.Log($"DeferredHarmonyBootManager: deferred {DeferredCount} purely in-game Harmony patch(es) past Title Screen.", LogLevel.Trace);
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
