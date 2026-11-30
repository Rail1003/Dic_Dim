using System;
using System.Collections;
using System.Collections.Generic;
using DiceAndDimensions.Rules;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceAndDimensions
{
    /// <summary>Откуда берутся гарнитура и комната. Реализацию для Quest регистрирует файл Meta/MetaPlatform.cs.</summary>
    public static class PlatformRegistry
    {
        public static Func<IXrPlatform> CreatePlatform;
        public static Func<IRoomSource> CreateRoomSource;
    }

    /// <summary>
    /// Игровой цикл (GDD, раздел 8): анализ комнаты → главное меню → выбор класса → снаряжение или
    /// заговоры → этапы 1–5 с повышением уровня → Мордрейн → победа. Поражение — заново с выбора класса.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        IRoomSource _roomSource;
        CombatDirector _director;
        TurnTimerView _timer;
        PlayerCharacter _player;
        int _stage;
        TMPro.TextMeshPro _banner;
        float _bannerUntil;
        float _passthroughCheckAt = -1f;

        public static GameManager Create()
        {
            return new GameObject("DD Game Manager").AddComponent<GameManager>();
        }

        IEnumerator Start()
        {
            // Входной слой: Quest через Meta XR SDK, иначе — мышь и клавиатура в редакторе.
            IXrPlatform platform = PlatformRegistry.CreatePlatform != null ? PlatformRegistry.CreatePlatform() : null;
            if (platform == null) platform = DesktopPlatform.Create();
            Game.Platform = platform;
            Debug.Log("[D&D] Платформа: " + platform.Name);

            if (FindAnyObjectByType<Light>() == null)
            {
                var light = new GameObject("DD Light").AddComponent<Light>();
                light.type = LightType.Directional;
                light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                light.intensity = 1.1f;
            }

            Sfx.Create(platform.Head);
            ScreenEffects.Create(platform.Head);
            Game.Rig = PlayerRig.Create();
            PlayerCombat.Create(Game.Rig);
            UiPointer.Create(Game.Rig);
            FeedbackDirector.Create();
            if (DebugOverlay.Allowed) DebugOverlay.Create();
            _timer = TurnTimerView.Create();
            _director = CombatDirector.Create();
            _director.StageCleared += OnStageCleared;
            _director.PlayerDefeated += OnPlayerDefeated;

            _banner = Prim.Text("Banner", transform, Vector3.zero, "", 0.6f, new Color(1f, 0.85f, 0.6f));
            _banner.rectTransform.sizeDelta = new Vector2(1.6f, 0.4f);
            _banner.gameObject.SetActive(false);

            yield return null;
            yield return AnalyzeRoom(false);
        }

        void Update()
        {
            if (_director != null && _director.Engine != null && _director.Running) _timer.Refresh(_director.Engine.Turns);
            else if (_timer != null) _timer.Show(false);

            if (_banner != null && _banner.gameObject.activeSelf)
            {
                var head = Game.Platform.Head;
                var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                _banner.transform.SetPositionAndRotation(head.position + forward * 1.4f + Vector3.up * 0.25f, Quaternion.LookRotation(forward));
                if (Time.time > _bannerUntil) _banner.gameObject.SetActive(false);
            }

            CheckPassthrough();
            if (Application.isEditor) EditorShortcuts();
        }

        /// <summary>
        /// Через Link passthrough включается отдельной настройкой приложения Meta Quest Link. Если его нет,
        /// игра остаётся играбельной — комнату рисует <see cref="RoomVisual"/>, — но подсказываем, как включить.
        /// </summary>
        void CheckPassthrough()
        {
            if (Game.Platform == null || Game.Platform is DesktopPlatform) return;
            if (_passthroughCheckAt < 0f) _passthroughCheckAt = Time.unscaledTime + 6f;
            if (_passthroughCheckAt == float.MaxValue || Time.unscaledTime < _passthroughCheckAt) return;
            _passthroughCheckAt = float.MaxValue;
            if (Game.Platform.SeesRealRoom) return;

            Debug.LogWarning("[D&D] Passthrough через Link не запустился: в приложении Meta Quest Link включи " +
                             "Settings → Beta → Developer Runtime Features → Passthrough over Meta Quest Link. Пока комната показана моделью.");
            Banner("Passthrough через Link выключен.\nВ приложении Meta Quest Link: Settings → Beta →\nPassthrough over Meta Quest Link", 9f, 0.3f);
        }

        void Banner(string text, float seconds = 3f, float fontSize = 0.6f)
        {
            _banner.text = text;
            _banner.fontSize = fontSize;
            _banner.gameObject.SetActive(true);
            _bannerUntil = Time.time + seconds;
        }

        // ------------------------------------------------------------------ анализ комнаты

        IEnumerator AnalyzeRoom(bool simulated)
        {
            UiPanel.CloseAll();
            var wait = UiPanel.Create("Анализ комнаты", 1f, 0.4f);
            wait.AddText("Читаю модель комнаты: стены, двери, окна и мебель…", -0.03f, 0.3f, 0.2f);

            _roomSource = simulated || PlatformRegistry.CreateRoomSource == null
                ? new SimulatedRoomSource()
                : PlatformRegistry.CreateRoomSource();
            _roomSource.Load();

            float timeout = Time.unscaledTime + 20f;
            while (_roomSource.State == RoomScanState.Loading && Time.unscaledTime < timeout) yield return null;
            wait.Close();

            if (_roomSource.State != RoomScanState.Ready || _roomSource.Model == null)
            {
                ShowRoomProblem(_roomSource.State);
                yield break;
            }

            UseRoom(_roomSource.Model);
            ShowMainMenu();
        }

        void UseRoom(RoomModel room)
        {
            Game.Room = room;
            Game.Spawns = new SpawnMap(room);
            RoomNavigation.Build(room);
            RoomVisual.Show(room);
            Debug.Log("[D&D] Комната: дверей " + room.Doors.Count + ", окон " + room.Windows.Count + ", мебели " + room.Furniture.Count +
                      ", точек появления " + Game.Spawns.Points.Count + ", навигация " + (RoomNavigation.Built ? "построена" : "по прямой") +
                      (room.Simulated ? " (тестовая комната)" : ""));
        }

        void ShowRoomProblem(RoomScanState state)
        {
            string text;
            switch (state)
            {
                case RoomScanState.NoPermission:
                    text = Application.platform == RuntimePlatform.Android
                        ? "Игре нужен доступ к данным пространства. Разреши его в настройках гарнитуры и повтори."
                        : "Данные комнаты не приходят через Link. В приложении Meta Quest Link на ПК: Settings → Beta → Developer Runtime Features → включи «Spatial Data over Meta Quest Link» и повтори.";
                    break;
                case RoomScanState.NotScanned:
                    text = "Комната ещё не отсканирована. На гарнитуре: Настройки → Физическое пространство → Настройка пространства; отметь стены, двери и мебель, затем повтори.";
                    break;
                case RoomScanState.Loading: text = "Модель комнаты не загрузилась вовремя."; break;
                default: text = "Не удалось прочитать модель комнаты."; break;
            }

            var panel = UiPanel.Create("Комната не готова", 1.1f, 0.75f);
            panel.AddText(text, 0.12f, 0.3f, 0.25f);
            panel.AddButton("Настроить пространство", 0f, -0.06f, 0.8f, 0.1f, () =>
            {
                _roomSource.RequestSpaceSetup();
                StartCoroutine(AnalyzeRoom(false));
            });
            panel.AddButton("Повторить", 0f, -0.18f, 0.8f, 0.1f, () => StartCoroutine(AnalyzeRoom(false)));
            panel.AddButton("Играть в тестовой комнате", 0f, -0.3f, 0.8f, 0.1f, () =>
            {
                UiPanel.CloseAll();
                var head = Game.Platform.Head.position;
                UseRoom(SimulatedRoomSource.Build(head, Mathf.Min(0f, head.y - 1.2f)));
                ShowMainMenu();
            });
        }

        // ------------------------------------------------------------------ меню

        void ShowMainMenu()
        {
            UiPanel.CloseAll();
            _director.Stop();
            Game.Rig.ClearEquipment();
            _player = null;

            var panel = UiPanel.Create("Dice & Dimensions", 1f, 0.72f);
            panel.AddText("Твоя комната — подземелье. Кости бросаются, цифр нет.", 0.2f, 0.26f, 0.08f);
            panel.AddButton("Начать игру", 0f, 0.06f, 0.7f, 0.12f, ShowClassSelect);
            panel.AddButton("Настройки", 0f, -0.09f, 0.7f, 0.12f, ShowSettings);
            panel.AddButton("Выход из игры", 0f, -0.24f, 0.7f, 0.12f, Application.Quit);
        }

        void ShowSettings()
        {
            UiPanel.CloseAll();
            var panel = UiPanel.Create("Настройки", 1.2f, 1.05f);
            float y = 0.32f;

            void Stepper(string name, Func<float> get, Action<float> set)
            {
                var label = panel.AddText("", y, 0.3f, 0.08f, -0.2f, 0.7f);
                void Refresh() => label.text = name + ": " + Mathf.RoundToInt(get() * 100f) + " %";
                Refresh();
                panel.AddButton("−", 0.32f, y, 0.1f, 0.09f, () => { set(get() - 0.1f); Refresh(); });
                panel.AddButton("+", 0.46f, y, 0.1f, 0.09f, () => { set(get() + 0.1f); Refresh(); Game.VibrateBoth(0.6f, 0.08f); });
                y -= 0.12f;
            }

            Stepper("Громкость музыки", () => GameSettings.MusicVolume, GameSettings.SetMusicVolume);
            Stepper("Громкость эффектов", () => GameSettings.SfxVolume, GameSettings.SetSfxVolume);
            Stepper("Сила вибрации", () => GameSettings.Vibration, GameSettings.SetVibration);

            UiButton handButton = null;
            handButton = panel.AddButton("", 0f, y, 0.9f, 0.1f, () =>
            {
                GameSettings.SetRightHanded(!GameSettings.RightHanded);
                handButton.Label.text = "Ведущая рука: " + (GameSettings.RightHanded ? "правая" : "левая");
            }, 0.32f);
            handButton.Label.text = "Ведущая рука: " + (GameSettings.RightHanded ? "правая" : "левая");
            y -= 0.12f;

            UiButton comfortButton = null;
            comfortButton = panel.AddButton("", 0f, y, 0.9f, 0.1f, () =>
            {
                GameSettings.SetComfort(!GameSettings.Comfort);
                comfortButton.Label.text = "Режим комфорта (без вспышек и замедлений): " + (GameSettings.Comfort ? "вкл" : "выкл");
            }, 0.26f);
            comfortButton.Label.text = "Режим комфорта (без вспышек и замедлений): " + (GameSettings.Comfort ? "вкл" : "выкл");
            y -= 0.12f;

            panel.AddButton("Повторный анализ комнаты", 0f, y, 0.9f, 0.1f, () => StartCoroutine(AnalyzeRoom(false)), 0.32f);
            y -= 0.14f;
            panel.AddButton("Назад", 0f, y, 0.5f, 0.1f, ShowMainMenu);
        }

        void ShowClassSelect()
        {
            UiPanel.CloseAll();
            _director.Stop();
            Game.Rig.ClearEquipment();
            _player = null;

            var panel = UiPanel.Create("Выбор класса", 1.3f, 0.85f);
            panel.AddButton("Воин", -0.31f, 0.2f, 0.56f, 0.12f, ShowLoadoutSelect);
            panel.AddText("Оружие, доспехи и щит. За время действия — сколько угодно ударов, по одному на каждый взмах.", 0f, 0.3f, 0.3f, -0.31f, 0.56f)
                .transform.localPosition = new Vector3(-0.31f, -0.03f, -0.004f);
            panel.AddButton("Волшебник", 0.31f, 0.2f, 0.56f, 0.12f, () => ShowSpellSelect(new Wizard(), true));
            panel.AddText("Гримуар и заклинания. Одно заклинание за время действия; сильные расходуют ячейки.", 0f, 0.3f, 0.3f, 0.31f, 0.56f)
                .transform.localPosition = new Vector3(0.31f, -0.03f, -0.004f);
            panel.AddButton("Назад", 0f, -0.3f, 0.4f, 0.1f, ShowMainMenu);
        }

        void ShowLoadoutSelect()
        {
            UiPanel.CloseAll();
            var panel = UiPanel.Create("Снаряжение воина", 1.4f, 1.1f);
            float y = 0.3f;
            foreach (var loadout in Progression.AllLoadouts)
            {
                var chosen = loadout;
                panel.AddButton(Progression.LoadoutName(loadout), -0.4f, y, 0.52f, 0.14f, () =>
                {
                    _player = new Fighter(chosen);
                    BeginRun();
                }, 0.3f);
                panel.AddText(Progression.LoadoutDescription(loadout), y, 0.24f, 0.16f, 0.27f, 0.78f).alignment = TMPro.TextAlignmentOptions.Left;
                y -= 0.19f;
            }
            panel.AddButton("Назад", 0f, -0.45f, 0.4f, 0.1f, ShowClassSelect);
        }

        /// <summary>Выбор заклинаний: на 1-м уровне — 2 заговора из 4, далее по таблице GDD.</summary>
        void ShowSpellSelect(Wizard wizard, bool newCharacter)
        {
            UiPanel.CloseAll();
            var choice = SpellCatalog.ChoiceForLevel(wizard.Level);
            var panel = UiPanel.Create(choice.Title + ": выбери " + choice.PickCount, 1.5f, 0.42f + choice.Options.Length * 0.17f);
            var picked = new List<SpellId>();
            var buttons = new List<UiButton>();
            UiButton done = null;
            float y = panel.Height * 0.5f - 0.2f;

            foreach (var id in choice.Options)
            {
                var spell = id;
                var def = SpellCatalog.Get(id);
                UiButton button = null;
                button = panel.AddButton(def.NameRu, -0.47f, y, 0.48f, 0.13f, () =>
                {
                    if (picked.Contains(spell)) picked.Remove(spell);
                    else if (picked.Count < choice.PickCount) picked.Add(spell);
                    button.Selected = picked.Contains(spell);
                    done.Interactable = picked.Count == choice.PickCount;
                }, 0.28f);
                buttons.Add(button);
                panel.AddText(def.Summary, y, 0.22f, 0.15f, 0.26f, 0.92f).alignment = TMPro.TextAlignmentOptions.Left;
                y -= 0.17f;
            }

            done = panel.AddButton("Готово", 0f, -panel.Height * 0.5f + 0.09f, 0.4f, 0.1f, () =>
            {
                foreach (var id in picked) wizard.Learn(id);
                if (newCharacter)
                {
                    _player = wizard;
                    BeginRun();
                }
                else
                {
                    var grimoire = Game.Rig.Find<GrimoireItem>();
                    if (grimoire != null) grimoire.RefreshPages();
                    StartStage(_stage + 1);
                }
            });
            done.Interactable = false;
        }

        // ------------------------------------------------------------------ этапы

        void BeginRun()
        {
            Game.Rig.Equip(_player);
            AutoGrabOnDesktop();
            StartStage(1);
        }

        void StartStage(int stage)
        {
            UiPanel.CloseAll();
            _stage = stage;
            Banner(Campaign.Stage(stage).Title, 3.5f);
            _director.Begin(_player, stage);
        }

        void OnStageCleared()
        {
            if (_stage >= Campaign.Stages.Length)
            {
                ShowVictory();
                return;
            }

            // Один этап — один уровень: навык или заклинания, хиты и ресурсы восстанавливаются.
            _director.Engine.LevelUpPlayer();
            _director.Stop();
            var reward = Progression.For(_player.Class, _player.Level);

            var panel = UiPanel.Create("Этап пройден", 1.2f, 0.75f);
            if (_player is Wizard wizard)
            {
                var grimoire = Game.Rig.Find<GrimoireItem>();
                if (grimoire != null) grimoire.RefreshPages();
                panel.AddText("Силы восстановлены, камни гримуара снова горят.\nТебе открываются новые заклинания: " + reward.Title.ToLowerInvariant() + ".", 0.08f, 0.3f, 0.3f);
                panel.AddButton("Выбрать заклинания", 0f, -0.24f, 0.7f, 0.11f, () => ShowSpellSelect(wizard, false));
            }
            else
            {
                panel.AddText("Раны затянулись. Новый навык:", 0.2f, 0.28f, 0.08f);
                var title = panel.AddText(reward.Title, 0.12f, 0.4f, 0.08f);
                title.color = new Color(1f, 0.8f, 0.4f);
                panel.AddText(reward.Description + "\n<i>" + reward.HowTo + "</i>", -0.04f, 0.26f, 0.24f);
                panel.AddButton("Дальше", 0f, -0.27f, 0.5f, 0.11f, () => StartStage(_stage + 1));
            }
        }

        void ShowVictory()
        {
            _director.Stop();
            Sfx.Flat("victory");
            var panel = UiPanel.Create("Победа", 1.1f, 0.6f);
            panel.AddText("Архилич Мордрейн повержен. Тьма уходит из комнаты — она снова твоя.", 0.06f, 0.32f, 0.25f);
            panel.AddButton("В главное меню", 0f, -0.18f, 0.7f, 0.11f, ShowMainMenu);
        }

        void OnPlayerDefeated()
        {
            _director.Stop();
            var panel = UiPanel.Create("Поражение", 1.1f, 0.6f);
            panel.AddText("Сердце остановилось. Подземелье ждёт нового героя.", 0.06f, 0.32f, 0.25f);
            // Игра начинается заново с выбора класса.
            panel.AddButton("Начать заново", 0f, -0.18f, 0.7f, 0.11f, ShowClassSelect);
        }

        // ------------------------------------------------------------------ редактор без гарнитуры

        /// <summary>С мышью и клавиатурой предметы с пояса не достать — сразу кладём их в руки.</summary>
        void AutoGrabOnDesktop()
        {
            if (!(Game.Platform is DesktopPlatform)) return;
            var rig = Game.Rig;
            foreach (var item in rig.Items)
            {
                if (item is GrimoireItem && rig.Left.Held == null) item.Grab(rig.Left);
                else if (item is ShieldItem && rig.Left.Held == null) item.Grab(rig.Left);
                else if (item is WeaponItem && rig.Right.Held == null) item.Grab(rig.Right);
            }
        }

        /// <summary>Клавиши для проверки в редакторе: H — удар по ближайшему врагу, N — закончить время действия.</summary>
        void EditorShortcuts()
        {
            var keyboard = Keyboard.current;
            var engine = Game.Engine;
            if (keyboard == null || engine == null) return;

            if (keyboard.nKey.wasPressedThisFrame) engine.EndPlayerTurnEarly();
            if (keyboard.hKey.wasPressedThisFrame)
            {
                EnemyActor nearest = null;
                foreach (var enemy in Game.Enemies)
                    if (enemy != null && enemy.Targetable &&
                        (nearest == null || Vector3.Distance(enemy.transform.position, Game.Rig.FloorPosition) <
                         Vector3.Distance(nearest.transform.position, Game.Rig.FloorPosition))) nearest = enemy;
                var weapon = Game.Rig.Find<WeaponItem>();
                if (nearest == null || weapon == null) return;
                PlayerCombat.LastContactPoint = nearest.Center;
                PlayerCombat.LastContactHand = HandSide.Right;
                engine.PlayerWeaponAttack(weapon.Def, nearest.Monster);
            }
        }
    }

    /// <summary>
    /// Запасной входной слой для редактора без гарнитуры: камера управляется мышью (правая кнопка)
    /// и клавишами WASD; левая кнопка мыши — курок правой руки, G и F — хваты, Q/E — стик влево/вправо.
    /// </summary>
    public sealed class DesktopPlatform : MonoBehaviour, IXrPlatform
    {
        Transform _head;
        float _yaw, _pitch;

        public string Name => "Desktop";
        public Transform Head => _head;

        public static DesktopPlatform Create()
        {
            var platform = new GameObject("DD Desktop Platform").AddComponent<DesktopPlatform>();
            var camera = Camera.main;
            if (camera == null)
            {
                camera = new GameObject("DD Camera").AddComponent<Camera>();
                camera.tag = "MainCamera";
                camera.gameObject.AddComponent<AudioListener>();
                camera.nearClipPlane = 0.05f;
                camera.backgroundColor = new Color(0.12f, 0.12f, 0.14f);
                camera.clearFlags = CameraClearFlags.SolidColor;
            }
            platform._head = camera.transform;
            if (platform._head.position.y < 0.5f) platform._head.position = new Vector3(0f, 1.6f, 0f);
            platform._yaw = platform._head.eulerAngles.y;
            return platform;
        }

        void Update()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                _yaw += delta.x * 0.15f;
                _pitch = Mathf.Clamp(_pitch - delta.y * 0.15f, -80f, 80f);
            }
            _head.rotation = Quaternion.Euler(_pitch, _yaw, 0f);

            if (keyboard == null) return;
            var move = Vector3.zero;
            if (keyboard.wKey.isPressed) move += Vector3.forward;
            if (keyboard.sKey.isPressed) move += Vector3.back;
            if (keyboard.aKey.isPressed) move += Vector3.left;
            if (keyboard.dKey.isPressed) move += Vector3.right;
            _head.position += Quaternion.Euler(0f, _yaw, 0f) * move * (1.5f * Time.unscaledDeltaTime);
        }

        public HandState GetHand(HandSide side)
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            float x = side == HandSide.Right ? 0.2f : -0.2f;
            var state = new HandState
            {
                Tracked = true,
                Position = _head.position + _head.rotation * new Vector3(x, -0.22f, 0.45f),
                // Поза хвата наклонена так, чтобы направление прицеливания совпало со взглядом.
                Rotation = _head.rotation * Quaternion.Euler(-Hand.AimPitch, 0f, 0f)
            };
            if (keyboard == null) return state;

            if (side == HandSide.Right)
            {
                state.Trigger = mouse != null && mouse.leftButton.isPressed ? 1f : 0f;
                state.Grip = keyboard.gKey.isPressed ? 1f : 0f;
            }
            else
            {
                state.Grip = keyboard.fKey.isPressed ? 1f : 0f;
                state.Stick = new Vector2((keyboard.eKey.isPressed ? 1f : 0f) - (keyboard.qKey.isPressed ? 1f : 0f),
                    (keyboard.rKey.isPressed ? 1f : 0f) - (keyboard.vKey.isPressed ? 1f : 0f));
                state.SecondaryButton = keyboard.yKey.isPressed;
            }
            return state;
        }

        public void Vibrate(HandSide side, float amplitude, float seconds) { }

        public bool SeesRealRoom => false;
    }
}
