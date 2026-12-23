using TMPro;
using UnityEngine;

namespace Brawler
{
    /// <summary>The last few eliminations in the top right corner, newest on top.</summary>
    sealed class KillFeedView
    {
        const int Lines = 4;
        const float Seconds = 5f, Width = 600f, Height = 72f, Gap = 10f;

        sealed class Line
        {
            public UiMotion Motion;
            public FaceBadge Attacker, Victim;
            public TMP_Text Text;
            public float Left;
        }

        readonly Line[] lines = new Line[Lines]; // sorted, newest first

        public KillFeedView(RectTransform canvas)
        {
            if (TouchInput.IsActive) // smaller, between the pause button and the thumb
            {
                canvas = UiKit.Place(UiKit.Empty("Kill Feed", canvas), UiKit.TopRight, new Vector2(0f, -118f), Vector2.zero);
                canvas.localScale = Vector3.one * 0.86f;
            }
            for (int i = 0; i < Lines; i++)
            {
                var line = new Line();
                RectTransform root = UiKit.Box("Feed", canvas, UiKit.Fade(UiKit.PlumDark, 0.9f), 24f).rectTransform;
                UiKit.Place(root, UiKit.TopRight, At(i), new Vector2(Width, Height));
                line.Attacker = new FaceBadge(root, Color.white);
                UiKit.Place(line.Attacker.Rect, UiKit.Left, new Vector2(10f, 0f), new Vector2(52f, 52f));
                line.Victim = new FaceBadge(root, Color.white) { KnockedOut = true };
                UiKit.Place(line.Victim.Rect, UiKit.Right, new Vector2(-10f, 0f), new Vector2(52f, 52f));
                line.Text = UiKit.Paragraph(root, "", TouchInput.IsActive ? 32f : 25f, UiKit.Cream, TextAlignmentOptions.Center);
                line.Motion = UiMotion.On(root);
                root.gameObject.SetActive(false);
                lines[i] = line;
            }
        }

        static Vector2 At(int index) => new Vector2(-24f, -24f - index * (Height + Gap));

        public void Add(string sentence, MatchEntrant attacker, MatchEntrant victim)
        {
            Line line = lines[Lines - 1];
            for (int i = Lines - 1; i > 0; i--)
            {
                lines[i] = lines[i - 1];
                lines[i].Motion.Home = At(i);
            }
            lines[0] = line;
            line.Left = Seconds;
            line.Attacker.Rect.gameObject.SetActive(attacker != null);
            line.Victim.Rect.gameObject.SetActive(victim != null);
            if (attacker != null) line.Attacker.Color = attacker.Color;
            if (victim != null) line.Victim.Color = victim.Color;
            UiKit.Fill(line.Text, attacker != null ? 72f : 20f, 4f, victim != null ? 72f : 20f, 4f);
            line.Text.text = sentence;
            line.Motion.gameObject.SetActive(true);
            line.Motion.Home = At(0);
            line.Motion.SetAlpha(1f).SlideFrom(new Vector2(Width + 60f, 0f));
        }

        public void Tick(float dt)
        {
            for (int i = 0; i < Lines; i++)
            {
                Line line = lines[i];
                if (!line.Motion.gameObject.activeSelf) continue;
                if (line.Left > 0f)
                {
                    line.Left -= dt;
                    if (line.Left <= 0f) line.Motion.FadeTo(0f, 0.4f);
                }
                else if (line.Motion.IsHidden) line.Motion.gameObject.SetActive(false);
            }
        }
    }
}
