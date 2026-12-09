using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace HDPortraitScale;

public sealed class ModEntry : Mod
{
    private static readonly ConditionalWeakTable<Texture2D, BoxedScale> HdTextures = new();
    private Harmony _harmony = null!;

    private sealed class BoxedScale(int factor)
    {
        public readonly int Factor = factor;
    }

    public override void Entry(IModHelper helper)
    {
        _harmony = new Harmony(this.ModManifest.UniqueID);
        helper.Events.Content.AssetReady += this.OnAssetReady;

        // Patch the 2 SpriteBatch.Draw overloads used by Stardew Valley's DialogueBox, ProfilePage, ShopMenu & Events
        var drawVecScale = AccessTools.Method(
            typeof(SpriteBatch),
            nameof(SpriteBatch.Draw),
            new[]
            {
                typeof(Texture2D), typeof(Vector2), typeof(Rectangle?), typeof(Color),
                typeof(float), typeof(Vector2), typeof(float), typeof(SpriteEffects), typeof(float)
            }
        );
        var drawRectDest = AccessTools.Method(
            typeof(SpriteBatch),
            nameof(SpriteBatch.Draw),
            new[]
            {
                typeof(Texture2D), typeof(Rectangle), typeof(Rectangle?), typeof(Color),
                typeof(float), typeof(Vector2), typeof(SpriteEffects), typeof(float)
            }
        );
        var drawRectSimple = AccessTools.Method(
            typeof(SpriteBatch),
            nameof(SpriteBatch.Draw),
            new[] { typeof(Texture2D), typeof(Rectangle), typeof(Rectangle?), typeof(Color) }
        );

        if (drawVecScale != null)
            _harmony.Patch(drawVecScale, prefix: new HarmonyMethod(typeof(ModEntry), nameof(PrefixDrawVecScale)));
        if (drawRectDest != null)
            _harmony.Patch(drawRectDest, prefix: new HarmonyMethod(typeof(ModEntry), nameof(PrefixDrawRect)));
        if (drawRectSimple != null)
            _harmony.Patch(drawRectSimple, prefix: new HarmonyMethod(typeof(ModEntry), nameof(PrefixDrawRect)));

        this.Monitor.Log("HDPortraitScale active: auto-scaling 128x128 (2x) Portraits/* sprite sheets.", LogLevel.Info);
    }

    private void OnAssetReady(object? sender, AssetReadyEventArgs e)
    {
        if (!e.NameWithoutLocale.StartsWith("Portraits/"))
            return;
        try
        {
            if (this.Helper.GameContent.Load<Texture2D>(e.NameWithoutLocale) is Texture2D tex && tex.Width >= 256 && tex.Width % 128 == 0)
            {
                int factor = tex.Width / 128; // 256 -> 2x (128px tiles), 512 -> 4x (256px tiles)
                if (factor >= 2)
                {
                    HdTextures.Remove(tex);
                    HdTextures.Add(tex, new BoxedScale(factor));
                }
            }
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"HDPortraitScale skipped {e.NameWithoutLocale}: {ex.Message}", LogLevel.Trace);
        }
    }

    private static bool TryGetHdScale(Texture2D? texture, Rectangle? sourceRectangle, out int factor)
    {
        factor = 1;
        if (texture == null || !sourceRectangle.HasValue)
            return false;
        Rectangle src = sourceRectangle.Value;
        if (src.Width != 64 || src.Height != 64)
            return false;
        if (HdTextures.TryGetValue(texture, out BoxedScale? boxed))
        {
            factor = boxed.Factor;
            return true;
        }
        return false;
    }

    private static void PrefixDrawVecScale(
        Texture2D texture,
        ref Rectangle? sourceRectangle,
        ref Vector2 origin,
        ref float scale)
    {
        if (!TryGetHdScale(texture, sourceRectangle, out int f))
            return;
        Rectangle r = sourceRectangle!.Value;
        sourceRectangle = new Rectangle(r.X * f, r.Y * f, r.Width * f, r.Height * f);
        origin *= f;
        scale /= f;
    }

    private static void PrefixDrawRect(
        Texture2D texture,
        ref Rectangle? sourceRectangle)
    {
        if (!TryGetHdScale(texture, sourceRectangle, out int f))
            return;
        Rectangle r = sourceRectangle!.Value;
        sourceRectangle = new Rectangle(r.X * f, r.Y * f, r.Width * f, r.Height * f);
    }
}
