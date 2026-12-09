using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.GameData;
using StardewValley.Menus;

namespace AndroidUIFixes.Patches;

[HarmonyPatch]
internal static class LanguageMenuPatch
{
    internal const string VietnameseLanguageId = "ILoveFish.VietnameseTranslation";
    private const int VietnameseIndex = 1;
    private const int Padding = 16;
    private static readonly ConditionalWeakTable<LanguageSelectionMenu, VietnameseOption> Options = new();

    private sealed record VietnameseOption(ModLanguage Language, Texture2D Texture, Rectangle Clip);

    internal static ModLanguage? GetVietnameseLanguage()
        => DataLoader.AdditionalLanguages(Game1.content).Find(language => language.Id == VietnameseLanguageId);

    [HarmonyPatch(typeof(LanguageSelectionMenu), "SetupButtons")]
    [HarmonyPostfix]
    private static void AddVietnamese(LanguageSelectionMenu __instance, ref Rectangle ___mainBox,
        int ___buttonHeight, ref MobileScrollbox ___scrollArea, ref MobileScrollbar ___newScrollbar, ref int ___currentItemIndex)
    {
        Options.Remove(__instance);
        var language = GetVietnameseLanguage();
        if (language is null)
            return;

        var texture = Game1.content.Load<Texture2D>(language.ButtonTexture);
        int buttonWidth = __instance.buttonWidth;
        int contentHeight = (__instance.languages.Count + 1) * ___buttonHeight;
        int height = Math.Min(Game1.uiViewport.Height, contentHeight + Padding * 2);
        int scrollWidth = contentHeight > height - Padding * 2 ? 24 : 0;
        int width = buttonWidth + Padding * 2 + scrollWidth;
        ___mainBox = new Rectangle((Game1.uiViewport.Width - width) / 2,
            (Game1.uiViewport.Height - height) / 2, width, height);
        __instance.height = height;

        var clip = new Rectangle(___mainBox.X + Padding, ___mainBox.Y + Padding, buttonWidth, height - Padding * 2);
        if (scrollWidth > 0)
        {
            ___newScrollbar = new MobileScrollbar(___mainBox.X + buttonWidth, clip.Y, scrollWidth, height - 36, 0, 32);
            ___scrollArea = new MobileScrollbox(___mainBox.X, ___mainBox.Y, buttonWidth, height,
                contentHeight - clip.Height, clip, ___newScrollbar);
        }

        __instance.languages.Insert(VietnameseIndex,
            new ClickableComponent(Rectangle.Empty, language.Id));
        for (int i = 0; i < __instance.languages.Count; i++)
            __instance.languages[i].bounds = new Rectangle(clip.X, clip.Y + i * ___buttonHeight, buttonWidth, ___buttonHeight);

        Options.Add(__instance, new VietnameseOption(language, texture, clip));
        ___currentItemIndex = LocalizedContentManager.CurrentModLanguage?.Id == language.Id
            ? VietnameseIndex
            : ___currentItemIndex >= VietnameseIndex ? ___currentItemIndex + 1 : ___currentItemIndex;
        __instance.highlightLanguage(___currentItemIndex);
    }

    [HarmonyPatch(typeof(LanguageSelectionMenu), nameof(LanguageSelectionMenu.draw))]
    [HarmonyPostfix]
    private static void DrawVietnamese(LanguageSelectionMenu __instance, SpriteBatch b)
    {
        if (!Options.TryGetValue(__instance, out var option))
            return;

        var button = __instance.languages[VietnameseIndex];
        var visible = Rectangle.Intersect(button.bounds, option.Clip);
        if (visible.IsEmpty || visible.Height <= 0)
            return;

        // Mod language textures contain the normal and highlighted buttons in two rows.
        int frameHeight = option.Texture.Height / 2;
        int top = (visible.Top - button.bounds.Top) * frameHeight / button.bounds.Height;
        int bottom = (visible.Bottom - button.bounds.Top) * frameHeight / button.bounds.Height;
        if (bottom > top)
        {
            int frameY = button.label is null ? 0 : frameHeight;
            b.Draw(option.Texture, visible, new Rectangle(0, frameY + top, option.Texture.Width, bottom - top), Color.White);
        }
    }

    [HarmonyPatch(typeof(LanguageSelectionMenu), nameof(LanguageSelectionMenu.releaseLeftClick))]
    [HarmonyPrefix]
    private static bool PickVietnamese(LanguageSelectionMenu __instance, int x, int y, MobileScrollbox ___scrollArea)
    {
        if (!Options.TryGetValue(__instance, out var option)
            || !__instance.languages[VietnameseIndex].bounds.Contains(x, y))
            return true;

        if (option.Clip.Contains(x, y) && ___scrollArea?.havePanelScrolled != true)
            Select(__instance, option.Language);
        else
            ___scrollArea?.releaseLeftClick(x, y);

        return false;
    }

    [HarmonyPatch(typeof(LanguageSelectionMenu), nameof(LanguageSelectionMenu.receiveGamePadButton))]
    [HarmonyPrefix]
    private static bool PickVietnameseWithGamepad(LanguageSelectionMenu __instance, Buttons b, int ___currentItemIndex)
    {
        if (b != Buttons.A || ___currentItemIndex != VietnameseIndex || !Options.TryGetValue(__instance, out var option))
            return true;

        Select(__instance, option.Language);
        return false;
    }

    private static void Select(LanguageSelectionMenu menu, ModLanguage language)
    {
        Game1.playSound("select");
        LocalizedContentManager.SetModLanguage(language);
        menu.exitThisMenu();
    }
}
