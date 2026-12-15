using System.Collections;
using System.Collections.Generic;
using DiceAndDimensions.Rules;
using UnityEngine;
using UnityEngine.AI;

namespace DiceAndDimensions
{
    /// <summary>
    /// Противник в комнате. Числа живут в <see cref="Rules.Monster"/>; здесь — только то, что игрок
    /// видит: появление, движение, замах, раны, гибель (GDD, разделы 3, 5 и 6).
    /// Внешность задаётся в GameAssets.EnemyModels; для неполных анимаций модель дополнительно двигает кости.
    /// </summary>
    public sealed class EnemyActor : MonoBehaviour
    {
        public Monster Monster { get; private set; }
        public MonsterDef Def => Monster.Def;
        GameObject _shadow, _portal;
        public float Height { get; private set; }
        public bool Emerged { get; private set; }
        public bool IsCasting { get; private set; }
        public MonsterSpellDef CastingSpell { get; private set; }
        public bool CastInterrupted { get; set; }
        public SpawnPoint SpawnedAt { get; private set; }

        /// <summary>Можно ли бить и выбирать целью.</summary>
        public bool Targetable => Monster != null && Monster.IsAlive && Emerged && !_dying;
        public Vector3 Center => transform.position + Vector3.up * Height * 0.55f;
        public Vector3 HeadPosition => transform.position + Vector3.up * Height * 0.9f;
        /// <summary>Дистанция, с которой достаёт рукопашная атака.</summary>
        public float Reach => 0.75f + Height * 0.25f;

        Transform _model, _armRight, _armLeft, _legLeft, _legRight, _torso;
        Animator _animator;
        EnemyVisualRig _visualRig;
        bool _hasWalkClip, _rising;
        readonly List<Renderer> _modelRenderers = new List<Renderer>();
        MaterialPropertyBlock _tintBlock;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        GameAssets.EnemyModel _asset;
        readonly List<Material> _bodyMaterials = new List<Material>();
        readonly List<Color> _bodyColors = new List<Color>();
        Material _eyes;
        Color _eyeColor;
        GameObject _stoneGrip, _mark;
        float _windup, _strike, _flinch, _walk, _castPose, _sway, _dodge;
        bool _moving, _dying, _wounded, _nearDeath;
        float _eyeGlow = 1f;

        // ------------------------------------------------------------------ создание

        public static EnemyActor Create(Monster monster)
        {
            var go = new GameObject(monster.Name);
            var actor = go.AddComponent<EnemyActor>();
            actor.Monster = monster;
            actor.Build();
            Game.Enemies.Add(actor);
            return actor;
        }

        void Build()
        {
            float bulk;
            Color body, limbs;
            bool robe = false;
            switch (Def.Id)
            {
                case MonsterId.Skeleton: Height = 1.8f; bulk = 0.7f; body = new Color(0.86f, 0.84f, 0.74f); limbs = body; _eyeColor = new Color(0.4f, 0.9f, 1f); break;
                case MonsterId.Zombie: Height = 1.8f; bulk = 1.1f; body = new Color(0.36f, 0.45f, 0.3f); limbs = new Color(0.42f, 0.5f, 0.36f); _eyeColor = new Color(0.8f, 1f, 0.3f); break;
                case MonsterId.Ghoul: Height = 1.72f; bulk = 0.85f; body = new Color(0.62f, 0.62f, 0.58f); limbs = new Color(0.5f, 0.5f, 0.48f); _eyeColor = new Color(1f, 0.3f, 0.2f); break;
                case MonsterId.Cultist: Height = 1.8f; bulk = 0.9f; body = new Color(0.16f, 0.1f, 0.2f); limbs = new Color(0.7f, 0.55f, 0.45f); _eyeColor = new Color(1f, 0.8f, 0.5f); robe = true; break;
                case MonsterId.Wight: Height = 1.9f; bulk = 1.05f; body = new Color(0.15f, 0.17f, 0.2f); limbs = new Color(0.3f, 0.33f, 0.38f); _eyeColor = new Color(0.5f, 0.7f, 1f); break;
                case MonsterId.CultFanatic: Height = 1.85f; bulk = 0.95f; body = new Color(0.45f, 0.06f, 0.08f); limbs = new Color(0.7f, 0.55f, 0.45f); _eyeColor = new Color(1f, 0.5f, 0.1f); robe = true; break;
                case MonsterId.OgreZombie: Height = 2.35f; bulk = 1.5f; body = new Color(0.3f, 0.4f, 0.28f); limbs = new Color(0.36f, 0.45f, 0.32f); _eyeColor = new Color(0.8f, 1f, 0.3f); break;
                default: Height = 2.1f; bulk = 1f; body = new Color(0.1f, 0.05f, 0.14f); limbs = new Color(0.8f, 0.8f, 0.7f); _eyeColor = new Color(0.6f, 0.2f, 1f); robe = true; break;
            }

            _model = Prim.Empty("Model", transform).transform;

            _asset = GameAssets.Instance != null ? GameAssets.Instance.FindModel(Def.Id) : null;
            if (_asset != null) Height = _asset.Height;
            if (Game.Room != null && Game.Room.CeilingY > Game.Room.FloorY + 1f)
                Height = Mathf.Min(Height, Game.Room.CeilingY - Game.Room.FloorY - 0.3f);
            if (_asset != null) BuildFromAsset();
            else BuildProcedural(bulk, body, limbs, robe);

            float width = _asset != null ? _asset.BodyWidth : 1f;
            _model.localScale = new Vector3(width, 1f, width);
            var collider = gameObject.AddComponent<CapsuleCollider>();
            collider.isTrigger = true;
            collider.height = Height;
            collider.radius = (0.2f + 0.08f * bulk) * width;
            collider.center = new Vector3(0f, Height * 0.5f, 0f);

            // Тень-пятно под ногами помогает «поставить» врага на настоящий пол.
            _shadow = Prim.Cylinder("Shadow", transform, Vector3.up * 0.006f, (0.56f * bulk + 0.22f) * width,
                0.002f, Mat.Transparent(new Color(0f, 0f, 0f, 0.32f)));

            _stoneGrip = Prim.Box("Stone Hand", transform, new Vector3(0f, Height * 0.3f, 0f), new Vector3(0.7f * bulk, Height * 0.55f, 0.7f * bulk),
                Mat.Opaque(new Color(0.45f, 0.42f, 0.4f)));
            _stoneGrip.SetActive(false);

            var ring = Prim.Ring("True Strike", transform, 0.18f, 0.015f, new Color(1f, 0.9f, 0.3f, 0.9f));
            ring.transform.localPosition = new Vector3(0f, Height + 0.15f, 0f);
            _mark = ring.gameObject;
            _mark.SetActive(false);

            _model.gameObject.SetActive(false);
        }

        void BuildFromAsset()
        {
            var instance = Instantiate(_asset.Prefab, _model);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;

            _visualRig = instance.GetComponent<EnemyVisualRig>();
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (_visualRig != null)
            {
                if (_visualRig.AuthoringHeight > 0.01f)
                    instance.transform.localScale *= Height / _visualRig.AuthoringHeight;
                _modelRenderers.AddRange(renderers);
                _tintBlock = new MaterialPropertyBlock();
            }
            else if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                if (bounds.size.y > 0.01f) instance.transform.localScale *= Height / bounds.size.y;
            }

            _animator = _visualRig != null ? _visualRig.Animator : instance.GetComponentInChildren<Animator>();
            if (_animator == null && _asset.Controller != null) _animator = instance.AddComponent<Animator>();
            if (_animator != null)
            {
                if (_asset.Controller != null) _animator.runtimeAnimatorController = _asset.Controller;
                _animator.applyRootMotion = false;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _hasWalkClip = HasState(_asset.WalkState);
            }
            foreach (var behaviour in instance.GetComponentsInChildren<MonoBehaviour>())
                if (behaviour != _visualRig) behaviour.enabled = false;
        }

        void BuildProcedural(float bulk, Color bodyColor, Color limbColor, bool robe)
        {
            var body = Track(Mat.Opaque(bodyColor), bodyColor);
            var limb = Track(Mat.Opaque(limbColor), limbColor);
            _eyes = Mat.Emissive(Color.black, _eyeColor * 2f);
            float h = Height;
            float w = 0.34f * bulk;

            _torso = Prim.Empty("Torso", _model).transform;
            _torso.localPosition = new Vector3(0f, h * 0.5f, 0f);
            Prim.Box("Chest", _torso, new Vector3(0f, h * 0.17f, 0f), new Vector3(w, h * 0.3f, w * 0.55f), body);
            var head = Prim.Sphere("Head", _torso, new Vector3(0f, h * 0.4f, 0f), h * 0.14f, limb);
            Prim.Sphere("Eye L", head.transform, new Vector3(-0.2f, 0.08f, 0.42f), 0.18f, _eyes);
            Prim.Sphere("Eye R", head.transform, new Vector3(0.2f, 0.08f, 0.42f), 0.18f, _eyes);

            if (robe)
            {
                Prim.Cylinder("Robe", _model, new Vector3(0f, h * 0.27f, 0f), w * 1.25f, h * 0.54f, body);
                Prim.Sphere("Hood", _torso, new Vector3(0f, h * 0.41f, -0.02f), h * 0.17f, body);
            }
            else
            {
                _legLeft = Limb("Leg L", _model, new Vector3(-w * 0.28f, h * 0.5f, 0f), h * 0.5f, w * 0.3f, limb);
                _legRight = Limb("Leg R", _model, new Vector3(w * 0.28f, h * 0.5f, 0f), h * 0.5f, w * 0.3f, limb);
            }

            _armLeft = Limb("Arm L", _torso, new Vector3(-w * 0.65f, h * 0.3f, 0f), h * 0.36f, w * 0.24f, limb);
            _armRight = Limb("Arm R", _torso, new Vector3(w * 0.65f, h * 0.3f, 0f), h * 0.36f, w * 0.24f, limb);

            // Оружие в правой руке.
            var steel = Mat.Opaque(new Color(0.6f, 0.62f, 0.66f));
            switch (Def.Id)
            {
                case MonsterId.Skeleton:
                case MonsterId.Wight:
                case MonsterId.Cultist:
                case MonsterId.CultFanatic:
                    Prim.Box("Weapon", _armRight, new Vector3(0f, -h * 0.36f, h * 0.16f), new Vector3(0.03f, 0.012f, h * 0.36f), steel);
                    break;
                case MonsterId.OgreZombie:
                    Prim.Box("Club", _armRight, new Vector3(0f, -h * 0.36f, h * 0.2f), new Vector3(0.1f, 0.1f, h * 0.42f), Mat.Opaque(new Color(0.3f, 0.2f, 0.1f)));
                    break;
                case MonsterId.Mordrein:
                    var crown = Prim.Cylinder("Crown", _torso, new Vector3(0f, h * 0.49f, 0f), h * 0.12f, h * 0.035f, Mat.Emissive(new Color(0.8f, 0.65f, 0.15f), new Color(0.5f, 0.35f, 0f)));
                    crown.name = "Crown";
                    break;
            }
        }

        Material Track(Material material, Color color)
        {
            _bodyMaterials.Add(material);
            _bodyColors.Add(color);
            return material;
        }

        static Transform Limb(string name, Transform parent, Vector3 pivot, float length, float thickness, Material material)
        {
            var joint = Prim.Empty(name, parent).transform;
            joint.localPosition = pivot;
            Prim.Box("Mesh", joint, new Vector3(0f, -length * 0.5f, 0f), new Vector3(thickness, length, thickness), material);
            return joint;
        }

        void OnDestroy()
        {
            if (_portal != null) Destroy(_portal);
            Game.Enemies.Remove(this);
        }

        // ------------------------------------------------------------------ появление

        /// <summary>Появление из точки комнаты: дверь заполняется тьмой, в углу сгущается тень, пол трескается…</summary>
        public IEnumerator Emerge(SpawnPoint point)
        {
            SpawnedAt = point;
            var from = point.Origin;
            from.y = Game.FloorY;
            var facing = point.Facing;
            var look = Quaternion.LookRotation(facing, Vector3.up);

            // Звук заранее подсказывает направление.
            Sfx.At(point.Kind == SpawnKind.Furniture ? "scrape" : point.Kind == SpawnKind.Floor ? "stone" : "steps", point.Origin, 1f);

            switch (point.Kind)
            {
                case SpawnKind.Door:
                    _portal = Prim.Quad("Darkness", null, point.Origin, new Vector2(point.Width, point.Height), Mat.Transparent(new Color(0f, 0f, 0f, 0.92f)));
                    _portal.transform.rotation = Quaternion.LookRotation(-facing);
                    break;
                case SpawnKind.Window:
                    _portal = Prim.Quad("Frost", null, point.Origin, new Vector2(point.Width, point.Height), Mat.Transparent(new Color(0.75f, 0.9f, 1f, 0.7f)));
                    _portal.transform.rotation = Quaternion.LookRotation(-facing);
                    break;
                case SpawnKind.Corner:
                    _portal = Prim.Sphere("Shadow", null, from + Vector3.up * 0.5f, 1.1f, Mat.Transparent(new Color(0f, 0f, 0f, 0.85f)));
                    break;
                case SpawnKind.Furniture:
                    _portal = Prim.Sphere("Dust", null, point.Stand + Vector3.up * 0.3f, 0.6f, Mat.Transparent(new Color(0.2f, 0.18f, 0.15f, 0.6f)));
                    from = point.Stand - facing * 0.3f;
                    break;
                case SpawnKind.Floor:
                    _portal = Prim.Cylinder("Crack", null, point.Stand + Vector3.up * 0.009f, 1.1f, 0.002f, Mat.Transparent(new Color(0f, 0f, 0f, 0.8f)));
                    from = point.Stand;
                    break;
                default:
                    _portal = Prim.Quad("Rift", null, point.Origin, new Vector2(0.9f, 1.9f), Mat.Additive(new Color(0.6f, 0.2f, 1f, 0.8f)));
                    _portal.transform.rotation = Quaternion.LookRotation(-facing);
                    break;
            }

            yield return new WaitForSeconds(0.7f);

            transform.SetPositionAndRotation(from, look);
            _model.gameObject.SetActive(true);
            _hasWalkClip = PlayState(_asset?.WalkState);

            bool rising = point.Kind == SpawnKind.Floor || point.Kind == SpawnKind.Corner || point.Kind == SpawnKind.Furniture;
            const float duration = 1.1f;
            _moving = true;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float n = Mathf.SmoothStep(0f, 1f, t / duration);
                var position = Vector3.Lerp(from, point.Stand, n);
                if (rising) _model.localPosition = new Vector3(0f, -Height * (1f - n), 0f);
                transform.position = position;
                yield return null;
            }
            _moving = false;
            _model.localPosition = Vector3.zero;
            transform.position = point.Stand;
            Destroy(_portal);
            Emerged = true;
            PlayState(_asset != null ? _asset.IdleState : null);

            if (Def.Role == MonsterRole.Boss) Sfx.At("boss", HeadPosition, 1f);
        }

        // ------------------------------------------------------------------ движение

        /// <summary>Идёт к точке по навигационной сетке комнаты, не дальше запаса хода.</summary>
        public IEnumerator MoveTo(Vector3 destination, float budget, float speed)
        {
            if (_dying) yield break;
            destination.y = Game.FloorY;
            var corners = RoomNavigation.Path(transform.position, destination);
            _moving = true;
            _hasWalkClip = PlayState(_asset?.WalkState);
            if (_wounded) speed *= 0.7f;

            for (int i = 1; i < corners.Length && budget > 0.01f && !_dying; i++)
            {
                var target = corners[i];
                target.y = Game.FloorY;
                while (!_dying)
                {
                    var offset = target - transform.position;
                    offset.y = 0f;
                    float distance = offset.magnitude;
                    if (distance < 0.03f || budget <= 0f) break;
                    float step = Mathf.Min(distance, speed * Time.deltaTime, budget);
                    transform.position += offset / distance * step;
                    budget -= step;
                    Face(target, 8f);
                    yield return null;
                }
            }

            _moving = false;
            PlayState(_asset != null ? _asset.IdleState : null);
        }

        public void Face(Vector3 point, float speed = 100f)
        {
            var direction = point - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            var target = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, Mathf.Clamp01(speed * Time.deltaTime));
        }

        public void Teleport(Vector3 position)
        {
            Vfx.Burst(Center, new Color(0.6f, 0.2f, 1f, 0.8f), 0.7f);
            position.y = Game.FloorY;
            transform.position = position;
            Vfx.Burst(Center, new Color(0.6f, 0.2f, 1f, 0.8f), 0.7f);
            Sfx.At("cast", Center, 0.8f, 0.6f);
        }

        // ------------------------------------------------------------------ атака и заклинания

        /// <summary>Заметный замах: игрок видит угрозу заранее и может подставить щит.</summary>
        public IEnumerator WindUp(float seconds)
        {
            Sfx.At("windup", Center, 0.7f);
            PlayState(_asset != null ? _asset.AttackState : null);
            for (float t = 0f; t < seconds && !_dying; t += Time.deltaTime)
            {
                _windup = t / seconds;
                Face(Game.Rig.FloorPosition, 6f);
                yield return null;
            }
            _windup = 0f;
            _strike = 1f;
            if (!_dying && HasState(_asset?.AttackState))
                StartCoroutine(ReturnToIdleAfterAttack(seconds));
        }

        /// <summary>Сотворение заклинания: в это время его можно прервать «Контрзаклинанием».</summary>
        public IEnumerator CastWindUp(MonsterSpellDef spell, float seconds)
        {
            IsCasting = true;
            CastingSpell = spell;
            CastInterrupted = false;
            Sfx.At("cast", HeadPosition, 0.9f, 0.7f);
            var color = _eyeColor;
            color.a = 0.8f;
            var orbMaterial = Mat.Additive(color);
            var orb = Prim.Sphere("Spell Orb", transform, new Vector3(0f, Height * 0.95f, 0.25f), 0.05f, orbMaterial);

            for (float t = 0f; t < seconds && !_dying && !CastInterrupted; t += Time.deltaTime)
            {
                _castPose = Mathf.Min(1f, t * 4f);
                orb.transform.localScale = Vector3.one * Mathf.Lerp(0.05f, 0.24f, t / seconds);
                Face(Game.Rig.FloorPosition, 6f);
                yield return null;
            }

            if (CastInterrupted)
            {
                // Заклинание рассыпается искрами.
                Vfx.Sparks(orb.transform.position, color, 14, 2.5f);
                Sfx.At("fizzle", orb.transform.position);
                _flinch = 1f;
            }

            Destroy(orb);
            Destroy(orbMaterial);
            _castPose = 0f;
            IsCasting = false;
            CastingSpell = null;
        }

        public Color SpellColor => _eyeColor;

        // ------------------------------------------------------------------ реакции на события

        bool HasState(string state)
        {
            return _animator != null && _animator.runtimeAnimatorController != null && !string.IsNullOrEmpty(state) &&
                   (_animator.HasState(0, Animator.StringToHash(state)) ||
                    _animator.HasState(0, Animator.StringToHash(_animator.GetLayerName(0) + "." + state)));
        }

        bool PlayState(string state)
        {
            if (!HasState(state) || !_animator.isActiveAndEnabled) return false;
            _animator.CrossFade(state, 0.15f);
            return true;
        }

        IEnumerator ReturnToIdleAfterAttack(float seconds)
        {
            yield return new WaitForSeconds(Mathf.Min(0.35f, seconds));
            if (!_dying && !_moving && !IsCasting && _windup <= 0f) PlayState(_asset?.IdleState);
        }

        /// <summary>Враг вздрагивает и отшатывается.</summary>
        public void Flinch(float strength = 1f)
        {
            _flinch = Mathf.Max(_flinch, strength);
        }

        /// <summary>Враг парирует удар или частично уворачивается от заклинания.</summary>
        public void Parry()
        {
            _dodge = 1f;
        }

        public void SetWounded()
        {
            _wounded = true;
            Darken(0.75f);
            // Броня трескается, у нежити осыпаются кости.
            Vfx.Sparks(Center, Def.Undead ? new Color(0.9f, 0.88f, 0.8f, 1f) : new Color(0.5f, 0.05f, 0.05f, 1f), 7, 1.4f, 0.04f);
        }

        public void SetNearDeath()
        {
            _wounded = true;
            _nearDeath = true;
            Darken(0.5f);
            _eyeGlow = 0.2f;
            Vfx.Sparks(Center, Def.Undead ? new Color(0.9f, 0.88f, 0.8f, 1f) : new Color(0.5f, 0.05f, 0.05f, 1f), 10, 1.6f, 0.045f);
            if (Def.Role == MonsterRole.Boss)
            {
                var crown = _torso != null ? _torso.Find("Crown") : null;
                if (crown != null) crown.localRotation = Quaternion.Euler(18f, 0f, 25f);
            }
            else if (Emerged && !_moving)
            {
                // Пошатывается и пытается отступить.
                var away = transform.position - Game.Rig.FloorPosition;
                away.y = 0f;
                var retreat = transform.position + away.normalized * 0.35f;
                if (Game.Room == null || Game.Room.Contains(retreat, 0.2f)) transform.position = retreat;
            }
        }

        /// <summary>Зомби упал, но поднялся («Стойкость нежити»).</summary>
        public void RiseAgain()
        {
            StartCoroutine(RiseRoutine());
        }

        IEnumerator RiseRoutine()
        {
            _rising = true;
            for (float t = 0f; t < 0.9f && !_dying; t += Time.deltaTime)
            {
                float n = t / 0.9f;
                _model.localRotation = Quaternion.Euler(-80f * Mathf.Sin(n * Mathf.PI), 0f, 0f);
                yield return null;
            }
            if (!_dying) _model.localRotation = Quaternion.identity;
            _rising = false;
        }

        void Darken(float factor)
        {
            for (int i = 0; i < _bodyMaterials.Count; i++)
            {
                var color = _bodyColors[i] * factor;
                color.a = 1f;
                Mat.SetColor(_bodyMaterials[i], color);
            }
            TintImported(factor, null);
        }

        void TintImported(float factor, Color? tint)
        {
            foreach (var renderer in _modelRenderers)
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (material == null) continue;
                    bool hasBaseColor = material.HasProperty(BaseColorId);
                    bool hasColor = material.HasProperty(ColorId);
                    if (!hasBaseColor && !hasColor) continue;
                    int colorId = hasBaseColor ? BaseColorId : ColorId;
                    var original = material.GetColor(colorId);
                    var color = tint.HasValue ? Color.Lerp(original, tint.Value, 0.6f) : original * factor;
                    color.a = original.a;
                    _tintBlock.Clear();
                    renderer.GetPropertyBlock(_tintBlock, i);
                    _tintBlock.SetColor(colorId, color);
                    renderer.SetPropertyBlock(_tintBlock, i);
                }
            }
        }

        public void SetRestrained(bool restrained) => _stoneGrip.SetActive(restrained);
        public void SetMarked(bool marked) => _mark.SetActive(marked);

        public void Tint(Color color, float seconds)
        {
            StartCoroutine(TintRoutine(color, seconds));
        }

        IEnumerator TintRoutine(Color tint, float seconds)
        {
            for (int i = 0; i < _bodyMaterials.Count; i++) Mat.SetColor(_bodyMaterials[i], Color.Lerp(_bodyColors[i], tint, 0.6f));
            TintImported(1f, tint);
            yield return new WaitForSeconds(seconds);
            if (!_dying) Darken(_nearDeath ? 0.5f : _wounded ? 0.75f : 1f);
        }

        /// <summary>Враг рассыпается и растворяется в тени, из которой вышел.</summary>
        public void Die()
        {
            if (_dying) return;
            _dying = true;
            IsCasting = false;
            _stoneGrip.SetActive(false);
            _mark.SetActive(false);
            Sfx.At("death", Center);
            bool deathClip = PlayState(_asset?.DeathState);
            StartCoroutine(DieRoutine(deathClip));
        }

        IEnumerator DieRoutine(bool deathClip)
        {
            Vfx.Sparks(Center, new Color(0.3f, 0.3f, 0.3f, 1f), 14, 1.8f, 0.05f);
            var shadowScale = _shadow.transform.localScale;
            float duration = _asset != null ? 2.2f : 1.1f;
            var rotation = _model.localRotation;
            if (_visualRig != null && !deathClip && _animator != null) _animator.enabled = false;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float n = t / duration;
                _shadow.transform.localScale = shadowScale * (1f - Mathf.SmoothStep(0f, 1f, n));
                if (_asset == null) _model.localScale = new Vector3(1f + n * 0.2f, 1f - n * 0.95f, 1f + n * 0.2f);
                else
                {
                    if (_visualRig != null && !deathClip)
                        _model.localRotation = rotation * Quaternion.Euler(0f, 0f, Mathf.SmoothStep(0f, 80f, n * 2f));
                    if (n > 0.6f) _model.localPosition = Vector3.down * Height * (n - 0.6f) * 2f;
                }
                yield return null;
            }
            _shadow.SetActive(false);
            Destroy(gameObject);
        }

        // ------------------------------------------------------------------ анимация из кода

        void Update()
        {
            if (_dying || Monster == null) return;
            if (_visualRig != null) _visualRig.ClearPose();
            float dt = Time.deltaTime;
            _flinch = Mathf.MoveTowards(_flinch, 0f, dt * 3.5f);
            _strike = Mathf.MoveTowards(_strike, 0f, dt * 4f);
            _dodge = Mathf.MoveTowards(_dodge, 0f, dt * 3f);
            if (_moving) _walk += dt * 7f;
            _sway += dt;

            if (_eyes != null) Mat.SetEmission(_eyes, _eyeColor * (2f * _eyeGlow));
            if ((!Emerged && !_moving) || _rising || (_asset != null && _visualRig == null)) return;

            // Корпус: покачивание, отшатывание от удара, шаткость при смерти.
            float limp = _wounded && _moving ? Mathf.Abs(Mathf.Sin(_walk * 0.5f)) * 0.06f : 0f;
            float bob = _moving ? Mathf.Abs(Mathf.Sin(_walk)) * 0.03f : Mathf.Sin(_sway * 1.5f) * 0.008f;
            float stagger = _nearDeath ? Mathf.Sin(_sway * 2.3f) * 9f : 0f;
            if (!_moving || Emerged)
                _model.localPosition = new Vector3(_dodge * 0.12f, (_hasWalkClip && _moving ? 0f : bob) - limp,
                    -_flinch * 0.14f + _strike * 0.13f - _windup * 0.05f);
            _model.localRotation = Quaternion.Euler(-_flinch * 14f + (_wounded ? 7f : 0f) - _windup * 10f + _strike * 15f,
                0f, stagger + (_wounded ? 6f : 0f) + _dodge * 12f);
            if (_visualRig != null) return;

            if (_legLeft != null)
            {
                float swing = _moving ? Mathf.Sin(_walk) * 26f : 0f;
                _legLeft.localRotation = Quaternion.Euler(swing, 0f, 0f);
                _legRight.localRotation = Quaternion.Euler(-swing * (_wounded ? 0.4f : 1f), 0f, 0f);
            }

            // Правая рука: замах назад-вверх и резкий удар вниз.
            float arm = _moving ? Mathf.Sin(_walk) * 18f : 0f;
            float raised = -155f * _windup + 45f * _strike - 120f * _castPose - 70f * _dodge;
            _armRight.localRotation = Quaternion.Euler(raised - arm, 0f, 0f);
            _armLeft.localRotation = Quaternion.Euler(arm - 120f * _castPose + (_wounded && !_moving ? 35f : 0f), 0f, _wounded ? -18f : 0f);
        }

        void LateUpdate()
        {
            if (_visualRig == null || _dying || (!Emerged && !_moving)) return;
            bool animated = _animator != null && _animator.isActiveAndEnabled &&
                            _animator.runtimeAnimatorController != null;
            float step = _moving && !_hasWalkClip ? Mathf.Sin(_walk) : 0f;
            _visualRig.SetPose(animated, step, _windup, _strike, _castPose, _dodge);
        }
    }

    /// <summary>
    /// Навигационная сетка по полу комнаты с учётом мебели (GDD, раздел 5):
    /// враги обходят настоящий диван, а не проходят сквозь него.
    /// </summary>
    public static class RoomNavigation
    {
        static NavMeshDataInstance _instance;
        static readonly NavMeshPath Scratch = new NavMeshPath();

        public static bool Built { get; private set; }

        public static void Build(RoomModel room)
        {
            Clear();
            if (room == null || room.Outline.Count < 3) return;

            var bounds = new Bounds(room.Outline[0], Vector3.zero);
            foreach (var point in room.Outline) bounds.Encapsulate(point);
            var center = bounds.center;
            center.y = room.FloorY;

            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 0,
                    size = new Vector3(bounds.size.x, 0.05f, bounds.size.z),
                    transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one)
                }
            };

            // Мебель — непроходимые объёмы.
            foreach (var item in room.Furniture)
            {
                var itemCenter = item.Center;
                itemCenter.y = room.FloorY + 0.5f;
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 1,
                    size = new Vector3(item.Size.x, 1.2f, item.Size.z),
                    transform = Matrix4x4.TRS(itemCenter, item.Rotation, Vector3.one)
                });
            }

            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.22f;
            settings.agentHeight = 1.6f;
            settings.agentClimb = 0.05f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.05f;

            var buildBounds = new Bounds(Vector3.zero, new Vector3(bounds.size.x + 1f, 3f, bounds.size.z + 1f));
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, buildBounds, center, Quaternion.identity);
            if (data == null) return;
            _instance = NavMesh.AddNavMeshData(data);
            Built = _instance.valid;
        }

        public static void Clear()
        {
            if (_instance.valid) _instance.Remove();
            Built = false;
        }

        /// <summary>Путь по сетке; если сетки нет или путь не найден — прямая.</summary>
        public static Vector3[] Path(Vector3 from, Vector3 to)
        {
            if (Built && NavMesh.SamplePosition(from, out var start, 0.6f, NavMesh.AllAreas) &&
                NavMesh.SamplePosition(to, out var end, 0.8f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, Scratch) && Scratch.corners.Length >= 2)
            {
                return Scratch.corners;
            }
            return new[] { from, to };
        }

        /// <summary>Ближайшая проходимая точка.</summary>
        public static Vector3 Snap(Vector3 position)
        {
            if (Built && NavMesh.SamplePosition(position, out var hit, 1f, NavMesh.AllAreas)) return hit.position;
            return position;
        }
    }
}
