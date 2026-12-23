using System;
using TMPro;
using UnityEngine;

namespace Brawler
{
    /// <summary>The menu over a stopped match, with the keys as they are bound now.</summary>
    sealed class PauseMenuUI : UiScreen
    {
        const float Side = 330f, RowHeight = 41f;

        // Text, first action, second action (or null)
        static readonly string[,] Keys =
        {
            { "Move", "Move", null }, { "Sprint", "Sprint", null }, { "Jump", "Jump", null }, { "Punch", "Jab", "Cross" }, { "Overhand", "Overhand", null },
            { "Kick", "FrontKick", null }, { "Roundhouse", "Roundhouse", null }, { "Headbutt", "Headbutt", null }, { "Block", "Block", null }, { "Dodge", "Dodge", null },
            { "Grab (hold)", "GrabLeft", "GrabRight" }, { "Lift, then throw", "Lift", null }, { "Taunt", "Taunt", null }, { "Pause", "Pause", null }
        };

        readonly TMP_Text[] keys = new TMP_Text[Keys.GetLength(0)];
        ToyButton[] buttons;
        RectTransform panel, list;

        public static PauseMenuUI Create(UiStack stack, UiScreen controls, UiScreen settings)
        {
            var page = Create<PauseMenuUI>(stack);
            page.buttons[1].Clicked += () => stack.Push(controls);
            page.buttons[2].Clicked += () => stack.Push(settings);
            return page;
        }

        protected override void Build()
        {
            panel = UiKit.Panel("Panel", transform, UiKit.PlumDark, 48f);
            UiKit.Place(UiKit.RootOf(panel), UiKit.Middle, new Vector2(-Side, 0f), new Vector2(600f, 690f));
            UiKit.Place(UiKit.Tag(panel, "TIME OUT!", 60f, UiKit.Yellow, -3f), UiKit.Top, UiKit.Middle, new Vector2(0f, 6f), new Vector2(470f, 104f));
            buttons = new ToyButton[5];
            Button(0, "Resume", UiKit.Teal, Back);
            Button(1, "Controls", UiKit.Blue, null);
            Button(2, "Settings", UiKit.Blue, null);
            Button(3, "Restart Match", UiKit.Coral, GameFlow.Rematch);
            Button(4, "Main Menu", UiKit.PlumLight, GameFlow.ToMenu);
            First = buttons[0];

            if (TouchInput.IsActive)
            {
                // Bigger letters for a small screen
                list = UiKit.Panel("Moves", transform, UiKit.PlumDark, 48f);
                UiKit.Place(UiKit.RootOf(panel), UiKit.Middle, new Vector2(-490f, 0f), new Vector2(600f, 690f));
                UiKit.Place(UiKit.RootOf(list), UiKit.Middle, new Vector2(320f, 0f), new Vector2(940f, 780f));
                UiKit.Place(UiKit.Tag(list, "MOVES", 48f, UiKit.Teal, 2f), UiKit.Top, UiKit.Middle, new Vector2(0f, 6f), new Vector2(320f, 84f));
                TouchControlsUI.FillList(list, 72f, 61f, 36f, 44f);
                return;
            }
            list = UiKit.Panel("Keys", transform, UiKit.PlumDark, 48f);
            UiKit.Place(UiKit.RootOf(list), UiKit.Middle, new Vector2(Side, 0f), new Vector2(600f, 690f));
            UiKit.Place(UiKit.Tag(list, "YOUR KEYS", 44f, UiKit.Teal, 2f), UiKit.Top, UiKit.Middle, new Vector2(0f, 6f), new Vector2(360f, 80f));
            for (int i = 0; i < keys.Length; i++)
            {
                float y = -66f - i * RowHeight;
                TMP_Text label = UiKit.Label(list, Keys[i, 0], 27f, UiKit.Cream, TextAlignmentOptions.Left);
                UiKit.Place(label, UiKit.TopLeft, new Vector2(46f, y), new Vector2(240f, RowHeight));
                keys[i] = UiKit.Label(list, "", 27f, UiKit.Yellow, TextAlignmentOptions.Right);
                UiKit.Place(keys[i], UiKit.TopRight, new Vector2(-46f, y), new Vector2(260f, RowHeight));
            }
        }

        void Button(int index, string text, Color color, Action clicked)
        {
            buttons[index] = ToyButton.Create(panel, text, color, 42f, clicked, 32f);
            UiKit.Place(buttons[index], UiKit.Top, new Vector2(0f, -92f - index * 114f), new Vector2(460f, 96f)).Animate();
        }

        protected override void OnShown(bool opened)
        {
            for (int i = 0; i < keys.Length && keys[i] != null; i++) // also after a visit to the controls page
                keys[i].text = KeybindManager.DisplayName(Keys[i, 1]) + (Keys[i, 2] != null ? "  /  " + KeybindManager.DisplayName(Keys[i, 2]) : "");
            if (!opened) return;
            UiMotion.On(UiKit.RootOf(panel)).Pop();
            UiMotion.On(UiKit.RootOf(list)).Pop(0.05f);
            for (int i = 0; i < buttons.Length; i++) buttons[i].Motion.Pop(0.05f + i * 0.04f);
        }
    }
}
