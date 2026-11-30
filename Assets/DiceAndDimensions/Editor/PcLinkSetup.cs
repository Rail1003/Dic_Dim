using System.IO;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.OpenXR;

namespace DiceAndDimensions.EditorTools
{
    /// <summary>
    /// Перевод проекта на запуск с ПК в Quest 3 через Meta Quest Link (кабель или Air Link):
    /// платформа Windows, OpenXR с Meta XR Feature, без XR Simulation, графика без HDR,
    /// чтобы passthrough был виден. Запускается один раз автоматически и вручную из меню.
    /// Сборка под Android при этом не ломается — её настройки не трогаются.
    /// </summary>
    [InitializeOnLoad]
    public static class PcLinkSetup
    {
        const string Marker = "ProjectSettings/DiceAndDimensions.PcLink.txt";
        const int Version = 1;

        static PcLinkSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (File.Exists(Marker) && File.ReadAllText(Marker).Trim() == Version.ToString()) return;
                Run();
            };
        }

        [MenuItem("Dice && Dimensions/Настроить запуск с ПК через Quest Link")]
        static void Run()
        {
            var report = new System.Text.StringBuilder("[Dice & Dimensions] Настройка под ПК + Quest Link:\n");
            try
            {
                ConfigureLoaders(report);
                ConfigureOpenXrFeatures(report);
                ConfigureGraphics(report);
                AssetDatabase.SaveAssets();
                File.WriteAllText(Marker, Version.ToString());
            }
            catch (System.Exception exception)
            {
                Debug.LogError(report + "Ошибка: " + exception);
                return;
            }

            // Переключение платформы — последним: после него Unity перезагружает скрипты.
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            {
                report.Append("— платформа переключается на Windows (это займёт время: Unity переимпортирует ассеты)\n");
                Debug.Log(report + Hint);
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            }
            else
            {
                report.Append("— платформа уже Windows\n");
                Debug.Log(report + Hint);
            }
        }

        const string Hint =
            "Перед запуском: в приложении Meta Quest Link на ПК — Settings → General → OpenXR Runtime: сделать Meta Quest Link активным; " +
            "Settings → Beta → Developer Runtime Features: включить Passthrough over Meta Quest Link и Spatial Data over Meta Quest Link. " +
            "Затем подключить Quest 3 через Link и нажать Play в сцене Assets/DiceAndDimensions/Scenes/DiceAndDimensions.unity.";

        /// <summary>
        /// На ПК (и в Play Mode редактора, который берёт настройки Standalone) должен стартовать OpenXR.
        /// XR Simulation из шаблона стоял первым и перехватывал запуск — убираем его.
        /// </summary>
        static void ConfigureLoaders(System.Text.StringBuilder report)
        {
            var general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (general == null || general.Manager == null)
            {
                report.Append("— нет настроек XR для Standalone: откройте Project Settings → XR Plug-in Management и отметьте OpenXR на вкладке ПК\n");
                return;
            }

            general.InitManagerOnStart = true;
            if (XRPackageMetadataStore.RemoveLoader(general.Manager, "UnityEngine.XR.Simulation.SimulationLoader", BuildTargetGroup.Standalone))
                report.Append("— XR Simulation отключён для ПК\n");
            XRPackageMetadataStore.AssignLoader(general.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", BuildTargetGroup.Standalone);
            report.Append("— загрузчик XR для ПК: OpenXR\n");
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(general.Manager);
        }

        static void ConfigureOpenXrFeatures(System.Text.StringBuilder report)
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
            if (settings == null)
            {
                report.Append("— нет настроек OpenXR для Standalone\n");
                return;
            }

            int enabled = 0, disabled = 0;
            foreach (var feature in settings.GetFeatures())
            {
                if (feature == null) continue;
                var type = feature.GetType();
                string ns = type.Namespace ?? "";
                bool want;

                if (type.FullName == "Meta.XR.MetaXRFeature") want = true; // OVRPlugin поверх OpenXR: камера, контроллеры, passthrough, MRUK
                else if (type.Name == "OculusTouchControllerProfile" || type.Name == "MetaQuestTouchPlusControllerProfile" ||
                         type.Name == "MetaQuestTouchProControllerProfile") want = true;
                // Провайдеры AR Foundation (Unity OpenXR: Meta и Android XR) игре не нужны и на ПК
                // дублировали бы passthrough и данные сцены, которые ведёт Meta XR SDK.
                else if (ns.StartsWith("UnityEngine.XR.OpenXR.Features.Meta") || ns.StartsWith("UnityEngine.XR.OpenXR.Features.Android")) want = false;
                else continue;

                if (feature.enabled == want) continue;
                feature.enabled = want;
                EditorUtility.SetDirty(feature);
                if (want) enabled++;
                else disabled++;
            }

            EditorUtility.SetDirty(settings);
            report.Append("— OpenXR для ПК: Meta XR Feature и профили контроллеров Quest включены (" + enabled +
                          "), провайдеры AR Foundation выключены (" + disabled + ")\n");
        }

        static void ConfigureGraphics(System.Text.StringBuilder report)
        {
            // Через Link приложение рендерится на ПК, а D3D11 — рекомендованный Meta графический API для Link.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
            // Пока надет шлем, окно на ПК без фокуса — игра не должна вставать на паузу.
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            report.Append("— графика: Direct3D 11, работа в фоне включена\n");

            // Уровень качества для ПК — тот же, что для Quest: без HDR, иначе альфа кадра теряется
            // и вместо комнаты (passthrough) видна чернота. Прежний уровень «Ultra» ссылался на удалённый ассет URP.
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (asset.Length == 0) return;
            var serialized = new SerializedObject(asset[0]);
            var map = serialized.FindProperty("m_PerPlatformDefaultQuality");
            if (map == null || !map.isArray) return;

            int android = -1;
            SerializedProperty standalone = null;
            for (int i = 0; i < map.arraySize; i++)
            {
                var entry = map.GetArrayElementAtIndex(i);
                string platform = entry.FindPropertyRelative("first").stringValue;
                if (platform == "Android") android = entry.FindPropertyRelative("second").intValue;
                if (platform == "Standalone") standalone = entry.FindPropertyRelative("second");
            }
            if (android < 0 || standalone == null) return;

            standalone.intValue = android;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            QualitySettings.SetQualityLevel(android, true);
            report.Append("— качество для ПК: «" + QualitySettings.names[android] + "» (без HDR)\n");
        }
    }
}
