using System;
using System.Collections.Generic;
using DiceAndDimensions.Rules;
using UnityEngine;

namespace DiceAndDimensions
{
    public enum GloveStyle { Bare, Leather, Plate }

    /// <summary>
    /// Рука игрока (GDD, разделы 2 и 4): контроллер не отображается, вместо него — модель руки,
    /// пальцы которой сгибаются по хвату и курку. Модель собрана из примитивов как заглушка.
    /// Локальные оси позы хвата: +Z — от мизинца к большому пальцу (вдоль рукояти),
    /// −Y — направление раскрытых пальцев, X — нормаль ладони.
    /// </summary>
    public sealed class Hand : MonoBehaviour
    {
        /// <summary>Наклон направления прицеливания относительно оси рукояти, в градусах.</summary>
        public const float AimPitch = 60f;
        const float PressThreshold = 0.55f;

        public HandSide Side { get; private set; }
        public HandState State { get; private set; }
        public Item Held { get; set; }
        /// <summary>Двуручное оружие, которое эта рука поддерживает второй.</summary>
        public WeaponItem Supporting { get; set; }
        public Vector3 Velocity { get; private set; }
        public readonly Renderer[] BracerRunes = new Renderer[3];

        bool _grip, _trigger, _gripPrev, _triggerPrev;
        Vector3 _lastPosition;
        Transform[][] _fingers;
        Transform[] _thumb;
        Material _skin, _aura;
        float _auraAlpha, _auraTarget;
        Color _auraColor = Color.white;
        GameObject _visual;

        public bool Tracked => State.Tracked;
        public Vector3 Position => transform.position;
        public Quaternion Rotation => transform.rotation;
        public Quaternion AimRotation => transform.rotation * Quaternion.Euler(AimPitch, 0f, 0f);
        public Vector3 AimDirection => AimRotation * Vector3.forward;
        /// <summary>Нормаль ладони в мире.</summary>
        public Vector3 PalmNormal => transform.rotation * (Side == HandSide.Right ? Vector3.left : Vector3.right);
        public bool GripHeld => _grip;
        public bool GripDown => _grip && !_gripPrev;
        public bool GripUp => !_grip && _gripPrev;
        public bool TriggerHeld => _trigger;
        public bool TriggerDown => _trigger && !_triggerPrev;
        public bool TriggerUp => !_trigger && _triggerPrev;
        public bool Empty => Held == null && Supporting == null;

        public static Hand Create(HandSide side, Transform parent)
        {
            var go = Prim.Empty(side == HandSide.Left ? "DD Left Hand" : "DD Right Hand", parent);
            var hand = go.AddComponent<Hand>();
            hand.Side = side;
            hand.Build();
            return hand;
        }

        void Build()
        {
            _visual = Prim.Empty("Visual", transform);
            var root = _visual.transform;
            var n = Side == HandSide.Right ? Vector3.left : Vector3.right;
            _skin = Mat.Opaque(new Color(0.86f, 0.66f, 0.52f));
            var palmCenter = -n * 0.03f;

            Prim.Box("Palm", root, palmCenter, new Vector3(0.026f, 0.09f, 0.085f), _skin);
            Prim.Box("Bracer", root, palmCenter + new Vector3(0f, 0.105f, 0f), new Vector3(0.052f, 0.11f, 0.062f), _skin);

            // Знаки навыков на наруче: светятся, когда навык готов.
            for (int i = 0; i < 3; i++)
            {
                var rune = Prim.Sphere("Rune " + i, root, palmCenter - n * 0.03f + new Vector3(0f, 0.075f + i * 0.03f, 0f), 0.016f,
                    Mat.Emissive(Color.black, Color.black));
                rune.SetActive(false);
                BracerRunes[i] = rune.GetComponent<Renderer>();
            }

            var open = Quaternion.LookRotation(Vector3.down, n);
            float[] lengths = { 0.04f, 0.026f, 0.02f };
            _fingers = new Transform[4][];
            for (int f = 0; f < 4; f++)
            {
                float z = 0.032f - f * 0.021f;
                _fingers[f] = BuildChain(root, palmCenter + n * 0.004f + new Vector3(0f, -0.045f, z), open, lengths, 0.017f);
            }

            var thumbOpen = Quaternion.LookRotation((Vector3.forward * 0.8f + Vector3.down * 0.45f + n * 0.3f).normalized, n);
            _thumb = BuildChain(root, palmCenter + n * 0.012f + new Vector3(0f, -0.005f, 0.045f), thumbOpen, new[] { 0.034f, 0.028f }, 0.019f);

            _aura = Mat.Additive(new Color(1f, 1f, 1f, 0f));
            Prim.Sphere("Aura", root, palmCenter, 0.2f, _aura);
        }

        Transform[] BuildChain(Transform root, Vector3 position, Quaternion rotation, float[] lengths, float thickness)
        {
            var joints = new Transform[lengths.Length];
            var parent = root;
            for (int i = 0; i < lengths.Length; i++)
            {
                var joint = Prim.Empty("Joint", parent).transform;
                if (i == 0)
                {
                    joint.localPosition = position;
                    joint.localRotation = rotation;
                }
                else
                {
                    joint.localPosition = new Vector3(0f, 0f, lengths[i - 1]);
                }
                Prim.Box("Segment", joint, new Vector3(0f, 0f, lengths[i] * 0.5f), new Vector3(thickness, thickness, lengths[i]), _skin);
                joints[i] = joint;
                parent = joint;
            }
            return joints;
        }

        Quaternion[] _fingerRest;
        Quaternion _thumbRest;

        public void SetGlove(GloveStyle style)
        {
            switch (style)
            {
                case GloveStyle.Leather: Mat.SetColor(_skin, new Color(0.38f, 0.23f, 0.12f)); break;
                case GloveStyle.Plate: Mat.SetColor(_skin, new Color(0.62f, 0.64f, 0.68f)); break;
                default: Mat.SetColor(_skin, new Color(0.86f, 0.66f, 0.52f)); break;
            }
        }

        /// <summary>Свечение вокруг руки: лечение, аура временных хитов, «Защита от оружия».</summary>
        public void SetAura(Color color, float alpha)
        {
            _auraColor = color;
            _auraTarget = alpha;
        }

        public void PulseAura(Color color)
        {
            _auraColor = color;
            _auraAlpha = 0.7f;
        }

        public void Tick(HandState state, float dt)
        {
            State = state;
            _visual.SetActive(state.Tracked);
            if (state.Tracked) transform.SetPositionAndRotation(state.Position, state.Rotation);

            var velocity = dt > 0f ? (transform.position - _lastPosition) / dt : Vector3.zero;
            Velocity = Vector3.Lerp(Velocity, velocity, 0.5f);
            _lastPosition = transform.position;

            _gripPrev = _grip;
            _triggerPrev = _trigger;
            _grip = state.Tracked && (state.Grip > PressThreshold || (_grip && state.Grip > PressThreshold - 0.2f));
            _trigger = state.Tracked && (state.Trigger > PressThreshold || (_trigger && state.Trigger > PressThreshold - 0.2f));

            AnimateFingers(state);

            _auraAlpha = Mathf.MoveTowards(_auraAlpha, _auraTarget, dt * 1.2f);
            var color = _auraColor;
            color.a = _auraAlpha * (0.75f + 0.25f * Mathf.Sin(Time.time * 9f));
            Mat.SetColor(_aura, color);
        }

        void AnimateFingers(HandState state)
        {
            if (_fingerRest == null)
            {
                _fingerRest = new Quaternion[4];
                for (int f = 0; f < 4; f++) _fingerRest[f] = _fingers[f][0].localRotation;
                _thumbRest = _thumb[0].localRotation;
            }

            // Хват — кулак, курок — указательный палец.
            for (int f = 0; f < 4; f++)
            {
                float curl = f == 0 ? Mathf.Max(state.Trigger, state.Grip * 0.25f) : state.Grip;
                _fingers[f][0].localRotation = _fingerRest[f] * Quaternion.Euler(-70f * curl, 0f, 0f);
                _fingers[f][1].localRotation = Quaternion.Euler(-85f * curl, 0f, 0f);
                _fingers[f][2].localRotation = Quaternion.Euler(-60f * curl, 0f, 0f);
            }
            float thumbCurl = Mathf.Max(state.Grip, state.Trigger * 0.5f);
            _thumb[0].localRotation = _thumbRest * Quaternion.Euler(-35f * thumbCurl, 0f, 0f);
            _thumb[1].localRotation = Quaternion.Euler(-50f * thumbCurl, 0f, 0f);
        }
    }

    /// <summary>
    /// Игрок в комнате: голова, руки, якоря снаряжения на теле (GDD, раздел 4).
    /// Снаряжение закреплено на теле: кинжалы — на поясе, двуручный меч и щит — за спиной,
    /// гримуар — на поясе. Игрок берёт их хватом; выпущенный предмет сам возвращается на место.
    /// </summary>
    public sealed class PlayerRig : MonoBehaviour
    {
        public Hand Left { get; private set; }
        public Hand Right { get; private set; }
        public readonly List<Item> Items = new List<Item>();

        Transform _body, _hipMain, _hipOff, _backMain, _backOff;
        float _bodyYaw;
        readonly Item[] _hover = new Item[2];

        /// <summary>Клинок вошёл в противника: оружие, цель, точка, был ли это полноценный взмах.</summary>
        public event Action<WeaponItem, EnemyActor, Vector3, bool> WeaponContact;

        public Transform Head => Game.Platform.Head;
        public Hand MainHand => GameSettings.RightHanded ? Right : Left;
        public Hand OffHand => GameSettings.RightHanded ? Left : Right;
        public Hand HandOf(HandSide side) => side == HandSide.Left ? Left : Right;
        public Hand Other(Hand hand) => hand == Left ? Right : Left;

        /// <summary>Точка на полу под игроком.</summary>
        public Vector3 FloorPosition
        {
            get
            {
                var p = Head.position;
                p.y = Game.FloorY;
                return p;
            }
        }

        public Vector3 Chest => Head.position + Vector3.down * 0.3f;
        public Vector3 BodyForward => Quaternion.Euler(0f, _bodyYaw, 0f) * Vector3.forward;

        public static PlayerRig Create()
        {
            var rig = new GameObject("DD Player Rig").AddComponent<PlayerRig>();
            rig.Left = Hand.Create(HandSide.Left, rig.transform);
            rig.Right = Hand.Create(HandSide.Right, rig.transform);
            rig._body = Prim.Empty("Body", rig.transform).transform;
            rig._hipMain = Prim.Empty("Hip Main", rig._body).transform;
            rig._hipOff = Prim.Empty("Hip Off", rig._body).transform;
            rig._backMain = Prim.Empty("Back Main", rig._body).transform;
            rig._backOff = Prim.Empty("Back Off", rig._body).transform;
            rig._bodyYaw = Game.Platform.Head.eulerAngles.y;
            return rig;
        }

        void LayoutHolsters()
        {
            float side = GameSettings.RightHanded ? 1f : -1f;
            float headHeight = Mathf.Max(1f, Head.position.y - Game.FloorY);
            float hip = -headHeight * 0.45f;
            _hipMain.localPosition = new Vector3(0.24f * side, hip, 0.06f);
            _hipOff.localPosition = new Vector3(-0.24f * side, hip, 0.06f);
            // Оружие на поясе висит рукоятью вверх, за спиной — рукоятью над плечом.
            _hipMain.localRotation = _hipOff.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            _backMain.localPosition = new Vector3(0.2f * side, -0.12f, -0.2f);
            _backOff.localPosition = new Vector3(-0.2f * side, -0.12f, -0.2f);
            _backMain.localRotation = _backOff.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.back);
        }

        // ------------------------------------------------------------------ снаряжение

        public void ClearEquipment()
        {
            foreach (var item in Items)
                if (item != null) Destroy(item.gameObject);
            Items.Clear();
            Left.Held = Right.Held = null;
            Left.Supporting = Right.Supporting = null;
            Left.SetGlove(GloveStyle.Bare);
            Right.SetGlove(GloveStyle.Bare);
            SetRunesVisible(false);
        }

        /// <summary>Выдаёт снаряжение по классу и набору; руки получают перчатки под класс.</summary>
        public void Equip(PlayerCharacter character)
        {
            ClearEquipment();
            LayoutHolsters();

            if (character is Fighter fighter)
            {
                var glove = fighter.Loadout == FighterLoadout.Light ? GloveStyle.Leather : GloveStyle.Plate;
                Left.SetGlove(glove);
                Right.SetGlove(glove);
                SetRunesVisible(true);

                switch (fighter.Loadout)
                {
                    case FighterLoadout.Light:
                        AddWeapon(Weapons.Dagger, _hipMain, 0.22f);
                        AddWeapon(Weapons.Dagger, _hipOff, 0.22f);
                        break;
                    case FighterLoadout.MediumSwordAndShield:
                        AddWeapon(Weapons.Longsword, _hipMain, 0.2f);
                        AddShield(_backOff);
                        break;
                    case FighterLoadout.MediumGreatsword:
                        AddWeapon(Weapons.Greatsword, _backMain, 0.32f);
                        break;
                    default:
                        AddWeapon(Weapons.Dagger, _hipMain, 0.22f);
                        AddWeapon(Weapons.Greatsword, _backMain, 0.32f);
                        AddShield(_backOff);
                        break;
                }
            }
            else if (character is Wizard wizard)
            {
                AddWeapon(Weapons.Dagger, _hipMain, 0.22f);
                var grimoire = GrimoireItem.Create(wizard);
                Register(grimoire, _hipOff, 0.22f);
            }
        }

        void AddWeapon(WeaponDef def, Transform holster, float grabRadius)
        {
            Register(WeaponItem.Create(def), holster, grabRadius);
        }

        void AddShield(Transform holster)
        {
            Register(ShieldItem.Create(), holster, 0.34f);
        }

        void Register(Item item, Transform holster, float grabRadius)
        {
            item.transform.SetParent(transform, false);
            item.Holster = holster;
            item.GrabRadius = grabRadius;
            item.SnapToHolster();
            Items.Add(item);
        }

        void SetRunesVisible(bool visible)
        {
            foreach (var hand in new[] { Left, Right })
                foreach (var rune in hand.BracerRunes)
                    rune.gameObject.SetActive(visible && hand == OffHand);
        }

        public T Find<T>() where T : Item
        {
            foreach (var item in Items)
                if (item is T typed) return typed;
            return null;
        }

        public ShieldItem HeldShield
        {
            get
            {
                if (Left.Held is ShieldItem left) return left;
                return Right.Held as ShieldItem;
            }
        }

        public bool HoldsWeapon(Hand hand) => hand.Held is WeaponItem;

        internal void ReportContact(WeaponItem weapon, EnemyActor enemy, Vector3 point, bool strong)
        {
            WeaponContact?.Invoke(weapon, enemy, point, strong);
        }

        // ------------------------------------------------------------------ кадр

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Left.Tick(Game.Platform.GetHand(HandSide.Left), dt);
            Right.Tick(Game.Platform.GetHand(HandSide.Right), dt);

            // Тело поворачивается за головой с запаздыванием, чтобы пояс не «плавал» от взгляда по сторонам.
            float headYaw = Head.eulerAngles.y;
            if (Mathf.Abs(Mathf.DeltaAngle(_bodyYaw, headYaw)) > 40f)
                _bodyYaw = Mathf.MoveTowardsAngle(_bodyYaw, headYaw, 240f * dt);
            _body.SetPositionAndRotation(Head.position, Quaternion.Euler(0f, _bodyYaw, 0f));

            UpdateGrab(Left, 0);
            UpdateGrab(Right, 1);
        }

        void UpdateGrab(Hand hand, int index)
        {
            if (!hand.Tracked) return;

            if (hand.GripUp)
            {
                if (hand.Held != null) hand.Held.Release();
                hand.Supporting = null;
            }

            Item nearest = null;
            float nearestDistance = float.MaxValue;
            if (hand.Empty)
            {
                foreach (var item in Items)
                {
                    if (item.Holder != null) continue;
                    float distance = Vector3.Distance(hand.Position, item.GrabPoint);
                    if (distance > item.GrabRadius || distance >= nearestDistance) continue;
                    nearest = item;
                    nearestDistance = distance;
                }
            }

            // Лёгкий толчок, когда рука нащупала предмет: пояс и спину не видно.
            if (nearest != _hover[index])
            {
                _hover[index] = nearest;
                if (nearest != null) Game.Vibrate(hand.Side, 0.2f, 0.03f);
            }

            if (!hand.GripDown || !hand.Empty) return;

            if (nearest != null)
            {
                nearest.Grab(hand);
                Game.Vibrate(hand.Side, 0.4f, 0.05f);
                return;
            }

            // Вторая рука на рукояти двуручного меча.
            var other = Other(hand);
            if (other.Held is WeaponItem weapon && weapon.Def.TwoHanded &&
                Vector3.Distance(hand.Position, weapon.GrabPoint) < 0.32f)
            {
                hand.Supporting = weapon;
                Game.Vibrate(hand.Side, 0.4f, 0.05f);
            }
        }
    }

    // ====================================================================== предметы

    /// <summary>Предмет снаряжения: в ножнах на теле, в руке или брошен и возвращается.</summary>
    public abstract class Item : MonoBehaviour
    {
        const float ReturnDelay = 3f;

        public Transform Holster;
        public float GrabRadius = 0.2f;
        public Hand Holder { get; private set; }

        bool _dropped;
        float _droppedAt;
        Vector3 _velocity;

        public virtual Vector3 GrabPoint => transform.position;
        public bool InHolster => Holder == null && !_dropped;

        public void SnapToHolster()
        {
            _dropped = false;
            if (Holster != null) transform.SetPositionAndRotation(Holster.position, Holster.rotation);
        }

        public virtual void Grab(Hand hand)
        {
            Holder = hand;
            hand.Held = this;
            _dropped = false;
        }

        public virtual void Release()
        {
            if (Holder == null) return;
            _velocity = Holder.Velocity;
            Holder.Held = null;
            Holder = null;
            _dropped = true;
            _droppedAt = Time.time;
        }

        /// <summary>Поза предмета в руке.</summary>
        protected virtual void FollowHand(Hand hand)
        {
            transform.SetPositionAndRotation(hand.Position, hand.Rotation);
        }

        protected virtual void LateUpdate()
        {
            if (Holder != null)
            {
                FollowHand(Holder);
            }
            else if (_dropped)
            {
                // Выпущенное оружие падает на пол и через несколько секунд возвращается в ножны.
                float floor = Game.FloorY + 0.04f;
                if (transform.position.y > floor)
                {
                    _velocity += Vector3.down * 9.8f * Time.deltaTime;
                    transform.position += _velocity * Time.deltaTime;
                }
                if (Time.time - _droppedAt > ReturnDelay) SnapToHolster();
            }
            else if (Holster != null)
            {
                transform.SetPositionAndRotation(Holster.position, Holster.rotation);
            }

            AfterPose();
        }

        protected virtual void AfterPose() { }
    }

    /// <summary>
    /// Оружие. Каждый взмах, при котором клинок пересекает цель с достаточной скоростью, —
    /// отдельный бросок атаки; слабое касание без замаха не засчитывается (GDD, раздел 3).
    /// </summary>
    public sealed class WeaponItem : Item
    {
        static readonly Collider[] Hits = new Collider[16];

        public WeaponDef Def { get; private set; }
        public float BladeLength { get; private set; }
        public float TipSpeed { get; private set; }
        /// <summary>Минимальная скорость острия, при которой касание считается взмахом, м/с.</summary>
        public float MinSwingSpeed { get; private set; }

        readonly HashSet<EnemyActor> _inside = new HashSet<EnemyActor>();
        readonly HashSet<EnemyActor> _now = new HashSet<EnemyActor>();
        Vector3 _lastTip;
        float _speedA, _speedB;
        LineRenderer _echo;

        public Vector3 Tip => transform.position + transform.forward * BladeLength;
        public override Vector3 GrabPoint => transform.position;

        /// <summary>Двуручный меч считается только при хвате двумя руками.</summary>
        public bool ProperlyHeld
        {
            get
            {
                if (Holder == null) return false;
                if (!Def.TwoHanded) return true;
                return Game.Rig.Other(Holder).Supporting == this;
            }
        }

        public static WeaponItem Create(WeaponDef def)
        {
            var go = new GameObject(def.NameRu);
            var weapon = go.AddComponent<WeaponItem>();
            weapon.Def = def;

            float length, width;
            switch (def.Id)
            {
                case WeaponId.Dagger: length = 0.26f; width = 0.03f; weapon.MinSwingSpeed = 1.4f; break;
                case WeaponId.Longsword: length = 0.85f; width = 0.045f; weapon.MinSwingSpeed = 2.2f; break;
                default: length = 1.2f; width = 0.06f; weapon.MinSwingSpeed = 3f; break;
            }
            weapon.BladeLength = length;

            var steel = Mat.Opaque(new Color(0.75f, 0.78f, 0.82f));
            var leather = Mat.Opaque(new Color(0.25f, 0.15f, 0.08f));
            float handle = def.TwoHanded ? 0.3f : 0.13f;
            Prim.Box("Handle", go.transform, new Vector3(0f, 0f, def.TwoHanded ? -0.06f : 0f), new Vector3(0.028f, 0.028f, handle), leather);
            Prim.Box("Guard", go.transform, new Vector3(0f, 0f, 0.075f), new Vector3(width * 3.2f, 0.02f, 0.02f), steel);
            Prim.Box("Blade", go.transform, new Vector3(0f, 0f, 0.085f + (length - 0.085f) * 0.5f), new Vector3(width, 0.008f, length - 0.085f), steel);

            weapon._echo = Prim.Line("Echo", go.transform, 0.02f, new Color(1f, 0.8f, 0.3f, 0.8f));
            weapon._echo.enabled = false;
            return weapon;
        }

        /// <summary>«Эхо»-след «Всплеска действий».</summary>
        public void SetEcho(bool on)
        {
            _echo.enabled = on;
        }

        protected override void FollowHand(Hand hand)
        {
            var rotation = hand.Rotation;
            var support = Game.Rig.Other(hand);
            if (Def.TwoHanded && support.Supporting == this)
            {
                // Двуручный хват: клинок направлен вдоль линии между руками.
                var direction = hand.Position - support.Position;
                if (direction.magnitude > 0.07f)
                {
                    if (Vector3.Dot(direction, hand.Rotation * Vector3.forward) < 0f) direction = -direction;
                    rotation = Quaternion.LookRotation(direction.normalized, hand.Rotation * Vector3.up);
                }
            }
            transform.SetPositionAndRotation(hand.Position, rotation);
        }

        protected override void AfterPose()
        {
            float dt = Time.unscaledDeltaTime;
            var tip = Tip;
            float speed = dt > 0f ? Vector3.Distance(tip, _lastTip) / dt : 0f;
            // Берём максимум за три кадра: в момент касания рука уже тормозит.
            TipSpeed = Mathf.Max(speed, Mathf.Max(_speedA, _speedB));
            _speedB = _speedA;
            _speedA = speed;

            if (_echo.enabled)
            {
                _echo.SetPosition(0, _lastTip);
                _echo.SetPosition(1, tip);
            }
            _lastTip = tip;

            if (Holder == null)
            {
                _inside.Clear();
                return;
            }

            _now.Clear();
            var bladeStart = transform.position + transform.forward * 0.1f;
            int count = Physics.OverlapCapsuleNonAlloc(bladeStart, tip, 0.035f, Hits, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                var enemy = Hits[i].GetComponentInParent<EnemyActor>();
                if (enemy == null || !enemy.Targetable) continue;
                _now.Add(enemy);
                if (_inside.Contains(enemy)) continue;

                bool strong = TipSpeed >= MinSwingSpeed && ProperlyHeld;
                var point = Hits[i].ClosestPoint((bladeStart + tip) * 0.5f);
                Game.Rig.ReportContact(this, enemy, point, strong);
            }

            // Чтобы ударить ту же цель ещё раз, клинок должен выйти из неё: один взмах — один бросок.
            _inside.Clear();
            foreach (var enemy in _now) _inside.Add(enemy);
        }
    }

    /// <summary>
    /// Щит. Даёт +2 к КД только при активном блоке — когда игрок подставляет его под удар
    /// (GDD, разделы 3 и 7.2).
    /// </summary>
    public sealed class ShieldItem : Item
    {
        public static ShieldItem Create()
        {
            var go = new GameObject("Щит");
            var shield = go.AddComponent<ShieldItem>();
            var wood = Mat.Opaque(new Color(0.35f, 0.22f, 0.1f));
            var steel = Mat.Opaque(new Color(0.7f, 0.72f, 0.76f));
            // Лицевая сторона щита — вдоль локальной оси +Z.
            var disc = Prim.Cylinder("Disc", go.transform, Vector3.zero, 0.52f, 0.03f, wood);
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var boss = Prim.Sphere("Boss", go.transform, new Vector3(0f, 0f, 0.02f), 0.13f, steel);
            boss.transform.localScale = new Vector3(0.13f, 0.13f, 0.06f);
            return shield;
        }

        public Vector3 Face => transform.forward;

        protected override void FollowHand(Hand hand)
        {
            // Щит сидит на предплечье, лицом наружу — от тыльной стороны ладони.
            var outward = -hand.PalmNormal;
            var position = hand.Position + outward * 0.07f + hand.Rotation * new Vector3(0f, 0.09f, 0f);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(outward, hand.Rotation * Vector3.forward));
        }

        /// <summary>Подставлен ли щит под удар: он в руке, между атакующим и игроком и обращён к атакующему.</summary>
        public bool Blocks(Vector3 attacker, Vector3 defender)
        {
            if (Holder == null) return false;
            var toAttacker = attacker - transform.position;
            if (Vector3.Dot(Face, toAttacker.normalized) < 0.3f) return false;

            var line = defender - attacker;
            float t = Vector3.Dot(transform.position - attacker, line) / Mathf.Max(0.0001f, line.sqrMagnitude);
            if (t < 0.2f || t > 1.15f) return false;
            var closest = attacker + line * Mathf.Clamp01(t);
            return Vector3.Distance(closest, transform.position) < 0.42f;
        }
    }
}
