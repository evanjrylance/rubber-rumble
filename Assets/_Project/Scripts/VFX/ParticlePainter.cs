using System;

namespace Brawler
{
    /// <summary>
    /// Draws the small particle textures: chunky toy-comic shapes with an ink edge, in greys so that the particle
    /// colour tints them. Plain C#, RGBA rows from the bottom up.
    /// </summary>
    public static class ParticlePainter
    {
        public enum Shape { Glow, Puff, Star, Burst, Ring, Shard, Chip, Confetti, Beam, Trail, Drop }

        const float Ink = 0.16f; // brightness of the outline

        public static byte[] Paint(Shape shape, int size)
        {
            var pixels = new byte[size * size * 4];
            float soft = 2.2f / size; // edge width that stays smooth
            for (int py = 0; py < size; py++)
                for (int px = 0; px < size; px++)
                {
                    float x = (px + 0.5f) / size * 2f - 1f, y = (py + 0.5f) / size * 2f - 1f;
                    float shade = 1f, alpha;
                    switch (shape)
                    {
                        case Shape.Glow:
                        {
                            float r = Length(x, y);
                            alpha = Clamp(1f - r);
                            alpha = alpha * alpha * (0.6f + 0.4f * alpha) + 0.35f * Edge(r - 0.28f, 0.2f) * alpha;
                            break;
                        }
                        case Shape.Puff:
                            alpha = Puff(x, y, soft, out shade);
                            break;
                        case Shape.Star:
                        {
                            float d = StarDistance(x, y + 0.04f, 0.74f, 0.46f) - 0.1f;
                            alpha = Edge(d, soft);
                            shade = Outlined(d, 0.13f, soft, 0.9f + 0.1f * Clamp(y + 0.6f));
                            break;
                        }
                        case Shape.Burst:
                        {
                            float d = BurstDistance(x, y, 0.92f, 0.56f);
                            alpha = Edge(d, soft);
                            float inner = BurstDistance(x * 1.55f, y * 1.55f, 0.92f, 0.5f);
                            shade = Outlined(d, 0.06f, soft, Mix(0.72f, 1f, Edge(inner, soft * 2f)));
                            break;
                        }
                        case Shape.Ring:
                        {
                            float r = Length(x, y), d = Math.Abs(r - 0.8f) - 0.1f;
                            alpha = Edge(d, 0.05f) + 0.25f * Clamp(1f - Math.Abs(r - 0.62f) / 0.3f) * Clamp(1f - r);
                            break;
                        }
                        case Shape.Shard:
                        {
                            // An uneven triangle with one bright facet.
                            x *= 1.3f;
                            y = y * 1.3f + 0.22f;
                            float d = Math.Max(Math.Max(-y - 0.72f, x * 0.86f + y * 0.42f - 0.36f), -x * 0.93f + y * 0.3f - 0.44f);
                            alpha = Edge(d, soft) * 0.92f;
                            shade = Math.Max(x * 0.5f + y * 0.6f > 0f ? 1f : 0.78f, Edge(-d - 0.09f, soft));
                            break;
                        }
                        case Shape.Chip:
                        {
                            float d = Box(x, y, 0.62f, 0.5f, 0.22f);
                            alpha = Edge(d, soft);
                            shade = Outlined(d, 0.12f, soft, y > 0.12f ? 1f : 0.8f);
                            break;
                        }
                        case Shape.Confetti:
                        {
                            float d = Box(x, y, 0.82f, 0.5f, 0.16f);
                            alpha = Edge(d, soft);
                            shade = 0.86f + 0.14f * Clamp(0.5f + x * 0.8f);
                            break;
                        }
                        case Shape.Beam:
                        {
                            // Across: a solid body with soft sides. Along: closed at the bottom, fading to the top.
                            float across = Clamp((0.92f - Math.Abs(x)) / 0.45f), along = Clamp((y + 1f) / 0.12f) * Clamp((1f - y) / 1.1f);
                            alpha = across * across * (3f - 2f * across) * along;
                            break;
                        }
                        case Shape.Trail:
                        {
                            float a = Clamp((0.95f - Math.Abs(y)) / 0.5f);
                            alpha = a * a * (3f - 2f * a);
                            break;
                        }
                        default: // Drop
                        {
                            float r = Length(x, y), d = r - 0.7f;
                            alpha = Edge(d, soft * 1.5f);
                            shade = Mix(0.82f, 1f, Edge(Length(x + 0.22f, y - 0.26f) - 0.2f, 0.12f));
                            break;
                        }
                    }
                    int at = (py * size + px) * 4;
                    pixels[at] = pixels[at + 1] = pixels[at + 2] = ToByte(shade);
                    pixels[at + 3] = ToByte(alpha);
                }
            return pixels;
        }

        /// <summary>A cloud of six balls, lit from above.</summary>
        static float Puff(float x, float y, float soft, out float shade)
        {
            float d = 10f, light = 0f, weight = 0f;
            for (int i = 0; i < 7; i++)
            {
                float angle = i * 1.047f + 0.35f, reach = i == 6 ? 0f : 0.44f + 0.05f * (i % 3);
                float radius = i == 6 ? 0.5f : 0.34f + 0.05f * (i % 2);
                float cx = (float)Math.Cos(angle) * reach, cy = (float)Math.Sin(angle) * reach;
                float ball = Length(x - cx, y - cy) - radius;
                d = Math.Min(d, ball);
                float near = Clamp(-ball / radius);
                float w = near * near + 0.0001f;
                light += w * Clamp(0.55f + 0.5f * (y - cy) / radius);
                weight += w;
            }
            shade = Mix(0.74f, 1f, light / weight);
            shade = Mix(shade * 0.72f, shade, Edge(d + 0.05f, 0.05f)); // quiet edge instead of hard ink
            return Edge(d, soft * 2f);
        }

        /// <summary>Fill inside, ink within the width of the edge.</summary>
        static float Outlined(float distance, float width, float soft, float fill) => Mix(Ink, fill, Edge(distance + width, soft));

        /// <summary>1 inside, 0 outside, smooth over the width.</summary>
        static float Edge(float distance, float width)
        {
            float t = Clamp(0.5f - distance / width);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Signed distance to a five-pointed star.</summary>
        static float StarDistance(float x, float y, float radius, float inner)
        {
            double sector = Math.PI * 0.4, angle = Math.Atan2(x, y);
            angle = Math.Abs(angle - sector * Math.Round(angle / sector)); // 0 at a tip, 36 degrees in a notch
            float r = Length(x, y), px = (float)Math.Sin(angle) * r, py = (float)Math.Cos(angle) * r;
            float nx = (float)Math.Sin(sector * 0.5) * radius * inner, ny = (float)Math.Cos(sector * 0.5) * radius * inner;
            return Segment(px, py, 0f, radius, nx, ny);
        }

        /// <summary>A comic explosion with uneven spikes.</summary>
        static float BurstDistance(float x, float y, float radius, float inner)
        {
            const int spikes = 11;
            double sector = Math.PI * 2.0 / spikes, angle = Math.Atan2(x, y);
            int spike = (int)Math.Round(angle / sector);
            double off = angle - sector * spike;
            int id = ((spike % spikes) + spikes) % spikes;
            float tip = radius * (0.84f + 0.16f * (((id * 7) % 5) / 4f));
            float r = Length(x, y), px = (float)Math.Abs(Math.Sin(off)) * r, py = (float)Math.Cos(off) * r;
            float nx = (float)Math.Sin(sector * 0.5) * radius * inner, ny = (float)Math.Cos(sector * 0.5) * radius * inner;
            return Segment(px, py, 0f, tip, nx, ny);
        }

        /// <summary>Distance to the line from the tip (ax, ay) to the notch (bx, by). Negative on the centre's side.</summary>
        static float Segment(float px, float py, float ax, float ay, float bx, float by)
        {
            float ex = bx - ax, ey = by - ay, wx = px - ax, wy = py - ay;
            float t = Clamp((wx * ex + wy * ey) / (ex * ex + ey * ey));
            float d = Length(wx - ex * t, wy - ey * t);
            return ex * wy - ey * wx > 0f ? d : -d;
        }

        static float Box(float x, float y, float halfX, float halfY, float round)
        {
            float qx = Math.Abs(x) - halfX + round, qy = Math.Abs(y) - halfY + round;
            return Length(Math.Max(qx, 0f), Math.Max(qy, 0f)) + Math.Min(Math.Max(qx, qy), 0f) - round;
        }

        static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
        static float Clamp(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static byte ToByte(float v) => (byte)(Clamp(v) * 255f + 0.5f);
    }
}
