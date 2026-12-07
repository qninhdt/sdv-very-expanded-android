using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave.Lib.SaveDataExtras.Location
{
    public class InteriorDoorExtra
    {
        public bool IsOpen;

        public bool HadSprite;
        public Rectangle SourceRectangle;
        public bool Flipped;
        public bool AnimationPaused;

        public bool HadTile;
        public Dictionary<string, string> DoorTileProperties = new();
        public int DoorTileIndex = 0;
    }
}
