using UnityEngine;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>A round toy face in the colour of a character: on fighter cards, edge arrows, the kill feed and the results.</summary>
    sealed class FaceBadge
    {
        readonly Image face;
        readonly Image[] pupils = new Image[2], crosses = new Image[2], eyes = new Image[2];
        bool knockedOut;

        public RectTransform Rect { get; }

        /// <summary>Place Rect afterwards; everything inside follows its size.</summary>
        public FaceBadge(Transform parent, Color color)
        {
            Image rim = UiKit.Shape("Badge", parent, UiSprites.Round, UiKit.Cream);
            Rect = rim.rectTransform;
            face = Part(Rect, UiSprites.Round, color, 0.5f, 0.5f, 0.86f, 0.86f);
            Part(Rect, UiSprites.Round, new Color(1f, 1f, 1f, 0.22f), 0.5f, 0.74f, 0.52f, 0.24f);
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? 0.35f : 0.65f;
                eyes[i] = Part(Rect, UiSprites.Round, UiKit.Cream, x, 0.5f, 0.25f, 0.33f);
                pupils[i] = Part(Rect, UiSprites.Round, UiKit.Ink, x + 0.025f, 0.48f, 0.12f, 0.17f);
                crosses[i] = Part(Rect, UiSprites.Cross, UiKit.Ink, x, 0.5f, 0.26f, 0.26f);
                crosses[i].enabled = false;
            }
        }

        static Image Part(RectTransform parent, Sprite sprite, Color color, float x, float y, float width, float height)
        {
            Image part = UiKit.Shape("Part", parent, sprite, color);
            part.rectTransform.anchorMin = new Vector2(x - width * 0.5f, y - height * 0.5f);
            part.rectTransform.anchorMax = new Vector2(x + width * 0.5f, y + height * 0.5f);
            part.rectTransform.offsetMin = part.rectTransform.offsetMax = Vector2.zero;
            return part;
        }

        public Color Color
        {
            set { if (face.color != value) face.color = value; }
        }

        /// <summary>Crosses for eyes.</summary>
        public bool KnockedOut
        {
            set
            {
                if (knockedOut == value) return;
                knockedOut = value;
                for (int i = 0; i < 2; i++)
                {
                    eyes[i].enabled = pupils[i].enabled = !value;
                    crosses[i].enabled = value;
                }
            }
        }
    }
}
