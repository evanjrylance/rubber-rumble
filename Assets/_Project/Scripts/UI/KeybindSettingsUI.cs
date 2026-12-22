using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>
    /// The controls page: a preset, a scrolling list with two keys per action, and the fixed gamepad layout beside it.
    /// Used by the main menu and the pause menu.
    /// </summary>
    sealed class KeybindSettingsUI : UiScreen
    {
        const float Height = 950f, KeysWidth = 1120f, PadWidth = 560f, Between = 32f;
        const float RowHeight = 66f, RowGap = 6f, KeyWidth = 268f, KeyHeight = 58f, ListTop = 206f, ListBottom = 142f;

        static readonly string[] PresetNames = { "Desktop (mouse)", "Laptop (no mouse)" };
        static readonly string[,] Pad =
        {
            { "Left Stick", "Move" }, { "L3", "Sprint" }, { "A", "Jump" }, { "R-Stick", "Dodge" }, { "LT", "Block" }, { "X", "Jab" }, { "Y", "Cross" },
            { "RT", "Overhand" }, { "B", "Front Kick" }, { "R3", "Roundhouse" }, { "D-Pad Up", "Headbutt" }, { "LB / RB", "Grab Left / Right" },
            { "D-Pad Down", "Lift / Throw" }, { "D-Pad Right", "Taunt" }, { "Start", "Pause" }
        };

        ToyButton[] keys;
        ToyChoice preset;
        ToyButton reset;
        ToyScroll list;
        KeybindPrompt prompt;
        RectTransform keysPanel, padPanel;

        public static KeybindSettingsUI Create(UiStack stack)
        {
            KeybindPrompt prompt = KeybindPrompt.Create(stack);
            var page = Create<KeybindSettingsUI>(stack);
            page.prompt = prompt;
            return page;
        }

        protected override void Build()
        {
            float left = -(KeysWidth + PadWidth + Between) * 0.5f;
            keysPanel = UiKit.Panel("Keyboard", transform, UiKit.PlumDark, 44f);
            UiKit.Place(UiKit.RootOf(keysPanel), UiKit.Middle, UiKit.Left, new Vector2(left, -8f), new Vector2(KeysWidth, Height));
            UiKit.Place(UiKit.Tag(keysPanel, "CONTROLS", 52f, UiKit.Blue), UiKit.Top, UiKit.Middle, new Vector2(0f, 4f), new Vector2(420f, 88f));

            preset = ToyChoice.Create(keysPanel, "Preset", PresetNames, (int)KeybindManager.Preset, i => KeybindManager.ApplyPreset((KeybindPreset)i), 0.3f);
            UiKit.Place(preset, UiKit.Top, new Vector2(0f, -72f), new Vector2(KeysWidth - 72f, 70f)).Animate();
            First = preset;
            Caption("Action", TextAlignmentOptions.Left, 66f, 300f);
            Caption("Key 1", TextAlignmentOptions.Center, KeysWidth - 72f - 2f * KeyWidth - 12f, KeyWidth);
            Caption("Key 2", TextAlignmentOptions.Center, KeysWidth - 72f - KeyWidth, KeyWidth);

            int count = KeybindManager.All.Count;
            list = UiKit.Fill(ToyScroll.Create(keysPanel, count * (RowHeight + RowGap) + RowGap), 36f, ListBottom, 36f, ListTop);
            keys = new ToyButton[count * Keybind.Slots];
            for (int i = 0; i < count; i++) BuildRow(i);

            TMP_Text help = UiKit.Label(keysPanel, "Enter: change    Delete: clear    Esc always pauses the match", 24f, UiKit.Lilac);
            UiKit.Place(help, UiKit.Bottom, new Vector2(0f, 98f), new Vector2(KeysWidth - 80f, 32f));
            reset = ToyButton.Create(keysPanel, "Reset to Preset", UiKit.Coral, 32f, () => KeybindManager.ApplyPreset(KeybindManager.Preset));
            UiKit.Place(reset, UiKit.Bottom, new Vector2(-190f, 14f), new Vector2(350f, 74f)).Animate();
            UiKit.Place(ToyButton.Create(keysPanel, "Back", UiKit.Yellow, 36f, Back), UiKit.Bottom, new Vector2(190f, 14f), new Vector2(350f, 74f)).Animate();

            BuildGamepad(left + KeysWidth + Between);
        }

        void Caption(string text, TextAlignmentOptions alignment, float x, float width)
        {
            TMP_Text caption = UiKit.Label(keysPanel, text, 26f, UiKit.Lilac, alignment);
            UiKit.Place(caption, UiKit.TopLeft, new Vector2(x, -156f), new Vector2(width, 40f));
        }

        void BuildRow(int index)
        {
            Keybind bind = KeybindManager.All[index];
            float top = RowGap + index * (RowHeight + RowGap);
            Image row = UiKit.Box(bind.Label, list.Content, UiKit.Plum, 20f);
            row.rectTransform.anchorMin = UiKit.TopLeft;
            row.rectTransform.anchorMax = row.rectTransform.pivot = Vector2.one;
            row.rectTransform.offsetMin = new Vector2(8f, -top - RowHeight);
            row.rectTransform.offsetMax = new Vector2(-4f, -top);
            TMP_Text label = UiKit.Label(row.transform, bind.Label, 30f, UiKit.Cream, TextAlignmentOptions.Left);
            UiKit.Place(label, UiKit.Left, new Vector2(24f, 0f), new Vector2(380f, 48f));

            for (int slot = 0; slot < Keybind.Slots; slot++)
            {
                int column = slot; // each button keeps its own
                ToyButton key = ToyButton.Create(row.transform, "", UiKit.PlumLight, 28f, () => Listen(bind, column), 16f);
                key.name = "Key " + (slot + 1);
                UiKit.Place(key, UiKit.Right, new Vector2(slot == 0 ? -KeyWidth - 18f : -8f, 0f), new Vector2(KeyWidth, KeyHeight)).Animate();
                key.Selected += () => list.Reveal(top - RowGap - 4f, top + RowHeight + RowGap + 4f);
                keys[index * Keybind.Slots + slot] = key;
            }
        }

        void BuildGamepad(float left)
        {
            padPanel = UiKit.Panel("Gamepad", transform, UiKit.PlumDark, 44f);
            UiKit.Place(UiKit.RootOf(padPanel), UiKit.Middle, UiKit.Left, new Vector2(left, -8f), new Vector2(PadWidth, Height));
            UiKit.Place(UiKit.Tag(padPanel, "GAMEPAD", 40f, UiKit.Coral, 2f), UiKit.Top, UiKit.Middle, new Vector2(0f, 4f), new Vector2(320f, 72f));
            const float step = 54f;
            for (int i = 0; i < Pad.GetLength(0); i++)
            {
                float y = -64f - i * step;
                Image cap = UiKit.Box("Cap", padPanel, UiKit.PlumLight, 16f);
                UiKit.Place(cap, UiKit.TopLeft, new Vector2(30f, y), new Vector2(196f, step - 8f));
                UiKit.Fill(UiKit.Label(cap.transform, Pad[i, 0], 25f, UiKit.Cream), 10f, 0f, 10f);
                TMP_Text label = UiKit.Label(padPanel, Pad[i, 1], 27f, UiKit.Lilac, TextAlignmentOptions.Left);
                UiKit.Place(label, UiKit.TopLeft, new Vector2(246f, y), new Vector2(PadWidth - 270f, step - 8f));
            }
        }

        // ------------------------------------------------------------------ rebinding

        protected override void OnShown(bool opened)
        {
            Refresh();
            if (!opened) return;
            list.JumpToTop();
            UiMotion.On(UiKit.RootOf(keysPanel)).SlideFrom(new Vector2(-120f, 0f)).SetAlpha(0f).FadeTo(1f);
            UiMotion.On(UiKit.RootOf(padPanel)).SlideFrom(new Vector2(120f, 0f), 0.05f).SetAlpha(0f).FadeTo(1f);
        }

        void OnEnable() => KeybindManager.Changed += Refresh;
        void OnDisable() => KeybindManager.Changed -= Refresh;

        void Refresh()
        {
            if (keys == null) return;
            preset.Show((int)KeybindManager.Preset);
            for (int i = 0; i < KeybindManager.All.Count; i++)
            {
                Keybind bind = KeybindManager.All[i];
                bool lost = bind.Path(0) == "" && bind.Path(1) == "";
                for (int slot = 0; slot < Keybind.Slots; slot++)
                {
                    TMP_Text label = keys[i * Keybind.Slots + slot].Label;
                    string name = KeybindManager.KeyName(bind.Path(slot));
                    if (label.text != name) label.text = name;
                    label.color = lost ? UiKit.Coral : bind.Path(slot) == "" ? UiKit.Lilac : UiKit.Cream;
                }
            }
        }

        void Listen(Keybind bind, int slot)
        {
            Stack.Push(prompt);
            prompt.ShowListening(bind);
            KeybindManager.Listen(path => Heard(bind, slot, path));
        }

        void Heard(Keybind bind, int slot, string path)
        {
            UiStack.Quiet(4); // the key itself must not press anything in the menu
            if (string.IsNullOrEmpty(path) || path == bind.Path(slot))
            {
                Stack.Pop();
                return;
            }
            if (KeybindManager.FindConflict(bind, path, out Keybind other, out _))
            {
                prompt.ShowConflict(KeybindManager.KeyName(path), bind, other, () => KeybindManager.Swap(bind, slot, path));
                return;
            }
            KeybindManager.Set(bind, slot, path);
            Stack.Pop();
        }

        void Update()
        {
            if (Stack.Top != this || UiStack.IsQuiet || Keyboard.current == null || !Keyboard.current.deleteKey.wasPressedThisFrame) return;
            GameObject selected = UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject;
            for (int i = 0; i < keys.Length; i++)
                if (keys[i].gameObject == selected) KeybindManager.Set(KeybindManager.All[i / Keybind.Slots], i % Keybind.Slots, "");
        }
    }

    /// <summary>Small window over the controls page: waits for a key, then asks what to do when it is taken.</summary>
    sealed class KeybindPrompt : UiScreen
    {
        TMP_Text title, text;
        RectTransform panel, timeBar, timeTrack;
        ToyButton swap, keep;
        System.Action confirmed;
        float left;

        public override bool IsOverlay => true;

        public static KeybindPrompt Create(UiStack stack) => Create<KeybindPrompt>(stack);

        protected override void Build()
        {
            UiKit.Dim(transform, 0.7f);
            panel = UiKit.Panel("Panel", transform, UiKit.Plum, 44f);
            UiKit.Place(UiKit.RootOf(panel), UiKit.Middle, Vector2.zero, new Vector2(900f, 380f));
            title = UiKit.Place(UiKit.Label(panel, "", 54f, UiKit.Yellow, TextAlignmentOptions.Center, true), UiKit.Top, new Vector2(0f, -40f), new Vector2(820f, 80f));
            text = UiKit.Place(UiKit.Paragraph(panel, "", 32f, UiKit.Cream, TextAlignmentOptions.Center), UiKit.Top, new Vector2(0f, -130f), new Vector2(800f, 100f));
            timeTrack = UiKit.Place(UiKit.Box("Time", panel, UiKit.Ink, 12f), UiKit.Bottom, new Vector2(0f, 70f), new Vector2(600f, 24f)).rectTransform;
            timeBar = UiKit.Fill(UiKit.Box("Left", timeTrack, UiKit.Yellow, 12f)).rectTransform;
            swap = ToyButton.Create(panel, "Swap", UiKit.Teal, 36f, Confirm);
            UiKit.Place(swap, UiKit.Bottom, new Vector2(-180f, 36f), new Vector2(320f, 80f)).Animate();
            keep = ToyButton.Create(panel, "Cancel", UiKit.Coral, 36f, Back);
            UiKit.Place(keep, UiKit.Bottom, new Vector2(180f, 36f), new Vector2(320f, 80f)).Animate();
        }

        public void ShowListening(Keybind bind)
        {
            title.text = bind.Label;
            text.text = "Press a key or mouse button.\nEsc cancels.";
            left = KeybindManager.ListenSeconds;
            confirmed = null;
            Arrange(false);
        }

        public void ShowConflict(string key, Keybind bind, Keybind other, System.Action swapKeys)
        {
            title.text = key + " is taken!";
            text.text = "It is used for " + other.Label + ".\nUse it for " + bind.Label + " and swap the keys?";
            confirmed = swapKeys;
            Arrange(true);
            swap.Select();
        }

        void Arrange(bool asking)
        {
            timeTrack.gameObject.SetActive(!asking);
            swap.gameObject.SetActive(asking);
            keep.gameObject.SetActive(asking);
            First = asking ? swap : null;
            UiMotion.On(UiKit.RootOf(panel)).Pop();
        }

        void Confirm()
        {
            System.Action action = confirmed;
            Stack.Pop();
            action?.Invoke();
        }

        public override void Back()
        {
            if (KeybindManager.IsListening) KeybindManager.StopListening(); // the page hears about it and closes this window
            else base.Back();
        }

        protected override void OnClosed()
        {
            if (KeybindManager.IsListening) KeybindManager.StopListening();
        }

        void Update()
        {
            if (!timeTrack.gameObject.activeSelf) return;
            left = Mathf.Max(0f, left - Time.unscaledDeltaTime);
            timeBar.anchorMax = new Vector2(Mathf.Max(left / KeybindManager.ListenSeconds, 0.04f), 1f);
        }
    }
}
