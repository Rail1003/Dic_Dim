using System;
using System.Collections.Generic;
using DiceAndDimensions.Rules;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Игрок в комнате: голова, руки, якоря снаряжения на теле (GDD, раздел 4).
    /// Снаряжение закреплено на теле: рукояти и щит — на уровне пояса,
    /// гримуар — на поясе. Игрок берёт их хватом; выпущенный предмет сам возвращается на место.
    /// </summary>
    public sealed class PlayerRig : MonoBehaviour
    {
        [field: SerializeField] public Hand Left { get; private set; }
        [field: SerializeField] public Hand Right { get; private set; }
        public readonly List<Item> Items = new List<Item>();

        [SerializeField] Transform _body, _hipMain, _hipOff, _backMain, _backOff;
        [SerializeField] float beltHeight = 1f;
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

        Transform[] _holsters;
        Vector3[] _restPositions;

        public void Initialize()
        {
            Left.Initialize();
            Right.Initialize();
            _bodyYaw = Head.eulerAngles.y;
            _holsters = new[] { _hipMain, _hipOff, _backMain, _backOff };
            _restPositions = Array.ConvertAll(_holsters, anchor => anchor.localPosition);
            enabled = true;
        }

        void LayoutHolsters()
        {
            float side = GameSettings.RightHanded ? 1f : -1f;
            for (int i = 0; i < _holsters.Length; i++)
            {
                var point = _restPositions[i];
                point.x *= side;
                _holsters[i].localPosition = point;
            }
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
                var glove = fighter.Loadout == FighterLoadout.Light ? GloveStyle.Leather :
                    fighter.Loadout == FighterLoadout.Heavy ? GloveStyle.Plate : GloveStyle.Mail;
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
            _body.SetPositionAndRotation(FloorPosition + Vector3.up * beltHeight, Quaternion.Euler(0f, _bodyYaw, 0f));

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

        internal void RefreshGrip()
        {
            if (Holder != null) FollowHand(Holder);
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

            float length = EquipmentModels.WeaponReach(def.Id);
            float width;
            switch (def.Id)
            {
                case WeaponId.Dagger: width = 0.03f; weapon.MinSwingSpeed = 1.4f; break;
                case WeaponId.Longsword: width = 0.045f; weapon.MinSwingSpeed = 2.2f; break;
                default: width = 0.06f; weapon.MinSwingSpeed = 3f; break;
            }
            weapon.BladeLength = length;

            var model = GameAssets.Instance?.Equipment?.Weapon(def.Id);
            if (model != null) Instantiate(model, go.transform, false);
            else BuildPlaceholder(go.transform, def.TwoHanded, length, width);

            weapon._echo = Prim.Line("Echo", go.transform, 0.02f, new Color(1f, 0.8f, 0.3f, 0.8f));
            weapon._echo.enabled = false;
            return weapon;
        }

        static void BuildPlaceholder(Transform root, bool twoHanded, float length, float width)
        {
            var steel = Mat.Opaque(new Color(0.75f, 0.78f, 0.82f));
            var leather = Mat.Opaque(new Color(0.25f, 0.15f, 0.08f));
            float handle = twoHanded ? 0.3f : 0.13f;
            Prim.Box("Handle", root, new Vector3(0f, 0f, twoHanded ? -0.06f : 0f), new Vector3(0.028f, 0.028f, handle), leather);
            Prim.Box("Guard", root, new Vector3(0f, 0f, 0.075f), new Vector3(width * 3.2f, 0.02f, 0.02f), steel);
            Prim.Box("Blade", root, new Vector3(0f, 0f, 0.085f + (length - 0.085f) * 0.5f), new Vector3(width, 0.008f, length - 0.085f), steel);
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
            var model = GameAssets.Instance?.Equipment?.Shield;
            if (model != null)
            {
                Instantiate(model, go.transform, false);
                return shield;
            }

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
