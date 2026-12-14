using System;
using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    public enum AttackDenied { None, WrongPhase, ActionAlreadyUsed, InvalidTarget }

    public sealed class AttackResult
    {
        public AttackDenied Denied;
        public bool Hit;
        public bool Critical;
        public int Natural;
        public int Total;
        public int ArmorClass;
        public int Damage;
        public bool TargetKilled;
        public bool ShieldRaised;

        public bool Valid => Denied == AttackDenied.None;

        public static AttackResult Deny(AttackDenied reason) => new AttackResult { Denied = reason };
    }

    public enum DeathSaveOutcome { NotDying, Success, Failure, Revived, Dead }

    /// <summary>
    /// Движок правил (GDD, разделы 3 и 10): чистый C# без зависимостей от сцены и VR.
    /// Получает игровые события («меч коснулся скелета на достаточной скорости», «волшебник выпустил
    /// огненный снаряд в цель»), бросает кости и возвращает результат; о произошедшем сообщает
    /// именованными событиями через <see cref="ICombatEventSink"/>.
    /// </summary>
    public sealed partial class CombatEngine
    {
        readonly List<Monster> _monsters = new List<Monster>();
        readonly Dictionary<MonsterId, int> _spawnCounters = new Dictionary<MonsterId, int>();

        public IRandomSource Rng { get; }
        public ICombatEventSink Sink { get; set; }
        public PlayerCharacter Player { get; }
        public TurnManager Turns { get; } = new TurnManager();
        public IReadOnlyList<Monster> Monsters => _monsters;
        public int DeathSaveSuccesses { get; private set; }
        public int DeathSaveFailures { get; private set; }

        public Fighter Fighter => Player as Fighter;
        public Wizard Wizard => Player as Wizard;

        public CombatEngine(PlayerCharacter player, IRandomSource rng, ICombatEventSink sink = null)
        {
            Player = player ?? throw new ArgumentNullException(nameof(player));
            Rng = rng ?? throw new ArgumentNullException(nameof(rng));
            Sink = sink;
        }

        // ------------------------------------------------------------------ события

        void Publish(CombatEvent combatEvent)
        {
            Sink?.Emit(combatEvent);
        }

        void Emit(CombatEventType type, Combatant source, Combatant target, string detail, int amount = 0)
        {
            Publish(new CombatEvent { Type = type, Source = source, Target = target, Detail = detail, Amount = amount });
        }

        void Info(string detail)
        {
            Publish(new CombatEvent { Type = CombatEventType.Info, Detail = detail });
        }

        // ------------------------------------------------------------------ противники в бою

        public int AliveMonsters
        {
            get
            {
                int count = 0;
                foreach (var monster in _monsters)
                    if (monster.IsAlive) count++;
                return count;
            }
        }

        public Monster AddMonster(MonsterDef def)
        {
            _spawnCounters.TryGetValue(def.Id, out int index);
            index++;
            _spawnCounters[def.Id] = index;
            var monster = new Monster(def, def.Role == MonsterRole.Boss ? 0 : index);
            _monsters.Add(monster);
            Info("Появляется: " + monster.Name + " (КД " + monster.ArmorClass + ", хиты " + monster.Hp.Max + ")");
            return monster;
        }

        public void RemoveMonster(Monster monster)
        {
            _monsters.Remove(monster);
        }

        // ------------------------------------------------------------------ ходы

        /// <summary>Начало этапа: сбрасывает счётчик раундов и список противников.</summary>
        public void StartEncounter()
        {
            EndConcentration(null);
            Turns.Reset();
            _monsters.Clear();
            _spawnCounters.Clear();
            DeathSaveSuccesses = 0;
            DeathSaveFailures = 0;
        }

        /// <summary>Новая волна — аналог короткого отдыха: навыки воина восстанавливаются.</summary>
        public void NotifyWaveStarted()
        {
            Player.OnWaveStarted();
            Info("Новая волна: навыки воина восстановлены");
        }

        /// <summary>Начинает время действия игрока: 6 секунд на таймере.</summary>
        public void BeginPlayerTurn()
        {
            Turns.StartPlayerAction();

            // Эффекты на игроке («Защита от оружия», «Щит») действуют до начала его следующего хода.
            ReportExpired(Player, Player.TickEffects());

            var wizard = Wizard;
            if (wizard != null)
            {
                wizard.UsedDagger = false;
                wizard.ReactionUsedThisRound = false;
                var concentration = wizard.Concentration;
                if (concentration != null)
                {
                    concentration.UsedThisWindow = false;
                    if (concentration.StartedRound < Turns.Round)
                    {
                        concentration.RoundsLeft--;
                        if (concentration.RoundsLeft <= 0) EndConcentration("время концентрации вышло");
                    }
                }
            }

            Emit(CombatEventType.PlayerTurnStarted, Player, null,
                "Раунд " + Turns.Round + ": время действия " + TurnManager.ActionWindowSeconds + " с");
        }

        /// <summary>Ход времени: таймер времени действия и длительности в реальном времени.</summary>
        public void Tick(float deltaSeconds)
        {
            if (Wizard != null && deltaSeconds > 0f)
                Wizard.SpellCooldown = Math.Max(0f, Wizard.SpellCooldown - deltaSeconds);
            TickRealTimeEffects(deltaSeconds);

            switch (Turns.Tick(deltaSeconds))
            {
                case TurnTick.ActionSurgeStarted:
                    if (Wizard != null) Wizard.UsedDagger = false;
                    Emit(CombatEventType.ActionSurgeStarted, Player, null,
                        "«Всплеск действий»: второе время действия подряд, противники пропускают ход");
                    break;
                case TurnTick.PlayerActionEnded:
                    OnPlayerActionEnded();
                    break;
            }
        }

        /// <summary>Досрочно завершить время действия (например, врагов в комнате не осталось).</summary>
        public void EndPlayerTurnEarly()
        {
            if (Turns.Phase != TurnPhase.PlayerAction) return;
            Turns.EndPlayerAction();
            OnPlayerActionEnded();
        }

        void OnPlayerActionEnded()
        {
            // «Ведьмин снаряд» держится, только пока волшебник каждый ход тратит на него действие.
            var wizard = Wizard;
            if (wizard != null && wizard.Concentration != null &&
                wizard.Concentration.Spell == SpellId.WitchBolt && !wizard.Concentration.UsedThisWindow)
            {
                EndConcentration("дуга не поддержана в этом ходу");
            }

            Emit(CombatEventType.EnemyTurnStarted, null, Player, "Раунд " + Turns.Round + ": ход противников");
        }

        /// <summary>Ход противников закончен — таймер обновляется, начинается новое время действия.</summary>
        public void FinishEnemyTurn()
        {
            if (Turns.Phase != TurnPhase.EnemyTurn) return;
            BeginPlayerTurn();
        }

        public void StopCombat()
        {
            EndConcentration(null);
            Turns.Stop();
        }

        void TickRealTimeEffects(float deltaSeconds)
        {
            var fighter = Fighter;
            if (fighter != null && fighter.TickAdrenaline(deltaSeconds))
            {
                bool hadTemporary = fighter.Hp.Temporary > 0;
                fighter.Hp.ClearTemporary();
                if (hadTemporary)
                    Emit(CombatEventType.TemporaryHitPointsLost, fighter, fighter, "«Адреналин» закончился: временные хиты сняты");
                Info("«Адреналин»: эффект окончен, перезарядка " + Fighter.AdrenalineCooldownSeconds + " с");
            }

            var wizard = Wizard;
            if (wizard != null && wizard.FalseLifeTimeLeft > 0f)
            {
                wizard.FalseLifeTimeLeft -= deltaSeconds;
                if (wizard.FalseLifeTimeLeft <= 0f)
                {
                    wizard.FalseLifeTimeLeft = 0f;
                    bool hadTemporary = wizard.Hp.Temporary > 0;
                    wizard.Hp.ClearTemporary();
                    if (hadTemporary)
                        Emit(CombatEventType.TemporaryHitPointsLost, wizard, wizard, "«Псевдожизнь» закончилась: временные хиты сняты");
                }
            }
        }

        void ReportExpired(Combatant owner, List<StatusEffect> expired)
        {
            if (expired == null) return;
            foreach (var effect in expired)
            {
                Publish(new CombatEvent
                {
                    Type = CombatEventType.StatusExpired, Target = owner, Status = effect.Kind,
                    Detail = owner.Name + ": эффект «" + effect.Kind + "» закончился"
                });
            }
        }

        void ApplyStatus(Combatant target, StatusKind kind, int rounds, int value, string detail)
        {
            target.AddEffect(kind, rounds, value);
            Publish(new CombatEvent
            {
                Type = CombatEventType.StatusApplied, Source = Player, Target = target, Status = kind, Detail = detail
            });
        }

        // ------------------------------------------------------------------ атаки игрока оружием

        /// <summary>
        /// Игровой слой сообщает: клинок пересёк цель с достаточной скоростью. Движок бросает
        /// к20 + модификатор характеристики + бонус мастерства против КД цели.
        /// </summary>
        public AttackResult PlayerWeaponAttack(WeaponDef weapon, Monster target)
        {
            if (Turns.Phase != TurnPhase.PlayerAction) return AttackResult.Deny(AttackDenied.WrongPhase);
            if (target == null || !target.IsAlive) return AttackResult.Deny(AttackDenied.InvalidTarget);

            // У воина число ударов за время действия не ограничено; у волшебника кинжал тратит действие.
            var wizard = Wizard;
            if (wizard != null)
            {
                if (wizard.ActionUsedThisWindow) return AttackResult.Deny(AttackDenied.ActionAlreadyUsed);
                wizard.UsedDagger = true;
            }

            int abilityModifier = Player.WeaponAbilityModifier(weapon);
            int bonus = abilityModifier + Player.ProficiencyBonus;
            bool advantage = ConsumeTrueStrike(target) | target.Has(StatusKind.Restrained);
            var roll = Dice.D20(Rng, Dice.Combine(advantage, false));
            int total = roll.Natural + bonus;
            int armorClass = target.ArmorClass;

            // Натуральная 1 — всегда промах; натуральная 20 (у воина 5-го уровня 18–20) — всегда критическое попадание.
            bool critical = roll.Natural >= Player.WeaponCriticalThreshold;
            bool hit = roll.Natural != 1 && (critical || total >= armorClass);

            var result = new AttackResult
            {
                Hit = hit, Critical = hit && critical, Natural = roll.Natural, Total = total, ArmorClass = armorClass
            };

            string head = weapon.NameRu + " → " + target.Name + ": " + roll.Describe() + " +" + bonus + " = " + total +
                          " против КД " + armorClass;

            if (!hit)
            {
                Publish(new CombatEvent
                {
                    Type = CombatEventType.AttackMiss, Source = Player, Target = target, ActionName = weapon.NameRu,
                    Detail = head + " → промах"
                });
                return result;
            }

            var damage = weapon.Damage.WithBonus(abilityModifier).Roll(Rng, result.Critical);
            int dealt = ApplyMonsterDamage(target, damage.Total, weapon.DamageType, result.Critical, out bool fortitude, out string note);
            result.Damage = dealt;
            result.TargetKilled = !target.IsAlive;

            Publish(new CombatEvent
            {
                Type = result.Critical ? CombatEventType.AttackCritical : CombatEventType.AttackHit,
                Source = Player, Target = target, Amount = dealt, DamageType = weapon.DamageType,
                Critical = result.Critical, ActionName = weapon.NameRu,
                Detail = head + (result.Critical ? " → КРИТ" : " → попадание") + ", урон " + damage.Text + note +
                         "; " + MonsterSummary(target)
            });
            ReportMonsterCondition(target, fortitude);
            return result;
        }

        /// <summary>«Меткий удар»: преимущество на первую атаку по цели в следующем раунде после наложения.</summary>
        bool ConsumeTrueStrike(Monster target)
        {
            var mark = target.Get(StatusKind.TrueStrikeMark);
            if (mark == null || mark.Value >= Turns.Round) return false;
            target.RemoveEffect(StatusKind.TrueStrikeMark);
            var wizard = Wizard;
            if (wizard != null && wizard.IsConcentratingOn(SpellId.TrueStrike)) wizard.Concentration = null;
            return true;
        }

        // ------------------------------------------------------------------ урон по противникам

        /// <summary>Снимает хиты с противника. Возвращает реально нанесённый урон.</summary>
        int ApplyMonsterDamage(Monster monster, int amount, DamageType type, bool critical, out bool fortitude, out string note)
        {
            fortitude = false;
            note = "";
            if (!monster.IsAlive || amount <= 0) return 0;

            int before = monster.Hp.Current;

            // «Стойкость нежити»: если урон довёл бы зомби до 0 хитов (кроме крита и излучения),
            // он делает спасбросок Телосложения со Сл 5 + урон и при успехе остаётся с 1 хитом.
            if (amount >= before && monster.Def.UndeadFortitude && !critical && type != DamageType.Radiant)
            {
                int dc = 5 + amount;
                var roll = Dice.D20(Rng);
                int total = roll.Natural + monster.SaveModifier(Ability.Constitution);
                if (total >= dc)
                {
                    fortitude = true;
                    monster.Hp.SetCurrent(1);
                    note = "; стойкость нежити: " + roll.Describe() + " = " + total + " против Сл " + dc + " → устоял";
                    return before - 1;
                }
                note = "; стойкость нежити: " + roll.Describe() + " = " + total + " против Сл " + dc + " → не устоял";
            }

            monster.Hp.Apply(amount);
            return before - monster.Hp.Current;
        }

        /// <summary>Сообщает о пересечении порогов: ранен (ниже 50%), при смерти (ниже 25%), погиб.</summary>
        void ReportMonsterCondition(Monster monster, bool fortitude)
        {
            if (fortitude)
                Emit(CombatEventType.EnemyRoseAgain, Player, monster, monster.Name + " должен был пасть, но поднялся (1 хит)");

            var condition = monster.Condition;
            if (condition == monster.ReportedCondition) return;
            var previous = monster.ReportedCondition;
            monster.ReportedCondition = condition;

            switch (condition)
            {
                case MonsterCondition.Dead:
                    OnMonsterDied(monster);
                    Emit(CombatEventType.EnemyDied, Player, monster, monster.Name + " повержен");
                    break;
                case MonsterCondition.NearDeath:
                    Emit(CombatEventType.EnemyNearDeath, Player, monster, monster.Name + " при смерти: " + HpText(monster));
                    break;
                case MonsterCondition.Wounded:
                    if (previous == MonsterCondition.Healthy)
                        Emit(CombatEventType.EnemyWounded, Player, monster, monster.Name + " ранен: " + HpText(monster));
                    break;
            }
        }

        void OnMonsterDied(Monster monster)
        {
            monster.ClearEffects();
            var wizard = Wizard;
            if (wizard == null || wizard.Concentration == null || wizard.Concentration.Target != monster) return;

            // «Каменную длань» можно перенести на другую цель; остальные заклинания теряют смысл.
            if (wizard.Concentration.Spell == SpellId.StoneHand) wizard.Concentration.Target = null;
            else EndConcentration("цель повержена");
        }

        // ------------------------------------------------------------------ урон по игроку

        void DamagePlayer(int amount, DamageType type, Combatant source, string detail, bool critical, string actionName)
        {
            bool wasBadlyWounded = Player.IsBadlyWounded;
            var applied = Player.Hp.Apply(amount);

            Publish(new CombatEvent
            {
                Type = CombatEventType.PlayerDamaged, Source = source, Target = Player, Amount = applied.Lost,
                DamageType = type, Critical = critical, ActionName = actionName,
                Detail = detail + (applied.Absorbed > 0 ? " (временные хиты приняли " + applied.Absorbed + ")" : "") +
                         "; " + PlayerSummary()
            });

            if (applied.TemporaryDepleted)
                Emit(CombatEventType.TemporaryHitPointsLost, source, Player, "Временные хиты закончились");

            if (Player.Hp.IsZero)
            {
                EnterDeathSaves();
                return;
            }

            if (!wasBadlyWounded && Player.IsBadlyWounded)
                Emit(CombatEventType.PlayerBadlyWounded, source, Player, "Игрок тяжело ранен: " + HpText(Player));

            CheckConcentration(amount);
        }

        /// <summary>Спасбросок игрока: к20 + модификатор спасброска против Сл.</summary>
        bool PlayerSave(Ability ability, int dc, out string text)
        {
            var roll = Dice.D20(Rng);
            int modifier = Player.SaveModifier(ability);
            int total = roll.Natural + modifier;
            bool success = total >= dc;
            text = "спасбросок игрока (" + ability + "): " + roll.Describe() + (modifier >= 0 ? " +" : " ") + modifier +
                   " = " + total + " против Сл " + dc + (success ? " → успех" : " → провал");
            return success;
        }

        // ------------------------------------------------------------------ спасброски от смерти

        void EnterDeathSaves()
        {
            EndConcentration("волшебник без сознания");
            DeathSaveSuccesses = 0;
            DeathSaveFailures = 0;
            Turns.EnterDeathSaves();
            Emit(CombatEventType.PlayerDown, null, Player, "Хиты игрока упали до 0: спасброски от смерти");
        }

        /// <summary>
        /// Один спасбросок от смерти по правилам D&amp;D: 10 и выше — успех, ниже — провал, 1 — два провала,
        /// 20 — персонаж сразу приходит в себя. Три успеха — поднимается с 1 хитом, три провала — поражение.
        /// </summary>
        public DeathSaveOutcome RollDeathSave()
        {
            if (Turns.Phase != TurnPhase.DeathSaves || Player.IsAlive) return DeathSaveOutcome.NotDying;

            int roll = Dice.Roll(Rng, 20);
            if (roll == 20)
            {
                Emit(CombatEventType.DeathSaveSuccess, null, Player, "Спасбросок от смерти: к20=20 → персонаж приходит в себя");
                Revive();
                return DeathSaveOutcome.Revived;
            }

            bool success = roll >= 10;
            if (success) DeathSaveSuccesses++;
            else DeathSaveFailures += roll == 1 ? 2 : 1;

            Emit(success ? CombatEventType.DeathSaveSuccess : CombatEventType.DeathSaveFailure, null, Player,
                "Спасбросок от смерти: к20=" + roll + " → " + (success ? "успех" : "провал") +
                " (успехов " + DeathSaveSuccesses + ", провалов " + Math.Min(3, DeathSaveFailures) + ")");

            if (DeathSaveFailures >= 3)
            {
                Turns.Stop();
                Emit(CombatEventType.PlayerDied, null, Player, "Три провала: поражение");
                return DeathSaveOutcome.Dead;
            }

            if (DeathSaveSuccesses >= 3)
            {
                Revive();
                return DeathSaveOutcome.Revived;
            }

            return success ? DeathSaveOutcome.Success : DeathSaveOutcome.Failure;
        }

        void Revive()
        {
            Player.Hp.SetCurrent(1);
            Emit(CombatEventType.PlayerRevived, null, Player, "Персонаж поднимается с 1 хитом и продолжает бой");
        }

        // ------------------------------------------------------------------ навыки воина

        bool SkillAvailable(Fighter fighter, FighterSkill skill, bool ready)
        {
            if (fighter == null || !fighter.IsUnlocked(skill)) return false;
            if (Turns.Phase == TurnPhase.PlayerAction && ready) return true;

            Publish(new CombatEvent
            {
                Type = CombatEventType.SkillUnavailable, Source = fighter, Skill = skill,
                Detail = "Навык «" + skill + "» сейчас недоступен"
            });
            return false;
        }

        /// <summary>«Второе дыхание»: восстанавливает 1к10 + бонус уровня хитов.</summary>
        public bool UseSecondWind()
        {
            var fighter = Fighter;
            if (!SkillAvailable(fighter, FighterSkill.SecondWind, fighter != null && fighter.SecondWindReady)) return false;

            fighter.SpendSecondWind();
            var roll = fighter.SecondWindHealing.Roll(Rng);
            int healed = fighter.Hp.Heal(roll.Total);
            Publish(new CombatEvent
            {
                Type = CombatEventType.SkillUsed, Source = fighter, Skill = FighterSkill.SecondWind,
                Detail = "«Второе дыхание»: " + roll.Text
            });
            Emit(CombatEventType.PlayerHealed, fighter, fighter, "Восстановлено " + healed + " хитов; " + PlayerSummary(), healed);
            return true;
        }

        /// <summary>«Всплеск действий»: когда таймер истечёт, время действия сразу начнётся заново.</summary>
        public bool UseActionSurge()
        {
            var fighter = Fighter;
            bool ready = fighter != null && fighter.ActionSurgeReady && !Turns.ActionSurgeQueued && !Turns.InSurgeWindow;
            if (!SkillAvailable(fighter, FighterSkill.ActionSurge, ready)) return false;
            if (!Turns.QueueActionSurge()) return false;

            fighter.SpendActionSurge();
            Publish(new CombatEvent
            {
                Type = CombatEventType.SkillUsed, Source = fighter, Skill = FighterSkill.ActionSurge,
                Detail = "«Всплеск действий»: после таймера начнётся второе время действия"
            });
            return true;
        }

        /// <summary>«Адреналин»: временные хиты на 2 минуты, перезарядка 1 минута после окончания эффекта.</summary>
        public bool UseAdrenaline()
        {
            var fighter = Fighter;
            bool ready = fighter != null && fighter.GetSkillState(FighterSkill.Adrenaline) == SkillState.Ready;
            if (!SkillAvailable(fighter, FighterSkill.Adrenaline, ready)) return false;

            fighter.StartAdrenaline();
            int amount = fighter.AdrenalineTemporaryHitPoints;
            fighter.Hp.GrantTemporary(amount);
            Publish(new CombatEvent
            {
                Type = CombatEventType.SkillUsed, Source = fighter, Skill = FighterSkill.Adrenaline,
                Detail = "«Адреналин»: " + amount + " временных хитов на " + Fighter.AdrenalineDurationSeconds + " с"
            });
            Emit(CombatEventType.TemporaryHitPointsGained, fighter, fighter, "Временные хиты: " + fighter.Hp.Temporary, amount);
            return true;
        }

        // ------------------------------------------------------------------ прогрессия

        /// <summary>Повышение уровня после зачистки этапа: хиты, ячейки и навыки восстанавливаются.</summary>
        public int LevelUpPlayer()
        {
            EndConcentration(null);
            int gain = Player.LevelUp(Rng, out string detail);
            Emit(CombatEventType.LevelUp, Player, Player, Player.Name + ": " + detail, Player.Level);
            return gain;
        }

        // ------------------------------------------------------------------ тексты для дебаг-оверлея

        static string HpText(Combatant combatant)
        {
            string text = "хиты " + combatant.Hp.Current + "/" + combatant.Hp.Max;
            if (combatant.Hp.Temporary > 0) text += " (+" + combatant.Hp.Temporary + " врем.)";
            return text;
        }

        public string PlayerSummary()
        {
            string text = Player.Name + " ур. " + Player.Level + ": " + HpText(Player) + ", КД " + Player.ArmorClass;
            var wizard = Wizard;
            if (wizard != null)
            {
                text += ", ячейки " + wizard.Slots;
                if (wizard.Concentration != null)
                    text += ", концентрация: " + SpellCatalog.Get(wizard.Concentration.Spell).NameRu;
            }
            return text;
        }

        public static string MonsterSummary(Monster monster)
        {
            return monster.Name + ": " + HpText(monster) + ", КД " + monster.ArmorClass;
        }
    }
}
