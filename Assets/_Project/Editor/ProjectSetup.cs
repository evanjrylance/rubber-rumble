using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Brawler.EditorTools
{
    /// <summary>
    /// One-shot project setup: render pipeline, physics settings, layers, materials, fighter prefab and sandbox scene.
    /// Runs by itself the first time the project is opened. Safe to run again: existing assets are reused.
    /// Headless: Unity -batchmode -projectPath . -executeMethod Brawler.EditorTools.ProjectSetup.RunBatch
    /// (leave out -quit: RunBatch exits by itself once the TextMeshPro import has finished).
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        const string SettingsFolder = "Assets/_Project/Settings";
        const string PipelinePath = SettingsFolder + "/BrawlerURP.asset";
        const string RendererPath = SettingsFolder + "/BrawlerURP_Renderer.asset";
        const string AttemptedKey = "Brawler.ProjectSetup.Attempted";
        const string TmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        static readonly string[] TmpPackagePaths =
        {
            "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage",
            "Packages/com.unity.textmeshpro/Package Resources/TMP Essential Resources.unitypackage"
        };
        static readonly string[] Layers = { "FighterSelf", "Ground", "Props" };

        // ---------------------------------------------------------------- Entry points

        static ProjectSetup()
        {
            if (Application.isBatchMode || File.Exists(Phase0SandboxBuilder.ScenePath)) return;
            if (SessionState.GetBool(AttemptedKey, false)) return; // one automatic attempt per editor session
            EditorApplication.update += RunWhenIdle;
        }

        static void RunWhenIdle()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= RunWhenIdle;
            SessionState.SetBool(AttemptedKey, true);
            if (AnyUnsavedScene())
            {
                Debug.LogWarning("The sandbox scene has not been created yet because the open scene has unsaved changes. Save it, then choose Brawler > Setup Project.");
                return;
            }
            Run(buildScene: true);
        }

        [MenuItem("Brawler/Setup Project", priority = 0)]
        static void RunFromMenu()
        {
            bool build = !File.Exists(Phase0SandboxBuilder.ScenePath) || EditorUtility.DisplayDialog("Setup Project",
                "The Phase 0 sandbox scene and the placeholder fighter prefab already exist. Rebuild them? Changes you made to them will be lost.",
                "Rebuild", "Keep Them");
            if (build && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Run(build);
        }

        /// <summary>For -executeMethod. Keeps an existing scene and sets the process exit code.</summary>
        public static void RunBatch()
        {
            try
            {
                bool importing = Run(!File.Exists(Phase0SandboxBuilder.ScenePath));
                if (!importing) { EditorApplication.Exit(0); return; }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
                return;
            }

            // Package imports finish on a later editor update.
            double deadline = EditorApplication.timeSinceStartup + 180;
            EditorApplication.update += () =>
            {
                if (File.Exists(TmpSettingsPath) && !EditorApplication.isUpdating) { AssetDatabase.SaveAssets(); EditorApplication.Exit(0); }
                else if (EditorApplication.timeSinceStartup > deadline) { Debug.LogError("The TextMeshPro Essential Resources import timed out."); EditorApplication.Exit(1); }
            };
        }

        /// <summary>Returns true when the TextMeshPro import is still running in the background.</summary>
        static bool Run(bool buildScene)
        {
            Directory.CreateDirectory(SettingsFolder);
            AssetDatabase.Refresh();

            bool restartNeeded = ConfigurePlayer();
            ConfigurePhysics();
            ConfigureLayers();
            ConfigurePipeline();
            bool importing = ImportTextMeshProResources();
            MuscleProfileLibrarySO library = MuscleProfileAssetCreator.CreateOrLoadAll();
            SandboxMaterials.CreateOrLoadAll();
            if (buildScene) Phase0SandboxBuilder.Build(library);
            AddToBuildSettings(Phase0SandboxBuilder.ScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log("Brawler setup is complete. Open " + Phase0SandboxBuilder.ScenePath + " and press Play."
                + (restartNeeded ? " Restart the Unity editor first: input was switched to the Input System package." : ""));
            return importing;
        }

        // ---------------------------------------------------------------- Project settings

        /// <summary>Returns true when the input backend changed, which only takes effect after an editor restart.</summary>
        static bool ConfigurePlayer()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;

            const int inputSystemPackage = 1; // 0 = old Input Manager, 2 = both
            var settings = new SerializedObject(LoadSettings("ProjectSettings"));
            SerializedProperty handler = settings.FindProperty("activeInputHandler");
            if (handler == null || handler.intValue == inputSystemPackage) return false;
            handler.intValue = inputSystemPackage;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        static void ConfigurePhysics()
        {
            Time.fixedDeltaTime = 1f / 60f;
            Time.maximumDeltaTime = 0.1f; // at most six physics steps per frame after a hitch
            EditorUtility.SetDirty(LoadSettings("TimeManager"));

            Physics.gravity = new Vector3(0f, -9.81f, 0f);
            Physics.defaultSolverIterations = 12;
            Physics.defaultSolverVelocityIterations = 4;
            Physics.sleepThreshold = 0.005f;
            Physics.defaultContactOffset = 0.01f;
            Physics.bounceThreshold = 2f;
            EditorUtility.SetDirty(LoadSettings("DynamicsManager"));
        }

        static void ConfigureLayers()
        {
            var tagManager = new SerializedObject(LoadSettings("TagManager"));
            SerializedProperty layers = tagManager.FindProperty("layers");
            foreach (string layer in Layers)
            {
                if (LayerMask.NameToLayer(layer) >= 0) continue;
                int free = -1;
                for (int i = 8; i < layers.arraySize && free < 0; i++) // 0-7 belong to Unity
                    if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) free = i;
                if (free < 0) { Debug.LogError("No free layer slot for " + layer + ". Remove an unused layer and run Setup Project again."); continue; }
                layers.GetArrayElementAtIndex(free).stringValue = layer;
                tagManager.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static UnityEngine.Object LoadSettings(string name) =>
            AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/" + name + ".asset")[0];

        // ---------------------------------------------------------------- Render pipeline

        static void ConfigurePipeline()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(CreateRenderer());
                pipeline.supportsHDR = true;
                pipeline.msaaSampleCount = 4;
                pipeline.shadowDistance = 30f;
                pipeline.shadowCascadeCount = 2;
                pipeline.cascade2Split = 0.3f;
                pipeline.mainLightShadowmapResolution = 2048;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);

                // Read-only in the scripting API, so set the serialized fields.
                var serialized = new SerializedObject(pipeline);
                Set(serialized, "m_SoftShadowsSupported", p => p.boolValue = true);
                Set(serialized, "m_SoftShadowQuality", p => p.intValue = (int)SoftShadowQuality.High);
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            // Every quality level uses the same pipeline, so nothing changes when the level does.
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(current, false);
        }

        static UniversalRendererData CreateRenderer()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer != null) return renderer;

            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                UniversalRenderPipelineAsset.packagePath + "/Runtime/Data/PostProcessData.asset");
            AssetDatabase.CreateAsset(renderer, RendererPath);

            var occlusion = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            occlusion.name = nameof(ScreenSpaceAmbientOcclusion);
            AssetDatabase.AddObjectToAsset(occlusion, renderer);
            var settings = new SerializedObject(occlusion);
            Set(settings, "m_Settings.Intensity", p => p.floatValue = 0.8f);
            Set(settings, "m_Settings.Radius", p => p.floatValue = 0.18f);
            Set(settings, "m_Settings.DirectLightingStrength", p => p.floatValue = 0.15f);
            Set(settings, "m_Settings.Falloff", p => p.floatValue = 40f);
            settings.ApplyModifiedPropertiesWithoutUndo();

            // The renderer tracks its features by local file id as well as by reference.
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(occlusion, out _, out long fileId);
            var data = new SerializedObject(renderer);
            Set(data, "m_RendererFeatures", p => { p.arraySize = 1; p.GetArrayElementAtIndex(0).objectReferenceValue = occlusion; });
            Set(data, "m_RendererFeatureMap", p => { p.arraySize = 1; p.GetArrayElementAtIndex(0).longValue = fileId; });
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return renderer;
        }

        static void Set(SerializedObject target, string path, Action<SerializedProperty> apply)
        {
            SerializedProperty property = target.FindProperty(path);
            if (property != null) apply(property);
            else Debug.LogWarning("This URP version has no setting named " + path + ". Setup skipped it.");
        }

        // ---------------------------------------------------------------- Packages and build settings

        static bool ImportTextMeshProResources()
        {
            if (File.Exists(TmpSettingsPath)) return false;
            foreach (string path in TmpPackagePaths)
            {
                string fullPath = Path.GetFullPath(path); // resolves into the package cache
                if (!File.Exists(fullPath)) continue;
                AssetDatabase.ImportPackage(fullPath, false);
                return true;
            }
            Debug.LogWarning("TextMeshPro resources were not found. Use Window > TextMeshPro > Import TMP Essential Resources.");
            return false;
        }

        static void AddToBuildSettings(string scenePath)
        {
            if (!File.Exists(scenePath)) return;
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            if (Array.Exists(scenes, s => s.path == scenePath)) return;
            ArrayUtility.Insert(ref scenes, 0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes;
        }

        static bool AnyUnsavedScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return true;
            return false;
        }
    }
}
