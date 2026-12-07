using System;
using System.IO;
using DiceAndDimensions.Rules;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DiceAndDimensions.EditorTools
{
    public static class DarkFantasyEquipmentSetup
    {
        const string EquipmentFolder = "Assets/DiceAndDimensions/Art/DarkFantasy/Equipment";
        const string PrefabFolder = "Assets/DiceAndDimensions/Art/DarkFantasy/GamePrefabs/Equipment";
        const string BookBasePath = EquipmentFolder + "/OpenSpellbook/OpenSpellbook";

        public static void Configure(GameAssets assets)
        {
            DarkFantasyModelImport.EnsureFolder(PrefabFolder);
            var models = assets.Equipment ??= new EquipmentModels();
            if (models.Dagger == null)
                models.Dagger = WeaponPrefab("Dagger", "iron_dagger", WeaponId.Dagger, 0.20f);
            if (models.Longsword == null)
                models.Longsword = WeaponPrefab("Longsword", "iron_longsword", WeaponId.Longsword, 0.13f);
            if (models.Greatsword == null)
                models.Greatsword = WeaponPrefab("Greatsword", "bandit_greatsword", WeaponId.Greatsword, 0.17f);
            if (models.Shield == null)
                models.Shield = Prefab("Round Shield", DarkFantasyModelImport.Prepare(EquipmentFolder + "/shield_round_plain.fbx"), visual =>
                {
                    // The authors' front view of this particular mesh faces its grip.
                    visual.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    var bounds = GetBounds(visual);
                    SizeAndCenter(visual, bounds, 0.52f / bounds.size.y);
                });
            if (models.Grimoire == null)
                models.Grimoire = Prefab("Open Spellbook", RequireAsset<GameObject>(BookBasePath + ".fbx"), visual =>
                {
                    // The game holds the model as a vertical panel with its pages facing −Z.
                    visual.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                    var bounds = GetBounds(visual);
                    SizeAndCenter(visual, bounds, 0.34f / bounds.size.x);
                    // Put the front surface behind the interactive spell page.
                    visual.localPosition += Vector3.forward * (bounds.size.z * visual.localScale.z * 0.5f - 0.0165f);

                    var material = BookMaterial();
                    foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true))
                    {
                        var materials = renderer.sharedMaterials;
                        for (int i = 0; i < materials.Length; i++) materials[i] = material;
                        renderer.sharedMaterials = materials;
                    }
                });
            EditorUtility.SetDirty(assets);
        }

        static GameObject WeaponPrefab(string name, string file, WeaponId id, float gripFraction)
        {
            return Prefab(name, DarkFantasyModelImport.Prepare(EquipmentFolder + "/" + file + ".fbx"), visual =>
            {
                // The pack models point along +Y and their origin sits at the pommel.
                visual.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var bounds = GetBounds(visual);
                if (bounds.size.z < bounds.size.y)
                    throw new InvalidOperationException(file + " did not import with the expected upright weapon axis.");

                float gripZ = Mathf.Lerp(bounds.min.z, bounds.max.z, gripFraction);
                float scale = EquipmentModels.WeaponReach(id) / (bounds.max.z - gripZ);
                visual.localScale = Vector3.one * scale;
                visual.localPosition = -new Vector3(bounds.center.x, bounds.center.y, gripZ) * scale;
            });
        }

        static void SizeAndCenter(Transform visual, Bounds bounds, float scale)
        {
            visual.localScale = Vector3.one * scale;
            visual.localPosition = -bounds.center * scale;
        }

        static GameObject Prefab(string name, GameObject model, Action<Transform> align)
        {
            var path = PrefabFolder + "/" + name + ".prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            if (model == null) throw new InvalidOperationException("Missing source model for " + name);

            var root = new GameObject(name);
            try
            {
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                PrefabUtility.InstantiatePrefab(model, visual);
                align(visual);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static Bounds GetBounds(Transform visual)
        {
            var bounds = new Bounds();
            bool found = false;
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                var meshBounds = renderer.localBounds;
                var matrix = visual.parent.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = matrix.MultiplyPoint3x4(new Vector3(
                        (corner & 1) == 0 ? meshBounds.min.x : meshBounds.max.x,
                        (corner & 2) == 0 ? meshBounds.min.y : meshBounds.max.y,
                        (corner & 4) == 0 ? meshBounds.min.z : meshBounds.max.z));
                    if (found) bounds.Encapsulate(point);
                    else
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        found = true;
                    }
                }
            }
            if (!found || Mathf.Min(bounds.size.x, bounds.size.y, bounds.size.z) < 0.0001f)
                throw new InvalidOperationException("Missing model geometry: " + visual.parent.name);
            return bounds;
        }

        static Material BookMaterial()
        {
            const string path = PrefabFolder + "/Open Spellbook.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader is missing.");

            var material = new Material(shader);
            material.SetTexture("_BaseMap", BookTexture("_BaseColor.png", TextureImporterType.Default, true));
            material.SetTexture("_BumpMap", BookTexture("_Normal.png", TextureImporterType.NormalMap));
            material.SetTexture("_MetallicGlossMap", BookTexture("_MetallicSmoothness.png"));
            material.SetTexture("_OcclusionMap", BookTexture("_Occlusion.png"));
            material.SetFloat("_Smoothness", 1f);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.EnableKeyword("_OCCLUSIONMAP");
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Texture2D BookTexture(string suffix, TextureImporterType type = TextureImporterType.Default, bool srgb = false)
        {
            var path = BookBasePath + suffix;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new FileNotFoundException("Missing spellbook texture.", path);
            if (importer.textureType != type || importer.sRGBTexture != srgb ||
                importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureType = type;
                importer.sRGBTexture = srgb;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return RequireAsset<Texture2D>(path);
        }

        static T RequireAsset<T>(string path) where T : Object
        {
            return AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException("Missing equipment asset.", path);
        }
    }
}
