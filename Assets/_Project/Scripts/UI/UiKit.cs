using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>
    /// The look of the interface in one place: colours, panels, type and layout helpers. Everything is built from code.
    /// Layouts are drawn for 1920 x 1080; other shapes only add space, so nothing is ever cut off.
    /// </summary>
    static class UiKit
    {
        public static readonly Vector2 Reference = new Vector2(1920f, 1080f);

        public static readonly Color Ink = ToyMaterials.Rgb(0x170B26);
        public static readonly Color PlumDark = ToyMaterials.Rgb(0x25123F);
        public static readonly Color Plum = ToyMaterials.Rgb(0x3A1D5E);
        public static readonly Color PlumLight = ToyMaterials.Rgb(0x57308A);
        public static readonly Color Lilac = ToyMaterials.Rgb(0xC9B3EA);
        public static readonly Color Cream = ToyMaterials.Rgb(0xFFF3DC);
        public static readonly Color Yellow = ToyMaterials.Rgb(0xFFC928);
        public static readonly Color Coral = ToyMaterials.Rgb(0xFF5A5F);
        public static readonly Color Teal = ToyMaterials.Rgb(0x2EC4B6);
        public static readonly Color Blue = ToyMaterials.Rgb(0x3A86FF);
        public static readonly Color Orange = ToyMaterials.Rgb(0xFB7A28);
        public static readonly Color Green = ToyMaterials.Rgb(0x4CC26A);

        public static readonly Vector2 Middle = new Vector2(0.5f, 0.5f), Left = new Vector2(0f, 0.5f), Right = new Vector2(1f, 0.5f),
            Top = new Vector2(0.5f, 1f), Bottom = new Vector2(0.5f, 0f), TopLeft = new Vector2(0f, 1f), TopRight = Vector2.one,
            BottomLeft = Vector2.zero, BottomRight = new Vector2(1f, 0f);

        static Material chunky;

        // ------------------------------------------------------------------ roots

        public static RectTransform Canvas(string name, Transform parent, int order)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            // TextMeshPro reads its scale and outline from these.
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Reference;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // the canvas is never smaller than the reference
            return (RectTransform)go.transform;
        }

        /// <summary>One event system per scene, driven by the Input System with its default menu actions.</summary>
        public static InputSystemUIInputModule EnsureEventSystem()
        {
            var events = Object.FindAnyObjectByType<EventSystem>();
            if (events == null) events = new GameObject("EventSystem").AddComponent<EventSystem>();
            if (!events.TryGetComponent(out InputSystemUIInputModule module)) module = events.gameObject.AddComponent<InputSystemUIInputModule>();
            if (module.actionsAsset == null) module.AssignDefaultActions();
            module.deselectOnBackgroundClick = false; // the selection stays visible
            return module;
        }

        // ------------------------------------------------------------------ layout

        public static RectTransform Empty(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        /// <summary>Fixed size, attached with its pivot to one point of the parent. Anchor and pivot are the same.</summary>
        public static T Place<T>(T element, Vector2 anchor, Vector2 position, Vector2 size) where T : Component =>
            Place(element, anchor, anchor, position, size);

        public static T Place<T>(T element, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size) where T : Component
        {
            var rect = (RectTransform)element.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return element;
        }

        /// <summary>Fills the parent, minus these margins.</summary>
        public static T Fill<T>(T element, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f) where T : Component
        {
            var rect = (RectTransform)element.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return element;
        }

        // ------------------------------------------------------------------ shapes

        public static Image Shape(string name, Transform parent, Sprite sprite, Color color)
        {
            var image = Empty(name, parent).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>A box with round corners.</summary>
        public static Image Box(string name, Transform parent, Color color, float radius)
        {
            Image image = Shape(name, parent, UiSprites.Round, color);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = UiSprites.CornerRadius / Mathf.Max(radius, 1f);
            return image;
        }

        /// <summary>A soft shadow around the whole parent, dropped a little.</summary>
        public static Image Shadow(Transform parent, float spread = 26f, float drop = 12f, float strength = 0.55f)
        {
            Image image = Shape("Shadow", parent, UiSprites.Shadow, Fade(Ink, strength));
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = UiSprites.CornerRadius / (spread * 2f);
            Fill(image, -spread, -spread - drop, -spread, -spread + drop);
            return image;
        }

        /// <summary>A thick toy plate: shadow, darker rim, face and a soft shine. Children go into the returned face.</summary>
        public static RectTransform Panel(string name, Transform parent, Color color, float radius = 36f, float thickness = 10f)
        {
            RectTransform root = Empty(name, parent);
            Shadow(root);
            Fill(Box("Rim", root, Darker(color, 0.55f), radius));
            return Fill(Box("Face", root, color, radius), 0f, thickness).rectTransform;
        }

        /// <summary>The root of something made with Panel, for placing it.</summary>
        public static RectTransform RootOf(RectTransform face) => (RectTransform)face.parent;

        /// <summary>A band of light over the upper half.</summary>
        public static Image Shine(Transform parent, float radius, float strength = 0.16f)
        {
            Image shine = Box("Shine", parent, new Color(1f, 1f, 1f, strength), radius);
            shine.rectTransform.anchorMin = new Vector2(0f, 0.52f);
            shine.rectTransform.anchorMax = Vector2.one;
            shine.rectTransform.offsetMin = new Vector2(6f, 0f);
            shine.rectTransform.offsetMax = new Vector2(-6f, -5f);
            return shine;
        }

        /// <summary>A flat, full-screen tint that also keeps the mouse away from what is behind it.</summary>
        public static Image Dim(Transform parent, float strength)
        {
            var image = Empty("Dim", parent).gameObject.AddComponent<Image>();
            image.color = Fade(Ink, strength);
            return Fill(image);
        }

        // ------------------------------------------------------------------ type

        /// <summary>Bold text on one line that shrinks to fit its box.</summary>
        public static TMP_Text Label(Transform parent, string text, float size, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center, bool outlined = false)
        {
            var label = Empty("Text", parent).gameObject.AddComponent<TextMeshProUGUI>();
            label.text = text;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = Mathf.Min(size, Mathf.Max(12f, size * 0.45f));
            label.enableAutoSizing = true;
            label.fontStyle = FontStyles.Bold;
            label.alignment = alignment;
            label.color = color;
            label.raycastTarget = false;
            label.richText = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            if (outlined && Chunky != null) label.fontSharedMaterial = Chunky;
            return label;
        }

        /// <summary>Text over several lines at a fixed size.</summary>
        public static TMP_Text Paragraph(Transform parent, string text, float size, Color color, TextAlignmentOptions alignment)
        {
            TMP_Text label = Label(parent, text, size, color, alignment);
            label.textWrappingMode = TextWrappingModes.Normal;
            return label;
        }

        /// <summary>
        /// The default font with a fat, dropped ink edge. Uses the underlay, because the Drop Shadow material of the
        /// TextMeshPro essentials keeps that shader variant in player builds.
        /// </summary>
        static Material Chunky
        {
            get
            {
                if (chunky != null) return chunky;
                TMP_FontAsset font = TMP_Settings.defaultFontAsset;
                if (font == null || font.material == null) return null; // essentials are not imported yet
                chunky = new Material(font.material) { name = "UI Chunky Text", hideFlags = HideFlags.DontSave };
                chunky.EnableKeyword("UNDERLAY_ON");
                chunky.SetColor("_UnderlayColor", Ink);
                chunky.SetFloat("_UnderlayOffsetX", 0f);
                chunky.SetFloat("_UnderlayOffsetY", -0.55f);
                chunky.SetFloat("_UnderlayDilate", 0.75f);
                chunky.SetFloat("_UnderlaySoftness", 0.05f);
                chunky.SetFloat("_FaceDilate", 0.12f);
                return chunky;
            }
        }

        /// <summary>A tilted name tag, for page titles.</summary>
        public static RectTransform Tag(Transform parent, string text, float size, Color color, float tilt = -2f)
        {
            RectTransform face = Panel(text + " Tag", parent, color, 26f, 8f);
            Shine(face, 9f);
            Fill(Label(face, text, size, TextOn(color)), 24f, 2f, 24f, 2f);
            RootOf(face).localRotation = Quaternion.Euler(0f, 0f, tilt);
            return RootOf(face);
        }

        // ------------------------------------------------------------------ colour

        public static Color Fade(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        public static Color Darker(Color color, float amount) => new Color(color.r * amount, color.g * amount, color.b * amount, color.a);

        /// <summary>Ink or cream, whichever reads better on this colour.</summary>
        public static Color TextOn(Color back) => back.r * 0.3f + back.g * 0.59f + back.b * 0.11f > 0.52f ? Ink : Cream;
    }
}
