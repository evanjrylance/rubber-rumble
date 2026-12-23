using TMPro;
using UnityEngine;

namespace Brawler
{
    /// <summary>The controls page on a phone: what every button does, and how the pad should lie in the hands.</summary>
    sealed class TouchControlsUI : UiScreen
    {
        const float ListWidth = 1000f, SideWidth = 760f, Height = 880f, Between = 32f, RowHeight = 68f;

        /// <summary>Move, then how to do it. The pause menu shows the same list.</summary>
        public static readonly string[,] Moves =
        {
            { "Move", "Slide your thumb" }, { "Run", "Push the stick all the way" }, { "Punch", "Tap" }, { "Haymaker", "Hold Punch" },
            { "Kick", "Tap" }, { "Roundhouse", "Hold Kick" }, { "Dropkick", "Jump, then Kick" }, { "Grab, lift, throw", "Tap Grab three times" },
            { "Dodge", "Swipe beside the buttons" }, { "Block", "Hold beside the buttons" }, { "Taunt", "Tap your own card" }
        };

        static readonly string[] Sizes = { "Small", "Medium", "Large" }, Hands = { "Right", "Left" }, OffOn = { "Off", "On" };

        RectTransform list, side;

        public static TouchControlsUI Create(UiStack stack) => Create<TouchControlsUI>(stack);

        protected override void Build()
        {
            float left = -(ListWidth + SideWidth + Between) * 0.5f;
            list = UiKit.Panel("Moves", transform, UiKit.PlumDark, 44f);
            UiKit.Place(UiKit.RootOf(list), UiKit.Middle, UiKit.Left, new Vector2(left, -16f), new Vector2(ListWidth, Height));
            UiKit.Place(UiKit.Tag(list, "HOW TO FIGHT", 50f, UiKit.Blue), UiKit.Top, UiKit.Middle, new Vector2(0f, 4f), new Vector2(480f, 88f));
            FillList(list, 84f, RowHeight, 34f, 48f);

            side = UiKit.Panel("Pad", transform, UiKit.PlumDark, 44f);
            UiKit.Place(UiKit.RootOf(side), UiKit.Middle, UiKit.Left, new Vector2(left + ListWidth + Between, -16f), new Vector2(SideWidth, Height));
            UiKit.Place(UiKit.Tag(side, "YOUR PAD", 44f, UiKit.Coral, 2f), UiKit.Top, UiKit.Middle, new Vector2(0f, 4f), new Vector2(340f, 80f));
            First = Row(0, ToyChoice.Create(side, "Buttons", Sizes, GameSettings.TouchSize, i => GameSettings.TouchSize = i, 0.42f));
            Row(1, ToyChoice.Create(side, "Punching Hand", Hands, GameSettings.LeftHanded ? 1 : 0, i => GameSettings.LeftHanded = i == 1, 0.42f));
            if (Application.platform != RuntimePlatform.WebGLPlayer) // a web page may not shake an iPhone
                Row(2, ToyChoice.Create(side, "Vibration", OffOn, GameSettings.Vibration ? 1 : 0, i => GameSettings.Vibration = i == 1, 0.42f));
            UiKit.Place(ToyButton.Create(side, "Back", UiKit.Yellow, 44f, Back, 32f), UiKit.Bottom, new Vector2(0f, 40f), new Vector2(420f, 116f)).Animate();
        }

        /// <summary>Writes the moves into a panel, one per line.</summary>
        public static void FillList(RectTransform panel, float top, float rowHeight, float textSize, float margin)
        {
            for (int i = 0; i < Moves.GetLength(0); i++)
            {
                float y = -top - i * rowHeight, width = panel.rect.width - 2f * margin;
                if (width <= 0f) width = UiKit.RootOf(panel).sizeDelta.x - 2f * margin; // the first layout has not run yet
                TMP_Text move = UiKit.Label(panel, Moves[i, 0], textSize, UiKit.Cream, TextAlignmentOptions.Left);
                UiKit.Place(move, UiKit.TopLeft, new Vector2(margin, y), new Vector2(width * 0.44f, rowHeight));
                TMP_Text how = UiKit.Label(panel, Moves[i, 1], textSize, UiKit.Yellow, TextAlignmentOptions.Right);
                UiKit.Place(how, UiKit.TopRight, new Vector2(-margin, y), new Vector2(width * 0.55f, rowHeight));
            }
        }

        ToyChoice Row(int index, ToyChoice row)
        {
            UiKit.Place(row, UiKit.Top, new Vector2(0f, -100f - index * 140f), new Vector2(SideWidth - 72f, 116f)).Animate();
            return row;
        }

        protected override void OnShown(bool opened)
        {
            if (!opened) return;
            UiMotion.On(UiKit.RootOf(list)).SlideFrom(new Vector2(-300f, 0f)).SetAlpha(0f).FadeTo(1f);
            UiMotion.On(UiKit.RootOf(side)).SlideFrom(new Vector2(300f, 0f)).SetAlpha(0f).FadeTo(1f);
        }

        protected override void OnClosed() => PlayerPrefs.Save();
    }
}
