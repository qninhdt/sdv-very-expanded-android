#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.Mobile;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Wave 1 Engine Logic Optimizers:
/// 1. E5: Replaces <see cref="Game1.UpdateLocations"/>'s <c>Utility.ForEachLocation</c> closure walk with a
///    zero-allocation loop that safely skips idle background <c>typeof(GameLocation)</c> instances (~328/440 maps)
///    and pools <c>FarmAnimal</c> iteration in <see cref="GameLocation.updateEvenIfFarmerIsntHere"/>.
/// 2. E6: Caps <see cref="GameRunner.instance"/>'s <see cref="Game.MaxElapsedTime"/> to 33.33ms (max 2 catch-up
///    updates/frame, 100% exact 60 Hz clock down to 30 FPS; temporarily 16.67ms while actively pinch-zooming)
///    to break MonoGame's 30x catch-up death spiral.
/// </summary>
internal static class UpdateLocationsOptimizer
{
    private static readonly TimeSpan NormalMaxElapsed = TimeSpan.FromTicks(333335L); // 33.3335ms = max 2 updates/frame
    private static readonly TimeSpan PinchMaxElapsed = TimeSpan.FromTicks(166668L);  // 16.6668ms = max 1 update/frame while pinching

    private static readonly List<FarmAnimal> PooledAnimals = new(32);

    private static Action<Game1, GameLocation, GameTime>? UpdateLocationDelegate;
    private static Action<GameLocation, GameTime>? PollAndUpdateCharactersDelegate;
    private static bool MaxElapsedConfigured;
    private static bool LastPinchingState;

    public static void Apply(Harmony harmony)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            MethodInfo? updateLocations = AccessTools.Method(typeof(Game1), "UpdateLocations", new[] { typeof(GameTime) });
            MethodInfo? updateLocation = AccessTools.Method(typeof(Game1), "_UpdateLocation", new[] { typeof(GameLocation), typeof(GameTime) });

            if (updateLocations != null && updateLocation != null)
            {
                UpdateLocationDelegate = (Action<Game1, GameLocation, GameTime>)Delegate.CreateDelegate(
                    typeof(Action<Game1, GameLocation, GameTime>),
                    updateLocation
                );

                harmony.Patch(
                    original: updateLocations,
                    prefix: new HarmonyMethod(typeof(UpdateLocationsOptimizer), nameof(Prefix_UpdateLocations))
                );
                monitor.Log("UpdateLocationsOptimizer: patched Game1.UpdateLocations (zero-alloc loop + exact-type idle-location skip + MaxElapsedTime cap).");
            }

            // Build zero-alloc compiled helper to poll private NetEvents + call protected updateCharacters(time)
            PollAndUpdateCharactersDelegate = BuildPollAndUpdateCharacters();
            MethodInfo? updateEvenIf = AccessTools.Method(typeof(GameLocation), nameof(GameLocation.updateEvenIfFarmerIsntHere), new[] { typeof(GameTime), typeof(bool) });
            if (updateEvenIf != null && PollAndUpdateCharactersDelegate != null)
            {
                harmony.Patch(
                    original: updateEvenIf,
                    prefix: new HarmonyMethod(typeof(UpdateLocationsOptimizer), nameof(Prefix_UpdateEvenIfFarmerIsntHere))
                );
                monitor.Log("UpdateLocationsOptimizer: patched GameLocation.updateEvenIfFarmerIsntHere (pooled animal list).");
            }
        }
        catch (Exception ex)
        {
            monitor.Log($"UpdateLocationsOptimizer failed: {ex}", LogLevel.Warn);
        }
    }

    private static Action<GameLocation, GameTime>? BuildPollAndUpdateCharacters()
    {
        FieldInfo? ev1 = typeof(GameLocation).GetField("removeTemporarySpritesWithIDEvent", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? ev2 = typeof(GameLocation).GetField("rumbleAndFadeEvent", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? ev3 = typeof(GameLocation).GetField("damagePlayersEvent", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo? poll1 = ev1?.FieldType.GetMethod("Poll", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo? poll2 = ev2?.FieldType.GetMethod("Poll", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo? poll3 = ev3?.FieldType.GetMethod("Poll", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo? updateChars = typeof(GameLocation).GetMethod("updateCharacters", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { typeof(GameTime) }, null);

        if (ev1 == null || ev2 == null || ev3 == null || poll1 == null || poll2 == null || poll3 == null || updateChars == null)
            return null;

        var dm = new DynamicMethod(
            "SMAPI_GameLocation_PollAndUpdateChars",
            typeof(void),
            new[] { typeof(GameLocation), typeof(GameTime) },
            typeof(GameLocation),
            skipVisibility: true
        );
        ILGenerator il = dm.GetILGenerator();

        // loc.removeTemporarySpritesWithIDEvent.Poll();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, ev1);
        il.Emit(OpCodes.Callvirt, poll1);

        // loc.rumbleAndFadeEvent.Poll();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, ev2);
        il.Emit(OpCodes.Callvirt, poll2);

        // loc.damagePlayersEvent.Poll();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, ev3);
        il.Emit(OpCodes.Callvirt, poll3);

        // loc.updateCharacters(time);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Callvirt, updateChars);

        il.Emit(OpCodes.Ret);
        return dm.CreateDelegate<Action<GameLocation, GameTime>>();
    }

    /// <summary>Ensure GameRunner.instance.MaxElapsedTime is capped cleanly (called once per UpdateLocations tick).</summary>
    private static void EnforceMaxElapsedTime()
    {
        GameRunner? runner = GameRunner.instance;
        if (runner == null)
            return;

        bool pinching = PinchZoom.Instance?.Pinching ?? false;
        if (!MaxElapsedConfigured || pinching != LastPinchingState)
        {
            runner.MaxElapsedTime = pinching ? PinchMaxElapsed : NormalMaxElapsed;
            MaxElapsedConfigured = true;
            LastPinchingState = pinching;
        }
    }

    private static bool Prefix_UpdateLocations(Game1 __instance, GameTime time)
    {
        EnforceMaxElapsedTime();

        // Multiplayer or client mode: fall back to vanilla behavior
        if (Game1.IsClient || Context.IsMultiplayer)
            return true;

        var updateLocation = UpdateLocationDelegate;
        if (updateLocation == null)
            return true;

        GameLocation? current = Game1.currentLocation;
        Game1.loopingLocationCues.Update(current);

        int tick = Game1.ticks;

        IList<GameLocation> locations = Game1.locations;
        int count = locations.Count;
        for (int i = 0; i < count; i++)
        {
            GameLocation loc = locations[i];
            if (loc == null)
                continue;

            // Spread the 64-tick background NetEvent flush across the world to avoid one heavy tick.
            bool forcePeriodicFlush = ((tick + i) & 63) == 0;
            UpdateLocationOrSkip(__instance, updateLocation, loc, current, time, forcePeriodicFlush);

            // Walk instanced building interiors ONLY when the location actually has buildings
            if (loc.buildings.Count > 0)
            {
                var buildings = loc.buildings;
                int bCount = buildings.Count;
                for (int b = 0; b < bCount; b++)
                {
                    Building? building = buildings[b];
                    GameLocation? indoors = building?.indoors.Value;
                    if (indoors != null)
                    {
                        UpdateLocationOrSkip(__instance, updateLocation, indoors, current, time, forcePeriodicFlush);
                        if (indoors.buildings.Count > 0)
                            UpdateNestedBuildingInteriors(__instance, updateLocation, indoors, current, time, forcePeriodicFlush);
                    }
                }
            }
        }

        if (current != null && current.IsTemporary)
            updateLocation(__instance, current, time);

        MineShaft.UpdateMines(time);
        VolcanoDungeon.UpdateLevels(time);

        // Returning false skips vanilla body while Harmony still runs Postfixes (e.g. SpaceCore.Dungeons.DungeonImpl)!
        return false;
    }

    private static void UpdateNestedBuildingInteriors(
        Game1 game,
        Action<Game1, GameLocation, GameTime> updateLocation,
        GameLocation parent,
        GameLocation? current,
        GameTime time,
        bool forcePeriodicFlush)
    {
        var buildings = parent.buildings;
        int bCount = buildings.Count;
        for (int b = 0; b < bCount; b++)
        {
            GameLocation? indoors = buildings[b]?.indoors.Value;
            if (indoors != null)
            {
                UpdateLocationOrSkip(game, updateLocation, indoors, current, time, forcePeriodicFlush);
                if (indoors.buildings.Count > 0)
                    UpdateNestedBuildingInteriors(game, updateLocation, indoors, current, time, forcePeriodicFlush);
            }
        }
    }

    private static void UpdateLocationOrSkip(
        Game1 game,
        Action<Game1, GameLocation, GameTime> updateLocation,
        GameLocation loc,
        GameLocation? current,
        GameTime time,
        bool forcePeriodicFlush)
    {
        // Fast-skip ONLY exact base GameLocation instances that are completely idle & uninhabited.
        // All 14 vanilla subclasses (Farm, FarmHouse, Beach, Woods, MineShaft, etc.) and ALL mod subclasses ALWAYS run full _UpdateLocation!
        if (!forcePeriodicFlush
            && !ReferenceEquals(loc, current)
            && loc.GetType() == typeof(GameLocation)
            && loc.farmers.Count == 0
            && !loc.wasInhabited
            && !loc.wasUpdated
            && loc.characters.Count == 0
            && loc.temporarySprites.Count == 0
            && loc.buildings.Count == 0
            && loc.animals.Length == 0)
        {
            return;
        }

        updateLocation(game, loc, time);
    }

    /// <summary>
    /// Exact zero-allocation fast-path for base <see cref="GameLocation.updateEvenIfFarmerIsntHere"/> when animals are present
    /// on a non-current location (eliminates <c>animals.Values.ToArray()</c> every tick).
    /// </summary>
    private static bool Prefix_UpdateEvenIfFarmerIsntHere(GameLocation __instance, GameTime time, bool ignoreWasUpdatedFlush)
    {
        if (__instance.GetType() != typeof(GameLocation) || __instance.animals.Length == 0 || ReferenceEquals(Game1.currentLocation, __instance))
            return true;

        __instance.netAudio.Update();
        if (!ignoreWasUpdatedFlush)
            __instance.wasUpdated = false;

        PollAndUpdateCharactersDelegate!(__instance, time);

        var tempSprites = __instance.temporarySprites;
        for (int i = tempSprites.Count - 1; i >= 0; i--)
        {
            TemporaryAnimatedSprite? sprite = i < tempSprites.Count ? tempSprites[i] : null;
            if (i < tempSprites.Count && sprite != null && sprite.update(time) && i < tempSprites.Count)
                tempSprites.RemoveAt(i);
        }

        var buildings = __instance.buildings;
        for (int i = 0; i < buildings.Count; i++)
            buildings[i].updateWhenFarmNotCurrentLocation(time);

        if (__instance.animals.Length > 0)
        {
            Building? parentBuilding = __instance.ParentBuilding;
            List<FarmAnimal> animals = PooledAnimals;
            animals.Clear();
            foreach (FarmAnimal animal in __instance.animals.Values)
                animals.Add(animal);

            for (int i = 0; i < animals.Count; i++)
                animals[i].updateWhenNotCurrentLocation(parentBuilding, time, __instance);

            animals.Clear();
        }

        return false;
    }
}
#endif
