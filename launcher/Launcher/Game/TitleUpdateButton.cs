using HarmonyLib;
using Launcher.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;
using System;

namespace Launcher.Game;

[HarmonyPatch(typeof(TitleMenu))]
internal static class TitleUpdateButton
{
    const int FrameWidth = 81;
    const int FrameHeight = 75;
    const int ButtonLeft = 36;
    // Aligned directly above Generic Mod Config Menu's Settings button (X=36, Y=height-100, 81x75)
    // with the same 24px (8*3) vertical gap used between Language and About buttons on the right.
    const int ButtonBottomOffset = 199;
    const float PopInDuration = 0.26f;
    const float PressFlashDuration = 0.16f;

    static WeakReference<TitleMenu>? checkedMenu;
    static Texture2D? buttonTexture;
    static bool wasVisible;
    static float popElapsed;
    static float hoverScale = 1f;
    static float pressFlashTimer;
    static bool isHovered;
    static double lastDrawSeconds = -1;

    static readonly Rectangle NormalSource = new(0, 0, FrameWidth, FrameHeight);
    static readonly Rectangle HoverSource = new(FrameWidth, 0, FrameWidth, FrameHeight);
    static readonly Rectangle ExclamationSource = new(395, 497, 3, 8);

    static bool IsVisible(TitleMenu menu, bool titleInPosition) => titleInPosition
        && menu.logoFadeTimer <= 0
        && menu.fadeFromWhiteTimer <= 0
        && !menu.isTransitioningButtons
        && !menu.transitioningCharacterCreationMenu
        && TitleMenu.subMenu is null;

    static Rectangle Bounds(TitleMenu menu)
        => new(ButtonLeft, menu.height - ButtonBottomOffset, FrameWidth, FrameHeight);

    static Texture2D? EnsureTexture()
    {
        if (buttonTexture is { IsDisposed: false })
            return buttonTexture;

        var gd = Game1.graphics?.GraphicsDevice;
        var activity = SMAPIActivity.Instance;
        if (gd is null || activity is null)
            return null;

        try
        {
            using var stream = activity.Resources?.OpenRawResource(Resource.Drawable.title_update_button);
            if (stream is null)
                return null;
            buttonTexture = Texture2D.FromStream(gd, stream);
            return buttonTexture;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SVVE] Failed to load title_update_button texture: {ex.Message}");
            return null;
        }
    }

    static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(TitleMenu.performHoverAction))]
    static void PerformHoverAction(TitleMenu __instance, int x, int y, bool ___titleInPosition)
    {
        isHovered = IsVisible(__instance, ___titleInPosition) && Bounds(__instance).Contains(x, y);
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(TitleMenu.draw))]
    static void Draw(TitleMenu __instance, SpriteBatch b, bool ___titleInPosition)
    {
        if ((checkedMenu is null || !checkedMenu.TryGetTarget(out var menu) || menu != __instance)
            && SMAPIActivity.Instance is { } activity)
        {
            Provisioning.BundleProvisioner.Runtime.ConfirmLaunch();
            Provisioning.BundleProvisioner.ContentStore.ConfirmLaunch();
            checkedMenu = new WeakReference<TitleMenu>(__instance);
            activity.RunOnUiThread(() => _ = UpdateDialog.CheckInBackground());
        }

        bool visible = IsVisible(__instance, ___titleInPosition);
        if (!visible)
        {
            wasVisible = false;
            isHovered = false;
            hoverScale = 1f;
            pressFlashTimer = 0f;
            return;
        }

        double nowSeconds = Game1.currentGameTime?.TotalGameTime.TotalSeconds ?? 0;
        float dt = lastDrawSeconds < 0 ? 0.016f : (float)Math.Clamp(nowSeconds - lastDrawSeconds, 0.0, 0.05);
        lastDrawSeconds = nowSeconds;

        if (!wasVisible)
        {
            wasVisible = true;
            popElapsed = 0f;
            hoverScale = 1f;
        }
        else if (popElapsed < PopInDuration)
        {
            popElapsed = Math.Min(PopInDuration, popElapsed + dt);
        }

        if (pressFlashTimer > 0f)
            pressFlashTimer = Math.Max(0f, pressFlashTimer - dt);

        bool highlighted = isHovered || pressFlashTimer > 0f;
        float targetHover = highlighted ? 1.07f : 1f;
        hoverScale += (targetHover - hoverScale) * Math.Min(1f, dt * 16f);

        float popT = Math.Clamp(popElapsed / PopInDuration, 0f, 1f);
        float popScale = popT >= 1f ? 1f : Math.Max(0.01f, EaseOutBack(popT));
        float alpha = Math.Clamp(popT * 2.5f, 0f, 1f);

        Rectangle bounds = Bounds(__instance);
        var center = new Vector2(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f);
        float finalScale = popScale * hoverScale;

        Texture2D? tex = EnsureTexture();
        if (tex is not null)
        {
            Rectangle src = highlighted ? HoverSource : NormalSource;
            b.Draw(
                tex,
                center,
                src,
                Color.White * alpha,
                0f,
                new Vector2(FrameWidth / 2f, FrameHeight / 2f),
                finalScale,
                SpriteEffects.None,
                0.95f);
        }
        else
        {
            IClickableMenu.drawTextureBox(b, bounds.X, bounds.Y, bounds.Width, bounds.Height, Color.White * alpha);
        }

        // Stardew-style pixel badge in top-right corner when an update is available
        if (ReleaseUpdater.Available is not null && popT >= 0.6f)
        {
            float badgeBob = MathF.Sin((float)nowSeconds * 5f) * 2.5f;
            float badgeScale = finalScale;
            int badgeSize = (int)MathF.Round(24 * badgeScale);
            int bx = (int)MathF.Round(center.X + (FrameWidth / 2f - 6) * badgeScale - badgeSize / 2f);
            int by = (int)MathF.Round(center.Y - (FrameHeight / 2f - 4) * badgeScale - badgeSize / 2f + badgeBob);

            // Pixel-art dark brown border + crimson fill + golden Stardew '!'
            b.Draw(Game1.staminaRect, new Rectangle(bx - 3, by, badgeSize + 6, badgeSize), new Color(63, 15, 8) * alpha);
            b.Draw(Game1.staminaRect, new Rectangle(bx, by - 3, badgeSize, badgeSize + 6), new Color(63, 15, 8) * alpha);
            b.Draw(Game1.staminaRect, new Rectangle(bx, by, badgeSize, badgeSize), new Color(216, 48, 48) * alpha);
            b.Draw(Game1.staminaRect, new Rectangle(bx + 3, by + 3, badgeSize - 6, 3), new Color(255, 112, 96) * alpha);

            if (Game1.mouseCursors is { IsDisposed: false })
            {
                b.Draw(
                    Game1.mouseCursors,
                    new Vector2(bx + badgeSize / 2f, by + badgeSize / 2f),
                    ExclamationSource,
                    Color.White * alpha,
                    0f,
                    new Vector2(1.5f, 4f),
                    2.5f * badgeScale,
                    SpriteEffects.None,
                    0.98f);
            }
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(nameof(TitleMenu.receiveLeftClick))]
    static bool Click(TitleMenu __instance, int x, int y, bool ___titleInPosition)
    {
        if (!IsVisible(__instance, ___titleInPosition) || !Bounds(__instance).Contains(x, y)
            || SMAPIActivity.Instance is not { } activity)
            return true;

        pressFlashTimer = PressFlashDuration;
        Game1.playSound("smallSelect");
        activity.RunOnUiThread(() => UpdateDialog.Show(activity));
        return false;
    }
}
