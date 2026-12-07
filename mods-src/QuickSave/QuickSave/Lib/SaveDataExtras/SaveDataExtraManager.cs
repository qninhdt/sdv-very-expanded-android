using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buffs;
using StardewValley.Pathfinding;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using StardewModdingAPI;
using static QuickSave.ModEntry;
using StardewValley.Characters;
using StardewValley.Locations;
using Netcode;

namespace QuickSave.Lib.SaveDataExtras
{
    internal partial class SaveDataExtraManager
    {
        public const string ModId = "DLX.QuickSave";
        public const string QuicksaveExtraName = ModId + "_ExtraData";
        public const string Guid_ModData = ModId + "_Guid";

        public static GameStateExtra CreateSaveDataExtras()
        {
            var ret = new GameStateExtra();

            ret.TimeOfDay = Game1.timeOfDay;
            ret.GameTime = Game1.currentGameTime;

            SaveNetWorldStateData(ret.NetWorldState);
            SaveFarmerData(ret);
            SaveNPCData(ret);
            SaveGameLocationData(ret);
            SaveShippingBinData(ret);

            return ret;
        }

        public static void LoadSaveDataExtras(out GameStateExtra? extraData)
        {
            extraData = Helper.Data.ReadSaveData<GameStateExtra>(QuicksaveExtraName);
            Helper.Data.WriteSaveData<GameStateExtra>(QuicksaveExtraName, null);
            if (extraData is null) {
                Monitor.Log("Quicksave didn't contain essential ExtraData", LogLevel.Error);
                return;
            }

            Game1.currentGameTime = extraData.GameTime;
            Game1.timeOfDay = extraData.TimeOfDay;

            ApplyNetWorldStateData(extraData.NetWorldState);
            ApplyFarmerData(extraData);
            ApplyGameLocationData(extraData);
            ApplyNPCData(extraData);
            ApplyShippingBinData(extraData);
        }
    }
}
