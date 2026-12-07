using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave.Lib.SaveDataExtras.Npc
{
    public class FarmerExtra
    {
        public string Location;
        public Vector2 Position;
        public int FacingDirection;
        public int CurrentToolIndex;
        public Guid? Mount;

        public bool Swimming;
        public int SwimTimer;
        public bool BathingClothes;
        public bool CanOnlyWalk;

        public IDictionary<string, ParsableBuff> AppliedBuffs;
        public FarmerTeamExtra FarmerTeamExtra = new();
    }
}
