using System;
using System.Collections.Generic;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace AndroidUIFixes.Patches;

[HarmonyPatch(typeof(DayTimeMoneyBox), nameof(DayTimeMoneyBox.draw))]
internal static class VietnameseClockPatch
{
    private static readonly string[] ShortDays = ["C.Nhất", "T.Hai", "T.Ba", "T.Tư", "T.Năm", "T.Sáu", "T.Bảy"];

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var measureString = AccessTools.Method(typeof(SpriteFont), nameof(SpriteFont.MeasureString), [typeof(string)]);
        var drawText = AccessTools.Method(typeof(Utility), nameof(Utility.drawTextWithShadow),
            [typeof(SpriteBatch), typeof(string), typeof(SpriteFont), typeof(Vector2), typeof(Color),
             typeof(float), typeof(float), typeof(int), typeof(int), typeof(float), typeof(int)]);
        var fitText = AccessTools.Method(typeof(VietnameseClockPatch), nameof(DrawClockLabel));
        var code = new List<CodeInstruction>(instructions.MethodReplacer(drawText, fitText));
        int dateMeasure = code.FindIndex(instruction => instruction.Calls(measureString));
        int timeMeasure = dateMeasure < 0 ? -1 : code.FindIndex(dateMeasure + 1, instruction => instruction.Calls(measureString));
        if (dateMeasure < 2 || timeMeasure < 2)
            throw new InvalidOperationException("Could not locate the Android HUD date and time labels.");

        FormatLabel(code, timeMeasure, nameof(FormatClockTime));
        FormatLabel(code, dateMeasure, nameof(FormatDate));
        return code;
    }

    private static void FormatLabel(List<CodeInstruction> code, int measure, string formatter)
    {
        var label = code[measure - 1];
        if (!label.IsLdloc())
            throw new InvalidOperationException("The Android HUD label is no longer a local variable.");

        code.InsertRange(measure - 2,
        [
            CodeInstruction.LoadLocal(label.LocalIndex()).WithLabels(code[measure - 2].ExtractLabels()),
            CodeInstruction.Call(typeof(VietnameseClockPatch), formatter),
            CodeInstruction.StoreLocal(label.LocalIndex()),
        ]);
    }

    private static string FormatDate(string original)
        => LocalizedContentManager.CurrentModLanguage?.LanguageCode == "vi" && Game1.dayOfMonth > 0
            ? $"{ShortDays[Game1.dayOfMonth % ShortDays.Length]} {Game1.dayOfMonth}"
            : original;

    private static string FormatClockTime(string original)
        => LocalizedContentManager.CurrentModLanguage is { LanguageCode: "vi" } language
            ? LocalizedContentManager.FormatTimeString(Game1.timeOfDay, language.ClockTimeFormat).ToString()
            : original;

    private static void DrawClockLabel(SpriteBatch batch, string text, SpriteFont font, Vector2 position, Color color,
        float scale, float layerDepth, int shadowOffsetX, int shadowOffsetY, float shadowIntensity, int shadowOffset)
    {
        if (LocalizedContentManager.CurrentModLanguage?.LanguageCode == "vi")
        {
            const float labelWidth = 144f;
            Vector2 size = font.MeasureString(text);
            if (size.X > labelWidth)
            {
                float fit = labelWidth / size.X;
                position += size * (1f - fit) / 2f;
                scale *= fit;
            }
        }
        Utility.drawTextWithShadow(batch, text, font, position, color, scale, layerDepth, shadowOffsetX,
            shadowOffsetY, shadowIntensity, shadowOffset);
    }
}
