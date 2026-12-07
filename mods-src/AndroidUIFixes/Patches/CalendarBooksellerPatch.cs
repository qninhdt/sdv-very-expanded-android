using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace AndroidUIFixes.Patches;

internal static class CalendarBooksellerPatch
{
    private static readonly FieldInfo? DailyQuestBoardField = AccessTools.Field(typeof(Billboard), "dailyQuestBoard");
    private static readonly FieldInfo? EventTypeBackingField = AccessTools.Field(typeof(Billboard.BillboardDay), "<Type>k__BackingField");
    private static readonly ConditionalWeakTable<Billboard, HashSet<int>> OverlapDaysByBillboard = new();

    public static void Apply(Harmony harmony)
    {
        var ctor = AccessTools.Constructor(typeof(Billboard), new[] { typeof(bool) });
        if (ctor != null)
        {
            harmony.Patch(ctor, postfix: new HarmonyMethod(typeof(CalendarBooksellerPatch), nameof(Billboard_Ctor_Postfix)));
        }

        var draw = AccessTools.Method(typeof(Billboard), "draw", new[] { typeof(SpriteBatch) });
        if (draw != null)
        {
            harmony.Patch(draw, postfix: new HarmonyMethod(typeof(CalendarBooksellerPatch), nameof(Billboard_Draw_Postfix)));
        }
    }

    private static void Billboard_Ctor_Postfix(Billboard __instance)
    {
        try
        {
            if (DailyQuestBoardField == null || EventTypeBackingField == null)
                return;
            if ((bool)DailyQuestBoardField.GetValue(__instance)!)
                return;

            var overlapDays = new HashSet<int>();
            foreach (var kvp in __instance.calendarDayData)
            {
                var dayData = kvp.Value;
                if (dayData.Texture != null && dayData.Type.HasFlag(Billboard.BillboardEventType.Bookseller))
                {
                    overlapDays.Add(kvp.Key);
                    var stripped = dayData.Type & ~Billboard.BillboardEventType.Bookseller;
                    EventTypeBackingField.SetValue(dayData, stripped);
                }
            }

            if (overlapDays.Count > 0)
            {
                OverlapDaysByBillboard.Remove(__instance);
                OverlapDaysByBillboard.Add(__instance, overlapDays);
            }
        }
        catch (Exception ex)
        {
            ModEntry.SMonitor.LogOnce($"CalendarBooksellerPatch ctor error: {ex}", LogLevel.Warn);
        }
    }

    private static void Billboard_Draw_Postfix(Billboard __instance, SpriteBatch b)
    {
        try
        {
            if (!OverlapDaysByBillboard.TryGetValue(__instance, out var overlapDays) || overlapDays.Count == 0)
                return;
            if (__instance.calendarDays == null)
                return;

            int zoom = __instance.pixelZoom > 0 ? __instance.pixelZoom : 3;
            double seconds = Game1.currentGameTime.TotalGameTime.TotalSeconds;

            foreach (int day in overlapDays)
            {
                int idx = day - 1;
                if (idx < 0 || idx >= __instance.calendarDays.Count)
                    continue;

                var cell = __instance.calendarDays[idx].bounds;
                float bobX = (float)(1.5 * Math.Sin((seconds + idx * 0.3) * 3.0));
                float bobY = (float)(1.5 * Math.Cos((seconds + idx * 0.3) * 2.0));
                // Draw Bookseller hot-air balloon cleanly in the bottom-left corner next to NPC mugshot
                b.Draw(
                    Game1.mouseCursors_1_6,
                    new Vector2(cell.X + zoom * 2 - bobX, cell.Y + zoom * 14 - bobY),
                    new Rectangle(71, 63, 8, 15),
                    Color.White,
                    0f,
                    Vector2.Zero,
                    zoom * 0.72f,
                    SpriteEffects.None,
                    1f);
            }
        }
        catch (Exception ex)
        {
            ModEntry.SMonitor.LogOnce($"CalendarBooksellerPatch draw error: {ex}", LogLevel.Warn);
        }
    }
}
