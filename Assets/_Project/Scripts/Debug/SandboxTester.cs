using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>
    /// Sandbox keys and on-screen buttons: [K] knock down, [R] get up, [F] shove, [P] next muscle profile,
    /// [T] run the 60 s Phase 0 sign-off on the live fighter. Start it in the empty middle of the arena:
    /// it walks up to 9 m along the fighter's facing direction.
    /// </summary>
    [DefaultExecutionOrder(100)] // the sign-off measures after the fighter's own step
    [DisallowMultipleComponent]
    public class SandboxTester : MonoBehaviour
    {
        const string MapName = "Fighter";
        const int ProfileCount = 6;

        public ActiveRagdollController fighter;
        [Tooltip("Assets/_Project/Input/BrawlerControls. Empty = the asset used by the FighterInputReader in the scene.")]
        public InputActionAsset actions;
        [Tooltip("Strength of a debug shove (N·s). 50 N·s changes the speed of a 50 kg fighter by 1 m/s.")]
        [Range(20f, 500f)] public float shoveImpulse = 160f;
        [Tooltip("Length of the sign-off run (s).")]
        [Min(20f)] public float signOffSeconds = 60f;

        FighterInputReader reader;
        InputAction shove, knockdown, getUp, cycleProfile, signOff;
        TMP_Text status;
        GameObject canvas;
        Phase0Scenario scenario;
        int profileIndex = -1; // -1 = automatic
        int shoveCount, shownSecond = -1;

        /// <summary>The running sign-off, or null.</summary>
        public Phase0Scenario Scenario => scenario;

        void OnEnable()
        {
            if (fighter == null) fighter = FindFirstObjectByType<ActiveRagdollController>();
            if (reader == null) reader = FindFirstObjectByType<FighterInputReader>();
            if (actions == null && reader != null) actions = reader.actions;

            InputActionMap map = actions != null ? actions.FindActionMap(MapName) : null;
            if (map == null) Debug.LogWarning("SandboxTester has no BrawlerControls asset: only the on-screen buttons work.", this);
            else
            {
                shove = Bind(map, "DebugShove", OnShove);
                knockdown = Bind(map, "DebugKnockdown", OnKnockdown);
                getUp = Bind(map, "DebugGetUp", OnGetUp);
                cycleProfile = Bind(map, "DebugCycleProfile", OnCycleProfile);
                signOff = Bind(map, "DebugSignOff", OnSignOff);
            }
            if (canvas == null) BuildButtons();
            canvas.SetActive(true);
        }

        void OnDisable()
        {
            StopSignOff("Sign-off stopped");
            Unbind(shove, OnShove);
            Unbind(knockdown, OnKnockdown);
            Unbind(getUp, OnGetUp);
            Unbind(cycleProfile, OnCycleProfile);
            Unbind(signOff, OnSignOff);
            shove = knockdown = getUp = cycleProfile = signOff = null;
            if (canvas != null) canvas.SetActive(false);
        }

        static InputAction Bind(InputActionMap map, string name, System.Action<InputAction.CallbackContext> handler)
        {
            InputAction action = map.FindAction(name, true);
            action.performed += handler;
            action.Enable();
            return action;
        }

        static void Unbind(InputAction action, System.Action<InputAction.CallbackContext> handler)
        {
            if (action == null) return;
            action.performed -= handler;
            action.Disable();
        }

        void OnShove(InputAction.CallbackContext _) => Shove();
        void OnKnockdown(InputAction.CallbackContext _) => Knockdown();
        void OnGetUp(InputAction.CallbackContext _) => GetUp();
        void OnCycleProfile(InputAction.CallbackContext _) => CycleProfile();
        void OnSignOff(InputAction.CallbackContext _) => ToggleSignOff();

        // ------------------------------------------------------------------ actions, ignored while the sign-off runs

        bool Ready => fighter != null && scenario == null;

        /// <summary>Shoves from a different side each time: front, right, back, left.</summary>
        public void Shove()
        {
            if (!Ready) return;
            Vector3 direction = Quaternion.AngleAxis(90f * shoveCount++, Vector3.up) * -fighter.Facing;
            fighter.ApplyShove(direction * shoveImpulse);
            Say($"Shove {shoveImpulse:F0} N·s");
        }

        public void Knockdown()
        {
            if (!Ready) return;
            fighter.TriggerKnockdown();
            Say("Knocked down");
        }

        public void GetUp()
        {
            if (Ready) Say(fighter.TriggerGetUp() ? "Getting up" : "Not lying down");
        }

        /// <summary>Steps through the six profiles, then back to automatic.</summary>
        public void CycleProfile()
        {
            if (!Ready) return;
            profileIndex = profileIndex + 1 < ProfileCount ? profileIndex + 1 : -1;
            ApplyProfile();
            Say(profileIndex < 0 ? "Profile: automatic" : "Profile: " + (MuscleProfileKind)profileIndex);
        }

        void ApplyProfile() => fighter.OverrideProfile(profileIndex < 0 ? (MuscleProfileKind?)null : (MuscleProfileKind)profileIndex);

        // ------------------------------------------------------------------ sign-off

        public void ToggleSignOff()
        {
            if (scenario != null)
            {
                StopSignOff("Sign-off stopped");
                return;
            }
            if (fighter == null) return;
            if (fighter.State != RagdollState.Standing)
            {
                Say("Stand still before starting the sign-off");
                return;
            }
            profileIndex = -1;
            ApplyProfile();
            if (reader != null) reader.enabled = false; // the scenario drives the fighter now
            scenario = new Phase0Scenario(fighter, signOffSeconds);
            shownSecond = -1;
        }

        void FixedUpdate()
        {
            if (scenario == null) return;
            scenario.Tick(Time.fixedDeltaTime);
            if (!scenario.Finished) return;

            Phase0Report report = scenario.Report;
            if (report.Passed) Debug.Log("Phase 0 sign-off " + report, this);
            else Debug.LogWarning("Phase 0 sign-off " + report, this);
            StopSignOff(report.Passed ? "<color=#5BD66B>SIGN-OFF PASSED</color>"
                : $"<color=#FF6B5B>SIGN-OFF FAILED</color> ({report.Failures.Count})\n{report.Failures[0]}");
        }

        void StopSignOff(string message)
        {
            if (scenario == null) return;
            scenario.Abort();
            scenario = null;
            if (reader != null) reader.enabled = true;
            Say(message);
        }

        void Update()
        {
            if (scenario == null) return;
            int second = Mathf.CeilToInt(scenario.TimeLeft);
            if (second == shownSecond) return;
            shownSecond = second;
            Say($"Sign-off: {second} s left, {scenario.Report.Failures.Count} failures");
        }

        // ------------------------------------------------------------------ on-screen buttons

        void Say(string message)
        {
            if (status != null) status.text = message;
        }

        void BuildButtons()
        {
            canvas = new GameObject("SandboxTesterCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            if (FindFirstObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            const float width = 230f, height = 72f, gap = 12f, margin = 24f;
            string[] labels = { "[K] Knockdown", "[R] Get up", "[F] Shove", "[P] Profile", "[T] Sign-off" };
            UnityEngine.Events.UnityAction[] handlers = { Knockdown, GetUp, Shove, CycleProfile, ToggleSignOff };
            for (int i = 0; i < labels.Length; i++)
            {
                var button = new GameObject(labels[i], typeof(RectTransform), typeof(Image), typeof(Button));
                Place(button, new Vector2(margin + i * (width + gap), margin), new Vector2(width, height));
                button.GetComponent<Image>().color = new Color(0.12f, 0.13f, 0.2f, 0.8f);
                button.GetComponent<Button>().onClick.AddListener(handlers[i]);
                // Unselectable, or the gamepad jump button would press the last clicked button again.
                button.GetComponent<Button>().navigation = new Navigation { mode = Navigation.Mode.None };

                TMP_Text label = AddText(button.transform, labels[i], 28f, TextAlignmentOptions.Center);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            }

            status = AddText(canvas.transform, "", 30f, TextAlignmentOptions.BottomLeft);
            Place(status.gameObject, new Vector2(margin, margin + height + gap), new Vector2(1400f, 120f));
        }

        /// <summary>Position and size measured from the bottom left corner of the screen.</summary>
        void Place(GameObject go, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)go.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        static TMP_Text AddText(Transform parent, string text, float size, TextAlignmentOptions alignment)
        {
            var label = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(parent, false);
            label.text = text;
            label.fontSize = size;
            label.alignment = alignment;
            label.raycastTarget = false;
            return label;
        }
    }
}
