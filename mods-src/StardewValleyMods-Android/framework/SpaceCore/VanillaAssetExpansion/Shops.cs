using System;
using System.Collections.Generic;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace SpaceCore.VanillaAssetExpansion
{
    public class ShopExtensionData
    {
        public enum TabType
        {
            None,
            FurnitureCatalogue,
            Catalogue,
            Custom,
        }

        public TabType Tabs { get; set; } = TabType.None;

        public class CustomTab
        {
            public string Id { get; set; }
            public string IconTexture { get; set; }
            public Rectangle IconRect { get; set; }
            public string FilterCondition { get; set; } = "TRUE";
        }
        public List<CustomTab> CustomTabs { get; set; } = new List<CustomTab>();
    }

    [HarmonyPatch(typeof(ShopMenu), nameof(ShopMenu.setUpStoreForContext))]
    public static class ShopMenuSetupTabsPatch
    {
        public static void Postfix(ShopMenu __instance)
        {
            // Android ShopMenu does not use desktop ShopTabClickableTextureComponent / Use*Tabs APIs.
            _ = __instance;
        }
    }
}
