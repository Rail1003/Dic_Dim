using System.Collections.Generic;
using NUnit.Framework;

namespace DiceAndDimensions.Rules.Tests
{
    /// <summary>
    /// Юнит-тесты движка правил (GDD, раздел 10): движок ничего не знает о VR и сцене,
    /// поэтому проверяется по числам отдельно от ощущения боя.
    /// Запуск в Unity: Window → General → Test Runner → EditMode.
    /// </summary>
    public class RulesTests
    {
        [Test]
        public void RuneCircleWorksBothWaysAndRejectsOpenArc()
        {
            var points = new List<(float, float)>();
            for (int i = 0; i <= 32; i++)
            {
                double angle = System.Math.PI * i / 16;
                points.Add((0.13f * (float)System.Math.Cos(angle), 0.1f * (float)System.Math.Sin(angle)));
            }
            Assert.AreEqual(SpellId.FireBolt, SpellRunes.Recognize(points));
            points.Reverse();
            Assert.AreEqual(SpellId.FireBolt, SpellRunes.Recognize(points));
            points.RemoveRange(18, 15);
            Assert.IsNull(SpellRunes.Recognize(points));
        }

        [Test]
        public void WardNeedsDownwardPointAndFullSize()
        {
            var points = new List<(float x, float y)>();
            for (int i = 0; i < 10; i++) points.Add((-0.1f + i * 0.02f, 0.2f));
            for (int i = 0; i < 10; i++) points.Add((0.1f - i * 0.01f, 0.2f - i * 0.02f));
            for (int i = 0; i <= 10; i++) points.Add((-i * 0.01f, i * 0.02f));
            Assert.AreEqual(SpellId.BladeWard, SpellRunes.Recognize(points));
            Assert.IsNull(SpellRunes.Recognize(points.ConvertAll(p => (p.x, -p.y))));
            Assert.IsNull(SpellRunes.Recognize(points.ConvertAll(p => (p.x / 5, p.y / 5))));
        }

        static Fighter FighterAt(int level, FighterLoadout loadout = FighterLoadout.MediumGreatsword, int seed = 7)
        {
            var fighter = new Fighter(loadout);
            var rng = new SeededRandom(seed);
            while (fighter.Level < level) fighter.LevelUp(rng, out _);
            return fighter;
        }

        static Wizard WizardAt(int level, params SpellId[] spells)
        {
            var wizard = new Wizard();
            var rng = new SeededRandom(11);
            while (wizard.Level < level) wizard.LevelUp(rng, out _);
            foreach (var spell in spells) wizard.Learn(spell);
            return wizard;
        }

        static CombatEngine Engine(PlayerCharacter player, IRandomSource rng, out CombatEventList log)
        {
            log = new CombatEventList();
            var engine = new CombatEngine(player, rng, log);
            engine.StartEncounter();
            return engine;
        }

        /// <summary>Доводит время действия до конца: начинается ход противников.</summary>
        static void RunOutTimer(CombatEngine engine)
        {
            engine.Tick(TurnManager.ActionWindowSeconds + 0.01f);
        }

        // ---------------------------------------------------------------- кости и формулы

        [Test]
        public void AbilityModifier_FollowsDndFormula()
        {
            Assert.AreEqual(3, AbilityScores.ModifierOf(16));
            Assert.AreEqual(2, AbilityScores.ModifierOf(14));
            Assert.AreEqual(0, AbilityScores.ModifierOf(10));
            Assert.AreEqual(-1, AbilityScores.ModifierOf(9));
            Assert.AreEqual(-2, AbilityScores.ModifierOf(6));
        }

        [Test]
        public void Dice_StayInRange_AndCritDoublesDiceNotBonus()
        {
            var rng = new SeededRandom(3);
            var expression = new DiceExpression(2, 6, 3);
            for (int i = 0; i < 500; i++)
            {
                int normal = expression.Roll(rng).Total;
                Assert.That(normal, Is.InRange(5, 15));
                int critical = expression.Roll(rng, true).Total;
                Assert.That(critical, Is.InRange(7, 27));
            }
        }

        [Test]
        public void ProficiencyBonus_Is2UntilLevel5()
        {
            Assert.AreEqual(2, FighterAt(1).ProficiencyBonus);
            Assert.AreEqual(2, FighterAt(4).ProficiencyBonus);
            Assert.AreEqual(3, FighterAt(5).ProficiencyBonus);
        }

        // ---------------------------------------------------------------- воин

        [Test]
        public void Fighter_StartsWith13HitPoints()
        {
            // 10 + модификатор Силы (16 → +3).
            Assert.AreEqual(13, new Fighter(FighterLoadout.Light).Hp.Max);
        }

        [Test]
        public void Fighter_HitPointsGrowBy1d10PlusStrengthPerLevel()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var fighter = FighterAt(5, FighterLoadout.Light, seed);
                // 13 + 4 × (1к10 + 3): от 29 до 65.
                Assert.That(fighter.Hp.Max, Is.InRange(13 + 4 * 4, 13 + 4 * 13));
                Assert.AreEqual(fighter.Hp.Max, fighter.Hp.Current);
            }
        }

        [Test]
        public void Fighter_ArmorClassByLoadout()
        {
            Assert.AreEqual(14, new Fighter(FighterLoadout.Light).ArmorClass);
            Assert.AreEqual(16, new Fighter(FighterLoadout.MediumSwordAndShield).ArmorClass);
            Assert.AreEqual(16, new Fighter(FighterLoadout.MediumGreatsword).ArmorClass);
            Assert.AreEqual(18, new Fighter(FighterLoadout.Heavy).ArmorClass);
        }

        [Test]
        public void ShieldBlock_AddsTwoArmorClass_OnlyWithShield()
        {
            // Скелет: +4 к атаке. Бросок 13 → 17: пробивает КД 16, но не КД 18 с блоком.
            foreach (var loadout in new[] { FighterLoadout.MediumSwordAndShield, FighterLoadout.MediumGreatsword })
            {
                var rng = new ScriptedRandom();
                var engine = Engine(new Fighter(loadout), rng, out var log);
                var skeleton = engine.AddMonster(Bestiary.Get(MonsterId.Skeleton));
                engine.BeginPlayerTurn();
                RunOutTimer(engine);

                rng.Enqueue(13, 3);
                var result = engine.MonsterAttack(skeleton, skeleton.Def.MeleeAttack, true);

                if (loadout == FighterLoadout.MediumSwordAndShield)
                {
                    Assert.IsFalse(result.Hit, "блок щитом должен отразить атаку");
                    Assert.AreEqual(18, result.ArmorClass);
                    Assert.IsTrue(log.Contains(CombatEventType.ShieldBlock));
                }
                else
                {
                    Assert.IsTrue(result.Hit, "без щита блок не действует");
                    Assert.AreEqual(16, result.ArmorClass);
                    Assert.IsTrue(log.Contains(CombatEventType.PlayerDamaged));
                }
            }
        }

        [Test]
        public void HeavyLoadout_BlockGivesArmorClass20()
        {
            var rng = new ScriptedRandom();
            var engine = Engine(new Fighter(FighterLoadout.Heavy), rng, out _);
            var skeleton = engine.AddMonster(Bestiary.Get(MonsterId.Skeleton));
            engine.BeginPlayerTurn();
            RunOutTimer(engine);
            rng.Enqueue(15);
            Assert.AreEqual(20, engine.MonsterAttack(skeleton, skeleton.Def.MeleeAttack, true).ArmorClass);
        }

        [Test]
        public void SuperiorCritical_Is15PercentAtLevel5_And5PercentBefore()
        {
            // GDD, раздел 10: критическое попадание на 18–20 срабатывает с вероятностью 15%.
            Assert.AreEqual(0.15, CriticalRate(5), 0.01);
            Assert.AreEqual(0.05, CriticalRate(4), 0.01);
        }

        static double CriticalRate(int level)
        {
            const int attacks = 40000;
            var rng = new SeededRandom(2024);
            var engine = Engine(FighterAt(level), rng, out _);
            var dummyDef = new MonsterDef
            {
                Id = MonsterId.Zombie, NameRu = "Манекен", ArmorClass = 10, HitPoints = 100000000,
                Abilities = new AbilityScores(10, 10, 10, 10, 10, 10)
            };
            var dummy = engine.AddMonster(dummyDef);
            engine.BeginPlayerTurn();

            int criticals = 0;
            for (int i = 0; i < attacks; i++)
                if (engine.PlayerWeaponAttack(Weapons.Greatsword, dummy).Critical) criticals++;
            return criticals / (double)attacks;
        }

        [Test]
        public void SecondWind_Level5_HealsFifteenAndHalfOnAverage()
        {
            // GDD, раздел 10: «Второе дыхание» 5-го уровня в среднем восстанавливает 15,5 хита.
            var fighter = FighterAt(5);
            Assert.AreEqual(15.5, fighter.SecondWindHealing.Average, 0.0001);

            var rng = new SeededRandom(99);
            double sum = 0;
            const int rolls = 20000;
            for (int i = 0; i < rolls; i++) sum += fighter.SecondWindHealing.Roll(rng).Total;
            Assert.AreEqual(15.5, sum / rolls, 0.1);
        }

        [Test]
        public void SecondWind_BonusByLevel()
        {
            Assert.AreEqual(0, FighterAt(1).SecondWindBonus);
            Assert.AreEqual(2, FighterAt(2).SecondWindBonus);
            Assert.AreEqual(5, FighterAt(3).SecondWindBonus);
            Assert.AreEqual(7, FighterAt(4).SecondWindBonus);
            Assert.AreEqual(10, FighterAt(5).SecondWindBonus);
        }

        [Test]
        public void FighterSkills_UnlockByLevel()
        {
            Assert.IsFalse(FighterAt(1).IsUnlocked(FighterSkill.SecondWind));
            Assert.IsTrue(FighterAt(2).IsUnlocked(FighterSkill.SecondWind));
            Assert.IsFalse(FighterAt(2).IsUnlocked(FighterSkill.ActionSurge));
            Assert.IsTrue(FighterAt(3).IsUnlocked(FighterSkill.ActionSurge));
            Assert.IsFalse(FighterAt(3).IsUnlocked(FighterSkill.Adrenaline));
            Assert.IsTrue(FighterAt(4).IsUnlocked(FighterSkill.Adrenaline));
            Assert.IsFalse(FighterAt(4).IsUnlocked(FighterSkill.SuperiorCritical));
            Assert.IsTrue(FighterAt(5).IsUnlocked(FighterSkill.SuperiorCritical));
        }

        [Test]
        public void SecondWind_RechargesBetweenWaves()
        {
            var engine = Engine(FighterAt(2), new SeededRandom(5), out var log);
            engine.BeginPlayerTurn();
            Assert.IsTrue(engine.UseSecondWind());
            Assert.IsFalse(engine.UseSecondWind(), "второй раз за волну — нельзя");
            Assert.IsTrue(log.Contains(CombatEventType.SkillUnavailable));

            engine.NotifyWaveStarted();
            Assert.IsTrue(engine.UseSecondWind());
        }

        [Test]
        public void ActionSurge_RestartsTimer_AndEnemiesSkipTheirTurn()
        {
            var engine = Engine(FighterAt(3), new SeededRandom(5), out var log);
            engine.BeginPlayerTurn();
            Assert.IsTrue(engine.UseActionSurge());

            RunOutTimer(engine);
            Assert.AreEqual(TurnPhase.PlayerAction, engine.Turns.Phase, "ход противников не наступил");
            Assert.AreEqual(TurnManager.ActionWindowSeconds, engine.Turns.TimeLeft, 0.001f);
            Assert.IsTrue(log.Contains(CombatEventType.ActionSurgeStarted));
            Assert.IsFalse(log.Contains(CombatEventType.EnemyTurnStarted));

            RunOutTimer(engine);
            Assert.AreEqual(TurnPhase.EnemyTurn, engine.Turns.Phase);
        }

        [Test]
        public void Adrenaline_TemporaryHitPoints_TwoMinutes_ThenOneMinuteCooldown()
        {
            var fighter = FighterAt(4);
            var engine = Engine(fighter, new SeededRandom(5), out var log);
            engine.BeginPlayerTurn();

            Assert.IsTrue(engine.UseAdrenaline());
            Assert.AreEqual(7, fighter.Hp.Temporary);
            Assert.AreEqual(SkillState.Active, fighter.GetSkillState(FighterSkill.Adrenaline));

            // Чтобы таймер хода не мешал, останавливаем бой и крутим только реальное время.
            engine.StopCombat();
            engine.Tick(119f);
            Assert.AreEqual(7, fighter.Hp.Temporary);
            engine.Tick(2f);
            Assert.AreEqual(0, fighter.Hp.Temporary, "через 2 минуты временные хиты пропадают");
            Assert.IsTrue(log.Contains(CombatEventType.TemporaryHitPointsLost));
            Assert.AreEqual(SkillState.Spent, fighter.GetSkillState(FighterSkill.Adrenaline));

            // Перезарядка в 1 минуту начинается только после окончания эффекта.
            engine.Tick(59f);
            Assert.AreEqual(SkillState.Spent, fighter.GetSkillState(FighterSkill.Adrenaline));
            engine.Tick(2f);
            Assert.AreEqual(SkillState.Ready, fighter.GetSkillState(FighterSkill.Adrenaline));
        }

        [Test]
        public void Adrenaline_GivesTenTemporaryHitPointsAtLevel5()
        {
            Assert.AreEqual(10, FighterAt(5).AdrenalineTemporaryHitPoints);
        }

        [Test]
        public void TemporaryHitPoints_AbsorbFirst_AndDoNotStack()
        {
            var hp = new HitPoints(20);
            hp.GrantTemporary(7);
            hp.GrantTemporary(5);
            Assert.AreEqual(7, hp.Temporary, "остаётся большее значение");

            var applied = hp.Apply(10);
            Assert.AreEqual(7, applied.Absorbed);
            Assert.AreEqual(3, applied.Lost);
            Assert.IsTrue(applied.TemporaryDepleted);
            Assert.AreEqual(17, hp.Current);
        }

        [Test]
        public void Fighter_HasUnlimitedAttacksInActionWindow()
        {
            var engine = Engine(FighterAt(1), new SeededRandom(8), out _);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));
            engine.BeginPlayerTurn();
            for (int i = 0; i < 12 && ogre.IsAlive; i++)
                Assert.IsTrue(engine.PlayerWeaponAttack(Weapons.Dagger, ogre).Valid);
        }

        [Test]
        public void Attacks_AreRejectedOutsideActionWindow()
        {
            var engine = Engine(FighterAt(1), new SeededRandom(8), out _);
            var skeleton = engine.AddMonster(Bestiary.Get(MonsterId.Skeleton));
            engine.BeginPlayerTurn();
            RunOutTimer(engine);
            Assert.AreEqual(AttackDenied.WrongPhase, engine.PlayerWeaponAttack(Weapons.Longsword, skeleton).Denied);
        }

        [Test]
        public void NaturalOne_AlwaysMisses_NaturalTwenty_AlwaysCrits()
        {
            var rng = new ScriptedRandom();
            var engine = Engine(FighterAt(1), rng, out _);
            var zombie = engine.AddMonster(Bestiary.Get(MonsterId.Zombie)); // КД 8
            engine.BeginPlayerTurn();

            rng.Enqueue(1);
            Assert.IsFalse(engine.PlayerWeaponAttack(Weapons.Longsword, zombie).Hit, "1 + 5 = 6 < 8, и натуральная 1 — промах");

            var ironDef = new MonsterDef
            {
                Id = MonsterId.Wight, NameRu = "Латник", ArmorClass = 30, HitPoints = 50,
                Abilities = new AbilityScores(10, 10, 10, 10, 10, 10)
            };
            var iron = engine.AddMonster(ironDef);
            rng.Enqueue(20, 4, 4);
            var result = engine.PlayerWeaponAttack(Weapons.Longsword, iron);
            Assert.IsTrue(result.Hit);
            Assert.IsTrue(result.Critical);
            Assert.AreEqual(4 + 4 + 3, result.Damage, "кости урона бросаются дважды, модификатор — один раз");
        }

        // ---------------------------------------------------------------- события и пороги

        [Test]
        public void EnemyConditionEvents_FireAtHalfQuarterAndZero()
        {
            var rng = new ScriptedRandom();
            var engine = Engine(FighterAt(1), rng, out var log);
            var wight = engine.AddMonster(Bestiary.Get(MonsterId.Wight)); // КД 14, 45 хитов
            engine.BeginPlayerTurn();

            // Двуручный меч, каждый удар: к20=15 (попадание), 2к6 = 6+6, +3 → 15 урона.
            rng.Enqueue(15, 6, 6);
            engine.PlayerWeaponAttack(Weapons.Greatsword, wight); // 30/45
            Assert.IsFalse(log.Contains(CombatEventType.EnemyWounded));

            rng.Enqueue(15, 6, 6);
            engine.PlayerWeaponAttack(Weapons.Greatsword, wight); // 15/45 — ниже 50%
            Assert.AreEqual(1, log.Count(CombatEventType.EnemyWounded));
            Assert.IsFalse(log.Contains(CombatEventType.EnemyNearDeath));

            rng.Enqueue(15, 2, 2);
            engine.PlayerWeaponAttack(Weapons.Greatsword, wight); // 8/45 — ниже 25%
            Assert.AreEqual(1, log.Count(CombatEventType.EnemyNearDeath));

            rng.Enqueue(15, 6, 6);
            engine.PlayerWeaponAttack(Weapons.Greatsword, wight);
            Assert.AreEqual(1, log.Count(CombatEventType.EnemyDied));
            Assert.IsFalse(wight.IsAlive);
        }

        [Test]
        public void PlayerBadlyWounded_Below30Percent()
        {
            var rng = new ScriptedRandom();
            var fighter = new Fighter(FighterLoadout.Light); // 13 хитов, КД 14
            var engine = Engine(fighter, rng, out var log);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie)); // +6, 2к8+4
            engine.BeginPlayerTurn();
            RunOutTimer(engine);

            rng.Enqueue(15, 3, 3); // 10 урона → 3/13
            engine.MonsterAttack(ogre, ogre.Def.MeleeAttack, false);
            Assert.AreEqual(3, fighter.Hp.Current);
            Assert.IsTrue(fighter.IsBadlyWounded);
            Assert.AreEqual(1, log.Count(CombatEventType.PlayerBadlyWounded));
        }

        [Test]
        public void UndeadFortitude_CanKeepZombieAtOneHitPoint()
        {
            var rng = new ScriptedRandom();
            var engine = Engine(FighterAt(1), rng, out var log);
            var zombie = engine.AddMonster(Bestiary.Get(MonsterId.Zombie)); // 22 хита, Телосложение +3
            engine.BeginPlayerTurn();

            rng.Enqueue(15, 6, 6); // 15 урона → 7/22
            engine.PlayerWeaponAttack(Weapons.Greatsword, zombie);
            rng.Enqueue(15, 2, 2, 20); // 7 урона, спасбросок 20 + 3 против Сл 12 → устоял
            engine.PlayerWeaponAttack(Weapons.Greatsword, zombie);

            Assert.IsTrue(zombie.IsAlive);
            Assert.AreEqual(1, zombie.Hp.Current);
            Assert.IsTrue(log.Contains(CombatEventType.EnemyRoseAgain));
        }

        // ---------------------------------------------------------------- ходы

        [Test]
        public void ActionWindow_LastsSixSeconds_ThenEnemyTurn_ThenTimerRenews()
        {
            var engine = Engine(FighterAt(1), new SeededRandom(1), out var log);
            engine.BeginPlayerTurn();
            Assert.AreEqual(1, engine.Turns.Round);
            Assert.AreEqual(TurnPhase.PlayerAction, engine.Turns.Phase);

            engine.Tick(5.9f);
            Assert.AreEqual(TurnPhase.PlayerAction, engine.Turns.Phase);
            engine.Tick(0.2f);
            Assert.AreEqual(TurnPhase.EnemyTurn, engine.Turns.Phase);
            Assert.IsTrue(log.Contains(CombatEventType.EnemyTurnStarted));

            engine.FinishEnemyTurn();
            Assert.AreEqual(TurnPhase.PlayerAction, engine.Turns.Phase);
            Assert.AreEqual(2, engine.Turns.Round);
            Assert.AreEqual(TurnManager.ActionWindowSeconds, engine.Turns.TimeLeft, 0.001f);
        }

        [Test]
        public void MonstersCannotAttackDuringPlayerAction()
        {
            var engine = Engine(FighterAt(1), new SeededRandom(1), out _);
            var skeleton = engine.AddMonster(Bestiary.Get(MonsterId.Skeleton));
            engine.BeginPlayerTurn();
            Assert.AreEqual(AttackDenied.WrongPhase, engine.MonsterAttack(skeleton, skeleton.Def.MeleeAttack, false).Denied);
        }

        // ---------------------------------------------------------------- спасброски от смерти

        static CombatEngine DownedPlayer(ScriptedRandom rng, out CombatEventList log)
        {
            var fighter = new Fighter(FighterLoadout.Light); // 13 хитов
            var engine = Engine(fighter, rng, out log);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));
            engine.BeginPlayerTurn();
            RunOutTimer(engine);
            rng.Enqueue(15, 8, 8); // 20 урона
            engine.MonsterAttack(ogre, ogre.Def.MeleeAttack, false);
            return engine;
        }

        [Test]
        public void ZeroHitPoints_StartDeathSaves()
        {
            var engine = DownedPlayer(new ScriptedRandom(), out var log);
            Assert.AreEqual(TurnPhase.DeathSaves, engine.Turns.Phase);
            Assert.IsTrue(log.Contains(CombatEventType.PlayerDown));
        }

        [Test]
        public void ThreeSuccesses_ReviveWithOneHitPoint()
        {
            var rng = new ScriptedRandom();
            var engine = DownedPlayer(rng, out var log);
            rng.Enqueue(10, 15, 12);
            Assert.AreEqual(DeathSaveOutcome.Success, engine.RollDeathSave());
            Assert.AreEqual(DeathSaveOutcome.Success, engine.RollDeathSave());
            Assert.AreEqual(DeathSaveOutcome.Revived, engine.RollDeathSave());
            Assert.AreEqual(1, engine.Player.Hp.Current);
            Assert.IsTrue(log.Contains(CombatEventType.PlayerRevived));
        }

        [Test]
        public void ThreeFailures_MeanDefeat_AndNaturalOneCountsTwice()
        {
            var rng = new ScriptedRandom();
            var engine = DownedPlayer(rng, out var log);
            rng.Enqueue(1, 5);
            Assert.AreEqual(DeathSaveOutcome.Failure, engine.RollDeathSave());
            Assert.AreEqual(2, engine.DeathSaveFailures);
            Assert.AreEqual(DeathSaveOutcome.Dead, engine.RollDeathSave());
            Assert.IsTrue(log.Contains(CombatEventType.PlayerDied));
        }

        [Test]
        public void NaturalTwenty_RevivesImmediately()
        {
            var rng = new ScriptedRandom();
            var engine = DownedPlayer(rng, out _);
            rng.Enqueue(20);
            Assert.AreEqual(DeathSaveOutcome.Revived, engine.RollDeathSave());
            Assert.AreEqual(1, engine.Player.Hp.Current);
        }

        // ---------------------------------------------------------------- волшебник

        [Test]
        public void Wizard_BaseNumbers()
        {
            var wizard = new Wizard();
            Assert.AreEqual(8, wizard.Hp.Max, "6 + модификатор Телосложения");
            Assert.AreEqual(12, wizard.ArmorClass, "10 + модификатор Ловкости");
            Assert.AreEqual(5, wizard.SpellAttackBonus);
            Assert.AreEqual(13, wizard.SpellSaveDc, "8 + мастерство + Интеллект");
            Assert.AreEqual(14, WizardAt(5).SpellSaveDc);
            Assert.AreEqual(6, WizardAt(5).SpellAttackBonus);
        }

        [Test]
        public void SpellSlots_FollowTable()
        {
            var expected = new[]
            {
                new[] { 0, 0, 0, 0, 0 },
                new[] { 3, 0, 0, 0, 0 },
                new[] { 4, 3, 2, 0, 0 },
                new[] { 4, 3, 3, 1, 0 },
                new[] { 4, 3, 3, 3, 2 }
            };

            for (int level = 1; level <= 5; level++)
            {
                var wizard = WizardAt(level);
                for (int circle = 1; circle <= 5; circle++)
                    Assert.AreEqual(expected[level - 1][circle - 1], wizard.Slots.Available(circle), "ур. " + level + ", круг " + circle);
            }
        }

        [Test]
        public void SpellChoices_FollowTable()
        {
            var picks = new[] { 2, 2, 2, 1, 1 };
            var options = new[] { 4, 5, 6, 2, 2 };
            for (int level = 1; level <= 5; level++)
            {
                var choice = SpellCatalog.ChoiceForLevel(level);
                Assert.AreEqual(picks[level - 1], choice.PickCount);
                Assert.AreEqual(options[level - 1], choice.Options.Length);
            }
        }

        [Test]
        public void CantripDamage_GrowsAtLevels3And5()
        {
            Assert.AreEqual(1, SpellCatalog.CantripDiceCount(1));
            Assert.AreEqual(1, SpellCatalog.CantripDiceCount(2));
            Assert.AreEqual(2, SpellCatalog.CantripDiceCount(3));
            Assert.AreEqual(2, SpellCatalog.CantripDiceCount(4));
            Assert.AreEqual(3, SpellCatalog.CantripDiceCount(5));

            var rng = new ScriptedRandom();
            var engine = Engine(WizardAt(5, SpellId.FireBolt), rng, out _);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));
            engine.BeginPlayerTurn();
            rng.Enqueue(15, 10, 10, 10);
            var result = engine.CastSpell(SpellId.FireBolt, new SpellTargeting { Primary = ogre });
            Assert.AreEqual(30, result.Outcomes[0].Damage, "3к10 на 5-м уровне");
        }

        [Test]
        public void SpellsShareOneSecondCooldownWithinTurn()
        {
            var engine = Engine(WizardAt(1, SpellId.FireBolt, SpellId.RayOfFrost), new SeededRandom(4), out _);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));
            engine.BeginPlayerTurn();

            Assert.AreEqual(CastStatus.Success, engine.CastSpell(SpellId.FireBolt, new SpellTargeting { Primary = ogre }).Status);
            Assert.AreEqual(CastStatus.ActionAlreadyUsed,
                engine.CastSpell(SpellId.RayOfFrost, new SpellTargeting { Primary = ogre }).Status);

            engine.Tick(0.99f);
            Assert.AreEqual(CastStatus.ActionAlreadyUsed, engine.CanCast(SpellId.RayOfFrost));
            engine.Tick(0.01f);
            Assert.AreEqual(CastStatus.Success, engine.CanCast(SpellId.RayOfFrost));
            Assert.AreEqual(CastStatus.Success, engine.CastSpell(SpellId.RayOfFrost, new SpellTargeting { Primary = ogre }).Status);
            Assert.AreEqual(CastStatus.ActionAlreadyUsed, engine.CanCast(SpellId.FireBolt));
            RunOutTimer(engine);
            engine.FinishEnemyTurn();
            Assert.AreEqual(CastStatus.Success, engine.CastSpell(SpellId.RayOfFrost, new SpellTargeting { Primary = ogre }).Status);
        }

        [Test]
        public void SpentSlots_MakeSpellFizzle()
        {
            var wizard = WizardAt(2, SpellId.MagicMissile);
            var engine = Engine(wizard, new SeededRandom(4), out var log);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));

            for (int i = 0; i < 3; i++)
            {
                engine.BeginPlayerTurn();
                Assert.AreEqual(CastStatus.Success, engine.CastSpell(SpellId.MagicMissile, new SpellTargeting { Primary = ogre }).Status);
                RunOutTimer(engine);
            }

            engine.BeginPlayerTurn();
            Assert.AreEqual(0, wizard.Slots.Available(1));
            Assert.AreEqual(CastStatus.NoSlot, engine.CastSpell(SpellId.MagicMissile, new SpellTargeting { Primary = ogre }).Status);
            Assert.IsTrue(log.Contains(CombatEventType.NoSpellSlot));
            Assert.IsFalse(wizard.ActionUsedThisWindow, "неудачная попытка не тратит действие");
        }

        [Test]
        public void SlotsRestoreOnLevelUp()
        {
            var wizard = WizardAt(2, SpellId.MagicMissile);
            var engine = Engine(wizard, new SeededRandom(4), out _);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));
            engine.BeginPlayerTurn();
            engine.CastSpell(SpellId.MagicMissile, new SpellTargeting { Primary = ogre });
            Assert.AreEqual(2, wizard.Slots.Available(1));

            engine.LevelUpPlayer();
            Assert.AreEqual(3, wizard.Level);
            Assert.AreEqual(4, wizard.Slots.Available(1));
            Assert.AreEqual(wizard.Hp.Max, wizard.Hp.Current);
        }

        [Test]
        public void MagicMissile_ThreeDartsAlwaysHit()
        {
            var rng = new ScriptedRandom();
            var engine = Engine(WizardAt(2, SpellId.MagicMissile), rng, out _);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));
            engine.BeginPlayerTurn();
            rng.Enqueue(4, 4, 4);
            var result = engine.CastSpell(SpellId.MagicMissile, new SpellTargeting { Primary = ogre });
            Assert.AreEqual(3, result.Outcomes.Count);
            Assert.AreEqual(85 - 15, ogre.Hp.Current, "три дротика по 1к4 + 1");
        }

        [Test]
        public void Fireball_HalfDamageOnSuccessfulSave()
        {
            var rng = new ScriptedRandom();
            var wizard = WizardAt(3, SpellId.Fireball);
            var engine = Engine(wizard, rng, out var log);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie)); // Ловкость −2
            var wight = engine.AddMonster(Bestiary.Get(MonsterId.Wight));     // Ловкость +2
            engine.BeginPlayerTurn();

            // 8к6 = 32; огр: 5 − 2 = 3 против Сл 13 → провал; умертвие: 15 + 2 = 17 → успех.
            rng.Enqueue(4, 4, 4, 4, 4, 4, 4, 4, 5, 15);
            var result = engine.CastSpell(SpellId.Fireball, new SpellTargeting { Area = new List<Monster> { ogre, wight } });

            Assert.AreEqual(2, result.Outcomes.Count);
            Assert.AreEqual(32, result.Outcomes[0].Damage);
            Assert.IsFalse(result.Outcomes[0].Saved);
            Assert.AreEqual(16, result.Outcomes[1].Damage);
            Assert.IsTrue(result.Outcomes[1].Saved);
            Assert.AreEqual(1, wizard.Slots.Available(3));
            Assert.IsTrue(log.Contains(CombatEventType.EnemySaveSucceeded));
            Assert.IsTrue(log.Contains(CombatEventType.EnemySaveFailed));
        }

        [Test]
        public void ShieldReaction_WorksOnlyInEnemyTurn_AndDoesNotUseTheAction()
        {
            var wizard = WizardAt(2, SpellId.Shield, SpellId.FireBolt);
            var engine = Engine(wizard, new SeededRandom(4), out _);
            engine.AddMonster(Bestiary.Get(MonsterId.Skeleton));
            engine.BeginPlayerTurn();

            Assert.AreEqual(CastStatus.IsReaction, engine.CastSpell(SpellId.Shield, null).Status);
            Assert.AreEqual(CastStatus.WrongPhase, engine.CastShieldReaction());

            RunOutTimer(engine);
            Assert.AreEqual(CastStatus.Success, engine.CastShieldReaction());
            Assert.AreEqual(17, wizard.ArmorClass, "12 + 5");
            Assert.AreEqual(2, wizard.Slots.Available(1));

            engine.FinishEnemyTurn();
            Assert.AreEqual(12, wizard.ArmorClass, "«Щит» действует до начала следующего хода");
            Assert.IsFalse(wizard.ActionUsedThisWindow);
        }

        [Test]
        public void Counterspell_AutoUpToThirdCircle_CheckAbove()
        {
            var rng = new ScriptedRandom();
            var wizard = WizardAt(5, SpellId.Counterspell);
            var engine = Engine(wizard, rng, out var log);
            var boss = engine.AddMonster(Bestiary.Get(MonsterId.Mordrein));

            engine.BeginPlayerTurn();
            RunOutTimer(engine);
            Assert.AreEqual(CounterspellOutcome.Success, engine.TryCounterspell(boss, Bestiary.WitheringRay));
            Assert.IsTrue(log.Contains(CombatEventType.SpellCountered));

            // Вторая реакция в том же раунде недоступна.
            Assert.AreEqual(CounterspellOutcome.Unavailable, engine.TryCounterspell(boss, Bestiary.WitheringRay));

            // 4-й круг: проверка Интеллекта против Сл 14. Бросок 5 + 3 = 8 → не удалось.
            engine.FinishEnemyTurn();
            RunOutTimer(engine);
            rng.Enqueue(5);
            Assert.AreEqual(CounterspellOutcome.Failed, engine.TryCounterspell(boss, Bestiary.NecroticBurst));

            engine.FinishEnemyTurn();
            RunOutTimer(engine);
            rng.Enqueue(11);
            Assert.AreEqual(CounterspellOutcome.Success, engine.TryCounterspell(boss, Bestiary.NecroticBurst));
            Assert.AreEqual(0, wizard.Slots.Available(3));
        }

        [Test]
        public void WitchBolt_SustainsWithoutSlot_AndEndsWhenNotSustained()
        {
            var rng = new ScriptedRandom();
            var wizard = WizardAt(2, SpellId.WitchBolt);
            var engine = Engine(wizard, rng, out var log);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));

            engine.BeginPlayerTurn();
            rng.Enqueue(15, 6);
            Assert.IsTrue(engine.CastSpell(SpellId.WitchBolt, new SpellTargeting { Primary = ogre }).Ok);
            Assert.IsTrue(wizard.IsConcentratingOn(SpellId.WitchBolt));
            Assert.AreEqual(2, wizard.Slots.Available(1));

            RunOutTimer(engine);
            engine.FinishEnemyTurn();
            rng.Enqueue(6);
            var sustained = engine.CastSpell(SpellId.WitchBolt, null);
            Assert.IsTrue(sustained.Sustained);
            Assert.AreEqual(2, wizard.Slots.Available(1), "поддержание не тратит ячейку");
            Assert.AreEqual(85 - 12, ogre.Hp.Current);

            RunOutTimer(engine);
            engine.FinishEnemyTurn();
            RunOutTimer(engine); // ход без поддержания
            Assert.IsFalse(wizard.IsConcentratingOn(SpellId.WitchBolt));
            Assert.IsTrue(log.Contains(CombatEventType.ConcentrationEnded));
        }

        [Test]
        public void TrueStrike_GivesAdvantageNextRound()
        {
            var rng = new ScriptedRandom();
            var wizard = WizardAt(1, SpellId.TrueStrike, SpellId.FireBolt);
            var engine = Engine(wizard, rng, out _);
            var wight = engine.AddMonster(Bestiary.Get(MonsterId.Wight)); // КД 14

            engine.BeginPlayerTurn();
            Assert.IsTrue(engine.CastSpell(SpellId.TrueStrike, new SpellTargeting { Primary = wight }).Ok);
            Assert.IsTrue(wight.Has(StatusKind.TrueStrikeMark));

            RunOutTimer(engine);
            engine.FinishEnemyTurn();

            // Преимущество: броски 3 и 17 → берётся 17; 17 + 5 = 22 против КД 14.
            rng.Enqueue(3, 17, 5);
            var result = engine.CastSpell(SpellId.FireBolt, new SpellTargeting { Primary = wight });
            Assert.IsTrue(result.Outcomes[0].Hit);
            Assert.IsFalse(wight.Has(StatusKind.TrueStrikeMark), "метка расходуется первой атакой");
        }

        [Test]
        public void StoneHand_RestrainsUntilTargetBreaksFree()
        {
            var rng = new ScriptedRandom();
            var wizard = WizardAt(3, SpellId.StoneHand);
            var engine = Engine(wizard, rng, out var log);
            var skeleton = engine.AddMonster(Bestiary.Get(MonsterId.Wight)); // Сила +2

            engine.BeginPlayerTurn();
            rng.Enqueue(2, 3, 3); // спасбросок 2 + 2 = 4 → провал; 2к6 = 6
            var result = engine.CastSpell(SpellId.StoneHand, new SpellTargeting { Primary = skeleton });
            Assert.IsTrue(result.Outcomes[0].Restrained);
            Assert.IsTrue(skeleton.Has(StatusKind.Restrained));

            RunOutTimer(engine);
            rng.Enqueue(3);
            Assert.IsFalse(engine.MonsterTryBreakFree(skeleton), "3 + 2 = 5 против Сл 13");
            rng.Enqueue(19);
            Assert.IsTrue(engine.MonsterTryBreakFree(skeleton));
            Assert.IsFalse(skeleton.Has(StatusKind.Restrained));
            Assert.IsTrue(log.Contains(CombatEventType.EnemyBrokeFree));
        }

        [Test]
        public void AcidBomb_BurnsAgainAtEndOfTargetsTurn()
        {
            var rng = new ScriptedRandom();
            var wizard = WizardAt(4, SpellId.AcidBomb);
            var engine = Engine(wizard, rng, out _);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));

            engine.BeginPlayerTurn();
            rng.Enqueue(2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 3); // 10к4 = 20; спасбросок 3 − 2 → провал
            engine.CastSpell(SpellId.AcidBomb, new SpellTargeting { Area = new List<Monster> { ogre } });
            Assert.AreEqual(65, ogre.Hp.Current);
            Assert.IsTrue(ogre.Has(StatusKind.AcidBurn));

            RunOutTimer(engine);
            rng.Enqueue(2, 2, 2, 2, 2); // 5к4 = 10
            engine.EndMonsterTurn(ogre);
            Assert.AreEqual(55, ogre.Hp.Current);
            Assert.IsFalse(ogre.Has(StatusKind.AcidBurn));
        }

        [Test]
        public void BladeWard_HalvesWeaponDamage()
        {
            var rng = new ScriptedRandom();
            var wizard = WizardAt(1, SpellId.BladeWard);
            var engine = Engine(wizard, rng, out _);
            var skeleton = engine.AddMonster(Bestiary.Get(MonsterId.Skeleton));

            engine.BeginPlayerTurn();
            engine.CastSpell(SpellId.BladeWard, null);
            RunOutTimer(engine);

            rng.Enqueue(15, 4); // 1к6 + 2 = 6 → половина 3
            engine.MonsterAttack(skeleton, skeleton.Def.MeleeAttack, false);
            Assert.AreEqual(8 - 3, wizard.Hp.Current);
        }

        [Test]
        public void WizardDagger_UsesTheActionOfTheWindow()
        {
            var wizard = WizardAt(1, SpellId.FireBolt);
            var engine = Engine(wizard, new SeededRandom(3), out _);
            var ogre = engine.AddMonster(Bestiary.Get(MonsterId.OgreZombie));
            engine.BeginPlayerTurn();

            Assert.IsTrue(engine.PlayerWeaponAttack(Weapons.Dagger, ogre).Valid);
            Assert.AreEqual(AttackDenied.ActionAlreadyUsed, engine.PlayerWeaponAttack(Weapons.Dagger, ogre).Denied);
            Assert.AreEqual(CastStatus.ActionAlreadyUsed, engine.CastSpell(SpellId.FireBolt, new SpellTargeting { Primary = ogre }).Status);
        }

        // ---------------------------------------------------------------- кампания и бестиарий

        [Test]
        public void Campaign_HasFiveStages_BossOnlyAtTheEnd_AndWavesFitTheRoom()
        {
            Assert.AreEqual(PlayerCharacter.MaxLevel, Campaign.Stages.Length);
            for (int i = 0; i < Campaign.Stages.Length; i++)
            {
                var stage = Campaign.Stages[i];
                Assert.AreEqual(i + 1, stage.Number);
                Assert.AreEqual(i == Campaign.Stages.Length - 1, stage.HasBoss);
                foreach (var wave in stage.Waves)
                    Assert.That(wave.Monsters.Length, Is.InRange(1, Campaign.MaxMonstersInRoom));
            }
        }

        [Test]
        public void Bestiary_MatchesDesignDocument()
        {
            var expected = new Dictionary<MonsterId, int[]>
            {
                { MonsterId.Skeleton, new[] { 13, 13 } },
                { MonsterId.Zombie, new[] { 8, 22 } },
                { MonsterId.Ghoul, new[] { 12, 22 } },
                { MonsterId.Cultist, new[] { 12, 9 } },
                { MonsterId.Wight, new[] { 14, 45 } },
                { MonsterId.CultFanatic, new[] { 13, 33 } },
                { MonsterId.OgreZombie, new[] { 8, 85 } },
                { MonsterId.Mordrein, new[] { 17, 135 } }
            };

            foreach (var pair in expected)
            {
                var def = Bestiary.Get(pair.Key);
                Assert.AreEqual(pair.Value[0], def.ArmorClass, def.NameRu + ": КД");
                Assert.AreEqual(pair.Value[1], def.HitPoints, def.NameRu + ": хиты");
            }

            Assert.IsNotNull(Bestiary.Get(MonsterId.CultFanatic).Spells[0], "заклинания фанатика заданы");
            Assert.IsNotNull(Bestiary.Get(MonsterId.Mordrein).Spells[1], "заклинания Мордрейна заданы");
        }

        [Test]
        public void FullStage_CanBePlayedThroughByTheEngine()
        {
            // Автоматический прогон первого этапа: движок работает без сцены и VR.
            var rng = new SeededRandom(12345);
            var fighter = new Fighter(FighterLoadout.MediumSwordAndShield);
            var engine = Engine(fighter, rng, out _);

            int guard = 0;
            foreach (var wave in Campaign.Stage(1).Waves)
            {
                var monsters = new List<Monster>();
                foreach (var id in wave.Monsters) monsters.Add(engine.AddMonster(Bestiary.Get(id)));
                engine.NotifyWaveStarted();

                while (engine.AliveMonsters > 0 && guard++ < 500)
                {
                    engine.BeginPlayerTurn();
                    for (int swing = 0; swing < 4; swing++)
                    {
                        var target = monsters.Find(m => m.IsAlive);
                        if (target == null) break;
                        engine.PlayerWeaponAttack(Weapons.Longsword, target);
                    }

                    engine.EndPlayerTurnEarly();
                    foreach (var monster in monsters)
                    {
                        if (!monster.IsAlive || !fighter.IsAlive) continue;
                        engine.MonsterAttack(monster, monster.Def.MeleeAttack, true);
                        engine.EndMonsterTurn(monster);
                    }

                    if (engine.Turns.Phase == TurnPhase.DeathSaves)
                    {
                        DeathSaveOutcome outcome;
                        do outcome = engine.RollDeathSave();
                        while (outcome == DeathSaveOutcome.Success || outcome == DeathSaveOutcome.Failure);
                        if (outcome == DeathSaveOutcome.Dead) Assert.Pass("игрок пал — правила отработали до конца");
                    }
                }
            }

            Assert.Less(guard, 500, "бой должен закончиться");
            Assert.AreEqual(0, engine.AliveMonsters);
        }
    }
}
