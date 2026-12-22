using System;
using System.Collections.Generic;

namespace Brawler
{
    /// <summary>
    /// A tiny step sequencer that renders the looping music tracks. Every note is written into a circular stereo
    /// buffer, so tails run over the loop point and there is no seam. Plain C#, no Unity types.
    /// Patterns are strings of 16 characters, one per sixteenth note.
    /// </summary>
    public sealed class MusicComposer
    {
        public const int Rate = 32000;
        public static readonly string[] Tracks = { "menu", "rooftop", "ring", "crane" };

        /// <summary>One section: harmony, drums and riffs, all in bars of 16 steps.</summary>
        sealed class Section
        {
            public int Bars;
            /// <summary>Root of each bar in semitones above the key.</summary>
            public int[] Roots;
            /// <summary>Notes above the root for each bar.</summary>
            public int[][] Chords;
            // Drums: x = hit, X = accent, o = open hat.
            public string Kick, Snare, Hat, Clap = "................";
            /// <summary>1 root, 3 minor third, 4 fourth, 5 fifth, 7 minor seventh, 8 octave, k chromatic step below the next root, - hold.</summary>
            public string[] Bass;
            /// <summary>x = muted chop, X = ringing chord.</summary>
            public string[] Clav;
            /// <summary>s = short stab, L = long stab (3 steps).</summary>
            public string[] Brass;
            /// <summary>One string per bar. 0-9 and a-e = steps of the track's scale, - hold.</summary>
            public string[] Lead;
            public bool Fill;
        }

        sealed class Song
        {
            public float Bpm, Swing;
            /// <summary>MIDI note of the key, in the bass range.</summary>
            public int Key;
            public int[] Scale;
            public int LeadOctave;
            public LeadSound Lead;
            public float BassBrightness = 1f, LeadLevel = 0.2f;
            public Section[] Sections;
        }

        enum LeadSound { Marimba, Whistle, Brass, Synth }

        static readonly int[] Minor7 = { 0, 3, 7, 10 }, Minor9 = { 3, 7, 10, 14 }, Dominant9 = { 4, 7, 10, 14 }, Major7 = { 0, 4, 7, 11 }, Major = { 0, 4, 7, 12 };
        static readonly int[] Pentatonic = { 0, 3, 5, 7, 10 };

        readonly Song song;
        readonly float stepSeconds;
        readonly float[] left, right;
        readonly Dictionary<long, float[]> notes = new Dictionary<long, float[]>();
        SynthNoise human = new SynthNoise(77);

        MusicComposer(Song song)
        {
            this.song = song;
            stepSeconds = 60f / song.Bpm / 4f;
            int bars = 0;
            foreach (Section section in song.Sections) bars += section.Bars;
            int length = (int)Math.Round(bars * 16 * (double)stepSeconds * Rate);
            left = new float[length];
            right = new float[length];
        }

        /// <summary>Interleaved stereo at Rate. Takes a second or so: call it from a worker thread.</summary>
        public static float[] Render(string track)
        {
            var composer = new MusicComposer(SongOf(track));
            composer.Play();
            return composer.Master();
        }

        // ------------------------------------------------------------------ the songs

        static Song SongOf(string track)
        {
            switch (track)
            {
                case "rooftop": return Rooftop();
                case "ring": return Ring();
                case "crane": return Crane();
                default: return Menu();
            }
        }

        // Lazy, cheeky shuffle in F minor with a marimba tune.
        static Song Menu()
        {
            string[] bass = { "1..1..7.8...5.k.", "1..1..5.7...8.k.", "1..1..7.8...5.k.", "1...1.3.4.5.7.k." };
            string[] clav = { "..X...x...X..x..", "..X...x...X..x.." };
            var verse = new Section
            {
                Bars = 4, Roots = new[] { 0, 0, 5, 3 }, Chords = new[] { Minor9, Minor9, Dominant9, Major7 },
                Kick = "X.....x.X..x....", Snare = "....X.......X...", Hat = "x.x.x.x.x.x.x.o.",
                Bass = bass, Clav = clav, Brass = new[] { "................" },
                Lead = new[] { "..5-..7-5..3-...", "2-..3-5-........", "..5-..7-8..7-...", "5-..3-2-0-......" }
            };
            var chorus = new Section
            {
                Bars = 4, Roots = new[] { 8, 10, 0, 0 }, Chords = new[] { Major7, Dominant9, Minor9, Minor9 },
                Kick = "X.....x.X..x..x.", Snare = "....X.......X..x", Hat = "x.xxx.x.x.xxx.o.",
                Bass = bass, Clav = clav, Brass = new[] { "s.....s.........", "s.....s.....s.s.", "L...............", "..........s.s..." },
                Lead = new[] { "a-..a-8-7-..5-..", "7-..7-5-3-..2-..", "5---..3-5-7-....", "................" }, Fill = true
            };
            var sparse = new Section
            {
                Bars = 4, Roots = new[] { 0, 0, 5, 7 }, Chords = new[] { Minor9, Minor9, Dominant9, Dominant9 },
                Kick = "X.....x.X.......", Snare = "....X.......X...", Hat = "x...x...x...x...", Clap = "....x.......x...",
                Bass = bass, Clav = clav, Brass = new[] { "................", "..........s.s...", "................", "L.......s.s.s..." },
                Lead = new[] { "5..5..5.7-..5...", "................", "3..3..3.5-..3...", "................" }
            };
            return new Song
            {
                Bpm = 102f, Swing = 0.2f, Key = 29, Scale = Pentatonic, LeadOctave = 36, Lead = LeadSound.Marimba, LeadLevel = 0.34f, BassBrightness = 0.8f,
                Sections = new[] { verse, chorus, sparse, chorus }
            };
        }

        // Sunny disco funk in E minor.
        static Song Rooftop()
        {
            string[] bass = { "1..8..1.7.8.5.7.", "1..8..1.3.4.5.k.", "1..8..1.7.8.5.7.", "1..8..5.7.5.4.k." };
            string[] clav = { "x.xX.xx.x.xX.x.x", "x.xX.xx.x.xXx..x" };
            var verse = new Section
            {
                Bars = 4, Roots = new[] { 0, 0, 5, 5 }, Chords = new[] { Minor9, Minor9, Dominant9, Dominant9 },
                Kick = "X...X...X...X.x.", Snare = "....X.......X...", Hat = "x.o.x.o.x.o.x.o.",
                Bass = bass, Clav = clav, Brass = new[] { "................", "..........s..s..", "................", "s..s..s........." },
                Lead = new[] { "................" }
            };
            var tune = new Section
            {
                Bars = 4, Roots = new[] { 0, 0, 5, 5 }, Chords = new[] { Minor9, Minor9, Dominant9, Dominant9 },
                Kick = "X...X...X...X.x.", Snare = "....X.......X..x", Hat = "xxo.xxo.xxo.xxo.", Clap = "....x.......x...",
                Bass = bass, Clav = clav, Brass = new[] { "................", "................", "................", "............s.s." },
                Lead = new[] { "5.5.7-5.3-2-0...", "..0.2-3-5---....", "5.5.7-8.7-5-3...", "..3.5-3-2---...." }
            };
            var lift = new Section
            {
                Bars = 4, Roots = new[] { 8, 10, 0, 7 }, Chords = new[] { Major7, Dominant9, Minor9, Dominant9 },
                Kick = "X...X...X...X...", Snare = "....X.......X...", Hat = "xxo.xxo.xxo.xxo.", Clap = "....x.......x...",
                Bass = bass, Clav = clav, Brass = new[] { "L.....s.........", "L.....s.........", "L.....s...s.....", "s.s.s...L......." },
                Lead = new[] { "8-..7-..5-..7-..", "8-..a-..8-7-5-..", "7-----5-3-......", "................" }, Fill = true
            };
            return new Song
            {
                Bpm = 114f, Swing = 0.09f, Key = 28, Scale = Pentatonic, LeadOctave = 36, Lead = LeadSound.Whistle, LeadLevel = 0.2f,
                Sections = new[] { verse, tune, lift, tune }
            };
        }

        // Strutting brass and stomps for the ring, C minor.
        static Song Ring()
        {
            string[] bass = { "1.1...3.4...5.4.", "1.1...7.5...4.k.", "1.1...3.4...5.4.", "1.1.4.4.5.5.7.k." };
            string[] clav = { "....X..x....X..x", "....X..x..x.X..x" };
            var strut = new Section
            {
                Bars = 4, Roots = new[] { 0, 0, 0, 0 }, Chords = new[] { Minor7, Minor7, Minor7, Minor7 },
                Kick = "X.x...X.X.x.....", Snare = "....X.......X...", Hat = "x.x.x.x.x.x.x.x.", Clap = "....X.......X...",
                Bass = bass, Clav = clav, Brass = new[] { "s..s............", "..........s.s...", "s..s............", "s..s..L........." },
                Lead = new[] { "................" }
            };
            var anthem = new Section
            {
                Bars = 4, Roots = new[] { 0, 8, 5, 7 }, Chords = new[] { Minor7, Major7, Minor7, Dominant9 },
                Kick = "X.x...X.X.x...x.", Snare = "....X.......X..x", Hat = "x.x.x.x.x.x.x.o.", Clap = "....X.......X...",
                Bass = bass, Clav = clav, Brass = new[] { "................", "................", "................", "........s.s.s..." },
                Lead = new[] { "5--.5-7-8---7-5-", "7--.7-5-3---....", "5--.5-7-8---a-8-", "7------........." }, Fill = true
            };
            var stomp = new Section
            {
                Bars = 4, Roots = new[] { 0, 0, 5, 7 }, Chords = new[] { Minor7, Minor7, Minor7, Dominant9 },
                Kick = "X...X...X...X...", Snare = "............X...", Hat = "x...x...x...x...", Clap = "X.X.X...X.X.X...",
                Bass = new[] { "1.......1.3.4.3.", "1.......7.5.4.3.", "1.......1.3.4.3.", "1.1.1.1.5.5.7.k." }, Clav = clav,
                Brass = new[] { "L...............", "L...............", "L...............", "s.s.s.s.L......." },
                Lead = new[] { "................", "........5-7-8-..", "................", "................" }
            };
            return new Song
            {
                Bpm = 108f, Swing = 0.14f, Key = 36, Scale = Pentatonic, LeadOctave = 24, Lead = LeadSound.Brass, LeadLevel = 0.2f, BassBrightness = 1.1f,
                Sections = new[] { strut, anthem, stomp, anthem }
            };
        }

        // Faster and a little nervous, high above the city. A minor.
        static Song Crane()
        {
            string[] bass = { "1.8.1.8.1.8.7.8.", "1.8.1.8.3.4.5.k.", "1.8.1.8.1.8.7.8.", "1.8.1.7.5.4.3.k." };
            string[] clav = { "..X..X..X..X..x.", "..X..X..X..X.xx." };
            var drive = new Section
            {
                Bars = 4, Roots = new[] { 0, 0, 10, 8 }, Chords = new[] { Minor9, Minor9, Major, Major7 },
                Kick = "X...X...X...X...", Snare = "....X.......X...", Hat = "..o...o...o...o.",
                Bass = bass, Clav = clav, Brass = new[] { "................", "................", "................", "............s.s." },
                Lead = new[] { "................" }
            };
            var hook = new Section
            {
                Bars = 4, Roots = new[] { 0, 0, 10, 8 }, Chords = new[] { Minor9, Minor9, Major, Major7 },
                Kick = "X...X...X...X.x.", Snare = "....X.......X...", Hat = "xxo.xxo.xxo.xxo.", Clap = "....x.......x...",
                Bass = bass, Clav = clav, Brass = new[] { "................" },
                Lead = new[] { "5..7..8.7.5.3...", "5..7..8.a.8.7...", "7..8..7.5.3.2...", "3..5..3.2.0....." }
            };
            var bridge = new Section
            {
                Bars = 4, Roots = new[] { 5, 5, 0, 7 }, Chords = new[] { Dominant9, Dominant9, Minor9, Dominant9 },
                Kick = "X..x..X...X..x..", Snare = "....X.......X..x", Hat = "x.x.x.x.x.x.x.o.",
                Bass = bass, Clav = clav, Brass = new[] { "L.....s.........", "......s...s.....", "L.....s.........", "s..s..s..s..s.s." },
                Lead = new[] { "................", "............7-8-", "a---8---7---....", "................" }, Fill = true
            };
            return new Song
            {
                Bpm = 124f, Swing = 0.05f, Key = 33, Scale = Pentatonic, LeadOctave = 24, Lead = LeadSound.Synth, LeadLevel = 0.15f, BassBrightness = 0.9f,
                Sections = new[] { drive, hook, bridge, hook }
            };
        }

        // ------------------------------------------------------------------ the sequencer

        void Play()
        {
            int bar = 0;
            for (int s = 0; s < song.Sections.Length; s++)
            {
                Section section = song.Sections[s];
                for (int b = 0; b < section.Bars; b++, bar++)
                {
                    bool fill = section.Fill && b == section.Bars - 1;
                    PlayDrums(section, bar, fill);
                    PlayBass(section, b, bar);
                    PlayClav(section, b, bar);
                    PlayBrass(section, b, bar);
                    PlayLead(section, b, bar);
                }
            }
        }

        void PlayDrums(Section section, int bar, bool fill)
        {
            for (int step = 0; step < 16; step++)
            {
                bool inFill = fill && step >= 12;
                char kick = section.Kick[step], snare = section.Snare[step], hat = section.Hat[step], clap = section.Clap[step];
                if (kick != '.') Mix(Drum('k'), bar, step, kick == 'X' ? 0.5f : 0.34f, 0f);
                if (inFill) Mix(Drum(step < 14 ? 't' : 'u'), bar, step, 0.34f + 0.05f * (step - 12), step < 14 ? -0.3f : 0.3f);
                else if (snare != '.') Mix(Drum('s'), bar, step, snare == 'X' ? 0.36f : 0.14f, 0.05f);
                if (clap != '.') Mix(Drum('c'), bar, step, clap == 'X' ? 0.3f : 0.2f, -0.12f);
                if (hat == 'o') Mix(Drum('o'), bar, step, 0.12f, 0.3f);
                else if (hat != '.') Mix(Drum('h'), bar, step, step % 4 == 0 ? 0.12f : 0.075f, 0.3f);
                if (step % 2 == 1) Mix(Drum('h'), bar, step, 0.022f + 0.01f * human.Next(), -0.35f); // quiet shaker
            }
            if (bar % 8 == 0) Mix(Drum('y'), bar, 0, 0.13f, -0.2f);
        }

        void PlayBass(Section section, int b, int bar)
        {
            string pattern = section.Bass[b % section.Bass.Length];
            int root = song.Key + section.Roots[b % section.Roots.Length];
            int next = song.Key + section.Roots[(b + 1) % section.Roots.Length];
            bool major = section.Chords[b % section.Chords.Length][0] == 4 || section.Chords[b % section.Chords.Length][1] == 4;
            bool sweet = major && section.Chords[b % section.Chords.Length] != Dominant9; // a sixth instead of a clashing seventh
            if (root > song.Key + 7) root -= 12;
            if (next > song.Key + 7) next -= 12;
            for (int step = 0; step < 16; step++)
            {
                int midi;
                switch (pattern[step])
                {
                    case '1': midi = root; break;
                    case '3': midi = root + (major ? 4 : 3); break;
                    case '4': midi = root + 5; break;
                    case '5': midi = root + 7; break;
                    case '7': midi = root + (sweet ? 9 : 10); break;
                    case '8': midi = root + 12; break;
                    case 'k': midi = next + 11 > root + 12 ? next - 1 : next + 11; break;
                    default: continue;
                }
                int length = 1;
                while (step + length < 16 && pattern[step + length] == '-') length++;
                if (length == 1 && (step + 1 >= 16 || pattern[step + 1] == '.')) length = 2; // rings until the next rest ends
                Mix(Note('b', midi, length), bar, step, step % 8 == 0 ? 0.31f : 0.26f, 0f);
            }
        }

        void PlayClav(Section section, int b, int bar)
        {
            string pattern = section.Clav[b % section.Clav.Length];
            for (int step = 0; step < 16; step++)
            {
                if (pattern[step] == '.') continue;
                bool ring = pattern[step] == 'X';
                int[] chord = section.Chords[b % section.Chords.Length];
                for (int i = 0; i < chord.Length; i++)
                    Mix(Note(ring ? 'C' : 'c', Near(section, b, chord[i], 60), 1), bar, step, ring ? 0.1f : 0.055f, -0.28f + 0.06f * i);
            }
        }

        void PlayBrass(Section section, int b, int bar)
        {
            string pattern = section.Brass[b % section.Brass.Length];
            for (int step = 0; step < 16; step++)
            {
                if (pattern[step] == '.') continue;
                int[] chord = section.Chords[b % section.Chords.Length];
                for (int i = 0; i < chord.Length; i++)
                    Mix(Note('B', Near(section, b, chord[i], 63), pattern[step] == 'L' ? 4 : 1), bar, step, 0.1f, 0.1f + 0.1f * i);
            }
        }

        /// <summary>The chord note in the octave around a middle note, so chords move little.</summary>
        int Near(Section section, int b, int interval, int middle)
        {
            int midi = song.Key + section.Roots[b % section.Roots.Length] + interval;
            while (midi < middle - 5) midi += 12;
            while (midi > middle + 6) midi -= 12;
            return midi;
        }

        void PlayLead(Section section, int b, int bar)
        {
            string line = section.Lead[b % section.Lead.Length];
            for (int step = 0; step < 16; step++)
            {
                char c = line[step];
                if (c == '.' || c == '-') continue;
                int degree = c <= '9' ? c - '0' : c - 'a' + 10;
                int length = 1;
                while (step + length < 16 && line[step + length] == '-') length++;
                int midi = song.Key + song.LeadOctave + 12 * (degree / song.Scale.Length) + song.Scale[degree % song.Scale.Length];
                Mix(Note('L', midi, length), bar, step, song.LeadLevel * (step % 4 == 0 ? 1f : 0.88f), 0.08f);
            }
        }

        /// <summary>Adds a rendered note. Runs over the end of the loop into its start.</summary>
        void Mix(float[] note, int bar, int step, float gain, float pan)
        {
            float at = (bar * 16 + step + (step % 2 == 1 ? song.Swing : 0f)) * stepSeconds;
            int index = (int)(at * Rate) % left.Length;
            float l = gain * (float)Math.Cos((pan + 1f) * Math.PI / 4.0) * 1.414f, r = gain * (float)Math.Sin((pan + 1f) * Math.PI / 4.0) * 1.414f;
            for (int i = 0; i < note.Length; i++)
            {
                left[index] += note[i] * l;
                right[index] += note[i] * r;
                if (++index == left.Length) index = 0;
            }
        }

        // ------------------------------------------------------------------ instruments (every note is made once)

        float[] Drum(char kind)
        {
            if (notes.TryGetValue(kind, out float[] made)) return made;
            Synth s;
            switch (kind)
            {
                case 'k':
                    s = new Synth(Rate, 0.3f, 1);
                    s.Tone(0f, 0.28f, 170f, 50f, 0.022f, 1f, 0.001f, 0.085f);
                    s.Hiss(0f, 0.01f, 2500f, 1500f, 0.01f, 0.8f, 0.3f, 0.0005f, 0.002f);
                    s.Drive(1.5f);
                    break;
                case 's':
                    s = new Synth(Rate, 0.24f, 2);
                    s.Tone(0f, 0.15f, 260f, 185f, 0.015f, 0.7f, 0.001f, 0.035f);
                    s.Hiss(0f, 0.22f, 3200f, 2600f, 0.05f, 0.6f, 1.1f, 0.001f, 0.055f);
                    s.Drive(1.3f);
                    break;
                case 'h':
                case 'o':
                    s = new Synth(Rate, kind == 'h' ? 0.06f : 0.22f, 3);
                    s.Hiss(0f, s.Seconds, 9000f, 9000f, 1f, 1f, 1f, 0.001f, kind == 'h' ? 0.013f : 0.06f);
                    break;
                case 'c':
                    s = new Synth(Rate, 0.22f, 4);
                    for (int i = 0; i < 3; i++) s.Hiss(i * 0.011f, 0.03f, 1500f, 1300f, 0.05f, 1.3f, 0.8f, 0.0008f, 0.006f);
                    s.Hiss(0.03f, 0.18f, 1500f, 1200f, 0.05f, 1.2f, 0.9f, 0.001f, 0.045f);
                    break;
                case 'y':
                    s = new Synth(Rate, 1.4f, 5);
                    s.Hiss(0f, 1.4f, 7500f, 5500f, 0.4f, 0.7f, 1f, 0.002f, 0.32f);
                    break;
                default: // toms for fills
                    s = new Synth(Rate, 0.3f, 6);
                    s.Tone(0f, 0.28f, kind == 't' ? 240f : 175f, kind == 't' ? 150f : 105f, 0.03f, 1f, 0.001f, 0.08f);
                    break;
            }
            return notes[kind] = s.Finish(1f);
        }

        float[] Note(char instrument, int midi, int steps)
        {
            long key = instrument + ((long)midi << 8) + ((long)steps << 16);
            if (notes.TryGetValue(key, out float[] made)) return made;
            float f = 440f * (float)Math.Pow(2.0, (midi - 69) / 12.0), length = steps * stepSeconds;
            Synth s;
            switch (instrument)
            {
                case 'b':
                    s = new Synth(Rate, length * 0.92f + 0.03f, midi);
                    Bass(s, f, length * 0.92f);
                    break;
                case 'c':
                case 'C':
                    s = new Synth(Rate, instrument == 'C' ? 0.24f : 0.08f, midi);
                    Pluck(s, f, instrument == 'C' ? 0.075f : 0.02f);
                    break;
                case 'B':
                    s = new Synth(Rate, length * 0.9f + 0.08f, midi);
                    SoundBank.Brass(s, 0f, length * 0.9f, f, 1f);
                    break;
                default:
                    s = new Synth(Rate, length + 0.4f, midi);
                    Lead(s, f, length);
                    break;
            }
            Synth.HighPass(s.Data, Rate, 30f, false);
            int fade = Math.Min(160, s.Data.Length);
            for (int i = 0; i < fade; i++) s.Data[s.Data.Length - 1 - i] *= i / (float)fade;
            return notes[key] = s.Data;
        }

        /// <summary>Round finger bass: the filter opens on every pluck and closes at once.</summary>
        void Bass(Synth s, float f, float length)
        {
            var filter = new SynthFilter();
            float a = 0f, b = 0f;
            for (int i = 0; i < s.Data.Length; i++)
            {
                float t = i / (float)Rate;
                if ((i & 7) == 0) filter.Set((320f + 1700f * (float)Math.Exp(-t / 0.07f)) * song.BassBrightness, 1.7f, Rate);
                float slide = 1f - 0.05f * (float)Math.Exp(-t / 0.012f), step = f * slide / Rate;
                filter.Run(Synth.Oscillator(Wave.Saw, a, step) * 0.55f + Synth.Oscillator(Wave.Pulse, a, step, 0.42f) * 0.3f);
                float env = Math.Min(1f, t / 0.004f) * (0.55f + 0.45f * (float)Math.Exp(-t / 0.16f)) * (t > length ? Math.Max(0f, 1f - (t - length) / 0.03f) : 1f);
                s.Data[i] = (float)Math.Tanh((filter.Low * 1.1f + Synth.Oscillator(Wave.Sine, b, step) * 0.25f) * 1.4f) * env;
                a += step;
                if (a >= 1f) a -= 1f;
                b = a;
            }
        }

        static void Pluck(Synth s, float f, float decay)
        {
            var body = new SynthFilter();
            float a = 0f;
            for (int i = 0; i < s.Data.Length; i++)
            {
                float t = i / (float)Rate, step = f / Rate;
                if ((i & 7) == 0) body.Set(700f + 2300f * (float)Math.Exp(-t / 0.05f), 1.3f, Rate);
                body.Run(Synth.Oscillator(Wave.Pulse, a, step, 0.22f));
                a += step;
                if (a >= 1f) a -= 1f;
                s.Data[i] = (body.Low * 0.7f + body.Band * 0.5f) * Math.Min(1f, t / 0.002f) * (float)Math.Exp(-t / decay);
            }
        }

        void Lead(Synth s, float f, float length)
        {
            switch (song.Lead)
            {
                case LeadSound.Marimba:
                    s.Tone(0f, s.Seconds, f, f, 1f, 0.85f, 0.002f, 0.16f);
                    s.Tone(0f, 0.2f, f * 3.93f, f * 3.93f, 1f, 0.2f, 0.001f, 0.03f);
                    s.Hiss(0f, 0.02f, 1800f, 1200f, 0.01f, 1f, 0.2f, 0.001f, 0.004f);
                    break;
                case LeadSound.Whistle:
                    for (int i = 0; i < 2; i++) Held(s, f * (i + 1), length * 0.92f, i == 0 ? 0.9f : 0.14f, 0.02f, 0.01f, Wave.Sine, 9000f);
                    break;
                case LeadSound.Brass:
                    SoundBank.Brass(s, 0f, length * 0.92f, f, 1f);
                    break;
                default:
                    Held(s, f, length * 0.9f, 0.8f, 0.006f, 0.006f, Wave.Pulse, 2600f);
                    Held(s, f * 1.005f, length * 0.9f, 0.4f, 0.006f, 0.006f, Wave.Triangle, 2600f);
                    break;
            }
        }

        static void Held(Synth s, float f, float length, float amp, float attack, float vibrato, Wave wave, float cutoff)
        {
            var filter = new SynthFilter();
            filter.Set(cutoff, 0.7f, Rate);
            float phase = 0f;
            for (int i = 0; i < s.Data.Length; i++)
            {
                float t = i / (float)Rate;
                float step = f * (1f + vibrato * Math.Min(1f, t / 0.25f) * (float)Math.Sin(t * 35f) - 0.035f * (float)Math.Exp(-t / 0.018f)) / Rate;
                filter.Run(Synth.Oscillator(wave, phase, step));
                phase += step;
                if (phase >= 1f) phase -= 1f;
                float env = Math.Min(1f, t / attack) * (t > length ? (float)Math.Exp(-(t - length) / 0.035f) : 1f);
                s.Data[i] += filter.Low * amp * env;
            }
        }

        // ------------------------------------------------------------------ mix down

        float[] Master()
        {
            Synth.AddRoom(left, Rate, 0.13f, 1f, 0.7f, true);
            Synth.AddRoom(right, Rate, 0.13f, 1.07f, 0.7f, true);
            Synth.HighPass(left, Rate, 42f, true);
            Synth.HighPass(right, Rate, 42f, true);

            double energy = 0;
            for (int i = 0; i < left.Length; i++) energy += left[i] * left[i] + right[i] * right[i];
            float rms = (float)Math.Sqrt(energy / (2.0 * left.Length));
            float gain = 0.15f / Math.Max(rms, 1e-6f); // all tracks equally loud, about -16.5 dBFS
            var stereo = new float[left.Length * 2];
            for (int i = 0; i < left.Length; i++)
            {
                stereo[i * 2] = Limit(left[i] * gain);
                stereo[i * 2 + 1] = Limit(right[i] * gain);
            }
            return stereo;
        }

        /// <summary>Straight up to 0.5, then bends softly toward 0.9.</summary>
        static float Limit(float x)
        {
            float a = Math.Abs(x);
            if (a <= 0.5f) return x;
            return Math.Sign(x) * (0.5f + 0.4f * (float)Math.Tanh((a - 0.5f) / 0.4f));
        }
    }
}
