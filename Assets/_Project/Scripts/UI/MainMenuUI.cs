using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>The main menu, the only object of the MainMenu scene. Builds its stage, camera and pages when play starts.</summary>
    [DisallowMultipleComponent]
    public class MainMenuUI : MonoBehaviour
    {
        void Start()
        {
            Time.timeScale = 1f;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            AudioManager.Ensure();
            AudioManager.PlayMusic("menu");

            MenuStage stage = MenuStage.Create();
            UiStack stack = UiStack.Create("Menu", transform, 10);
            Image shade = UiKit.Shape("Shade", stack.transform, UiSprites.Shadow, UiKit.Fade(UiKit.Ink, 0.55f)); // calms the picture behind the buttons
            shade.type = Image.Type.Sliced;
            shade.pixelsPerUnitMultiplier = UiSprites.CornerRadius / 420f;
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = UiKit.TopLeft;
            shade.rectTransform.offsetMin = new Vector2(-500f, -400f);
            shade.rectTransform.offsetMax = new Vector2(1000f, 400f);

            SettingsUI settings = SettingsUI.Create(stack);
            UiScreen controls = TouchInput.IsActive ? TouchControlsUI.Create(stack) : KeybindSettingsUI.Create(stack);
            CustomMatchPage custom = CustomMatchPage.Create(stack, stage);
            stack.Push(TitlePage.Create(stack, stage, custom, controls, settings));
        }

        /// <summary>Title and the five big buttons.</summary>
        sealed class TitlePage : UiScreen
        {
            MenuStage stage;
            RectTransform top, bottom, club;
            ToyButton[] buttons;
            TMP_Text hint;

            protected override bool CanGoBack => false;

            public static TitlePage Create(UiStack stack, MenuStage stage, UiScreen custom, UiScreen controls, UiScreen settings)
            {
                TitlePage page = Create<TitlePage>(stack);
                page.stage = stage;
                page.buttons[1].Clicked += () => stack.Push(custom);
                page.buttons[2].Clicked += () => stack.Push(controls);
                page.buttons[3].Clicked += () => stack.Push(settings);
                return page;
            }

            protected override void Build()
            {
                top = Word("FLOP", UiKit.Yellow, -64f, 4f, 190f);
                bottom = Word("STOMPERS", UiKit.Coral, -214f, -2.5f, 125f);
                club = UiKit.Place(UiKit.Tag(transform, "VINYL TOY FIGHT CLUB", 30f, UiKit.Teal, 1.5f), UiKit.TopLeft, new Vector2(110f, -400f), new Vector2(470f, 58f));

                bool phone = TouchInput.IsActive; // phone apps have no Quit, which leaves room for bigger buttons
                buttons = new ToyButton[phone ? 4 : 5];
                Button(0, "Quick Play", UiKit.Yellow, -482f, 540f, 116f, 54f, QuickPlay);
                Button(1, "Custom Match", UiKit.Coral, phone ? -622f : -616f, 480f, phone ? 112f : 84f, 40f, null);
                Button(2, "Controls", UiKit.Blue, phone ? -752f : -716f, 440f, phone ? 112f : 84f, 40f, null);
                Button(3, "Settings", UiKit.Teal, phone ? -882f : -816f, 400f, phone ? 112f : 84f, 40f, null);
                if (!phone) Button(4, "Quit", UiKit.PlumLight, -916f, 360f, 84f, 40f, Quit);
                First = buttons[0];

                hint = UiKit.Label(transform, "", 26f, UiKit.Cream, TextAlignmentOptions.Right, true);
                UiKit.Place(hint, UiKit.BottomRight, new Vector2(-48f, 30f), new Vector2(760f, 40f));
            }

            RectTransform Word(string text, Color color, float y, float tilt, float size)
            {
                TMP_Text word = UiKit.Label(transform, text, size, color, TextAlignmentOptions.Left, true);
                UiKit.Place(word, UiKit.TopLeft, UiKit.Left, new Vector2(96f, y - 75f), new Vector2(860f, 170f));
                word.rectTransform.localRotation = Quaternion.Euler(0f, 0f, tilt);
                UiMotion.On(word).TiltTo(tilt, true);
                return word.rectTransform;
            }

            void Button(int index, string text, Color color, float y, float width, float height, float size, System.Action clicked)
            {
                buttons[index] = ToyButton.Create(transform, text, color, size, clicked, 34f);
                UiKit.Place(buttons[index], UiKit.TopLeft, UiKit.Left, new Vector2(100f, y - height * 0.5f), new Vector2(width, height)).Animate();
            }

            protected override void OnShown(bool opened)
            {
                if (stage != null) stage.ShowGroup();
                UiMotion.On(top).SlideFrom(new Vector2(-900f, 0f), 0.05f);
                UiMotion.On(bottom).SlideFrom(new Vector2(-900f, 0f), 0.15f);
                UiMotion.On(club).TiltTo(1.5f, true).Pop(0.35f);
                for (int i = 0; i < buttons.Length; i++) buttons[i].Motion.SlideFrom(new Vector2(-700f, 0f), 0.2f + i * 0.06f);
                Refresh();
            }

            void OnEnable() => KeybindManager.Changed += Refresh;
            void OnDisable() => KeybindManager.Changed -= Refresh;

            void Refresh()
            {
                if (hint != null) hint.text = TouchInput.IsActive && !KeybindManager.UsingGamepad ? "" : KeybindManager.UsingGamepad ? "Stick: choose    A: select    B: back" : "Arrows or mouse: choose    Enter: select    Esc: back";
            }

            static void QuickPlay() => GameFlow.StartMatch(new MatchSetup { Arena = GameFlow.RandomArena() });

            static void Quit()
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        /// <summary>Everything about the next match on one page, with the fighter on the turntable beside it.</summary>
        sealed class CustomMatchPage : UiScreen
        {
            const int Characters = 10;
            const float Width = 940f, RowHeight = 82f, Gap = 12f;

            static readonly string[] Modes = { "Rounds", "Stocks" }, OneToFive = { "1", "2", "3", "4", "5" }, Bots = { "1", "2", "3", "4" }, Levels = { "Easy", "Mid", "Hard" };

            // Kept while the game runs, so the page opens the way it was left.
            static int character, arena, mode, goal = 2, bots = 3, level = 1;

            MenuStage stage;
            RectTransform panel, plate;
            ToyChoice goalRow;
            TMP_Text fighterName, tagline;
            int rows;

            public static CustomMatchPage Create(UiStack stack, MenuStage stage)
            {
                CustomMatchPage page = Create<CustomMatchPage>(stack);
                page.stage = stage;
                return page;
            }

            protected override void Build()
            {
                panel = UiKit.Panel("Panel", transform, UiKit.PlumDark, 44f);
                UiKit.Place(UiKit.RootOf(panel), UiKit.Left, new Vector2(70f, -10f), new Vector2(Width, 826f));
                UiKit.Place(UiKit.Tag(panel, "CUSTOM MATCH", 52f, UiKit.Coral), UiKit.Top, UiKit.Middle, new Vector2(0f, 4f), new Vector2(560f, 92f));

                First = Row("Fighter", CharacterNames(), character, i => { character = i; ShowFighter(); });
                Row("Arena", ArenaNames(), arena, i => arena = i);
                Row("Mode", Modes, mode, i => { mode = i; NameGoal(); });
                goalRow = Row("", OneToFive, goal, i => goal = i);
                Row("Bots", Bots, bots, i => bots = i);
                Row("Difficulty", Levels, level, i => level = i);
                NameGoal();

                UiKit.Place(ToyButton.Create(panel, "FIGHT!", UiKit.Yellow, 56f, Fight, 34f), UiKit.Bottom, new Vector2(130f, 26f), new Vector2(560f, 116f)).Animate();
                UiKit.Place(ToyButton.Create(panel, "Back", UiKit.PlumLight, 36f, Back), UiKit.Bottom, new Vector2(-300f, 26f), new Vector2(260f, 84f)).Animate();

                plate = UiKit.Panel("Plate", transform, UiKit.PlumDark, 34f);
                UiKit.Place(UiKit.RootOf(plate), UiKit.BottomRight, new Vector2(-90f, 60f), new Vector2(720f, 156f));
                fighterName = UiKit.Place(UiKit.Label(plate, "", 58f, UiKit.Yellow, TextAlignmentOptions.Center, true), UiKit.Top, new Vector2(0f, -10f), new Vector2(660f, 72f));
                tagline = UiKit.Place(UiKit.Label(plate, "", 28f, UiKit.Cream), UiKit.Bottom, new Vector2(0f, 14f), new Vector2(660f, 42f));
            }

            ToyChoice Row(string title, string[] options, int index, System.Action<int> changed)
            {
                ToyChoice row = ToyChoice.Create(panel, title, options, index, changed, 0.32f);
                UiKit.Place(row, UiKit.Top, new Vector2(0f, -80f - rows++ * (RowHeight + Gap)), new Vector2(Width - 80f, RowHeight)).Animate();
                return row;
            }

            void NameGoal() => goalRow.Title = mode == 0 ? "Rounds to Win" : "Stocks";

            static string[] CharacterNames()
            {
                var names = new string[Characters + 1];
                names[0] = "Random";
                for (int i = 0; i < Characters; i++) names[i + 1] = CharacterLook.NameOf((CharacterId)i);
                return names;
            }

            static string[] ArenaNames()
            {
                var names = new string[4];
                names[0] = "Random";
                for (int i = 0; i < 3; i++)
                {
                    ArenaDefinitionSO definition = ArenaDefinitionSO.CreateDefault((ArenaId)i);
                    names[i + 1] = definition.DisplayName;
                    Destroy(definition);
                }
                return names;
            }

            static CharacterId? Chosen => character == 0 ? (CharacterId?)null : (CharacterId)(character - 1);

            protected override void OnShown(bool opened)
            {
                ShowFighter();
                if (opened) UiMotion.On(UiKit.RootOf(panel)).SlideFrom(new Vector2(-300f, 0f)).SetAlpha(0f).FadeTo(1f);
            }

            void ShowFighter()
            {
                CharacterId? chosen = Chosen;
                stage.ShowOne(chosen);
                fighterName.text = chosen.HasValue ? CharacterLook.NameOf(chosen.Value) : "Surprise Me";
                fighterName.color = chosen.HasValue ? Color.Lerp(CharacterLook.ColorOf(chosen.Value), Color.white, 0.25f) : UiKit.Yellow;
                tagline.text = chosen.HasValue ? CharacterLook.TaglineOf(chosen.Value) : "Somebody will turn up. Somebody always does.";
                UiMotion.On(UiKit.RootOf(plate)).Punch(0.6f);
            }

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            static void Clear()
            {
                character = arena = mode = 0;
                goal = 2;
                bots = 3;
                level = 1;
            }

            static void Fight() => GameFlow.StartMatch(new MatchSetup
            {
                Arena = arena == 0 ? GameFlow.RandomArena() : (ArenaId)(arena - 1),
                Mode = (MatchMode)mode,
                RoundsToWin = goal + 1,
                Stocks = goal + 1,
                Bots = bots + 1,
                Difficulty = (BotDifficulty)level,
                PlayerCharacter = Chosen
            });
        }
    }
}
