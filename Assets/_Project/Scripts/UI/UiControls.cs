using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>
    /// Base of everything that can be selected. Mouse, keys and gamepad share one selection: hovering selects,
    /// and the selected control wears a bright ring and grows a little.
    /// </summary>
    abstract class ToyControl : Selectable
    {
        protected const float Rim = 8f;

        protected RectTransform face;
        Image ring;
        float growth = 1f;

        /// <summary>The control became the selected one.</summary>
        public event Action Selected;

        public UiMotion Motion { get; private set; }

        protected static T Create<T>(string name, Transform parent, Color color, float radius, float selectedScale) where T : ToyControl
        {
            RectTransform root = UiKit.Empty(name, parent);
            Image ring = UiKit.Fill(UiKit.Box("Ring", root, color == UiKit.Yellow ? Color.white : UiKit.Yellow, radius + 6f), -7f, -7f, -7f, -7f);
            Image rim = UiKit.Fill(UiKit.Box("Rim", root, UiKit.Darker(color, 0.55f), radius));
            rim.raycastTarget = true;
            Image face = UiKit.Fill(UiKit.Box("Face", root, color, radius), 0f, Rim);
            var control = root.gameObject.AddComponent<T>();
            control.transition = Transition.None;
            control.targetGraphic = rim;
            control.face = face.rectTransform;
            control.ring = ring;
            control.growth = selectedScale;
            ring.enabled = false;
            return control;
        }

        /// <summary>Call once the control has its place: from then on it may move.</summary>
        public UiMotion Animate() => Motion = UiMotion.On(this);

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            if (ring == null) return; // still being built
            bool on = state == SelectionState.Selected || state == SelectionState.Pressed;
            ring.enabled = on;
            if (Motion != null) Motion.ScaleTo(on ? growth : 1f);
            Press(state == SelectionState.Pressed);
        }

        void Press(bool down) => UiKit.Fill(face, 0f, down ? 2f : Rim, 0f, down ? Rim - 2f : 0f);

        public override void OnSelect(BaseEventData eventData)
        {
            base.OnSelect(eventData);
            if (!UiStack.IsQuiet) AudioManager.PlayUI("ui_move");
            Selected?.Invoke();
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            // A list that scrolls under a resting mouse must not steal the selection from the keys.
            if (eventData.IsPointerMoving() && IsInteractable()) Select();
        }

        protected void Click()
        {
            AudioManager.PlayUI("ui_click");
            if (Motion != null) Motion.Punch(0.35f);
        }
    }

    /// <summary>A fat rubber button.</summary>
    sealed class ToyButton : ToyControl, IPointerClickHandler, ISubmitHandler
    {
        /// <summary>Pressed with any device.</summary>
        public event Action Clicked;

        public TMP_Text Label { get; private set; }

        public static ToyButton Create(Transform parent, string text, Color color, float textSize, Action clicked, float radius = 28f)
        {
            ToyButton button = Create<ToyButton>(text, parent, color, radius, 1.05f);
            UiKit.Shine(button.face, radius * 0.45f);
            button.Label = UiKit.Fill(UiKit.Label(button.face, text, textSize, UiKit.TextOn(color)), 18f, 4f, 18f, 4f);
            if (clicked != null) button.Clicked += clicked;
            return button;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Fire();
        }

        public void OnSubmit(BaseEventData eventData) => Fire();

        void Fire()
        {
            if (!IsActive() || !IsInteractable() || UiStack.IsQuiet) return;
            Click();
            Clicked?.Invoke();
        }
    }

    /// <summary>One row that steps through a list with left and right, a click on either arrow, or submit.</summary>
    sealed class ToyChoice : ToyControl, IPointerClickHandler, ISubmitHandler
    {
        const float ArrowArea = 64f;

        string[] options;
        TMP_Text title, value;
        RectTransform field, leftArrow, rightArrow;

        /// <summary>The player picked another option.</summary>
        public event Action<int> Changed;

        public int Index { get; private set; }

        /// <param name="split">Part of the width that belongs to the title.</param>
        public static ToyChoice Create(Transform parent, string title, string[] options, int index, Action<int> changed, float split = 0.4f)
        {
            ToyChoice choice = Create<ToyChoice>(title, parent, UiKit.Plum, 24f, 1.02f);
            choice.title = UiKit.Label(choice.face, title, 32f, UiKit.Lilac, TextAlignmentOptions.Left);
            choice.title.rectTransform.anchorMin = Vector2.zero;
            choice.title.rectTransform.anchorMax = new Vector2(split, 1f);
            choice.title.rectTransform.offsetMin = new Vector2(28f, 0f);
            choice.title.rectTransform.offsetMax = new Vector2(-8f, 0f);

            choice.field = UiKit.Box("Field", choice.face, UiKit.PlumDark, 18f).rectTransform;
            choice.field.anchorMin = new Vector2(split, 0f);
            choice.field.anchorMax = Vector2.one;
            choice.field.offsetMin = new Vector2(0f, 8f);
            choice.field.offsetMax = new Vector2(-10f, -8f);
            choice.value = UiKit.Fill(UiKit.Label(choice.field, "", 32f, UiKit.Cream), ArrowArea, 0f, ArrowArea);
            choice.leftArrow = Arrow(choice.field, UiKit.Left, 90f);
            choice.rightArrow = Arrow(choice.field, UiKit.Right, -90f);
            choice.options = options;
            choice.Show(index);
            if (changed != null) choice.Changed += changed;
            return choice;
        }

        static RectTransform Arrow(RectTransform field, Vector2 side, float angle)
        {
            Image arrow = UiKit.Shape("Arrow", field, UiSprites.Triangle, UiKit.Yellow);
            UiKit.Place(arrow, side, UiKit.Middle, new Vector2(side.x < 0.5f ? 32f : -32f, 0f), new Vector2(30f, 30f));
            arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            return arrow.rectTransform;
        }

        public string Title
        {
            set { if (title.text != value) title.text = value; }
        }

        /// <summary>Shows an option without telling anybody.</summary>
        public void Show(int index)
        {
            Index = Mathf.Clamp(index, 0, options.Length - 1);
            value.text = options[Index];
        }

        void Step(int by)
        {
            if (!IsActive() || !IsInteractable() || UiStack.IsQuiet) return;
            Show((Index + by + options.Length) % options.Length);
            RectTransform arrow = by < 0 ? leftArrow : rightArrow;
            UiMotion.On(arrow).TiltTo(by < 0 ? 90f : -90f, true).Punch(1.2f);
            Click();
            Changed?.Invoke(Index);
        }

        public override void OnMove(AxisEventData eventData)
        {
            if (eventData.moveDir == MoveDirection.Left) Step(-1);
            else if (eventData.moveDir == MoveDirection.Right) Step(1);
            else base.OnMove(eventData);
        }

        public void OnSubmit(BaseEventData eventData) => Step(1);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(field, eventData.position, eventData.pressEventCamera, out Vector2 point);
            Rect area = field.rect;
            Step(point.x >= area.xMin && point.x < area.xMin + area.width * 0.35f ? -1 : 1);
        }
    }

    /// <summary>One row with a value from 0 to 1.</summary>
    sealed class ToySlider : ToyControl, IDragHandler, IInitializePotentialDragHandler
    {
        const float Step = 0.05f;

        RectTransform track, fill, knob;
        TMP_Text number;
        int shown = -1;

        public event Action<float> Changed;

        public float Value { get; private set; }

        public static ToySlider Create(Transform parent, string title, float value, Action<float> changed, float split = 0.4f)
        {
            ToySlider slider = Create<ToySlider>(title, parent, UiKit.Plum, 24f, 1.02f);
            TMP_Text label = UiKit.Label(slider.face, title, 32f, UiKit.Lilac, TextAlignmentOptions.Left);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = new Vector2(split, 1f);
            label.rectTransform.offsetMin = new Vector2(28f, 0f);
            label.rectTransform.offsetMax = new Vector2(-8f, 0f);

            slider.track = UiKit.Box("Track", slider.face, UiKit.PlumDark, 11f).rectTransform;
            slider.track.anchorMin = new Vector2(split, 0.5f);
            slider.track.anchorMax = UiKit.Right;
            slider.track.offsetMin = new Vector2(18f, -11f);
            slider.track.offsetMax = new Vector2(-118f, 11f);
            slider.fill = UiKit.Box("Fill", slider.track, UiKit.Teal, 11f).rectTransform;
            slider.knob = UiKit.Place(UiKit.Shape("Knob", slider.track, UiSprites.Round, UiKit.Cream), UiKit.Left, UiKit.Middle, Vector2.zero, new Vector2(40f, 40f)).rectTransform;
            slider.number = UiKit.Place(UiKit.Label(slider.face, "", 30f, UiKit.Cream), UiKit.Right, new Vector2(-10f, 0f), new Vector2(92f, 44f));
            slider.Show(value);
            if (changed != null) slider.Changed += changed;
            return slider;
        }

        /// <summary>Shows a value without telling anybody.</summary>
        public void Show(float value)
        {
            Value = Mathf.Clamp01(value);
            // The fill keeps a round end, so it never gets narrower than it is high.
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(Value, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = new Vector2(22f * (1f - Value), 0f);
            knob.anchorMin = knob.anchorMax = new Vector2(Value, 0.5f);
            int percent = Mathf.RoundToInt(Value * 100f);
            if (percent == shown) return;
            shown = percent;
            number.SetText("{0:0}", percent);
        }

        void Set(float value)
        {
            float before = Value;
            Show(value);
            if (Value != before) Changed?.Invoke(Value);
        }

        public override void OnMove(AxisEventData eventData)
        {
            if (!IsActive() || !IsInteractable()) return;
            if (eventData.moveDir == MoveDirection.Left) Nudge(-Step);
            else if (eventData.moveDir == MoveDirection.Right) Nudge(Step);
            else base.OnMove(eventData);
        }

        void Nudge(float by)
        {
            Set(Mathf.Round((Value + by) / Step) * Step);
            AudioManager.PlayUI("ui_move");
        }

        public override void OnPointerDown(PointerEventData eventData)
        {
            base.OnPointerDown(eventData);
            if (eventData.button == PointerEventData.InputButton.Left) Follow(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Follow(eventData);
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        void Follow(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(track, eventData.position, eventData.pressEventCamera, out Vector2 point);
            Rect area = track.rect;
            if (point.x < area.xMin - 40f && eventData.dragging == false) return; // a click on the title
            Set(Mathf.InverseLerp(area.xMin, area.xMax, point.x));
        }
    }

    /// <summary>A list that is taller than its window. Follows the selection; the mouse wheel and dragging work too.</summary>
    sealed class ToyScroll : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler
    {
        const float WheelStep = 110f, BarWidth = 12f;

        RectTransform window, content, thumb;
        float height, target, position, shownHeight = -1f;

        /// <summary>Put rows in here with their top edge at -y.</summary>
        public RectTransform Content => content;

        public static ToyScroll Create(Transform parent, float contentHeight)
        {
            RectTransform root = UiKit.Empty("Scroll", parent);
            var scroll = root.gameObject.AddComponent<ToyScroll>();
            scroll.height = contentHeight;
            scroll.window = UiKit.Fill(UiKit.Empty("Window", root), 0f, 0f, BarWidth + 12f);
            var catcher = scroll.window.gameObject.AddComponent<Image>(); // the wheel works between the rows as well
            catcher.color = Color.clear;
            scroll.window.gameObject.AddComponent<RectMask2D>();
            scroll.content = UiKit.Empty("Content", scroll.window);
            scroll.content.anchorMin = UiKit.TopLeft;
            scroll.content.anchorMax = scroll.content.pivot = Vector2.one;
            scroll.content.sizeDelta = new Vector2(0f, contentHeight);
            scroll.content.anchoredPosition = Vector2.zero;

            Image bar = UiKit.Box("Bar", root, UiKit.Ink, BarWidth * 0.5f);
            bar.rectTransform.anchorMin = UiKit.BottomRight;
            bar.rectTransform.anchorMax = bar.rectTransform.pivot = Vector2.one;
            bar.rectTransform.offsetMin = new Vector2(-BarWidth, 0f);
            bar.rectTransform.offsetMax = Vector2.zero;
            scroll.thumb = UiKit.Fill(UiKit.Box("Thumb", bar.transform, UiKit.Lilac, BarWidth * 0.5f)).rectTransform;
            return scroll;
        }

        float Overflow => Mathf.Max(0f, height - window.rect.height);

        /// <summary>Scrolls so that this span (measured down from the top of the content) can be seen.</summary>
        public void Reveal(float top, float bottom)
        {
            float view = window.rect.height;
            if (top < target) target = top;
            else if (bottom > target + view) target = bottom - view;
            target = Mathf.Clamp(target, 0f, Overflow);
        }

        public void JumpToTop() => target = position = 0f;

        public void OnScroll(PointerEventData eventData) => Move(-Mathf.Clamp(eventData.scrollDelta.y, -1f, 1f) * WheelStep);

        public void OnBeginDrag(PointerEventData eventData) { }

        public void OnDrag(PointerEventData eventData) => Move(eventData.delta.y / Mathf.Max(window.lossyScale.y, 0.001f));

        void Move(float by) => target = Mathf.Clamp(target + by, 0f, Overflow);

        void LateUpdate()
        {
            float view = window.rect.height;
            target = Mathf.Clamp(target, 0f, Overflow);
            float next = Mathf.Lerp(position, target, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            if (Mathf.Abs(next - target) < 0.3f) next = target;
            if (next == position && view == shownHeight) return;
            position = next;
            shownHeight = view;
            content.anchoredPosition = new Vector2(0f, position);
            thumb.anchorMax = new Vector2(1f, 1f - position / height);
            thumb.anchorMin = new Vector2(0f, Mathf.Max(0f, 1f - (position + view) / height));
        }
    }
}
