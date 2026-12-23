using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>
    /// The touch controls. One thumb steers with a stick that appears where it lands. The other has a big punch button in
    /// the corner and four smaller ones on an arc around it, all within reach without moving the hand. Free space on that
    /// side blocks while it is held and dodges when swiped, so those two need no button.
    /// </summary>
    [DisallowMultipleComponent]
    sealed class TouchPad : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        // In units of the 1080 high layout. An iPhone is about 390 points high, so 2.75 units are one point.
        const float StickRadius = 135f, StickRest = 250f, StickFollow = 1.15f;
        const float PunchSize = 232f, ActionSize = 158f, PauseSize = 104f, Arc = 278f;
        const float FingerSlack = 26f;      // a tap this far outside still counts
        const float StickSide = 0.46f;      // part of the width that belongs to the stick
        const float SwipeLength = 70f, SwipeSeconds = 0.3f, BlockDelay = 0.16f;
        const float Opacity = 0.86f;        // the fight stays visible underneath
        const int NoFinger = int.MinValue;

        static readonly float[] Sizes = { 0.86f, 1f, 1.14f };

        sealed class Key
        {
            public TouchButton Button;
            public Vector2 Offset;          // from the corner, for a right-handed layout
            public float Size;
            public int Finger = NoFinger;
            public UiMotion Motion;
            public Image Glow, Icon;
            public TMP_Text Label;
        }

        readonly Key[] keys = new Key[5];
        RectTransform canvas, area, stickBase, stickKnob, pauseKey;
        CanvasGroup stickGroup;
        UiMotion pauseMotion;
        Rect shownSafe;
        Vector2 shownSize, stickCentre, freeStart;
        float scale = 1f, freeSince;
        int stickFinger = NoFinger, freeFinger = NoFinger;
        bool freeUsed, layoutStale = true;
        GrabStage shownStage;

        /// <summary>Tapping here taunts, usually the player's own card.</summary>
        public RectTransform TauntArea { get; set; }
        /// <summary>The fighter is out cold or held: a tap anywhere helps.</summary>
        public bool Mashing { get; set; }

        public event Action PauseTapped;

        public static TouchPad Create(Transform parent)
        {
            RectTransform canvas = UiKit.Canvas("Touch Pad", parent, 20); // over the HUD, under the menus
            RectTransform area = UiKit.Fill(UiKit.Empty("Area", canvas));
            var catcher = area.gameObject.AddComponent<Image>();
            catcher.color = Color.clear;
            var pad = area.gameObject.AddComponent<TouchPad>();
            pad.canvas = canvas;
            pad.area = area;
            pad.Build();
            UiKit.EnsureEventSystem();
            return pad;
        }

        // ------------------------------------------------------------------ construction

        void Build()
        {
            stickBase = UiKit.Shape("Stick", area, UiSprites.Round, UiKit.Fade(UiKit.PlumDark, 0.5f)).rectTransform;
            UiKit.Place(stickBase, UiKit.Middle, Vector2.zero, Vector2.one * (StickRadius * 2f));
            UiKit.Fill(UiKit.Shape("Ring", stickBase, UiSprites.Ring, UiKit.Fade(UiKit.Cream, 0.75f)), -8f, -8f, -8f, -8f);
            stickKnob = UiKit.Shape("Knob", stickBase, UiSprites.Round, UiKit.Cream).rectTransform;
            UiKit.Place(stickKnob, UiKit.Middle, Vector2.zero, Vector2.one * 124f);
            UiKit.Fill(UiKit.Shape("Face", stickKnob, UiSprites.Round, UiKit.PlumLight), 9f, 9f, 9f, 9f);
            stickGroup = stickBase.gameObject.AddComponent<CanvasGroup>();

            var corner = new Vector2(188f, 200f);
            Add(TouchButton.Punch, corner, PunchSize, "PUNCH", TouchSprites.Fist, UiKit.Coral);
            Add(TouchButton.Jump, corner + Around(192f), ActionSize, "JUMP", TouchSprites.Jump, UiKit.Teal);
            Add(TouchButton.Kick, corner + Around(155f), ActionSize, "KICK", TouchSprites.Boot, UiKit.Blue);
            Add(TouchButton.Grab, corner + Around(118f), ActionSize, "GRAB", TouchSprites.Hand, UiKit.Yellow);
            Add(TouchButton.Headbutt, corner + Around(81f), ActionSize, "HEADBUTT", TouchSprites.Head, UiKit.Orange);

            pauseKey = UiKit.Shape("Pause", area, UiSprites.Round, UiKit.Fade(UiKit.PlumDark, 0.9f)).rectTransform;
            UiKit.Fill(UiKit.Shape("Icon", pauseKey, TouchSprites.Pause, UiKit.Cream), 20f, 20f, 20f, 20f);
            UiKit.Place(pauseKey, UiKit.Middle, Vector2.zero, Vector2.one * PauseSize);
            pauseMotion = UiMotion.On(pauseKey);
            canvas.gameObject.AddComponent<CanvasGroup>().alpha = Opacity;
        }

        /// <summary>A place on the arc. Offsets count to the left and up from the right corner.</summary>
        static Vector2 Around(float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            return new Vector2(-Mathf.Cos(angle), Mathf.Sin(angle)) * Arc;
        }

        void Add(TouchButton button, Vector2 offset, float size, string text, Sprite icon, Color color)
        {
            RectTransform root = UiKit.Empty(text, area);
            UiKit.Place(root, UiKit.Middle, Vector2.zero, Vector2.one * size);
            Color ink = UiKit.TextOn(color);
            var key = new Key { Button = button, Offset = offset, Size = size };
            key.Glow = UiKit.Fill(UiKit.Shape("Glow", root, UiSprites.Glow, Color.Lerp(color, Color.white, 0.6f)), -56f, -56f, -56f, -56f);
            key.Glow.enabled = false;
            UiKit.Fill(UiKit.Shape("Rim", root, UiSprites.Round, UiKit.Darker(color, 0.5f)));
            RectTransform face = UiKit.Fill(UiKit.Shape("Face", root, UiSprites.Round, color), 5f, 13f, 5f, 3f).rectTransform;
            key.Icon = UiKit.Shape("Icon", face, icon, ink);
            UiKit.Place(key.Icon, UiKit.Middle, new Vector2(0f, size * 0.075f), Vector2.one * (size * 0.62f));
            key.Label = UiKit.Label(face, text, size * 0.155f, ink);
            UiKit.Place(key.Label, UiKit.Bottom, new Vector2(0f, size * 0.075f), new Vector2(size * 0.64f, size * 0.19f));
            key.Motion = UiMotion.On(root);
            keys[(int)button] = key;
        }

        // ------------------------------------------------------------------ layout

        void OnEnable() => GameSettings.Changed += Relayout;

        void OnDisable()
        {
            GameSettings.Changed -= Relayout;
            LetGo();
        }

        void Relayout() => layoutStale = true;

        void Layout()
        {
            Rect safe = SafeArea.Normalized;
            Vector2 size = canvas.rect.size;
            if (!layoutStale && safe == shownSafe && size == shownSize) return;
            layoutStale = false;
            shownSafe = safe;
            shownSize = size;
            scale = Sizes[GameSettings.TouchSize];
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i].Motion.Home = Corner(!GameSettings.LeftHanded, keys[i].Offset * scale);
                keys[i].Motion.ScaleTo(scale);
                keys[i].Motion.Finish();
            }
            pauseMotion.Home = new Vector2(size.x * (safe.xMax - 0.5f) - 20f - PauseSize * 0.5f, size.y * (safe.yMax - 0.5f) - 16f - PauseSize * 0.5f);
            if (stickFinger == NoFinger) RestStick();
        }

        /// <summary>A place inside the safe area, counted from its lower right or left corner.</summary>
        Vector2 Corner(bool right, Vector2 inward) => new Vector2(
            right ? shownSize.x * (shownSafe.xMax - 0.5f) - inward.x : shownSize.x * (shownSafe.xMin - 0.5f) + inward.x,
            shownSize.y * (shownSafe.yMin - 0.5f) + inward.y);

        void RestStick()
        {
            stickBase.anchoredPosition = Corner(GameSettings.LeftHanded, Vector2.one * StickRest);
            stickKnob.anchoredPosition = Vector2.zero;
            stickGroup.alpha = 0.45f;
        }

        // ------------------------------------------------------------------ every frame

        /// <summary>Shown while the player can use it. Hiding lets go of everything.</summary>
        public void Show(bool on)
        {
            if (canvas.gameObject.activeSelf != on) canvas.gameObject.SetActive(on);
        }

        public void ShowStage(GrabStage stage)
        {
            if (stage == shownStage) return;
            shownStage = stage;
            Key key = keys[(int)TouchButton.Grab];
            key.Label.text = stage == GrabStage.Grab ? "GRAB" : stage == GrabStage.Lift ? "LIFT" : stage == GrabStage.Throw ? "THROW" : "CLIMB";
            key.Icon.sprite = stage == GrabStage.Grab ? TouchSprites.Hand : stage == GrabStage.Lift ? TouchSprites.Lift : stage == GrabStage.Throw ? TouchSprites.Throw : TouchSprites.Jump;
            key.Motion.Punch(1.2f);
        }

        void Update()
        {
            Layout();
            if (freeFinger != NoFinger && !freeUsed && Time.unscaledTime - freeSince > BlockDelay)
            {
                freeUsed = true;
                TouchInput.Block = !Mashing;
            }
        }

        // ------------------------------------------------------------------ fingers

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public void OnPointerDown(PointerEventData eventData)
        {
            Vector2 point = Local(eventData);
            if (Vector2.Distance(point, pauseMotion.Home) < PauseSize * 0.5f + FingerSlack)
            {
                TouchHaptics.Button();
                PauseTapped?.Invoke();
                return;
            }
            if (TauntArea != null && RectTransformUtility.RectangleContainsScreenPoint(TauntArea, eventData.position))
            {
                TouchInput.Taunt();
                return;
            }
            Key key = At(point);
            if (key != null) Press(key, eventData.pointerId);
            else if (IsStickSide(point)) TakeStick(point, eventData.pointerId);
            else TakeFree(point, eventData.pointerId);
        }

        bool IsStickSide(Vector2 point)
        {
            float x = point.x / shownSize.x + 0.5f;
            return GameSettings.LeftHanded ? x > 1f - StickSide : x < StickSide;
        }

        public void OnDrag(PointerEventData eventData)
        {
            Vector2 point = Local(eventData);
            if (eventData.pointerId == stickFinger) Steer(point);
            else if (eventData.pointerId == freeFinger && !freeUsed)
            {
                Vector2 way = point - freeStart;
                if (way.magnitude < SwipeLength || Time.unscaledTime - freeSince > SwipeSeconds) return;
                freeUsed = true;
                TouchHaptics.Button();
                TouchInput.Dodge(way.normalized);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            int finger = eventData.pointerId;
            if (finger == stickFinger)
            {
                stickFinger = NoFinger;
                TouchInput.SetStick(Vector2.zero);
                RestStick();
            }
            if (finger == freeFinger)
            {
                freeFinger = NoFinger;
                TouchInput.Block = false;
            }
            for (int i = 0; i < keys.Length; i++)
                if (keys[i].Finger == finger) LetGo(keys[i]);
        }

        Vector2 Local(PointerEventData eventData)
        {
            Layout();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(area, eventData.position, null, out Vector2 point);
            return point;
        }

        /// <summary>The button whose edge is nearest, if the finger is close enough to any.</summary>
        Key At(Vector2 point)
        {
            Key best = null;
            float nearest = FingerSlack;
            for (int i = 0; i < keys.Length; i++)
            {
                float outside = Vector2.Distance(point, keys[i].Motion.Home) - keys[i].Size * 0.5f * scale;
                if (outside >= nearest) continue;
                nearest = outside;
                best = keys[i];
            }
            return best;
        }

        void Press(Key key, int finger)
        {
            key.Finger = finger;
            key.Glow.enabled = true;
            key.Motion.ScaleTo(scale * 0.9f);
            TouchHaptics.Button();
            TouchInput.Press(key.Button);
        }

        void LetGo(Key key)
        {
            key.Finger = NoFinger;
            key.Glow.enabled = false;
            key.Motion.ScaleTo(scale);
            TouchInput.Release(key.Button);
        }

        void TakeStick(Vector2 point, int finger)
        {
            Mash();
            if (stickFinger != NoFinger) return;
            stickFinger = finger;
            stickGroup.alpha = 1f;
            // Not so close to the edge that a direction cannot be reached.
            Vector2 half = shownSize * 0.5f - Vector2.one * (StickRadius * 0.8f);
            stickCentre = new Vector2(Mathf.Clamp(point.x, -half.x, half.x), Mathf.Clamp(point.y, -half.y, half.y));
            Steer(point);
        }

        void Steer(Vector2 point)
        {
            Vector2 way = point - stickCentre;
            float length = way.magnitude, longest = StickRadius * StickFollow;
            if (length > longest) stickCentre += way * (1f - longest / length); // the stick follows the thumb
            way = Vector2.ClampMagnitude(point - stickCentre, StickRadius);
            stickBase.anchoredPosition = stickCentre;
            stickKnob.anchoredPosition = way;
            TouchInput.SetStick(way / StickRadius);
        }

        void TakeFree(Vector2 point, int finger)
        {
            Mash();
            if (freeFinger != NoFinger) return;
            freeFinger = finger;
            freeStart = point;
            freeSince = Time.unscaledTime;
            freeUsed = false;
        }

        /// <summary>Any tap counts as a press while the fighter needs one.</summary>
        void Mash()
        {
            if (!Mashing) return;
            TouchInput.Press(TouchButton.Jump);
            TouchInput.Release(TouchButton.Jump);
        }

        void LetGo()
        {
            stickFinger = freeFinger = NoFinger;
            for (int i = 0; i < keys.Length; i++)
                if (keys[i] != null) LetGo(keys[i]);
            if (stickBase != null) RestStick();
            TouchInput.Reset();
        }
    }
}
