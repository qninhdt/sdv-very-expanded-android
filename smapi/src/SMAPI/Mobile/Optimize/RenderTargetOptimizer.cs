#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework;
using StardewValley;
using xTile.Dimensions;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaRect = Microsoft.Xna.Framework.Rectangle;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Wave 2 E1: RenderTarget &amp; UI Pipeline Optimizer (cuts RT switches from 15 -> 3/frame on sunny daytime frames!):
/// 1. Defers initial <c>Game1.Draw</c> <c>uiScreen</c> bind + clear until the first <c>PushUIMode()</c> (-2 RT switches/f).
/// 2. Zero-allocation <c>PushUIMode</c> / <c>PopUIMode</c> reading <c>GraphicsDevice._currentRenderTargetBindings</c>
///    directly (eliminates 3 <c>RenderTargetBinding[]</c> allocations per UI phase!).
/// 3. Coalesces contiguous UI phases (<c>HUD -> GlobalFade -> DialogueBox -> OverlaySprites -> Menu -> Overlays</c>)
///    so <c>uiScreen</c> stays continuously bound until <c>renderScreenBuffer</c> binds <c>null</c> (-8 RT switches/f).
/// 4. Eliminates <c>Game1.drawMouseCursor()</c>'s redundant 0-draw <c>uiScreen -> screen -> uiScreen</c> RT ping-pong
///    and 2 unnecessary <c>SpriteBatch.End()/Begin()</c> splits on Android (-2 RT switches &amp; -2 DrawBatch/f).
/// </summary>
internal static class RenderTargetOptimizer
{
    private static Func<GraphicsDevice, RenderTargetBinding[]>? GetBindingsArrayDelegate;
    private static FieldInfo? LastDrewMouseCursorField;

    private static bool UiScreenNeedsClear;
    private static bool DeferUiPop;

    public static void Apply(Harmony harmony)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            FieldInfo? bindingsField = typeof(GraphicsDevice).GetField("_currentRenderTargetBindings", BindingFlags.Instance | BindingFlags.NonPublic);
            if (bindingsField != null)
            {
                var dm = new DynamicMethod(
                    "SMAPI_GD_GetRTBindings",
                    typeof(RenderTargetBinding[]),
                    new[] { typeof(GraphicsDevice) },
                    typeof(GraphicsDevice),
                    skipVisibility: true
                );
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, bindingsField);
                il.Emit(OpCodes.Ret);
                GetBindingsArrayDelegate = dm.CreateDelegate<Func<GraphicsDevice, RenderTargetBinding[]>>();
            }

            LastDrewMouseCursorField = typeof(Game1).GetField("_lastDrewMouseCursor", BindingFlags.Instance | BindingFlags.NonPublic);

            // 1. Transpile Game1.Draw to defer initial uiScreen bind+clear until first PushUIMode()
            MethodInfo? game1Draw = AccessTools.Method(typeof(Game1), "Draw", new[] { typeof(GameTime) });
            if (game1Draw != null)
            {
                harmony.Patch(
                    original: game1Draw,
                    transpiler: new HarmonyMethod(typeof(RenderTargetOptimizer), nameof(Transpile_Game1_Draw))
                );
            }

            // 2. Replace PushUIMode & PopUIMode with zero-alloc + coalesced UI RT versions
            MethodInfo? pushUi = AccessTools.Method(typeof(Game1), nameof(Game1.PushUIMode));
            MethodInfo? popUi = AccessTools.Method(typeof(Game1), nameof(Game1.PopUIMode));
            if (pushUi != null && popUi != null && GetBindingsArrayDelegate != null)
            {
                harmony.Patch(original: pushUi, prefix: new HarmonyMethod(typeof(RenderTargetOptimizer), nameof(Prefix_PushUIMode)));
                harmony.Patch(original: popUi, prefix: new HarmonyMethod(typeof(RenderTargetOptimizer), nameof(Prefix_PopUIMode)));
            }

            // 3. Enable coalesced UI mode right after DrawWorld, flush cleanly before renderScreenBuffer
            MethodInfo? drawWorld = AccessTools.Method(typeof(Game1), "DrawWorld", new[] { typeof(GameTime), typeof(RenderTarget2D) });
            MethodInfo? renderBuf = AccessTools.Method(typeof(Game1), "renderScreenBuffer", new[] { typeof(RenderTarget2D) });
            if (drawWorld != null && renderBuf != null)
            {
                harmony.Patch(original: drawWorld, postfix: new HarmonyMethod(typeof(RenderTargetOptimizer), nameof(Postfix_DrawWorld)));
                harmony.Patch(original: renderBuf, prefix: new HarmonyMethod(typeof(RenderTargetOptimizer), nameof(Prefix_RenderScreenBuffer)));
            }

            // 4. Eliminate 0-draw uiScreen <-> screen ping-pong inside drawMouseCursor on Android
            MethodInfo? drawCursor = AccessTools.Method(typeof(Game1), nameof(Game1.drawMouseCursor));
            if (drawCursor != null)
            {
                harmony.Patch(original: drawCursor, prefix: new HarmonyMethod(typeof(RenderTargetOptimizer), nameof(Prefix_DrawMouseCursor)));
            }

            monitor.Log("RenderTargetOptimizer: enabled Wave 2 E1 (deferred uiScreen clear, zero-alloc coalesced Push/PopUIMode, zero-switch drawMouseCursor).");
        }
        catch (Exception ex)
        {
            monitor.Log($"RenderTargetOptimizer failed: {ex}", LogLevel.Warn);
        }
    }

    private static RenderTarget2D? GetCurrentBoundRt(GraphicsDevice gd)
    {
        if (gd.RenderTargetCount == 0 || GetBindingsArrayDelegate == null)
            return null;
        RenderTargetBinding[] arr = GetBindingsArrayDelegate(gd);
        return arr != null && arr.Length > 0 ? arr[0].RenderTarget as RenderTarget2D : null;
    }

    /// <summary>Called in place of the initial <c>SetRenderTarget(uiScreen); Clear(Transparent); SetRenderTarget(renderTarget2D);</c> in <c>Game1.Draw</c>.</summary>
    public static void MarkUiScreenNeedsClear()
    {
        UiScreenNeedsClear = true;
        DeferUiPop = false;
    }

    private static IEnumerable<CodeInstruction> Transpile_Game1_Draw(IEnumerable<CodeInstruction> instructions)
    {
        var list = new List<CodeInstruction>(instructions);
        MethodInfo? setRtMethod = AccessTools.Method(typeof(Game1), nameof(Game1.SetRenderTarget), new[] { typeof(RenderTarget2D) });
        MethodInfo? clearMethod = AccessTools.Method(typeof(GraphicsDevice), nameof(GraphicsDevice.Clear), new[] { typeof(XnaColor) });
        FieldInfo? uiScreenField = AccessTools.Field(typeof(Game1), nameof(Game1.uiScreen));

        if (setRtMethod == null || clearMethod == null || uiScreenField == null)
            return list;

        // Locate the pattern:
        //   ldarg.0; ldfld uiScreen; brfalse.s <after>
        //   ldarg.0; ldfld uiScreen; call SetRenderTarget
        //   ... callvirt GraphicsDevice.Clear(Color)
        //   ldloc.0; call SetRenderTarget
        int firstSetRt = -1;
        int clearIdx = -1;
        int secondSetRt = -1;

        for (int i = 0; i < list.Count - 6; i++)
        {
            if (list[i].opcode == OpCodes.Ldfld && Equals(list[i].operand, uiScreenField)
                && i + 1 < list.Count && list[i + 1].Calls(setRtMethod))
            {
                firstSetRt = i;
                for (int j = i + 2; j < Math.Min(list.Count, i + 16); j++)
                {
                    if (list[j].Calls(clearMethod))
                        clearIdx = j;
                    else if (clearIdx != -1 && list[j].Calls(setRtMethod))
                    {
                        secondSetRt = j;
                        break;
                    }
                }
                if (secondSetRt != -1)
                    break;
            }
        }

        if (firstSetRt > 0 && secondSetRt != -1)
        {
            // Preserve any branch labels on the first instruction of the block (ldarg.0 before ldfld uiScreen)
            int blockStart = firstSetRt - 1;
            var savedLabels = new List<Label>(list[blockStart].labels);
            for (int k = blockStart; k <= secondSetRt; k++)
            {
                list[k].opcode = OpCodes.Nop;
                list[k].operand = null;
            }
            list[blockStart].opcode = OpCodes.Call;
            list[blockStart].operand = AccessTools.Method(typeof(RenderTargetOptimizer), nameof(MarkUiScreenNeedsClear));
            list[blockStart].labels = savedLabels;
        }

        return list;
    }

    private static bool Prefix_PushUIMode()
    {
        if (!Game1.IsOnMainThread())
            return false;

        Game1.uiModeCount++;
        if (Game1.uiModeCount <= 0 || Game1.uiMode)
            return false;

        Game1.uiMode = true;
        Game1? game1 = Game1.game1;
        if (game1 != null && game1.isDrawing)
        {
            RenderTarget2D? uiScreen = game1.uiScreen;
            if (uiScreen != null && !uiScreen.IsDisposed)
            {
                GraphicsDevice gd = Game1.graphics.GraphicsDevice;
                RenderTarget2D? current = GetCurrentBoundRt(gd);

                if (!ReferenceEquals(current, uiScreen))
                {
                    Game1.nonUIRenderTarget = current;
                    Game1.SetRenderTarget(uiScreen);
                }

                if (UiScreenNeedsClear && !Game1.isRenderingScreenBuffer)
                {
                    UiScreenNeedsClear = false;
                    gd.Clear(XnaColor.Transparent);
                }
            }

            if (Game1.isRenderingScreenBuffer)
                Game1.SetRenderTarget(null);
        }

        xTile.Dimensions.Rectangle rect = new xTile.Dimensions.Rectangle(
            Game1.viewport.X,
            Game1.viewport.Y,
            (int)Math.Ceiling(Game1.viewport.Width * Game1.options.zoomLevel / Game1.options.uiScale),
            (int)Math.Ceiling(Game1.viewport.Height * Game1.options.zoomLevel / Game1.options.uiScale)
        );
        Game1.uiViewport = rect;
        return false;
    }

    private static bool Prefix_PopUIMode()
    {
        if (!Game1.IsOnMainThread())
            return false;

        Game1.uiModeCount--;
        if (Game1.uiModeCount > 0 || !Game1.uiMode)
            return false;

        Game1? game1 = Game1.game1;
        if (game1 != null && game1.isDrawing)
        {
            if (Game1.isRenderingScreenBuffer)
            {
                Game1.SetRenderTarget(null);
            }
            else if (!DeferUiPop)
            {
                GraphicsDevice gd = Game1.graphics.GraphicsDevice;
                RenderTarget2D? current = GetCurrentBoundRt(gd);
                if (ReferenceEquals(current, game1.uiScreen))
                {
                    if (Game1.nonUIRenderTarget != null && !Game1.nonUIRenderTarget.IsDisposed)
                        Game1.SetRenderTarget(Game1.nonUIRenderTarget);
                    else
                        Game1.SetRenderTarget(null);
                }
            }
        }

        if (!DeferUiPop)
            Game1.nonUIRenderTarget = null;
        Game1.uiMode = false;
        return false;
    }

    private static void Postfix_DrawWorld()
    {
        Game1? game1 = Game1.game1;
        DeferUiPop = game1 != null
            && game1.uiScreen != null
            && !game1.uiScreen.IsDisposed
            && Game1.farmEvent == null
            && !game1.takingMapScreenshot;
    }

    private static void Prefix_RenderScreenBuffer()
    {
        DeferUiPop = false;
        Game1.nonUIRenderTarget = null;

        // Edge case: if a frame drew zero UI passes, ensure uiScreen is cleared before compositing
        if (UiScreenNeedsClear)
        {
            UiScreenNeedsClear = false;
            RenderTarget2D? uiScreen = Game1.game1?.uiScreen;
            if (uiScreen != null && !uiScreen.IsDisposed)
            {
                GraphicsDevice gd = Game1.graphics.GraphicsDevice;
                gd.SetRenderTarget(uiScreen);
                gd.Clear(XnaColor.Transparent);
            }
        }
    }

    /// <summary>
    /// Exact copy of Android <c>Game1.drawMouseCursor()</c> WITHOUT the completely empty
    /// <c>spriteBatch.End(); PopUIMode(); SetRenderTarget(screen); spriteBatch.Begin(); ... End(); PushUIMode(); SetRenderTarget(uiScreen); Begin();</c>
    /// ping-pong (saves 2 RT switches + 2 SpriteBatch flushes every single frame!).
    /// </summary>
    private static bool Prefix_DrawMouseCursor(Game1 __instance)
    {
        if (Game1.activeClickableMenu == null && Game1.timerUntilMouseFade > 0)
        {
            Game1.timerUntilMouseFade -= Game1.currentGameTime.ElapsedGameTime.Milliseconds;
            Game1.lastMousePositionBeforeFade = Game1.getMousePosition();
        }
        if (Game1.options.gamepadControls && Game1.timerUntilMouseFade <= 0 && Game1.activeClickableMenu == null
            && (Game1.emoteMenu == null || Game1.emoteMenu.gamepadMode))
        {
            Game1.mouseCursorTransparency = 0f;
        }

        if (Game1.activeClickableMenu == null && Game1.mouseCursor > Game1.cursor_none && Game1.currentLocation != null)
        {
            if ((!(Game1.mouseCursorTransparency > 0f)
                || !Utility.canGrabSomethingFromHere(Game1.getOldMouseX() + Game1.viewport.X, Game1.getOldMouseY() + Game1.viewport.Y, Game1.player)
                || Game1.mouseCursor == Game1.cursor_gift)
                && (Game1.player.ActiveObject == null || Game1.mouseCursor == Game1.cursor_gift || Game1.eventUp
                    || Game1.currentMinigame != null || Game1.player.isRidingHorse() || !Game1.player.CanMove || !Game1.displayFarmer))
            {
                if (Game1.mouseCursor == Game1.cursor_default && Game1.isActionAtCurrentCursorTile && Game1.currentMinigame == null)
                {
                    Game1.mouseCursor = Game1.isSpeechAtCurrentCursorTile
                        ? Game1.cursor_talk
                        : (Game1.isInspectionAtCurrentCursorTile ? Game1.cursor_look : Game1.cursor_grab);
                }
                else if (Game1.mouseCursorTransparency > 0f)
                {
                    var animals = Game1.currentLocation.animals;
                    if (animals != null && animals.Length > 0)
                    {
                        Vector2 cursorPos = new Vector2(Game1.getOldMouseX() + Game1.uiViewport.X, Game1.getOldMouseY() + Game1.uiViewport.Y);
                        bool nearPlayer = Utility.withinRadiusOfPlayer((int)cursorPos.X, (int)cursorPos.Y, 1, Game1.player);
                        foreach (KeyValuePair<long, FarmAnimal> pair in animals.Pairs)
                        {
                            XnaRect petBox = pair.Value.GetCursorPetBoundingBox();
                            if (!pair.Value.wasPet.Value && petBox.Contains((int)cursorPos.X, (int)cursorPos.Y))
                            {
                                Game1.mouseCursor = Game1.cursor_grab;
                                if (!nearPlayer)
                                    Game1.mouseCursorTransparency = 0.5f;
                                break;
                            }
                        }
                    }
                }
            }

            if (Game1.currentMinigame != null)
                Game1.mouseCursor = Game1.cursor_default;

            bool visible = Game1.mouseCursorTransparency > 0f;
            Game1.wasMouseVisibleThisFrame = visible;
            LastDrewMouseCursorField?.SetValue(__instance, visible);
        }

        Game1.mouseCursor = Game1.cursor_default;
        if (!Game1.isActionAtCurrentCursorTile && Game1.activeClickableMenu == null)
            Game1.mouseCursorTransparency = 1f;

        return false;
    }
}
#endif
