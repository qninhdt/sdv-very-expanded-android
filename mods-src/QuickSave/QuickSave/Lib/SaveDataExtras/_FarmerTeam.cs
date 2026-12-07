using HarmonyLib;
using StardewValley;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static QuickSave.ModEntry;

namespace QuickSave.Lib.SaveDataExtras
{
    internal class _FarmerTeam
    {
        public static bool DisableOnCalicoStatueEffectAdded;

        public static void Initialize()
        {
            var harmony = new Harmony(ModManifest.UniqueID);

            harmony.Patch(
               original: AccessTools.Method(typeof(FarmerTeam), "OnCalicoStatueEffectAdded"),
               prefix: new HarmonyMethod(typeof(_FarmerTeam), nameof(_FarmerTeam.OnCalicoStatueEffectAdded_Prefix))
            );
        }

        public static bool OnCalicoStatueEffectAdded_Prefix()
        {
            return !DisableOnCalicoStatueEffectAdded;
        }
    }
}
