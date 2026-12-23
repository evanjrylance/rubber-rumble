using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>White shapes for the interface, drawn once in code from distance functions. Images tint them.</summary>
    static class UiSprites
    {
        const int Size = 128, Half = Size / 2;
        /// <summary>Corner radius of Round and Shadow at a pixels-per-unit multiplier of 1.</summary>
        public const float CornerRadius = Half;

        static Sprite round, shadow, ring, glow, triangle, star, crown, burst, cross;

        /// <summary>A rounded box of any size (nine slices). As a simple image it is a disc.</summary>
        public static Sprite Round => Get(ref round, "UI Round", Half - 1, (x, y) => Edge(Length(x, y) - 63f));
        /// <summary>The same with a wide soft edge, for shadows.</summary>
        public static Sprite Shadow => Get(ref shadow, "UI Shadow", Half - 1, (x, y) => Soft(1f - Length(x, y) / 63f));
        public static Sprite Ring => Get(ref ring, "UI Ring", 0, (x, y) => Edge(Mathf.Abs(Length(x, y) - 55f) - 7f));
        public static Sprite Glow => Get(ref glow, "UI Glow", 0, (x, y) => { float a = Mathf.Clamp01(1f - Length(x, y) / 63f); return a * a; });
        /// <summary>Points up.</summary>
        public static Sprite Triangle => Get(ref triangle, "UI Triangle", 0, (x, y) => Edge(Polygon(x, y, TrianglePoints) - 8f));
        public static Sprite Star => Get(ref star, "UI Star", 0, (x, y) => Edge(Polygon(x, y, StarPoints) - 6f));
        public static Sprite Crown => Get(ref crown, "UI Crown", 0, (x, y) => Edge(Polygon(x, y, CrownPoints) - 6f));
        /// <summary>A comic-book bang with twelve teeth.</summary>
        public static Sprite Burst => Get(ref burst, "UI Burst", 0, (x, y) => Edge(Polygon(x, y, BurstPoints) - 2f));
        /// <summary>The eye of somebody who is out cold.</summary>
        public static Sprite Cross => Get(ref cross, "UI Cross", 0, (x, y) =>
        {
            float u = (Mathf.Abs(x) + Mathf.Abs(y)) * 0.7071f, v = Mathf.Abs(Mathf.Abs(x) - Mathf.Abs(y)) * 0.7071f;
            return Edge(Length(Mathf.Max(u - 44f, 0f), v) - 14f);
        });

        static readonly Vector2[] TrianglePoints = { new Vector2(-46f, -38f), new Vector2(46f, -38f), new Vector2(0f, 44f) };
        static readonly Vector2[] StarPoints = Spikes(5, 54f, 27f);
        static readonly Vector2[] BurstPoints = Spikes(12, 60f, 44f);
        static readonly Vector2[] CrownPoints =
        {
            new Vector2(-46f, -36f), new Vector2(46f, -36f), new Vector2(54f, 30f), new Vector2(25f, 4f),
            new Vector2(0f, 46f), new Vector2(-25f, 4f), new Vector2(-54f, 30f)
        };

        static Vector2[] Spikes(int count, float outer, float inner)
        {
            var points = new Vector2[count * 2];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = Mathf.PI * (0.5f + i / (float)count), radius = i % 2 == 0 ? outer : inner;
                points[i] = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
            }
            return points;
        }

        internal static float Length(float x, float y) => Mathf.Sqrt(x * x + y * y);
        internal static float Edge(float distance) => Mathf.Clamp01(0.5f - distance);

        static float Soft(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Signed distance to a closed polygon, negative inside.</summary>
        static float Polygon(float x, float y, Vector2[] points)
        {
            float nearest = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
            {
                Vector2 a = points[i], b = points[j];
                float ex = b.x - a.x, ey = b.y - a.y, wx = x - a.x, wy = y - a.y;
                float t = Mathf.Clamp01((wx * ex + wy * ey) / (ex * ex + ey * ey));
                nearest = Mathf.Min(nearest, Length(wx - ex * t, wy - ey * t));
                if (a.y > y != b.y > y && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside ? -nearest : nearest;
        }

        internal static Sprite Get(ref Sprite made, string name, int border, Func<float, float, float> alpha)
        {
            if (made != null) return made; // a destroyed sprite compares equal to null, so a new session draws it again
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * alpha(x + 0.5f - Half, y + 0.5f - Half)));

            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            made = Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            made.name = name;
            made.hideFlags = HideFlags.DontSave;
            return made;
        }
    }
}
