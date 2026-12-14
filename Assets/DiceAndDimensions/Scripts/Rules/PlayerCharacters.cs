using System;
using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    public enum PlayerClass { Fighter, Wizard }

    public enum WeaponId { Dagger, Longsword, Greatsword }

    /// <summary>Оружие и его урон по D&amp;D 5e (GDD, раздел 7.2).</summary>
    public sealed class WeaponDef
    {
        public WeaponId Id;
        public string NameRu;
        /// <summary>Кости урона без модификатора характеристики.</summary>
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
        /// <summary>Порог «игрок тяжело ранен» — хиты ниже 30% (GDD, раздел 3).</summary>
        public const float BadlyWoundedFraction = 0.3f;

        public int Level { get; private set; } = 1;
        public abstract PlayerClass Class { get; }

        /// <summary>Бонус мастерства: +2 на уровнях 1–4, +3 на 5-м.</summary>
        public override int ProficiencyBonus => Level >= 5 ? 3 : 2;

        public bool IsBadlyWounded => Hp.Current > 0 && Hp.Fraction < BadlyWoundedFraction;

        protected abstract int HitDieSides { get; }
        protected abstract int HitPointModifier { get; }
        protected abstract bool IsSaveProficient(Ability ability);

        public override int SaveModifier(Ability ability)
        {
            return Abilities.Modifier(ability) + (IsSaveProficient(ability) ? ProficiencyBonus : 0);
        }

        /// <summary>Модификатор характеристики для атаки оружием и урона.</summary>
        public abstract int WeaponAbilityModifier(WeaponDef weapon);

        /// <summary>Порог критического попадания на кости атаки оружием.</summary>
        public virtual int WeaponCriticalThreshold => 20;

        /// <summary>
        /// Повышение уровня: кость хитов + модификатор (суммарно минимум 1) и восстановление ресурсов —
        /// аналог долгого отдыха D&amp;D. Возвращает прибавку хитов.
        /// </summary>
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

        /// <summary>Аналог долгого отдыха: хиты и все ресурсы восстанавливаются, временные хиты пропадают.</summary>
        public virtual void RestoreResources()
        {
            Hp.RestoreFull();
            Hp.ClearTemporary();
            ClearEffects();
        }

        /// <summary>Аналог короткого отдыха — между волнами противников.</summary>
        public virtual void OnWaveStarted() { }
    }

    // ------------------------------------------------------------------ Воин

    public enum FighterLoadout
    {
        /// <summary>Два кинжала, кожаные доспехи.</summary>
        Light,
        /// <summary>Одноручный меч и щит, средние доспехи.</summary>
        MediumSwordAndShield,
        /// <summary>Двуручный меч, средние доспехи.</summary>
        MediumGreatsword,
        /// <summary>Кинжал, двуручный меч, щит, тяжёлые доспехи.</summary>
        Heavy
    }

    public enum FighterSkill { SecondWind, ActionSurge, Adrenaline, SuperiorCritical }

    public enum SkillState { Locked, Ready, Active, Spent }

    public sealed class Fighter : PlayerCharacter
    {
        /// <summary>
        /// Сила 16 (+3) — из GDD. Остальные характеристики в GDD не заданы и приняты равными 10 (+0):
        /// у воина хиты и КД сознательно завязаны на Силу.
        /// </summary>
        public static readonly AbilityScores DefaultAbilities = new AbilityScores(16, 10, 10, 10, 10, 10);

        public const float AdrenalineDurationSeconds = 120f;
        public const float AdrenalineCooldownSeconds = 60f;
        public const int ShieldBlockBonus = 2;

        public FighterLoadout Loadout { get; }

        public bool SecondWindReady { get; private set; } = true;
        public bool ActionSurgeReady { get; private set; } = true;
        /// <summary>Сколько секунд ещё действует «Адреналин».</summary>
        public float AdrenalineTimeLeft { get; private set; }
        /// <summary>Сколько секунд осталось до конца перезарядки (отсчёт идёт после окончания эффекта).</summary>
        public float AdrenalineCooldownLeft { get; private set; }

        public Fighter(FighterLoadout loadout)
        {
            Name = "Воин";
            Loadout = loadout;
            Abilities = DefaultAbilities;
            // Хиты на 1-м уровне: 10 + модификатор Силы.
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

        /// <summary>«Превосходные критические попадания» на 5-м уровне: крит при 18–20.</summary>
        public override int WeaponCriticalThreshold => Level >= 5 ? 18 : 20;

        public bool HasShield => Loadout == FighterLoadout.MediumSwordAndShield || Loadout == FighterLoadout.Heavy;

        /// <summary>
        /// КД без блока: лёгкая броня 11 + мод. Силы; средняя 14 + мод. Силы (максимум 2); тяжёлая 18.
        /// </summary>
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

        /// <summary>Бонус лечения «Второго дыхания»: 1к10 + 2 / 5 / 7 / 10 на уровнях 2–5.</summary>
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

        /// <summary>Временные хиты «Адреналина»: 7 на 4-м уровне, 10 на 5-м.</summary>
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

        /// <summary>Отсчёт «Адреналина» в реальном времени. Возвращает true в момент окончания эффекта.</summary>
        internal bool TickAdrenaline(float deltaSeconds)
        {
            if (AdrenalineTimeLeft > 0f)
            {
                AdrenalineTimeLeft -= deltaSeconds;
                if (AdrenalineTimeLeft > 0f) return false;
                AdrenalineTimeLeft = 0f;
                // Перезарядка начинается только после окончания эффекта.
                AdrenalineCooldownLeft = AdrenalineCooldownSeconds;
                return true;
            }

            if (AdrenalineCooldownLeft > 0f)
                AdrenalineCooldownLeft = Math.Max(0f, AdrenalineCooldownLeft - deltaSeconds);
            return false;
        }

        /// <summary>«Второе дыхание» и «Всплеск действий» восстанавливаются между волнами противников.</summary>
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

    // ------------------------------------------------------------------ Волшебник

    public sealed class Concentration
    {
        public SpellId Spell;
        public Monster Target;
        public int RoundsLeft;
        public DamageType Element;
        /// <summary>В каком раунде заклинание сотворено.</summary>
        public int StartedRound;
        /// <summary>Заклинание сотворено или поддержано в текущее время действия.</summary>
        public bool UsedThisWindow;
    }

    public sealed class Wizard : PlayerCharacter
    {
        /// <summary>
        /// Интеллект 16 (+3) — из GDD. Ловкость 14 (+2) и Телосложение 14 (+2) в GDD не заданы:
        /// это типичный стандартный набор волшебника D&amp;D, от них зависят КД (10 + Ловкость) и хиты.
        /// </summary>
        public static readonly AbilityScores DefaultAbilities = new AbilityScores(10, 14, 14, 16, 10, 10);

        public const int ShieldSpellBonus = 5;
        public const float FalseLifeDurationSeconds = 3600f;

        readonly List<SpellId> _known = new List<SpellId>();

        public SpellSlots Slots { get; } = new SpellSlots();
        public IReadOnlyList<SpellId> KnownSpells => _known;

        /// <summary>Атака кинжалом по-прежнему занимает весь ход.</summary>
        public bool UsedDagger { get; internal set; }
        public float SpellCooldown { get; internal set; }
        public bool ActionUsedThisWindow => UsedDagger || SpellCooldown > 0f;
        /// <summary>Реакция этого раунда уже потрачена («Щит» или «Контрзаклинание») — как реакция в D&amp;D, одна за раунд.</summary>
        public bool ReactionUsedThisRound { get; internal set; }
        public Concentration Concentration { get; internal set; }
        public float FalseLifeTimeLeft { get; internal set; }

        public Wizard()
        {
            Name = "Волшебник";
            Abilities = DefaultAbilities;
            // Хиты на 1-м уровне: 6 + модификатор Телосложения.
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

        /// <summary>Кинжал — фехтовальное оружие: берётся больший из модификаторов Силы и Ловкости.</summary>
        public override int WeaponAbilityModifier(WeaponDef weapon)
        {
            int strength = Abilities.Modifier(Ability.Strength);
            return weapon.Finesse ? Math.Max(strength, Abilities.Modifier(Ability.Dexterity)) : strength;
        }

        /// <summary>КД 10 + мод. Ловкости; +5, пока действует заклинание «Щит».</summary>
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

        /// <summary>Сл заклинаний = 8 + бонус мастерства + модификатор Интеллекта.</summary>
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
