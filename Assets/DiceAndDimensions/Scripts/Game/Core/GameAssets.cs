using System;
using DiceAndDimensions.Rules;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Ссылки на ассеты, которые нужны коду. Файл создаёт меню «Dice &amp; Dimensions → Подготовить проект»
    /// в папке Resources. Всё необязательно: без ассета игра строит заглушки из примитивов.
    /// </summary>
    public sealed class GameAssets : ScriptableObject
    {
        public const string ResourcePath = "DiceAndDimensionsAssets";

        [Header("Материалы (создаются автоматически)")]
        public Material Opaque;
        public Material Emissive;
        public Material Transparent;
        public Material Additive;

        [Header("Модели противников (необязательно)")]
        public EnemyModel[] EnemyModels = new EnemyModel[0];

        [Header("Модели снаряжения")]
        public EquipmentModels Equipment;

        [Header("Звуки вместо синтезированных (необязательно)")]
        public SoundOverride[] Sounds = new SoundOverride[0];

        [Serializable]
        public sealed class EnemyModel
        {
            public MonsterId Monster;
            public GameObject Prefab;
            public RuntimeAnimatorController Controller;
            [Tooltip("Рост модели в метрах: модель масштабируется под него.")]
            public float Height = 1.8f;
            [Tooltip("Ширина и глубина относительно исходной модели, без изменения роста.")]
            [Range(0.5f, 2f)] public float BodyWidth = 1f;
            public string IdleState = "Idle_Fight";
            public string WalkState = "Walking";
            public string AttackState = "Attack";
            public string DeathState = "Dying";
        }

        [Serializable]
        public sealed class SoundOverride
        {
            public string Key;
            public AudioClip Clip;
        }

        static GameAssets _instance;
        static bool _loaded;

        public static GameAssets Instance
        {
            get
            {
                if (_loaded) return _instance;
                _loaded = true;
                _instance = Resources.Load<GameAssets>(ResourcePath);
                return _instance;
            }
        }

        public EnemyModel FindModel(MonsterId id)
        {
            foreach (var model in EnemyModels)
                if (model != null && model.Monster == id && model.Prefab != null) return model;
            return null;
        }
    }
}
