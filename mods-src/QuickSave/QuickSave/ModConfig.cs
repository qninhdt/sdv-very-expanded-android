using StardewModdingAPI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave
{
    public class ModConfig
    {
        public SButton SaveButton { get; set; }
        public SButton LoadButton { get; set; }

        public bool FishingTrawlerCompatibilityEnabled { get; set; }
        public bool CustomCompanionsCompatibilityEnabled { get; set; }
        public bool CombatDroneCompatibilityEnabled { get; set; }
        public bool DeepWoodsCompatibilityEnabled { get; set; }
        public bool SpaceCoreCompatibilityEnabled { get; set; }
        public bool StardioCompatibilityEnabled { get; set; }
        public bool LittleNpcsCompatibilityEnabled { get; set; }
        public bool LoveOfCookingCompatibilityEnabled { get; set; }
        public bool JunimaticCompatibilityEnabled { get; set; }
        public bool CustomSpousePatioCompatibilityEnabled { get; set; }
        public bool DeluxeJournalCompatibilityEnabled { get; set; }
        public bool WeaponsOnDisplayCompatibilityEnabled { get; set; }
        public bool StarControlCompatibilityEnabled { get; set; }
        public bool BeePathsCompatibilityEnabled { get; set; }

        public ModConfig()
        {
            SaveButton = SButton.F5;
            LoadButton = SButton.F7;

            FishingTrawlerCompatibilityEnabled = true;
            CustomCompanionsCompatibilityEnabled = true;
            CombatDroneCompatibilityEnabled = true;
            DeepWoodsCompatibilityEnabled = true;
            SpaceCoreCompatibilityEnabled = true;
            StardioCompatibilityEnabled = true;
            LittleNpcsCompatibilityEnabled = true;
            LoveOfCookingCompatibilityEnabled = true;
            JunimaticCompatibilityEnabled = true;
            CustomSpousePatioCompatibilityEnabled = true;
            DeluxeJournalCompatibilityEnabled = true;
            WeaponsOnDisplayCompatibilityEnabled = true;
            StarControlCompatibilityEnabled = true;
            BeePathsCompatibilityEnabled = true;
        }
    }
}
