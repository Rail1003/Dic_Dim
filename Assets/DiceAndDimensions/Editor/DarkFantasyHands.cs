using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiceAndDimensions.EditorTools
{
    /// <summary>Добавляет модели кистей к редактируемому ригу игрока.</summary>
    public static class DarkFantasyHands
    {
        const string HandFolder = "Assets/DiceAndDimensions/Art/DarkFantasy/Hands";
        const string LayoutPath = "Assets/DiceAndDimensions/Resources/GameLayout.prefab";
        const string BareTexturePath = "Assets/DiceAndDimensions/Art/ModelCandidates/Hands/arm_albedo_pale.png";

        [Serializable]
        sealed class HandGeometry
        {
            public float[] positions, normals, uv, boneWeights, joints;
            public int[] triangles, boneIndices;
            public string[] names;
        }

        [MenuItem("Dice & Dimensions/Install Dark Fantasy Hands")]
        public static void Apply()
        {
            var layout = PrefabUtility.LoadPrefabContents(LayoutPath);
            try
            {
                bool changed = false;
                foreach (var hand in layout.GetComponentsInChildren<Hand>(true))
                    changed |= Install(hand);
                if (changed && PrefabUtility.SaveAsPrefabAsset(layout, LayoutPath) == null)
                    throw new InvalidOperationException("Could not save armored hands in GameLayout.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(layout);
            }
            AssetDatabase.SaveAssets();
        }

        static bool Install(Hand hand)
        {
            var handData = new SerializedObject(hand);
            var viewProperty = handData.FindProperty("armorVisual");
            if (viewProperty.objectReferenceValue != null) return false;

            var visualRoot = ((GameObject)handData.FindProperty("_visual").objectReferenceValue).transform;
            var model = Child("Armored Hand", visualRoot);
            var component = model.gameObject.AddComponent<HandArmorVisual>();
            var viewData = new SerializedObject(component);
            string geometryPath = HandFolder + "/" + hand.Side + "HandGeometry.json";
            var geometryAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(geometryPath);
            if (geometryAsset == null) throw new InvalidOperationException("Missing hand geometry " + geometryPath);
            var geometry = JsonUtility.FromJson<HandGeometry>(geometryAsset.text);
            var bones = BuildBones(model, geometry);
            var skin = model.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = CreateHandMesh(hand.Side, model, bones, geometry);
            skin.rootBone = bones[0];
            skin.bones = bones;
            skin.localBounds = new Bounds(Vector3.zero, Vector3.one * 0.45f);
            skin.shadowCastingMode = ShadowCastingMode.Off;
            skin.receiveShadows = false;
            skin.sharedMaterial = SkinMaterial("Bare", BareTexturePath, 0f, 0.22f);

            var palmNormal = hand.Side == HandSide.Right ? Vector3.left : Vector3.right;
            var detailsMesh = DetailMesh();
            var leather = SkinMaterial("Leather", HandFolder + "/GloveLeather.png", 0f, 0.22f);
            var mail = SkinMaterial("Mail", HandFolder + "/GloveMail.png", 0.32f, 0.33f);
            var plateLining = SkinMaterial("PlateLining", HandFolder + "/GlovePlateLining.png", 0f, 0.27f);
            var iron = ColorMaterial("BurnishedIron", new Color(.26f, .29f, .31f), .55f, .44f);
            var bronze = ColorMaterial("TarnishedBronze", new Color(.31f, .21f, .12f), .48f, .4f);
            var trim = ColorMaterial("LeatherTrim", new Color(.13f, .062f, .035f), 0f, .28f);
            var leatherDetails = Child("Leather Details", bones[0]);
            var mailDetails = Child("Mail Details", bones[0]);
            var plateDetails = Child("Plate Details", bones[0]);

            var back = -palmNormal;
            AddPlate("Leather cuff", leatherDetails, detailsMesh, trim,
                back * .027f + Vector3.up * .042f - Vector3.forward * .007f, Vector3.up, back,
                new Vector3(.081f, .052f, .012f));
            AddPlate("Bronze buckle", leatherDetails, detailsMesh, bronze,
                back * .034f + Vector3.up * .039f - Vector3.forward * .006f, Vector3.up, back,
                new Vector3(.019f, .017f, .007f));
            AddPlate("Mail vambrace", mailDetails, detailsMesh, trim,
                back * .028f + Vector3.up * .035f - Vector3.forward * .005f, Vector3.up, back,
                new Vector3(.074f, .069f, .012f));
            AddPlate("Iron knuckle guard", mailDetails, detailsMesh, iron,
                back * .031f - Vector3.up * .051f - Vector3.forward * .012f, Vector3.up, back,
                new Vector3(.081f, .026f, .01f));
            AddPlate("Steel gauntlet cuff", plateDetails, detailsMesh, iron,
                back * .032f + Vector3.up * .035f - Vector3.forward * .006f, Vector3.up, back,
                new Vector3(.091f, .081f, .015f));
            AddPlate("Steel hand plate", plateDetails, detailsMesh, iron,
                back * .018f - Vector3.up * .038f - Vector3.forward * .013f, Vector3.up, back,
                new Vector3(.085f, .074f, .015f));
            AddPlate("Bronze wrist band", plateDetails, detailsMesh, bronze,
                back * .039f + Vector3.up * .056f - Vector3.forward * .005f, Vector3.up, back,
                new Vector3(.087f, .01f, .009f));

            var joints = new Transform[bones.Length - 1];
            var curlAxes = new Vector3[joints.Length];
            for (int finger = 0; finger < 5; finger++)
            {
                int index = 1 + finger * 3;
                var first = Vector3At(geometry.joints, index);
                var last = Vector3At(geometry.joints, index + 2);
                var fingerDirection = (last - first).normalized;
                var curlDirection = finger == 4 ? (palmNormal - Vector3.forward * .7f) : palmNormal;
                var curlAxis = Vector3.Cross(fingerDirection, curlDirection).normalized;
                for (int segment = 0; segment < 3; segment++)
                {
                    int bone = index + segment;
                    joints[bone - 1] = bones[bone];
                    curlAxes[bone - 1] = curlAxis;

                    var direction = segment < 2
                        ? Vector3At(geometry.joints, bone + 1) - Vector3At(geometry.joints, bone)
                        : Vector3At(geometry.joints, bone) - Vector3At(geometry.joints, bone - 1);
                    var plateOffset = direction * (segment == 2 ? .27f : .45f) + back * .009f;
                    var detail = AddPlate("Finger plate", bones[bone], detailsMesh, iron,
                        plateOffset, direction.normalized, back,
                        new Vector3(finger == 3 ? .016f : .020f, direction.magnitude * (segment == 2 ? .68f : 1f), .009f));
                    detail.gameObject.SetActive(false);
                    // Finger plates stay under their deforming bones. The view switches them with the cuff.
                    RegisterPlate(viewData, detail.gameObject);
                }
            }

            SetReference(viewData, "skin", skin);
            SetReference(viewData, "bare", skin.sharedMaterial);
            SetReference(viewData, "leather", leather);
            SetReference(viewData, "mail", mail);
            SetReference(viewData, "plateLining", plateLining);
            SetReference(viewData, "leatherDetails", leatherDetails.gameObject);
            SetReference(viewData, "mailDetails", mailDetails.gameObject);
            SetReference(viewData, "plateDetails", plateDetails.gameObject);
            var fingerProperty = viewData.FindProperty("fingerBones");
            var axesProperty = viewData.FindProperty("curlAxes");
            fingerProperty.arraySize = axesProperty.arraySize = joints.Length;
            for (int i = 0; i < joints.Length; i++)
            {
                fingerProperty.GetArrayElementAtIndex(i).objectReferenceValue = joints[i];
                axesProperty.GetArrayElementAtIndex(i).vector3Value = curlAxes[i];
            }

            leatherDetails.gameObject.SetActive(false);
            mailDetails.gameObject.SetActive(false);
            plateDetails.gameObject.SetActive(false);
            viewData.ApplyModifiedPropertiesWithoutUndo();
            viewProperty.objectReferenceValue = component;
            handData.ApplyModifiedPropertiesWithoutUndo();

            // Сохраняем игровые руны и устанавливаем их на внешней стороне новых наручей.
            var wrist = Vector3At(geometry.joints, 0);
            for (int i = 0; i < hand.BracerRunes.Length; i++)
            {
                var rune = hand.BracerRunes[i];
                if (rune == null) continue;
                var position = wrist + back * .043f + Vector3.up * (.02f + i * .02f) - Vector3.forward * .007f;
                rune.transform.position = model.TransformPoint(position);
            }

            var palm = (Renderer)handData.FindProperty("palm").objectReferenceValue;
            foreach (var renderer in visualRoot.GetComponentsInChildren<Renderer>(true))
                if (renderer.sharedMaterial == palm.sharedMaterial) renderer.enabled = false;
            return true;
        }

        static void SetReference(SerializedObject obj, string property, UnityEngine.Object value)
        {
            obj.FindProperty(property).objectReferenceValue = value;
        }

        static void RegisterPlate(SerializedObject obj, GameObject plate)
        {
            var details = obj.FindProperty("fingerPlates");
            int index = details.arraySize;
            details.arraySize++;
            details.GetArrayElementAtIndex(index).objectReferenceValue = plate;
        }

        static Transform[] BuildBones(Transform root, HandGeometry geometry)
        {
            var bones = new Transform[geometry.names.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                int parent = i == 0 ? -1 : (i - 1) % 3 == 0 ? 0 : i - 1;
                bones[i] = Child(geometry.names[i], parent < 0 ? root : bones[parent]);
                var position = Vector3At(geometry.joints, i);
                bones[i].localPosition = parent < 0 ? position : position - Vector3At(geometry.joints, parent);
            }
            return bones;
        }

        static Mesh CreateHandMesh(HandSide side, Transform root, Transform[] bones, HandGeometry geometry)
        {
            string path = HandFolder + "/" + side + "HandMesh.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            int count = geometry.positions.Length / 3;
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            var weights = new BoneWeight[count];
            for (int i = 0; i < count; i++)
            {
                positions[i] = Vector3At(geometry.positions, i);
                normals[i] = Vector3At(geometry.normals, i);
                uv[i] = new Vector2(geometry.uv[i * 2], geometry.uv[i * 2 + 1]);
                int n = i * 4;
                weights[i] = new BoneWeight
                {
                    boneIndex0 = geometry.boneIndices[n], weight0 = geometry.boneWeights[n],
                    boneIndex1 = geometry.boneIndices[n + 1], weight1 = geometry.boneWeights[n + 1],
                    boneIndex2 = geometry.boneIndices[n + 2], weight2 = geometry.boneWeights[n + 2],
                    boneIndex3 = geometry.boneIndices[n + 3], weight3 = geometry.boneWeights[n + 3]
                };
            }

            var mesh = new Mesh { name = side + " Hand" };
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = geometry.triangles;
            mesh.boneWeights = weights;
            mesh.bindposes = Array.ConvertAll(bones, bone => bone.worldToLocalMatrix * root.localToWorldMatrix);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static Vector3 Vector3At(float[] values, int index)
        {
            int offset = index * 3;
            return new Vector3(values[offset], values[offset + 1], values[offset + 2]);
        }

        static Transform Child(string name, Transform parent)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        static Transform AddPlate(string name, Transform parent, Mesh mesh, Material material,
            Vector3 position, Vector3 direction, Vector3 normal, Vector3 scale)
        {
            var detail = Child(name, parent);
            detail.localPosition = position;
            detail.localRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(normal, direction), direction);
            detail.localScale = scale;
            detail.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = detail.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return detail;
        }

        static Mesh DetailMesh()
        {
            const string path = HandFolder + "/BeveledPlate.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            var corners = new Vector2[]
            {
                new Vector2(-.34f, -.5f), new Vector2(.34f, -.5f), new Vector2(.5f, -.34f),
                new Vector2(.5f, .34f), new Vector2(.34f, .5f), new Vector2(-.34f, .5f),
                new Vector2(-.5f, .34f), new Vector2(-.5f, -.34f)
            };
            var points = new Vector3[24];
            var triangles = new int[132];
            int next = 0;
            void Triangle(int a, int b, int c)
            {
                triangles[next++] = a;
                triangles[next++] = b;
                triangles[next++] = c;
            }

            for (int i = 0; i < 8; i++)
            {
                points[i] = new Vector3(corners[i].x, corners[i].y, -.5f);
                points[i + 8] = new Vector3(corners[i].x, corners[i].y, .05f);
                points[i + 16] = new Vector3(corners[i].x * .81f, corners[i].y * .81f, .5f);
                int j = (i + 1) % 8;
                Triangle(i, j, j + 8);
                Triangle(i, j + 8, i + 8);
                Triangle(i + 8, j + 8, j + 16);
                Triangle(i + 8, j + 16, i + 16);
            }

            for (int i = 1; i < 7; i++)
            {
                Triangle(0, i + 1, i);
                Triangle(16, 16 + i, 17 + i);
            }
            var mesh = new Mesh { name = "Beveled armor plate", vertices = points, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static Material SkinMaterial(string name, string texturePath, float metal, float smoothness)
        {
            var material = ColorMaterial(name, Color.white, metal, smoothness);
            if (material.mainTexture == null)
            {
                material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                if (material.mainTexture == null) throw new InvalidOperationException("Missing glove texture " + texturePath);
                EditorUtility.SetDirty(material);
            }
            return material;
        }

        static Material ColorMaterial(string name, Color color, float metal, float smoothness)
        {
            string path = HandFolder + "/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("Missing URP Lit for glove material.");
            var material = new Material(shader) { name = name };
            material.color = color;
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}

