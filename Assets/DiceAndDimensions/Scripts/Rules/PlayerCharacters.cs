using System;
using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    public enum PlayerClass { Fighter, Wizard }

    public enum WeaponId { Dagger, Longsword, Greatsword }

    public sealed class WeaponDef
    {
        public WeaponId Id;
        public string NameRu;
        public DiceExpression Damage;
        public DamageType DamageType;
        public bool TwoHanded;
        public bool Light;
        public bool Finesse;
    }

    public static class Weapons
    {
        public static readonly WeaponDef Dagger = new WeaponDef
        {
            Id = WeaponId.Dagger, NameRu = "Кинжал", Damage = DiceExpression.D(1, 4),
            DamageType = DamageType.Piercing, Light = true, Finesse = true
        };

        public static readonly WeaponDef Longsword = new WeaponDef
        {
            Id = WeaponId.Longsword, NameRu = "Одноручный меч", Damage = DiceExpression.D(1, 8),
            DamageType = DamageType.Slashing
        };

        public static readonly WeaponDef Greatsword = new WeaponDef
        {
            Id = WeaponId.Greatsword, NameRu = "Двуручный меч", Damage = DiceExpression.D(2, 6),
            DamageType = DamageType.Slashing, TwoHanded = true
        };

        public static WeaponDef Get(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Dagger: return Dagger;
                case WeaponId.Longsword: return Longsword;
                default: return Greatsword;
            }
        }
    }

    public abstract class PlayerCharacter : Combatant
    {
        public const int MaxLevel = 5;
        public const float BadlyWoundedFraction = 0.3f;

        public int Level { get; private set; } = 1;
        public abstract PlayerClass Class { get; }

        public override int ProficiencyBonus => Level >= 5 ? 3 : 2;

        public bool IsBadlyWounded => Hp.Current > 0 && Hp.Fraction < BadlyWoundedFraction;

        protected abstract int HitDieSides { get; }
        protected abstract int HitPointModifier { get; }
        protected abstract bool IsSaveProficient(Ability ability);

        public override int SaveModifier(Ability ability)
        {
            return Abilities.Modifier(ability) + (IsSaveProficient(ability) ? ProficiencyBonus : 0);
        }

        public abstract int WeaponAbilityModifier(WeaponDef weapon);

        public virtual int WeaponCriticalThreshold => 20;

        public int LevelUp(IRandomSource rng, out string detail)
        {
            if (Level >= MaxLevel)
            {
                detail = "максимальный уровень";
                return 0;
            }

            Level++;
            var roll = new DiceExpression(1, HitDieSides, HitPointModifier).Roll(rng);
            int gain = Math.Max(1, roll.Total);
            Hp.IncreaseMax(gain);
            OnLevelChanged();
            RestoreResources();
            detail = "уровень " + Level + ": хиты +" + gain + " (" + roll.Text + "), максимум " + Hp.Max;
            return gain;
        }

        protected virtual void OnLevelChanged() { }

        public virtual void RestoreResources()
        {
            Hp.RestoreFull();
            Hp.ClearTemporary();
            ClearEffects();
        }

        public virtual void OnWaveStarted() { }
    }

    // Воин

    public enum FighterLoadout
    {
        Light,
        MediumSwordAndShield,
        MediumGreatsword,
        Heavy
    }

    public enum FighterSkill { SecondWind, ActionSurge, Adrenaline, SuperiorCritical }

    public enum SkillState { Locked, Ready, Active, Spent }

    public sealed class Fighter : PlayerCharacter
    {
        public static readonly AbilityScores DefaultAbilities = new AbilityScores(16, 10, 10, 10, 10, 10);

        public const float AdrenalineDurationSeconds = 120f;
        public const float AdrenalineCooldownSeconds = 60f;
        public const int ShieldBlockBonus = 2;

        public FighterLoadout Loadout { get; }

        public bool SecondWindReady { get; private set; } = true;
        public bool ActionSurgeReady { get; private set; } = true;
        public float AdrenalineTimeLeft { get; private set; }
        public float AdrenalineCooldownLeft { get; private set; }

        public Fighter(FighterLoadout loadout)
        {
            Name = "Воин";
            Loadout = loadout;
            Abilities = DefaultAbilities;
            // Начальные хиты
            Hp = new HitPoints(10 + Abilities.Modifier(Ability.Strength));
        }

        public override PlayerClass Class => PlayerClass.Fighter;
        protected override int HitDieSides => 10;
        protected override int HitPointModifier => Abilities.Modifier(Ability.Strength);

        protected override bool IsSaveProficient(Ability ability)
        {
            return ability == Ability.Strength || ability == Ability.Constitution;
        }

        public override int WeaponAbilityModifier(WeaponDef weapon) => Abilities.Modifier(Ability.Strength);

        public override int WeaponCriticalThreshold => Level >= 5 ? 18 : 20;

        public bool HasShield => Loadout == FighterLoadout.MediumSwordAndShield || Loadout == FighterLoadout.Heavy;

        public override int ArmorClass
        {
            get
            {
                int strength = Abilities.Modifier(Ability.Strength);
                switch (Loadout)
                {
                    case FighterLoadout.Light: return 11 + strength;
                    case FighterLoadout.MediumSwordAndShield:
                    case FighterLoadout.MediumGreatsword: return 14 + Math.Min(2, strength);
                    default: return 18;
                }
            }
        }

        public IReadOnlyList<WeaponDef> LoadoutWeapons
        {
            get
            {
                switch (Loadout)
                {
                    case FighterLoadout.Light: return new[] { Weapons.Dagger, Weapons.Dagger };
                    case FighterLoadout.MediumSwordAndShield: return new[] { Weapons.Longsword };
                    case FighterLoadout.MediumGreatsword: return new[] { Weapons.Greatsword };
                    default: return new[] { Weapons.Dagger, Weapons.Greatsword };
                }
            }
        }

        public int SecondWindBonus
        {
            get
            {
                switch (Level)
                {
                    case 2: return 2;
                    case 3: return 5;
                    case 4: return 7;
                    case 5: return 10;
                    default: return 0;
                }
            }
        }

        public DiceExpression SecondWindHealing => new DiceExpression(1, 10, SecondWindBonus);

        public int AdrenalineTemporaryHitPoints => Level >= 5 ? 10 : 7;

        public bool IsUnlocked(FighterSkill skill)
        {
            switch (skill)
            {
                case FighterSkill.SecondWind: return Level >= 2;
                case FighterSkill.ActionSurge: return Level >= 3;
                case FighterSkill.Adrenaline: return Level >= 4;
                default: return Level >= 5;
            }
        }

        public SkillState GetSkillState(FighterSkill skill)
        {
            if (!IsUnlocked(skill)) return SkillState.Locked;
            switch (skill)
            {
                case FighterSkill.SecondWind: return SecondWindReady ? SkillState.Ready : SkillState.Spent;
                case FighterSkill.ActionSurge: return ActionSurgeReady ? SkillState.Ready : SkillState.Spent;
                case FighterSkill.Adrenaline:
                    if (AdrenalineTimeLeft > 0f) return SkillState.Active;
                    return AdrenalineCooldownLeft > 0f ? SkillState.Spent : SkillState.Ready;
                default: return SkillState.Active;
            }
        }

        internal void SpendSecondWind() { SecondWindReady = false; }
        internal void SpendActionSurge() { ActionSurgeReady = false; }

        internal void StartAdrenaline()
        {
            AdrenalineTimeLeft = AdrenalineDurationSeconds;
            AdrenalineCooldownLeft = 0f;
        }

        internal bool TickAdrenaline(float deltaSeconds)
        {
            if (AdrenalineTimeLeft > 0f)
            {
                AdrenalineTimeLeft -= deltaSeconds;
                if (AdrenalineTimeLeft > 0f) return false;
                AdrenalineTimeLeft = 0f;
                // Перезарядка после эффекта
                AdrenalineCooldownLeft = AdrenalineCooldownSeconds;
                return true;
            }

            if (AdrenalineCooldownLeft > 0f)
                AdrenalineCooldownLeft = Math.Max(0f, AdrenalineCooldownLeft - deltaSeconds);
            return false;
        }

        public override void OnWaveStarted()
        {
            SecondWindReady = true;
            ActionSurgeReady = true;
        }

        public override void RestoreResources()
        {
            base.RestoreResources();
            SecondWindReady = true;
            ActionSurgeReady = true;
            AdrenalineTimeLeft = 0f;
            AdrenalineCooldownLeft = 0f;
        }
    }

    // Волшебник

    public sealed class Concentration
    {
        public SpellId Spell;
        public Monster Target;
        public int RoundsLeft;
        public DamageType Element;
        public int StartedRound;
        public bool UsedThisWindow;
    }

    public sealed class Wizard : PlayerCharacter
    {
        public static readonly AbilityScores DefaultAbilities = new AbilityScores(10, 14, 14, 16, 10, 10);

        public const int ShieldSpellBonus = 5;
        public const float FalseLifeDurationSeconds = 3600f;

        readonly List<SpellId> _known = new List<SpellId>();

        public SpellSlots Slots { get; } = new SpellSlots();
        public IReadOnlyList<SpellId> KnownSpells => _known;

        public bool UsedDagger { get; internal set; }
        public float SpellCooldown { get; internal set; }
        public bool ActionUsedThisWindow => UsedDagger || SpellCooldown > 0f;
        public bool ReactionUsedThisRound { get; internal set; }
        public Concentration Concentration { get; internal set; }
        public float FalseLifeTimeLeft { get; internal set; }

        public Wizard()
        {
            Name = "Волшебник";
            Abilities = DefaultAbilities;
            // Начальные хиты
            Hp = new HitPoints(6 + Abilities.Modifier(Ability.Constitution));
            Slots.SetForLevel(1);
        }

        public override PlayerClass Class => PlayerClass.Wizard;
        protected override int HitDieSides => 6;
        protected override int HitPointModifier => Abilities.Modifier(Ability.Constitution);

        protected override bool IsSaveProficient(Ability ability)
        {
            return ability == Ability.Intelligence || ability == Ability.Wisdom;
        }

        public override int WeaponAbilityModifier(WeaponDef weapon)
        {
            int strength = Abilities.Modifier(Ability.Strength);
            return weapon.Finesse ? Math.Max(strength, Abilities.Modifier(Ability.Dexterity)) : strength;
        }

        public override int ArmorClass
        {
            get
            {
                int armorClass = 10 + Abilities.Modifier(Ability.Dexterity);
                if (Has(StatusKind.ShieldSpell)) armorClass += ShieldSpellBonus;
                return armorClass;
            }
        }

        public int SpellAttackBonus => Abilities.Modifier(Ability.Intelligence) + ProficiencyBonus;

        public int SpellSaveDc => 8 + ProficiencyBonus + Abilities.Modifier(Ability.Intelligence);

        public bool Knows(SpellId id) => _known.Contains(id);

        public void Learn(SpellId id)
        {
            if (!_known.Contains(id)) _known.Add(id);
        }

        public bool IsConcentratingOn(SpellId id) => Concentration != null && Concentration.Spell == id;

        protected override void OnLevelChanged()
        {
            Slots.SetForLevel(Level);
        }

        public override void RestoreResources()
        {
            base.RestoreResources();
            Slots.RestoreAll();
            UsedDagger = false;
            SpellCooldown = 0f;
            ReactionUsedThisRound = false;
            Concentration = null;
            FalseLifeTimeLeft = 0f;
        }
    }
}
