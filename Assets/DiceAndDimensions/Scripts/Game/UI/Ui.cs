using System;
using System.Collections.Generic;
using DiceAndDimensions.Rules;
using TMPro;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>Указатель меню: луч от руки (нажатие курком) и палец виртуальной руки (нажатие касанием).</summary>
    public sealed class UiPointer : MonoBehaviour
    {
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        readonly LineRenderer[] _lines = new LineRenderer[2];
        readonly UiButton[] _poked = new UiButton[2];
        float _nextClick;

        public static UiPointer Create(PlayerRig rig)
        {
            var pointer = rig.gameObject.AddComponent<UiPointer>();
            for (int i = 0; i < 2; i++)
            {
                pointer._lines[i] = Prim.Line("UI Ray " + i, rig.transform, 0.004f, new Color(1f, 0.8f, 0.5f, 0.8f));
                pointer._lines[i].enabled = false;
            }
            return pointer;
        }

        void Update()
        {
            bool menu = UiPanel.Open.Count > 0;
            for (int i = 0; i < 2; i++)
            {
                var hand = i == 0 ? Game.Rig.Left : Game.Rig.Right;
                if (!menu || !hand.Tracked)
                {
                    _lines[i].enabled = false;
                    _poked[i] = null;
                    continue;
                }
                UpdateHand(hand, i);
            }
        }

        void UpdateHand(Hand hand, int index)
        {
            // Палец: кончик указательного пальца касается кнопки.
            var tip = hand.Position + hand.Rotation * new Vector3(0f, -0.12f, 0.03f);
            UiButton poked = null;
            foreach (var panel in UiPanel.Open)
            {
                if (panel == null) continue;
                foreach (var button in panel.GetComponentsInChildren<UiButton>())
                {
                    if (!button.Box.bounds.Contains(tip)) continue;
                    poked = button;
                    break;
                }
                if (poked != null) break;
            }
            if (poked != null && poked != _poked[index] && Time.unscaledTime > _nextClick)
            {
                _nextClick = Time.unscaledTime + 0.35f;
                Game.Vibrate(hand.Side, 0.3f, 0.04f);
                poked.Click();
            }
            _poked[index] = poked;

            // Луч от руки.
            var origin = hand.Position;
            var direction = hand.AimDirection;
            UiButton target = null;
            float nearest = 6f;
            int count = Physics.RaycastNonAlloc(origin, direction, Hits, 6f, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                var button = Hits[i].collider.GetComponent<UiButton>();
                if (button == null || Hits[i].distance >= nearest) continue;
                nearest = Hits[i].distance;
                target = button;
            }

            _lines[index].enabled = target != null;
            if (target == null) return;

            target.MarkHover();
            _lines[index].SetPosition(0, origin);
            _lines[index].SetPosition(1, origin + direction * nearest);
            if (hand.TriggerDown && Time.unscaledTime > _nextClick)
            {
                _nextClick = Time.unscaledTime + 0.25f;
                Game.Vibrate(hand.Side, 0.3f, 0.04f);
                target.Click();
            }
        }
    }

    /// <summary>
    /// Таймер времени действия (GDD, разделы 3 и 4): единственный отсчёт, который видит игрок.
    /// Он показывает время, а не боевую математику.
    /// </summary>
    public sealed class TurnTimerView : MonoBehaviour
    {
        const int Segments = 48;

        LineRenderer _ring;
        TextMeshPro _label;
        int _lastSecond = -1;
        float _yaw;

        public static TurnTimerView Create()
        {
            var view = new GameObject("DD Turn Timer").AddComponent<TurnTimerView>();
            view._ring = Prim.Empty("Ring", view.transform).AddComponent<LineRenderer>();
            view._ring.useWorldSpace = false;
            view._ring.startWidth = view._ring.endWidth = 0.012f;
            view._ring.sharedMaterial = Mat.Additive(Color.white);
            view._ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view._label = Prim.Text("Label", view.transform, Vector3.zero, "", 0.5f, Color.white);
            view._label.rectTransform.sizeDelta = new Vector2(0.4f, 0.1f);
            view.gameObject.SetActive(false);
            return view;
        }

        void LateUpdate()
        {
            var head = Game.Platform.Head;
            // Таймер держится перед игроком чуть ниже линии взгляда и плавно следует за поворотом головы.
            float headYaw = head.eulerAngles.y;
            if (Mathf.Abs(Mathf.DeltaAngle(_yaw, headYaw)) > 35f) _yaw = Mathf.LerpAngle(_yaw, headYaw, Time.unscaledDeltaTime * 3f);
            var rotation = Quaternion.Euler(0f, _yaw, 0f);
            transform.SetPositionAndRotation(head.position + rotation * new Vector3(0f, -0.32f, 0.85f), rotation * Quaternion.Euler(25f, 0f, 0f));
        }

        public void Show(bool visible)
        {
            if (visible && !gameObject.activeSelf) _yaw = Game.Platform.Head.eulerAngles.y;
            gameObject.SetActive(visible);
        }

        public void Refresh(TurnManager turns)
        {
            bool playerTurn = turns.Phase == TurnPhase.PlayerAction;
            Show(turns.Phase == TurnPhase.PlayerAction || turns.Phase == TurnPhase.EnemyTurn);
            if (!gameObject.activeSelf) return;

            float fraction = playerTurn ? Mathf.Clamp01(turns.TimeFraction) : 1f;
            var color = !playerTurn ? new Color(0.9f, 0.2f, 0.15f, 0.9f)
                : turns.InSurgeWindow || turns.ActionSurgeQueued ? new Color(1f, 0.8f, 0.2f, 0.95f)
                : fraction < 0.34f ? new Color(1f, 0.5f, 0.2f, 0.95f) : new Color(0.5f, 0.9f, 1f, 0.95f);

            int points = Mathf.Max(2, Mathf.RoundToInt(Segments * fraction) + 1);
            _ring.positionCount = points;
            for (int i = 0; i < points; i++)
            {
                float angle = Mathf.PI * 0.5f - i * Mathf.PI * 2f / Segments;
                _ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.07f);
            }
            _ring.startColor = _ring.endColor = color;
            _label.color = color;

            if (playerTurn)
            {
                int second = Mathf.CeilToInt(turns.TimeLeft);
                _label.text = second.ToString();
                if (second != _lastSecond && second <= 3 && second > 0) Sfx.Flat("tick", 0.6f);
                _lastSecond = second;
            }
            else
            {
                _label.text = "Ход противников";
                _label.fontSize = 0.22f;
                _lastSecond = -1;
                return;
            }
            _label.fontSize = 0.5f;
        }
    }

    /// <summary>
    /// Дебаг-оверлей (GDD, раздел 2): все броски, урон и хиты в цифрах. Виден только в редакторе
    /// и в сборке разработчика (Development Build); в релизной сборке отключён.
    /// Включается удержанием второй кнопки левого контроллера (Y) или клавишей F1.
    /// </summary>
    public sealed class DebugOverlay : MonoBehaviour
    {
        readonly List<string> _lines = new List<string>();
        readonly List<GameObject> _roomMarkers = new List<GameObject>();
        TextMeshPro _text;
        GameObject _panel;
        float _holdTimer;
        bool _holdLatch;

        public static bool Allowed => Debug.isDebugBuild || Application.isEditor;

        public static DebugOverlay Create()
        {
            var overlay = new GameObject("DD Debug Overlay").AddComponent<DebugOverlay>();
            overlay._panel = Prim.Quad("Back", overlay.transform, Vector3.zero, new Vector2(0.9f, 0.62f), Mat.Transparent(new Color(0f, 0f, 0f, 0.75f)));
            overlay._text = Prim.Text("Text", overlay._panel.transform, new Vector3(0f, 0f, -0.003f), "", 0.2f, new Color(0.6f, 1f, 0.6f));
            overlay._text.transform.localScale = new Vector3(1f / 0.9f, 1f / 0.62f, 1f);
            overlay._text.rectTransform.sizeDelta = new Vector2(0.86f, 0.58f);
            overlay._text.alignment = TextAlignmentOptions.TopLeft;
            overlay._panel.SetActive(false);
            Game.Bus.Published += overlay.OnEvent;
            return overlay;
        }

        void OnDestroy()
        {
            Game.Bus.Published -= OnEvent;
        }

        void OnEvent(CombatEvent e)
        {
            if (string.IsNullOrEmpty(e.Detail)) return;
            _lines.Add(e.Detail);
            if (_lines.Count > 9) _lines.RemoveAt(0);
            Debug.Log("[D&D] " + e.Detail);
        }

        void Update()
        {
            if (!Allowed) return;

            bool held = Game.Platform.GetHand(HandSide.Left).SecondaryButton;
            _holdTimer = held ? _holdTimer + Time.unscaledDeltaTime : 0f;
            if (!held) _holdLatch = false;
            bool toggle = false;
            if (_holdTimer > 1f && !_holdLatch)
            {
                _holdLatch = true;
                toggle = true;
            }
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame) toggle = true;
            if (toggle) SetVisible(!_panel.activeSelf);

            if (!_panel.activeSelf) return;

            var head = Game.Platform.Head;
            var rotation = Quaternion.Euler(0f, head.eulerAngles.y - 38f, 0f);
            transform.SetPositionAndRotation(head.position + rotation * new Vector3(0f, -0.05f, 1.2f), rotation);

            var builder = new System.Text.StringBuilder();
            var engine = Game.Engine;
            if (engine != null)
            {
                builder.Append("<b>").Append(engine.PlayerSummary()).Append("</b>\n");
                builder.Append("Фаза: ").Append(engine.Turns.Phase).Append(", раунд ").Append(engine.Turns.Round)
                    .Append(", осталось ").Append(engine.Turns.TimeLeft.ToString("0.0")).Append(" с\n");
                foreach (var monster in engine.Monsters)
                    if (monster.IsAlive) builder.Append(CombatEngine.MonsterSummary(monster)).Append('\n');
            }
            else
            {
                builder.Append("Боя нет\n");
            }
            builder.Append("<color=#cccccc>");
            foreach (var line in _lines) builder.Append("• ").Append(line).Append('\n');
            builder.Append("</color>");
            _text.text = builder.ToString();
        }

        void SetVisible(bool visible)
        {
            _panel.SetActive(visible);
            foreach (var marker in _roomMarkers) Destroy(marker);
            _roomMarkers.Clear();
            if (!visible || Game.Spawns == null) return;

            // Отладочная визуализация точек появления у дверей, углов и мебели.
            foreach (var point in Game.Spawns.Points)
            {
                Color color;
                switch (point.Kind)
                {
                    case SpawnKind.Door: color = Color.green; break;
                    case SpawnKind.Window: color = Color.cyan; break;
                    case SpawnKind.Corner: color = Color.yellow; break;
                    case SpawnKind.Furniture: color = new Color(1f, 0.5f, 0f); break;
                    case SpawnKind.Floor: color = Color.red; break;
                    default: color = Color.magenta; break;
                }
                color.a = 0.8f;
                var marker = Prim.Sphere("Spawn " + point.Kind, null, point.Stand + Vector3.up * 0.08f, 0.12f, Mat.Additive(color));
                var label = Prim.Text("Label", marker.transform, new Vector3(0f, 2.2f, 0f), point.Kind.ToString(), 1.6f, color);
                label.rectTransform.sizeDelta = new Vector2(4f, 1f);
                _roomMarkers.Add(marker);
            }
        }
    }
}
