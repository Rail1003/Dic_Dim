using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    public sealed class WaveDef
    {
        public MonsterId[] Monsters;

        public WaveDef(params MonsterId[] monsters)
        {
            Monsters = monsters;
        }
    }

    public sealed class StageDef
    {
        public int Number;
        public string Title;
        public WaveDef[] Waves;
        /// <summary>После последней волны появляется финальный босс.</summary>
        public bool HasBoss;
    }

    /// <summary>
    /// Пять этапов игры: один этап — один уровень (GDD, разделы 6, 7.1 и 8).
    /// Состав волн — стартовое предложение; сложность задаётся только составом и размером волн.
    /// </summary>
    public static class Campaign
    {
        /// <summary>Одновременно в комнате — не больше четырёх противников.</summary>
        public const int MaxMonstersInRoom = 4;

        /// <summary>Следующая волна выходит, когда от предыдущей осталось не больше стольких врагов.</summary>
        public const int NextWaveWhenAliveAtMost = 1;

        public static readonly StageDef[] Stages =
        {
            new StageDef
            {
                Number = 1, Title = "Этап 1. Восставшие",
                Waves = new[]
                {
                    new WaveDef(MonsterId.Skeleton, MonsterId.Skeleton),
                    new WaveDef(MonsterId.Skeleton, MonsterId.Zombie),
                    new WaveDef(MonsterId.Zombie, MonsterId.Zombie, MonsterId.Skeleton)
                }
            },
            new StageDef
            {
                Number = 2, Title = "Этап 2. Гули и культисты",
                Waves = new[]
                {
                    new WaveDef(MonsterId.Ghoul, MonsterId.Ghoul),
                    new WaveDef(MonsterId.Cultist, MonsterId.Cultist, MonsterId.Ghoul),
                    new WaveDef(MonsterId.Ghoul, MonsterId.Cultist, MonsterId.Cultist)
                }
            },
            new StageDef
            {
                Number = 3, Title = "Этап 3. Умертвия и фанатики",
                Waves = new[]
                {
                    new WaveDef(MonsterId.Wight),
                    new WaveDef(MonsterId.CultFanatic, MonsterId.Cultist, MonsterId.Cultist),
                    new WaveDef(MonsterId.Wight, MonsterId.CultFanatic)
                }
            },
            new StageDef
            {
                Number = 4, Title = "Этап 4. Огр-зомби и свита",
                Waves = new[]
                {
                    new WaveDef(MonsterId.Zombie, MonsterId.Zombie, MonsterId.Ghoul),
                    new WaveDef(MonsterId.OgreZombie, MonsterId.Skeleton, MonsterId.Skeleton)
                }
            },
            new StageDef
            {
                Number = 5, Title = "Этап 5. Архилич Мордрейн",
                Waves = new[]
                {
                    new WaveDef(MonsterId.Wight, MonsterId.CultFanatic, MonsterId.Ghoul)
                },
                HasBoss = true
            }
        };

        public static StageDef Stage(int number) => Stages[number - 1];
    }

    /// <summary>Что игрок получает на уровне — показывается без цифр (GDD, разделы 4 и 7).</summary>
    public sealed class LevelReward
    {
        public int Level;
        public string Title;
        public string Description;
        public string HowTo;
        public FighterSkill? Skill;
        public SpellChoice SpellChoice;
    }

    public static class Progression
    {
        public static LevelReward ForFighter(int level)
        {
            switch (level)
            {
                case 2:
                    return new LevelReward
                    {
                        Level = 2, Skill = FighterSkill.SecondWind, Title = "Второе дыхание",
                        Description = "Активный навык: ты собираешься с силами и залечиваешь раны. Восстанавливается между волнами.",
                        HowTo = "Сожми кулак и прижми его к груди."
                    };
                case 3:
                    return new LevelReward
                    {
                        Level = 3, Skill = FighterSkill.ActionSurge, Title = "Всплеск действий",
                        Description = "Активный навык: когда твоё время действия истекает, оно сразу начинается заново — враги пропускают ход. Восстанавливается между волнами.",
                        HowTo = "Подними оружие над головой."
                    };
                case 4:
                    return new LevelReward
                    {
                        Level = 4, Skill = FighterSkill.Adrenaline, Title = "Адреналин",
                        Description = "Активный навык: на время тебя окутывает аура, которая принимает удары на себя. После окончания нужна передышка.",
                        HowTo = "Ударь кулаком о кулак."
                    };
                case 5:
                    return new LevelReward
                    {
                        Level = 5, Skill = FighterSkill.SuperiorCritical, Title = "Превосходные критические попадания",
                        Description = "Пассивный навык: сокрушительные удары получаются у тебя заметно чаще.",
                        HowTo = "Работает всегда."
                    };
                default:
                    return new LevelReward
                    {
                        Level = 1, Title = "Воин",
                        Description = "Навыков пока нет — только атаки оружием. За время действия можно нанести сколько угодно ударов.",
                        HowTo = "Бери оружие хватом и бей с замахом."
                    };
            }
        }

        public static LevelReward ForWizard(int level)
        {
            var choice = SpellCatalog.ChoiceForLevel(level);
            return new LevelReward
            {
                Level = level, Title = choice.Title, SpellChoice = choice,
                Description = level == 1
                    ? "Заговоры не требуют ячеек. В свой ход можно творить одно заклинание в секунду."
                    : "Новые заклинания расходуют ячейки — светящиеся камни на обложке гримуара.",
                HowTo = "Заклинание выбирается страницей гримуара, наводится рукой и выпускается курком."
            };
        }

        public static LevelReward For(PlayerClass playerClass, int level)
        {
            return playerClass == PlayerClass.Fighter ? ForFighter(level) : ForWizard(level);
        }

        public static string LoadoutName(FighterLoadout loadout)
        {
            switch (loadout)
            {
                case FighterLoadout.Light: return "Лёгкое снаряжение";
                case FighterLoadout.MediumSwordAndShield: return "Среднее: меч и щит";
                case FighterLoadout.MediumGreatsword: return "Среднее: двуручный меч";
                default: return "Тяжёлое снаряжение";
            }
        }

        public static string LoadoutDescription(FighterLoadout loadout)
        {
            switch (loadout)
            {
                case FighterLoadout.Light:
                    return "Два кинжала и кожаные доспехи. Быстрые удары с двух рук, подвижность.";
                case FighterLoadout.MediumSwordAndShield:
                    return "Одноручный меч, щит и средние доспехи. Баланс атаки и защиты: подставляй щит под удар.";
                case FighterLoadout.MediumGreatsword:
                    return "Двуручный меч и средние доспехи. Мощные размашистые удары, меч держат двумя руками.";
                default:
                    return "Кинжал, двуручный меч, щит и тяжёлые доспехи. Максимальная защита: меняй хват «кинжал + щит» на двуручный меч по ситуации.";
            }
        }

        public static IEnumerable<FighterLoadout> AllLoadouts
        {
            get
            {
                yield return FighterLoadout.Light;
                yield return FighterLoadout.MediumSwordAndShield;
                yield return FighterLoadout.MediumGreatsword;
                yield return FighterLoadout.Heavy;
            }
        }
    }
}
