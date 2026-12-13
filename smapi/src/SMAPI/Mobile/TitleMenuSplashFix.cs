using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Mods;

namespace StardewModdingAPI.Mobile;

internal static class TitleMenuSplashFix
{
    internal static void Init()
    {
        SCore.OnRenderedStepEvent += SkipStuckSplash;
    }

    static void SkipStuckSplash(RenderSteps step, SpriteBatch spriteBatch, RenderTarget2D? renderTarget)
    {
        if (step == RenderSteps.Overlays && TitleMenu.subMenu is null
            && Game1.activeClickableMenu is TitleMenu { birds.Count: > 0 } titleMenu)
            titleMenu.skipToTitleButtons();
    }
}
