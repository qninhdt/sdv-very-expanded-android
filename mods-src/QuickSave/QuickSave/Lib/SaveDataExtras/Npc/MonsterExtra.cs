using Microsoft.Xna.Framework;
using StardewValley.Monsters;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static StardewValley.Monsters.Ghost;

namespace QuickSave.Lib.SaveDataExtras.Npc
{
    public class MonsterExtra : NPCExtra
    {
        public int MaxHealth;
        public int Health;
        public int DamageToFarmer;
        public int Sliperiness;
        public int Resilience;
        public int ExperienceGained;
        public double Jitteriness;
        public double MissCHance;
        public bool IsGlider;
        public bool MineMonster;
        public bool HasSpecialItem;
        public List<string> ObjectsToDrop;
        public int StunTime;
        public bool FocusedOnFarmer;
        public bool WildernessFarmMonster;
        public bool IsHardModeMonster;

        public bool Bug_IsArmored;

        public int Bat_WasHitCounter;
        public bool Bat_TurningRight;
        public bool Bat_SeenPlayer;
        public bool Bat_CursedDoll;
        public bool Bat_HauntedSkull;
        public bool Bat_MagmaSprite;
        public bool Bat_CanLunge;

        public Color BigSlime_Color;
        public string BigSlime_HeldItem;

        public int Ghost_CurrentState;
        public GhostVariant Ghost_Variant;

        public bool Slime_Prismatic;

        public bool Grub_Pupating;
        public float Grub_TargetRotation;

        public LavaLurk.State LavaLurk_CurrentState;
        public float LavaLurk_StateTimer;

        public Color MetalHead_Color;

        public int Mummy_ReviveTimer;

        public bool RockCrab_ShellGone;
        public int RockCrab_ShellHealth;
        public bool RockCrab_IsStickBug;

        public int Serpent_SegmentCount;

        public bool Skeleton_IsMage;

        public int Spiker_TargetDirection;
        public bool Spiker_Moving;
        public float Spiker_NextMoveCheck;
    }
}
