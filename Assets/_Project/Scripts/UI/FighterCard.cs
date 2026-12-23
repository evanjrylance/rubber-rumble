using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>One fighter at the bottom of the screen: face, big damage number, health, stocks or wins, knockout timer.</summary>
    sealed class FighterCard
    {
        public const float Width = 316f, Height = 172f;
        const float InfoLeft = 116f, InfoWidth = 188f;
        const float WorstDamage = 160f; // the number is fully red from here

        readonly MatchEntrant entrant;
        readonly bool stocks;
        readonly UiMotion card, number;
        readonly FaceBadge face;
        readonly TMP_Text percent, pillText, stampText;
        readonly RectTransform healthFill, staminaFill;
        readonly Image healthImage;
        readonly GameObject pill, stamp;
        readonly Image[] pips;

        int shownDamage = -1, shownPips = -1, shownTenths = -1;
        float shownHealth = -1f, shownStamina = -1f;
        bool shownKO, shownAway;

        public RectTransform Root { get; }

        public FighterCard(Transform parent, MatchEntrant entrant, MatchSetup setup)
        {
            this.entrant = entrant;
            stocks = setup.Mode == MatchMode.Stocks;
            Root = UiKit.Empty(entrant.Name, parent);
            UiKit.Shadow(Root, 20f, 8f);
            if (entrant.IsPlayer) UiKit.Fill(UiKit.Box("You", Root, UiKit.Yellow, 34f), -6f, -6f, -6f, -6f);
            UiKit.Fill(UiKit.Box("Rim", Root, UiKit.Darker(entrant.Color, 0.6f), 28f));
            RectTransform plate = UiKit.Fill(UiKit.Box("Plate", Root, UiKit.PlumDark, 28f), 0f, 8f).rectTransform;

            // Name strip in the fighter's colour
            RectTransform strip = UiKit.Box("Name", plate, entrant.Color, 19f).rectTransform;
            strip.anchorMin = Vector2.zero;
            strip.anchorMax = UiKit.BottomRight;
            strip.offsetMin = new Vector2(6f, 6f);
            strip.offsetMax = new Vector2(-6f, 44f);
            int slots = Mathf.Clamp(stocks ? setup.Stocks : setup.RoundsToWin, 1, 5);
            float pipSpace = slots * 22f + 14f;
            TMP_Text name = UiKit.Label(strip, TouchInput.IsActive && entrant.IsPlayer ? "YOU" : entrant.Name, TouchInput.IsActive ? 34f : 24f, UiKit.TextOn(entrant.Color), TextAlignmentOptions.Left);
            UiKit.Fill(name, 16f, 0f, pipSpace);
            pips = new Image[slots];
            for (int i = 0; i < slots; i++)
            {
                pips[i] = UiKit.Shape("Pip", strip, stocks ? UiSprites.Round : UiSprites.Star, UiKit.Ink);
                float size = stocks ? 16f : 22f;
                UiKit.Place(pips[i], UiKit.Right, UiKit.Middle, new Vector2(-20f - (slots - 1 - i) * 22f, 0f), new Vector2(size, size));
            }

            percent = UiKit.Label(plate, "0%", 68f, UiKit.Cream, TextAlignmentOptions.Center, true);
            UiKit.Place(percent, UiKit.BottomLeft, new Vector2(InfoLeft, 78f), new Vector2(InfoWidth + 4f, 84f));
            percent.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 2f);
            number = UiMotion.On(percent).TiltTo(2f, true);

            float healthBottom = entrant.IsPlayer ? 64f : 56f;
            healthFill = Bar(plate, healthBottom, 14f, UiKit.Green, out healthImage);
            if (entrant.IsPlayer) staminaFill = Bar(plate, 51f, 8f, UiKit.Yellow, out _);

            Image back = UiKit.Box("KO", plate, UiKit.Coral, 16f);
            UiKit.Place(back, UiKit.BottomLeft, new Vector2(InfoLeft, 48f), new Vector2(InfoWidth, 34f));
            pill = back.gameObject;
            pillText = UiKit.Fill(UiKit.Label(back.transform, "", 25f, UiKit.Ink), 8f, 0f, 8f);
            pill.SetActive(false);

            face = new FaceBadge(plate, entrant.Color);
            UiKit.Place(face.Rect, UiKit.BottomLeft, UiKit.Middle, new Vector2(60f, 101f), new Vector2(98f, 98f));
            face.Rect.localRotation = Quaternion.Euler(0f, 0f, 6f);

            stampText = UiKit.Label(Root, "OUT", 84f, UiKit.Coral, TextAlignmentOptions.Center, true);
            UiKit.Place(stampText, UiKit.Middle, new Vector2(0f, 14f), new Vector2(Width, 100f));
            stampText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 10f);
            stamp = stampText.gameObject;
            stamp.SetActive(false);
            card = UiMotion.On(Root);
        }

        static RectTransform Bar(RectTransform plate, float bottom, float height, Color color, out Image fill)
        {
            Image track = UiKit.Box("Bar", plate, UiKit.Ink, height * 0.5f);
            UiKit.Place(track, UiKit.BottomLeft, new Vector2(InfoLeft, bottom), new Vector2(InfoWidth, height));
            fill = UiKit.Fill(UiKit.Box("Fill", track.transform, color, height * 0.5f));
            return fill.rectTransform;
        }

        public void Place(float x, float wait)
        {
            bool top = TouchInput.IsActive; // thumbs cover the lower edge of a phone
            UiKit.Place(Root, top ? UiKit.Top : UiKit.Bottom, new Vector2(x, top ? 0f : 24f), new Vector2(Width, Height));
            card.Home = Root.anchoredPosition;
            card.SlideFrom(new Vector2(0f, top ? 300f : -260f), wait);
        }

        public void Cheer()
        {
            card.Punch(1f);
            card.Wobble(160f);
        }

        /// <summary>Once per frame. Touches only what changed.</summary>
        public void Refresh()
        {
            ShowPips(stocks ? entrant.StocksLeft : entrant.RoundWins);
            bool present = entrant.Fighter != null && entrant.Fighter.Health != null;
            bool away = !present || entrant.IsOut || !entrant.IsInArena;
            if (away != shownAway)
            {
                shownAway = away;
                stamp.SetActive(away);
                if (away)
                {
                    bool gone = !present || entrant.IsOut;
                    stampText.text = gone ? "OUT" : "OOPS!";
                    UiMotion.On(stampText).TiltTo(10f, true).Pop();
                    card.Shake(14f);
                }
                card.ScaleTo(away ? 0.92f : 1f);
                percent.enabled = !away;
            }
            if (!present) return;

            HealthStaminaController health = entrant.Fighter.Health;
            bool ko = health.IsKO && !away;
            if (ko != shownKO)
            {
                shownKO = ko;
                shownTenths = -1;
                pill.SetActive(ko);
                if (ko) card.Shake(10f);
            }
            face.KnockedOut = ko || away;
            if (ko)
            {
                int tenths = Mathf.CeilToInt(health.KOTimeLeft * 10f);
                if (tenths != shownTenths)
                {
                    shownTenths = tenths;
                    pillText.SetText("K.O.  {0:1} s", tenths * 0.1f);
                }
            }

            int damage = Mathf.RoundToInt(health.DamageTaken);
            if (damage != shownDamage)
            {
                int gained = damage - Mathf.Max(shownDamage, 0);
                shownDamage = damage;
                percent.SetText("{0:0}%", damage);
                percent.color = Tone(damage / WorstDamage);
                if (gained > 0)
                {
                    number.Punch(Mathf.Clamp(gained * 0.06f, 0.25f, 1.4f));
                    number.Shake(Mathf.Clamp(gained * 0.7f, 3f, 16f));
                }
            }

            float maxHealth = health.Settings != null ? health.Settings.MaxHealth : 100f;
            if (Fill(healthFill, ref shownHealth, health.Health / maxHealth))
                healthImage.color = Color.Lerp(UiKit.Coral, UiKit.Green, Mathf.InverseLerp(0.15f, 0.6f, shownHealth));
            if (staminaFill != null) Fill(staminaFill, ref shownStamina, health.Stamina / (health.Settings != null ? health.Settings.MaxStamina : 100f));
        }

        void ShowPips(int count)
        {
            if (count == shownPips) return;
            bool gained = shownPips >= 0 && count > shownPips;
            shownPips = count;
            bool light = UiKit.TextOn(entrant.Color) == UiKit.Ink;
            for (int i = 0; i < pips.Length; i++) pips[i].color = i >= count ? UiKit.Fade(UiKit.Ink, light ? 0.18f : 0.4f) : light ? UiKit.Ink : UiKit.Yellow;
            if (gained && count <= pips.Length) UiMotion.On(pips[count - 1]).Pop();
        }

        static bool Fill(RectTransform fill, ref float shown, float part)
        {
            part = Mathf.Clamp01(part);
            if (Mathf.Abs(shown - part) < 0.002f && (part > 0f || shown == 0f)) return false;
            shown = part;
            fill.anchorMax = new Vector2(part, 1f);
            return true;
        }

        /// <summary>White, yellow, orange, red as the damage grows.</summary>
        static Color Tone(float t)
        {
            if (t < 0.25f) return Color.Lerp(UiKit.Cream, UiKit.Yellow, t * 4f);
            if (t < 0.6f) return Color.Lerp(UiKit.Yellow, UiKit.Orange, (t - 0.25f) / 0.35f);
            return Color.Lerp(UiKit.Orange, Red, (t - 0.6f) / 0.4f);
        }

        static readonly Color Red = ToyMaterials.Rgb(0xFF2E3E);
    }
}
