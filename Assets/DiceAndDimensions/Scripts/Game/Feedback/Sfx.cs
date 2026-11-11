using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Звук (GDD, раздел 2): пространственный и без ассетов — все клипы синтезируются при запуске.
    /// Это заглушки: любой звук можно заменить настоящим клипом через GameAssets.Sounds по ключу.
    /// </summary>
    public sealed class Sfx : MonoBehaviour
    {
        const int Rate = 44100;

        public static Sfx Instance { get; private set; }

        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        readonly List<AudioSource> _pool = new List<AudioSource>();
        AudioSource _ui, _heartbeat, _music;
        AudioLowPassFilter _lowPass;
        float _heartbeatTarget, _muffleTarget;
        System.Random _noise = new System.Random(17);

        public static Sfx Create(Transform head)
        {
            var go = new GameObject("DD Sfx");
            var sfx = go.AddComponent<Sfx>();
            sfx.Build(head);
            return sfx;
        }

        void Build(Transform head)
        {
            Instance = this;
            Synthesize();

            var assets = GameAssets.Instance;
            if (assets != null)
                foreach (var sound in assets.Sounds)
                    if (sound != null && sound.Clip != null && !string.IsNullOrEmpty(sound.Key)) _clips[sound.Key] = sound.Clip;

            for (int i = 0; i < 12; i++)
            {
                var source = Prim.Empty("Voice " + i, transform).AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 0.5f;
                source.maxDistance = 12f;
                _pool.Add(source);
            }

            _ui = NewFlat("UI", false);
            _heartbeat = NewFlat("Heartbeat", true);
            _heartbeat.clip = _clips["heartbeat"];
            _heartbeat.volume = 0f;
            _heartbeat.Play();
            _music = NewFlat("Music", true);
            _music.clip = _clips["music"];
            _music.Play();

            // Приглушение окружения, когда игрок тяжело ранен: фильтр на слушателе.
            var listener = head != null ? head.GetComponentInChildren<AudioListener>() : null;
            if (listener == null) listener = FindAnyObjectByType<AudioListener>();
            if (listener == null && head != null) listener = head.gameObject.AddComponent<AudioListener>();
            if (listener != null)
            {
                _lowPass = listener.GetComponent<AudioLowPassFilter>();
                if (_lowPass == null) _lowPass = listener.gameObject.AddComponent<AudioLowPassFilter>();
                _lowPass.cutoffFrequency = 22000f;
            }
        }

        AudioSource NewFlat(string name, bool loop)
        {
            var source = Prim.Empty(name, transform).AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.loop = loop;
            source.bypassEffects = true;
            return source;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _music.volume = GameSettings.MusicVolume * 0.35f;
            _heartbeat.volume = Mathf.MoveTowards(_heartbeat.volume, _heartbeatTarget * GameSettings.SfxVolume, dt * 0.8f);
            if (_lowPass != null)
            {
                float target = Mathf.Lerp(22000f, 900f, _muffleTarget);
                _lowPass.cutoffFrequency = Mathf.Lerp(_lowPass.cutoffFrequency, target, dt * 3f);
            }
        }

        /// <summary>Звук в точке комнаты: приходит с той стороны, где находится источник.</summary>
        public static void At(string key, Vector3 position, float volume = 1f, float pitch = 1f)
        {
            if (Instance != null) Instance.PlayAt(key, position, volume, pitch);
        }

        /// <summary>Звук «в голове» игрока: интерфейс, собственные раны.</summary>
        public static void Flat(string key, float volume = 1f, float pitch = 1f)
        {
            if (Instance == null || !Instance._clips.TryGetValue(key, out var clip)) return;
            Instance._ui.pitch = pitch;
            Instance._ui.PlayOneShot(clip, volume * GameSettings.SfxVolume);
        }

        void PlayAt(string key, Vector3 position, float volume, float pitch)
        {
            if (!_clips.TryGetValue(key, out var clip)) return;
            AudioSource free = null;
            foreach (var source in _pool)
            {
                if (source.isPlaying) continue;
                free = source;
                break;
            }
            if (free == null) free = _pool[UnityEngine.Random.Range(0, _pool.Count)];
            free.transform.position = position;
            free.clip = clip;
            free.volume = Mathf.Clamp01(volume) * GameSettings.SfxVolume;
            free.pitch = pitch * UnityEngine.Random.Range(0.95f, 1.05f);
            free.Play();
        }

        /// <summary>Стук сердца: 0 — тишина, 1 — в полную силу. Темп растёт вместе с опасностью.</summary>
        public static void Heartbeat(float intensity, float tempo = 1f)
        {
            if (Instance == null) return;
            Instance._heartbeatTarget = Mathf.Clamp01(intensity);
            Instance._heartbeat.pitch = tempo;
        }

        /// <summary>Приглушённый звук окружения: 0 — обычный, 1 — как из-под воды.</summary>
        public static void Muffle(float amount)
        {
            if (Instance != null) Instance._muffleTarget = Mathf.Clamp01(amount);
        }

        // ------------------------------------------------------------------ синтез

        float Noise() => (float)(_noise.NextDouble() * 2.0 - 1.0);

        AudioClip Make(string key, float seconds, Func<float, float, float> sample)
        {
            int count = Mathf.CeilToInt(seconds * Rate);
            var data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                data[i] = Mathf.Clamp(sample(t, t / seconds), -1f, 1f);
            }
            var clip = AudioClip.Create(key, count, 1, Rate, false);
            clip.SetData(data, 0);
            _clips[key] = clip;
            return clip;
        }

        static float Sin(float frequency, float t) => Mathf.Sin(2f * Mathf.PI * frequency * t);
        static float Decay(float t, float rate) => Mathf.Exp(-t * rate);

        /// <summary>Металлический звон: несколько негармонических тонов с затуханием.</summary>
        static float Clang(float t, float baseFrequency, float rate)
        {
            return (Sin(baseFrequency, t) + 0.7f * Sin(baseFrequency * 2.38f, t) + 0.5f * Sin(baseFrequency * 3.57f, t) +
                    0.35f * Sin(baseFrequency * 5.03f, t)) * 0.3f * Decay(t, rate);
        }

        void Synthesize()
        {
            float low = 0f;
            float LowNoise(float amount)
            {
                low += (Noise() - low) * amount;
                return low;
            }

            // Попадание: плотный удар.
            Make("hit", 0.22f, (t, n) => (Sin(Mathf.Lerp(140f, 55f, n), t) * 0.8f + LowNoise(0.25f) * 0.9f) * Decay(t, 18f));
            // Промах и парирование: звон металла.
            Make("clang", 0.5f, (t, n) => Clang(t, 620f, 9f) + Noise() * 0.25f * Decay(t, 90f));
            // Критическое попадание: усиленный удар со звоном и низким гулом.
            Make("crit", 0.8f, (t, n) => (Sin(Mathf.Lerp(120f, 38f, n), t) * 0.9f + LowNoise(0.3f)) * Decay(t, 6f) + Clang(t, 880f, 6f));
            // Удар в щит.
            Make("block", 0.45f, (t, n) => Clang(t, 310f, 10f) + Sin(90f, t) * 0.6f * Decay(t, 22f));
            // Удар соскальзывает с доспеха.
            Make("deflect", 0.35f, (t, n) => Clang(t, 980f, 14f) * 0.8f + Noise() * 0.3f * Decay(t, 40f));
            // Слабое касание без замаха.
            Make("tap", 0.08f, (t, n) => Sin(240f, t) * 0.4f * Decay(t, 60f));
            // Игрок получил урон.
            Make("hurt", 0.3f, (t, n) => (LowNoise(0.15f) * 1.2f + Sin(70f, t) * 0.7f) * Decay(t, 12f));
            // Сердцебиение: два толчка, петля.
            Make("heartbeat", 0.9f, (t, n) =>
                Sin(58f, t) * Decay(t, 22f) * 0.9f + (t > 0.24f ? Sin(50f, t - 0.24f) * Decay(t - 0.24f, 24f) * 0.7f : 0f));
            // Лечение: тёплое восходящее арпеджио.
            Make("heal", 0.9f, (t, n) =>
            {
                float f = n < 0.33f ? 523f : n < 0.66f ? 659f : 784f;
                return (Sin(f, t) + 0.4f * Sin(f * 2f, t)) * 0.3f * Mathf.Sin(n * Mathf.PI);
            });
            // Аура временных хитов и её «треск».
            Make("aura", 0.6f, (t, n) => (Sin(330f, t) + Sin(495f, t)) * 0.2f * Mathf.Sin(n * Mathf.PI));
            Make("crack", 0.25f, (t, n) => Noise() * (((int)(t * 90f)) % 3 == 0 ? 1f : 0.1f) * Decay(t, 14f));
            // Заклинание «шипит» и гаснет.
            Make("fizzle", 0.5f, (t, n) => Noise() * 0.5f * (1f - n) * (0.5f + 0.5f * Sin(30f, t)));
            // Появление врага: шаги и скрежет.
            Make("steps", 1.2f, (t, n) =>
            {
                float local = t % 0.4f;
                return (LowNoise(0.1f) * 1.5f + Sin(65f, local) * 0.5f) * Decay(local, 16f);
            });
            Make("scrape", 0.9f, (t, n) => LowNoise(0.4f) * 0.8f * (0.5f + 0.5f * Sin(13f, t)) * Mathf.Sin(n * Mathf.PI));
            // Враг рассыпается.
            Make("death", 0.9f, (t, n) => (Noise() * 0.5f * (1f - n) + Sin(Mathf.Lerp(200f, 40f, n), t) * 0.5f) * (1f - n));
            // Замах врага.
            Make("windup", 0.4f, (t, n) => LowNoise(0.5f) * n * 0.7f);
            // Стихии заклинаний.
            Make("fire", 0.6f, (t, n) => LowNoise(0.35f) * Mathf.Sin(n * Mathf.PI) * 1.1f);
            Make("frost", 0.6f, (t, n) => (Sin(1800f, t) + Sin(2450f, t)) * 0.18f * (1f - n) + Noise() * 0.1f * (1f - n));
            Make("thunder", 0.9f, (t, n) => (LowNoise(0.08f) * 2.2f + Sin(45f, t) * 0.8f) * Decay(t, 4f));
            Make("lightning", 0.5f, (t, n) => Mathf.Sign(Sin(110f, t)) * Noise() * 0.6f * (1f - n));
            Make("acid", 0.7f, (t, n) => Sin(300f + 500f * Mathf.Abs(Sin(17f, t)), t) * 0.3f * (1f - n) + Noise() * 0.15f * (1f - n));
            Make("psychic", 0.8f, (t, n) => (Sin(410f, t) + Sin(417f, t) + Sin(823f, t)) * 0.2f * Mathf.Sin(n * Mathf.PI));
            Make("stone", 0.7f, (t, n) => LowNoise(0.06f) * 2.5f * Mathf.Sin(n * Mathf.PI));
            Make("force", 0.4f, (t, n) => (Sin(880f, t) + 0.5f * Sin(1320f, t)) * 0.3f * Decay(t, 9f));
            Make("cast", 0.35f, (t, n) => Sin(Mathf.Lerp(300f, 900f, n), t) * 0.3f * Mathf.Sin(n * Mathf.PI));
            Make("explosion", 0.9f, (t, n) => (LowNoise(0.12f) * 2f + Sin(Mathf.Lerp(90f, 30f, n), t)) * Decay(t, 5f));
            // Голос Мордрейна: низкий рык.
            Make("boss", 1.6f, (t, n) => Sin(62f + 8f * Sin(5f, t), t) * (0.6f + 0.4f * Sin(27f, t)) * 0.7f * Mathf.Sin(n * Mathf.PI));
            // Интерфейс и ходы.
            Make("click", 0.07f, (t, n) => Sin(1200f, t) * 0.4f * Decay(t, 70f));
            Make("page", 0.18f, (t, n) => Noise() * 0.35f * Mathf.Sin(n * Mathf.PI));
            Make("tick", 0.05f, (t, n) => Sin(900f, t) * 0.3f * Decay(t, 90f));
            Make("turn_player", 0.6f, (t, n) => (Sin(784f, t) + 0.5f * Sin(1175f, t)) * 0.3f * Decay(t, 5f));
            Make("turn_enemy", 0.8f, (t, n) => (Sin(98f, t) + 0.6f * Sin(147f, t)) * 0.5f * Decay(t, 4f));
            Make("surge", 0.6f, (t, n) => Sin(Mathf.Lerp(200f, 1000f, n), t) * 0.35f * (1f - n * 0.5f));
            Make("skill", 0.5f, (t, n) => (Sin(392f, t) + Sin(587f, t)) * 0.3f * Decay(t, 5f));
            Make("levelup", 1.2f, (t, n) =>
            {
                float f = n < 0.25f ? 392f : n < 0.5f ? 494f : n < 0.75f ? 587f : 784f;
                return (Sin(f, t) + 0.3f * Sin(f * 2f, t)) * 0.3f * (1f - n * 0.6f);
            });
            Make("victory", 2.2f, (t, n) =>
            {
                float f = n < 0.3f ? 523f : n < 0.6f ? 659f : 784f;
                return (Sin(f, t) + Sin(f * 1.5f, t) * 0.5f) * 0.25f * (1f - n * 0.5f);
            });
            Make("defeat", 2f, (t, n) => Sin(Mathf.Lerp(220f, 70f, n), t) * 0.4f * (1f - n));
            // Музыка-заглушка: тёмный гул, петля из целого числа периодов.
            Make("music", 8f, (t, n) =>
                (Sin(55f, t) * (0.6f + 0.4f * Sin(0.25f, t)) + Sin(82.5f, t) * (0.5f + 0.5f * Sin(0.125f, t)) * 0.6f +
                 Sin(110f, t) * 0.25f * (0.5f + 0.5f * Sin(0.375f, t))) * 0.35f);
        }
    }
}
