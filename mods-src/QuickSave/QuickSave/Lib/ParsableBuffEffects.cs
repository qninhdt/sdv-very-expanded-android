using Netcode;
using StardewValley.Buffs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static QuickSave.ModEntry;

namespace QuickSave.Lib
{
    public sealed class ParsableBuffEffect
    {
        public float CombatLevel;
        public float FarmingLevel;
        public float FishingLevel;
        public float MiningLevel;
        public float LuckLevel;
        public float ForagingLevel;
        public float MaxStamina;
        public float MagneticRadius;
        public float Speed;
        public float Defense;
        public float Attack;
        public float Immunity;
        public float AttackMultiplier;
        public float KnockbackMultiplier;
        public float WeaponSpeedMultiplier;
        public float CriticalChanceMultiplier;
        public float CriticalPowerMultiplier;
        public float WeaponPrecisionMultiplier;

        public ParsableBuffEffect() { }
        public ParsableBuffEffect(BuffEffects effect)
        {
            CombatLevel = effect.CombatLevel.Value;
            FarmingLevel = effect.FarmingLevel.Value;
            FishingLevel = effect.FishingLevel.Value;
            MiningLevel = effect.MiningLevel.Value;
            LuckLevel = effect.LuckLevel.Value;
            ForagingLevel = effect.ForagingLevel.Value;
            MaxStamina = effect.MaxStamina.Value;
            MagneticRadius = effect.MagneticRadius.Value;
            Speed = effect.Speed.Value;
            Defense = effect.Defense.Value;
            Attack = effect.Attack.Value;
            Immunity = effect.Immunity.Value;
            AttackMultiplier = effect.AttackMultiplier.Value;
            KnockbackMultiplier = effect.KnockbackMultiplier.Value;
            WeaponSpeedMultiplier = effect.WeaponSpeedMultiplier.Value;
            CriticalChanceMultiplier = effect.CriticalChanceMultiplier.Value;
            CriticalPowerMultiplier = effect.CriticalPowerMultiplier.Value;
            WeaponPrecisionMultiplier = effect.WeaponPrecisionMultiplier.Value;
        }

        public static explicit operator BuffEffects(ParsableBuffEffect parsable)
        {
            var ret = new BuffEffects();

            //var additiveFields = Helper.Reflection.GetField<NetFloat[]>(effect, "AdditiveFields");
            //additiveFields.SetValue(new NetFloat[12]
            //{
            //ret.FarmingLevel, ret.FishingLevel, ret.MiningLevel, ret.LuckLevel, ret.ForagingLevel, this.MaxStamina, this.MagneticRadius, this.Speed, this.Defense, this.Attack,
            //this.CombatLevel, this.Immunity
            //};
            //this.MultiplicativeFields = new NetFloat[6] { this.AttackMultiplier, this.KnockbackMultiplier, this.WeaponSpeedMultiplier, this.CriticalChanceMultiplier, this.CriticalPowerMultiplier, this.WeaponPrecisionMultiplier };

            ret.CombatLevel.Set(parsable.CombatLevel);
            ret.FarmingLevel.Set(parsable.FarmingLevel);
            ret.FishingLevel.Set(parsable.FishingLevel);
            ret.MiningLevel.Set(parsable.MiningLevel);
            ret.LuckLevel.Set(parsable.LuckLevel);
            ret.ForagingLevel.Set(parsable.ForagingLevel);
            ret.MaxStamina.Set(parsable.MaxStamina);
            ret.MagneticRadius.Set(parsable.MagneticRadius);
            ret.Speed.Set(parsable.Speed);
            ret.Defense.Set(parsable.Defense);
            ret.Attack.Set(parsable.Attack);
            ret.Immunity.Set(parsable.Immunity);
            ret.AttackMultiplier.Set(parsable.AttackMultiplier);
            ret.KnockbackMultiplier.Set(parsable.KnockbackMultiplier);
            ret.WeaponSpeedMultiplier.Set(parsable.WeaponSpeedMultiplier);
            ret.CriticalChanceMultiplier.Set(parsable.CriticalChanceMultiplier);
            ret.CriticalPowerMultiplier.Set(parsable.CriticalPowerMultiplier);
            ret.WeaponPrecisionMultiplier.Set(parsable.WeaponPrecisionMultiplier);

            return ret;
        }
    }
}
