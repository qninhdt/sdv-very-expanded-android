using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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

    [ThreadStatic]
    private static HashSet<string>? LoadedSaveLocationNames;

    private static readonly ConditionalWeakTable<AnimatedSprite, StrongBox<int>> PendingDirections = new();

    /// <summary>Enter a deferred texture-loading scope on the current thread (e.g. during Load_ReadSave or FTM DayStarted).</summary>
    internal static void EnterDefer()
    {
        DeferDepth++;
    }

    /// <summary>Exit a deferred texture-loading scope on the current thread.</summary>
    internal static void ExitDefer()
    {
        if (DeferDepth > 0)
            DeferDepth--;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Game1), nameof(Game1.loadForNewGame), new[] { typeof(bool) })]
    private static void Prefix_LoadForNewGame(bool loadedGame)
    {
        DeferDepth++;
        if (loadedGame && SaveGame.loaded?.locations is { Count: > 0 } savedLocs)
        {
            var names = new HashSet<string>(savedLocs.Count, StringComparer.Ordinal);
            for (int i = 0; i < savedLocs.Count; i++)
            {
                string? name = savedLocs[i]?.NameOrUniqueName;
                if (!string.IsNullOrEmpty(name))
                    names.Add(name);
            }
            LoadedSaveLocationNames = names;
        }
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(Game1), nameof(Game1.loadForNewGame), new[] { typeof(bool) })]
    private static void Finalizer_LoadForNewGame()
    {
        LoadedSaveLocationNames = null;
        if (DeferDepth > 0)
            DeferDepth--;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Game1), nameof(Game1.setGraphicsForSeason), new[] { typeof(bool) })]
    private static void Prefix_SetGraphicsForSeason(bool onLoad)
    {
        if (onLoad)
            DeferDepth++;
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(Game1), nameof(Game1.setGraphicsForSeason), new[] { typeof(bool) })]
    private static void Finalizer_SetGraphicsForSeason(bool onLoad)
    {
        if (onLoad && DeferDepth > 0)
            DeferDepth--;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Game1), nameof(Game1.AddNPCs))]
    private static void Prefix_AddNPCs(out bool __state)
    {
        __state = SaveGame.loaded != null;
        if (__state)
            DeferDepth++;
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(Game1), nameof(Game1.AddNPCs))]
    private static void Finalizer_AddNPCs(bool __state)
    {
        if (__state && DeferDepth > 0)
            DeferDepth--;
    }

    /// <summary>
    /// Skip throwaway Paths-layer tree/bush/debris spawning during <see cref="Game1.loadForNewGame(bool)"/> for
    /// locations that exist in <see cref="SaveGame.loaded"/> (whose <c>netObjects</c>, <c>terrainFeatures</c>,
    /// <c>largeTerrainFeatures</c>, and <c>resourceClumps</c> are immediately replaced in <see cref="SaveGame.loadDataToLocations"/>).
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameLocation), nameof(GameLocation.loadPathsLayerObjectsInArea), new[] { typeof(int), typeof(int), typeof(int), typeof(int) })]
    private static bool Prefix_LoadPathsLayerObjectsInArea(GameLocation __instance)
    {
        var saved = LoadedSaveLocationNames;
        if (saved != null && !string.IsNullOrEmpty(__instance.NameOrUniqueName) && saved.Contains(__instance.NameOrUniqueName))
            return false;
        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameLocation), nameof(GameLocation.spawnObjects))]
    private static bool Prefix_SpawnObjects(GameLocation __instance)
    {
        var saved = LoadedSaveLocationNames;
        if (saved != null && !string.IsNullOrEmpty(__instance.NameOrUniqueName) && saved.Contains(__instance.NameOrUniqueName))
            return false;
        return true;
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

    /// <summary>
    /// Fix bypass: <see cref="GameLocation.updateSeasonalTileSheets"/> calls <c>Game1.mapDisplayDevice.LoadTileSheet(ts)</c>
    /// directly per tilesheet, bypassing <see cref="Map.LoadTileSheets"/> and causing 66+ eager PNG decodes &amp; main-thread GL
    /// uploads during <c>Load_LoadForNewGame</c> (and a second full reload during <c>setGraphicsForSeason(onLoad: true)</c>!).
    /// When deferred, update <c>tileSheet.ImageSource</c> using fast <c>DoesAssetExist</c> so textures load lazily on first draw.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameLocation), nameof(GameLocation.updateSeasonalTileSheets), new[] { typeof(Map) })]
    private static bool Prefix_UpdateSeasonalTileSheets(GameLocation __instance, Map? map)
    {
        if (DeferDepth <= 0)
            return true;

        map ??= __instance.Map;
        if (map == null)
            return false;

        if (__instance.IsOutdoors && !string.Equals(__instance.Name, "Desert", StringComparison.Ordinal))
        {
            map.DisposeTileSheets(Game1.mapDisplayDevice);
            string seasonKey = __instance.GetSeasonKey();
            var sheets = map.TileSheets;
            for (int i = 0; i < sheets.Count; i++)
            {
                xTile.Tiles.TileSheet tileSheet = sheets[i];
                string original = tileSheet.ImageSource;
                if (string.IsNullOrEmpty(original))
                    continue;
                string seasonal = GameLocation.GetSeasonalTilesheetName(original, seasonKey);
                if (!string.Equals(seasonal, original, StringComparison.Ordinal)
                    && Game1.content.DoesAssetExist<Microsoft.Xna.Framework.Graphics.Texture2D>(seasonal))
                {
                    tileSheet.ImageSource = seasonal;
                }
            }
        }
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameLocation), nameof(GameLocation.resetForPlayerEntry))]
    private static void Prefix_ResetForPlayerEntry(GameLocation __instance)
    {
#if SMAPI_FOR_ANDROID
        StardewModdingAPI.Metadata.CoreAssetPropagator.TryFlushDeferredMapReload(__instance);
#endif
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Map), nameof(Map.LoadTileSheets), new[] { typeof(IDisplayDevice) })]
    private static bool Prefix_MapLoadTileSheets()
    {
        return DeferDepth <= 0;
    }

    /// <summary>
    /// Defer eager villager portrait PNG decode &amp; GPU upload during <see cref="SaveGame.loadDataToLocations"/>.
    /// <see cref="NPC.Portrait"/> getter already calls <see cref="NPC.ChooseAppearance"/> lazily when <c>portrait == null</c>,
    /// so portraits load transparently the first time an NPC's dialogue or social portrait is displayed.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(NPC), nameof(NPC.TryLoadPortraits), new[] { typeof(string), typeof(string), typeof(LocalizedContentManager) }, new[] { ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal })]
    private static bool Prefix_TryLoadPortraits(NPC __instance, out string? error, ref bool __result)
    {
        error = null;
        if (DeferDepth > 0 && __instance.IsVillager)
        {
            __instance.Portrait = null;
            __result = true;
            return false;
        }
        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(AnimatedSprite), nameof(AnimatedSprite.LoadTexture), new[] { typeof(string), typeof(bool) })]
    private static bool Prefix_AnimatedSprite_LoadTexture(AnimatedSprite __instance, string textureName, bool syncTextureName)
    {
        if (DeferDepth <= 0)
            return true;

        if (Game1.content.DoesAssetExist<Microsoft.Xna.Framework.Graphics.Texture2D>(textureName))
        {
            if (syncTextureName)
            {
                __instance.textureName.Value = textureName;
                __instance.overrideTextureName = null;
            }
            else
            {
                __instance.overrideTextureName = textureName;
            }

            // Leave spriteTexture/loadedTexture null so AnimatedSprite.Texture getter calls loadTexture() lazily when first drawn/inspected.
            __instance.loadedTexture = null;
            __instance.spriteTexture = null;
            UpdateSourceRectDeferred(__instance);
        }
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(AnimatedSprite), nameof(AnimatedSprite.UpdateSourceRect))]
    private static bool Prefix_AnimatedSprite_UpdateSourceRect(AnimatedSprite __instance)
    {
        if (DeferDepth <= 0 || __instance.spriteTexture != null)
            return true;

        UpdateSourceRectDeferred(__instance);
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(AnimatedSprite), nameof(AnimatedSprite.faceDirection), new[] { typeof(int) })]
    private static bool Prefix_AnimatedSprite_faceDirection(AnimatedSprite __instance, int direction)
    {
        if (DeferDepth <= 0 || __instance.spriteTexture != null)
            return true;

        if (__instance.ignoreStopAnimation || __instance.CurrentAnimation != null)
            return false;

        int sw = Math.Max(1, __instance.SpriteWidth);
        int cols = 4;
        switch (direction)
        {
            case 0:
                __instance.currentFrame = cols * 2 + __instance.currentFrame % cols;
                break;
            case 1:
                __instance.currentFrame = cols + __instance.currentFrame % cols;
                break;
            case 2:
                __instance.currentFrame %= cols;
                break;
            case 3:
                __instance.currentFrame = (__instance.textureUsesFlippedRightForLeft ? cols : cols * 3) + __instance.currentFrame % cols;
                break;
        }
        PendingDirections.AddOrUpdate(__instance, new StrongBox<int>(direction));
        UpdateSourceRectDeferred(__instance);
        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(AnimatedSprite), "loadTexture")]
    private static void Postfix_AnimatedSprite_loadTexture(AnimatedSprite __instance)
    {
        if (__instance.spriteTexture != null && PendingDirections.TryGetValue(__instance, out StrongBox<int>? dirBox))
        {
            PendingDirections.Remove(__instance);
            if (!__instance.ignoreStopAnimation && __instance.CurrentAnimation == null)
                __instance.faceDirection(dirBox.Value);
        }
    }

    private static void UpdateSourceRectDeferred(AnimatedSprite sprite)
    {
        if (sprite.ignoreSourceRectUpdates)
            return;

        int sw = sprite.SpriteWidth;
        int sh = sprite.SpriteHeight;
        int fallbackTexWidth = sw >= 16 ? sw * 4 : 96;
        sprite.SourceRect = AnimatedSprite.GetSourceRect(fallbackTexWidth, sw, sh, sprite.currentFrame);
    }
}
