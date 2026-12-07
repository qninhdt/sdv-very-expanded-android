using HarmonyLib;
using StardewValley.Menus;

namespace AndroidUIFixes.Patches;

internal static class GameMenuTabPatch
{
    public static void Apply(Harmony harmony)
    {
        var drawTab = AccessTools.Method(typeof(GameMenu), "drawTab");
        if (drawTab != null)
        {
            harmony.Patch(drawTab, prefix: new HarmonyMethod(typeof(GameMenuTabPatch), nameof(DrawTab_Prefix)));
        }
    }

    // Vanilla Android GameMenu passes `leftSmooth: currentTab == 0 || currentTab == 5`.
    // Tab 5 is now Animals (in the middle of the tab bar), so leftSmooth=true skips the left
    // curved connector and leaves an unnatural vertical cut into the page.
    private static void DrawTab_Prefix(GameMenu __instance, bool isSelected, ref bool leftSmooth)
    {
        if (isSelected && leftSmooth && __instance.currentTab != GameMenu.inventoryTab)
        {
            leftSmooth = false;
        }
    }
}
