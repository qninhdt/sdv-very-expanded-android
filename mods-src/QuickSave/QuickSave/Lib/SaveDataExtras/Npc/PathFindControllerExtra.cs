using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave.Lib.SaveDataExtras.Npc
{
    public class PathFindControllerExtra
    {
        public Stack<Point> PathToEndPoint;
        public int TimerSinceLastCheckPoint;
        public int PausedTimer;
        public bool NonDestructivePathing;
        public int FinalFacingDirection;
    }
}
