using System.Collections.Generic;
using System.IO;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.ProBuilder;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Brawler.EditorTools
{
    /// <summary>Builds the Phase 0 test arena and the placeholder fighter prefab. Called by ProjectSetup.</summary>
    public static class Phase0SandboxBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Phase0_RagdollSandbox.unity";
        public const string FighterPrefabPath = "Assets/_Project/Prefabs/Fighters/PlaceholderFighter.prefab";
        internal const string InputActionsPath = "Assets/_Project/Input/BrawlerControls.inputactions";
        const string MeshFolder = "Assets/_Project/Art/Generated";
        const string PostProfilePath = "Assets/_Project/Settings/SandboxPostProcessing.asset";
        const string ReflectionPath = MeshFolder + "/StudioReflection.asset";

        const float FloorSize = 24f;
        internal static readonly Color Backdrop = new Color(0.115f, 0.108f, 0.105f);

        static int groundLayer, propsLayer;
        static Transform arena; // parent of everything Cube, Block and Ramp create

        public static void Build(MuscleProfileLibrarySO library)
        {
            Prepare();

            // The scene comes first: the fighter is assembled in it before it becomes a prefab.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject prefab = BuildFighterPrefab(library);
            BuildArena();
            BuildLighting();

            // Facing the camera. The 60-second test walks along the fighter's own forward axis, which stays clear.
            var fighter = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            fighter.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 180f, 0f));
            var controller = fighter.GetComponent<ActiveRagdollController>();
            BuildCamera(fighter.GetComponent<RagdollRig>().Bone(BoneId.Hips));
            BuildTools(controller);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save " + ScenePath);
        }

        /// <summary>Folders and layers. Phase1SandboxBuilder shares it and the other internal helpers.</summary>
        internal static void Prepare()
        {
            foreach (string path in new[] { ScenePath, FighterPrefabPath, MeshFolder + "/x", PostProfilePath })
                Directory.CreateDirectory(Path.GetDirectoryName(path));
            AssetDatabase.Refresh();
            groundLayer = Mathf.Max(0, LayerMask.NameToLayer("Ground"));
            propsLayer = Mathf.Max(0, LayerMask.NameToLayer("Props"));
        }

        /// <summary>Starts a new arena object that the shape helpers put their results under.</summary>
        internal static Transform NewArena() => arena = new GameObject("Arena").transform;

        // ---------------------------------------------------------------- Fighter

        internal static GameObject BuildFighterPrefab(MuscleProfileLibrarySO library)
        {
            GameObject fighter = RagdollRigFactory.Build(Vector3.zero, Quaternion.identity, library, true);
            fighter.name = "PlaceholderFighter";

            // Saved meshes make the prefab visible outside Play mode and cost nothing at startup.
            // If they are ever deleted, FighterVisuals generates them again on Awake.
            var eyes = new Mesh[3];
            foreach (EyeState state in System.Enum.GetValues(typeof(EyeState)))
                eyes[(int)state] = SaveMesh(FighterMeshBuilder.GetEyeMesh(state));
            Material skin = SandboxMaterials.Rubber("Fighter_Tangerine", FighterPalette.Tangerine);
            fighter.GetComponent<FighterVisuals>().UseAssets(SaveMesh(FighterMeshBuilder.GetBodyMesh()), eyes,
                new[] { skin, SandboxMaterials.FighterCream }, new[] { SandboxMaterials.EyeWhite, SandboxMaterials.EyeDark });

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(fighter, FighterPrefabPath);
            Object.DestroyImmediate(fighter);
            return prefab;
        }

        /// <summary>Saves a copy. An existing asset is updated in place, so references to it survive.</summary>
        static Mesh SaveMesh(Mesh source)
        {
            string path = MeshFolder + "/" + source.name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(source, existing);
                return existing;
            }
            Mesh copy = Object.Instantiate(source);
            copy.name = source.name;
            AssetDatabase.CreateAsset(copy, path);
            return copy;
        }

        // ---------------------------------------------------------------- Arena

        /// <summary>
        /// Layout seen from the camera (at -Z): stairs up to a ledge on the left, a ramp up to a platform on the right,
        /// loose blocks in the front corners. The middle, |x| under 4.5 m, is flat and empty.
        /// </summary>
        static void BuildArena()
        {
            NewArena();
            Cube("Floor", V(0f, -0.25f, 0f), V(FloorSize, 0.5f, FloorSize), SandboxMaterials.Concrete);

            // Glowing curb: marks the edge and stops fighters from rolling off.
            const float curb = 0.3f, half = FloorSize / 2f;
            Cube("Curb Front", V(0f, 0.2f, -half - curb / 2f), V(FloorSize + 2f * curb, 0.4f, curb), SandboxMaterials.Hazard);
            Cube("Curb Back", V(0f, 0.2f, half + curb / 2f), V(FloorSize + 2f * curb, 0.4f, curb), SandboxMaterials.Hazard);
            Cube("Curb Left", V(-half - curb / 2f, 0.2f, 0f), V(curb, 0.4f, FloorSize), SandboxMaterials.Hazard);
            Cube("Curb Right", V(half + curb / 2f, 0.2f, 0f), V(curb, 0.4f, FloorSize), SandboxMaterials.Hazard);

            // Six low steps, then the ledge.
            float[] rises = { 0.10f, 0.12f, 0.13f, 0.15f, 0.15f, 0.15f };
            const float tread = 0.55f, depth = 3f, featureZ = 3f;
            float top = 0f, x = -5f;
            for (int i = 0; i < rises.Length - 1; i++)
            {
                top += rises[i];
                Cube("Step " + (i + 1), V(x - tread / 2f, top / 2f, featureZ), V(tread, top, depth), SandboxMaterials.Wood);
                x -= tread;
            }
            top += rises[rises.Length - 1]; // 0.8 m
            Cube("Ledge", V(x - 1.5f, top / 2f, featureZ), V(3f, top, depth), SandboxMaterials.Concrete);
            Cube("Ledge Lip", V(x - 1.5f, top - 0.04f, featureZ - depth / 2f - 0.02f), V(3f, 0.08f, 0.04f), SandboxMaterials.Hazard);

            // Ramp at 20 degrees up to a platform of the same height.
            float length = top / Mathf.Tan(20f * Mathf.Deg2Rad);
            Ramp("Ramp 20 deg", V(5f, 0f, featureZ), length, top, depth);
            Cube("Ramp Platform", V(5f + length + 1.25f, top / 2f, featureZ), V(2.5f, top, depth), SandboxMaterials.Metal);

            Block("Wooden Crate", V(-6f, 0.35f, -4.5f), V(0.7f, 0.7f, 0.7f), 12f, SandboxMaterials.Wood);
            Block("Metal Block", V(6.2f, 0.25f, -4f), V(0.9f, 0.5f, 0.6f), 30f, SandboxMaterials.Metal);
            Block("Hazard Block", V(7.8f, 0.2f, -5.5f), V(0.4f, 0.4f, 0.4f), 5f, SandboxMaterials.Hazard);
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        internal static GameObject Cube(string name, Vector3 center, Vector3 size, Material material)
        {
            ProBuilderMesh mesh = ShapeGenerator.GenerateCube(PivotLocation.Center, size);
            GameObject go = Finish(mesh, name, center, material, groundLayer);
            var box = go.AddComponent<BoxCollider>(); // cheaper and smoother to slide on than a mesh collider
            box.center = Vector3.zero;
            box.size = size;
            return go;
        }

        static void Block(string name, Vector3 center, Vector3 size, float mass, Material material)
        {
            GameObject go = Cube(name, center, size, material);
            go.layer = propsLayer;
            var body = go.AddComponent<Rigidbody>();
            body.mass = mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        /// <summary>Wedge that rises towards +X. The position is the middle of its low edge.</summary>
        static void Ramp(string name, Vector3 position, float length, float height, float depth)
        {
            float z = depth / 2f;
            Vector3 a = V(0f, 0f, -z), b = V(0f, 0f, z), c = V(length, 0f, -z), d = V(length, 0f, z), e = V(length, height, -z), f = V(length, height, z);
            var points = new List<Vector3>();
            var faces = new List<Face>();
            void Add(params Vector3[] corners) // clockwise seen from outside
            {
                int first = points.Count;
                points.AddRange(corners);
                faces.Add(new Face(corners.Length == 4
                    ? new[] { first, first + 1, first + 2, first, first + 2, first + 3 }
                    : new[] { first, first + 1, first + 2 }));
            }
            Add(a, b, f, e); // slope
            Add(c, e, f, d); // back
            Add(a, c, d, b); // bottom
            Add(a, e, c);    // sides
            Add(b, d, f);

            GameObject go = Finish(ProBuilderMesh.Create(points, faces), name, position, SandboxMaterials.Metal, groundLayer);
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            collider.convex = true;
        }

        internal static GameObject Finish(ProBuilderMesh mesh, string name, Vector3 position, Material material, int layer)
        {
            GameObject go = mesh.gameObject;
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(arena, false);
            go.transform.localPosition = position;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            mesh.ToMesh();
            mesh.Refresh();
            UnityEditor.ProBuilder.EditorMeshUtility.Optimize(mesh);
            return go;
        }

        // ---------------------------------------------------------------- Lighting

        internal static void BuildLighting()
        {
            var lighting = new GameObject("Lighting").transform;
            Light key = DirectionalLight("Key Light (warm)", lighting, Quaternion.Euler(48f, 38f, 0f), new Color(1f, 0.90f, 0.76f), 1.7f);
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.85f;
            // Shines from behind the arena towards the camera and draws a cool edge around the fighters.
            DirectionalLight("Rim Light (cool)", lighting, Quaternion.Euler(28f, 205f, 0f), new Color(0.55f, 0.75f, 1f), 1.4f);

            RenderSettings.sun = key;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.46f, 0.55f);
            RenderSettings.ambientEquatorColor = new Color(0.36f, 0.33f, 0.32f);
            RenderSettings.ambientGroundColor = new Color(0.20f, 0.16f, 0.13f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = StudioReflection();
            RenderSettings.reflectionIntensity = 0.8f;
            // Fades the arena into the backdrop.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Backdrop;
            RenderSettings.fogStartDistance = 14f;
            RenderSettings.fogEndDistance = 38f;

            var volume = new GameObject("Post Processing").AddComponent<Volume>();
            volume.transform.SetParent(lighting, false);
            volume.isGlobal = true;
            volume.sharedProfile = PostProfile();
        }

        static Light DirectionalLight(string name, Transform parent, Quaternion rotation, Color color, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.rotation = rotation;
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.GetUniversalAdditionalLightData();
            return light;
        }

        static VolumeProfile PostProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProfilePath);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, PostProfilePath);

            Effect<Tonemapping>(profile).mode.Override(TonemappingMode.Neutral);
            var colours = Effect<ColorAdjustments>(profile);
            colours.postExposure.Override(0.1f);
            colours.contrast.Override(8f);
            colours.saturation.Override(12f);
            var bloom = Effect<Bloom>(profile);
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.6f);
            var vignette = Effect<Vignette>(profile);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.5f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        /// <summary>Volume effects must be stored inside the profile asset, otherwise they are lost on reload.</summary>
        static T Effect<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var effect = profile.Add<T>();
            effect.name = typeof(T).Name;
            effect.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(effect, profile);
            return effect;
        }

        /// <summary>A small gradient cubemap with a soft overhead glow. Needs no baking, unlike a skybox reflection.</summary>
        static Cubemap StudioReflection()
        {
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(ReflectionPath);
            if (cube != null) return cube;
            const int size = 64;
            cube = new Cubemap(size, TextureFormat.RGBAHalf, true) { name = "StudioReflection" };
            Color ground = new Color(0.10f, 0.08f, 0.07f), horizon = new Color(0.30f, 0.28f, 0.28f), sky = new Color(0.36f, 0.42f, 0.54f);
            Vector3 softbox = V(-0.4f, 0.8f, -0.45f).normalized;
            for (int mip = 0; mip < cube.mipmapCount; mip++)
            {
                int width = Mathf.Max(1, size >> mip);
                // Rougher surfaces read higher mips, so the glow spreads and dims there.
                float sharpness = Mathf.Max(1.5f, 24f / (1 << mip)), strength = 1.6f / (1f + mip * 0.6f);
                var pixels = new Color[width * width];
                for (int face = 0; face < 6; face++)
                {
                    for (int y = 0; y < width; y++)
                        for (int x = 0; x < width; x++)
                        {
                            Vector3 d = CubeDirection((CubemapFace)face, (x + 0.5f) / width * 2f - 1f, 1f - (y + 0.5f) / width * 2f);
                            Color c = d.y < 0f ? Color.Lerp(horizon, ground, Mathf.Sqrt(-d.y)) : Color.Lerp(horizon, sky, Mathf.Sqrt(d.y));
                            float glow = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(d, softbox)), sharpness) * strength;
                            c += new Color(1f, 0.92f, 0.8f) * glow;
                            c.a = 1f;
                            pixels[y * width + x] = c;
                        }
                    cube.SetPixels(pixels, (CubemapFace)face, mip);
                }
            }
            cube.Apply(false);
            AssetDatabase.CreateAsset(cube, ReflectionPath);
            return cube;
        }

        static Vector3 CubeDirection(CubemapFace face, float u, float v)
        {
            switch (face)
            {
                case CubemapFace.PositiveX: return V(1f, v, -u).normalized;
                case CubemapFace.NegativeX: return V(-1f, v, u).normalized;
                case CubemapFace.PositiveY: return V(u, 1f, -v).normalized;
                case CubemapFace.NegativeY: return V(u, -1f, v).normalized;
                case CubemapFace.PositiveZ: return V(u, v, 1f).normalized;
                default: return V(-u, v, -1f).normalized;
            }
        }

        // ---------------------------------------------------------------- Camera and tools

        static void BuildCamera(Transform hips)
        {
            var follower = new GameObject("Camera Target").AddComponent<CameraTargetFollower>();
            follower.Source = hips;
            follower.Snap();

            var offset = new Vector3(0f, 2.1f, -6.2f);
            CinemachineCamera virtualCamera = CreateCameras("Fighter Camera", follower.transform.position + offset, Quaternion.LookRotation(-offset));
            virtualCamera.Follow = follower.transform;
            virtualCamera.LookAt = follower.transform;

            var follow = virtualCamera.gameObject.AddComponent<CinemachineFollow>();
            follow.FollowOffset = offset;
            follow.TrackerSettings.PositionDamping = new Vector3(0.4f, 0.6f, 0.4f);
            var composer = virtualCamera.gameObject.AddComponent<CinemachineRotationComposer>();
            composer.Damping = new Vector2(0.6f, 0.6f);
        }

        /// <summary>Main camera with a Cinemachine brain, plus one virtual camera without any behaviour yet.</summary>
        internal static CinemachineCamera CreateCameras(string name, Vector3 position, Quaternion rotation)
        {
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraObject.transform.SetPositionAndRotation(position, rotation);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Backdrop;
            cameraObject.AddComponent<AudioListener>();
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            var brain = cameraObject.AddComponent<CinemachineBrain>();
            // The bodies are interpolated, so their smooth position exists per frame, not per physics step.
            brain.UpdateMethod = CinemachineBrain.UpdateMethods.LateUpdate;
            brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;

            var virtualCamera = new GameObject(name).AddComponent<CinemachineCamera>();
            virtualCamera.transform.SetPositionAndRotation(position, rotation);
            LensSettings lens = LensSettings.Default;
            lens.FieldOfView = 38f;
            lens.NearClipPlane = 0.1f;
            lens.FarClipPlane = 100f;
            virtualCamera.Lens = lens;
            return virtualCamera;
        }

        static void BuildTools(ActiveRagdollController fighter)
        {
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (actions == null) Debug.LogWarning("Input actions not found at " + InputActionsPath + ". Assign them on Sandbox Tools.");

            var tools = new GameObject("Sandbox Tools");
            var input = tools.AddComponent<FighterInputReader>();
            input.fighter = fighter;
            input.actions = actions;
            input.view = Camera.main.transform;
            var tester = tools.AddComponent<SandboxTester>();
            tester.fighter = fighter;
            tester.actions = actions;
            new GameObject("Stability HUD").AddComponent<StabilityHUD>().fighter = fighter;
        }
    }
}
