using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>Small readout in the top left corner. Builds its own canvas, so it only needs a fighter reference.</summary>
    [DisallowMultipleComponent]
    public class StabilityHUD : MonoBehaviour
    {
        public ActiveRagdollController fighter;
        [Tooltip("Seconds between text updates. Values are still sampled every physics step.")]
        [SerializeField, Range(0.05f, 1f)] float refreshSeconds = 0.2f;

        // Cached, because Enum.ToString allocates.
        static readonly string[] StateNames = System.Enum.GetNames(typeof(RagdollState));
        static readonly string[] ProfileNames = System.Enum.GetNames(typeof(MuscleProfileKind));

        GameObject canvas;
        TMP_Text numbers, mood;
        float timer, frameTime, peakAngle, peakJoint;
        int frames, shownState = -1, shownProfile = -1;

        void OnEnable()
        {
            if (fighter == null) fighter = FindFirstObjectByType<ActiveRagdollController>();
            if (canvas == null) Build();
            canvas.SetActive(true);
        }

        void OnDisable()
        {
            if (canvas != null) canvas.SetActive(false);
        }

        void FixedUpdate()
        {
            if (fighter == null) return;
            peakAngle = Mathf.Max(peakAngle, fighter.UprightAngle);
            peakJoint = Mathf.Max(peakJoint, fighter.PeakJointSpeed);
        }

        void Update()
        {
            timer += Time.unscaledDeltaTime;
            frameTime += Time.unscaledDeltaTime;
            frames++;
            if (timer < refreshSeconds || fighter == null) return;

            // SetText with numbers formats into TMP's own buffer without creating strings.
            float seconds = frameTime / frames;
            numbers.SetText("{0:0} FPS   {1:1} ms\nTilt {2:0}°   Joints {3:1} rad/s\nStable for {4:1} s",
                1f / Mathf.Max(seconds, 0.0001f), seconds * 1000f, peakAngle, peakJoint, fighter.StableTime);
            numbers.color = peakAngle < 35f ? Color.white : new Color(1f, 0.55f, 0.4f);

            int state = (int)fighter.State;
            int profile = fighter.ActiveProfile != null ? (int)fighter.ActiveProfile.Kind : -1;
            if (state != shownState || profile != shownProfile)
            {
                shownState = state;
                shownProfile = profile;
                mood.text = StateNames[state] + "  /  " + (profile >= 0 ? ProfileNames[profile] : "no profile");
            }

            timer = frameTime = peakAngle = peakJoint = 0f;
            frames = 0;
        }

        void Build()
        {
            canvas = new GameObject("StabilityHUDCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvas.transform.SetParent(transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            PlaceTopLeft(panel, canvas.transform, new Vector2(24f, -24f), new Vector2(460f, 180f));
            var image = panel.GetComponent<Image>();
            image.color = new Color(0.12f, 0.13f, 0.2f, 0.75f);
            image.raycastTarget = false;

            mood = AddText(panel.transform, new Vector2(20f, -14f), new Vector2(430f, 40f), 30f);
            mood.fontStyle = FontStyles.Bold;
            numbers = AddText(panel.transform, new Vector2(20f, -56f), new Vector2(430f, 120f), 28f);
        }

        static TMP_Text AddText(Transform parent, Vector2 position, Vector2 size, float fontSize)
        {
            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            PlaceTopLeft(text.gameObject, parent, position, size);
            text.fontSize = fontSize;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.raycastTarget = false;
            return text;
        }

        static void PlaceTopLeft(GameObject go, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
