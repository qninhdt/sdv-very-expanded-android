#if SMAPI_FOR_ANDROID
using System;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Cuts artificial UI delays on the Title -> Load -> Save slot flow without bypassing validation or safety dialogs:
/// 1. Scales <see cref="TitleMenu"/> horizontal button slide to a fixed ~150 ms duration regardless of viewport width
///    (vanilla slides 1 px/ms, taking ~2.0-2.8 s on 1920-2712 px Android viewports before creating <see cref="LoadGameMenu"/>).
/// 2. Caps <see cref="LoadGameMenu.SaveFileSlot.ActivateDelay"/> to 100 ms on the single-player <see cref="LoadGameMenu"/>
///    (vanilla waits 2,150 ms / ~2.25 s at 60 Hz after tapping a save slot before checking backup or calling <c>Activate()</c>).
/// Double-tap protection, scroll guards, delete confirmation, version comparison, backup restore dialogs, and QuickSave remain intact.
/// </summary>
[HarmonyPatch]
internal static class FastMenuTransitionOptimizer
{
    private const int TargetSlideDurationMs = 150;
    private const int MaxSlotActivateDelayMs = 100;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(TitleMenu), nameof(TitleMenu.update), new[] { typeof(GameTime) })]
    private static void Prefix_TitleMenu_Update(TitleMenu __instance, GameTime time, out int __state)
    {
        __state = 0;

        if (!__instance.titleInPosition || !__instance.isTransitioningButtons || __instance.buttonsDX == 0 || __instance.width <= 0)
            return;

        int direction = Math.Sign(__instance.buttonsDX);
        int speed = Math.Max(1, (__instance.width + TargetSlideDurationMs - 1) / TargetSlideDurationMs);
        __state = direction;

        if (direction > 0)
        {
            // TitleMenu.update clamps globalXOffset and moveFeatures(dx, 0) to width when buttonsDX > 0.
            __instance.buttonsDX = speed;
        }
        else
        {
            // Prevent moveFeatures from overshooting 0 when sliding back to the title screen.
            int dtMs = Math.Max(1, (int)time.ElapsedGameTime.TotalMilliseconds);
            int maxNoOvershoot = __instance.globalXOffset > 0
                ? Math.Max(1, __instance.globalXOffset / dtMs)
                : 1;
            __instance.buttonsDX = -Math.Min(speed, maxNoOvershoot);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TitleMenu), nameof(TitleMenu.update), new[] { typeof(GameTime) })]
    private static void Postfix_TitleMenu_Update(TitleMenu __instance, int __state)
    {
        if (__state != 0 && __instance.isTransitioningButtons && __instance.buttonsDX != 0)
            __instance.buttonsDX = __state;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(LoadGameMenu.SaveFileSlot), MethodType.Constructor, new[] { typeof(LoadGameMenu), typeof(Farmer), typeof(int?) })]
    private static void Postfix_SaveFileSlot_Ctor(LoadGameMenu.SaveFileSlot __instance, LoadGameMenu menu)
    {
        if (menu?.GetType() == typeof(LoadGameMenu) && __instance.ActivateDelay > MaxSlotActivateDelayMs)
            __instance.ActivateDelay = MaxSlotActivateDelayMs;
    }
}
#endif
