using System.Collections;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Визуальная обратная связь без цифр перед глазами игрока (GDD, раздел 3): виньетка по краям
    /// поля зрения, красная вспышка со стороны удара, затемнение мира, вспышка критического попадания.
    /// </summary>
    public sealed class ScreenEffects : MonoBehaviour
    {
        public static ScreenEffects Instance { get; private set; }

        Material _vignette, _flash, _dark, _white;
        Transform _flashQuad;
        float _wounded, _woundedTarget, _flashAlpha, _darkTarget, _darkAlpha, _whiteAlpha, _healGlow;
        Coroutine _slowMotion;
        float _normalTimeScale = 1f;

        public static ScreenEffects Create(Transform head)
        {
            var go = new GameObject("DD Screen Effects");
            go.transform.SetParent(head, false);
            var effects = go.AddComponent<ScreenEffects>();
            effects.Build();
            return effects;
        }

        void Build()
        {
            Instance = this;
            _dark = MakeLayer("Darkness", SolidTexture(), 0.42f, 3990);
            _vignette = MakeLayer("Vignette", RadialTexture(false), 0.45f, 3995);
            _flash = MakeLayer("Hit Flash", RadialTexture(true), 0.44f, 3996, out _flashQuad);
            _white = MakeLayer("Crit Flash", SolidTexture(), 0.43f, 3997);
        }

        Material MakeLayer(string name, Texture2D texture, float distance, int queue) => MakeLayer(name, texture, distance, queue, out _);

        Material MakeLayer(string name, Texture2D texture, float distance, int queue, out Transform quad)
        {
            var material = Mat.Transparent(new Color(0, 0, 0, 0));
            material.mainTexture = texture;
            material.renderQueue = queue;
            float size = distance * 4.2f;
            var go = Prim.Quad(name, transform, new Vector3(0f, 0f, distance), new Vector2(size, size), material);
            quad = go.transform;
            return material;
        }

        static Texture2D SolidTexture()
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            texture.Apply();
            return texture;
        }

        /// <summary>Прозрачный центр и плотные края; для вспышки — плотная только одна сторона.</summary>
        static Texture2D RadialTexture(bool oneSide)
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float alpha = Mathf.SmoothStep(0.28f, 0.75f, Mathf.Sqrt(u * u + v * v));
                    if (oneSide) alpha *= Mathf.SmoothStep(-0.1f, 0.7f, u);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _wounded = Mathf.MoveTowards(_wounded, _woundedTarget, dt * 0.8f);
            _flashAlpha = Mathf.MoveTowards(_flashAlpha, 0f, dt * 1.6f);
            _whiteAlpha = Mathf.MoveTowards(_whiteAlpha, 0f, dt * 3f);
            _healGlow = Mathf.MoveTowards(_healGlow, 0f, dt * 0.7f);
            _darkAlpha = Mathf.MoveTowards(_darkAlpha, _darkTarget, dt * 0.7f);

            // Тяжело ранен: пульсирующая красная виньетка. Лечение: тёплое свечение, виньетка слабеет.
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f);
            var color = Color.Lerp(new Color(0.55f, 0f, 0f), new Color(1f, 0.8f, 0.35f), _healGlow);
            color.a = Mathf.Max(_wounded * pulse * 0.8f, _healGlow * 0.5f);
            Mat.SetColor(_vignette, color);

            Mat.SetColor(_flash, new Color(0.9f, 0.05f, 0.05f, _flashAlpha));
            Mat.SetColor(_dark, new Color(0f, 0f, 0f, _darkAlpha));
            Mat.SetColor(_white, new Color(1f, 1f, 1f, _whiteAlpha));
        }

        /// <summary>Пульсирующая виньетка тяжёлого ранения: 0 — выключена, 1 — в полную силу.</summary>
        public void SetWounded(float amount) => _woundedTarget = Mathf.Clamp01(amount);

        /// <summary>Красная вспышка по краю поля зрения со стороны удара.</summary>
        public void HitFlash(Vector3 worldSource, float strength)
        {
            var local = transform.InverseTransformPoint(worldSource);
            float angle = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
            if (Mathf.Abs(local.x) < 0.05f && Mathf.Abs(local.y) < 0.05f) angle = 0f;
            _flashQuad.localRotation = Quaternion.Euler(0f, 0f, angle);
            _flashAlpha = Mathf.Clamp01(strength);
        }

        public void HealGlow() => _healGlow = 1f;

        /// <summary>Затемнение мира: спасброски от смерти, третья фаза Мордрейна.</summary>
        public void SetDarkness(float amount) => _darkTarget = Mathf.Clamp01(amount);

        /// <summary>Критическое попадание: вспышка и короткое замедление времени (отключаются режимом комфорта).</summary>
        public void CriticalMoment()
        {
            if (GameSettings.Comfort) return;
            _whiteAlpha = 0.45f;
            // Запоминаем обычную скорость времени, чтобы вернуть именно её (тесты ускоряют игру).
            if (_slowMotion != null) StopCoroutine(_slowMotion);
            else _normalTimeScale = Time.timeScale;
            _slowMotion = StartCoroutine(SlowMotion());
        }

        IEnumerator SlowMotion()
        {
            Time.timeScale = _normalTimeScale * 0.3f;
            yield return new WaitForSecondsRealtime(0.22f);
            Time.timeScale = _normalTimeScale;
            _slowMotion = null;
        }

        void OnDestroy()
        {
            if (_slowMotion != null) Time.timeScale = _normalTimeScale;
            if (Instance == this) Instance = null;
        }
    }

    /// <summary>Простые эффекты в мире: вспышки, искры, снаряды, лучи.</summary>
    public sealed class Vfx : MonoBehaviour
    {
        static Vfx _instance;

        static Vfx Instance
        {
            get
            {
                if (_instance == null) _instance = new GameObject("DD Vfx").AddComponent<Vfx>();
                return _instance;
            }
        }

        /// <summary>Сфера, которая раздувается и гаснет.</summary>
        public static void Burst(Vector3 position, Color color, float radius, float seconds = 0.35f)
        {
            Instance.StartCoroutine(Instance.BurstRoutine(position, color, radius, seconds));
        }

        IEnumerator BurstRoutine(Vector3 position, Color color, float radius, float seconds)
        {
            var material = Mat.Additive(color);
            var go = Prim.Sphere("Burst", transform, position, 0.05f, material);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float n = t / seconds;
                go.transform.localScale = Vector3.one * Mathf.Lerp(0.05f, radius * 2f, Mathf.Sqrt(n));
                var c = color;
                c.a = color.a * (1f - n);
                Mat.SetColor(material, c);
                yield return null;
            }
            Destroy(go);
            Destroy(material);
        }

        /// <summary>Разлетающиеся искры или осколки.</summary>
        public static void Sparks(Vector3 position, Color color, int count = 8, float speed = 2f, float size = 0.025f)
        {
            Instance.StartCoroutine(Instance.SparksRoutine(position, color, count, speed, size));
        }

        IEnumerator SparksRoutine(Vector3 position, Color color, int count, float speed, float size)
        {
            var material = Mat.Additive(color);
            var parts = new Transform[count];
            var velocities = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                parts[i] = Prim.Box("Spark", transform, position, Vector3.one * size, material).transform;
                velocities[i] = Random.onUnitSphere * speed * Random.Range(0.4f, 1f) + Vector3.up * speed * 0.3f;
            }
            const float life = 0.5f;
            for (float t = 0f; t < life; t += Time.deltaTime)
            {
                for (int i = 0; i < count; i++)
                {
                    velocities[i] += Vector3.down * 6f * Time.deltaTime;
                    parts[i].position += velocities[i] * Time.deltaTime;
                    parts[i].localScale = Vector3.one * size * (1f - t / life);
                }
                yield return null;
            }
            foreach (var part in parts) Destroy(part.gameObject);
            Destroy(material);
        }

        /// <summary>Луч между двумя точками, который быстро гаснет.</summary>
        public static void Beam(Vector3 from, Vector3 to, Color color, float width = 0.03f, float seconds = 0.3f, bool jagged = false)
        {
            Instance.StartCoroutine(Instance.BeamRoutine(from, to, color, width, seconds, jagged));
        }

        IEnumerator BeamRoutine(Vector3 from, Vector3 to, Color color, float width, float seconds, bool jagged)
        {
            var line = Prim.Line("Beam", transform, width, color);
            int points = jagged ? 9 : 2;
            line.positionCount = points;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                for (int i = 0; i < points; i++)
                {
                    var p = Vector3.Lerp(from, to, i / (float)(points - 1));
                    if (jagged && i > 0 && i < points - 1) p += Random.insideUnitSphere * 0.08f;
                    line.SetPosition(i, p);
                }
                var c = color;
                c.a = color.a * (1f - t / seconds);
                line.startColor = line.endColor = c;
                yield return null;
            }
            Destroy(line.gameObject);
        }

        /// <summary>Светящийся снаряд летит из точки в точку; по прилёте вызывается onArrive.</summary>
        public static void Projectile(Vector3 from, Vector3 to, Color color, float size, float speed, System.Action onArrive)
        {
            Instance.StartCoroutine(Instance.ProjectileRoutine(from, to, color, size, speed, onArrive));
        }

        IEnumerator ProjectileRoutine(Vector3 from, Vector3 to, Color color, float size, float speed, System.Action onArrive)
        {
            var material = Mat.Additive(color);
            var go = Prim.Sphere("Projectile", transform, from, size, material);
            float duration = Mathf.Max(0.05f, Vector3.Distance(from, to) / speed);
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                go.transform.position = Vector3.Lerp(from, to, t / duration);
                yield return null;
            }
            Destroy(go);
            Destroy(material);
            onArrive?.Invoke();
        }

        /// <summary>Отложенный вызов.</summary>
        public static void After(float seconds, System.Action action)
        {
            Instance.StartCoroutine(Instance.AfterRoutine(seconds, action));
        }

        IEnumerator AfterRoutine(float seconds, System.Action action)
        {
            yield return new WaitForSeconds(seconds);
            action?.Invoke();
        }
    }
}
