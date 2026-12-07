using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Extensions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static QuickSave.ModEntry;

namespace QuickSave.Lib
{
    internal class LoadingScreen //It does saving too
    {
        private static Texture2D? FrozenScreen = null;
        private static SparklingText? SaveText;

        internal static void Initialize()
        {
            Helper.Events.Display.Rendered += Display_Rendered;

            var harmony = new Harmony(ModManifest.UniqueID);

            harmony.Patch(
               original: AccessTools.DeclaredMethod(typeof(Game1), nameof(Game1.DrawLoadScreen), new[] { typeof(GameTime), typeof(RenderTarget2D) }),
               postfix: new HarmonyMethod(typeof(LoadingScreen), nameof(LoadingScreen.DrawLoadScreen_Postfix))
            );
        }

        internal static void CreateSaveText() => 
            SaveText = new SparklingText(Game1.dialogueFont, Game1.content.LoadString("Strings\\StringsFromCSFiles:SaveGameMenu.cs.11378"), Color.LimeGreen, Color.Black * 0.001f, rainbow: true, 0.1, 1500, 32);
        internal static void UpdateSaveText() => SaveText?.update(Game1.currentGameTime);

        internal static void ClearCache()
        {
            FrozenScreen = null;
            SaveText = null;
        }

        public static void DrawLoadScreen_Postfix(Game1 __instance, GameTime time, RenderTarget2D target_screen)
        {
            if (!Main.IsLoading || FrozenScreen is null)
                return;

            Game1.PushUIMode();
            Game1.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
            DrawFrozenScreen(Game1.spriteBatch, 0.8f);

            string addOn = "".PadRight((int)Math.Ceiling(time.TotalGameTime.TotalMilliseconds % 999.0 / 333.0), '.');
            string text = Game1.content.LoadString("Strings\\StringsFromCSFiles:Game1.cs.3688");
            string msg = text + addOn;
            string largestMessage = text + "... ";
            int msgw = SpriteText.getWidthOfString(largestMessage);
            int msgh = 64;
            int msgx = 64;
            int msgy = Game1.graphics.GraphicsDevice.Viewport.GetTitleSafeArea().Bottom - msgh;
            SpriteText.drawString(Game1.spriteBatch, msg, msgx, msgy, 999999, msgw, msgh, 1f, 0.88f, junimoText: false, 0, largestMessage);

            Game1.spriteBatch.End();
            Game1.PopUIMode();
        }

        private static void DrawFrozenScreen(SpriteBatch b, float alpha = 1f)
        {
            if (FrozenScreen is not null)
                b.Draw(FrozenScreen, new Vector2(0f, 0f), FrozenScreen.Bounds, Color.White * alpha, 0f, Vector2.Zero, 1 / Game1.options.zoomLevel, SpriteEffects.None, 1f);
                
        }

        private static void Display_Rendered(object? sender, RenderedEventArgs e)
        {
            DrawFrozenScreen(e.SpriteBatch);

            if (Main.HasSaveEnumerator) {
                Vector2 txtpos = new Vector2(64f, Game1.graphics.GraphicsDevice.Viewport.Height - 64);
                SaveText?.draw(e.SpriteBatch, txtpos);
            }
        }

        public static void CacheScreenBuffer()
        {
            // Android OpenGL ES backbuffer readback is slow/unsupported and crashes if called during OnPause.
            if (StardewModdingAPI.Constants.TargetPlatform == StardewModdingAPI.GamePlatform.Android)
                return;

            try
            {
                var width = Game1.graphics.GraphicsDevice.PresentationParameters.BackBufferWidth;
                var height = Game1.graphics.GraphicsDevice.PresentationParameters.BackBufferHeight;
                FrozenScreen = new Texture2D(Game1.graphics.GraphicsDevice, width, height);
                int count = width * height;
                Color[] data = new Color[count];
                Game1.graphics.GraphicsDevice.GetBackBufferData(data);
                FrozenScreen.SetData(data);
            }
            catch
            {
                FrozenScreen = null;
            }
        }
    }
}
