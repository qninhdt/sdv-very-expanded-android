using System;
using System.Collections.Generic;
using System.Diagnostics;
using Android.Content;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Mobile;

[HarmonyPatch]
internal static class AndroidGameOptions
{
    static bool showFps;
    static long sampleStart;
    static int frames;
    static string fps = "";
    const float FpsScale = 1.25f;
    static ITranslationHelper? translation;
    static Action<bool>? setDoubleTap;

    static ISharedPreferences Preferences =>
        SMAPIActivityTool.MainActivity.GetSharedPreferences("svve", FileCreationMode.Private)!;

    internal static void Init(AndroidModFixManager mods)
    {
        if (Preferences.GetBoolean("showFps", false))
            SetFps(true);

        mods.RegisterOnPostModEntry("LookupAnything.dll", mod =>
        {
            var config = AccessTools.Field(mod.GetType(), "Config");
            var toggle = AccessTools.Property(config.FieldType, "ToggleLookupOnDoubleTap");
            translation = mod.Helper.Translation;
            // GMCM can replace Config, so resolve it on each change.
            setDoubleTap = enabled => toggle.SetValue(config.GetValue(mod), enabled);
            setDoubleTap(Preferences.GetBoolean("lookupDoubleTap", false));
        });
    }

    internal static void AddTo(List<OptionsElement> options)
    {
        options.Insert(1, new Toggle("FPS", showFps, enabled =>
        {
            SetFps(enabled);
            Preferences.Edit()!.PutBoolean("showFps", enabled)!.Apply();
        }));
        if (setDoubleTap != null)
        {
            string label = translation!.Locale == "vi"
                ? "Tra cứu (chạm đúp)" : "Lookup Anything (double tap)";
            options.Insert(2, new Toggle(label, Preferences.GetBoolean("lookupDoubleTap", false), enabled =>
            {
                setDoubleTap(enabled);
                Preferences.Edit()!.PutBoolean("lookupDoubleTap", enabled)!.Apply();
            }));
        }
    }

    sealed class Toggle : OptionsCheckbox
    {
        readonly Action<bool> changed;

        internal Toggle(string label, bool initial, Action<bool> changed) : base(label, -1)
        {
            this.isChecked = initial;
            this.changed = changed;
        }

        public override void receiveLeftClick(int x, int y)
        {
            if (this.greyedOut)
                return;
            Game1.playSound("drumkit6");
            this.isChecked = !this.isChecked;
            this.changed(this.isChecked);
        }
    }

    static void SetFps(bool enabled)
    {
        if (showFps == enabled)
            return;
        showFps = enabled;
        if (enabled)
        {
            sampleStart = 0;
            fps = "";
            SGameRunner.RegisterOnDraw(SampleFps);
        }
        else
            SGameRunner.UnregisterOnDraw(SampleFps);
    }

    static void SampleFps(GameTime time)
    {
        if (!Context.IsWorldReady)
        {
            sampleStart = 0;
            return;
        }

        long now = Stopwatch.GetTimestamp();
        if (sampleStart == 0)
        {
            sampleStart = now;
            frames = 0;
            fps = "";
            return;
        }
        frames++;
        double seconds = Stopwatch.GetElapsedTime(sampleStart, now).TotalSeconds;
        if (seconds >= 1)
        {
            fps = ((int)Math.Round(frames / seconds)).ToString();
            sampleStart = now;
            frames = 0;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(DayTimeMoneyBox), nameof(DayTimeMoneyBox.draw), new[] { typeof(SpriteBatch) })]
    static void DrawFps(SpriteBatch __0)
    {
        if (!showFps || fps.Length == 0 || !Context.IsWorldReady)
            return;

        var position = new Vector2(8, 8);
        if (Game1.options.verticalToolbar)
            position.X += Toolbar.toolbarWidth;
        else if (Toolbar.Instance?.alignTop == true)
            position.Y += Toolbar.Instance.yPositionOnScreen;

        __0.DrawString(Game1.smallFont, fps, position + new Vector2(2), Color.Black, 0, Vector2.Zero, FpsScale, SpriteEffects.None, 0);
        __0.DrawString(Game1.smallFont, fps, position, Color.White, 0, Vector2.Zero, FpsScale, SpriteEffects.None, 0);
    }
}
