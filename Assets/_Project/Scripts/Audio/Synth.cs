using System;

namespace Brawler
{
    public enum Wave { Sine, Triangle, Saw, Pulse }

    /// <summary>Small deterministic noise source, so every start of the game makes the same sounds.</summary>
    public struct SynthNoise
    {
        uint state;

        public SynthNoise(int seed) => state = (uint)seed * 2654435761u ^ 0x9E3779B9u | 1u;

        /// <summary>-1..1.</summary>
        public float Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state * (2f / 4294967296f) - 1f;
        }

        public float Range(float min, float max) => min + (max - min) * (Next() * 0.5f + 0.5f);
    }

    /// <summary>State variable filter that stays stable while its cutoff moves.</summary>
    public struct SynthFilter
    {
        float g, k, a1, a2, a3, s1, s2;
        public float Low, Band, High;

        /// <summary>Q 0.7 = flat, 10 = ringing.</summary>
        public void Set(float cutoff, float q, int rate)
        {
            g = (float)Math.Tan(Math.PI * Math.Min(Math.Max(cutoff, 20f), rate * 0.45f) / rate);
            k = 1f / q;
            a1 = 1f / (1f + g * (g + k));
            a2 = g * a1;
            a3 = g * a2;
        }

        public void Run(float x)
        {
            float v3 = x - s2;
            float v1 = a1 * s1 + a2 * v3;
            float v2 = s2 + a2 * s1 + a3 * v3;
            s1 = 2f * v1 - s1;
            s2 = 2f * v2 - s2;
            Low = v2;
            Band = v1 * k; // peak gain 1
            High = x - k * v1 - v2;
        }
    }

    /// <summary>
    /// Sound building blocks in plain C#: every method adds one layer to a mono buffer. Times in seconds.
    /// No Unity types, so it runs on a worker thread and in the headless tests.
    /// </summary>
    public sealed class Synth
    {
        public readonly int Rate;
        public readonly float[] Data;
        SynthNoise noise;

        public Synth(int rate, float seconds, int seed = 1)
        {
            Rate = rate;
            Data = new float[Math.Max(1, (int)(rate * seconds))];
            noise = new SynthNoise(seed);
        }

        public float Seconds => Data.Length / (float)Rate;
        public float Random(float min, float max) => noise.Range(min, max);

        /// <summary>Attack, then exponential decay. decay = seconds to fall to 37 %.</summary>
        static float Envelope(float t, float dur, float attack, float decay)
        {
            float e = t < attack ? t / attack : (float)Math.Exp(-(t - attack) / decay);
            float left = dur - t;
            return left < 0.004f ? e * Math.Max(left, 0f) / 0.004f : e;
        }

        /// <summary>Band-limited oscillator sample. Phase 0..1, step = frequency / rate.</summary>
        public static float Oscillator(Wave wave, float phase, float step, float width = 0.5f)
        {
            switch (wave)
            {
                case Wave.Sine: return (float)Math.Sin(phase * (Math.PI * 2.0));
                case Wave.Triangle: return 4f * Math.Abs(phase - 0.5f) - 1f;
                case Wave.Saw: return 2f * phase - 1f - Blep(phase, step);
                default:
                    float shifted = phase + 1f - width;
                    if (shifted >= 1f) shifted -= 1f;
                    return (phase < width ? 1f : -1f) + Blep(phase, step) - Blep(shifted, step) - (2f * width - 1f);
            }
        }

        static float Blep(float p, float step)
        {
            if (p < step) { p /= step; return p + p - p * p - 1f; }
            if (p > 1f - step) { p = (p - 1f) / step; return p * p + p + p + 1f; }
            return 0f;
        }

        /// <summary>A tone that glides from one pitch to another (glide = seconds to cover 63 % of the way).</summary>
        public void Tone(float start, float dur, float from, float to, float glide, float amp, float attack, float decay,
            Wave wave = Wave.Sine, float vibrato = 0f, float vibratoRate = 6f)
        {
            int first = (int)(start * Rate), count = Math.Min((int)(dur * Rate), Data.Length - first);
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                float f = to + (from - to) * (float)Math.Exp(-t / glide);
                if (vibrato > 0f) f *= 1f + vibrato * (float)Math.Sin(t * vibratoRate * 6.2832f);
                float step = f / Rate;
                Data[first + i] += Oscillator(wave, phase, step) * amp * Envelope(t, dur, attack, decay);
                phase += step;
                if (phase >= 1f) phase -= 1f;
            }
        }

        /// <summary>Filtered noise. The filter glides like Tone. band: true = band-pass, false = low-pass.</summary>
        public void Hiss(float start, float dur, float from, float to, float glide, float q, float amp, float attack, float decay, bool band = true)
        {
            int first = (int)(start * Rate), count = Math.Min((int)(dur * Rate), Data.Length - first);
            var filter = new SynthFilter();
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                if ((i & 15) == 0) filter.Set(to + (from - to) * (float)Math.Exp(-t / glide), q, Rate);
                filter.Run(noise.Next());
                Data[first + i] += (band ? filter.Band : filter.Low) * amp * Envelope(t, dur, attack, decay);
            }
        }

        /// <summary>A struck object: decaying partials at the given ratios. Higher partials die sooner.</summary>
        public void Strike(float start, float dur, float frequency, float[] ratios, float amp, float decay, float damping = 0.5f, float bend = 0f)
        {
            int first = (int)(start * Rate), count = Math.Min((int)(dur * Rate), Data.Length - first);
            for (int p = 0; p < ratios.Length; p++)
            {
                float f = frequency * ratios[p] * noise.Range(0.997f, 1.003f);
                if (f > Rate * 0.42f) continue;
                float tau = decay / (1f + damping * p), level = amp / (1f + 0.45f * p), phase = 0f;
                for (int i = 0; i < count; i++)
                {
                    float t = i / (float)Rate;
                    Data[first + i] += (float)Math.Sin(phase) * level * Envelope(t, dur, 0.0012f, tau);
                    phase += 6.2831853f * f / Rate * (1f + bend * (float)Math.Exp(-t / 0.03f));
                }
            }
        }

        /// <summary>A cartoon voice: buzzing cords through two or three moving mouth resonances.</summary>
        /// <param name="pitch">Start, middle and end pitch in Hz.</param>
        /// <param name="mouth">First and second resonance at the start, then at the end.</param>
        public void Voice(float start, float dur, float[] pitch, float[] mouth, float amp, float breath = 0.08f, float rasp = 0f, float attack = 0.012f)
        {
            int first = (int)(start * Rate), count = Math.Min((int)(dur * Rate), Data.Length - first);
            SynthFilter a = default, b = default, c = default;
            float phase = 0f, wobble = noise.Range(0f, 6f);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate, u = i / (float)count;
                float f = u < 0.4f ? Lerp(pitch[0], pitch[1], Smooth(u / 0.4f)) : Lerp(pitch[1], pitch[2], Smooth((u - 0.4f) / 0.6f));
                f *= 1f + 0.018f * (float)Math.Sin(t * 41f + wobble) + rasp * noise.Next();
                if ((i & 15) == 0)
                {
                    a.Set(Lerp(mouth[0], mouth[2], u), 6f, Rate);
                    b.Set(Lerp(mouth[1], mouth[3], u), 8f, Rate);
                    c.Set(Lerp(mouth[1], mouth[3], u) * 1.75f + 500f, 7f, Rate);
                }
                float step = f / Rate;
                float x = Oscillator(Wave.Pulse, phase, step, 0.28f) * 0.8f + noise.Next() * breath;
                phase += step;
                if (phase >= 1f) phase -= 1f;
                a.Run(x);
                b.Run(x);
                c.Run(x);
                float env = Math.Min(1f, t / attack) * (u > 0.65f ? (1f - u) / 0.35f : 1f);
                Data[first + i] += (a.Band * 1.1f + b.Band * 0.8f + c.Band * 0.35f + x * 0.05f) * amp * env * env;
            }
        }

        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static float Smooth(float t) => t * t * (3f - 2f * t);

        // ------------------------------------------------------------------ whole-buffer effects

        /// <summary>Warm saturation; also tames peaks.</summary>
        public Synth Drive(float gain)
        {
            float norm = 1f / (float)Math.Tanh(gain);
            for (int i = 0; i < Data.Length; i++) Data[i] = (float)Math.Tanh(Data[i] * gain) * norm;
            return this;
        }

        /// <summary>Takes the edge off: gentle low-pass.</summary>
        public Synth Soften(float cutoff)
        {
            var filter = new SynthFilter();
            filter.Set(cutoff, 0.7f, Rate);
            for (int i = 0; i < Data.Length; i++)
            {
                filter.Run(Data[i]);
                Data[i] = filter.Low;
            }
            return this;
        }

        /// <summary>A small room: four combs into two all-passes.</summary>
        public Synth Room(float mix, float size = 1f, float feedback = 0.72f)
        {
            AddRoom(Data, Rate, mix, size, feedback, false);
            return this;
        }

        static readonly int[] CombDelays = { 1116, 1277, 1422, 1557 };
        static readonly int[] PassDelays = { 556, 225 };

        /// <summary>loop = the buffer repeats, so its reverb tail runs into its own start.</summary>
        public static void AddRoom(float[] data, int rate, float mix, float size, float feedback, bool loop)
        {
            float scale = size * rate / 44100f;
            var combs = new float[CombDelays.Length][];
            var damp = new float[CombDelays.Length];
            for (int i = 0; i < combs.Length; i++) combs[i] = new float[Math.Max(8, (int)(CombDelays[i] * scale))];
            var passes = new float[PassDelays.Length][];
            for (int i = 0; i < passes.Length; i++) passes[i] = new float[Math.Max(8, (int)(PassDelays[i] * scale))];

            int lead = loop ? Math.Min(data.Length, rate * 2) : 0;
            var wet = new float[data.Length];
            for (int n = -lead; n < data.Length; n++)
            {
                float x = data[n < 0 ? data.Length + n : n] * 0.25f, sum = 0f;
                int at = n + lead;
                for (int i = 0; i < combs.Length; i++)
                {
                    float[] line = combs[i];
                    int slot = at % line.Length;
                    float y = line[slot];
                    damp[i] = y * 0.65f + damp[i] * 0.35f;
                    line[slot] = x + damp[i] * feedback;
                    sum += y;
                }
                for (int i = 0; i < passes.Length; i++)
                {
                    float[] line = passes[i];
                    int slot = at % line.Length;
                    float y = line[slot];
                    line[slot] = sum + y * 0.5f;
                    sum = y - sum * 0.5f;
                }
                if (n >= 0) wet[n] = sum;
            }
            for (int i = 0; i < data.Length; i++) data[i] += wet[i] * mix;
        }

        /// <summary>Removes DC and rumble, sets the peak and closes both ends softly.</summary>
        public float[] Finish(float peak = 0.9f, bool fadeEnds = true)
        {
            HighPass(Data, Rate, 28f, !fadeEnds);
            if (fadeEnds)
            {
                int fadeIn = Math.Min(Rate / 1500, Data.Length), fadeOut = Math.Min(Rate / 60, Data.Length);
                for (int i = 0; i < fadeIn; i++) Data[i] *= i / (float)fadeIn;
                for (int i = 0; i < fadeOut; i++) Data[Data.Length - 1 - i] *= i / (float)fadeOut;
            }
            Normalize(Data, peak);
            return Data;
        }

        /// <summary>Turns the buffer into a seamless loop: the tail fades over the start. The result is shorter by the fade.</summary>
        public float[] FinishLoop(float fadeSeconds, float peak = 0.9f)
        {
            HighPass(Data, Rate, 28f, false);
            int fade = (int)(fadeSeconds * Rate), length = Data.Length - fade;
            var loop = new float[length];
            Array.Copy(Data, loop, length);
            for (int i = 0; i < fade; i++)
            {
                double u = i / (double)fade * Math.PI * 0.5;
                loop[i] = Data[i] * (float)Math.Sin(u) + Data[length + i] * (float)Math.Cos(u);
            }
            Normalize(loop, peak);
            return loop;
        }

        public static void HighPass(float[] data, int rate, float cutoff, bool loop)
        {
            var filter = new SynthFilter();
            filter.Set(cutoff, 0.7f, rate);
            if (loop) // settle on the end first, because that is what plays before the start
                for (int i = Math.Max(0, data.Length - rate); i < data.Length; i++) filter.Run(data[i]);
            for (int i = 0; i < data.Length; i++)
            {
                filter.Run(data[i]);
                data[i] = filter.High;
            }
        }

        public static void Normalize(float[] data, float peak)
        {
            float top = 1e-6f;
            for (int i = 0; i < data.Length; i++) top = Math.Max(top, Math.Abs(data[i]));
            float gain = peak / top;
            for (int i = 0; i < data.Length; i++) data[i] *= gain;
        }
    }
}
