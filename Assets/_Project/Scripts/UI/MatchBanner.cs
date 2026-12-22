using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>The loud words in the middle of the screen: 3, 2, 1, FIGHT, round results, sudden death.</summary>
    sealed class MatchBanner
    {
        readonly UiMotion burst, bang, strip, title, line;
        readonly Image burstImage;
        readonly TMP_Text bangText, titleText, lineText;
        readonly Image upper, lower;
        float left;
        bool bigShown, stripShown;

        public MatchBanner(RectTransform canvas)
        {
            burstImage = UiKit.Shape("Burst", canvas, UiSprites.Burst, UiKit.Yellow);
            UiKit.Place(burstImage, UiKit.Middle, new Vector2(0f, 90f), new Vector2(460f, 460f));
            burst = UiMotion.On(burstImage);
            bangText = UiKit.Label(canvas, "", 300f, UiKit.Cream, TextAlignmentOptions.Center, true);
            UiKit.Place(bangText, UiKit.Middle, new Vector2(0f, 96f), new Vector2(1500f, 360f));
            bang = UiMotion.On(bangText);

            // The band is wider than any screen and slightly tilted.
            RectTransform band = UiKit.Empty("Band", canvas);
            band.anchorMin = UiKit.Left;
            band.anchorMax = UiKit.Right;
            band.offsetMin = new Vector2(-120f, 20f);
            band.offsetMax = new Vector2(120f, 260f);
            band.localRotation = Quaternion.Euler(0f, 0f, 1.5f);
            Flat(band, UiKit.Fade(UiKit.PlumDark, 0.94f), 0f, 1f, 14f);
            upper = Flat(band, UiKit.Yellow, 1f, 1f, 7f);
            lower = Flat(band, UiKit.Yellow, 0f, 0f, 7f);
            strip = UiMotion.On(band).TiltTo(1.5f, true);
            titleText = UiKit.Label(band, "", 116f, UiKit.Cream, TextAlignmentOptions.Center, true);
            UiKit.Place(titleText, UiKit.Middle, new Vector2(0f, 26f), new Vector2(1500f, 140f));
            title = UiMotion.On(titleText);
            lineText = UiKit.Label(band, "", 40f, UiKit.Lilac);
            UiKit.Place(lineText, UiKit.Middle, new Vector2(0f, -76f), new Vector2(1400f, 52f));
            line = UiMotion.On(lineText);
            burstImage.gameObject.SetActive(false);
            bangText.gameObject.SetActive(false);
            band.gameObject.SetActive(false);
        }

        static Image Flat(RectTransform band, Color color, float from, float to, float half)
        {
            var image = UiKit.Empty("Flat", band).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            image.rectTransform.anchorMin = new Vector2(0f, from);
            image.rectTransform.anchorMax = new Vector2(1f, to);
            image.rectTransform.offsetMin = new Vector2(0f, from == to ? -half : 0f);
            image.rectTransform.offsetMax = new Vector2(0f, from == to ? half : 0f);
            return image;
        }

        /// <summary>One short word or number on a comic burst.</summary>
        public void Bang(string text, Color color, float seconds, float size = 460f)
        {
            Hide(true);
            bigShown = true;
            left = seconds;
            bangText.gameObject.SetActive(true);
            burstImage.gameObject.SetActive(true);
            bangText.text = text;
            burstImage.color = color;
            burstImage.rectTransform.sizeDelta = new Vector2(size, Mathf.Min(size, 560f));
            bangText.rectTransform.sizeDelta = new Vector2(size * 0.72f, 360f); // longer words get smaller
            bang.SetAlpha(1f).Pop();
            burst.SetAlpha(1f).Pop();
            bang.Wobble(220f);
            burst.Wobble(-400f);
        }

        /// <summary>A band across the screen with a headline and a smaller line.</summary>
        public void Announce(string headline, string small, Color color, float seconds)
        {
            Hide(true);
            stripShown = true;
            left = seconds;
            strip.gameObject.SetActive(true);
            titleText.text = headline;
            titleText.color = Color.Lerp(color, Color.white, 0.2f);
            lineText.text = small;
            upper.color = lower.color = color;
            strip.SetAlpha(1f).SlideFrom(new Vector2(-2400f, 0f));
            title.Pop(0.12f);
            line.Pop(0.22f);
        }

        public void Hide(bool atOnce)
        {
            left = 0f;
            if (atOnce)
            {
                if (bigShown) SwitchOffBang();
                if (stripShown) SwitchOffStrip();
                return;
            }
            if (bigShown)
            {
                bang.FadeTo(0f, 0.2f);
                burst.FadeTo(0f, 0.2f);
            }
            if (stripShown) strip.FadeTo(0f, 0.25f);
        }

        void SwitchOffBang()
        {
            bigShown = false;
            bangText.gameObject.SetActive(false);
            burstImage.gameObject.SetActive(false);
        }

        void SwitchOffStrip()
        {
            stripShown = false;
            strip.gameObject.SetActive(false);
        }

        public void Tick(float dt)
        {
            if (left > 0f)
            {
                left -= dt;
                if (left <= 0f) Hide(false);
                return;
            }
            if (bigShown && burst.IsHidden) SwitchOffBang();
            if (stripShown && strip.IsHidden) SwitchOffStrip();
        }
    }
}
