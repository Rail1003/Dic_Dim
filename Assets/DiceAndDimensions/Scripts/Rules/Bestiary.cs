using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    public enum MonsterId { Skeleton, Zombie, Ghoul, Cultist, Wight, CultFanatic, OgreZombie, Mordrein }

    public enum MonsterRole { Melee, Ranged, Caster, Boss }

    /// <summary>Места появления противников в комнате (GDD, раздел 5).</summary>
    public enum SpawnKind { Door, Corner, Window, Furniture, Floor, WallPortal }

    /// <summary>Состояние врага, которое игрок считывает без цифр (GDD, раздел 3).</summary>
    public enum MonsterCondition { Healthy, Wounded, NearDeath, Dead }

    public sealed class MonsterAttackDef
    {
        public string NameRu;
        public int ToHit;
        public DiceExpression Damage;
        public DamageType DamageType;
        public bool Ranged;
    }

    public enum MonsterSpellKind
    {
        /// <summary>Дальнобойная атака заклинанием против КД игрока.</summary>
        RangedAttack,
        /// <summary>Рукопашная атака заклинанием против КД игрока.</summary>
        MeleeAttack,
        /// <summary>Спасбросок игрока: при успехе урона нет.</summary>
        SaveOrNothing,
        /// <summary>Область с предупреждением: игрок в области делает спасбросок, при успехе — половина урона.</summary>
        AreaSaveHalf
    }

    public sealed class MonsterSpellDef
    {
        public string NameRu;
        /// <summary>Круг заклинания: до 3-го «Контрзаклинание» прерывает автоматически.</summary>
        public int Circle;
        public MonsterSpellKind Kind;
        public int ToHit;
        public int SaveDc;
        public Ability SaveAbility;
        public DiceExpression Damage;
        public DamageType DamageType;
        /// <summary>Сколько раз можно сотворить; меньше нуля — без ограничений.</summary>
        public int Uses = -1;
    }

    public sealed class MonsterDef
    {
        public MonsterId Id;
        public string NameRu;
        public int ArmorClass;
        public int HitPoints;
        public int SpeedFeet = 30;
        public int ProficiencyBonus = 2;
        public AbilityScores Abilities;
        public MonsterRole Role;
        public bool Undead;
        /// <summary>«Стойкость нежити» зомби: шанс остаться с 1 хитом вместо гибели.</summary>
        public bool UndeadFortitude;
        public MonsterAttackDef[] Attacks = new MonsterAttackDef[0];
        public int AttacksPerTurn = 1;
        public MonsterSpellDef[] Spells = new MonsterSpellDef[0];
        /// <summary>Откуда предпочитает появляться, по убыванию приоритета.</summary>
        public SpawnKind[] SpawnPreferences = { SpawnKind.Door };

        public MonsterAttackDef MeleeAttack
        {
            get
            {
                foreach (var attack in Attacks)
                    if (!attack.Ranged) return attack;
                return null;
            }
        }

        public MonsterAttackDef RangedAttack
        {
            get
            {
                foreach (var attack in Attacks)
                    if (attack.Ranged) return attack;
                return null;
            }
        }
    }

    /// <summary>Противник в бою.</summary>
    public sealed class Monster : Combatant
    {
        readonly Dictionary<MonsterSpellDef, int> _spellUses = new Dictionary<MonsterSpellDef, int>();

        public MonsterDef Def { get; }
        /// <summary>Последнее состояние, о котором уже сообщено событием.</summary>
        public MonsterCondition ReportedCondition { get; internal set; } = MonsterCondition.Healthy;

        public Monster(MonsterDef def, int index)
        {
            Def = def;
            Name = index > 0 ? def.NameRu + " " + index : def.NameRu;
            Abilities = def.Abilities;
            Hp = new HitPoints(def.HitPoints);
            foreach (var spell in def.Spells) _spellUses[spell] = spell.Uses;
        }

        public override int ArmorClass => Def.ArmorClass;
        public override int ProficiencyBonus => Def.ProficiencyBonus;

        /// <summary>Раненым враг считается ниже 50% хитов, при смерти — ниже 25%.</summary>
        public MonsterCondition Condition
        {
            get
            {
                if (Hp.Current <= 0) return MonsterCondition.Dead;
                float fraction = Hp.Fraction;
                if (fraction < 0.25f) return MonsterCondition.NearDeath;
                if (fraction < 0.5f) return MonsterCondition.Wounded;
                return MonsterCondition.Healthy;
            }
        }

        public bool CanCast(MonsterSpellDef spell)
        {
            return _spellUses.TryGetValue(spell, out int uses) && uses != 0;
        }

        internal void SpendSpell(MonsterSpellDef spell)
        {
            if (_spellUses.TryGetValue(spell, out int uses) && uses > 0) _spellUses[spell] = uses - 1;
        }
    }

    /// <summary>
    /// Бестиарий. КД и хиты — из GDD (раздел 6); характеристики и атаки — из базовых блоков
    /// D&amp;D 5e (SRD). Значения Мордрейна подобраны под игрока 5-го уровня и правятся здесь.
    /// </summary>
    public static class Bestiary
    {
        // Заклинания фанатика культа.
        public static readonly MonsterSpellDef SacredFlame = new MonsterSpellDef
        {
            NameRu = "Священное пламя", Circle = 0, Kind = MonsterSpellKind.SaveOrNothing,
            SaveDc = 11, SaveAbility = Ability.Dexterity,
            Damage = DiceExpression.D(1, 8), DamageType = DamageType.Radiant
        };

        public static readonly MonsterSpellDef InflictWounds = new MonsterSpellDef
        {
            NameRu = "Нанесение ран", Circle = 1, Kind = MonsterSpellKind.MeleeAttack,
            ToHit = 3, Damage = DiceExpression.D(3, 10), DamageType = DamageType.Necrotic, Uses = 4
        };

        // Заклинания архилича Мордрейна.
        public static readonly MonsterSpellDef WitheringRay = new MonsterSpellDef
        {
            NameRu = "Луч увядания", Circle = 3, Kind = MonsterSpellKind.RangedAttack,
            ToHit = 6, Damage = DiceExpression.D(2, 8), DamageType = DamageType.Necrotic
        };

        public static readonly MonsterSpellDef NecroticBurst = new MonsterSpellDef
        {
            NameRu = "Некротический взрыв", Circle = 4, Kind = MonsterSpellKind.AreaSaveHalf,
            SaveDc = 14, SaveAbility = Ability.Dexterity,
            Damage = DiceExpression.D(4, 6), DamageType = DamageType.Necrotic
        };

        // Важно: таблица строится после заклинаний выше — статические поля инициализируются по порядку.
        static readonly Dictionary<MonsterId, MonsterDef> Defs = Build();

        public static MonsterDef Get(MonsterId id) => Defs[id];

        public static IEnumerable<MonsterDef> All => Defs.Values;

        static Dictionary<MonsterId, MonsterDef> Build()
        {
            var list = new[]
            {
                new MonsterDef
                {
                    Id = MonsterId.Skeleton, NameRu = "Скелет", ArmorClass = 13, HitPoints = 13, SpeedFeet = 30,
                    Abilities = new AbilityScores(10, 14, 15, 6, 8, 5), Role = MonsterRole.Melee, Undead = true,
                    Attacks = new[]
                    {
                        new MonsterAttackDef
                        {
                            NameRu = "Короткий меч", ToHit = 4, Damage = DiceExpression.D(1, 6, 2),
                            DamageType = DamageType.Piercing
                        }
                    },
                    SpawnPreferences = new[] { SpawnKind.Door, SpawnKind.Floor, SpawnKind.Furniture }
                },
                new MonsterDef
                {
                    Id = MonsterId.Zombie, NameRu = "Зомби", ArmorClass = 8, HitPoints = 22, SpeedFeet = 20,
                    Abilities = new AbilityScores(13, 6, 16, 3, 6, 5), Role = MonsterRole.Melee, Undead = true,
                    UndeadFortitude = true,
                    Attacks = new[]
                    {
                        new MonsterAttackDef
                        {
                            NameRu = "Размашистый удар", ToHit = 3, Damage = DiceExpression.D(1, 6, 1),
                            DamageType = DamageType.Bludgeoning
                        }
                    },
                    SpawnPreferences = new[] { SpawnKind.Door, SpawnKind.Floor }
                },
                new MonsterDef
                {
                    Id = MonsterId.Ghoul, NameRu = "Гуль", ArmorClass = 12, HitPoints = 22, SpeedFeet = 30,
                    Abilities = new AbilityScores(13, 15, 10, 7, 10, 6), Role = MonsterRole.Melee, Undead = true,
                    Attacks = new[]
                    {
                        new MonsterAttackDef
                        {
                            NameRu = "Когти", ToHit = 4, Damage = DiceExpression.D(2, 4, 2),
                            DamageType = DamageType.Slashing
                        }
                    },
                    SpawnPreferences = new[] { SpawnKind.Corner, SpawnKind.Furniture }
                },
                new MonsterDef
                {
                    Id = MonsterId.Cultist, NameRu = "Культист", ArmorClass = 12, HitPoints = 9, SpeedFeet = 30,
                    Abilities = new AbilityScores(11, 12, 10, 10, 11, 10), Role = MonsterRole.Ranged,
                    Attacks = new[]
                    {
                        new MonsterAttackDef
                        {
                            NameRu = "Метательный кинжал", ToHit = 3, Damage = DiceExpression.D(1, 4, 1),
                            DamageType = DamageType.Piercing, Ranged = true
                        },
                        new MonsterAttackDef
                        {
                            NameRu = "Скимитар", ToHit = 3, Damage = DiceExpression.D(1, 6, 1),
                            DamageType = DamageType.Slashing
                        }
                    },
                    SpawnPreferences = new[] { SpawnKind.Window, SpawnKind.Door }
                },
                new MonsterDef
                {
                    Id = MonsterId.Wight, NameRu = "Умертвие", ArmorClass = 14, HitPoints = 45, SpeedFeet = 30,
                    Abilities = new AbilityScores(15, 14, 16, 10, 13, 15), Role = MonsterRole.Melee, Undead = true,
                    AttacksPerTurn = 2,
                    Attacks = new[]
                    {
                        new MonsterAttackDef
                        {
                            NameRu = "Длинный меч", ToHit = 4, Damage = DiceExpression.D(1, 8, 2),
                            DamageType = DamageType.Slashing
                        }
                    },
                    SpawnPreferences = new[] { SpawnKind.Floor, SpawnKind.Door }
                },
                new MonsterDef
                {
                    Id = MonsterId.CultFanatic, NameRu = "Фанатик культа", ArmorClass = 13, HitPoints = 33, SpeedFeet = 30,
                    Abilities = new AbilityScores(11, 14, 12, 10, 13, 14), Role = MonsterRole.Caster,
                    AttacksPerTurn = 2,
                    Attacks = new[]
                    {
                        new MonsterAttackDef
                        {
                            NameRu = "Кинжал", ToHit = 4, Damage = DiceExpression.D(1, 4, 2),
                            DamageType = DamageType.Piercing
                        }
                    },
                    Spells = new[] { SacredFlame, InflictWounds },
                    SpawnPreferences = new[] { SpawnKind.Window, SpawnKind.Door }
                },
                new MonsterDef
                {
                    Id = MonsterId.OgreZombie, NameRu = "Огр-зомби", ArmorClass = 8, HitPoints = 85, SpeedFeet = 30,
                    Abilities = new AbilityScores(19, 6, 18, 3, 6, 5), Role = MonsterRole.Melee, Undead = true,
                    UndeadFortitude = true,
                    Attacks = new[]
                    {
                        new MonsterAttackDef
                        {
                            NameRu = "Моргенштерн", ToHit = 6, Damage = DiceExpression.D(2, 8, 4),
                            DamageType = DamageType.Bludgeoning
                        }
                    },
                    SpawnPreferences = new[] { SpawnKind.Floor, SpawnKind.Door }
                },
                new MonsterDef
                {
                    // Основа — лич D&D 5e (КД 17, хиты 135). Атаки и Сл ослаблены под одиночного героя 5-го уровня.
                    Id = MonsterId.Mordrein, NameRu = "Архилич Мордрейн", ArmorClass = 17, HitPoints = 135, SpeedFeet = 30,
                    ProficiencyBonus = 3,
                    Abilities = new AbilityScores(11, 16, 16, 20, 14, 16), Role = MonsterRole.Boss, Undead = true,
                    Attacks = new[]
                    {
                        new MonsterAttackDef
                        {
                            NameRu = "Леденящее касание", ToHit = 6, Damage = DiceExpression.D(2, 6),
                            DamageType = DamageType.Cold
                        }
                    },
                    Spells = new[] { WitheringRay, NecroticBurst },
                    SpawnPreferences = new[] { SpawnKind.Floor }
                }
            };

            var map = new Dictionary<MonsterId, MonsterDef>();
            foreach (var def in list) map[def.Id] = def;
            return map;
        }
    }
}
