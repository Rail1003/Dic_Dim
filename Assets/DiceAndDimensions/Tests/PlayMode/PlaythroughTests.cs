using System.Collections;
using System.Collections.Generic;
using DiceAndDimensions.Rules;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace DiceAndDimensions.Tests
{
    /// <summary>
    /// Автопрогон игры без гарнитуры: тест сам нажимает кнопки меню и «играет» через движок правил,
    /// а сцена, противники, волны, босс и обратная связь работают как в настоящей игре.
    /// Любая ошибка или исключение в логе проваливает тест.
    /// Запуск: Window → General → Test Runner → PlayMode.
    /// </summary>
    public class PlaythroughTests
    {
        const float RealTimeout = 420f;
        Scene _previousScene, _testScene;
        System.Func<IXrPlatform> _previousPlatform;
        System.Func<IRoomSource> _previousRoomSource;

        [SetUp]
        public void SetUp()
        {
            // Прогон не зависит от того, подключён ли Quest через Link: всегда мышь, клавиатура и тестовая комната.
            _previousScene = SceneManager.GetActiveScene();
            _testScene = SceneManager.CreateScene("Dice and Dimensions Playthrough");
            SceneManager.SetActiveScene(_testScene);
            _previousPlatform = PlatformRegistry.CreatePlatform;
            _previousRoomSource = PlatformRegistry.CreateRoomSource;
            PlatformRegistry.CreatePlatform = () => null;
            PlatformRegistry.CreateRoomSource = () => new SimulatedRoomSource();
            Time.timeScale = 10f;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            UiPanel.CloseAll();
            SceneManager.SetActiveScene(_previousScene);
            yield return SceneManager.UnloadSceneAsync(_testScene);
            PlatformRegistry.CreatePlatform = _previousPlatform;
            PlatformRegistry.CreateRoomSource = _previousRoomSource;
            Game.Engine = null;
            Game.Enemies.Clear();
            Game.Rig = null;
            Game.Platform = null;
            Game.Room = null;
            Game.Spawns = null;
        }

        static UiButton FindButton(string text)
        {
            foreach (var panel in UiPanel.Open)
            {
                if (panel == null) continue;
                foreach (var button in panel.GetComponentsInChildren<UiButton>())
                    if (button.Label.text.Contains(text)) return button;
            }
            return null;
        }

        static IEnumerator Click(string text, float timeout = 60f)
        {
            float until = Time.realtimeSinceStartup + timeout;
            UiButton button = null;
            while (button == null && Time.realtimeSinceStartup < until)
            {
                button = FindButton(text);
                if (button == null) yield return null;
            }
            Assert.IsNotNull(button, "Не появилась кнопка «" + text + "»");
            button.Click();
            yield return null;
        }

        /// <summary>Выбирает заклинания в открытой панели и нажимает «Готово».</summary>
        static IEnumerator PickSpells()
        {
            yield return null;
            var done = FindButton("Готово");
            Assert.IsNotNull(done, "Нет панели выбора заклинаний");
            foreach (var button in done.GetComponentInParent<UiPanel>().GetComponentsInChildren<UiButton>())
            {
                if (done.Interactable) break;
                if (button != done) button.Click();
            }
            Assert.IsTrue(done.Interactable, "Не удалось набрать нужное число заклинаний");
            done.Click();
            yield return null;
        }

        /// <summary>
        /// Герой прогона не должен падать: полное лечение не спасает от одного удара сильнее всех хитов
        /// (у волшебника их мало), поэтому сверху даётся большой запас временных хитов.
        /// </summary>
        static void KeepAlive(CombatEngine engine)
        {
            engine.Player.Hp.RestoreFull();
            engine.Player.Hp.GrantTemporary(100000);
        }

        static void FighterActs(CombatEngine engine)
        {
            var weapon = Game.Rig.Find<WeaponItem>();
            foreach (var enemy in new List<EnemyActor>(Game.Enemies))
            {
                if (enemy == null || !enemy.Targetable) continue;
                PlayerCombat.LastContactPoint = enemy.Center;
                engine.PlayerWeaponAttack(weapon.Def, enemy.Monster);
            }
        }

        static void WizardActs(CombatEngine engine)
        {
            var wizard = engine.Wizard;
            if (wizard.ActionUsedThisWindow) return;
            EnemyActor target = null;
            var area = new List<Monster>();
            foreach (var enemy in Game.Enemies)
            {
                if (enemy == null || !enemy.Targetable) continue;
                if (target == null) target = enemy;
                area.Add(enemy.Monster);
            }
            if (target == null) return;

            // Самое сильное из доступных заклинаний.
            for (int i = wizard.KnownSpells.Count - 1; i >= 0; i--)
            {
                var id = wizard.KnownSpells[i];
                if (engine.CanCast(id) != CastStatus.Success) continue;
                var result = engine.CastSpell(id, new SpellTargeting { Primary = target.Monster, Area = area });
                if (result.Ok) return;
            }
        }

        IEnumerator Play(bool wizard, bool fight)
        {
            new GameObject("Boot").AddComponent<GameBootstrap>();
            yield return Click("Начать игру");

            if (wizard)
            {
                yield return Click("Волшебник");
                yield return PickSpells();
            }
            else
            {
                yield return Click("Воин");
                yield return Click(Progression.LoadoutName(FighterLoadout.MediumSwordAndShield));
            }

            float until = Time.realtimeSinceStartup + RealTimeout;
            string ending = null;
            int stagesCleared = 0;
            while (ending == null && Time.realtimeSinceStartup < until)
            {
                if (FindButton("В главное меню") != null) ending = "victory";
                else if (FindButton("Начать заново") != null) ending = "defeat";
                else if (FindButton("Дальше") != null)
                {
                    stagesCleared++;
                    yield return Click("Дальше");
                }
                else if (FindButton("Выбрать заклинания") != null)
                {
                    stagesCleared++;
                    yield return Click("Выбрать заклинания");
                    yield return PickSpells();
                }
                else
                {
                    var engine = Game.Engine;
                    if (fight && engine != null && engine.Turns.Phase == TurnPhase.PlayerAction)
                    {
                        KeepAlive(engine);
                        if (wizard)
                        {
                            engine.Wizard.Slots.RestoreAll();
                            WizardActs(engine);
                        }
                        else FighterActs(engine);
                        // Герой уже сделал всё, что мог: не ждём таймер, чтобы прогон шёл быстрее.
                        engine.EndPlayerTurnEarly();
                    }
                    else if (fight && engine != null && engine.Turns.Phase == TurnPhase.EnemyTurn)
                    {
                        KeepAlive(engine);
                    }
                }
                yield return null;
            }

            Debug.Log("[D&D test] Итог: " + ending + ", пройдено этапов: " + stagesCleared);
            Assert.IsNotNull(ending, "Игра не дошла до конца за отведённое время; пройдено этапов: " + stagesCleared);
            if (fight)
            {
                Assert.AreEqual("victory", ending);
                Assert.AreEqual(Campaign.Stages.Length - 1, stagesCleared, "уровень повышается после каждого этапа, кроме последнего");
            }
            else
            {
                Assert.AreEqual("defeat", ending);
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Fighter_WinsAllFiveStagesAndTheBoss()
        {
            yield return Play(false, true);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Wizard_WinsAllFiveStagesAndTheBoss()
        {
            yield return Play(true, true);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator IdleFighter_FallsAndDeathSavesEndTheRun()
        {
            yield return Play(false, false);
        }

        [UnityTest]
        public IEnumerator SceneEdits_AreUsedByMenuAndSpawnMap()
        {
            var manager = new GameObject("Game").AddComponent<GameManager>();
            var prefab = Resources.Load<GameObject>("GameLayout");
            var layout = Object.Instantiate(prefab, manager.transform).GetComponent<GameLayout>();
            manager.Layout = layout;
            var main = System.Array.Find(layout.Menus.GetComponentsInChildren<UiPanel>(true), panel => panel.ScreenId == "Main");
            var start = System.Array.Find(main.GetComponentsInChildren<UiButton>(true), button => button.ActionId == "Start");
            var door = System.Array.Find(layout.TestRoom.GetComponentsInChildren<SceneRoomPart>(), part => part.Kind == RoomPartKind.Door);
            var position = start.transform.localPosition + Vector3.right * 0.1f;
            start.transform.localPosition = position;
            start.Label.text = "Войти";
            door.transform.position += Vector3.right * 0.25f;

            yield return Click("Войти");
            Assert.AreEqual("Class", UiPanel.Open[0].ScreenId);
            Assert.AreEqual(position, start.transform.localPosition);
            Assert.AreSame(layout.Player, Game.Rig);
            Assert.IsTrue(Game.Spawns.Points.Exists(point => point.Kind == SpawnKind.Door && point.Origin == door.transform.position));
        }

        [UnityTest]
        public IEnumerator Room_SpawnMapAndNavigationAreBuilt()
        {
            new GameObject("Boot").AddComponent<GameBootstrap>();
            yield return Click("Начать игру");

            Assert.IsNotNull(Game.Room);
            Assert.IsTrue(RoomNavigation.Built, "навигационная сетка построена");
            var kinds = new HashSet<SpawnKind>();
            foreach (var point in Game.Spawns.Points) kinds.Add(point.Kind);
            foreach (SpawnKind kind in System.Enum.GetValues(typeof(SpawnKind)))
                Assert.IsTrue(kinds.Contains(kind), "есть точка появления: " + kind);

            // Точка появления выбирается не ближе 1,5 м к игроку.
            var chosen = Game.Spawns.Choose(new[] { SpawnKind.Door }, Game.Rig.FloorPosition, Vector3.forward, null, new System.Random(1));
            Assert.GreaterOrEqual(Vector3.Distance(chosen.Stand, Game.Rig.FloorPosition), SpawnMap.MinDistanceToPlayer);
        }
    }
}
