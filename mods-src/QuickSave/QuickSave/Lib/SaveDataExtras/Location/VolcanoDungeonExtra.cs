using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave.Lib.SaveDataExtras.Location
{
    public class VolcanoDungeonExtra : GameLocationExtra
    {
        public Dictionary<Vector2, bool> CooledLavaTiles;
        public int GenerationSeed;
        public int LayoutIndex;
        public string Characters;
        public Dictionary<Vector2, string> Objects = new();
    }

}
