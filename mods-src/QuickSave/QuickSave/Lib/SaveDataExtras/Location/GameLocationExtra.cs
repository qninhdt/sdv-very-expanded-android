using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Locations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave.Lib.SaveDataExtras.Location
{
    public class GameLocationExtra
    {
        public bool ForceViewportPlayerfollow; //TODO?
        public string MapPath;
        public Dictionary<Vector2, ObjectExtra> ObjectExtras = new();
        public List<KeyValuePair<Vector2, string>> FloatingItems = new();
        public Dictionary<Vector2, InteriorDoorExtra> InteriorDoors = new();
        public Vector2 FishSplashPoint;
        public int FishSplashPointTime;

        public static GameLocationExtra Create(GameLocation location)
        {
            if (location is Submarine)
                return new SubmarineExtra();
            else
                return new GameLocationExtra();
        }
    }
}
