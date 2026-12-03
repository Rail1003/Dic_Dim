using System.Collections.Generic;
using System.IO;
using DiceAndDimensions.Rules;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DiceAndDimensions.EditorTools
{
    /// <summary>
    /// Подготовка проекта: материалы, ассет со ссылками, игровая сцена с OVRCameraRig и её место в сборке.
    /// Запускается один раз автоматически, если сцены ещё нет, и вручную из меню «Dice &amp; Dimensions».
    /// </summary>
    [InitializeOnLoad]
    public static class DiceAndDimensionsSetup
    {
        const string Root = "Assets/DiceAndDimensions";
        const string ScenePath = Root + "/Scenes/DiceAndDimensions.unity";
        const string AssetsPath = Root + "/Resources/" + GameAssets.ResourcePath + ".asset";
        const string MaterialsFolder = Root + "/Materials";

        static DiceAndDimensionsSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (File.Exists(ScenePath) && File.Exists(AssetsPath)) return;
                Run();
            };
        }

        [MenuItem("Dice && Dimensions/Подготовить проект (сцена, материалы, сборка)")]
        static void RunFromMenu() => Run();

        [MenuItem("Dice && Dimensions/Открыть игровую сцену")]
        static void OpenScene()
        {
            if (!File.Exists(ScenePath)) Run();
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        static void Run()
        {
            try
            {
                EnsureFolder(Root + "/Resources");
                EnsureFolder(Root + "/Scenes");
                EnsureFolder(MaterialsFolder);
                var assets = CreateAssets();
                if (!File.Exists(ScenePath)) CreateScene();
                AddSceneToBuild();
                AssetDatabase.SaveAssets();
                Debug.Log("[Dice & Dimensions] Проект подготовлен: сцена " + ScenePath + ", ассеты " + AssetDatabase.GetAssetPath(assets) +
                          ". Запуск с ПК через Quest Link: меню «Dice & Dimensions → Настроить запуск с ПК через Quest Link», " +
                          "затем Meta → Tools → Project Setup Tool → Fix All для вкладки Windows.");
            }
            catch (System.Exception exception)
            {
                Debug.LogError("[Dice & Dimensions] Не удалось подготовить проект: " + exception);
            }
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ материалы и ассет со ссылками

        static Shader Find(params string[] names)
        {
            foreach (var name in names)
            {
                var shader = Shader.Find(name);
                if (shader != null) return shader;
            }
            return null;
        }

        static Material MaterialAsset(string name, Shader shader, System.Action<Material> setup)
        {
            string path = MaterialsFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (shader != null)
            {
                material.shader = shader;
            }
            setup?.Invoke(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void MakeTransparent(Material material, bool additive)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = 3000;
        }

        static GameAssets CreateAssets()
        {
            var assets = AssetDatabase.LoadAssetAtPath<GameAssets>(AssetsPath);
            if (assets == null)
            {
                assets = ScriptableObject.CreateInstance<GameAssets>();
                AssetDatabase.CreateAsset(assets, AssetsPath);
            }

            // Непрозрачные объекты — шейдером Depth API: настоящая мебель закрывает врагов.
            var occlusionLit = Find("EnvironmentDepth/OcclusionLit", "Universal Render Pipeline/Simple Lit", "Universal Render Pipeline/Lit");
            var lit = Find("Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit");
            var unlit = Find("Universal Render Pipeline/Unlit", "Sprites/Default");

            assets.Opaque = MaterialAsset("DD_Opaque", occlusionLit, null);
            assets.Emissive = MaterialAsset("DD_Emissive", lit, material =>
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.SetColor("_EmissionColor", Color.white);
            });
            assets.Transparent = MaterialAsset("DD_Transparent", unlit, material => MakeTransparent(material, false));
            assets.Additive = MaterialAsset("DD_Additive", unlit, material => MakeTransparent(material, true));

            AssignOrcModel(assets);
            EditorUtility.SetDirty(assets);
            return assets;
        }

        /// <summary>Если в проекте есть модель орка из сцены Testing, она становится огром-зомби.</summary>
        static void AssignOrcModel(GameAssets assets)
        {
            if (assets.FindModel(MonsterId.OgreZombie) != null) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Testing/orc/def.fbx");
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Scenes/Testing/orc/OrcAnimatorController.controller");
            if (prefab == null) return;

            var models = new List<GameAssets.EnemyModel>(assets.EnemyModels)
            {
                new GameAssets.EnemyModel { Monster = MonsterId.OgreZombie, Prefab = prefab, Controller = controller, Height = 2.4f }
            };
            assets.EnemyModels = models.ToArray();
        }

        // ------------------------------------------------------------------ сцена

        static void CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);

            // Камера Meta: MRUK требует OVRCameraRig.
            var rig = new GameObject("OVRCameraRig");
            EditorSceneManager.MoveGameObjectToScene(rig, scene);
            rig.AddComponent<OVRCameraRig>();
            var manager = rig.AddComponent<OVRManager>();
            manager.isInsightPassthroughEnabled = true;
            manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            rig.AddComponent<OVRPassthroughLayer>();

            var light = new GameObject("Directional Light");
            EditorSceneManager.MoveGameObjectToScene(light, scene);
            var lightComponent = light.AddComponent<Light>();
            lightComponent.type = LightType.Directional;
            lightComponent.intensity = 1.1f;
            lightComponent.shadows = LightShadows.None;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var game = new GameObject("Dice & Dimensions");
            EditorSceneManager.MoveGameObjectToScene(game, scene);
            var gameManager = game.AddComponent<GameManager>();
            var prefab = Resources.Load<GameObject>("GameLayout");
            var layout = (GameObject)PrefabUtility.InstantiatePrefab(prefab, game.transform);
            gameManager.Layout = layout.GetComponent<GameLayout>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorSceneManager.CloseScene(scene, true);
        }

        /// <summary>Игровая сцена — первая в сборке; сцены шаблона остаются в списке, но выключены.</summary>
        static void AddSceneToBuild()
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            foreach (var existing in EditorBuildSettings.scenes)
            {
                if (existing.path == ScenePath) continue;
                scenes.Add(new EditorBuildSettingsScene(existing.path, false));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
