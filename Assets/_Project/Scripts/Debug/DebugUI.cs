using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>Building blocks for the debug overlays. Everything is created from code, so scenes need no UI prefabs.</summary>
    static class DebugUI
    {
        public const float Margin = 24f, Gap = 12f;
        public static readonly Color PanelColor = new Color(0.12f, 0.13f, 0.2f, 0.8f);

        public static RectTransform Canvas(string name, Transform parent)
        {
            var canvas = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(parent, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return (RectTransform)canvas.transform;
        }

        /// <summary>
        /// Buttons along the bottom edge with a message line above them. They wrap onto extra rows in narrow windows.
        /// Returns the message text.
        /// </summary>
        public static TMP_Text ButtonBar(RectTransform canvas, string[] labels, UnityAction[] handlers)
        {
            if (Object.FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var bar = new GameObject("Bar", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var rect = (RectTransform)bar.transform;
            rect.SetParent(canvas, false);
            rect.anchorMin = rect.pivot = Vector2.zero;
            rect.anchorMax = new Vector2(1f, 0f);
            rect.offsetMin = new Vector2(Margin, Margin);
            rect.offsetMax = new Vector2(-Margin, Margin);
            bar.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var column = bar.GetComponent<VerticalLayoutGroup>();
            column.spacing = Gap;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandWidth = true;
            column.childForceExpandHeight = false;

            TMP_Text message = Text(rect, "", 30f, TextAlignmentOptions.BottomLeft);

            var grid = new GameObject("Buttons", typeof(RectTransform), typeof(GridLayoutGroup)).GetComponent<GridLayoutGroup>();
            grid.transform.SetParent(rect, false);
            grid.cellSize = new Vector2(230f, 72f);
            grid.spacing = new Vector2(Gap, Gap);
            for (int i = 0; i < labels.Length; i++)
            {
                var button = new GameObject(labels[i], typeof(RectTransform), typeof(Image), typeof(Button));
                button.transform.SetParent(grid.transform, false);
                button.GetComponent<Image>().color = PanelColor;
                button.GetComponent<Button>().onClick.AddListener(handlers[i]);
                // Unselectable, or the gamepad jump button would press the last clicked button again.
                button.GetComponent<Button>().navigation = new Navigation { mode = Navigation.Mode.None };
                Stretch(Text(button.transform, labels[i], 28f, TextAlignmentOptions.Center).rectTransform);
            }
            return message;
        }

        public static TMP_Text Text(Transform parent, string text, float size, TextAlignmentOptions alignment)
        {
            var label = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(parent, false);
            label.text = text;
            label.fontSize = size;
            label.alignment = alignment;
            label.raycastTarget = false;
            return label;
        }

        public static Image Box(string name, Transform parent, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Fills the parent.</summary>
        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        /// <summary>Full width of the parent minus padding, at a fixed distance from its top edge.</summary>
        public static void Row(RectTransform rect, float top, float height, float padding = 16f)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = rect.pivot = Vector2.one;
            rect.offsetMin = new Vector2(padding, -top - height);
            rect.offsetMax = new Vector2(-padding, -top);
        }
    }
}
