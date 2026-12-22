using System.IO;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace Brawler.EditorTools
{
    /// <summary>Builds the Phase 1 combat sandbox: a raised ring without walls, two fighters, HUD and camera. Called by ProjectSetup.</summary>
    public static class Phase1SandboxBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Phase1_CombatSandbox.unity";

        const float RingSize = 9f, RingHeight = 0.6f, EdgeRadius = 0.09f;
        const float FloorSize = 40f;

        static readonly Color CanvasColor = new Color(0.36f, 0.27f, 0.47f);  // muted plum: orange and blue both stand out
        static readonly Color SkirtColor = new Color(0.17f, 0.14f, 0.21f);
        static readonly Color MatColor = new Color(0.27f, 0.25f, 0.24f);
        static readonly Color EdgeGlow = new Color(1f, 0.72f, 0.25f);
        static readonly Color LampGlow = new Color(1f, 0.93f, 0.8f);

        static Transform arena;

        /// <summary>The shared materials must exist already (SandboxMaterials.CreateOrLoadAll).</summary>
        public static void Build(MuscleProfileLibrarySO library, StrikeLibrarySO strikes)
        {
            Phase0SandboxBuilder.Prepare();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Phase0SandboxBuilder.FighterPrefabPath);
            if (prefab == null) prefab = Phase0SandboxBuilder.BuildFighterPrefab(library);

            BuildRing();
            Phase0SandboxBuilder.BuildLighting();
            BuildFloodlights();

            FighterCombat player = PlaceFighter(prefab, "Player (Tangerine)", new Vector3(-1.1f, RingHeight, 0f), 90f, strikes);
            FighterCombat dummy = PlaceFighter(prefab, "Dummy (Cobalt Blue)", new Vector3(1.1f, RingHeight, 0f), -90f, strikes);
            Recolour(dummy, SandboxMaterials.Rubber("Fighter_CobaltBlue", FighterPalette.CobaltBlue), FighterPalette.CobaltBlue);

            PairCameraFramer framer = BuildCamera(HipsOf(player), HipsOf(dummy));
            BuildTools(player, dummy, framer);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save " + ScenePath);
        }

        static Transform HipsOf(FighterCombat fighter) => fighter.GetComponent<RagdollRig>().Bone(BoneId.Hips);

        // ---------------------------------------------------------------- Arena

        static void BuildRing()
        {
            arena = Phase0SandboxBuilder.NewArena();
            Material canvas = SandboxMaterials.Rubber("Ring_Canvas", CanvasColor);
            Material skirt = SandboxMaterials.Rubber("Ring_Skirt", SkirtColor);
            Material mat = SandboxMaterials.Rubber("Floor_Mat", MatColor);
            Material edge = Glowing("Ring_EdgeGlow", EdgeGlow, 2.2f);

            Phase0SandboxBuilder.Cube("Soft Floor", V(0f, -0.25f, 0f), V(FloorSize, 0.5f, FloorSize), mat);
            // One solid block. The skirt is only a slightly wider sleeve that hides its sides.
            Phase0SandboxBuilder.Cube("Ring", V(0f, RingHeight * 0.5f, 0f), V(RingSize, RingHeight, RingSize), canvas);
            float side = RingSize * 0.5f;
            const float skirtHeight = RingHeight - 2f * EdgeRadius;
            for (int i = 0; i < 4; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, 90f * i, 0f);
                GameObject panel = Decoration(PrimitiveType.Cube, "Skirt " + (i + 1), turn * V(0f, skirtHeight * 0.5f, side + 0.01f), skirt);
                panel.transform.rotation = turn;
                panel.transform.localScale = V(RingSize, skirtHeight, 0.02f);

                // A glowing tube along each edge, flush with the canvas so nobody trips over it. Balls round the corners.
                GameObject tube = Decoration(PrimitiveType.Cylinder, "Edge " + (i + 1), turn * V(0f, RingHeight - EdgeRadius, side), edge);
                tube.transform.rotation = turn * Quaternion.Euler(0f, 0f, 90f);
                tube.transform.localScale = V(EdgeRadius * 2f, side, EdgeRadius * 2f); // a cylinder is 2 units long
                GameObject corner = Decoration(PrimitiveType.Sphere, "Edge Corner " + (i + 1), turn * V(side, RingHeight - EdgeRadius, side), edge);
                corner.transform.localScale = Vector3.one * (EdgeRadius * 2f);

                BuildPost("Corner Post " + (i + 1), turn * V(side + 0.28f, 0f, side + 0.28f), edge);
            }
        }

        /// <summary>Solid, but outside the canvas: throws still go over the edge.</summary>
        static void BuildPost(string name, Vector3 foot, Material cap)
        {
            const float height = 1.35f, radius = 0.13f;
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // comes with a capsule collider
            Adopt(post, name, foot + Vector3.up * (height * 0.5f), SandboxMaterials.Metal);
            post.transform.localScale = V(radius * 2f, height * 0.5f, radius * 2f);
            GameObject ball = Decoration(PrimitiveType.Sphere, name + " Cap", foot + Vector3.up * height, cap);
            ball.transform.localScale = Vector3.one * (radius * 2.3f);
        }

        static void BuildFloodlights()
        {
            Material lamp = Glowing("Floodlight_Glow", LampGlow, 4f);
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -7.2f : 7.2f;
                Vector3 foot = V(x, 0f, 6.8f), head = foot + Vector3.up * 5f;
                Quaternion aim = Quaternion.LookRotation(V(0f, RingHeight, 0f) - head);
                GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Adopt(mast, "Floodlight Mast " + (i + 1), foot + Vector3.up * 2.5f, SandboxMaterials.Metal);
                mast.transform.localScale = V(0.16f, 2.5f, 0.16f);
                GameObject box = Decoration(PrimitiveType.Cube, "Floodlight Head " + (i + 1), head, SandboxMaterials.Metal);
                box.transform.rotation = aim;
                box.transform.localScale = V(1.3f, 0.7f, 0.25f);
                GameObject glass = Decoration(PrimitiveType.Cube, "Floodlight Glass " + (i + 1), head + aim * V(0f, 0f, 0.13f), lamp);
                glass.transform.rotation = aim;
                glass.transform.localScale = V(1.15f, 0.55f, 0.03f);

                var light = new GameObject("Floodlight " + (i + 1)).AddComponent<Light>();
                light.transform.SetParent(arena, false);
                light.transform.SetPositionAndRotation(head + aim * V(0f, 0f, 0.3f), aim);
                light.type = LightType.Spot;
                light.color = LampGlow;
                light.range = 18f;
                light.spotAngle = 62f;
                light.innerSpotAngle = 35f;
                light.intensity = 60f;
                light.shadows = LightShadows.None; // the key light already casts them
                light.GetUniversalAdditionalLightData();
            }
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>A primitive without a collider.</summary>
        static GameObject Decoration(PrimitiveType shape, string name, Vector3 position, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            Adopt(go, name, position, material);
            return go;
        }

        static void Adopt(GameObject go, string name, Vector3 position, Material material)
        {
            go.name = name;
            go.layer = Mathf.Max(0, LayerMask.NameToLayer("Ground"));
            go.transform.SetParent(arena, false);
            go.transform.localPosition = position;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>Saved emissive material. An existing one is left alone.</summary>
        static Material Glowing(string name, Color color, float strength)
        {
            Material material = SandboxMaterials.Rubber(name, color);
            if (material.IsKeywordEnabled("_EMISSION")) return material;
            material.SetColor("_EmissionColor", color * strength);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmission;
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---------------------------------------------------------------- Fighters

        static FighterCombat PlaceFighter(GameObject prefab, string name, Vector3 position, float yaw, StrikeLibrarySO strikes)
        {
            var fighter = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            fighter.name = name;
            fighter.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            // Attach would also start the fighter, which only makes sense in Play mode.
            var combat = fighter.AddComponent<FighterCombat>();
            combat.StrikeLibrary = strikes;
            EditorUtility.SetDirty(combat);
            return combat;
        }

        /// <summary>Gives one prefab instance its own saved skin. FighterVisuals and its renderer both keep a reference.</summary>
        static void Recolour(FighterCombat fighter, Material skin, Color color)
        {
            var visuals = new SerializedObject(fighter.GetComponent<FighterVisuals>());
            visuals.FindProperty("bodyMaterials").GetArrayElementAtIndex(0).objectReferenceValue = skin;
            visuals.FindProperty("color").colorValue = color;
            visuals.ApplyModifiedPropertiesWithoutUndo();

            var body = fighter.GetComponentInChildren<SkinnedMeshRenderer>();
            Material[] materials = body.sharedMaterials;
            materials[0] = skin;
            body.sharedMaterials = materials;
            PrefabUtility.RecordPrefabInstancePropertyModifications(body);
        }

        // ---------------------------------------------------------------- Camera and tools

        static PairCameraFramer BuildCamera(Transform first, Transform second)
        {
            var framer = new GameObject("Camera Target").AddComponent<PairCameraFramer>();
            var anchor = new GameObject("Camera Anchor").transform;
            framer.First = first;
            framer.Second = second;
            framer.Anchor = anchor;
            framer.Snap();

            CinemachineCamera pairCamera = Phase0SandboxBuilder.CreateCameras("Pair Camera", anchor.position,
                Quaternion.LookRotation(framer.transform.position - anchor.position));
            framer.View = Camera.main;
            framer.Snap();
            // The framer has already smoothed both points, so Cinemachine follows them without extra lag.
            pairCamera.Follow = anchor;
            pairCamera.LookAt = framer.transform;
            var follow = pairCamera.gameObject.AddComponent<CinemachineFollow>();
            follow.FollowOffset = Vector3.zero;
            follow.TrackerSettings.PositionDamping = Vector3.zero;
            pairCamera.gameObject.AddComponent<CinemachineRotationComposer>().Damping = Vector2.zero;
            return framer;
        }

        static void BuildTools(FighterCombat player, FighterCombat dummy, PairCameraFramer framer)
        {
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(Phase0SandboxBuilder.InputActionsPath);
            if (actions == null) Debug.LogWarning("Input actions not found at " + Phase0SandboxBuilder.InputActionsPath + ". Assign them on Sandbox Tools.");

            var tools = new GameObject("Sandbox Tools");
            var input = tools.AddComponent<PlayerInputDriver>();
            input.fighter = player.GetComponent<ActiveRagdollController>();
            input.combat = player;
            input.actions = actions;
            input.view = Camera.main.transform;

            var sparring = tools.AddComponent<SparringDummy>();
            sparring.fighter = dummy;
            sparring.opponent = player;

            var hud = new GameObject("Combat HUD").AddComponent<CombatHUD>();
            hud.player = player;
            hud.opponent = dummy;

            var sandbox = tools.AddComponent<CombatSandbox>();
            sandbox.player = player;
            sandbox.opponent = dummy;
            sandbox.dummy = sparring;
            sandbox.framer = framer;
        }
    }
}
