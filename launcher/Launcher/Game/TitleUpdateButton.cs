using HarmonyLib;
using Launcher.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;
using System;
using System.Linq;

namespace Launcher.Game;

[HarmonyPatch(typeof(TitleMenu))]
internal static class TitleUpdateButton
{
    static WeakReference<TitleMenu>? checkedMenu;
    static string? buttonLabel;

    static bool IsVisible(TitleMenu menu, bool titleInPosition) => titleInPosition
        && menu.logoFadeTimer <= 0 && !menu.isTransitioningButtons && TitleMenu.subMenu is null;

    // Generic Mod Config Menu places its settings button in the bottom 100 pixels.
    static Rectangle Bounds(TitleMenu menu)
        => new(Math.Max(36, Game1.xEdge + 16), menu.height - 174, 152, 58);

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

        if (!IsVisible(__instance, ___titleInPosition))
            return;

        Rectangle bounds = Bounds(__instance);
        IClickableMenu.drawTextureBox(b, bounds.X, bounds.Y, bounds.Width, bounds.Height, Color.White);
        var font = Game1.smallFont;
        if (buttonLabel is null)
        {
            var localized = L10nTool.T("Updates");
            buttonLabel = localized.Any(c => !font.Characters.Contains(c)) ? "Updates" : localized;
        }
        string text = ReleaseUpdater.Available is not null ? buttonLabel + " !" : buttonLabel;
        Vector2 size = font.MeasureString(text);
        float scale = Math.Min(1f, (bounds.Width - 20) / size.X);
        var center = new Vector2(bounds.Center.X, bounds.Center.Y);
        b.DrawString(font, text, center - size * scale / 2f, Game1.textColor, 0, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }

    [HarmonyPrefix]
    [HarmonyPatch(nameof(TitleMenu.receiveLeftClick))]
    static bool Click(TitleMenu __instance, int x, int y, bool ___titleInPosition)
    {
        if (!IsVisible(__instance, ___titleInPosition) || !Bounds(__instance).Contains(x, y)
            || SMAPIActivity.Instance is not { } activity)
            return true;

        Game1.playSound("smallSelect");
        activity.RunOnUiThread(() => UpdateDialog.Show(activity));
        return false;
    }
}
