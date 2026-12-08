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
