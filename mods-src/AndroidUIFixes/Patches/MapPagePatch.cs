using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;

namespace AndroidUIFixes.Patches;

internal static class MapPagePatch
{
    private sealed class MobileMapState
    {
        public float MapScale;
        public Vector2 MapOffset;
        public Rectangle MapClipRect;
        public int InfoX;
        public int InfoWidth;
        public List<NpcSidebarEntry> SelectedNpcs = new();
        public int TotalVisibleNpcs;
    }

    private sealed class NpcSidebarEntry
    {
        public string DisplayName = "";
        public Texture2D? Sprite;
        public Rectangle SourceRect;
        public bool IsBirthday;
        public bool HasQuest;
        public bool IsIndoors;
    }

    private sealed class MobileRsvState
    {
        public Vector2 OrigTopLeft;
        public Vector2 MobileTopLeft;
        public float MobileScale; // relative to image 1x pixels
        public Rectangle MobileMapRect;
        public string SelectedInfo = "";
    }

    private static readonly ConditionalWeakTable<MapPage, MobileMapState> MapStates = new();
    private static readonly ConditionalWeakTable<object, MobileRsvState> RsvStates = new();
    private static readonly RasterizerState ScissorRasterizer = new() { ScissorTestEnable = true };

    // MapPage private fields
    private static readonly FieldInfo? MapScaleField = AccessTools.Field(typeof(MapPage), "mapScale");
    private static readonly FieldInfo? MapOffsetField = AccessTools.Field(typeof(MapPage), "mapOffset");
    private static readonly FieldInfo? InfoWidthField = AccessTools.Field(typeof(MapPage), "infoWidth");
    private static readonly FieldInfo? InfoXField = AccessTools.Field(typeof(MapPage), "infoX");
    private static readonly FieldInfo? InfoHeightField = AccessTools.Field(typeof(MapPage), "infoHeight");
    private static readonly FieldInfo? InfoHeaderField = AccessTools.Field(typeof(MapPage), "infoHeaderString");
    private static readonly FieldInfo? InfoBodyField = AccessTools.Field(typeof(MapPage), "infoBodyString");
    private static readonly MethodInfo? DrawMobileVerticalPartitionMethod = AccessTools.Method(typeof(IClickableMenu), "drawMobileVerticalPartition");

    // NPCMapLocations reflection cache
    private static Type? _modMapPageType;
    private static PropertyInfo? _npcMarkersProp;
    private static FieldInfo? _markerWorldMapX;
    private static FieldInfo? _markerWorldMapY;
    private static FieldInfo? _markerRegionId;
    private static FieldInfo? _markerDisplayName;
    private static FieldInfo? _markerLocationName;
    private static FieldInfo? _markerSprite;
    private static FieldInfo? _markerIsHidden;
    private static FieldInfo? _markerIsBirthday;
    private static FieldInfo? _markerHasQuest;
    private static MethodInfo? _markerGetSourceRect;

    // Ridgeside Village reflection cache
    private static MethodInfo? _rsvWorldMapOpen;
    private static Type? _rsvWorldMapType;
    private static FieldInfo? _rsvImageField;
    private static FieldInfo? _rsvTopLeftField;
    private static FieldInfo? _rsvNpcLocDataField;
    private static FieldInfo? _rsvFarmerMarkerField;
    private static FieldInfo? _rsvMapDataField;
    private static bool _rsvAvailable;

    public static void ApplyCore(Harmony harmony)
    {
        var ctor = AccessTools.Constructor(typeof(MapPage), new[] { typeof(int), typeof(int), typeof(int), typeof(int) });
        if (ctor != null)
            harmony.Patch(ctor, postfix: new HarmonyMethod(typeof(MapPagePatch), nameof(MapPage_Ctor_Postfix)));

        var getTransform = AccessTools.Method(typeof(MapPage), "GetMapTransform");
        if (getTransform != null)
            harmony.Patch(getTransform, prefix: new HarmonyMethod(typeof(MapPagePatch), nameof(MapPage_GetMapTransform_Prefix)));

        var draw = AccessTools.Method(typeof(MapPage), "draw", new[] { typeof(SpriteBatch) });
        if (draw != null)
            harmony.Patch(draw, prefix: new HarmonyMethod(typeof(MapPagePatch), nameof(MapPage_Draw_Prefix)));

        var leftClick = AccessTools.Method(typeof(MapPage), "receiveLeftClick", new[] { typeof(int), typeof(int), typeof(bool) });
        if (leftClick != null)
        {
            harmony.Patch(leftClick,
                prefix: new HarmonyMethod(typeof(MapPagePatch), nameof(MapPage_ReceiveLeftClick_Prefix)),
                postfix: new HarmonyMethod(typeof(MapPagePatch), nameof(MapPage_Selection_Postfix)));
        }

        var leftHeld = AccessTools.Method(typeof(MapPage), "leftClickHeld", new[] { typeof(int), typeof(int) });
        if (leftHeld != null)
            harmony.Patch(leftHeld, postfix: new HarmonyMethod(typeof(MapPagePatch), nameof(MapPage_Selection_Postfix)));
    }

    public static void ApplyModPatches(Harmony harmony)
    {
        // 1. Cache NPCMapLocations ModMapPage reflection
        _modMapPageType = AccessTools.TypeByName("NPCMapLocations.Framework.Menus.ModMapPage");
        if (_modMapPageType != null)
        {
            _npcMarkersProp = AccessTools.Property(_modMapPageType, "NpcMarkers");
            var markerType = AccessTools.TypeByName("NPCMapLocations.Framework.NpcMarker");
            if (markerType != null)
            {
                _markerWorldMapX = AccessTools.Field(markerType, "WorldMapX") ?? AccessTools.Property(markerType, "WorldMapX")?.DeclaringType?.GetField("<WorldMapX>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                _markerWorldMapY = AccessTools.Field(markerType, "WorldMapY") ?? AccessTools.Property(markerType, "WorldMapY")?.DeclaringType?.GetField("<WorldMapY>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                _markerRegionId = AccessTools.Field(markerType, "WorldMapRegionId") ?? AccessTools.Property(markerType, "WorldMapRegionId")?.DeclaringType?.GetField("<WorldMapRegionId>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                _markerDisplayName = AccessTools.Field(markerType, "DisplayName") ?? AccessTools.Property(markerType, "DisplayName")?.DeclaringType?.GetField("<DisplayName>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                _markerLocationName = AccessTools.Field(markerType, "LocationName") ?? AccessTools.Property(markerType, "LocationName")?.DeclaringType?.GetField("<LocationName>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                _markerSprite = AccessTools.Field(markerType, "Sprite") ?? AccessTools.Property(markerType, "Sprite")?.DeclaringType?.GetField("<Sprite>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                _markerIsHidden = AccessTools.Field(markerType, "IsHidden") ?? AccessTools.Property(markerType, "IsHidden")?.DeclaringType?.GetField("<IsHidden>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                _markerIsBirthday = AccessTools.Field(markerType, "IsBirthday") ?? AccessTools.Property(markerType, "IsBirthday")?.DeclaringType?.GetField("<IsBirthday>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                _markerHasQuest = AccessTools.Field(markerType, "HasQuest") ?? AccessTools.Property(markerType, "HasQuest")?.DeclaringType?.GetField("<HasQuest>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                _markerGetSourceRect = AccessTools.Method(markerType, "GetSpriteSourceRect");
            }
            ModEntry.SMonitor.Log("Hooked NPCMapLocations.ModMapPage for mobile sidebar integration.", LogLevel.Trace);
        }

        // 2. Patch Ridgeside Village duplicate PC map icon + responsive RSVWorldMap
        var rsvEventDetection = AccessTools.TypeByName("RidgesideVillage.EventDetection");
        _rsvWorldMapType = AccessTools.TypeByName("RidgesideVillage.RSVWorldMap");
        if (rsvEventDetection != null && _rsvWorldMapType != null)
        {
            _rsvAvailable = true;
            _rsvWorldMapOpen = AccessTools.Method(_rsvWorldMapType, "Open", new[] { typeof(IClickableMenu) });
            _rsvImageField = AccessTools.Field(_rsvWorldMapType, "image");
            _rsvTopLeftField = AccessTools.Field(_rsvWorldMapType, "TopLeft");
            _rsvNpcLocDataField = AccessTools.Field(_rsvWorldMapType, "NPCLocationData");
            _rsvFarmerMarkerField = AccessTools.Field(_rsvWorldMapType, "farmerMarker");
            _rsvMapDataField = AccessTools.Field(_rsvWorldMapType, "MapData");

            var rsvDraw = AccessTools.Method(rsvEventDetection, "MapPage_draw_Postfix");
            if (rsvDraw != null)
                harmony.Patch(rsvDraw, prefix: new HarmonyMethod(typeof(MapPagePatch), nameof(SkipMethod_Prefix)));

            var rsvClick = AccessTools.Method(rsvEventDetection, "MapPage_receiveLeftClick_Prefix");
            if (rsvClick != null)
                harmony.Patch(rsvClick, prefix: new HarmonyMethod(typeof(MapPagePatch), nameof(PassThroughClick_Prefix)));

            var rsvCtor = AccessTools.Constructor(_rsvWorldMapType, new[] { typeof(int), typeof(int), typeof(Texture2D) });
            if (rsvCtor != null)
                harmony.Patch(rsvCtor, postfix: new HarmonyMethod(typeof(MapPagePatch), nameof(RsvWorldMap_Ctor_Postfix)));

            var rsvMapDraw = AccessTools.Method(_rsvWorldMapType, "draw", new[] { typeof(SpriteBatch) });
            if (rsvMapDraw != null)
                harmony.Patch(rsvMapDraw, prefix: new HarmonyMethod(typeof(MapPagePatch), nameof(RsvWorldMap_Draw_Prefix)));

            var rsvMapClick = AccessTools.Method(typeof(IClickableMenu), "receiveLeftClick", new[] { typeof(int), typeof(int), typeof(bool) });
            if (rsvMapClick != null)
                harmony.Patch(rsvMapClick, prefix: new HarmonyMethod(typeof(MapPagePatch), nameof(RsvWorldMap_ReceiveLeftClick_Prefix)));

            ModEntry.SMonitor.Log("Patched RidgesideVillage duplicate map icon & mobile RSVWorldMap.", LogLevel.Trace);
        }
    }

    private static bool SkipMethod_Prefix() => false;

    private static bool PassThroughClick_Prefix(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static MobileMapState EnsureMapState(MapPage page)
    {
        if (MapStates.TryGetValue(page, out var existing))
            return existing;

        var state = new MobileMapState();
        ComputeMapLayout(page, state);
        MapStates.Add(page, state);
        return state;
    }

    private static void ComputeMapLayout(MapPage page, MobileMapState state)
    {
        int infoW = Math.Clamp((int)(page.width * 0.25f), 260, 400);
        int infoX = page.xPositionOnScreen + page.width - infoW;

        InfoWidthField?.SetValue(page, infoW);
        InfoXField?.SetValue(page, infoX);
        InfoHeightField?.SetValue(page, page.height);

        // Leave crisp top clearance below the active GameMenu tab lip & clean margins on all sides
        int padLeft = 18;
        int padTop = 24;
        int padRight = 18;
        int padBottom = 18;

        int clipX = page.xPositionOnScreen + padLeft;
        int clipY = page.yPositionOnScreen + padTop;
        int clipW = Math.Max(200, infoX - padRight - clipX);
        int clipH = Math.Max(200, page.height - padTop - padBottom);

        float mapPixelW = Math.Max(1f, page.mapBounds.Width * 4f);
        float mapPixelH = Math.Max(1f, page.mapBounds.Height * 4f);
        float scale = Math.Min(clipW / mapPixelW, clipH / mapPixelH);

        float drawnW = mapPixelW * scale;
        float drawnH = mapPixelH * scale;

        state.MapScale = scale;
        state.MapOffset = new Vector2(clipX + (clipW - drawnW) / 2f, clipY + (clipH - drawnH) / 2f);
        state.MapClipRect = new Rectangle(clipX, clipY, clipW, clipH);
        state.InfoX = infoX;
        state.InfoWidth = infoW;

        MapScaleField?.SetValue(page, state.MapScale);
        MapOffsetField?.SetValue(page, state.MapOffset);
    }

    private static void MapPage_Ctor_Postfix(MapPage __instance)
    {
        try
        {
            var state = new MobileMapState();
            ComputeMapLayout(__instance, state);
            MapStates.Remove(__instance);
            MapStates.Add(__instance, state);
        }
        catch (Exception ex)
        {
            ModEntry.SMonitor.LogOnce($"MapPage_Ctor_Postfix error: {ex}", LogLevel.Warn);
        }
    }

    private static bool MapPage_GetMapTransform_Prefix(MapPage __instance, ref Matrix __result)
    {
        var state = EnsureMapState(__instance);
        __result = Matrix.CreateTranslation(-__instance.mapBounds.X, -__instance.mapBounds.Y, 0f)
                 * Matrix.CreateScale(state.MapScale, state.MapScale, 1f)
                 * Matrix.CreateTranslation(state.MapOffset.X, state.MapOffset.Y, 0f);
        return false;
    }

    private static Matrix GetTransform(MapPage page, MobileMapState state)
    {
        return Matrix.CreateTranslation(-page.mapBounds.X, -page.mapBounds.Y, 0f)
             * Matrix.CreateScale(state.MapScale, state.MapScale, 1f)
             * Matrix.CreateTranslation(state.MapOffset.X, state.MapOffset.Y, 0f);
    }

    private static bool MapPage_ReceiveLeftClick_Prefix(MapPage __instance, int x, int y)
    {
        try
        {
            var state = EnsureMapState(__instance);

            // Tap the Remapping Ridgeside Village inset directly on the Valley map (read dynamically from mapAreas, zero hardcoding)
            if (_rsvAvailable && _rsvWorldMapOpen != null && __instance.mapRegion?.Id == "Valley" && state.MapClipRect.Contains(x, y))
            {
                Rectangle rsvInsetArea = GetRsvInsetMapPixelArea(__instance);
                if (!rsvInsetArea.IsEmpty)
                {
                    Matrix inv = Matrix.Invert(GetTransform(__instance, state));
                    Vector3 mapPt = Vector3.Transform(new Vector3(x, y, 0f), inv);
                    int px = (int)(mapPt.X - __instance.mapBounds.X);
                    int py = (int)(mapPt.Y - __instance.mapBounds.Y);
                    if (rsvInsetArea.Contains(px, py))
                    {
                        Game1.playSound("bigSelect");
                        _rsvWorldMapOpen.Invoke(null, new object[] { Game1.activeClickableMenu });
                        return false;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            ModEntry.SMonitor.LogOnce($"MapPage_ReceiveLeftClick_Prefix error: {ex}", LogLevel.Warn);
        }
        return true;
    }

    private static void MapPage_Selection_Postfix(MapPage __instance, int x, int y)
    {
        try
        {
            var state = EnsureMapState(__instance);
            state.SelectedNpcs.Clear();

            if (!state.MapClipRect.Contains(x, y))
                return;

            Matrix inv = Matrix.Invert(GetTransform(__instance, state));
            Vector3 mapPt = Vector3.Transform(new Vector3(x, y, 0f), inv);
            float tapMapX = mapPt.X - __instance.mapBounds.X;
            float tapMapY = mapPt.Y - __instance.mapBounds.Y;

            PopulateSelectedNpcs(__instance, state, tapMapX, tapMapY);
        }
        catch (Exception ex)
        {
            ModEntry.SMonitor.LogOnce($"MapPage_Selection_Postfix error: {ex}", LogLevel.Warn);
        }
    }

    private static void PopulateSelectedNpcs(MapPage page, MobileMapState state, float tapMapX, float tapMapY)
    {
        if (_modMapPageType == null || !_modMapPageType.IsInstanceOfType(page) || _npcMarkersProp == null)
            return;

        if (_npcMarkersProp.GetValue(page) is not IDictionary markers)
            return;

        string regionId = page.mapRegion?.Id ?? "Valley";
        var matchedLocs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new Dictionary<string, NpcSidebarEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (DictionaryEntry de in markers)
        {
            string key = de.Key?.ToString() ?? "";
            object? marker = de.Value;
            if (marker == null)
                continue;

            string? mRegion = _markerRegionId?.GetValue(marker) as string;
            if (!string.Equals(mRegion, regionId, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isHidden = _markerIsHidden != null && (bool)(_markerIsHidden.GetValue(marker) ?? false);
            if (isHidden)
                continue;

            int mx = _markerWorldMapX != null ? (int)(_markerWorldMapX.GetValue(marker) ?? -9999) : -9999;
            int my = _markerWorldMapY != null ? (int)(_markerWorldMapY.GetValue(marker) ?? -9999) : -9999;

            float dx = Math.Abs(tapMapX - mx);
            float dy = Math.Abs(tapMapY - my);
            if (dx <= 34f && dy <= 34f)
            {
                string displayName = (_markerDisplayName?.GetValue(marker) as string) ?? key;
                string? locName = _markerLocationName?.GetValue(marker) as string;
                Texture2D? sprite = _markerSprite?.GetValue(marker) as Texture2D;
                Rectangle srcRect = _markerGetSourceRect != null ? (Rectangle)(_markerGetSourceRect.Invoke(marker, null) ?? Rectangle.Empty) : Rectangle.Empty;
                bool isBirthday = _markerIsBirthday != null && (bool)(_markerIsBirthday.GetValue(marker) ?? false);
                bool hasQuest = _markerHasQuest != null && (bool)(_markerHasQuest.GetValue(marker) ?? false);

                entries[key] = new NpcSidebarEntry
                {
                    DisplayName = displayName,
                    Sprite = sprite,
                    SourceRect = srcRect,
                    IsBirthday = isBirthday,
                    HasQuest = hasQuest,
                    IsIndoors = locName != null && Game1.getLocationFromName(locName)?.IsOutdoors == false
                };

                if (!string.IsNullOrEmpty(locName) && Game1.getLocationFromName(locName)?.IsOutdoors == false)
                {
                    matchedLocs.Add(locName);
                }
            }
        }

        // Include co-occupants in the same indoor building
        if (matchedLocs.Count > 0)
        {
            foreach (DictionaryEntry de in markers)
            {
                string key = de.Key?.ToString() ?? "";
                if (entries.ContainsKey(key) || de.Value == null)
                    continue;

                bool isHidden = _markerIsHidden != null && (bool)(_markerIsHidden.GetValue(de.Value) ?? false);
                if (isHidden)
                    continue;

                string? locName = _markerLocationName?.GetValue(de.Value) as string;
                if (locName != null && matchedLocs.Contains(locName))
                {
                    string displayName = (_markerDisplayName?.GetValue(de.Value) as string) ?? key;
                    Texture2D? sprite = _markerSprite?.GetValue(de.Value) as Texture2D;
                    Rectangle srcRect = _markerGetSourceRect != null ? (Rectangle)(_markerGetSourceRect.Invoke(de.Value, null) ?? Rectangle.Empty) : Rectangle.Empty;
                    bool isBirthday = _markerIsBirthday != null && (bool)(_markerIsBirthday.GetValue(de.Value) ?? false);
                    bool hasQuest = _markerHasQuest != null && (bool)(_markerHasQuest.GetValue(de.Value) ?? false);

                    entries[key] = new NpcSidebarEntry
                    {
                        DisplayName = displayName,
                        Sprite = sprite,
                        SourceRect = srcRect,
                        IsBirthday = isBirthday,
                        HasQuest = hasQuest,
                        IsIndoors = true
                    };
                }
            }
        }

        state.SelectedNpcs = entries.Values.OrderBy(e => e.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static int CountVisibleNpcs(MapPage page)
    {
        if (_modMapPageType == null || !_modMapPageType.IsInstanceOfType(page) || _npcMarkersProp == null)
            return 0;

        if (_npcMarkersProp.GetValue(page) is not IDictionary markers)
            return 0;

        string regionId = page.mapRegion?.Id ?? "Valley";
        int count = 0;
        foreach (DictionaryEntry de in markers)
        {
            if (de.Value == null) continue;
            string? mRegion = _markerRegionId?.GetValue(de.Value) as string;
            if (!string.Equals(mRegion, regionId, StringComparison.OrdinalIgnoreCase)) continue;
            bool isHidden = _markerIsHidden != null && (bool)(_markerIsHidden.GetValue(de.Value) ?? false);
            if (!isHidden) count++;
        }
        return count;
    }

    private static Rectangle GetRsvInsetMapPixelArea(MapPage page)
    {
        if (page.mapAreas == null)
            return Rectangle.Empty;

        foreach (var area in page.mapAreas)
        {
            if (area?.Id != null && area.Id.Contains("RidgesideVillageIcone", StringComparison.OrdinalIgnoreCase))
            {
                Rectangle raw = area.Data.PixelArea;
                if (raw.Width > 0 && raw.Height > 0)
                {
                    return new Rectangle(raw.X * 4, raw.Y * 4, raw.Width * 4, raw.Height * 4);
                }
            }
        }
        return Rectangle.Empty;
    }

    private static bool MapPage_Draw_Prefix(MapPage __instance, SpriteBatch b)
    {
        try
        {
            var state = EnsureMapState(__instance);
            state.TotalVisibleNpcs = CountVisibleNpcs(__instance);

            // 1. Full wooden frame + clean vertical divider
            IClickableMenu.drawTextureBox(b, __instance.xPositionOnScreen, __instance.yPositionOnScreen, __instance.width, __instance.height, Color.White);
            DrawMobileVerticalPartitionMethod?.Invoke(__instance, new object[] { b, state.InfoX - 12, __instance.yPositionOnScreen - 4, __instance.height + 8, false });

            // 2. Draw map & NPC markers strictly clipped inside the inner map viewport (prevents top-tab overlap & bleeding portraits)
            b.End();
            Rectangle prevScissor = b.GraphicsDevice.ScissorRectangle;
            Rectangle safeScissor = Rectangle.Intersect(b.GraphicsDevice.Viewport.Bounds, state.MapClipRect);
            b.GraphicsDevice.ScissorRectangle = safeScissor;
            b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, ScissorRasterizer, null, GetTransform(__instance, state));
            __instance.drawMap(b);
            __instance.drawMiniPortraits(b);
            b.End();
            b.GraphicsDevice.ScissorRectangle = prevScissor;
            b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

            // 3. Draw current location scroll banner cleanly centered at bottom of map panel
            if (!string.IsNullOrEmpty(__instance.scrollText))
            {
                int centerX = state.MapClipRect.X + state.MapClipRect.Width / 2;
                int scrollY = Math.Min(__instance.yPositionOnScreen + __instance.height - 76, state.MapClipRect.Bottom - 62);
                SpriteText.drawStringWithScrollCenteredAt(b, __instance.scrollText, centerX, scrollY);
            }

            // 4. Draw our redesigned Mobile Right Sidebar (never blank!)
            DrawMobileSidebar(__instance, state, b);
            return false;
        }
        catch (Exception ex)
        {
            ModEntry.SMonitor.LogOnce($"MapPage_Draw_Prefix error: {ex}", LogLevel.Error);
            return true;
        }
    }

    private static void DrawMobileSidebar(MapPage page, MobileMapState state, SpriteBatch b)
    {
        int x = state.InfoX + 18;
        int w = state.InfoWidth - 36;
        int curY = page.yPositionOnScreen + 28;
        int bottomLimit = page.yPositionOnScreen + page.height - 24;

        string header = (InfoHeaderField?.GetValue(page) as string) ?? "";
        string body = (InfoBodyField?.GetValue(page) as string) ?? "";
        bool hasSelection = !string.IsNullOrEmpty(page.hoverText) || state.SelectedNpcs.Count > 0;

        if (!hasSelection)
        {
            string title = page.mapRegion?.Id == "Valley" ? "Stardew Valley" : (page.mapRegion?.Id ?? "World Map");
            Utility.drawTextWithShadow(b, title, Game1.dialogueFont, new Vector2(x, curY), Game1.textColor);
            curY += (int)Game1.dialogueFont.MeasureString(title).Y + 10;

            b.Draw(Game1.staminaRect, new Rectangle(x, curY, w, 3), new Color(185, 114, 59));
            curY += 16;

            if (!string.IsNullOrEmpty(page.scrollText))
            {
                string locLabel = "Current Location:";
                b.DrawString(Game1.smallFont, locLabel, new Vector2(x, curY), Game1.textColor * 0.7f);
                curY += (int)Game1.smallFont.MeasureString(locLabel).Y + 4;
                string wrappedLoc = Game1.parseText(page.scrollText, Game1.smallFont, w);
                Utility.drawTextWithShadow(b, wrappedLoc, Game1.smallFont, new Vector2(x, curY), Game1.textColor);
                curY += (int)Game1.smallFont.MeasureString(wrappedLoc).Y + 18;
            }

            if (state.TotalVisibleNpcs > 0)
            {
                string npcCount = $"Villagers shown: {state.TotalVisibleNpcs}";
                b.DrawString(Game1.smallFont, npcCount, new Vector2(x, curY), Game1.textColor * 0.85f);
                curY += (int)Game1.smallFont.MeasureString(npcCount).Y + 16;
            }

            string hint = Game1.parseText("Tap any place or villager on the map to see details.", Game1.smallFont, w);
            b.DrawString(Game1.smallFont, hint, new Vector2(x, curY), Game1.textColor * 0.65f);
        }
        else
        {
            if (!string.IsNullOrEmpty(header))
            {
                string wrappedHeader = Game1.parseText(header, Game1.dialogueFont, w);
                Utility.drawTextWithShadow(b, wrappedHeader, Game1.dialogueFont, new Vector2(x, curY), Game1.textColor);
                curY += (int)Game1.dialogueFont.MeasureString(wrappedHeader).Y + 8;
                b.Draw(Game1.staminaRect, new Rectangle(x, curY, w, 3), new Color(185, 114, 59));
                curY += 12;
            }

            if (!string.IsNullOrEmpty(body))
            {
                string wrappedBody = Game1.parseText(body, Game1.smallFont, w);
                Utility.drawTextWithShadow(b, wrappedBody, Game1.smallFont, new Vector2(x, curY), Game1.textColor);
                curY += (int)Game1.smallFont.MeasureString(wrappedBody).Y + 14;
            }

            if (state.SelectedNpcs.Count > 0 && curY + 48 < bottomLimit)
            {
                string npcHeader = state.SelectedNpcs.Count == 1 ? "Villager:" : $"Villagers ({state.SelectedNpcs.Count}):";
                b.DrawString(Game1.smallFont, npcHeader, new Vector2(x, curY), Game1.textColor * 0.75f);
                curY += (int)Game1.smallFont.MeasureString(npcHeader).Y + 8;

                int rowH = 44;
                foreach (var npc in state.SelectedNpcs)
                {
                    if (curY + rowH > bottomLimit)
                    {
                        b.DrawString(Game1.smallFont, "...", new Vector2(x + 8, curY), Game1.textColor * 0.7f);
                        break;
                    }

                    int textX = x;
                    if (npc.Sprite != null && !npc.SourceRect.IsEmpty)
                    {
                        b.Draw(npc.Sprite, new Rectangle(x, curY, 36, 36), npc.SourceRect, Color.White);
                        textX += 44;
                    }

                    string label = npc.DisplayName;
                    Utility.drawTextWithShadow(b, label, Game1.smallFont, new Vector2(textX, curY + 6), Game1.textColor);
                    int iconX = textX + (int)Game1.smallFont.MeasureString(label).X + 8;
                    if (npc.IsBirthday && iconX + 20 < x + w)
                    {
                        b.Draw(Game1.mouseCursors, new Vector2(iconX, curY + 8), new Rectangle(147, 412, 10, 11), Color.White, 0f, Vector2.Zero, 2f, SpriteEffects.None, 1f);
                        iconX += 24;
                    }
                    if (npc.HasQuest && iconX + 16 < x + w)
                    {
                        b.Draw(Game1.mouseCursors, new Vector2(iconX, curY + 6), new Rectangle(403, 496, 5, 14), Color.White, 0f, Vector2.Zero, 2f, SpriteEffects.None, 1f);
                    }
                    curY += rowH;
                }
            }
        }
    }

    // ==================== Responsive Ridgeside Village Full Map ====================
    private static void RsvWorldMap_Ctor_Postfix(IClickableMenu __instance)
    {
        try
        {
            if (_rsvImageField?.GetValue(__instance) is not Texture2D img)
                return;

            Vector2 origTopLeft = _rsvTopLeftField != null ? (Vector2)(_rsvTopLeftField.GetValue(__instance) ?? Vector2.Zero) : Vector2.Zero;
            int vpW = Game1.uiViewport.Width;
            int vpH = Game1.uiViewport.Height;

            // Leave space for bottom mobile info bar (64px) and side margins
            float maxW = vpW - 120f;
            float maxH = vpH - 110f;
            float scale = Math.Min(5f, Math.Min(maxW / img.Width, maxH / img.Height));
            int drawW = (int)(img.Width * scale);
            int drawH = (int)(img.Height * scale);
            int left = (vpW - drawW) / 2;
            int top = Math.Max(20, (vpH - 64 - drawH) / 2);

            var rsvState = new MobileRsvState
            {
                OrigTopLeft = origTopLeft,
                MobileTopLeft = new Vector2(left, top),
                MobileScale = scale,
                MobileMapRect = new Rectangle(left, top, drawW, drawH)
            };
            RsvStates.Remove(__instance);
            RsvStates.Add(__instance, rsvState);

            __instance.xPositionOnScreen = left;
            __instance.yPositionOnScreen = top;
            __instance.width = drawW;
            __instance.height = drawH;
            if (__instance.upperRightCloseButton != null)
            {
                __instance.upperRightCloseButton.bounds = new Rectangle(vpW - 68 - Game1.xEdge, 0, 68, 68);
            }
        }
        catch (Exception ex)
        {
            ModEntry.SMonitor.LogOnce($"RsvWorldMap_Ctor_Postfix error: {ex}", LogLevel.Warn);
        }
    }

    private static Matrix GetRsvTransform(MobileRsvState s)
    {
        float ratio = s.MobileScale / 5f;
        return Matrix.CreateTranslation(-s.OrigTopLeft.X, -s.OrigTopLeft.Y, 0f)
             * Matrix.CreateScale(ratio, ratio, 1f)
             * Matrix.CreateTranslation(s.MobileTopLeft.X, s.MobileTopLeft.Y, 0f);
    }

    private static bool RsvWorldMap_ReceiveLeftClick_Prefix(IClickableMenu __instance, int x, int y)
    {
        if (__instance.GetType() != _rsvWorldMapType)
            return true;
        try
        {
            if (__instance.upperRightCloseButton != null && __instance.upperRightCloseButton.containsPoint(x, y))
            {
                Game1.playSound("bigDeSelect");
                __instance.exitThisMenu();
                return false;
            }

            if (!RsvStates.TryGetValue(__instance, out var s))
                return true;

            if (!s.MobileMapRect.Contains(x, y))
            {
                Game1.playSound("bigDeSelect");
                __instance.exitThisMenu();
                return false;
            }

            // Convert mobile tap to RSV's native 5x coordinate space
            Matrix inv = Matrix.Invert(GetRsvTransform(s));
            Vector3 p5 = Vector3.Transform(new Vector3(x, y, 0f), inv);

            var parts = new List<string>();
            // Check tapped NPCs
            object? npcLocData = _rsvNpcLocDataField?.GetValue(__instance);
            if (npcLocData != null)
            {
                var markersField = AccessTools.Field(npcLocData.GetType(), "NPCMarkers");
                if (markersField?.GetValue(npcLocData) is IEnumerable npcList)
                {
                    var names = new List<string>();
                    foreach (object m in npcList)
                    {
                        var posField = AccessTools.Field(m.GetType(), "MapPosition");
                        var dispField = AccessTools.Field(m.GetType(), "DisplayName");
                        if (posField == null || dispField == null) continue;
                        Vector2 mpos = (Vector2)(posField.GetValue(m) ?? Vector2.Zero);
                        if (Math.Abs(mpos.X - (p5.X - 16f)) < 36f && Math.Abs(mpos.Y - (p5.Y - 16f)) < 36f)
                        {
                            string? dn = dispField.GetValue(m) as string;
                            if (!string.IsNullOrEmpty(dn)) names.Add(dn);
                        }
                    }
                    if (names.Count > 0)
                        parts.Add(string.Join(", ", names.Distinct()));
                }
            }

            // Check tapped MapLocation
            object? mapData = _rsvMapDataField?.GetValue(__instance);
            if (mapData != null)
            {
                var locsField = AccessTools.Field(mapData.GetType(), "Locations");
                if (locsField?.GetValue(mapData) is IDictionary locs)
                {
                    int localX = (int)(p5.X - s.OrigTopLeft.X);
                    int localY = (int)(p5.Y - s.OrigTopLeft.Y);
                    foreach (DictionaryEntry de in locs)
                    {
                        object? loc = de.Value;
                        if (loc == null) continue;
                        var rectField = AccessTools.Field(loc.GetType(), "AreaRect");
                        var textField = AccessTools.Field(loc.GetType(), "Text");
                        if (rectField == null || textField == null) continue;
                        Rectangle rect = (Rectangle)(rectField.GetValue(loc) ?? Rectangle.Empty);
                        if (rect.Contains(localX, localY))
                        {
                            string? txt = textField.GetValue(loc) as string;
                            if (!string.IsNullOrEmpty(txt))
                            {
                                parts.Insert(0, txt.Replace("\n", " - "));
                            }
                            break;
                        }
                    }
                }
            }

            s.SelectedInfo = string.Join(" | ", parts);
            Game1.playSound("smallSelect");
            return false;
        }
        catch (Exception ex)
        {
            ModEntry.SMonitor.LogOnce($"RsvWorldMap_ReceiveLeftClick_Prefix error: {ex}", LogLevel.Warn);
            return true;
        }
    }

    private static bool RsvWorldMap_Draw_Prefix(IClickableMenu __instance, SpriteBatch b)
    {
        try
        {
            if (!RsvStates.TryGetValue(__instance, out var s))
                return true;
            if (_rsvImageField?.GetValue(__instance) is not Texture2D img)
                return true;

            // Darken backdrop
            b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.72f);

            // Wooden frame around scaled Ridgeside map
            Game1.DrawBox(s.MobileMapRect.X, s.MobileMapRect.Y, s.MobileMapRect.Width, s.MobileMapRect.Height);
            b.Draw(img, s.MobileTopLeft, null, Color.White, 0f, Vector2.Zero, s.MobileScale, SpriteEffects.None, 0.9f);

            // Draw RSV NPC markers & farmer marker using exact scaled matrix transform
            b.End();
            b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, GetRsvTransform(s));
            object? npcLocData = _rsvNpcLocDataField?.GetValue(__instance);
            if (npcLocData != null)
            {
                var markersField = AccessTools.Field(npcLocData.GetType(), "NPCMarkers");
                if (markersField?.GetValue(npcLocData) is IEnumerable npcList)
                {
                    MethodInfo? drawMethod = null;
                    foreach (object m in npcList)
                    {
                        drawMethod ??= AccessTools.Method(m.GetType(), "draw", new[] { typeof(SpriteBatch) });
                        drawMethod?.Invoke(m, new object[] { b });
                    }
                }
            }
            object? farmerMarker = _rsvFarmerMarkerField?.GetValue(__instance);
            if (farmerMarker != null)
            {
                var posField = AccessTools.Field(farmerMarker.GetType(), "MapPosition");
                if (posField != null)
                {
                    Vector2 fpos = (Vector2)(posField.GetValue(farmerMarker) ?? Vector2.Zero);
                    Game1.player.FarmerRenderer.drawMiniPortrat(b, fpos, 0.5f, 2f, 2, Game1.player, 1f);
                }
            }
            b.End();
            b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

            // Bottom mobile info bar
            int barW = Math.Min(Game1.uiViewport.Width - 64, Math.Max(s.MobileMapRect.Width, 600));
            int barH = 54;
            int barX = (Game1.uiViewport.Width - barW) / 2;
            int barY = Math.Min(Game1.uiViewport.Height - barH - 8, s.MobileMapRect.Bottom + 12);
            IClickableMenu.drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 320, 60, 60), barX, barY, barW, barH, Color.White);
            string display = string.IsNullOrEmpty(s.SelectedInfo) ? "Ridgeside Village — Tap map for details" : s.SelectedInfo;
            Vector2 dsz = Game1.smallFont.MeasureString(display);
            Utility.drawTextWithShadow(b, display, Game1.smallFont, new Vector2(barX + (barW - dsz.X) / 2f, barY + (barH - dsz.Y) / 2f + 2f), Game1.textColor);

            // Native Android top-right [X] close button
            if (__instance.upperRightCloseButton != null)
            {
                __instance.upperRightCloseButton.bounds = new Rectangle(Game1.uiViewport.Width - 68 - Game1.xEdge, 0, 68, 68);
                __instance.upperRightCloseButton.draw(b);
            }
            return false;
        }
        catch (Exception ex)
        {
            ModEntry.SMonitor.LogOnce($"RsvWorldMap_Draw_Prefix error: {ex}", LogLevel.Error);
            return true;
        }
    }
}
