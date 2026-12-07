using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave.Lib.SaveDataExtras.Location
{
    public class MineShaftExtra : GameLocationExtra
    {
        public int Lifespan;
        public bool ElevatorShouldDing;
        public string MapImageSource;
        public int NetMineLevel;
        public int NetStonesLeftOnThisLevel;
        public Vector2 NetTileBeneathLadder;
        public Vector2 NetTileBeneathElevator;
        public Point CalicoStatueSpot;
        public Point RecentlyActivatedCalicoStatue;
        public Point NetElevatorLightSpot;
        public bool NetIsSlimeArea;
        public bool NetIsMonsterArea;
        public bool NetIsTreasureRoom;
        public bool NetIsDinoArea;
        public bool NetIsQuarryArea;
        public bool NetAmbientFog;
        public Color NetLighting;
        public Color NetFogColor;
        public Dictionary<Vector2, bool> CreateLadderAtEvent;
        public Dictionary<Vector2, bool> CreateLadderDownEvent; //Helper.Data.ReadSaveData would complain if was Point
        public bool RainbowLights;
        public bool IsLightingDark;
    }
}
