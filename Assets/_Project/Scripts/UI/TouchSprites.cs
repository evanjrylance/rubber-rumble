using UnityEngine;

namespace Brawler
{
    /// <summary>White pictures for the touch buttons, drawn in code like UiSprites. The space is -64..64, up is positive.</summary>
    static class TouchSprites
    {
        const float Cut = 4f; // width of the lines inside a picture

        static Sprite fist, boot, hand, head, jump, lift, thrown, pause;

        public static Sprite Fist => UiSprites.Get(ref fist, "Touch Fist", 0, (x, y) =>
        {
            float thumb = Bar(x, y, -26f, -8f, 18f, -10f, 9f);
            float fingers = Mathf.Min(Box(x, y, -31f, 18f, 9f, 26f, 8f), Box(x, y, -10.5f, 22f, 9f, 28f, 8f), Box(x, y, 10.5f, 22f, 9f, 28f, 8f), Box(x, y, 31f, 16f, 9f, 24f, 8f));
            return UiSprites.Edge(Mathf.Min(thumb, Without(Mathf.Min(fingers, Box(x, y, 0f, -28f, 39f, 22f, 16f)), thumb)));
        });

        public static Sprite Boot => UiSprites.Get(ref boot, "Touch Boot", 0, (x, y) =>
        {
            float leg = Mathf.Min(Bar(x, y, -20f, 44f, -18f, -8f, 17f), Bar(x, y, -16f, -18f, 30f, -20f, 17f));
            return UiSprites.Edge(Mathf.Min(Without(leg, Box(x, y, 0f, -48f, 100f, 9f, 2f)), Box(x, y, 8f, -46f, 42f, 7f, 6f)));
        });

        public static Sprite Hand => UiSprites.Get(ref hand, "Touch Hand", 0, (x, y) => UiSprites.Edge(Mathf.Min(
            Box(x, y, 0f, -26f, 27f, 26f, 16f), Bar(x, y, -20f, -14f, -32f, 24f, 8.5f), Bar(x, y, -7f, 0f, -11f, 44f, 8.5f),
            Bar(x, y, 9f, 0f, 11f, 46f, 8.5f), Bar(x, y, 21f, -14f, 32f, 28f, 8.5f), Bar(x, y, 20f, -36f, 48f, -10f, 8.5f))));

        /// <summary>A head with a bang in front of it.</summary>
        public static Sprite Head => UiSprites.Get(ref head, "Touch Head", 0, (x, y) =>
        {
            float face = Mathf.Min(Bar(x, y, -10f, 2f, -6f, 2f, 5f), Bar(x, y, 8f, 2f, 10f, 2f, 5f), Bar(x, y, -6f, -20f, 6f, -18f, 4f));
            float skull = Mathf.Max(UiSprites.Length(x + 16f, y + 6f) - 36f, -face);
            return UiSprites.Edge(Mathf.Min(skull, Bar(x, y, 34f, 16f, 54f, 26f, 6f), Bar(x, y, 36f, -6f, 58f, -6f, 6f), Bar(x, y, 34f, -28f, 54f, -38f, 6f), Bar(x, y, 20f, 36f, 30f, 54f, 6f)));
        });

        public static Sprite Jump => UiSprites.Get(ref jump, "Touch Jump", 0, (x, y) => UiSprites.Edge(Mathf.Min(
            Bar(x, y, -34f, -34f, 0f, -2f, 10f), Bar(x, y, 0f, -2f, 34f, -34f, 10f), Bar(x, y, -34f, 2f, 0f, 34f, 10f), Bar(x, y, 0f, 34f, 34f, 2f, 10f))));

        /// <summary>Somebody with a load overhead.</summary>
        public static Sprite Lift => UiSprites.Get(ref lift, "Touch Lift", 0, (x, y) => UiSprites.Edge(Mathf.Min(
            UiSprites.Length(x, y - 4f) - 13f, Bar(x, y, 0f, -24f, 0f, -46f, 13f), Bar(x, y, -10f, -18f, -26f, 22f, 6.5f),
            Bar(x, y, 10f, -18f, 26f, 22f, 6.5f), Bar(x, y, -34f, 42f, 34f, 42f, 13f))));

        public static Sprite Throw => UiSprites.Get(ref thrown, "Touch Throw", 0, (x, y) => UiSprites.Edge(Mathf.Min(
            Bar(x, y, -8f, 0f, 38f, 0f, 10f), Bar(x, y, 18f, 28f, 46f, 0f, 10f), Bar(x, y, 18f, -28f, 46f, 0f, 10f),
            Bar(x, y, -46f, 20f, -20f, 20f, 6f), Bar(x, y, -54f, 0f, -30f, 0f, 6f), Bar(x, y, -46f, -20f, -20f, -20f, 6f))));

        public static Sprite Pause => UiSprites.Get(ref pause, "Touch Pause", 0, (x, y) =>
            UiSprites.Edge(Mathf.Min(Box(x, y, -18f, 0f, 11f, 36f, 8f), Box(x, y, 18f, 0f, 11f, 36f, 8f))));

        /// <summary>Signed distance to a box with round corners: centre, half size, radius.</summary>
        static float Box(float x, float y, float cx, float cy, float width, float height, float radius)
        {
            float dx = Mathf.Abs(x - cx) - width + radius, dy = Mathf.Abs(y - cy) - height + radius;
            return UiSprites.Length(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)) + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
        }

        /// <summary>Signed distance to a line with round ends.</summary>
        static float Bar(float x, float y, float ax, float ay, float bx, float by, float radius)
        {
            float ex = bx - ax, ey = by - ay, t = Mathf.Clamp01(((x - ax) * ex + (y - ay) * ey) / Mathf.Max(ex * ex + ey * ey, 0.001f));
            return UiSprites.Length(x - ax - ex * t, y - ay - ey * t) - radius;
        }

        /// <summary>The first shape with a gap around the second.</summary>
        static float Without(float shape, float other) => Mathf.Max(shape, Cut - other);
    }
}
