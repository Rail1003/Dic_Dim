using System;
using UnityEngine;

namespace DiceAndDimensions
{
    public enum GloveStyle { Bare, Leather, Plate, Mail }

    /// <summary>
    /// Рука игрока (GDD, разделы 2 и 4): контроллер не отображается, вместо него — модель руки,
    /// пальцы которой сгибаются по хвату и курку. Модель руки и суставы пальцев заданы в сцене.
    /// Локальные оси позы хвата: +Z — от мизинца к большому пальцу (вдоль рукояти),
    /// −Y — направление раскрытых пальцев, X — нормаль ладони.
    /// </summary>
    public sealed class Hand : MonoBehaviour
    {
        /// <summary>Наклон направления прицеливания относительно оси рукояти, в градусах.</summary>
        public const float AimPitch = 60f;
        const float PressThreshold = 0.55f;

        [field: SerializeField] public HandSide Side { get; private set; }
        public HandState State { get; private set; }
        public Item Held { get; set; }
        /// <summary>Двуручное оружие, которое эта рука поддерживает второй.</summary>
        public WeaponItem Supporting { get; set; }
        public Vector3 Velocity { get; private set; }
        public Renderer[] BracerRunes = new Renderer[3];

        bool _grip, _trigger, _gripPrev, _triggerPrev;
        Vector3 _lastPosition;
        [Serializable]
        sealed class Finger { public Transform[] Joints; }
        [SerializeField] Finger[] _fingers;
        [SerializeField] Transform[] _thumb;
        [SerializeField] Renderer palm, aura;
        Color _bareColor;
        Material _skin, _aura;
        float _auraAlpha, _auraTarget;
        Color _auraColor = Color.white;
        [SerializeField] GameObject _visual;
        [SerializeField] HandArmorVisual armorVisual;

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

        public void Initialize()
        {
            var source = palm.sharedMaterial;
            var fallbackRenderers = _visual.GetComponentsInChildren<Renderer>(true);
            if (armorVisual == null)
            {
                _skin = new Material(source);
                _bareColor = source.color;
                foreach (var renderer in fallbackRenderers)
                    if (renderer.sharedMaterial == source)
                    {
                        renderer.enabled = true;
                        renderer.sharedMaterial = _skin;
                    }
            }
            else
            {
                foreach (var renderer in fallbackRenderers)
                    if (renderer.sharedMaterial == source) renderer.enabled = false;
                armorVisual.SetStyle(GloveStyle.Bare);
            }
            _aura = aura.material;
        }

        void OnDestroy()
        {
            if (!Application.isPlaying) return;
            if (_skin != null) Destroy(_skin);
            if (_aura != null) Destroy(_aura);
        }

        Quaternion[] _fingerRest;
        Quaternion _thumbRest;

        public void SetGlove(GloveStyle style)
        {
            if (armorVisual != null)
            {
                armorVisual.SetStyle(style);
                return;
            }

            switch (style)
            {
                case GloveStyle.Mail: Mat.SetColor(_skin, new Color(0.42f, 0.44f, 0.45f)); break;
                case GloveStyle.Leather: Mat.SetColor(_skin, new Color(0.38f, 0.23f, 0.12f)); break;
                case GloveStyle.Plate: Mat.SetColor(_skin, new Color(0.62f, 0.64f, 0.68f)); break;
                default: Mat.SetColor(_skin, _bareColor); break;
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
            bool continuous = Tracked && state.Tracked;
            State = state;
            _visual.SetActive(state.Tracked);
            if (state.Tracked) transform.SetPositionAndRotation(state.Position, state.Rotation);

            var velocity = dt > 0f ? (transform.position - _lastPosition) / dt : Vector3.zero;
            Velocity = continuous ? Vector3.Lerp(Velocity, velocity, 0.5f) : Vector3.zero;
            _lastPosition = transform.position;

            _gripPrev = _grip;
            _triggerPrev = _trigger;
            _grip = state.Tracked && (state.Grip > PressThreshold || (_grip && state.Grip > PressThreshold - 0.2f));
            _trigger = state.Tracked && (state.Trigger > PressThreshold || (_trigger && state.Trigger > PressThreshold - 0.2f));

            if (armorVisual != null) armorVisual.Bend(state.Grip, state.Trigger);
            else AnimateFingers(state);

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
                for (int f = 0; f < 4; f++) _fingerRest[f] = _fingers[f].Joints[0].localRotation;
                _thumbRest = _thumb[0].localRotation;
            }

            // Хват — кулак, курок — указательный палец.
            for (int f = 0; f < 4; f++)
            {
                float curl = f == 0 ? Mathf.Max(state.Trigger, state.Grip * 0.25f) : state.Grip;
                _fingers[f].Joints[0].localRotation = _fingerRest[f] * Quaternion.Euler(-70f * curl, 0f, 0f);
                _fingers[f].Joints[1].localRotation = Quaternion.Euler(-85f * curl, 0f, 0f);
                _fingers[f].Joints[2].localRotation = Quaternion.Euler(-60f * curl, 0f, 0f);
            }
            float thumbCurl = Mathf.Max(state.Grip, state.Trigger * 0.5f);
            _thumb[0].localRotation = _thumbRest * Quaternion.Euler(-35f * thumbCurl, 0f, 0f);
            _thumb[1].localRotation = Quaternion.Euler(-50f * thumbCurl, 0f, 0f);
        }
    }

}
