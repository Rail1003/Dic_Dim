using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DiceAndDimensions.EditorTools
{
    static class DarkFantasyModelImport
    {
        const string SurfaceFolder = "Assets/DiceAndDimensions/Art/DarkFantasy/Surfaces";

        public static GameObject Prepare(string modelPath)
        {
            var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null) throw new InvalidOperationException("Missing model: " + modelPath);

            var directory = SurfaceFolder + "/" + Path.GetFileNameWithoutExtension(modelPath);
            var shader = Shader.Find("EnvironmentDepth/OcclusionLit");
            if (shader == null) throw new InvalidOperationException("EnvironmentDepth/OcclusionLit is missing.");

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var materials = model.GetComponentsInChildren<Renderer>(true)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null).Distinct().ToArray();
            var remappedMaterials = importer.GetExternalObjectMap().Values;

            bool changed = false;
            foreach (var source in materials)
            {
                var name = string.Join("_", source.name.Split(Path.GetInvalidFileNameChars()));
                var materialPath = directory + "/" + name + ".mat";
                if (remappedMaterials.Contains(source) && AssetDatabase.GetAssetPath(source) != materialPath) continue;

                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (material == null)
                {
                    material = new Material(shader);
                    material.color = Color.white;
                    material.SetFloat("_Glossiness", 0.18f);
                    AssetDatabase.CreateAsset(material, materialPath);
                }

                // Preserve artist-authored material changes on a subsequent import.
                if (material.mainTexture == null)
                {
                    material.mainTexture = LoadAlbedo(directory, name);
                    material.color = Color.white;
                    EditorUtility.SetDirty(material);
                }

                if (material == source) continue;
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(source), material);
                changed = true;
            }

            if (changed) importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        }

        static Texture2D LoadAlbedo(string directory, string materialName)
        {
            var path = directory + "/" + materialName + ".png";
            if (!(AssetImporter.GetAtPath(path) is TextureImporter)) path = directory + "/" + materialName + ".jpg";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing Dark Fantasy albedo for " + directory + "/" + materialName);

            if (importer.filterMode != FilterMode.Point || importer.npotScale != TextureImporterNPOTScale.None ||
                importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.filterMode = FilterMode.Point;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
