using System;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;

namespace HDPortraitScale;

public sealed class ModEntry : Mod
{
    public override void Entry(IModHelper helper)
    {
        var harmony = new Harmony(this.ModManifest.UniqueID);
        PortraitSettings.Register(helper.ModRegistry, harmony);
        harmony.Patch(AccessTools.Method(typeof(SpriteBatch), nameof(SpriteBatch.Draw),
            [typeof(Texture2D), typeof(Vector2), typeof(Rectangle?), typeof(Color), typeof(float),
             typeof(Vector2), typeof(Vector2), typeof(SpriteEffects), typeof(float)]),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(ScalePositionDraw)));
        harmony.Patch(AccessTools.Method(typeof(SpriteBatch), nameof(SpriteBatch.Draw),
            [typeof(Texture2D), typeof(Rectangle), typeof(Rectangle?), typeof(Color), typeof(float),
             typeof(Vector2), typeof(SpriteEffects), typeof(float)]),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(ScaleDestinationDraw)));
        harmony.Patch(AccessTools.Method(typeof(SpriteBatch), nameof(SpriteBatch.Draw),
            [typeof(Texture2D), typeof(Rectangle), typeof(Rectangle?), typeof(Color)]),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(ScaleDestinationSource)));
        harmony.Patch(AccessTools.Method(typeof(SpriteBatch), nameof(SpriteBatch.Draw),
            [typeof(Texture2D), typeof(Vector2), typeof(Rectangle?), typeof(Color)]),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(ScaleSimplePositionDraw)));
    }

    // 1-entry ReferenceEquals + dimension cache so repeated 64x64 sprite draws skip string prefix checks in O(1)
    // while staying safe against in-place Texture2DRewriter.TrySwapTextureHandle dimension swaps
    private static Texture2D? LastCheckedTexture;
    private static int LastCheckedWidth;
    private static int LastCheckedHeight;
    private static int LastCheckedTileSize; // 0 = not HD portrait, >0 = portrait tileSize

    private static int ScaleSource(Texture2D texture, ref Rectangle? sourceRectangle)
    {
        if (sourceRectangle is not { Width: 64, Height: 64 } source || texture.Width < 256 || (texture.Width & 127) != 0)
            return 1;

        int tileSize;
        if (ReferenceEquals(texture, LastCheckedTexture) && texture.Width == LastCheckedWidth && texture.Height == LastCheckedHeight)
        {
            tileSize = LastCheckedTileSize;
            if (tileSize == 0)
                return 1;
        }
        else
        {
            tileSize = texture.Width / 2;
            if (texture.Height % tileSize != 0 || texture.Name is not { } name
                || !(name.StartsWith("Portraits/", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("Portraits\\", StringComparison.OrdinalIgnoreCase)))
            {
                LastCheckedTexture = texture;
                LastCheckedWidth = texture.Width;
                LastCheckedHeight = texture.Height;
                LastCheckedTileSize = 0;
                return 1;
            }
            LastCheckedTexture = texture;
            LastCheckedWidth = texture.Width;
            LastCheckedHeight = texture.Height;
            LastCheckedTileSize = tileSize;
        }

        // Vanilla computes the emotion index using the physical sheet width and 64px tiles.
        int index = source.Y / 64 * (texture.Width / 64) + source.X / 64;
        int rows = texture.Height / tileSize;
        if (index >= rows * 2 || index < 0)
            index = 0;

        sourceRectangle = new Rectangle(index % 2 * tileSize, index / 2 * tileSize, tileSize, tileSize);
        return tileSize / 64;
    }

    private static void ScalePositionDraw(Texture2D texture, ref Rectangle? sourceRectangle, ref Vector2 origin, ref Vector2 scale)
    {
        int factor = ScaleSource(texture, ref sourceRectangle);
        if (factor > 1)
        {
            origin *= factor;
            scale /= factor;
        }
    }

    private static void ScaleDestinationDraw(Texture2D texture, ref Rectangle? sourceRectangle, ref Vector2 origin)
    {
        int factor = ScaleSource(texture, ref sourceRectangle);
        if (factor > 1)
            origin *= factor;
    }

    private static void ScaleDestinationSource(Texture2D texture, ref Rectangle? sourceRectangle)
        => ScaleSource(texture, ref sourceRectangle);

    private static bool ScaleSimplePositionDraw(SpriteBatch __instance, Texture2D texture, Vector2 position,
        Rectangle? sourceRectangle, Color color)
    {
        int factor = ScaleSource(texture, ref sourceRectangle);
        if (factor == 1)
            return true;

        __instance.Draw(texture, position, sourceRectangle, color, 0f, Vector2.Zero, 1f / factor, SpriteEffects.None, 0f);
        return false;
    }
}
