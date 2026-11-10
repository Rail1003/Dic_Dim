using System;
using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    public enum CastStatus
    {
        Success,
        NotAWizard,
        UnknownSpell,
        /// <summary>Заклинание-реакция: применяется в ход противников отдельным вызовом.</summary>
        IsReaction,
        WrongPhase,
        /// <summary>За одно время действия волшебник творит только одно заклинание.</summary>
        ActionAlreadyUsed,
        /// <summary>Ячейки нужного круга израсходованы.</summary>
        NoSlot,
        NoTarget
    }

    public enum CounterspellOutcome { Unavailable, NoSlot, Failed, Success }

    public sealed class SpellTargetOutcome
    {
        public Monster Target;
        public bool AttackRolled;
        public bool Hit;
        public bool Critical;
        public bool SaveRolled;
        public bool Saved;
        public int Damage;
        public bool Killed;
        public bool Pushed;
        public bool Restrained;
    }

    public sealed class SpellCastResult
    {
        public CastStatus Status;
        public SpellId Spell;
        /// <summary>Не новое заклинание, а поддержание уже действующего (ячейка не тратится).</summary>
        public bool Sustained;
        public int TemporaryHitPoints;
        public readonly List<SpellTargetOutcome> Outcomes = new List<SpellTargetOutcome>();

        public bool Ok => Status == CastStatus.Success;
    }

    /// <summary>
    /// Цели заклинания. Геометрию (кто попал в область) определяет игровой слой,
    /// правила решают исход бросками.
    /// </summary>
    public sealed class SpellTargeting
    {
        public Monster Primary;
        public IReadOnlyList<Monster> Area;
        /// <summary>Стихия «Стихийного выдоха».</summary>
        public DamageType Element = DamageType.Fire;
    }

    public sealed partial class CombatEngine
    {
        static readonly Monster[] NoMonsters = new Monster[0];

        static bool IsSustainable(SpellId id)
        {
            return id == SpellId.WitchBolt || id == SpellId.ElementalBreath || id == SpellId.StoneHand;
        }

        /// <summary>Можно ли сейчас сотворить заклинание (без траты ресурсов) — для подсказок интерфейса.</summary>
        public CastStatus CanCast(SpellId id)
        {
            var wizard = Wizard;
            if (wizard == null) return CastStatus.NotAWizard;
            if (!wizard.Knows(id)) return CastStatus.UnknownSpell;
            var def = SpellCatalog.Get(id);
            if (def.IsReaction) return CastStatus.IsReaction;
            if (Turns.Phase != TurnPhase.PlayerAction) return CastStatus.WrongPhase;
            if (wizard.ActionUsedThisWindow) return CastStatus.ActionAlreadyUsed;
            bool sustain = IsSustainable(id) && wizard.IsConcentratingOn(id);
            if (!sustain && def.Circle > 0 && wizard.Slots.Available(def.Circle) <= 0) return CastStatus.NoSlot;
            return CastStatus.Success;
        }

        /// <summary>
        /// Волшебник выпустил заклинание. За одно время действия — только одно заклинание;
        /// заговоры бесплатны, заклинания 1–5-го кругов расходуют ячейку своего круга.
        /// </summary>
        public SpellCastResult CastSpell(SpellId id, SpellTargeting targeting)
        {
            var result = new SpellCastResult { Spell = id };
            var wizard = Wizard;
            if (wizard == null) { result.Status = CastStatus.NotAWizard; return result; }
            if (!wizard.Knows(id)) { result.Status = CastStatus.UnknownSpell; return result; }

            var def = SpellCatalog.Get(id);
            if (def.IsReaction) { result.Status = CastStatus.IsReaction; return result; }
            if (Turns.Phase != TurnPhase.PlayerAction) { result.Status = CastStatus.WrongPhase; return result; }
            if (wizard.ActionUsedThisWindow) { result.Status = CastStatus.ActionAlreadyUsed; return result; }

            if (targeting == null) targeting = new SpellTargeting();
            var primary = targeting.Primary != null && targeting.Primary.IsAlive ? targeting.Primary : null;
            var area = AliveOnly(targeting.Area);

            bool sustain = IsSustainable(id) && wizard.IsConcentratingOn(id);
            if (sustain && primary == null) primary = AliveOrNull(wizard.Concentration.Target);

            // Заговор-атака без цели просто улетает в стену; заклинанию с ячейкой цель обязательна.
            if (def.NeedsTarget && primary == null && (def.Circle > 0 || def.Kind == SpellKind.Mark))
            {
                result.Status = CastStatus.NoTarget;
                return result;
            }

            if (!sustain && def.Circle > 0 && !wizard.Slots.TrySpend(def.Circle))
            {
                Publish(new CombatEvent
                {
                    Type = CombatEventType.NoSpellSlot, Source = wizard, Spell = id, Amount = def.Circle,
                    Detail = "«" + def.NameRu + "»: ячейки " + def.Circle + "-го круга израсходованы"
                });
                result.Status = CastStatus.NoSlot;
                return result;
            }

            wizard.ActionUsedThisWindow = true;
            result.Sustained = sustain;

            Publish(new CombatEvent
            {
                Type = CombatEventType.SpellCast, Source = wizard, Target = primary, Spell = id,
                Detail = "«" + def.NameRu + "»" +
                         (sustain ? ": поддержание, ячейка не тратится"
                             : def.Circle > 0 ? ": ячейка " + def.Circle + "-го круга, осталось " + wizard.Slots
                             : ": заговор")
            });

            if (sustain) wizard.Concentration.UsedThisWindow = true;
            else if (def.Concentration) BeginConcentration(wizard, id, primary, targeting.Element);

            switch (id)
            {
                case SpellId.FireBolt:
                    if (primary != null)
                        result.Outcomes.Add(SpellAttack(def, primary,
                            new DiceExpression(SpellCatalog.CantripDiceCount(wizard.Level), 10), DamageType.Fire));
                    else Info("«Огненный снаряд» пролетел мимо и погас на стене");
                    break;

                case SpellId.RayOfFrost:
                    if (primary != null)
                    {
                        var outcome = SpellAttack(def, primary,
                            new DiceExpression(SpellCatalog.CantripDiceCount(wizard.Level), 8), DamageType.Cold);
                        result.Outcomes.Add(outcome);
                        if (outcome.Hit && primary.IsAlive)
                            ApplyStatus(primary, StatusKind.Slowed, 1, 0, primary.Name + " замедлен до своего следующего хода");
                    }
                    else Info("«Луч холода» прошёл мимо");
                    break;

                case SpellId.BladeWard:
                    ApplyStatus(wizard, StatusKind.BladeWard, 1, 0,
                        "«Защита от оружия»: сопротивление дробящему, колющему и рубящему урону на 1 раунд");
                    break;

                case SpellId.TrueStrike:
                    ApplyStatus(primary, StatusKind.TrueStrikeMark, -1, Turns.Round,
                        "«Меткий удар»: преимущество на первую атаку по цели в следующем раунде — " + primary.Name);
                    break;

                case SpellId.WitchBolt:
                    CastWitchBolt(result, def, wizard, primary, sustain);
                    break;

                case SpellId.Thunderwave:
                    AreaSave(result, def, area, Ability.Constitution, def.Damage.Roll(Rng), DamageType.Thunder,
                        (monster, outcome) => outcome.Pushed = true);
                    break;

                case SpellId.MagicMissile:
                    CastMagicMissile(result, def, primary, area);
                    break;

                case SpellId.FalseLife:
                {
                    var roll = def.Damage.Roll(Rng);
                    wizard.Hp.GrantTemporary(roll.Total);
                    wizard.FalseLifeTimeLeft = Wizard.FalseLifeDurationSeconds;
                    result.TemporaryHitPoints = roll.Total;
                    Emit(CombatEventType.TemporaryHitPointsGained, wizard, wizard,
                        "«Псевдожизнь»: " + roll.Text + " временных хитов; сейчас " + wizard.Hp.Temporary, roll.Total);
                    break;
                }

                case SpellId.Shatter:
                    AreaSave(result, def, area, Ability.Constitution, def.Damage.Roll(Rng), DamageType.Thunder, null);
                    break;

                case SpellId.ElementalBreath:
                {
                    var concentration = wizard.Concentration;
                    if (concentration != null) concentration.Element = targeting.Element;
                    AreaSave(result, def, area, Ability.Dexterity, def.Damage.Roll(Rng), targeting.Element, null);
                    break;
                }

                case SpellId.StoneHand:
                    CastStoneHand(result, def, wizard, primary, sustain);
                    break;

                case SpellId.Fireball:
                    AreaSave(result, def, area, Ability.Dexterity, def.Damage.Roll(Rng), DamageType.Fire, null);
                    break;

                case SpellId.LightningBolt:
                    AreaSave(result, def, area, Ability.Dexterity, def.Damage.Roll(Rng), DamageType.Lightning, null);
                    break;

                case SpellId.IceStorm:
                {
                    // 2к8 дробящего + 4к6 холодом; местность становится труднопроходимой — все в области замедлены.
                    var bludgeoning = new DiceExpression(2, 8).Roll(Rng);
                    var cold = def.Damage.Roll(Rng);
                    var total = new DiceResult(bludgeoning.Total + cold.Total, bludgeoning.Text + " + " + cold.Text);
                    AreaSave(result, def, area, Ability.Dexterity, total, DamageType.Cold, null);
                    foreach (var monster in area)
                        if (monster.IsAlive) monster.AddEffect(StatusKind.Slowed, 1);
                    Info("«Град»: лёд на полу, враги в области замедлены на свой следующий ход");
                    break;
                }

                case SpellId.AcidBomb:
                    AreaSave(result, def, area, Ability.Dexterity, def.Damage.Roll(Rng), DamageType.Acid,
                        (monster, outcome) => monster.AddEffect(StatusKind.AcidBurn, -1, 5));
                    break;

                case SpellId.MindStrike:
                    AreaSave(result, def, area, Ability.Intelligence, def.Damage.Roll(Rng), DamageType.Psychic,
                        (monster, outcome) => monster.AddEffect(StatusKind.MindStrike, SpellCatalog.ConcentrationRounds));
                    break;

                case SpellId.BladeDance:
                    CastBladeDance(result, def, primary, area);
                    break;
            }

            return result;
        }

        // ------------------------------------------------------------------ отдельные заклинания

        void CastWitchBolt(SpellCastResult result, SpellDef def, Wizard wizard, Monster primary, bool sustain)
        {
            if (sustain)
            {
                // Поддержание: дуга автоматически бьёт ту же цель, бросок атаки не нужен.
                var target = AliveOrNull(wizard.Concentration.Target);
                if (target == null)
                {
                    EndConcentration("цель дуги потеряна");
                    return;
                }

                var damage = def.Damage.Roll(Rng);
                int dealt = ApplyMonsterDamage(target, damage.Total, DamageType.Lightning, false, out bool fortitude, out string note);
                result.Outcomes.Add(new SpellTargetOutcome { Target = target, Hit = true, Damage = dealt, Killed = !target.IsAlive });
                Publish(new CombatEvent
                {
                    Type = CombatEventType.AttackHit, Source = wizard, Target = target, Amount = dealt,
                    DamageType = DamageType.Lightning, Spell = def.Id,
                    Detail = "«Ведьмин снаряд» (дуга) → " + target.Name + ": урон " + damage.Text + note + "; " + MonsterSummary(target)
                });
                ReportMonsterCondition(target, fortitude);
                return;
            }

            var outcome = SpellAttack(def, primary, def.Damage, DamageType.Lightning);
            result.Outcomes.Add(outcome);
            if (!outcome.Hit) EndConcentration("дуга не достала цель");
        }

        void CastMagicMissile(SpellCastResult result, SpellDef def, Monster primary, IReadOnlyList<Monster> area)
        {
            // Три дротика по 1к4 + 1; попадают автоматически. Если цель пала, остальные летят в следующую.
            for (int dart = 0; dart < 3; dart++)
            {
                var target = AliveOrNull(primary);
                if (target == null)
                {
                    foreach (var monster in area)
                    {
                        if (!monster.IsAlive) continue;
                        target = monster;
                        break;
                    }
                }
                if (target == null) break;

                var damage = def.Damage.Roll(Rng);
                int dealt = ApplyMonsterDamage(target, damage.Total, DamageType.Force, false, out bool fortitude, out string note);
                result.Outcomes.Add(new SpellTargetOutcome { Target = target, Hit = true, Damage = dealt, Killed = !target.IsAlive });
                Publish(new CombatEvent
                {
                    Type = CombatEventType.AttackHit, Source = Player, Target = target, Amount = dealt,
                    DamageType = DamageType.Force, Spell = def.Id,
                    Detail = "«Волшебные стрелы», дротик " + (dart + 1) + " → " + target.Name + ": урон " + damage.Text + note +
                             "; " + MonsterSummary(target)
                });
                ReportMonsterCondition(target, fortitude);
            }
        }

        void CastStoneHand(SpellCastResult result, SpellDef def, Wizard wizard, Monster primary, bool sustain)
        {
            var concentration = wizard.Concentration;
            var held = concentration != null ? AliveOrNull(concentration.Target) : null;
            bool crush = sustain && held != null && held.Has(StatusKind.Restrained) && (primary == null || primary == held);
            var target = crush ? held : primary;
            if (target == null) return;

            if (sustain && !crush)
            {
                // Рука переносится на новую цель.
                if (held != null && held != target) held.RemoveEffect(StatusKind.Restrained);
                concentration.Target = target;
            }

            var outcome = new SpellTargetOutcome { Target = target, SaveRolled = true };
            bool saved = RollMonsterSave(target, Ability.Strength, wizard.SpellSaveDc, out string saveText);
            outcome.Saved = saved;

            int amount = 0;
            string damageText = "";
            if (!saved || crush)
            {
                var damage = def.Damage.Roll(Rng);
                amount = saved ? damage.Total / 2 : damage.Total;
                damageText = ", урон " + damage.Text + (saved ? " / 2" : "");
            }

            int dealt = ApplyMonsterDamage(target, amount, DamageType.Bludgeoning, false, out bool fortitude, out string note);
            outcome.Damage = dealt;
            outcome.Killed = !target.IsAlive;

            if (!saved && target.IsAlive)
            {
                target.AddEffect(StatusKind.Restrained, -1);
                outcome.Restrained = true;
            }

            Publish(new CombatEvent
            {
                Type = saved ? CombatEventType.EnemySaveSucceeded : CombatEventType.EnemySaveFailed,
                Source = wizard, Target = target, Amount = dealt, DamageType = DamageType.Bludgeoning, Spell = def.Id,
                Detail = "«Каменная длань»" + (crush ? " (сжатие)" : "") + " → " + target.Name + ": " + saveText + damageText + note +
                         (outcome.Restrained ? ", цель опутана" : "") + "; " + MonsterSummary(target)
            });
            ReportMonsterCondition(target, fortitude);
            result.Outcomes.Add(outcome);
        }

        void CastBladeDance(SpellCastResult result, SpellDef def, Monster primary, IReadOnlyList<Monster> area)
        {
            // До пяти существ: рукопашная атака заклинанием по каждому.
            var targets = new List<Monster>();
            if (primary != null) targets.Add(primary);
            foreach (var monster in area)
            {
                if (targets.Count >= 5) break;
                if (monster.IsAlive && !targets.Contains(monster)) targets.Add(monster);
            }

            foreach (var target in targets)
                result.Outcomes.Add(SpellAttack(def, target, def.Damage, DamageType.Force));
        }

        // ------------------------------------------------------------------ общие механики заклинаний

        /// <summary>Атака заклинанием: к20 + мод. Интеллекта + мастерство против КД цели.</summary>
        SpellTargetOutcome SpellAttack(SpellDef def, Monster target, DiceExpression dice, DamageType type)
        {
            var wizard = Wizard;
            var outcome = new SpellTargetOutcome { Target = target, AttackRolled = true };

            bool advantage = ConsumeTrueStrike(target) | target.Has(StatusKind.Restrained);
            var roll = Dice.D20(Rng, Dice.Combine(advantage, false));
            int bonus = wizard.SpellAttackBonus;
            int total = roll.Natural + bonus;
            bool critical = roll.Natural == 20;
            bool hit = roll.Natural != 1 && (critical || total >= target.ArmorClass);

            string head = "«" + def.NameRu + "» → " + target.Name + ": " + roll.Describe() + " +" + bonus + " = " + total +
                          " против КД " + target.ArmorClass;

            if (!hit)
            {
                Publish(new CombatEvent
                {
                    Type = CombatEventType.AttackMiss, Source = wizard, Target = target, Spell = def.Id,
                    Detail = head + " → промах"
                });
                return outcome;
            }

            var damage = dice.Roll(Rng, critical);
            int dealt = ApplyMonsterDamage(target, damage.Total, type, critical, out bool fortitude, out string note);
            outcome.Hit = true;
            outcome.Critical = critical;
            outcome.Damage = dealt;
            outcome.Killed = !target.IsAlive;

            Publish(new CombatEvent
            {
                Type = critical ? CombatEventType.AttackCritical : CombatEventType.AttackHit,
                Source = wizard, Target = target, Amount = dealt, DamageType = type, Spell = def.Id, Critical = critical,
                Detail = head + (critical ? " → КРИТ" : " → попадание") + ", урон " + damage.Text + note + "; " + MonsterSummary(target)
            });
            ReportMonsterCondition(target, fortitude);
            return outcome;
        }

        /// <summary>Спасбросок цели: к20 + модификатор цели против Сл заклинания.</summary>
        bool RollMonsterSave(Monster monster, Ability ability, int dc, out string text)
        {
            // Опутанная цель совершает спасброски Ловкости с помехой.
            bool disadvantage = ability == Ability.Dexterity && monster.Has(StatusKind.Restrained);
            var roll = Dice.D20(Rng, Dice.Combine(false, disadvantage));
            int modifier = monster.SaveModifier(ability);
            int total = roll.Natural + modifier;
            bool saved = total >= dc;
            text = "спасбросок (" + ability + ") " + roll.Describe() + (modifier >= 0 ? " +" : " ") + modifier + " = " + total +
                   " против Сл " + dc + (saved ? " → успех" : " → провал");
            return saved;
        }

        /// <summary>Заклинание по области: урон бросается один раз, каждая цель делает спасбросок; при успехе — половина.</summary>
        void AreaSave(SpellCastResult result, SpellDef def, IReadOnlyList<Monster> targets, Ability ability,
            DiceResult damage, DamageType type, Action<Monster, SpellTargetOutcome> onFailed)
        {
            int dc = Wizard.SpellSaveDc;
            if (targets.Count == 0)
            {
                Info("«" + def.NameRu + "»: в области никого нет (урон " + damage.Text + ")");
                return;
            }

            foreach (var monster in targets)
            {
                if (!monster.IsAlive) continue;

                var outcome = new SpellTargetOutcome { Target = monster, SaveRolled = true };
                bool saved = RollMonsterSave(monster, ability, dc, out string saveText);
                outcome.Saved = saved;

                int amount = saved ? damage.Total / 2 : damage.Total;
                int dealt = ApplyMonsterDamage(monster, amount, type, false, out bool fortitude, out string note);
                outcome.Damage = dealt;
                outcome.Killed = !monster.IsAlive;

                if (!saved && monster.IsAlive && onFailed != null) onFailed(monster, outcome);
                else if (!saved && onFailed != null && def.Id == SpellId.Thunderwave) outcome.Pushed = true;

                Publish(new CombatEvent
                {
                    Type = saved ? CombatEventType.EnemySaveSucceeded : CombatEventType.EnemySaveFailed,
                    Source = Player, Target = monster, Amount = dealt, DamageType = type, Spell = def.Id,
                    Detail = "«" + def.NameRu + "» → " + monster.Name + ": " + saveText + ", урон " + damage.Text +
                             (saved ? " / 2 = " + amount : "") + note + "; " + MonsterSummary(monster)
                });
                ReportMonsterCondition(monster, fortitude);
                result.Outcomes.Add(outcome);
            }
        }

        static IReadOnlyList<Monster> AliveOnly(IReadOnlyList<Monster> monsters)
        {
            if (monsters == null || monsters.Count == 0) return NoMonsters;
            var alive = new List<Monster>(monsters.Count);
            foreach (var monster in monsters)
                if (monster != null && monster.IsAlive && !alive.Contains(monster)) alive.Add(monster);
            return alive;
        }

        static Monster AliveOrNull(Monster monster)
        {
            return monster != null && monster.IsAlive ? monster : null;
        }

        // ------------------------------------------------------------------ концентрация

        void BeginConcentration(Wizard wizard, SpellId id, Monster target, DamageType element)
        {
            if (wizard.Concentration != null) EndConcentration("новое заклинание с концентрацией");
            wizard.Concentration = new Concentration
            {
                Spell = id, Target = target, Element = element, StartedRound = Turns.Round, UsedThisWindow = true,
                // «Меткий удар» держится один раунд — до следующего времени действия включительно.
                RoundsLeft = id == SpellId.TrueStrike ? 2 : SpellCatalog.ConcentrationRounds
            };
        }

        /// <summary>Прерывает концентрацию и снимает связанные с ней эффекты. reason == null — без события.</summary>
        void EndConcentration(string reason)
        {
            var wizard = Wizard;
            if (wizard == null || wizard.Concentration == null) return;

            var concentration = wizard.Concentration;
            wizard.Concentration = null;

            if (concentration.Target != null)
            {
                if (concentration.Spell == SpellId.StoneHand) concentration.Target.RemoveEffect(StatusKind.Restrained);
                if (concentration.Spell == SpellId.TrueStrike) concentration.Target.RemoveEffect(StatusKind.TrueStrikeMark);
            }

            if (reason == null) return;
            Publish(new CombatEvent
            {
                Type = CombatEventType.ConcentrationEnded, Source = wizard, Target = concentration.Target,
                Spell = concentration.Spell,
                Detail = "Концентрация на «" + SpellCatalog.Get(concentration.Spell).NameRu + "» прервана: " + reason
            });
        }

        /// <summary>Получив урон, волшебник делает спасбросок Телосложения со Сл 10 или половина урона.</summary>
        void CheckConcentration(int damage)
        {
            var wizard = Wizard;
            if (wizard == null || wizard.Concentration == null || damage <= 0) return;

            int dc = Math.Max(10, damage / 2);
            if (!PlayerSave(Ability.Constitution, dc, out string text)) EndConcentration("получен урон — " + text);
            else Info("Концентрация удержана: " + text);
        }

        // ------------------------------------------------------------------ реакции в ход противников

        /// <summary>«Щит»: +5 к КД до начала следующего хода волшебника. Одна реакция за раунд.</summary>
        public CastStatus CastShieldReaction()
        {
            var wizard = Wizard;
            if (wizard == null) return CastStatus.NotAWizard;
            if (!wizard.Knows(SpellId.Shield)) return CastStatus.UnknownSpell;
            if (Turns.Phase != TurnPhase.EnemyTurn) return CastStatus.WrongPhase;
            if (wizard.ReactionUsedThisRound || wizard.Has(StatusKind.ShieldSpell)) return CastStatus.ActionAlreadyUsed;

            if (!wizard.Slots.TrySpend(1))
            {
                Publish(new CombatEvent
                {
                    Type = CombatEventType.NoSpellSlot, Source = wizard, Spell = SpellId.Shield, Amount = 1,
                    Detail = "«Щит»: ячейки 1-го круга израсходованы"
                });
                return CastStatus.NoSlot;
            }

            wizard.ReactionUsedThisRound = true;
            wizard.AddEffect(StatusKind.ShieldSpell, 1);
            Publish(new CombatEvent
            {
                Type = CombatEventType.SpellCast, Source = wizard, Spell = SpellId.Shield,
                Detail = "«Щит» (реакция): +" + Wizard.ShieldSpellBonus + " к КД до следующего хода, КД " + wizard.ArmorClass +
                         "; ячейки " + wizard.Slots
            });
            return CastStatus.Success;
        }

        /// <summary>
        /// «Контрзаклинание»: заклинание 3-го круга и ниже прерывается автоматически,
        /// более высокого — по проверке Интеллекта со Сл 10 + круг заклинания.
        /// </summary>
        public CounterspellOutcome TryCounterspell(Monster caster, MonsterSpellDef spell)
        {
            var wizard = Wizard;
            if (wizard == null || !wizard.Knows(SpellId.Counterspell)) return CounterspellOutcome.Unavailable;
            if (Turns.Phase != TurnPhase.EnemyTurn || wizard.ReactionUsedThisRound) return CounterspellOutcome.Unavailable;
            if (caster == null || !caster.IsAlive || spell == null) return CounterspellOutcome.Unavailable;

            if (!wizard.Slots.TrySpend(3))
            {
                Publish(new CombatEvent
                {
                    Type = CombatEventType.NoSpellSlot, Source = wizard, Spell = SpellId.Counterspell, Amount = 3,
                    Detail = "«Контрзаклинание»: ячейки 3-го круга израсходованы"
                });
                return CounterspellOutcome.NoSlot;
            }

            wizard.ReactionUsedThisRound = true;
            bool success = spell.Circle <= 3;
            string detail = "«Контрзаклинание» против «" + spell.NameRu + "» (" + spell.Circle + "-й круг)";

            if (success)
            {
                detail += ": прервано автоматически";
            }
            else
            {
                int dc = 10 + spell.Circle;
                var roll = Dice.D20(Rng);
                int modifier = wizard.Abilities.Modifier(Ability.Intelligence);
                int total = roll.Natural + modifier;
                success = total >= dc;
                detail += ": проверка Интеллекта " + roll.Describe() + " +" + modifier + " = " + total + " против Сл " + dc +
                          (success ? " → прервано" : " → не удалось");
            }

            Publish(new CombatEvent
            {
                Type = success ? CombatEventType.SpellCountered : CombatEventType.CounterspellFailed,
                Source = wizard, Target = caster, Spell = SpellId.Counterspell, ActionName = spell.NameRu,
                Detail = detail + "; ячейки " + wizard.Slots
            });

            if (!success) return CounterspellOutcome.Failed;
            caster.SpendSpell(spell);
            return CounterspellOutcome.Success;
        }
    }
}
