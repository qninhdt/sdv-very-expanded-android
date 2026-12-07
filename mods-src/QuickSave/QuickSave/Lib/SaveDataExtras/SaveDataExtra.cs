using Microsoft.Xna.Framework;
using Newtonsoft.Json;
using QuickSave.Lib.SaveDataExtras.Location;
using QuickSave.Lib.SaveDataExtras.Npc;
using StardewValley.Monsters;
using StardewValley.Pathfinding;
using System;
using System.Collections.Generic;
using static StardewValley.Monsters.Ghost;

namespace QuickSave.Lib.SaveDataExtras
{
    public class GameStateExtra
    {
        public NetWorldStateExtra NetWorldState = new();
        public GameTime GameTime;
        public int TimeOfDay;
        public Dictionary<long, FarmerExtra> Farmers = new();
        public Dictionary<string, NPCExtra> NPCs = new();
        public Dictionary<long, string> ShippingBins = new();

        public List<string> ActiveMines = new();
        public Dictionary<string, MineShaftExtra> Mines = new();

        public string ActiveVolcanoDungeons;
        public Dictionary<string, VolcanoDungeonExtra> VolcanoDungeons = new();

        [JsonProperty(ItemTypeNameHandling = TypeNameHandling.Auto)]
        public Dictionary<string, GameLocationExtra> GameLocations = new();
        public List<KeyValuePair<string, KeyValuePair<string, MonsterExtra>>> Monsters = new();
    }

    public class NetWorldStateExtra
    {
        public bool IsSubmarineLocked;
    }

    public class ObjectExtra
    {
        public int Container_Debris;
        public int Container_Health;
        public string Container_HitSound;
        public string Container_BreakSound;
        public Rectangle Container_BreakDebrisSource;
        public Rectangle Container_BreakDebrisSource2;
    }
}
