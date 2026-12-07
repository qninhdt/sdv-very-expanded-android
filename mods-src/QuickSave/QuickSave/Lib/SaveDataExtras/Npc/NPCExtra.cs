using Microsoft.Xna.Framework;
using StardewValley.Pathfinding;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave.Lib.SaveDataExtras.Npc
{
    public class NPCExtra
    {
        public string Location;
        public Vector2 LastPosition;
        public Vector2 Position;
        public int FacingDirection;
        public bool UpdatedDialogueYet;

        //*Pathfinding
        public PathFindControllerExtra? TemporaryController;
        public PathFindControllerExtra? PathFindController;
        public string ScheduleKey;
        public int LastAttemptedSchedule;
        public Dictionary<int, SchedulePathDescription> Schedule;
        public List<SchedulePathDescription> QueuedSchedulePaths;
        public float CurrentScheduleDelay;
        public SchedulePathDescription DirectionsToNewLocation;
        public string StartedEndOfRouteBehavior;
        public Point PreviousEndPoint;
        public bool IsCharging;
        public bool FarmerPassesThrough;
        public bool Swimming;

        //*SquareWalking
        public bool IsWalkingInSquare;
        public int LengthOfWalkingSquareX;
        public int LengthOfWalkingSquareY;
        public int SquarePauseAccumulation;
        public int SquarePauseTotal;
        public int SquarePauseOffset;
        public Rectangle LastCrossroad;
        public Vector2 NextSquarePosition;

        //*Moving
        public bool MoveUp;
        public bool MoveRight;
        public bool MoveDown;
        public bool MoveLeft;
        public bool FreezeMotion;
        public int Speed;
        public bool IgnoreMovementAnimations;

        //*Sprite
        public int SpriteWidth;
        public int SpriteHeight;
        public string? LoadedSpriteTexture = null;
        public Rectangle SpriteSourceRectangle;
        public bool SpriteIgnoreStopAnimation;

        public bool HasBeenKissedToday;
        public bool ShouldSayMarriageDialogue;
        public bool ShouldWearIslandAttire;
        public bool HideShadow;

    }
}
