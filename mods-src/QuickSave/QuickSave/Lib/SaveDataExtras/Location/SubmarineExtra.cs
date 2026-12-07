using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave.Lib.SaveDataExtras.Location
{
    public class SubmarineExtra : GameLocationExtra
    {
        public bool Submerged;
        public bool Ascending;
        public float CurtainMovement;
        public float CurtainOpenPercent;
        public float SubmergeTimer;
        public Color AmbientLightTargetColor;
        public bool HasLitSubmergeLight;
        public bool HasLitAscendingLight;
        public bool DoneUntilReset;
        public bool LocalAscending;
    }
}
