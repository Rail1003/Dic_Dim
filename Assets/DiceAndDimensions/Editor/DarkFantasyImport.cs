using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DiceAndDimensions.EditorTools
{
    static class DarkFantasyImport
    {
        const string AssetsPath = "Assets/DiceAndDimensions/Resources/" + GameAssets.ResourcePath + ".asset";

        [MenuItem("Dice && Dimensions/Подключить модели Dark Fantasy")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Выйдите из Play Mode перед подключением моделей.");

            var assets = AssetDatabase.LoadAssetAtPath<GameAssets>(AssetsPath);
            if (assets == null) throw new InvalidOperationException("Не найден " + AssetsPath);

            const string modelRoot = "Assets/DiceAndDimensions/Art/DarkFantasy";
            foreach (var category in new[] { "Enemies", "Equipment" })
                foreach (var path in Directory.GetFiles(modelRoot + "/" + category, "*.fbx"))
                    DarkFantasyModelImport.Prepare(path.Replace('\\', '/'));

            DarkFantasyEquipmentSetup.Configure(assets);
            DarkFantasyEnemySetup.Configure(assets);
            DarkFantasyHands.Apply();
            EditorUtility.SetDirty(assets);
            AssetDatabase.SaveAssets();
            Debug.Log("[D&D] Модели Dark Fantasy, снаряжение и руки подключены.");
        }
    }
}
