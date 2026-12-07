using System;
using System.Collections.Generic;
using HarmonyLib;
using StardewValley;
using xTile;
using xTile.Display;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Defers eager GPU tilesheet texture loading during <see cref="Game1.loadForNewGame"/> and
/// <see cref="SaveGame.loadDataToLocations"/>. Map structures and tile properties are still loaded
/// normally, while GPU tilesheet textures are loaded lazily by <see cref="XnaDisplayDevice.DrawTile"/>
/// and <see cref="Game1.warpFarmer"/> (and for the starting location right after loading completes).
/// This eliminates hundreds of unused map tilesheet decodes/uploads during save load and cuts VRAM use.
/// </summary>
[HarmonyPatch]
internal static class LazyTilesheetOptimizer
{
    [ThreadStatic]
    private static int DeferDepth;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Game1), nameof(Game1.loadForNewGame), new[] { typeof(bool) })]
    private static void Prefix_LoadForNewGame()
    {
        DeferDepth++;
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(Game1), nameof(Game1.loadForNewGame), new[] { typeof(bool) })]
    private static void Finalizer_LoadForNewGame()
    {
        if (DeferDepth > 0)
            DeferDepth--;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(SaveGame), nameof(SaveGame.loadDataToLocations), new[] { typeof(List<GameLocation>) })]
    private static void Prefix_LoadDataToLocations()
    {
        DeferDepth++;
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(SaveGame), nameof(SaveGame.loadDataToLocations), new[] { typeof(List<GameLocation>) })]
    private static void Finalizer_LoadDataToLocations()
    {
        if (DeferDepth > 0)
            DeferDepth--;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Map), nameof(Map.LoadTileSheets), new[] { typeof(IDisplayDevice) })]
    private static bool Prefix_MapLoadTileSheets()
    {
        return DeferDepth <= 0;
    }
}
