using System.Collections.Generic;
using DiceAndDimensions.Rules;
using TMPro;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Гримуар волшебника (GDD, раздел 4): книга в нерабочей руке. На странице — выбранное заклинание,
    /// перелистывание — стиком руки с книгой или взмахом другой руки над страницей.
    /// Светящиеся камни — доступные ячейки заклинаний; израсходованный камень гаснет.
    /// </summary>
    public sealed class GrimoireItem : Item
    {
        static readonly DamageType[] Elements =
            { DamageType.Fire, DamageType.Cold, DamageType.Acid, DamageType.Lightning, DamageType.Poison };

        static readonly Color[] CircleColors =
        {
            new Color(0.4f, 0.8f, 1f), new Color(0.4f, 1f, 0.5f), new Color(1f, 0.85f, 0.3f),
            new Color(1f, 0.5f, 0.2f), new Color(0.9f, 0.3f, 1f)
        };

        public Wizard Wizard { get; private set; }
        public readonly List<SpellId> Pages = new List<SpellId>();
        public DamageType Element { get; private set; } = DamageType.Fire;

        int _page, _elementIndex;
        TextMeshPro _title, _body;
        readonly Material[][] _gems = new Material[SpellSlots.MaxCircle][];
        string _signature;
        float _nextFlip;
        Transform _leaf;
        TextMeshPro _leafTitle, _leafBody;
        int _turn;
        float _progress;
        bool _dragging, _commit, _waitForExit;
        bool _stickCentered = true;

        public bool HasPage => Pages.Count > 0;
        public SpellId Current => Pages[Mathf.Clamp(_page, 0, Pages.Count - 1)];

        public static GrimoireItem Create(Wizard wizard)
        {
            var go = new GameObject("Гримуар");
            var book = go.AddComponent<GrimoireItem>();
            book.Wizard = wizard;

            // Игровой текст занимает правую страницу. Рисунок рун на левой остаётся видимым.
            var model = GameAssets.Instance?.Equipment?.Grimoire;
            float pageX = model != null ? 0.078f : 0f;
            float textWidth = model != null ? 0.132f : 0.16f;
            float pageDepth = model != null ? -0.018f : -0.0165f;
            float gemOffset = model != null ? -0.078f : 0f;
            if (model != null) Instantiate(model, go.transform, false);
            else Prim.Box("Cover", go.transform, Vector3.zero, new Vector3(0.19f, 0.25f, 0.03f), Mat.Opaque(new Color(0.3f, 0.07f, 0.07f)));

            Prim.Quad("Spell Page", go.transform, new Vector3(pageX, 0.012f, pageDepth),
                new Vector2(textWidth + 0.01f, 0.2f), Mat.Opaque(new Color(0.93f, 0.88f, 0.75f)));

            book._title = Prim.Text("Title", go.transform, new Vector3(pageX, 0.085f, pageDepth - 0.0015f), "", 0.16f, new Color(0.25f, 0.05f, 0.05f));
            book._title.rectTransform.sizeDelta = new Vector2(textWidth, 0.04f);
            book._title.fontStyle = FontStyles.Bold;
            book._body = Prim.Text("Body", go.transform, new Vector3(pageX, 0.005f, pageDepth - 0.0015f), "", 0.085f, new Color(0.15f, 0.12f, 0.1f));
            book._body.rectTransform.sizeDelta = new Vector2(textWidth, 0.12f);
            book._body.alignment = TextAlignmentOptions.Top;

            for (int circle = 0; circle < SpellSlots.MaxCircle; circle++)
            {
                book._gems[circle] = new Material[4];
                for (int i = 0; i < 4; i++)
                {
                    var material = Mat.Emissive(Color.black, Color.black);
                    Prim.Sphere("Gem", go.transform, new Vector3(gemOffset - 0.066f + circle * 0.033f,
                        -0.115f + i * 0.013f, pageDepth - 0.001f), 0.011f, material);
                    book._gems[circle][i] = material;
                }
            }

            book._leaf = Prim.Empty("Page hinge", go.transform).transform;
            book._leaf.localPosition = Vector3.forward * (pageDepth - 0.003f);
            Prim.Box("Turning page", book._leaf, new Vector3(pageX, 0.012f, 0f),
                new Vector3(textWidth + 0.01f, 0.2f, 0.001f), Mat.Opaque(new Color(0.94f, 0.89f, 0.76f)));
            book._leafTitle = Instantiate(book._title, book._leaf, false);
            book._leafBody = Instantiate(book._body, book._leaf, false);
            book._leafTitle.transform.localPosition -= Vector3.forward * pageDepth;
            book._leafBody.transform.localPosition -= Vector3.forward * pageDepth;
            book._leaf.gameObject.SetActive(false);
            book.RefreshPages();
            return book;
        }

        /// <summary>Перечитать список заклинаний: реакции на страницы не попадают — они применяются жестом.</summary>
        public void RefreshPages()
        {
            Pages.Clear();
            foreach (var id in Wizard.KnownSpells)
                if (!SpellCatalog.Get(id).IsReaction) Pages.Add(id);
            _page = Mathf.Clamp(_page, 0, Mathf.Max(0, Pages.Count - 1));
            _signature = null;
        }

        public void Flip(int direction)
        {
            if (_turn != 0 || direction == 0 || Pages.Count < 2 || Time.unscaledTime < _nextFlip) return;
            _turn = direction > 0 ? 1 : -1;
            _progress = 0f;
            _commit = true;
            _leaf.gameObject.SetActive(true);
            _leafTitle.text = _title.text;
            _leafBody.text = _body.text;
            if (_turn < 0) WritePage(Pages[(_page + Pages.Count - 1) % Pages.Count], _leafTitle, _leafBody);
            _leaf.localRotation = Quaternion.Euler(0, _turn > 0 ? 0 : 180, 0);
        }

        void AnimatePage()
        {
            if (_turn == 0) return;
            if (!_dragging)
                _progress = Mathf.MoveTowards(_progress, _commit ? 1f : 0f, Time.unscaledDeltaTime * 3.5f);
            _leaf.localRotation = Quaternion.Euler(0, 180f * (_turn > 0 ? _progress : 1f - _progress), 0);
            if (_dragging || (_progress > 0f && _progress < 1f)) return;
            _leaf.gameObject.SetActive(false);
            int direction = _turn;
            _turn = 0;
            _nextFlip = Time.unscaledTime + 0.12f;
            if (!_commit || Pages.Count < 2) return;
            _page = (_page + direction + Pages.Count) % Pages.Count;
            _signature = null;
            Sfx.At("page", transform.position, 0.8f);
            if (Holder != null) Game.Vibrate(Holder.Side, 0.25f, 0.03f);
        }

        public void CycleElement(int direction)
        {
            _elementIndex = (_elementIndex + direction + Elements.Length) % Elements.Length;
            Element = Elements[_elementIndex];
            _signature = null;
            Sfx.At("click", transform.position, 0.6f);
        }

        protected override void FollowHand(Hand hand)
        {
            // Книга лежит над кулаком и развёрнута страницей к лицу.
            var away = hand.Position - Game.Rig.Head.position;
            if (away.sqrMagnitude < 0.001f) away = Game.Rig.Head.forward;
            var rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
            transform.SetPositionAndRotation(hand.Position + rotation * new Vector3(
                hand.Side == HandSide.Left ? 0.07f : -0.07f, 0.105f, 0.035f), rotation);
        }

        protected override void AfterPose()
        {
            if (Holder != null) HandleFlipInput();
            else { _dragging = _commit = _waitForExit = false; }
            AnimatePage();

            string signature = _page + "|" + Element + "|" + Wizard.Slots + "|" + Wizard.Level + "|" +
                               (Wizard.Concentration != null ? Wizard.Concentration.Spell.ToString() : "");
            if (signature == _signature) return;
            _signature = signature;

            if (HasPage) WritePage(Current, _title, _body);
            else
            {
                _title.text = "Гримуар";
                _body.text = "Страницы пусты.";
            }

            // Камни: светится столько, сколько ячеек осталось; потухшие — израсходованы.
            for (int circle = 1; circle <= SpellSlots.MaxCircle; circle++)
            {
                int max = Wizard.Slots.Max(circle);
                int available = Wizard.Slots.Available(circle);
                for (int i = 0; i < 4; i++)
                {
                    var material = _gems[circle - 1][i];
                    var color = CircleColors[circle - 1];
                    if (i >= max) { Mat.SetColor(material, new Color(0.25f, 0.06f, 0.06f)); Mat.SetEmission(material, Color.black); }
                    else if (i < available) { Mat.SetColor(material, color); Mat.SetEmission(material, color * 1.8f); }
                    else { Mat.SetColor(material, new Color(0.12f, 0.12f, 0.12f)); Mat.SetEmission(material, Color.black); }
                }
            }
        }

        void WritePage(SpellId id, TextMeshPro title, TextMeshPro body)
        {
            var def = SpellCatalog.Get(id);
            title.text = def.NameRu;
            string text = def.Summary + "\n\n<i>" + def.HowTo + "</i>";
            if (id == SpellId.ElementalBreath) text += "\n<b>Стихия: " + DamageTypes.NameRu(Element) + "</b>";
            if (Wizard.IsConcentratingOn(id)) text += "\n<b>Заклинание действует</b>";
            if (id == SpellId.FireBolt) text += "\n<b>Зажми A/X и нарисуй круг.</b>";
            if (id == SpellId.BladeWard) text += "\n<b>A/X — треугольник вершиной вниз.</b>";
            body.text = text;
        }

        void HandleFlipInput()
        {
            var stick = Holder.State.Stick;
            if (stick.magnitude < 0.3f) _stickCentered = true;
            else if (_stickCentered && stick.magnitude > 0.7f)
            {
                _stickCentered = false;
                if (Mathf.Abs(stick.x) > Mathf.Abs(stick.y)) Flip(stick.x > 0f ? 1 : -1);
                else if (HasPage && Current == SpellId.ElementalBreath) CycleElement(stick.y > 0f ? 1 : -1);
            }

            var other = Game.Rig.Other(Holder);
            Vector3 p = transform.InverseTransformPoint(other.Position);
            bool near = other.Tracked && Holder.Tracked && other.Empty && !other.TriggerHeld &&
                !other.State.PrimaryButton && Mathf.Abs(p.y) < 0.14f && Mathf.Abs(p.x) < 0.21f &&
                p.z > -0.17f && p.z < 0.025f;
            if (!near)
            {
                _waitForExit = false;
                if (_dragging) { _dragging = false; _commit = _progress >= 0.5f; }
                return;
            }
            if (_turn == 0 && !_waitForExit && Mathf.Abs(p.x) >= 0.08f)
            {
                Flip(p.x > 0f ? 1 : -1);
                _dragging = _turn != 0;
                _commit = false;
            }
            if (!_dragging) return;
            _progress = Mathf.Clamp01(0.5f - p.x * _turn / 0.22f);
            if (_progress >= 0.6f)
            {
                _dragging = false;
                _commit = _waitForExit = true;
            }
        }
    }

    /// <summary>
    /// Действия игрока в бою (GDD, разделы 3, 4 и 7): взмахи оружием, жесты навыков воина,
    /// наведение и выпуск заклинаний, реакции волшебника. Сам ничего не считает —
    /// сообщает движку правил, что сделал игрок.
    /// </summary>
    public sealed class PlayerCombat : MonoBehaviour
    {
        PlayerRig _rig;
        float _chestTimer, _raiseTimer, _nextSkillTime, _shieldGestureTimer;
        LineRenderer _aimLine, _areaRing, _targetRing;
        bool _aiming;
        readonly List<(float x, float y)> _stroke = new List<(float, float)>(192);
        LineRenderer _ink;
        Hand _drawing;
        Vector3 _start, _right;
        EnemyActor _aimTarget;
        Vector3 _aimPoint;

        /// <summary>Точка и рука последнего удара — слой обратной связи берёт их для искр и вибрации.</summary>
        public static Vector3 LastContactPoint;
        public static HandSide LastContactHand;

        public static PlayerCombat Create(PlayerRig rig)
        {
            var combat = rig.gameObject.AddComponent<PlayerCombat>();
            combat._rig = rig;
            rig.WeaponContact += combat.OnWeaponContact;
            combat._aimLine = Prim.Line("Aim Line", rig.transform, 0.006f, new Color(0.7f, 0.85f, 1f, 0.7f));
            combat._areaRing = Prim.Ring("Area Ring", rig.transform, 1f, 0.02f, new Color(1f, 0.6f, 0.2f, 0.9f));
            combat._targetRing = Prim.Ring("Target Ring", rig.transform, 0.35f, 0.02f, new Color(0.7f, 0.85f, 1f, 0.9f));
            combat._ink = Prim.Line("Rune stroke", rig.transform, 0.006f, new Color(0.35f, 0.9f, 1f));
            combat._ink.enabled = false;
            combat.HidePreview();
            return combat;
        }

        void HidePreview()
        {
            _aimLine.enabled = false;
            _areaRing.enabled = false;
            _targetRing.enabled = false;
        }

        // ------------------------------------------------------------------ оружие

        void OnWeaponContact(WeaponItem weapon, EnemyActor enemy, Vector3 point, bool strong)
        {
            var engine = Game.Engine;
            if (engine == null || weapon.Holder == null) return;
            var side = weapon.Holder.Side;

            // Вне времени действия и без замаха удар не засчитывается — только глухое касание.
            if (engine.Turns.Phase != TurnPhase.PlayerAction || !strong)
            {
                Sfx.At("tap", point, 0.5f);
                Game.Vibrate(side, 0.12f, 0.03f);
                return;
            }

            LastContactPoint = point;
            LastContactHand = side;
            var result = engine.PlayerWeaponAttack(weapon.Def, enemy.Monster);
            if (result.Denied == AttackDenied.ActionAlreadyUsed)
            {
                Sfx.At("tap", point, 0.5f);
                Game.Vibrate(side, 0.12f, 0.03f);
            }
        }

        // ------------------------------------------------------------------ кадр

        void Update()
        {
            var engine = Game.Engine;
            if (_drawing != null && (engine?.Wizard == null || engine.Turns.Phase != TurnPhase.PlayerAction))
                ClearStroke();
            if (engine == null || engine.Turns.Phase == TurnPhase.None || engine.Turns.Phase == TurnPhase.DeathSaves)
            {
                if (_aiming) { _aiming = false; HidePreview(); }
                UpdateRunes(engine);
                return;
            }

            if (engine.Fighter != null) UpdateFighter(engine);
            if (engine.Wizard != null) UpdateWizard(engine);
            UpdateRunes(engine);
        }

        // ------------------------------------------------------------------ воин: жесты навыков

        void UpdateFighter(CombatEngine engine)
        {
            var fighter = engine.Fighter;
            bool surge = engine.Turns.ActionSurgeQueued || engine.Turns.InSurgeWindow;
            foreach (var item in _rig.Items)
                if (item is WeaponItem weapon) weapon.SetEcho(surge && weapon.Holder != null);

            if (engine.Turns.Phase != TurnPhase.PlayerAction || Time.time < _nextSkillTime) return;
            float dt = Time.deltaTime;

            // «Второе дыхание»: прижать кулак к груди.
            bool atChest = false;
            foreach (var hand in new[] { _rig.Left, _rig.Right })
                if (hand.Tracked && hand.GripHeld && Vector3.Distance(hand.Position, _rig.Chest + _rig.BodyForward * 0.1f) < 0.17f) atChest = true;
            _chestTimer = atChest ? _chestTimer + dt : 0f;
            if (_chestTimer > 0.5f && fighter.IsUnlocked(FighterSkill.SecondWind) && fighter.Hp.Current < fighter.Hp.Max)
            {
                _chestTimer = 0f;
                _nextSkillTime = Time.time + 1f;
                engine.UseSecondWind();
                return;
            }

            // «Всплеск действий»: поднять оружие над головой.
            bool raised = false;
            foreach (var hand in new[] { _rig.Left, _rig.Right })
                if (hand.Tracked && _rig.HoldsWeapon(hand) && hand.Position.y > _rig.Head.position.y + 0.12f) raised = true;
            _raiseTimer = raised ? _raiseTimer + dt : 0f;
            if (_raiseTimer > 0.4f && fighter.IsUnlocked(FighterSkill.ActionSurge) && fighter.ActionSurgeReady && !surge)
            {
                _raiseTimer = 0f;
                _nextSkillTime = Time.time + 1f;
                engine.UseActionSurge();
                return;
            }

            // «Адреналин»: удар кулаком о кулак.
            if (fighter.IsUnlocked(FighterSkill.Adrenaline) && _rig.Left.Tracked && _rig.Right.Tracked &&
                _rig.Left.GripHeld && _rig.Right.GripHeld &&
                Vector3.Distance(_rig.Left.Position, _rig.Right.Position) < 0.13f &&
                (_rig.Left.Velocity - _rig.Right.Velocity).magnitude > 0.6f &&
                fighter.GetSkillState(FighterSkill.Adrenaline) == SkillState.Ready)
            {
                _nextSkillTime = Time.time + 1f;
                engine.UseAdrenaline();
            }
        }

        /// <summary>Знаки на наруче: светятся, когда навык готов; пульсируют, пока действует; тёмные — потрачен.</summary>
        void UpdateRunes(CombatEngine engine)
        {
            var fighter = engine != null ? engine.Fighter : null;
            var runes = _rig.OffHand.BracerRunes;
            var skills = new[] { FighterSkill.SecondWind, FighterSkill.ActionSurge, FighterSkill.Adrenaline };
            var colors = new[] { new Color(0.3f, 1f, 0.4f), new Color(1f, 0.8f, 0.2f), new Color(1f, 0.3f, 0.2f) };
            for (int i = 0; i < runes.Length; i++)
            {
                var state = fighter != null ? fighter.GetSkillState(skills[i]) : SkillState.Locked;
                bool visible = state != SkillState.Locked;
                if (runes[i].gameObject.activeSelf != visible) runes[i].gameObject.SetActive(visible);
                if (!visible) continue;
                float glow = state == SkillState.Ready ? 2f : state == SkillState.Active ? 1.5f + Mathf.Sin(Time.time * 8f) : 0f;
                Mat.SetColor(runes[i].sharedMaterial, state == SkillState.Spent ? new Color(0.1f, 0.1f, 0.1f) : colors[i]);
                Mat.SetEmission(runes[i].sharedMaterial, colors[i] * glow);
            }
        }

        // ------------------------------------------------------------------ волшебник

        void UpdateWizard(CombatEngine engine)
        {
            var wizard = engine.Wizard;
            var grimoire = _rig.Find<GrimoireItem>();
            var castHand = grimoire != null && grimoire.Holder != null ? _rig.Other(grimoire.Holder) : _rig.MainHand;

            if (engine.Turns.Phase == TurnPhase.EnemyTurn)
            {
                if (_aiming) { _aiming = false; HidePreview(); }
                UpdateReactions(engine, wizard, castHand);
                return;
            }

            if (grimoire == null || grimoire.Holder == null || !grimoire.Holder.Tracked || !grimoire.HasPage || !castHand.Tracked)
            {
                ClearStroke();
                if (_aiming) { _aiming = false; HidePreview(); }
                return;
            }

            if (_drawing != null && (_drawing != castHand || !castHand.Empty)) ClearStroke();
            if (castHand.Empty && (castHand.State.PrimaryButton || _drawing != null))
            {
                _aiming = false;
                HidePreview();
                DrawRune(engine, wizard, grimoire, castHand);
                return;
            }

            var def = SpellCatalog.Get(grimoire.Current);
            if (castHand.TriggerHeld && !(castHand.Held is WeaponItem))
            {
                _aiming = true;
                UpdateAim(def, castHand);
            }
            else if (_aiming)
            {
                _aiming = false;
                HidePreview();
                if (castHand.TriggerUp) Cast(engine, wizard, grimoire, def, castHand);
            }
        }

        void ClearStroke()
        {
            _drawing = null;
            _stroke.Clear();
            _ink.enabled = false;
            _ink.positionCount = 0;
        }

        void DrawRune(CombatEngine engine, Wizard wizard, GrimoireItem book, Hand hand)
        {
            if (_drawing == null)
            {
                _drawing = hand;
                _start = hand.Position;
                _right = Quaternion.Euler(0, _rig.Head.eulerAngles.y, 0) * Vector3.right;
                _ink.enabled = true;
            }
            var offset = hand.Position - _start;
            float x = Vector3.Dot(offset, _right), y = offset.y;
            int n = _stroke.Count;
            if (n < 192 && (n == 0 || Mathf.Abs(x - _stroke[n - 1].x) + Mathf.Abs(y - _stroke[n - 1].y) > 0.008f))
            {
                _stroke.Add((x, y));
                _ink.positionCount = n + 1;
                _ink.SetPosition(n, hand.Position);
            }
            if (hand.State.PrimaryButton) return;

            var id = _stroke.Count < 192 ? SpellRunes.Recognize(_stroke) : null;
            ClearStroke();
            if (!id.HasValue || !wizard.Knows(id.Value))
            {
                Fizzle(hand, false);
                return;
            }
            var def = SpellCatalog.Get(id.Value);
            UpdateAim(def, hand);
            HidePreview();
            Cast(engine, wizard, book, def, hand);
        }

        static bool AimsFromBody(SpellDef def) => def.Shape == AreaShape.Cone || def.Shape == AreaShape.Cube;

        void UpdateAim(SpellDef def, Hand hand)
        {
            var origin = hand.Position;
            var direction = hand.AimDirection;
            _aimTarget = null;
            _areaRing.enabled = false;
            _targetRing.enabled = false;

            if (def.Kind == SpellKind.Self || def.Kind == SpellKind.MultiAttack || AimsFromBody(def))
            {
                _aimLine.enabled = false;
                return;
            }

            float range = def.RangeFeet > 0f ? Mathf.Max(2f, Game.Feet(def.RangeFeet)) : 30f;
            _aimTarget = PickTarget(origin, direction, def.NeedsTarget ? 12f : 6f, range);
            _aimPoint = _aimTarget != null ? _aimTarget.transform.position : FloorPoint(origin, direction, range);

            _aimLine.enabled = true;
            _aimLine.SetPosition(0, origin);
            _aimLine.SetPosition(1, _aimTarget != null ? _aimTarget.Center : _aimPoint);

            if (def.NeedsTarget && _aimTarget != null)
            {
                _targetRing.enabled = true;
                _targetRing.transform.position = _aimTarget.transform.position + Vector3.up * 0.03f;
            }
            else if (def.Shape == AreaShape.Sphere || def.Shape == AreaShape.Cylinder)
            {
                float radius = AreaRadius(def);
                _areaRing.enabled = true;
                _areaRing.transform.position = _aimPoint + Vector3.up * 0.03f;
                _areaRing.transform.localScale = Vector3.one * radius;
            }
        }

        static float AreaRadius(SpellDef def) => Mathf.Max(0.5f, Game.Feet(def.SizeFeet));

        /// <summary>Враг, ближайший к лучу прицеливания.</summary>
        static EnemyActor PickTarget(Vector3 origin, Vector3 direction, float maxAngle, float range)
        {
            EnemyActor best = null;
            float bestAngle = maxAngle;
            foreach (var enemy in Game.Enemies)
            {
                if (enemy == null || !enemy.Targetable) continue;
                var to = enemy.Center - origin;
                if (to.magnitude > range + 0.5f) continue;
                float angle = Vector3.Angle(direction, to);
                if (angle >= bestAngle) continue;
                bestAngle = angle;
                best = enemy;
            }
            return best;
        }

        /// <summary>Точка на полу, куда указывает рука; дальность ограничена комнатой.</summary>
        static Vector3 FloorPoint(Vector3 origin, Vector3 direction, float range)
        {
            float floor = Game.FloorY;
            Vector3 point;
            if (direction.y < -0.05f)
            {
                float t = (floor - origin.y) / direction.y;
                point = origin + direction * Mathf.Min(t, range);
            }
            else
            {
                point = origin + direction * Mathf.Min(range, 3f);
            }
            point.y = floor;

            var room = Game.Room;
            if (room != null && !room.Contains(point))
            {
                // Двигаем точку обратно к игроку, пока она не окажется в комнате.
                var start = origin;
                start.y = floor;
                for (int i = 1; i <= 10 && !room.Contains(point); i++) point = Vector3.Lerp(point, start, 0.15f);
            }
            return point;
        }

        List<Monster> EnemiesInArea(SpellDef def, Hand hand, out Vector3 center)
        {
            var result = new List<Monster>();
            float size = AreaRadius(def);
            var head = _rig.Head;
            var flatForward = Vector3.ProjectOnPlane(AimsFromBody(def) && def.Shape == AreaShape.Cone ? head.forward : hand.AimDirection, Vector3.up).normalized;
            if (flatForward.sqrMagnitude < 0.01f) flatForward = _rig.BodyForward;
            var feet = _rig.FloorPosition;
            center = _aimPoint;

            foreach (var enemy in Game.Enemies)
            {
                if (enemy == null || !enemy.Targetable) continue;
                var position = enemy.transform.position;
                bool inside;
                switch (def.Shape)
                {
                    case AreaShape.Cone:
                    {
                        var to = position - feet;
                        to.y = 0f;
                        inside = to.magnitude <= size + 0.3f && (to.magnitude < 0.4f || Vector3.Angle(flatForward, to) <= 32f);
                        center = feet + flatForward * size * 0.6f;
                        break;
                    }
                    case AreaShape.Cube:
                    {
                        var to = position - feet;
                        float forward = Vector3.Dot(to, flatForward);
                        float sideways = Vector3.Dot(to, Vector3.Cross(Vector3.up, flatForward));
                        inside = forward > -0.2f && forward <= size + 0.3f && Mathf.Abs(sideways) <= size * 0.5f + 0.3f;
                        center = feet + flatForward * size * 0.5f;
                        break;
                    }
                    case AreaShape.Line:
                    {
                        var start = hand.Position;
                        start.y = Game.FloorY;
                        var to = position - start;
                        float forward = Vector3.Dot(to, flatForward);
                        float sideways = Mathf.Abs(Vector3.Dot(to, Vector3.Cross(Vector3.up, flatForward)));
                        inside = forward > 0f && sideways <= Mathf.Max(0.4f, Game.Feet(5f) * 0.5f + 0.25f);
                        center = start + flatForward * 2f;
                        break;
                    }
                    default:
                    {
                        var to = position - _aimPoint;
                        to.y = 0f;
                        inside = to.magnitude <= size + 0.25f;
                        break;
                    }
                }
                if (inside) result.Add(enemy.Monster);
            }
            return result;
        }

        void Cast(CombatEngine engine, Wizard wizard, GrimoireItem grimoire, SpellDef def, Hand hand)
        {
            // «Стихийный выдох»: рука должна быть у рта.
            if (def.Id == SpellId.ElementalBreath && Vector3.Distance(hand.Position, _rig.Head.position + Vector3.down * 0.08f + _rig.Head.forward * 0.08f) > 0.25f)
            {
                Fizzle(hand, false);
                return;
            }

            var targeting = new SpellTargeting { Element = grimoire.Element };
            Vector3 center = _aimPoint;
            if (def.NeedsTarget) targeting.Primary = _aimTarget != null ? _aimTarget.Monster : null;

            if (def.Kind == SpellKind.Area) targeting.Area = EnemiesInArea(def, hand, out center);
            else if (def.Kind == SpellKind.MultiAttack || def.Kind == SpellKind.AutoHit)
            {
                // Ближайшие враги в пределах дальности.
                var feet = _rig.FloorPosition;
                float range = Mathf.Max(2.5f, Game.Feet(def.RangeFeet));
                var sorted = new List<EnemyActor>();
                foreach (var enemy in Game.Enemies)
                    if (enemy != null && enemy.Targetable && Vector3.Distance(enemy.transform.position, feet) <= range) sorted.Add(enemy);
                sorted.Sort((a, b) => Vector3.Distance(a.transform.position, feet).CompareTo(Vector3.Distance(b.transform.position, feet)));
                var area = new List<Monster>();
                foreach (var enemy in sorted) area.Add(enemy.Monster);
                targeting.Area = area;
                if (def.Kind == SpellKind.MultiAttack && area.Count > 0) targeting.Primary = area[0];
            }

            // События заклинания показываются не сразу, а когда эффект долетит до цели.
            Game.Bus.BeginCapture();
            var result = engine.CastSpell(def.Id, targeting);
            var events = Game.Bus.EndCapture();

            if (!result.Ok)
            {
                Game.Bus.Publish(events);
                Fizzle(hand, result.Status == CastStatus.NoSlot);
                return;
            }

            Game.Vibrate(hand.Side, 0.5f, 0.08f);
            float delay = PlaySpellVisual(def, result, hand, grimoire.Element, center);
            if (delay <= 0f) Game.Bus.Publish(events);
            else Vfx.After(delay, () => Game.Bus.Publish(events));
        }

        /// <summary>Заклинание «шипит» и гаснет в руке.</summary>
        void Fizzle(Hand hand, bool noSlot)
        {
            Sfx.At("fizzle", hand.Position, noSlot ? 1f : 0.5f);
            Vfx.Sparks(hand.Position, new Color(0.5f, 0.5f, 0.6f, 1f), noSlot ? 10 : 4, 0.8f, 0.015f);
            Game.Vibrate(hand.Side, 0.15f, 0.1f);
        }

        public static Color ElementColor(DamageType type)
        {
            switch (type)
            {
                case DamageType.Fire: return new Color(1f, 0.45f, 0.1f, 0.9f);
                case DamageType.Cold: return new Color(0.5f, 0.85f, 1f, 0.9f);
                case DamageType.Lightning: return new Color(0.75f, 0.6f, 1f, 0.95f);
                case DamageType.Thunder: return new Color(0.9f, 0.9f, 1f, 0.7f);
                case DamageType.Acid: return new Color(0.3f, 1f, 0.4f, 0.9f);
                case DamageType.Poison: return new Color(0.5f, 0.8f, 0.2f, 0.9f);
                case DamageType.Psychic: return new Color(0.9f, 0.3f, 1f, 0.8f);
                case DamageType.Necrotic: return new Color(0.4f, 0.1f, 0.5f, 0.9f);
                case DamageType.Radiant: return new Color(1f, 0.95f, 0.6f, 0.9f);
                case DamageType.Force: return new Color(0.95f, 0.95f, 1f, 0.9f);
                default: return new Color(0.6f, 0.55f, 0.5f, 0.9f);
            }
        }

        static string ElementSound(DamageType type)
        {
            switch (type)
            {
                case DamageType.Fire: return "fire";
                case DamageType.Cold: return "frost";
                case DamageType.Lightning: return "lightning";
                case DamageType.Thunder: return "thunder";
                case DamageType.Acid:
                case DamageType.Poison: return "acid";
                case DamageType.Psychic: return "psychic";
                case DamageType.Bludgeoning: return "stone";
                default: return "force";
            }
        }

        /// <summary>Показывает заклинание в комнате. Возвращает задержку до момента, когда эффект достигает цели.</summary>
        float PlaySpellVisual(SpellDef def, SpellCastResult result, Hand hand, DamageType element, Vector3 center)
        {
            var from = hand.Position;
            var type = def.Id == SpellId.ElementalBreath ? element : def.DamageType;
            var color = ElementColor(type);
            var target = _aimTarget != null ? _aimTarget.Center : (Vector3?)null;
            var farPoint = from + hand.AimDirection * 4f;
            Sfx.At("cast", from, 0.7f);

            switch (def.Id)
            {
                case SpellId.FireBolt:
                {
                    var to = target ?? farPoint;
                    float time = Vector3.Distance(from, to) / 9f;
                    Vfx.Projectile(from, to, color, 0.09f, 9f, () => { Sfx.At("fire", to); Vfx.Burst(to, color, 0.25f); });
                    return time;
                }
                case SpellId.RayOfFrost:
                    Vfx.Beam(from, target ?? farPoint, color, 0.03f, 0.35f);
                    Sfx.At("frost", target ?? farPoint);
                    return 0.05f;
                case SpellId.WitchBolt:
                    if (result.Outcomes.Count > 0 && result.Outcomes[0].Target != null)
                    {
                        var actor = Game.ActorOf(result.Outcomes[0].Target);
                        if (actor != null) Vfx.Beam(from, actor.Center, color, 0.035f, 0.5f, true);
                    }
                    Sfx.At("lightning", from);
                    return 0.05f;
                case SpellId.MagicMissile:
                    for (int i = 0; i < result.Outcomes.Count; i++)
                    {
                        var actor = Game.ActorOf(result.Outcomes[i].Target);
                        if (actor == null) continue;
                        var to = actor.Center;
                        var start = from + Random.insideUnitSphere * 0.1f;
                        Vfx.After(i * 0.08f, () => Vfx.Projectile(start, to, color, 0.05f, 8f, () => Vfx.Burst(to, color, 0.12f, 0.2f)));
                    }
                    Sfx.At("force", from);
                    return 0.35f;
                case SpellId.BladeWard:
                case SpellId.FalseLife:
                case SpellId.TrueStrike:
                    Sfx.At("aura", from);
                    return 0f;
                case SpellId.Thunderwave:
                case SpellId.ElementalBreath:
                {
                    var origin = def.Id == SpellId.ElementalBreath ? _rig.Head.position + Vector3.down * 0.08f : _rig.Chest;
                    var direction = (center + Vector3.up * 1f - origin).normalized;
                    for (int i = 1; i <= 4; i++)
                    {
                        var p = origin + direction * AreaRadius(def) * i / 4f;
                        float r = 0.15f + 0.12f * i;
                        Vfx.After(i * 0.05f, () => Vfx.Burst(p, color, r, 0.3f));
                    }
                    Sfx.At(ElementSound(type), origin);
                    return 0.15f;
                }
                case SpellId.StoneHand:
                    if (target != null) Vfx.Sparks(target.Value - Vector3.up * 0.6f, new Color(0.5f, 0.47f, 0.44f, 1f), 12, 1.5f, 0.06f);
                    Sfx.At("stone", target ?? from);
                    return 0.1f;
                case SpellId.LightningBolt:
                {
                    var flat = Vector3.ProjectOnPlane(hand.AimDirection, Vector3.up).normalized;
                    var end = FloorPoint(from, flat + Vector3.down * 0.06f, 30f) + Vector3.up * (from.y - Game.FloorY);
                    Vfx.Beam(from, end, color, 0.07f, 0.4f, true);
                    Sfx.At("lightning", from);
                    Sfx.At("thunder", end);
                    return 0.05f;
                }
                case SpellId.BladeDance:
                    foreach (var outcome in result.Outcomes)
                    {
                        var actor = Game.ActorOf(outcome.Target);
                        if (actor != null) Vfx.Beam(from, actor.Center, color, 0.02f, 0.3f);
                    }
                    Sfx.At("force", from);
                    return 0.1f;
                default:
                {
                    // Заклинания по области: бусина летит в точку и взрывается.
                    var to = center + Vector3.up * 0.8f;
                    float radius = AreaRadius(def);
                    float time = Vector3.Distance(from, to) / 8f;
                    Vfx.Projectile(from, to, color, 0.07f, 8f, () =>
                    {
                        Vfx.Burst(to, color, radius, 0.5f);
                        Sfx.At(def.Id == SpellId.Fireball ? "explosion" : ElementSound(type), to);
                        if (def.Id == SpellId.IceStorm) Vfx.Sparks(to + Vector3.up * 1.2f, color, 24, 2f, 0.07f);
                    });
                    return time;
                }
            }
        }

        // ------------------------------------------------------------------ реакции в ход противников

        void UpdateReactions(CombatEngine engine, Wizard wizard, Hand castHand)
        {
            if (wizard.ReactionUsedThisRound) return;

            // «Контрзаклинание»: направить руку на творящего заклинание врага и сжать кулак.
            if (wizard.Knows(SpellId.Counterspell))
            {
                foreach (var hand in new[] { _rig.Left, _rig.Right })
                {
                    if (!hand.Tracked || !hand.GripDown || !hand.Empty) continue;
                    foreach (var enemy in Game.Enemies)
                    {
                        if (enemy == null || !enemy.IsCasting || enemy.CastInterrupted) continue;
                        if (Vector3.Angle(hand.AimDirection, enemy.Center - hand.Position) > 30f) continue;
                        var outcome = engine.TryCounterspell(enemy.Monster, enemy.CastingSpell);
                        if (outcome == CounterspellOutcome.Success)
                        {
                            enemy.CastInterrupted = true;
                            Vfx.Beam(hand.Position, enemy.HeadPosition, new Color(0.8f, 0.9f, 1f, 0.9f), 0.02f, 0.3f);
                        }
                        else if (outcome == CounterspellOutcome.NoSlot) Fizzle(hand, true);
                        return;
                    }
                }
            }

            // «Щит»: открытая ладонь вперёд, пальцами вверх.
            if (!wizard.Knows(SpellId.Shield) || wizard.Has(StatusKind.ShieldSpell)) return;
            bool gesture = false;
            Hand gestureHand = null;
            foreach (var hand in new[] { _rig.Left, _rig.Right })
            {
                if (!hand.Tracked || hand.GripHeld || hand.TriggerHeld || !hand.Empty) continue;
                var offset = hand.Position - _rig.Head.position;
                float ahead = Vector3.Dot(offset, Vector3.ProjectOnPlane(_rig.Head.forward, Vector3.up).normalized);
                bool fingersUp = Vector3.Dot(hand.Rotation * Vector3.down, Vector3.up) > 0.45f;
                if (ahead > 0.33f && fingersUp) { gesture = true; gestureHand = hand; }
            }
            _shieldGestureTimer = gesture ? _shieldGestureTimer + Time.deltaTime : 0f;
            if (_shieldGestureTimer < 0.15f) return;
            _shieldGestureTimer = 0f;

            var status = engine.CastShieldReaction();
            if (status == CastStatus.NoSlot) Fizzle(gestureHand, true);
        }
    }
}
