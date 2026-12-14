using System;
using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    /// <summary>Замкнутый жест в плоскости перед игроком, координаты в метрах.</summary>
    public static class SpellRunes
    {
        public static SpellId? Recognize(IReadOnlyList<(float x, float y)> points)
        {
            if (points.Count < 8) return null;
            var first = points[0];
            float left = first.x, right = first.x, top = first.y, bottom = first.y;
            foreach (var p in points)
            {
                left = Math.Min(left, p.x);
                right = Math.Max(right, p.x);
                bottom = Math.Min(bottom, p.y);
                top = Math.Max(top, p.y);
            }
            float w = right - left, h = top - bottom;
            if (w < 0.09f || h < 0.09f || w / h < 0.6f || w / h > 1.7f) return null;

            // Взвешиваем по длине отрезков, чтобы паузы на углах не искажали форму.
            double area = 0, length = 0, circle = 0, triangle = 0;
            var prev = points[points.Count - 1];
            foreach (var p in points)
            {
                double dx = (p.x - prev.x) / w, dy = (p.y - prev.y) / h;
                double step = Math.Sqrt(dx * dx + dy * dy);
                if (step > 0.38) return null;
                double x = ((p.x + prev.x) * 0.5 - left) / w - 0.5;
                double y = ((p.y + prev.y) * 0.5 - bottom) / h;
                area += x * dy;
                length += step;
                circle += step * Math.Abs(Math.Sqrt(x * x + (y - 0.5) * (y - 0.5)) - 0.5);
                triangle += step * Math.Min(1 - y, Math.Abs(2 * Math.Abs(x) - y) / Math.Sqrt(5));
                prev = p;
            }
            area = Math.Abs(area);
            if (length < 2.5 || length > 4.5) return null;
            if (area > 0.34 && area < 0.65 && triangle / length < 0.075) return SpellId.BladeWard;
            if (area >= 0.65 && area < 0.9 && circle / length < 0.068) return SpellId.FireBolt;
            return null;
        }
    }

    public enum SpellId
    {
        // Заговоры (1-й уровень персонажа)
        FireBolt, RayOfFrost, BladeWard, TrueStrike,
        // 1-й круг (2-й уровень)
        WitchBolt, Thunderwave, MagicMissile, Shield, FalseLife,
        // 2-й и 3-й круги (3-й уровень)
        Shatter, ElementalBreath, StoneHand, Counterspell, Fireball, LightningBolt,
        // 4-й круг (4-й уровень)
        IceStorm, AcidBomb,
        // 5-й круг (5-й уровень)
        MindStrike, BladeDance
    }

    public enum SpellKind
    {
        /// <summary>Дальнобойная атака заклинанием по одной цели (бросок атаки).</summary>
        RangedAttack,
        /// <summary>Одна цель делает спасбросок.</summary>
        TargetSave,
        /// <summary>Область: каждая цель делает спасбросок.</summary>
        Area,
        /// <summary>Попадает автоматически.</summary>
        AutoHit,
        /// <summary>Эффект на самого волшебника.</summary>
        Self,
        /// <summary>Метка на цели.</summary>
        Mark,
        /// <summary>Реакция в ход противников; не зависит от секундной перезарядки.</summary>
        Reaction,
        /// <summary>Рукопашные атаки заклинанием по нескольким целям.</summary>
        MultiAttack
    }

    public enum AreaShape { None, Sphere, Cylinder, Cone, Cube, Line }

    public sealed class SpellDef
    {
        public SpellId Id;
        public string NameRu;
        /// <summary>0 — заговор, 1–5 — круг заклинания.</summary>
        public int Circle;
        public SpellKind Kind;
        public AreaShape Shape;
        /// <summary>Радиус сферы/цилиндра, длина конуса/линии или сторона куба в футах D&amp;D.</summary>
        public float SizeFeet;
        /// <summary>Дальность в футах; 0 — на себя или от заклинателя.</summary>
        public float RangeFeet;
        public Ability SaveAbility;
        public DiceExpression Damage;
        public DamageType DamageType;
        public bool Concentration;
        /// <summary>Что делает заклинание — текст для игрока, без цифр.</summary>
        public string Summary;
        /// <summary>Как его применить в игре.</summary>
        public string HowTo;

        public bool IsCantrip => Circle == 0;
        public bool IsReaction => Kind == SpellKind.Reaction;
        public bool NeedsTarget => Kind == SpellKind.RangedAttack || Kind == SpellKind.TargetSave ||
                                   Kind == SpellKind.AutoHit || Kind == SpellKind.Mark;
    }

    /// <summary>Выбор заклинаний при получении уровня (GDD, раздел 7.3).</summary>
    public sealed class SpellChoice
    {
        public int Level;
        public string Title;
        public int PickCount;
        public SpellId[] Options;
    }

    public static class SpellCatalog
    {
        /// <summary>Сколько раундов длится концентрация «до 1 минуты» (раунд D&amp;D — 6 секунд).</summary>
        public const int ConcentrationRounds = 10;

        static readonly Dictionary<SpellId, SpellDef> Defs = Build();

        public static SpellDef Get(SpellId id) => Defs[id];

        public static IEnumerable<SpellDef> All => Defs.Values;

        static readonly SpellChoice[] Choices =
        {
            new SpellChoice
            {
                Level = 1, Title = "Заговоры", PickCount = 2,
                Options = new[] { SpellId.FireBolt, SpellId.RayOfFrost, SpellId.BladeWard, SpellId.TrueStrike }
            },
            new SpellChoice
            {
                Level = 2, Title = "Заклинания 1-го круга", PickCount = 2,
                Options = new[] { SpellId.WitchBolt, SpellId.Thunderwave, SpellId.MagicMissile, SpellId.Shield, SpellId.FalseLife }
            },
            new SpellChoice
            {
                Level = 3, Title = "Заклинания 2-го и 3-го кругов", PickCount = 2,
                Options = new[]
                {
                    SpellId.Shatter, SpellId.ElementalBreath, SpellId.StoneHand,
                    SpellId.Counterspell, SpellId.Fireball, SpellId.LightningBolt
                }
            },
            new SpellChoice
            {
                Level = 4, Title = "Заклинание 4-го круга", PickCount = 1,
                Options = new[] { SpellId.IceStorm, SpellId.AcidBomb }
            },
            new SpellChoice
            {
                Level = 5, Title = "Заклинание 5-го круга", PickCount = 1,
                Options = new[] { SpellId.MindStrike, SpellId.BladeDance }
            }
        };

        public static SpellChoice ChoiceForLevel(int level)
        {
            if (level < 1 || level > Choices.Length) throw new ArgumentOutOfRangeException(nameof(level));
            return Choices[level - 1];
        }

        /// <summary>
        /// Рост урона заговоров: вторая кость с 3-го уровня, третья — с 5-го (GDD, раздел 7.3).
        /// </summary>
        public static int CantripDiceCount(int level)
        {
            if (level >= 5) return 3;
            if (level >= 3) return 2;
            return 1;
        }

        static Dictionary<SpellId, SpellDef> Build()
        {
            var list = new[]
            {
                // ---------- Заговоры ----------
                new SpellDef
                {
                    Id = SpellId.FireBolt, NameRu = "Огненный снаряд", Circle = 0, Kind = SpellKind.RangedAttack,
                    RangeFeet = 120, Damage = DiceExpression.D(1, 10), DamageType = DamageType.Fire,
                    Summary = "Огненный сгусток летит в цель. Может промахнуться и погаснуть на стене.",
                    HowTo = "Наведи руку на врага, зажми курок и отпусти."
                },
                new SpellDef
                {
                    Id = SpellId.RayOfFrost, NameRu = "Луч холода", Circle = 0, Kind = SpellKind.RangedAttack,
                    RangeFeet = 60, Damage = DiceExpression.D(1, 8), DamageType = DamageType.Cold,
                    Summary = "Голубой луч ранит цель холодом; она покрывается инеем и замедляется до своего следующего хода.",
                    HowTo = "Наведи руку на врага, зажми курок и отпусти."
                },
                new SpellDef
                {
                    Id = SpellId.BladeWard, NameRu = "Защита от оружия", Circle = 0, Kind = SpellKind.Self,
                    Summary = "Мерцающий барьер вокруг рук: до твоего следующего хода удары оружием ранят слабее.",
                    HowTo = "Открой страницу и нажми курок."
                },
                new SpellDef
                {
                    Id = SpellId.TrueStrike, NameRu = "Меткий удар", Circle = 0, Kind = SpellKind.Mark,
                    RangeFeet = 30, Concentration = true,
                    Summary = "Над целью вспыхивает знак-прицел: в следующем ходу твоя первая атака по ней будет точнее.",
                    HowTo = "Наведи руку на врага, зажми курок и отпусти."
                },

                // ---------- 1-й круг ----------
                new SpellDef
                {
                    Id = SpellId.WitchBolt, NameRu = "Ведьмин снаряд", Circle = 1, Kind = SpellKind.RangedAttack,
                    RangeFeet = 30, Damage = DiceExpression.D(1, 12), DamageType = DamageType.Lightning, Concentration = true,
                    Summary = "Электрическая дуга связывает руку и цель. Пока связь держится, каждый ход ею можно бить ту же цель без промаха.",
                    HowTo = "Наведи руку и отпусти курок. В следующие ходы снова нажимай курок на этой странице, чтобы дуга ударила ещё раз."
                },
                new SpellDef
                {
                    Id = SpellId.Thunderwave, NameRu = "Волна грома", Circle = 1, Kind = SpellKind.Area,
                    Shape = AreaShape.Cube, SizeFeet = 15, SaveAbility = Ability.Constitution,
                    Damage = DiceExpression.D(2, 8), DamageType = DamageType.Thunder,
                    Summary = "Ударная волна от ладоней бьёт врагов перед тобой и отбрасывает тех, кто не устоял.",
                    HowTo = "Повернись к врагам, зажми курок и отпусти."
                },
                new SpellDef
                {
                    Id = SpellId.MagicMissile, NameRu = "Волшебные стрелы", Circle = 1, Kind = SpellKind.AutoHit,
                    RangeFeet = 120, Damage = DiceExpression.D(1, 4, 1), DamageType = DamageType.Force,
                    Summary = "Три светящихся дротика сами находят цель и никогда не промахиваются.",
                    HowTo = "Наведи руку на врага, зажми курок и отпусти."
                },
                new SpellDef
                {
                    Id = SpellId.Shield, NameRu = "Щит", Circle = 1, Kind = SpellKind.Reaction,
                    Summary = "Реакция в ход противников: прозрачная плоскость отбивает удары до начала твоего следующего хода.",
                    HowTo = "Когда враг замахивается, выстави открытую ладонь вперёд, пальцами вверх."
                },
                new SpellDef
                {
                    Id = SpellId.FalseLife, NameRu = "Псевдожизнь", Circle = 1, Kind = SpellKind.Self,
                    Damage = DiceExpression.D(1, 4, 4),
                    Summary = "Тёмная аура окутывает руки и принимает на себя первые удары.",
                    HowTo = "Открой страницу и нажми курок."
                },

                // ---------- 2-й и 3-й круги ----------
                new SpellDef
                {
                    Id = SpellId.Shatter, NameRu = "Дребезги", Circle = 2, Kind = SpellKind.Area,
                    Shape = AreaShape.Sphere, SizeFeet = 10, RangeFeet = 60, SaveAbility = Ability.Constitution,
                    Damage = DiceExpression.D(3, 8), DamageType = DamageType.Thunder,
                    Summary = "Звенящий взрыв в выбранной точке: воздух «трескается», как стекло.",
                    HowTo = "Наведи руку на точку, зажми курок и отпусти."
                },
                new SpellDef
                {
                    Id = SpellId.ElementalBreath, NameRu = "Стихийный выдох", Circle = 2, Kind = SpellKind.Area,
                    Shape = AreaShape.Cone, SizeFeet = 15, SaveAbility = Ability.Dexterity,
                    Damage = DiceExpression.D(3, 6), DamageType = DamageType.Fire, Concentration = true,
                    Summary = "Ты выдыхаешь конус выбранной стихии. Пока держится концентрация, выдыхать можно каждый ход.",
                    HowTo = "Поднеси руку ко рту и нажми курок. Стихия меняется стиком руки с гримуаром вверх или вниз."
                },
                new SpellDef
                {
                    Id = SpellId.StoneHand, NameRu = "Каменная длань", Circle = 2, Kind = SpellKind.TargetSave,
                    RangeFeet = 30, SaveAbility = Ability.Strength,
                    Damage = DiceExpression.D(2, 6), DamageType = DamageType.Bludgeoning, Concentration = true,
                    Summary = "Из пола вырастает каменная рука, сжимает врага и не даёт ему двигаться. В следующие ходы её можно сжимать снова.",
                    HowTo = "Наведи руку на врага, зажми курок и отпусти."
                },
                new SpellDef
                {
                    Id = SpellId.Counterspell, NameRu = "Контрзаклинание", Circle = 3, Kind = SpellKind.Reaction,
                    RangeFeet = 60,
                    Summary = "Реакция в ход противников: заклинание врага рассыпается искрами. Сильные заклинания прервать труднее.",
                    HowTo = "Когда враг творит заклинание, направь на него руку и сожми кулак."
                },
                new SpellDef
                {
                    Id = SpellId.Fireball, NameRu = "Огненный шар", Circle = 3, Kind = SpellKind.Area,
                    Shape = AreaShape.Sphere, SizeFeet = 20, RangeFeet = 150, SaveAbility = Ability.Dexterity,
                    Damage = DiceExpression.D(8, 6), DamageType = DamageType.Fire,
                    Summary = "Огненная бусина летит в точку и взрывается, накрывая большую часть комнаты.",
                    HowTo = "Наведи руку на точку, зажми курок и отпусти."
                },
                new SpellDef
                {
                    Id = SpellId.LightningBolt, NameRu = "Молния", Circle = 3, Kind = SpellKind.Area,
                    Shape = AreaShape.Line, SizeFeet = 100, SaveAbility = Ability.Dexterity,
                    Damage = DiceExpression.D(8, 6), DamageType = DamageType.Lightning,
                    Summary = "Ослепительная линия от руки до стены поражает всех на пути.",
                    HowTo = "Наведи руку вдоль ряда врагов, зажми курок и отпусти."
                },

                // ---------- 4-й круг ----------
                new SpellDef
                {
                    Id = SpellId.IceStorm, NameRu = "Град", Circle = 4, Kind = SpellKind.Area,
                    Shape = AreaShape.Cylinder, SizeFeet = 20, RangeFeet = 300, SaveAbility = Ability.Dexterity,
                    Damage = DiceExpression.D(4, 6), DamageType = DamageType.Cold,
                    Summary = "С потолка сыплются ледяные глыбы; на полу остаётся лёд, и враги замедляются.",
                    HowTo = "Наведи руку на точку, зажми курок и отпусти."
                },
                new SpellDef
                {
                    Id = SpellId.AcidBomb, NameRu = "Кислотная бомба", Circle = 4, Kind = SpellKind.Area,
                    Shape = AreaShape.Sphere, SizeFeet = 20, RangeFeet = 150, SaveAbility = Ability.Dexterity,
                    Damage = DiceExpression.D(10, 4), DamageType = DamageType.Acid,
                    Summary = "Изумрудная сфера лопается: кислота жжёт врагов сразу и ещё раз в конце их хода.",
                    HowTo = "Наведи руку на точку, зажми курок и отпусти."
                },

                // ---------- 5-й круг ----------
                new SpellDef
                {
                    Id = SpellId.MindStrike, NameRu = "Удар по разуму", Circle = 5, Kind = SpellKind.Area,
                    Shape = AreaShape.Sphere, SizeFeet = 20, RangeFeet = 120, SaveAbility = Ability.Intelligence,
                    Damage = DiceExpression.D(8, 6), DamageType = DamageType.Psychic,
                    Summary = "Беззвучная вспышка: враги хватаются за головы, а их удары надолго теряют точность.",
                    HowTo = "Наведи руку на точку, зажми курок и отпусти."
                },
                new SpellDef
                {
                    Id = SpellId.BladeDance, NameRu = "Танец клинков", Circle = 5, Kind = SpellKind.MultiAttack,
                    RangeFeet = 30, Damage = DiceExpression.D(6, 10), DamageType = DamageType.Force,
                    Summary = "Призрачные клинки срываются с руки и по очереди бьют до пяти врагов. Ты остаёшься на месте.",
                    HowTo = "Взмахни рукой с зажатым курком и отпусти его."
                }
            };

            var map = new Dictionary<SpellId, SpellDef>();
            foreach (var def in list) map[def.Id] = def;
            return map;
        }
    }

    /// <summary>
    /// Ячейки заклинаний по кругам. Таблица из GDD (раздел 7.3):
    /// ур.1 — 0/0/0/0/0, ур.2 — 3/0/0/0/0, ур.3 — 4/3/2/0/0, ур.4 — 4/3/3/1/0, ур.5 — 4/3/3/3/2.
    /// </summary>
    public sealed class SpellSlots
    {
        public const int MaxCircle = 5;

        static readonly int[][] Table =
        {
            new[] { 0, 0, 0, 0, 0 },
            new[] { 3, 0, 0, 0, 0 },
            new[] { 4, 3, 2, 0, 0 },
            new[] { 4, 3, 3, 1, 0 },
            new[] { 4, 3, 3, 3, 2 }
        };

        readonly int[] _max = new int[MaxCircle];
        readonly int[] _current = new int[MaxCircle];

        public static int SlotsFor(int level, int circle)
        {
            if (level < 1 || level > Table.Length || circle < 1 || circle > MaxCircle) return 0;
            return Table[level - 1][circle - 1];
        }

        /// <summary>Устанавливает максимум по уровню и полностью восстанавливает ячейки.</summary>
        public void SetForLevel(int level)
        {
            for (int circle = 1; circle <= MaxCircle; circle++)
            {
                _max[circle - 1] = SlotsFor(level, circle);
                _current[circle - 1] = _max[circle - 1];
            }
        }

        public void RestoreAll()
        {
            for (int i = 0; i < MaxCircle; i++) _current[i] = _max[i];
        }

        public int Max(int circle) => circle >= 1 && circle <= MaxCircle ? _max[circle - 1] : 0;
        public int Available(int circle) => circle >= 1 && circle <= MaxCircle ? _current[circle - 1] : 0;

        public bool TrySpend(int circle)
        {
            if (Available(circle) <= 0) return false;
            _current[circle - 1]--;
            return true;
        }

        public override string ToString()
        {
            return Available(1) + "/" + Available(2) + "/" + Available(3) + "/" + Available(4) + "/" + Available(5);
        }
    }
}
