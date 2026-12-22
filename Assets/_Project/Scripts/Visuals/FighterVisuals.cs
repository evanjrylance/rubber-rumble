using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Brawler
{
    public enum EyeState { Open, Squint, KO }

    /// <summary>
    /// The fighter's look: skinned body, face and colours. Sandbox prefabs carry saved meshes and materials;
    /// whatever is missing is generated on Awake, so fighters built from code look the same.
    /// </summary>
    [DisallowMultipleComponent]
    public class FighterVisuals : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] RagdollRig rig;
        [SerializeField] SkinnedMeshRenderer body;
        [SerializeField] MeshFilter eyes;
        [SerializeField] Color color = Color.white;

        [Header("Saved assets (generated when empty)")]
        [Tooltip("Slot 0: skin. Slot 1: mittens, boots and comb.")]
        [SerializeField] Material[] bodyMaterials = new Material[2];
        [Tooltip("Slot 0: eye white. Slot 1: pupil, lid and mouth.")]
        [SerializeField] Material[] eyeMaterials = new Material[2];
        [Tooltip("In EyeState order: Open, Squint, KO.")]
        [SerializeField] Mesh[] eyeMeshes = new Mesh[3];

        // Shared by every fighter that has no saved materials.
        static Material defaultCream, defaultWhite, defaultDark;

        ActiveRagdollController controller;
        Material ownSkin;
        EyeState eyeState;

        public Color Color => color;
        public EyeState Eyes => eyeState;

        /// <summary>Adds the body and face to a rig that is standing in its rest pose.</summary>
        public static FighterVisuals Attach(RagdollRig rig, Color color)
        {
            if (!rig.TryGetComponent(out FighterVisuals visuals)) visuals = rig.gameObject.AddComponent<FighterVisuals>();
            visuals.rig = rig;
            visuals.color = color;
            visuals.CreateRenderers();
            visuals.FillMissing();
            visuals.Subscribe();
            return visuals;
        }

        /// <summary>Editor setup: replaces generated content with saved assets, so a prefab can keep it.</summary>
        public void UseAssets(Mesh bodyMesh, Mesh[] eyeMeshes, Material[] bodyMaterials, Material[] eyeMaterials)
        {
            body.sharedMesh = bodyMesh;
            this.eyeMeshes = eyeMeshes;
            this.bodyMaterials = bodyMaterials;
            this.eyeMaterials = eyeMaterials;
            color = bodyMaterials[0].GetColor(BaseColorId);
            FillMissing();
        }

        /// <summary>Recolours this fighter only.</summary>
        public void SetColor(Color value)
        {
            color = value;
            if (ownSkin == null) ownSkin = bodyMaterials[0] != null ? new Material(bodyMaterials[0]) : CreateRubber("FighterSkin", value);
            ownSkin.SetColor(BaseColorId, value);
            body.sharedMaterials = new[] { ownSkin, body.sharedMaterials[1] };
        }

        public void SetEyes(EyeState state)
        {
            eyeState = state;
            Mesh saved = eyeMeshes[(int)state];
            eyes.sharedMesh = saved != null ? saved : FighterMeshBuilder.GetEyeMesh(state);
        }

        // ---------------------------------------------------------------- Lifecycle

        void Awake()
        {
            // Null while Attach is still wiring a freshly added component.
            if (body != null) FillMissing();
        }

        void OnEnable() => Subscribe();

        void OnDisable()
        {
            if (controller != null) controller.StateChanged -= OnStateChanged;
            controller = null;
        }

        void OnDestroy()
        {
            if (ownSkin == null) return;
            if (Application.isPlaying) Destroy(ownSkin);
            else DestroyImmediate(ownSkin);
        }

        void Subscribe()
        {
            if (controller != null || rig == null || !rig.TryGetComponent(out controller)) return;
            controller.StateChanged += OnStateChanged;
            OnStateChanged(controller.State, controller.State);
        }

        void OnStateChanged(RagdollState from, RagdollState to)
        {
            switch (to)
            {
                case RagdollState.KnockedDown: SetEyes(EyeState.KO); break;
                case RagdollState.Staggered:
                case RagdollState.GettingUp: SetEyes(EyeState.Squint); break;
                default: SetEyes(EyeState.Open); break;
            }
        }

        // ---------------------------------------------------------------- Construction

        void CreateRenderers()
        {
            if (body == null)
            {
                var go = new GameObject("Body");
                go.transform.SetParent(rig.transform, false);
                body = go.AddComponent<SkinnedMeshRenderer>();
                var bones = new Transform[Bones.Count];
                foreach (BoneId bone in Bones.All) bones[(int)bone] = rig.Bone(bone);
                body.bones = bones;
                body.rootBone = bones[(int)BoneId.Hips];
                body.quality = SkinQuality.Bone4;
                // A fixed box around the hips that holds any pose. Cheaper than updateWhenOffscreen.
                body.localBounds = new Bounds(Vector3.zero, Vector3.one * 2.6f);
            }
            if (eyes == null)
            {
                var go = new GameObject("Face");
                go.transform.SetParent(rig.Bone(BoneId.Head), false);
                eyes = go.AddComponent<MeshFilter>();
                go.AddComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        void FillMissing()
        {
            if (body.sharedMesh == null) body.sharedMesh = FighterMeshBuilder.GetBodyMesh();

            Material skin = bodyMaterials[0];
            if (skin == null) skin = ownSkin != null ? ownSkin : ownSkin = CreateRubber("FighterSkin", color);
            Material cream = bodyMaterials[1];
            if (cream == null) cream = defaultCream != null ? defaultCream : defaultCream = CreateRubber("FighterCream", FighterPalette.Cream);
            body.sharedMaterials = new[] { skin, cream };

            Material white = eyeMaterials[0], dark = eyeMaterials[1];
            if (white == null) white = defaultWhite != null ? defaultWhite : defaultWhite = CreateGloss("EyeWhite", FighterPalette.EyeWhite);
            if (dark == null) dark = defaultDark != null ? defaultDark : defaultDark = CreateGloss("EyeDark", FighterPalette.EyeDark);
            eyes.GetComponent<MeshRenderer>().sharedMaterials = new[] { white, dark };
            SetEyes(eyeState);
        }

        // ---------------------------------------------------------------- Materials

        const float GrainStrength = 0.35f;
        static Texture2D defaultGrain;

        /// <summary>Soft matte rubber: roughness 0.55 with a very fine grain that breaks up the highlight.</summary>
        static Material CreateRubber(string name, Color color)
        {
            if (defaultGrain == null)
            {
                const int size = 128;
                defaultGrain = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "RubberGrain", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
                defaultGrain.SetPixels32(CreateGrainPixels(size));
                defaultGrain.Apply(true, true);
            }
            Material material = CreateLit(name);
            ConfigureRubber(material, color, defaultGrain);
            return material;
        }

        static Material CreateGloss(string name, Color color)
        {
            Material material = CreateLit(name);
            ConfigureGloss(material, color);
            return material;
        }

        static Material CreateLit(string name)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            // Only reached before URP is set up, or in a build that never referenced the Lit shader.
            if (shader == null) shader = Shader.Find("Standard");
            return new Material(shader) { name = name };
        }

        public static void ConfigureRubber(Material material, Color color, Texture grain)
        {
            material.SetColor(BaseColorId, color);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.45f);
            material.SetTexture("_BumpMap", grain);
            material.SetFloat("_BumpScale", GrainStrength);
            material.EnableKeyword("_NORMALMAP");
        }

        public static void ConfigureGloss(Material material, Color color)
        {
            material.SetColor(BaseColorId, color);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.7f);
        }

        /// <summary>Tileable tangent-space normal map of soft random bumps, about 3 mm wide on the body.</summary>
        public static Color32[] CreateGrainPixels(int size)
        {
            var random = new System.Random(7);
            var noise = new float[size * size];
            for (int i = 0; i < noise.Length; i++) noise[i] = (float)random.NextDouble();

            var height = new float[noise.Length];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float sum = 0f;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                            sum += noise[(y + dy + size) % size * size + (x + dx + size) % size] * (2 - Math.Abs(dx)) * (2 - Math.Abs(dy));
                    height[y * size + x] = sum / 16f;
                }

            var pixels = new Color32[noise.Length];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = height[y * size + (x + size - 1) % size] - height[y * size + (x + 1) % size];
                    float dy = height[(y + size - 1) % size * size + x] - height[(y + 1) % size * size + x];
                    Vector3 n = new Vector3(dx * 2f, dy * 2f, 1f).normalized;
                    pixels[y * size + x] = new Color32((byte)(n.x * 127.5f + 127.5f), (byte)(n.y * 127.5f + 127.5f), (byte)(n.z * 127.5f + 127.5f), 255);
                }
            return pixels;
        }
    }
}
