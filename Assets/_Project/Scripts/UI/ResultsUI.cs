using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>After the last round: winner, podium, scoreboard, and what to do next.</summary>
    sealed class ResultsUI : UiScreen
    {
        const float BoardWidth = 1060f, BoardHeight = 610f, SideWidth = 640f, Between = 32f;
        const float RowHeight = 88f, RowGap = 8f;

        RectTransform board, side, titleTag;
        TMP_Text winner, quip;
        PodiumStage podium;
        ToyButton[] buttons;
        readonly List<UiMotion> rows = new List<UiMotion>();

        protected override bool CanGoBack => false;

        public static ResultsUI Create(UiStack stack) => Create<ResultsUI>(stack);

        protected override void Build()
        {
            float left = -(BoardWidth + SideWidth + Between) * 0.5f;
            winner = UiKit.Label(transform, "", 104f, UiKit.Yellow, TextAlignmentOptions.Center, true);
            UiKit.Place(winner, UiKit.Middle, new Vector2(0f, 442f), new Vector2(1640f, 124f));
            quip = UiKit.Label(transform, "", 38f, UiKit.Cream);
            UiKit.Place(quip, UiKit.Middle, new Vector2(0f, 354f), new Vector2(1500f, 50f));

            board = UiKit.Panel("Board", transform, UiKit.PlumDark, 44f);
            UiKit.Place(UiKit.RootOf(board), UiKit.Middle, UiKit.TopLeft, new Vector2(left, 306f), new Vector2(BoardWidth, BoardHeight));
            side = UiKit.Panel("Podium", transform, UiKit.PlumDark, 44f);
            UiKit.Place(UiKit.RootOf(side), UiKit.Middle, UiKit.TopLeft, new Vector2(left + BoardWidth + Between, 306f), new Vector2(SideWidth, BoardHeight));

            buttons = new ToyButton[3];
            Button(0, "Rematch", UiKit.Yellow, -430f, GameFlow.Rematch);
            Button(1, "Next Arena", UiKit.Teal, 0f, GameFlow.NextRandomArena);
            Button(2, "Menu", UiKit.PlumLight, 430f, GameFlow.ToMenu);
            First = buttons[0];
        }

        void Button(int index, string text, Color color, float x, System.Action clicked)
        {
            buttons[index] = ToyButton.Create(transform, text, color, 44f, clicked, 34f);
            UiKit.Place(buttons[index], UiKit.Middle, new Vector2(x, -412f), new Vector2(400f, 104f)).Animate();
        }

        /// <summary>Fills the page. Call once, before opening it.</summary>
        public void Fill(MatchManager match, MatchEntrant best)
        {
            bool stocks = match.Setup.Mode == MatchMode.Stocks;
            winner.text = best == null ? "NOBODY WINS!" : best.IsPlayer ? "YOU WIN!" : best.Name.ToUpperInvariant() + " WINS!";
            winner.color = best == null ? UiKit.Yellow : Color.Lerp(best.Color, Color.white, 0.25f);
            quip.text = best == null ? "Everybody loses together. How nice." : "\"" + CharacterLook.VictoryQuipOf(best.Character) + "\"";

            Head("K.O.s", 0);
            Head("Falls", 1);
            Head("Damage", 2);
            Head(stocks ? "Stocks" : "Rounds", 3);
            for (int i = 0; i < match.Ranking.Count; i++) Row(match.Ranking[i], i, i == match.Ranking.Count - 1, stocks);

            RectTransform frame = UiKit.Fill(UiKit.Box("Frame", side, UiKit.Plum, 32f), 14f, 14f, 14f, 14f).rectTransform;
            frame.gameObject.AddComponent<Mask>();
            podium = PodiumStage.Create(match.Ranking);
            var picture = UiKit.Fill(UiKit.Empty("Picture", frame)).gameObject.AddComponent<RawImage>();
            picture.texture = podium.Picture;
            picture.raycastTarget = false;
        }

        static float ColumnX(int column) => BoardWidth - 28f - (4 - column) * 134f;

        void Head(string text, int column)
        {
            TMP_Text head = UiKit.Label(board, text, 27f, UiKit.Lilac);
            UiKit.Place(head, UiKit.TopLeft, new Vector2(ColumnX(column), -20f), new Vector2(128f, 48f));
        }

        void Row(MatchEntrant e, int place, bool last, bool stocks)
        {
            Image row = UiKit.Box(e.Name, board, e.IsPlayer ? UiKit.PlumLight : UiKit.Plum, 28f);
            UiKit.Place(row, UiKit.Top, new Vector2(0f, -76f - place * (RowHeight + RowGap)), new Vector2(BoardWidth - 48f, RowHeight));
            if (place == 0)
                UiKit.Place(UiKit.Shape("Crown", row.transform, UiSprites.Crown, UiKit.Yellow), UiKit.Left, UiKit.Middle, new Vector2(46f, 0f), new Vector2(60f, 60f));
            TMP_Text rank = UiKit.Label(row.transform, (place + 1).ToString(), 44f, place == 0 ? UiKit.Ink : UiKit.Lilac);
            UiKit.Place(rank, UiKit.Left, UiKit.Middle, new Vector2(46f, place == 0 ? -6f : 0f), new Vector2(56f, place == 0 ? 34f : 56f));
            var face = new FaceBadge(row.transform, e.Color) { KnockedOut = last && place > 0 };
            UiKit.Place(face.Rect, UiKit.Left, UiKit.Middle, new Vector2(124f, 0f), new Vector2(68f, 68f));
            TMP_Text name = UiKit.Label(row.transform, e.IsPlayer ? e.Name + " (You)" : e.Name, 34f, e.IsPlayer ? UiKit.Yellow : UiKit.Cream, TextAlignmentOptions.Left);
            UiKit.Place(name, UiKit.Left, new Vector2(174f, 0f), new Vector2(ColumnX(0) - 24f - 174f - 10f, 60f));
            Value(row, 0, e.Eliminations);
            Value(row, 1, e.Falls);
            Value(row, 2, Mathf.RoundToInt(e.DamageDealt));
            Value(row, 3, stocks ? e.StocksLeft : e.RoundWins);
            rows.Add(UiMotion.On(row));
        }

        static void Value(Image row, int column, int value)
        {
            TMP_Text number = UiKit.Label(row.transform, value.ToString(), 36f, UiKit.Cream);
            UiKit.Place(number, UiKit.Left, new Vector2(ColumnX(column) - 24f, 0f), new Vector2(128f, 56f));
        }

        protected override void OnShown(bool opened)
        {
            if (!opened) return;
            UiMotion.On(winner).Pop(0.1f);
            UiMotion.On(quip).Pop(0.35f);
            UiMotion.On(UiKit.RootOf(board)).SlideFrom(new Vector2(-1500f, 0f), 0.1f);
            UiMotion.On(UiKit.RootOf(side)).SlideFrom(new Vector2(1500f, 0f), 0.1f);
            for (int i = 0; i < rows.Count; i++) rows[i].Pop(0.3f + (rows.Count - 1 - i) * 0.09f); // the winner last
            for (int i = 0; i < buttons.Length; i++) buttons[i].Motion.Pop(0.9f + i * 0.07f);
        }

        void OnDestroy()
        {
            if (podium != null) Destroy(podium.gameObject);
        }
    }

    /// <summary>A little set far below the arena (and below the parked fighters) with the best three on a podium, filmed into a texture.</summary>
    [DisallowMultipleComponent]
    sealed class PodiumStage : MonoBehaviour
    {
        const int PictureWidth = 1024, PictureHeight = 960;
        const float Depth = -800f;

        static readonly Vector3[] Steps = { new Vector3(0f, 0.8f, 0f), new Vector3(-1.05f, 0.5f, 0.1f), new Vector3(1.05f, 0.3f, 0.1f) };
        static readonly string[] Colors = { "gold", "steel", "rust" };

        public RenderTexture Picture { get; private set; }

        public static PodiumStage Create(IReadOnlyList<MatchEntrant> ranking)
        {
            var stage = new GameObject("Podium Stage").AddComponent<PodiumStage>();
            stage.transform.position = new Vector3(0f, Depth, 0f);
            stage.Build(ranking);
            return stage;
        }

        void Build(IReadOnlyList<MatchEntrant> ranking)
        {
            for (int i = 0; i < Steps.Length && i < ranking.Count; i++)
            {
                float height = Steps[i].y;
                ToyShapes.Decoration(PrimitiveType.Cylinder, "Step", transform, new Vector3(Steps[i].x, height * 0.5f, Steps[i].z), new Vector3(1f, height * 0.5f, 1f), Colors[i]);
                Transform figure = CharacterPreview.CreateStatic(ranking[i].Character, transform).transform;
                figure.localPosition = Steps[i];
                figure.localRotation = Quaternion.Euler(0f, 180f + (i == 1 ? -14f : i == 2 ? 14f : 0f), 0f);
                figure.GetComponent<CharacterPreview>().SetPose(i == 0 ? PreviewPose.Victory : i == 1 ? PreviewPose.Idle : PreviewPose.Defeat);
            }
            ToyShapes.Decoration(PrimitiveType.Cylinder, "Floor", transform, new Vector3(0f, -0.1f, 0f), new Vector3(9f, 0.1f, 9f), "purple");
            ToyShapes.Decoration(PrimitiveType.Cube, "Wall", transform, new Vector3(0f, 2f, 3f), new Vector3(14f, 8f, 0.2f), "purple");
            Lamp(new Vector3(-1.8f, 3.6f, -2.8f), ToyMaterials.Rgb(0xFFE2B8), 14f);
            Lamp(new Vector3(2.4f, 2.6f, 1.6f), ToyMaterials.Rgb(0x8FB4FF), 9f);

            Picture = new RenderTexture(PictureWidth, PictureHeight, 24) { name = "Podium", antiAliasing = 4 };
            var eye = new GameObject("Podium Camera").AddComponent<Camera>();
            eye.transform.SetParent(transform, false);
            eye.transform.localPosition = new Vector3(0f, 1.75f, -5.6f);
            eye.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
            eye.fieldOfView = 34f;
            eye.nearClipPlane = 0.3f;
            eye.farClipPlane = 20f;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = UiKit.Plum;
            eye.targetTexture = Picture;
        }

        void Lamp(Vector3 position, Color color, float intensity)
        {
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(transform, false);
            lamp.transform.localPosition = position;
            lamp.type = LightType.Point;
            lamp.range = 9f;
            lamp.color = color;
            lamp.intensity = intensity;
        }

        void OnDestroy()
        {
            if (Picture == null) return;
            Picture.Release();
            Destroy(Picture);
        }
    }
}
