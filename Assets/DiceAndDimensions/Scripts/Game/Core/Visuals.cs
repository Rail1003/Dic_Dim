using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>Материалы для объектов, собранных из кода.</summary>
    public static class Mat
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        static Material _opaque, _emissive, _transparent, _additive;

        static Shader FindShader(params string[] names)
        {
            foreach (var name in names)
            {
                var shader = Shader.Find(name);
                if (shader != null) return shader;
            }
            return null;
        }

        static Material OpaqueSource
        {
            get
            {
                if (_opaque != null) return _opaque;
                var assets = GameAssets.Instance;
                if (assets != null && assets.Opaque != null) return _opaque = assets.Opaque;
                return _opaque = new Material(FindShader("Universal Render Pipeline/Simple Lit", "Universal Render Pipeline/Lit", "Standard", "Sprites/Default"));
            }
        }

        static Material EmissiveSource
        {
            get
            {
                if (_emissive != null) return _emissive;
                var assets = GameAssets.Instance;
                if (assets != null && assets.Emissive != null) return _emissive = assets.Emissive;
                _emissive = new Material(OpaqueSource);
                _emissive.EnableKeyword("_EMISSION");
                return _emissive;
            }
        }

        static Material TransparentSource
        {
            get
            {
                if (_transparent != null) return _transparent;
                var assets = GameAssets.Instance;
                if (assets != null && assets.Transparent != null) return _transparent = assets.Transparent;
                return _transparent = new Material(FindShader("Sprites/Default", "UI/Default"));
            }
        }

        static Material AdditiveSource
        {
            get
            {
                if (_additive != null) return _additive;
                var assets = GameAssets.Instance;
                if (assets != null && assets.Additive != null) return _additive = assets.Additive;
                return _additive = TransparentSource;
            }
        }

        public static void SetColor(Material material, Color color)
        {
            if (material.HasProperty(BaseColor)) material.SetColor(BaseColor, color);
            if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
        }

        public static void SetEmission(Material material, Color emission)
        {
            if (material.HasProperty(EmissionColor)) material.SetColor(EmissionColor, emission);
        }

        public static Material Opaque(Color color)
        {
            var material = new Material(OpaqueSource);
            SetColor(material, color);
            return material;
        }

        public static Material Emissive(Color color, Color emission)
        {
            var material = new Material(EmissiveSource);
            material.EnableKeyword("_EMISSION");
            SetColor(material, color);
            SetEmission(material, emission);
            return material;
        }

        public static Material Transparent(Color color)
        {
            var material = new Material(TransparentSource);
            SetColor(material, color);
            return material;
        }

        public static Material Additive(Color color)
        {
            var material = new Material(AdditiveSource);
            SetColor(material, color);
            return material;
        }
    }

    /// <summary>Сборка объектов из примитивов — заглушки до появления настоящих моделей.</summary>
    public static class Prim
    {
        static readonly Dictionary<PrimitiveType, Mesh> Meshes = new Dictionary<PrimitiveType, Mesh>();

        static Mesh MeshOf(PrimitiveType type)
        {
            if (Meshes.TryGetValue(type, out var mesh) && mesh != null) return mesh;
            var temp = GameObject.CreatePrimitive(type);
            mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temp);
            Meshes[type] = mesh;
            return mesh;
        }

        public static GameObject Empty(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        public static GameObject Create(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 localScale, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = MeshOf(type);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        public static GameObject Box(string name, Transform parent, Vector3 localPosition, Vector3 size, Material material)
        {
            return Create(PrimitiveType.Cube, name, parent, localPosition, size, material);
        }

        public static GameObject Sphere(string name, Transform parent, Vector3 localPosition, float diameter, Material material)
        {
            return Create(PrimitiveType.Sphere, name, parent, localPosition, Vector3.one * diameter, material);
        }

        /// <summary>Цилиндр высотой height вдоль локальной оси Y.</summary>
        public static GameObject Cylinder(string name, Transform parent, Vector3 localPosition, float diameter, float height, Material material)
        {
            return Create(PrimitiveType.Cylinder, name, parent, localPosition, new Vector3(diameter, height * 0.5f, diameter), material);
        }

        /// <summary>Плоский квадрат, лицом вдоль локальной оси −Z.</summary>
        public static GameObject Quad(string name, Transform parent, Vector3 localPosition, Vector2 size, Material material)
        {
            return Create(PrimitiveType.Quad, name, parent, localPosition, new Vector3(size.x, size.y, 1f), material);
        }

        /// <summary>Замкнутое кольцо из линии в плоскости XZ.</summary>
        public static LineRenderer Ring(string name, Transform parent, float radius, float width, Color color, int segments = 40)
        {
            var go = Empty(name, parent);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = segments;
            line.startWidth = line.endWidth = width;
            line.sharedMaterial = Mat.Additive(color);
            line.startColor = line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }
            return line;
        }

        public static LineRenderer Line(string name, Transform parent, float width, Color color)
        {
            var go = Empty(name, parent);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = line.endWidth = width;
            line.sharedMaterial = Mat.Additive(color);
            line.startColor = line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        /// <summary>Текст в мире. Шрифт — динамический LiberationSans из TextMesh Pro: в нём есть кириллица.</summary>
        public static TextMeshPro Text(string name, Transform parent, Vector3 localPosition, string text, float size, Color color)
        {
            var go = Empty(name, parent);
            go.transform.localPosition = localPosition;
            var label = go.AddComponent<TextMeshPro>();
            var font = Font;
            if (font != null) label.font = font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.rectTransform.sizeDelta = new Vector2(1f, 0.3f);
            return label;
        }

        static TMP_FontAsset _font;
        static bool _fontLoaded;

        public static TMP_FontAsset Font
        {
            get
            {
                if (_fontLoaded) return _font;
                _fontLoaded = true;
                _font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF - Fallback");
                if (_font == null) _font = TMP_Settings.defaultFontAsset;
                return _font;
            }
        }
    }

    /// <summary>Настройки игры (GDD, раздел 4): хранятся в PlayerPrefs.</summary>
    public static class GameSettings
    {
        public static float MusicVolume { get; private set; }
        public static float SfxVolume { get; private set; }
        /// <summary>Сила вибрации: 0…1.</summary>
        public static float Vibration { get; private set; }
        public static bool RightHanded { get; private set; }
        /// <summary>Режим комфорта: без вспышек и замедлений времени.</summary>
        public static bool Comfort { get; private set; }

        public static event System.Action Changed;

        static GameSettings()
        {
            MusicVolume = PlayerPrefs.GetFloat("dd.music", 0.5f);
            SfxVolume = PlayerPrefs.GetFloat("dd.sfx", 0.8f);
            Vibration = PlayerPrefs.GetFloat("dd.vibration", 1f);
            RightHanded = PlayerPrefs.GetInt("dd.rightHanded", 1) == 1;
            Comfort = PlayerPrefs.GetInt("dd.comfort", 0) == 1;
        }

        public static HandSide MainHand => RightHanded ? HandSide.Right : HandSide.Left;
        public static HandSide OffHand => RightHanded ? HandSide.Left : HandSide.Right;

        public static void SetMusicVolume(float value) { MusicVolume = Mathf.Clamp01(value); Save(); }
        public static void SetSfxVolume(float value) { SfxVolume = Mathf.Clamp01(value); Save(); }
        public static void SetVibration(float value) { Vibration = Mathf.Clamp01(value); Save(); }
        public static void SetRightHanded(bool value) { RightHanded = value; Save(); }
        public static void SetComfort(bool value) { Comfort = value; Save(); }

        static void Save()
        {
            PlayerPrefs.SetFloat("dd.music", MusicVolume);
            PlayerPrefs.SetFloat("dd.sfx", SfxVolume);
            PlayerPrefs.SetFloat("dd.vibration", Vibration);
            PlayerPrefs.SetInt("dd.rightHanded", RightHanded ? 1 : 0);
            PlayerPrefs.SetInt("dd.comfort", Comfort ? 1 : 0);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
