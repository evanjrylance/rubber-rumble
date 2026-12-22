using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Brawler
{
    /// <summary>The toy fight club behind the menu: a small round ring with three fighters, or one on a turntable.</summary>
    [DisallowMultipleComponent]
    sealed class MenuStage : MonoBehaviour
    {
        const int Characters = 10;
        const float TurnSpeed = 14f, SoloSize = 1.25f;

        // The menu covers the left half, so the action is on the right.
        static readonly Vector3 Center = new Vector3(1.35f, 0f, 0f), Eye = new Vector3(0f, 1.35f, -6.2f), LookAt = new Vector3(0f, 0.82f, 0f);
        static readonly Vector3[] Places = { new Vector3(-0.72f, 0f, 0.35f), new Vector3(0.1f, 0f, -0.35f), new Vector3(0.95f, 0f, 0.3f) };
        static readonly float[] Turns = { 160f, 184f, 208f };

        readonly Transform[] group = new Transform[3];
        Transform table, solo, mystery;
        CharacterId? shown;
        bool showsSolo;
        float bounce, turn;

        public Camera Camera { get; private set; }

        public static MenuStage Create()
        {
            var stage = new GameObject("Menu Stage").AddComponent<MenuStage>();
            stage.Build();
            return stage;
        }

        void Build()
        {
            var eye = new GameObject("Main Camera") { tag = "MainCamera" };
            eye.transform.SetParent(transform, false);
            eye.transform.SetPositionAndRotation(Eye, Quaternion.LookRotation(LookAt - Eye));
            Camera = eye.AddComponent<Camera>();
            Camera.fieldOfView = 32f;
            Camera.nearClipPlane = 0.1f;
            Camera.farClipPlane = 40f;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = UiKit.PlumDark;
            Camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            eye.AddComponent<AudioListener>();

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ToyMaterials.Rgb(0x6A5490);
            RenderSettings.fog = false;
            Light("Key", LightType.Directional, new Vector3(42f, -32f, 0f), ToyMaterials.Rgb(0xFFE2B8), 1.5f, true);
            Light("Rim", LightType.Directional, new Vector3(25f, 152f, 0f), ToyMaterials.Rgb(0x8FB4FF), 1.1f, false);

            ToyShapes.Decoration(PrimitiveType.Cube, "Floor", transform, new Vector3(0f, -0.55f, 4f), new Vector3(30f, 0.3f, 18f), "purple");
            ToyShapes.Decoration(PrimitiveType.Cube, "Wall", transform, new Vector3(0f, 4f, 7f), new Vector3(30f, 12f, 0.4f), "purple");
            for (int i = 0; i < 7; i++) // big soft dots on the wall
                ToyShapes.Decoration(PrimitiveType.Sphere, "Dot", transform, new Vector3(-5.4f + i * 1.9f, 1.1f + i % 2 * 1.7f, 6.8f), new Vector3(1f, 1f, 0.12f), i % 3 == 0 ? "pink" : i % 3 == 1 ? "orange" : "teal");

            ToyShapes.Decoration(PrimitiveType.Cylinder, "Base", transform, Center + new Vector3(0f, -0.28f, 0f), new Vector3(4f, 0.14f, 4f), "red");
            ToyShapes.Decoration(PrimitiveType.Cylinder, "Trim", transform, Center + new Vector3(0f, -0.1f, 0f), new Vector3(3.8f, 0.05f, 3.8f), "yellow");
            table = new GameObject("Table").transform;
            table.SetParent(transform, false);
            table.localPosition = Center;
            ToyShapes.Decoration(PrimitiveType.Cylinder, "Canvas", table, new Vector3(0f, -0.04f, 0f), new Vector3(3.6f, 0.04f, 3.6f), "canvas");
            for (int i = 0; i < 3; i++) // posts and ropes behind the fighters
            {
                Vector3 post = Center + Quaternion.Euler(0f, -55f + i * 55f, 0f) * new Vector3(0f, 0.45f, 1.72f);
                ToyShapes.Decoration(PrimitiveType.Cylinder, "Post", transform, post, new Vector3(0.16f, 0.52f, 0.16f), "blue");
                ToyShapes.Decoration(PrimitiveType.Sphere, "Knob", transform, post + new Vector3(0f, 0.56f, 0f), Vector3.one * 0.26f, "yellow");
            }
            for (int i = 0; i < 2; i++)
                for (int r = 0; r < 2; r++)
                {
                    Vector3 a = Center + Quaternion.Euler(0f, -55f + i * 55f, 0f) * new Vector3(0f, 0.4f + r * 0.38f, 1.72f);
                    Vector3 b = Center + Quaternion.Euler(0f, i * 55f, 0f) * new Vector3(0f, 0.4f + r * 0.38f, 1.72f);
                    GameObject rope = ToyShapes.Decoration(PrimitiveType.Cylinder, "Rope", transform, (a + b) * 0.5f, new Vector3(0.07f, (a - b).magnitude * 0.5f, 0.07f), r == 0 ? "white" : "red");
                    rope.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
                }

            int first = Random.Range(0, Characters);
            for (int i = 0; i < group.Length; i++)
            {
                group[i] = CharacterPreview.CreateStatic((CharacterId)((first + i * 3) % Characters), table).transform;
                group[i].localPosition = Places[i];
                group[i].localRotation = Quaternion.Euler(0f, Turns[i], 0f);
            }
            GraphicsOptions.ApplyToCameras();
        }

        void Light(string name, LightType type, Vector3 angles, Color color, float intensity, bool shadows)
        {
            var lamp = new GameObject(name).AddComponent<Light>();
            lamp.transform.SetParent(transform, false);
            lamp.transform.localRotation = Quaternion.Euler(angles);
            lamp.type = type;
            lamp.color = color;
            lamp.intensity = intensity;
            lamp.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        }

        /// <summary>All three fighters, for the title page.</summary>
        public void ShowGroup()
        {
            showsSolo = false;
            Show();
        }

        /// <summary>One fighter on the turntable. Null = a surprise.</summary>
        public void ShowOne(CharacterId? character)
        {
            if (showsSolo && shown == character && (solo != null || mystery != null)) return;
            if (!showsSolo || shown != character || solo == null)
            {
                if (solo != null) Destroy(solo.gameObject);
                solo = null;
                if (character.HasValue)
                {
                    solo = CharacterPreview.CreateStatic(character.Value, table).transform;
                    solo.localScale = Vector3.one * SoloSize;
                }
                else if (mystery == null) mystery = MysteryBox();
            }
            shown = character;
            showsSolo = true;
            bounce = 1f;
            turn = 172f;
            Show();
        }

        void Show()
        {
            for (int i = 0; i < group.Length; i++) group[i].gameObject.SetActive(!showsSolo);
            if (solo != null) solo.gameObject.SetActive(showsSolo);
            if (mystery != null) mystery.gameObject.SetActive(showsSolo && !shown.HasValue);
        }

        Transform MysteryBox()
        {
            Transform box = new GameObject("Mystery").transform;
            box.SetParent(table, false);
            ToyShapes.Decoration(PrimitiveType.Cube, "Box", box, new Vector3(0f, 0.55f, 0f), Vector3.one * 1.1f, "blue");
            ToyShapes.Decoration(PrimitiveType.Cube, "Lid", box, new Vector3(0f, 1.15f, 0f), new Vector3(1.22f, 0.2f, 1.22f), "teal");
            ToyShapes.Decoration(PrimitiveType.Cube, "Ribbon", box, new Vector3(0f, 0.63f, 0f), new Vector3(0.24f, 1.27f, 1.25f), "yellow");
            ToyShapes.Decoration(PrimitiveType.Cube, "Ribbon", box, new Vector3(0f, 0.63f, 0f), new Vector3(1.25f, 1.265f, 0.24f), "yellow");
            ToyShapes.Decoration(PrimitiveType.Sphere, "Bow", box, new Vector3(-0.2f, 1.38f, 0f), new Vector3(0.42f, 0.28f, 0.24f), "yellow");
            ToyShapes.Decoration(PrimitiveType.Sphere, "Bow", box, new Vector3(0.2f, 1.38f, 0f), new Vector3(0.42f, 0.28f, 0.24f), "yellow");
            return box;
        }

        void Update()
        {
            if (!showsSolo) return;
            bounce = Mathf.MoveTowards(bounce, 0f, Time.unscaledDeltaTime * 1.8f);
            turn += TurnSpeed * Time.unscaledDeltaTime;
            Transform one = solo != null ? solo : mystery;
            if (one == null) return;
            one.localRotation = Quaternion.Euler(0f, turn, 0f);
            
            // A newcomer lands with a squash that wobbles out.
            float size = solo != null ? SoloSize : 1f, wave = Mathf.Sin(bounce * 14f) * 0.16f * bounce;
            one.localScale = new Vector3(size * (1f - wave * 0.6f), size * (1f + wave), size * (1f - wave * 0.6f));
        }
    }
}
