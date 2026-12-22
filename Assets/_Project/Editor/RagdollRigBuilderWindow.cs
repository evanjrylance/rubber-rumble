using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Brawler.EditorTools
{
    /// <summary>
    /// Brawler/Ragdoll Rig Builder. Turns a 12-bone FBX, or the built-in placeholder, into a playable fighter
    /// in the open scene and saves it as a prefab.
    /// </summary>
    public class RagdollRigBuilderWindow : EditorWindow
    {
        const string PrefabFolder = "Assets/_Project/Prefabs/Fighters";

        GameObject skeleton;
        MuscleProfileLibrarySO library;
        bool helperBall = true;
        bool savePrefab = true;
        string fighterName = "Fighter_Placeholder";

        [MenuItem("Brawler/Ragdoll Rig Builder")]
        static void Open() => GetWindow<RagdollRigBuilderWindow>("Ragdoll Rig Builder").minSize = new Vector2(360f, 260f);

        void OnEnable()
        {
            if (library == null) library = FindLibrary();
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("1. Drop in your fighter FBX, or leave it empty for the placeholder.\n2. Press Build.", MessageType.Info);

            EditorGUI.BeginChangeCheck();
            skeleton = (GameObject)EditorGUILayout.ObjectField(
                new GUIContent("Fighter FBX", "Model with the 12 bones from Hips to Shin_R. Empty = placeholder."), skeleton, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck()) fighterName = skeleton != null ? skeleton.name : "Fighter_Placeholder";

            library = (MuscleProfileLibrarySO)EditorGUILayout.ObjectField(
                new GUIContent("Muscle Library", "The six muscle profiles this fighter uses."), library, typeof(MuscleProfileLibrarySO), false);
            helperBall = EditorGUILayout.Toggle(
                new GUIContent("Helper Ball", "Invisible ball under the hips that carries the weight. Leave on for stable walking."), helperBall);
            savePrefab = EditorGUILayout.Toggle(new GUIContent("Save Prefab", "Saves to " + PrefabFolder), savePrefab);
            fighterName = EditorGUILayout.TextField("Name", fighterName);

            string problem = Validate();
            if (problem != null) EditorGUILayout.HelpBox(problem, MessageType.Error);
            else if (library == null)
                EditorGUILayout.HelpBox("No Muscle Library: the fighter will use the built-in default muscles.", MessageType.Warning);

            using (new EditorGUI.DisabledScope(problem != null || EditorApplication.isPlaying))
            {
                if (GUILayout.Button("Build Fighter", GUILayout.Height(32f))) Build();
            }
        }

        string Validate()
        {
            if (string.IsNullOrWhiteSpace(fighterName) || fighterName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return "Give the fighter a valid name.";
            if (skeleton == null) return null;

            Transform[] bones = FindBones(skeleton.transform, out string missing);
            if (missing.Length > 0) return "The model is missing these bones: " + missing;
            if (RestPosition(skeleton.transform, bones, BoneId.Hips).y < 0.05f)
                return "The hips are at floor level. Export the model with its feet at height 0.";
            if (RestPosition(skeleton.transform, bones, BoneId.UpperArm_L).x > 0f)
                return "The model faces the wrong way: its left arm must be on the negative X side.";
            return null;
        }

        void Build()
        {
            GameObject fighter = skeleton != null
                ? BuildFromSkeleton(skeleton, library, helperBall)
                : RagdollRigFactory.Build(Vector3.zero, Quaternion.identity, library, true, null, helperBall);
            fighter.name = fighterName;
            Undo.RegisterCreatedObjectUndo(fighter, "Build Fighter");

            if (savePrefab) SavePrefab(fighter);
            Selection.activeGameObject = fighter;
            SceneView.lastActiveSceneView?.FrameSelected();
        }

        /// <summary>
        /// Builds physics bones at the model's joints, then hangs each model bone under its physics bone.
        /// The skin follows whatever rest rotation the exporter gave the model bones.
        /// </summary>
        public static GameObject BuildFromSkeleton(GameObject model, MuscleProfileLibrarySO library, bool helperBall)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            if (instance == null) instance = Instantiate(model);
            if (PrefabUtility.IsPartOfPrefabInstance(instance))
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.transform.position = Vector3.zero; // keep its rotation: some exporters put the axis fix there

            Transform[] bones = FindBones(instance.transform, out string missing);
            if (missing.Length > 0)
            {
                DestroyImmediate(instance);
                throw new System.ArgumentException("The model is missing these bones: " + missing);
            }

            var positions = new Vector3[Bones.Count];
            for (int i = 0; i < positions.Length; i++) positions[i] = RestPosition(instance.transform, bones, (BoneId)i);

            GameObject fighter = RagdollRigFactory.Build(Vector3.zero, Quaternion.identity, library, false, positions, helperBall);
            var rig = fighter.GetComponent<RagdollRig>();
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].SetParent(rig.Bone((BoneId)i), true);
                bones[i].name = "Skin_" + bones[i].name;
            }

            instance.name = "Model";
            instance.transform.SetParent(fighter.transform, true);
            foreach (Animator animator in instance.GetComponentsInChildren<Animator>()) DestroyImmediate(animator); // physics moves the bones
            foreach (SkinnedMeshRenderer skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
                skin.updateWhenOffscreen = true; // the body leaves its original bounds
            return fighter;
        }

        static Vector3 RestPosition(Transform root, Transform[] bones, BoneId bone) => bones[(int)bone].position - root.position;

        static Transform[] FindBones(Transform root, out string missing)
        {
            var found = new Transform[Bones.Count];
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (Bones.TryParse(t.name, out BoneId bone) && found[(int)bone] == null) found[(int)bone] = t;

            var names = new List<string>();
            for (int i = 0; i < found.Length; i++)
                if (found[i] == null) names.Add(Bones.Name((BoneId)i));
            missing = string.Join(", ", names);
            return found;
        }

        // ------------------------------------------------------------------ saving

        static void SavePrefab(GameObject fighter)
        {
            Directory.CreateDirectory(PrefabFolder);
            AssetDatabase.Refresh();
            string path = PrefabFolder + "/" + fighter.name + ".prefab";
            if (File.Exists(path) && !EditorUtility.DisplayDialog("Replace fighter?", path + " already exists.", "Replace", "Keep both"))
                path = AssetDatabase.GenerateUniqueAssetPath(path);

            SaveGeneratedParts(fighter, Path.ChangeExtension(path, null) + "_Parts.asset");
            PrefabUtility.SaveAsPrefabAssetAndConnect(fighter, path, InteractionMode.UserAction);
            Debug.Log("Saved fighter prefab: " + path, AssetDatabase.LoadMainAssetAtPath(path));
        }

        /// <summary>A prefab can only point at assets, so meshes, materials and textures made in code are saved beside it.</summary>
        static void SaveGeneratedParts(GameObject fighter, string path)
        {
            var parts = new List<Object>();
            void Collect(Object part)
            {
                if (part != null && !AssetDatabase.Contains(part) && !parts.Contains(part)) parts.Add(part);
            }

            foreach (MeshFilter filter in fighter.GetComponentsInChildren<MeshFilter>(true)) Collect(filter.sharedMesh);
            foreach (SkinnedMeshRenderer skin in fighter.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Collect(skin.sharedMesh);
            foreach (Renderer renderer in fighter.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null) continue;
                    foreach (int id in material.GetTexturePropertyNameIDs()) Collect(material.GetTexture(id));
                    Collect(material);
                }
            }
            if (parts.Count == 0) return;

            AssetDatabase.DeleteAsset(path);
            for (int i = 0; i < parts.Count; i++)
            {
                parts[i].hideFlags = HideFlags.None;
                if (i == 0) AssetDatabase.CreateAsset(parts[i], path);
                else AssetDatabase.AddObjectToAsset(parts[i], path);
            }
            AssetDatabase.SaveAssets();
        }

        static MuscleProfileLibrarySO FindLibrary()
        {
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(MuscleProfileLibrarySO));
            return guids.Length > 0
                ? AssetDatabase.LoadAssetAtPath<MuscleProfileLibrarySO>(AssetDatabase.GUIDToAssetPath(guids[0]))
                : null;
        }
    }
}
