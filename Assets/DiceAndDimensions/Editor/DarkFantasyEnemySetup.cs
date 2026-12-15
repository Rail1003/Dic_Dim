using System;
using System.Collections.Generic;
using System.Linq;
using DiceAndDimensions.Rules;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DiceAndDimensions.EditorTools
{
    internal static class DarkFantasyEnemySetup
    {
        const string Art = "Assets/DiceAndDimensions/Art/DarkFantasy";
        const string Folder = Art + "/GamePrefabs/Enemies";

        sealed class Description
        {
            public MonsterId Monster;
            public string Model;
            public float Height;
            public float BodyWidth = 1f;
            public string[] Bones;
            public Vector2 Idle, Walk;
            public string Weapon;
            public float WeaponLength;
            public bool LowerArms;
        }

        // L/R upper arm, L/R forearm, L/R thigh, dominant hand. Sections delimit the
        // repeated or low-motion intervals in the original single-take FBX animations.
        static readonly Description[] Models =
        {
            new Description { Monster = MonsterId.Skeleton, Model = "skeleton_psx", Height = 1.8f, BodyWidth = 1.35f, LowerArms = true,
                Bones = new[] { "upper_arm.L_07", "upper_arm.R_011", "forearm.L_08", "forearm.R_012", "thigh.L_014", "thigh.R_018", "hand.R_013" },
                Weapon = "iron_longsword", WeaponLength = 0.79f },
            new Description { Monster = MonsterId.Zombie, Model = "zombie", Height = 1.8f,
                Bones = new[] { "L_arm_015", "R_arm_039", "L_elbow_016", "R_elbow_040", "L_leg_02", "R_leg_07" },
                Idle = new(0.125f, 4.25f), Walk = new(4.375f, 7f) },
            new Description { Monster = MonsterId.Ghoul, Model = "ghoul", Height = 1.72f,
                Bones = new[] { "L_arm_015", "R_arm_039", "L_elbow_016", "R_elbow_040", "L_leg_02", "R_leg_07" },
                Idle = new(0.125f, 4.4f), Walk = new(5.65f, 6.95f) },
            new Description { Monster = MonsterId.Cultist, Model = "cultist", Height = 1.8f,
                Bones = new[] { "L_arm_018", "R_arm_041", "L_elbow_019", "R_elbow_042", "L_leg_05", "R_leg_010", "R_wrist_043" },
                Idle = new(2f, 5.85f), Walk = new(6.125f, 7.61f), Weapon = "iron_dagger", WeaponLength = 0.41f },
            new Description { Monster = MonsterId.Wight, Model = "skeleton_lord", Height = 1.9f,
                Bones = new[] { "L_arm_037", "R_arm_061", "L_elbow_038", "R_elbow_062", "L_leg_029", "R_leg_024", "R_wrist_063" },
                Idle = new(0.125f, 2.95f), Walk = new(3.125f, 4.33f), Weapon = "iron_longsword", WeaponLength = 0.91f },
            new Description { Monster = MonsterId.CultFanatic, Model = "cultist_berserker", Height = 1.85f, BodyWidth = 1.3f,
                Bones = new[] { "Bone.006_8", "Bone.005_5", "Bone.008_7", "Bone.007_4", "Bone.012_16", "Bone.011_13", "Bone.009_3" },
                Weapon = "iron_longsword", WeaponLength = 0.84f },
            new Description { Monster = MonsterId.OgreZombie, Model = "troll", Height = 2.35f,
                Bones = new[] { "L_arm_014", "R_arm_027", "L_elbow_015", "R_elbow_028", "L_leg_02", "R_leg_06", "R_wrist_029" },
                Idle = new(0f, 2f), Weapon = "bandit_mace", WeaponLength = 0.94f },
            new Description { Monster = MonsterId.Mordrein, Model = "overlord", Height = 2.1f,
                Bones = new[] { "L_arm_2_015", "R_arm_2_039", "L_elbow_2_016", "R_elbow_2_040", "L_leg_2_02", "R_leg_2_07", "R_wrist_2_041" },
                Idle = new(20.95f, 21.67f), Walk = new(2.12f, 3.55f), Weapon = "staff_necromancer", WeaponLength = 1.65f }
        };

        public static void Configure(GameAssets assets)
        {
            DarkFantasyModelImport.EnsureFolder(Folder);
            var configured = new List<GameAssets.EnemyModel>(assets.EnemyModels.Where(e =>
                e != null && !Models.Any(model => model.Monster == e.Monster)));
            foreach (var description in Models)
            {
                string modelPath = Art + "/Enemies/" + description.Model + ".fbx";
                DarkFantasyModelImport.Prepare(modelPath);
                var controller = ConfigureAnimation(modelPath, description);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                if (model == null) throw new InvalidOperationException("Не найдена модель " + modelPath);
                string prefabPath = Folder + "/" + description.Monster + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null) prefab = CreatePrefab(model, description, prefabPath, controller);
                if (prefab == null) throw new InvalidOperationException("Не создан префаб " + prefabPath);
                configured.Add(new GameAssets.EnemyModel
                {
                    Monster = description.Monster,
                    Prefab = prefab,
                    Height = description.Height,
                    BodyWidth = description.BodyWidth,
                    Controller = controller,
                    IdleState = description.Idle.y > 0f ? "Idle" : "",
                    WalkState = description.Walk.y > 0f ? "Walk" : "",
                    // The rigs use procedural windups, strikes, and falls. Combat logic still controls timing.
                    AttackState = "",
                    DeathState = ""
                });
            }
            assets.EnemyModels = configured.ToArray();
        }

        static AnimatorController ConfigureAnimation(string path, Description description)
        {
            if (description.Idle.y <= 0f) return null;
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            var sourceClips = importer.defaultClipAnimations;
            // Many source FBXs export separate tracks for IK/control empties. Object_4
            // carries the baked skeleton used by the skinned mesh in every animated model.
            var source = sourceClips.FirstOrDefault(c => c.takeName.StartsWith("Object_4|", StringComparison.Ordinal));
            if (source == null && sourceClips.Length == 1) source = sourceClips[0];
            var clipAsset = AssetDatabase.LoadAllAssetRepresentationsAtPath(path).OfType<AnimationClip>().FirstOrDefault();
            if (source == null || clipAsset == null)
                throw new InvalidOperationException("Не удалось прочитать исходный клип " + path);

            float frameRate = clipAsset.frameRate;
            ModelImporterClipAnimation CreateClip(string name, Vector2 seconds)
            {
                return new ModelImporterClipAnimation
                {
                    name = name,
                    takeName = source.takeName,
                    firstFrame = Mathf.Clamp(source.firstFrame + seconds.x * frameRate, source.firstFrame, source.lastFrame - 1f),
                    lastFrame = Mathf.Min(source.firstFrame + seconds.y * frameRate, source.lastFrame),
                    loopTime = true,
                    loopPose = true,
                    lockRootPositionXZ = true,
                    lockRootHeightY = true,
                    lockRootRotation = true
                };
            }

            var clips = new List<ModelImporterClipAnimation> { CreateClip("Idle", description.Idle) };
            if (description.Walk.y > 0f) clips.Add(CreateClip("Walk", description.Walk));
            if (!Enumerable.SequenceEqual(importer.clipAnimations.Select(c => c.name), clips.Select(c => c.name)))
            {
                importer.clipAnimations = clips.ToArray();
                importer.SaveAndReimport();
            }

            string controllerPath = Folder + "/" + description.Monster + ".controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller != null) return controller;
            controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var stateMachine = controller.layers[0].stateMachine;
            var animationAssets = AssetDatabase.LoadAllAssetRepresentationsAtPath(path).OfType<AnimationClip>().ToArray();
            foreach (var clip in clips)
            {
                var animation = animationAssets.FirstOrDefault(c => c.name == clip.name);
                if (animation == null)
                    throw new InvalidOperationException("Не импортирован клип " + clip.name + " из " + path);
                stateMachine.AddState(clip.name).motion = animation;
            }
            return controller;
        }

        static GameObject CreatePrefab(GameObject model, Description description, string path, AnimatorController controller)
        {
            var root = new GameObject(description.Monster.ToString());
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                var rig = root.AddComponent<EnemyVisualRig>();
                var bones = visual.GetComponentsInChildren<Transform>(true);
                Transform Find(string name) => Array.Find(bones, bone => bone.name == name);
                rig.LeftArm = Find(description.Bones[0]);
                rig.RightArm = Find(description.Bones[1]);
                rig.LeftForearm = Find(description.Bones[2]);
                rig.RightForearm = Find(description.Bones[3]);
                rig.LeftThigh = Find(description.Bones[4]);
                rig.RightThigh = Find(description.Bones[5]);
                rig.LowerRestArms = description.LowerArms;
                if (rig.LeftArm == null || rig.RightArm == null || rig.LeftThigh == null || rig.RightThigh == null)
                    throw new InvalidOperationException("Не найдены кости анимации в " + model.name);
                var right = Vector3.ProjectOnPlane(rig.RightArm.position - rig.LeftArm.position, root.transform.up);
                if (right.sqrMagnitude > 0.00001f)
                    visual.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(right, Vector3.up)));

                foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true))
                {
                    bool modernWeapon = description.Monster == MonsterId.Cultist &&
                                        renderer.name.IndexOf("smgLow", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool duplicateBlade = description.Monster == MonsterId.Wight && renderer.name == "sword_sword_0";
                    if (modernWeapon || duplicateBlade) renderer.enabled = false;
                }

                var bounds = GetBounds(visual, includeSkinned: true);
                rig.AuthoringHeight = bounds.size.y;
                visual.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                if (rig.AuthoringHeight < 0.01f) throw new InvalidOperationException("Некорректный масштаб " + model.name);

                if (controller != null)
                {
                    rig.Animator = visual.GetComponent<Animator>();
                    if (rig.Animator == null) rig.Animator = visual.AddComponent<Animator>();
                    rig.Animator.runtimeAnimatorController = controller;
                    rig.Animator.applyRootMotion = false;
                    rig.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }

                if (description.Weapon != null)
                {
                    var hand = Find(description.Bones[6]);
                    if (hand == null) throw new InvalidOperationException("Не найдена кость хвата в " + model.name);
                    AttachWeapon(description, root.transform, rig, hand);
                }

                FitBody(root, description.Monster, description.Height);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // Измеряем тело в игровой позе без оружия. Импортированные FBX используют
        // разные единицы и могут менять масштаб после инициализации Animator.
        static void FitBody(GameObject root, MonsterId id, float targetHeight)
        {
            if (id != MonsterId.Skeleton && id != MonsterId.CultFanatic && id != MonsterId.OgreZombie) return;
            var rig = root.GetComponent<EnemyVisualRig>();
            var sample = Object.Instantiate(root);
            var mesh = new Mesh();
            try
            {
                float scale = targetHeight / rig.AuthoringHeight;
                sample.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                sample.transform.localScale = Vector3.one * scale;
                var pose = sample.GetComponent<EnemyVisualRig>();
                if (pose.Animator != null)
                {
                    pose.Animator.Rebind();
                    pose.Animator.Play("Idle", 0, 0.2f);
                    pose.Animator.Update(0f);
                }
                pose.SetPose(pose.Animator != null, 0, 0, 0, 0, 0);
                Bounds? body = null;
                foreach (var skin in sample.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled) continue;
                    skin.BakeMesh(mesh);
                    foreach (var vertex in mesh.vertices)
                    {
                        var point = skin.transform.TransformPoint(vertex);
                        var bounds = body ?? new Bounds(point, Vector3.zero);
                        bounds.Encapsulate(point);
                        body = bounds;
                    }
                }
                if (!body.HasValue || body.Value.size.y < 0.001f)
                    throw new InvalidOperationException("Не удалось измерить тело " + id);
                var b = body.Value;
                var visual = root.transform.GetChild(0);
                visual.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z) / scale;
                PrefabUtility.RecordPrefabInstancePropertyModifications(visual);
                rig.AuthoringHeight = b.size.y / scale;
                var grip = root.GetComponentsInChildren<Transform>().First(t => t.name == "Weapon Grip");
                // Компенсируем масштаб тела, чтобы меч или дубина не росли вместе с ним.
                grip.localScale *= b.size.y / targetHeight;
                if (id == MonsterId.Skeleton || id == MonsterId.CultFanatic)
                {
                    // Отвести клинок от предплечья и компенсировать расширение силуэта.
                    grip.Rotate(48f, 0f, -23f, Space.Self);
                    grip.localScale *= 0.84f;
                }
            }
            finally
            {
                Object.DestroyImmediate(sample);
                Object.DestroyImmediate(mesh);
            }
        }

        static void AttachWeapon(Description description, Transform root, EnemyVisualRig rig, Transform hand)
        {
            var prefab = DarkFantasyModelImport.Prepare(Art + "/Equipment/" + description.Weapon + ".fbx");
            if (prefab == null) throw new InvalidOperationException("Не найдено оружие " + description.Weapon);
            var grip = new GameObject("Weapon Grip");
            grip.transform.SetParent(hand, false);
            var forearmDirection = (hand.position - rig.RightForearm.position).normalized;
            if (forearmDirection.sqrMagnitude < 0.1f) forearmDirection = -root.up;
            var facing = Vector3.ProjectOnPlane(root.forward, forearmDirection);
            if (facing.sqrMagnitude < 0.01f) facing = Vector3.ProjectOnPlane(root.up, forearmDirection);
            grip.transform.rotation = Quaternion.identity;

            var weapon = (GameObject)PrefabUtility.InstantiatePrefab(prefab, grip.transform);
            var bounds = GetBounds(weapon, includeSkinned: false);
            float length = bounds.size.y;
            if (length < 0.01f) throw new InvalidOperationException("Некорректный масштаб " + prefab.name);
            float desired = description.WeaponLength * rig.AuthoringHeight / description.Height;
            weapon.transform.localScale *= desired / length;
            grip.transform.rotation = Quaternion.LookRotation(facing, -forearmDirection);
            float gripFraction = description.Monster == MonsterId.Mordrein ? 0.51f : 0.10f;
            weapon.transform.position -= grip.transform.up * (desired * gripFraction);
            if (description.Monster == MonsterId.Wight) grip.transform.Rotate(90f, 0f, 0f, Space.Self);
        }

        static Bounds GetBounds(GameObject root, bool includeSkinned)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("В модели нет рендереров: " + root.name);
            bool empty = true;
            var result = new Bounds();
            var mesh = includeSkinned ? new Mesh() : null;
            try
            {
                foreach (var renderer in renderers)
                {
                    if (!renderer.enabled) continue;
                    if (mesh != null && renderer is SkinnedMeshRenderer skinned)
                    {
                        skinned.BakeMesh(mesh);
                        foreach (var vertex in mesh.vertices) Add(skinned.transform.TransformPoint(vertex));
                    }
                    else
                    {
                        Add(renderer.bounds.min);
                        Add(renderer.bounds.max);
                    }
                }
                if (empty) throw new InvalidOperationException("В модели нет геометрии: " + root.name);
                return result;
            }
            finally
            {
                if (mesh != null) Object.DestroyImmediate(mesh);
            }

            void Add(Vector3 position)
            {
                if (empty)
                {
                    result = new Bounds(position, Vector3.zero);
                    empty = false;
                }
                else result.Encapsulate(position);
            }
        }
    }
}
