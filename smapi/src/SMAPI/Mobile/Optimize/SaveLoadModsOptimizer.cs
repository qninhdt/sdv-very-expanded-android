#if SMAPI_FOR_ANDROID
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;
using StardewValley;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Wave 3 Save-Load &amp; Morning Mod Optimizers (L3 + L4):
/// - L3 (<c>Automate</c>): skips ~330 completely empty locations and staggers <c>MachineManager.ReloadQueuedLocations</c>
///   (processing currentLocation/Farm/FarmHouse/Greenhouse/Cellar immediately on Tick 1, then draining 15/tick),
///   eliminating the ~2.0s single-frame Tick 1 freeze on save load &amp; every morning.
/// - L4 (<c>FarmTypeManager</c>):
///   1. Negative-caches <c>null</c> lookups in <c>Utility.GetTypeFromName</c> (kills repeated 30,000-type AppDomain scans for missing <c>TMXLoader</c>).
///   2. Suppresses redundant <c>content.json</c> flash re-writes during <c>Utility.LoadFarmData</c> (including SVE's 851 KB content.json!).
///   3. Replaces O(N^2) <c>TileValidator.GetTile</c> (<c>IndexOf</c> + <c>Remove</c>) with O(1) swap-with-last removal.
/// </summary>
internal static class SaveLoadModsOptimizer
{
    // --- L3: Automate ---
    private static FieldInfo? AutoReloadQueueField;
    private static FieldInfo? AutoRemoveQueueField;
    private static FieldInfo? AutoMachineDataField;
    private static FieldInfo? AutoFactoryField;
    private static MethodInfo? AutoGetLocationKeyMethod;
    private static readonly Queue<GameLocation> AutoPendingBatch = new();
    private const int AutoBatchSizePerTick = 8;
    private const int AutoHeavyLocationThreshold = 250;

    // --- L4: FarmTypeManager ---
    private static readonly ConcurrentDictionary<(string TypeName, Type? BaseClass), Type?> FtmTypeCache = new();
    [ThreadStatic]
    private static bool InFtmLoadFarmData;

    private static FieldInfo? TvLocationField;
    private static FieldInfo? TvTileListField;
    private static FieldInfo? TvStrictField;
    private static FieldInfo? TvInvalidTilesField;
    private static FieldInfo? TvDepletedSizesField;
    private static Func<GameLocation, Vector2, Point, string, bool>? FtmIsTileValidDel;

    public static void Init(AndroidModFixManager modFix)
    {
        // Automate and FTM hooks only execute during save load / DayStarted; defer past Title Screen.
        modFix.RegisterOnModLoadedDeferred("Automate.dll", OnAutomateLoaded);
        modFix.RegisterOnModLoadedDeferred("FarmTypeManager.dll", OnFarmTypeManagerLoaded);
    }

    /// <summary>Called from <see cref="ContentPack.WriteJsonFile{TModel}"/> to suppress FTM's redundant content.json re-writes.</summary>
    internal static bool ShouldSkipContentPackWrite(string normalizedPath)
    {
        return InFtmLoadFarmData && string.Equals(normalizedPath, "content.json", StringComparison.OrdinalIgnoreCase);
    }

    // =========================================================================
    // L3: Automate (empty-skip + staggered ReloadQueuedLocations)
    // =========================================================================
    private static void OnAutomateLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? machineMgr = asm.GetType("Pathoschild.Stardew.Automate.Framework.MachineManager");
            if (machineMgr == null)
                return;

            const BindingFlags BF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            AutoReloadQueueField = machineMgr.GetField("ReloadQueue", BF);
            AutoRemoveQueueField = machineMgr.GetField("RemoveQueue", BF);
            AutoMachineDataField = machineMgr.GetField("MachineData", BF);
            AutoFactoryField = machineMgr.GetField("Factory", BF);
            AutoGetLocationKeyMethod = AutoFactoryField?.FieldType.GetMethod("GetLocationKey", BF, null, new[] { typeof(GameLocation) }, null);

            MethodInfo? reloadQueued = machineMgr.GetMethod("ReloadQueuedLocations", BF);
            MethodInfo? resetMethod = machineMgr.GetMethod("Reset", BF);
            if (reloadQueued == null || AutoReloadQueueField == null || AutoRemoveQueueField == null)
                return;

            AndroidPatcher.harmony!.Patch(
                original: reloadQueued,
                prefix: new HarmonyMethod(typeof(SaveLoadModsOptimizer), nameof(Prefix_Automate_ReloadQueuedLocations))
            );
            if (resetMethod != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: resetMethod,
                    postfix: new HarmonyMethod(typeof(SaveLoadModsOptimizer), nameof(Postfix_Automate_Reset))
                );
            }

            monitor.Log("SaveLoadModsOptimizer: patched Automate.MachineManager.ReloadQueuedLocations (empty-location skip + 15/tick stagger).");
        }
        catch (Exception ex)
        {
            monitor.Log($"SaveLoadModsOptimizer (Automate) failed: {ex.Message}", LogLevel.Warn);
        }
    }

    private static void Postfix_Automate_Reset()
    {
        AutoPendingBatch.Clear();
    }

    private static bool IsPriorityLocation(GameLocation loc)
    {
        return ReferenceEquals(loc, Game1.currentLocation);
    }

    private static bool IsHeavyLocation(GameLocation loc)
    {
        return loc.Objects.Length + loc.terrainFeatures.Length >= AutoHeavyLocationThreshold;
    }

    private static bool HasAnyAutomateCandidates(GameLocation loc, IDictionary? machineData, object? factory)
    {
        if (loc.Objects.Length > 0 || loc.buildings.Count > 0 || loc.terrainFeatures.Length > 0 || loc.furniture.Count > 0)
            return true;

        // If location previously had machines in MachineData, we MUST reload it so stale machines are cleared
        if (machineData != null && factory != null && AutoGetLocationKeyMethod != null)
        {
            try
            {
                object? key = AutoGetLocationKeyMethod.Invoke(factory, new object[] { loc });
                if (key != null && machineData.Contains(key))
                    return true;
            }
            catch { }
        }

        return false;
    }

    private static void Prefix_Automate_ReloadQueuedLocations(object __instance)
    {
        if (AutoReloadQueueField?.GetValue(__instance) is not ISet<GameLocation> reloadQueue)
            return;

        // If a massive full-world reload was queued (e.g. OnDayStarted queuing all 440 locations),
        // filter out empty locations and stagger the rest at 15/tick.
        if (reloadQueue.Count > AutoBatchSizePerTick + 10)
        {
            IDictionary? machineData = AutoMachineDataField?.GetValue(__instance) as IDictionary;
            object? factory = AutoFactoryField?.GetValue(__instance);

            var immediate = new List<GameLocation>(AutoBatchSizePerTick + 8);
            int nonPriorityTaken = 0;

            foreach (GameLocation loc in reloadQueue)
            {
                if (loc == null)
                    continue;

                if (IsPriorityLocation(loc))
                {
                    immediate.Add(loc);
                    continue;
                }

                if (!HasAnyAutomateCandidates(loc, machineData, factory))
                    continue;

                if (nonPriorityTaken < AutoBatchSizePerTick && !IsHeavyLocation(loc))
                {
                    immediate.Add(loc);
                    nonPriorityTaken++;
                }
                else
                {
                    AutoPendingBatch.Enqueue(loc);
                }
            }

            reloadQueue.Clear();
            for (int i = 0; i < immediate.Count; i++)
                reloadQueue.Add(immediate[i]);
            return;
        }

        // Drain next staggered batch if pending (at most 1 heavy location OR AutoBatchSizePerTick light locations per tick)
        if (AutoPendingBatch.Count > 0)
        {
            int added = 0;
            bool tookHeavy = false;
            while (AutoPendingBatch.Count > 0 && added < AutoBatchSizePerTick)
            {
                GameLocation next = AutoPendingBatch.Peek();
                if (next == null)
                {
                    AutoPendingBatch.Dequeue();
                    continue;
                }
                bool heavy = IsHeavyLocation(next);
                if (heavy && (added > 0 || tookHeavy))
                    break;
                AutoPendingBatch.Dequeue();
                reloadQueue.Add(next);
                added++;
                if (heavy)
                {
                    tookHeavy = true;
                    break;
                }
            }
        }
    }

    // =========================================================================
    // L4: FarmTypeManager (negative type cache + skip content.json writes + O(1) TileValidator)
    // =========================================================================
    private static void OnFarmTypeManagerLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? modEntry = asm.GetType("FarmTypeManager.ModEntry");
            if (modEntry == null)
                return;

            Type? utilityType = modEntry.GetNestedType("Utility", BindingFlags.Public | BindingFlags.NonPublic);
            Type? tileValidatorType = modEntry.GetNestedType("TileValidator", BindingFlags.Public | BindingFlags.NonPublic);

            int patched = 0;

            // 1. Negative-cache Utility.GetTypeFromName
            if (utilityType != null)
            {
                MethodInfo? getTypeFromName = utilityType.GetMethod(
                    "GetTypeFromName",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(string), typeof(Type) },
                    null
                );
                if (getTypeFromName != null)
                {
                    AndroidPatcher.harmony!.Patch(
                        original: getTypeFromName,
                        prefix: new HarmonyMethod(typeof(SaveLoadModsOptimizer), nameof(Prefix_Ftm_GetTypeFromName)),
                        postfix: new HarmonyMethod(typeof(SaveLoadModsOptimizer), nameof(Postfix_Ftm_GetTypeFromName))
                    );
                    patched++;
                }

                // 2. Suppress redundant content.json flash writes during Utility.LoadFarmData
                MethodInfo? loadFarmData = utilityType.GetMethod(
                    "LoadFarmData",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    Type.EmptyTypes,
                    null
                );
                if (loadFarmData != null)
                {
                    AndroidPatcher.harmony!.Patch(
                        original: loadFarmData,
                        prefix: new HarmonyMethod(typeof(SaveLoadModsOptimizer), nameof(Prefix_Ftm_LoadFarmData)),
                        finalizer: new HarmonyMethod(typeof(SaveLoadModsOptimizer), nameof(Finalizer_Ftm_LoadFarmData))
                    );
                    patched++;
                }

                MethodInfo? isTileValid = utilityType.GetMethod(
                    "IsTileValid",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(GameLocation), typeof(Vector2), typeof(Point), typeof(string) },
                    null
                );
                if (isTileValid != null)
                    FtmIsTileValidDel = (Func<GameLocation, Vector2, Point, string, bool>)Delegate.CreateDelegate(
                        typeof(Func<GameLocation, Vector2, Point, string, bool>),
                        isTileValid
                    );
            }

            // 3. O(1) swap-with-last TileValidator.GetTile
            if (tileValidatorType != null && FtmIsTileValidDel != null)
            {
                const BindingFlags IF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                TvLocationField = tileValidatorType.GetField("Location", IF);
                TvTileListField = tileValidatorType.GetField("TileList", IF);
                TvStrictField = tileValidatorType.GetField("StrictTileChecking", IF);
                TvInvalidTilesField = tileValidatorType.GetField("InvalidTiles", IF);
                TvDepletedSizesField = tileValidatorType.GetField("DepletedSizes", IF);

                MethodInfo? getTile = tileValidatorType.GetMethod("GetTile", IF, null, new[] { typeof(Point) }, null);
                if (getTile != null && TvLocationField != null && TvTileListField != null
                    && TvStrictField != null && TvInvalidTilesField != null && TvDepletedSizesField != null)
                {
                    AndroidPatcher.harmony!.Patch(
                        original: getTile,
                        prefix: new HarmonyMethod(typeof(SaveLoadModsOptimizer), nameof(Prefix_Ftm_TileValidator_GetTile))
                    );
                    patched++;
                }
            }

            // 4. Defer eager monster/sprite PNG decodes & GPU uploads during FTM DayStarted
            // (monsters spawn on distant maps like Crimson Badlands / Highlands while player is in FarmHouse)
            MethodInfo? ftmDayStarted = modEntry.GetMethod(
                "DayStarted",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            );
            if (ftmDayStarted != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: ftmDayStarted,
                    prefix: new HarmonyMethod(typeof(SaveLoadModsOptimizer), nameof(Prefix_Ftm_DayStarted)),
                    finalizer: new HarmonyMethod(typeof(SaveLoadModsOptimizer), nameof(Finalizer_Ftm_DayStarted))
                );
                patched++;
            }

            monitor.Log($"SaveLoadModsOptimizer: patched FarmTypeManager ({patched}/4 fixes: negative GetTypeFromName cache, skip LoadFarmData content.json writes, O(1) TileValidator, lazy DayStarted sprites).");
        }
        catch (Exception ex)
        {
            monitor.Log($"SaveLoadModsOptimizer (FarmTypeManager) failed: {ex.Message}", LogLevel.Warn);
        }
    }

    private static bool Prefix_Ftm_GetTypeFromName(string typeName, Type? baseClass, ref Type? __result)
    {
        if (string.IsNullOrEmpty(typeName))
        {
            __result = null;
            return false;
        }

        if (FtmTypeCache.TryGetValue((typeName, baseClass), out Type? cached))
        {
            __result = cached;
            return false;
        }

        return true;
    }

    private static void Postfix_Ftm_GetTypeFromName(string typeName, Type? baseClass, Type? __result)
    {
        if (!string.IsNullOrEmpty(typeName))
            FtmTypeCache.TryAdd((typeName, baseClass), __result);
    }

    private static void Prefix_Ftm_DayStarted()
    {
        LazyTilesheetOptimizer.EnterDefer();
    }

    private static void Finalizer_Ftm_DayStarted()
    {
        LazyTilesheetOptimizer.ExitDefer();
    }

    private static void Prefix_Ftm_LoadFarmData()
    {
        InFtmLoadFarmData = true;
    }

    private static void Finalizer_Ftm_LoadFarmData()
    {
        InFtmLoadFarmData = false;
    }

    private static bool Prefix_Ftm_TileValidator_GetTile(object __instance, Point size, ref Vector2? __result)
    {
        var depletedSizes = (HashSet<Point>)TvDepletedSizesField!.GetValue(__instance)!;
        if (depletedSizes.Contains(size))
        {
            __result = null;
            return false;
        }

        var location = (GameLocation)TvLocationField!.GetValue(__instance)!;
        var tileList = (List<Vector2>)TvTileListField!.GetValue(__instance)!;
        var strict = (string)TvStrictField!.GetValue(__instance)!;
        var invalidTiles = (HashSet<Vector2>)TvInvalidTilesField!.GetValue(__instance)!;
        var unitPoint = new Point(1, 1);

        int i = 0;
        while (i < tileList.Count)
        {
            Vector2 origin = tileList[i];

            // Fast O(1) check for 1x1 (most forage/ore/monster spawns!)
            if (size.X == 1 && size.Y == 1)
            {
                if (invalidTiles.Contains(origin) || !FtmIsTileValidDel!(location, origin, unitPoint, strict))
                {
                    invalidTiles.Add(origin);
                    // O(1) swap-with-last removal (list is already randomly shuffled)
                    int last = tileList.Count - 1;
                    tileList[i] = tileList[last];
                    tileList.RemoveAt(last);
                    continue;
                }

                int lastValid = tileList.Count - 1;
                tileList[i] = tileList[lastValid];
                tileList.RemoveAt(lastValid);
                __result = origin;
                return false;
            }

            // Multi-tile footprint (e.g. 2x2 boulders/stumps/giant crops)
            bool valid = true;
            bool originInvalid = false;
            for (int dx = 0; dx < size.X && valid; dx++)
            {
                for (int dy = 0; dy < size.Y; dy++)
                {
                    var probe = new Vector2(origin.X + dx, origin.Y + dy);
                    if (invalidTiles.Contains(probe) || !FtmIsTileValidDel!(location, probe, unitPoint, strict))
                    {
                        invalidTiles.Add(probe);
                        if (dx == 0 && dy == 0)
                            originInvalid = true;
                        valid = false;
                        break;
                    }
                }
            }

            if (valid)
            {
                int lastValid = tileList.Count - 1;
                tileList[i] = tileList[lastValid];
                tileList.RemoveAt(lastValid);
                __result = origin;
                return false;
            }

            if (originInvalid)
            {
                // Swap-remove origin in O(1); other invalid sub-tiles are already in invalidTiles and will be O(1) skipped when reached
                int last = tileList.Count - 1;
                tileList[i] = tileList[last];
                tileList.RemoveAt(last);
            }
            else
            {
                i++;
            }
        }

        depletedSizes.Add(size);
        __result = null;
        return false;
    }
}
#endif
