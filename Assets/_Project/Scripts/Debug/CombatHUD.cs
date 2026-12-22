using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>Readout for two fighters in the top corners: health, stamina, grip, state, knockout timer, last hit.</summary>
    [DisallowMultipleComponent]
    public class CombatHUD : MonoBehaviour
    {
        const float PanelHeight = 262f, WidestPanel = 520f, HintHeight = 150f;

        public FighterCombat player, opponent;
        [SerializeField] string playerName = "Player", opponentName = "Dummy";
        [Tooltip("Seconds between text updates. The bars move every frame.")]
        [SerializeField, Range(0.05f, 1f)] float refreshSeconds = 0.15f;
        [SerializeField, TextArea(2, 6)] string controlsHint =
            "WASD move   Shift sprint   Space jump   LMB punch   RMB heavy punch   E kick   X headbutt   Q block   C dodge   " +
            "1 / 2 grab left / right   G lift\nHold both grabs and strike: knee.   Let go while lifting: throw.   Hold back and let go: suplex.";

        /// <summary>One fighter's panel.</summary>
        class Panel
        {
            public RectTransform Root;
            public TMP_Text State, Timer, Health, Stamina, Grip, LastHit;
            public RectTransform HealthFill, StaminaFill, GripFill;
            public string ShownState;
            public float ShownDamage = -1f, ShownSpeed = -1f, ShownHealth = -1f, ShownStamina = -1f, ShownGrip = -1f, ShownTimer = -1f;
        }

        // Cached, because Enum.ToString allocates.
        static readonly string[] BodyNames = System.Enum.GetNames(typeof(RagdollState));

        RectTransform canvas;
        Panel left, right;
        TMP_Text hint;
        float timer, laidOutWidth;

        /// <summary>Text under the panels, for example the key list.</summary>
        public string ControlsHint
        {
            get => controlsHint;
            set
            {
                controlsHint = value;
                if (hint != null) hint.text = value;
            }
        }

        void OnEnable()
        {
            if (canvas == null) Build();
            canvas.gameObject.SetActive(true);
            timer = 0f;
        }

        void OnDisable()
        {
            if (canvas != null) canvas.gameObject.SetActive(false);
        }

        void Update()
        {
            float width = canvas.rect.width;
            if (Mathf.Abs(width - laidOutWidth) > 0.5f) Layout(width);

            timer -= Time.unscaledDeltaTime;
            bool updateText = timer <= 0f;
            if (updateText) timer = refreshSeconds;
            Show(left, player, updateText);
            Show(right, opponent, updateText);
        }

        static void Show(Panel panel, FighterCombat fighter, bool updateText)
        {
            bool present = fighter != null && fighter.Controller != null;
            if (panel.Root.gameObject.activeSelf != present) panel.Root.gameObject.SetActive(present);
            if (!present) return;

            FighterState s = fighter.GetState();
            Fill(panel.HealthFill, s.Health, s.MaxHealth);
            Fill(panel.StaminaFill, s.Stamina, s.MaxStamina);
            Fill(panel.GripFill, s.Grip, s.MaxGrip);
            if (!updateText) return;

            string state = StateName(s);
            if (!ReferenceEquals(state, panel.ShownState)) panel.State.text = panel.ShownState = state;
            // SetText with numbers formats into TMP's own buffer without creating strings.
            if (Changed(ref panel.ShownHealth, s.Health)) panel.Health.SetText("HP {0:0}", s.Health);
            if (Changed(ref panel.ShownStamina, s.Stamina)) panel.Stamina.SetText("Stamina {0:0}", s.Stamina);
            if (Changed(ref panel.ShownGrip, s.Grip)) panel.Grip.SetText("Grip {0:0}", s.Grip);
            if (Changed(ref panel.ShownTimer, s.KOTimeLeft > 0f ? s.KOTimeLeft : -s.ProtectionLeft))
            {
                if (s.KOTimeLeft > 0f) panel.Timer.SetText("up in {0:1} s", s.KOTimeLeft);
                else if (s.ProtectionLeft > 0f) panel.Timer.SetText("protected {0:1} s", s.ProtectionLeft);
                else panel.Timer.SetText("");
            }
            // Both must be compared, so no short circuit here.
            if (Changed(ref panel.ShownDamage, s.LastDamageTaken) | Changed(ref panel.ShownSpeed, s.LastHitSpeed))
                panel.LastHit.SetText("Last hit {0:0} damage at {1:1} m/s", s.LastDamageTaken, s.LastHitSpeed);
        }

        static bool Changed(ref float shown, float value)
        {
            if (shown == value) return false;
            shown = value;
            return true;
        }

        static string StateName(in FighterState s)
        {
            if (s.KOTimeLeft > 0f) return "Knocked out";
            if (s.Lifting) return "Lifting";
            if (s.Clinching) return "Clinch";
            if (s.Attacking) return "Attacking";
            if (s.Dodging) return "Dodging";
            if (s.Blocking) return "Blocking";
            if (s.Grabbing) return "Grabbing";
            return s.Body == RagdollState.KO ? "Down" : BodyNames[(int)s.Body];
        }

        static void Fill(RectTransform fill, float value, float max)
        {
            float part = max > 0f ? Mathf.Clamp01(value / max) : 0f;
            if (Mathf.Abs(fill.anchorMax.x - part) > 0.001f) fill.anchorMax = new Vector2(part, 1f);
        }

        // ------------------------------------------------------------------ construction

        void Build()
        {
            canvas = DebugUI.Canvas("CombatHUDCanvas", transform);
            left = BuildPanel(playerName, 0f);
            right = BuildPanel(opponentName, 1f);
            hint = DebugUI.Text(canvas, controlsHint, 24f, TextAlignmentOptions.Top);
            Layout(canvas.rect.width);
        }

        /// <summary>The panels share the width and shrink in narrow windows. The hint wraps below them.</summary>
        void Layout(float width)
        {
            laidOutWidth = width;
            float panel = Mathf.Min(WidestPanel, (width - 3f * DebugUI.Margin) * 0.5f);
            left.Root.sizeDelta = right.Root.sizeDelta = new Vector2(Mathf.Max(panel, 0f), PanelHeight);

            // In wide windows there is room between the panels.
            float between = width - 2f * panel - 4f * DebugUI.Margin;
            bool beside = between > 600f;
            var rect = hint.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -DebugUI.Margin - (beside ? 0f : PanelHeight + DebugUI.Gap));
            rect.sizeDelta = new Vector2(beside ? between : width - 2f * DebugUI.Margin, HintHeight);
        }

        Panel BuildPanel(string title, float side)
        {
            var panel = new Panel { Root = DebugUI.Box(title + " Panel", canvas, DebugUI.PanelColor).rectTransform };
            panel.Root.anchorMin = panel.Root.anchorMax = panel.Root.pivot = new Vector2(side, 1f);
            panel.Root.anchoredPosition = new Vector2(side < 0.5f ? DebugUI.Margin : -DebugUI.Margin, -DebugUI.Margin);

            TMP_Text name = Line(panel, title, 12f, 36f, 30f, TextAlignmentOptions.Left);
            name.fontStyle = FontStyles.Bold;
            panel.State = Line(panel, "", 12f, 36f, 26f, TextAlignmentOptions.Right);
            panel.HealthFill = Bar(panel, 52f, new Color(0.88f, 0.25f, 0.24f), out panel.Health);
            panel.StaminaFill = Bar(panel, 94f, new Color(0.24f, 0.62f, 0.32f), out panel.Stamina);
            panel.GripFill = Bar(panel, 136f, new Color(0.25f, 0.47f, 0.85f), out panel.Grip);
            panel.LastHit = Line(panel, "No hit yet", 180f, 34f, 24f, TextAlignmentOptions.Left);
            panel.Timer = Line(panel, "", 216f, 34f, 24f, TextAlignmentOptions.Left);
            // "Nothing happened yet" equals the default values, so the first text stays until the first hit.
            panel.ShownDamage = panel.ShownSpeed = 0f;
            return panel;
        }

        static TMP_Text Line(Panel panel, string text, float top, float height, float size, TextAlignmentOptions alignment)
        {
            TMP_Text line = DebugUI.Text(panel.Root, text, size, alignment);
            DebugUI.Row(line.rectTransform, top, height);
            // Narrow panels get smaller text instead of a second line.
            line.enableAutoSizing = true;
            line.fontSizeMin = 14f;
            line.fontSizeMax = size;
            return line;
        }

        static RectTransform Bar(Panel panel, float top, Color color, out TMP_Text label)
        {
            Image back = DebugUI.Box("Bar", panel.Root, new Color(0f, 0f, 0f, 0.55f));
            DebugUI.Row(back.rectTransform, top, 34f);
            Image fill = DebugUI.Box("Fill", back.transform, color);
            DebugUI.Stretch(fill.rectTransform);
            label = DebugUI.Text(back.transform, "", 24f, TextAlignmentOptions.Left);
            DebugUI.Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(10f, 0f);
            return fill.rectTransform;
        }
    }
}
