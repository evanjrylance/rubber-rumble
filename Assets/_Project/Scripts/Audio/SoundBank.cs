using System;

namespace Brawler
{
    /// <summary>Every sound effect of the game. The order is also the order in which they are made.</summary>
    public enum Sfx
    {
        UiMove, UiClick, UiBack, Count, Fight, RoundWin, MatchWin,
        PunchLight, PunchHeavy, Slap, Bonk, Block, Whoosh, WhooshBig, Grunt, Yelp, Scream, BodyFall, Step, Land,
        KOWhistle, GrabSqueak, Throw, Clang, Wood, WoodCrack, Glass, GlassCrack, Bell, Splash, Slip, Rubber, ItemBreak,
        Boom, Shockwave, Warning, Buzzer, RopeBoing, RopeSnap, WindGust, BeamSwing,
        Cheer, Gasp, Laugh, Respawn, WakeUp, SlowDown,
        CrowdLoop, WindLoop, CraneLoop
    }

    /// <summary>How a sound is used: how many versions exist, how loud it is, how important, how often it may start.</summary>
    public readonly struct SfxSpec
    {
        public readonly int Variations;
        public readonly float Volume, PitchSpread, MinInterval;
        /// <summary>Higher wins when all voices are busy.</summary>
        public readonly int Priority;
        public readonly int MaxVoices;

        public SfxSpec(int variations, float volume, int priority, float pitchSpread = 0.06f, float minInterval = 0.04f, int maxVoices = 3)
        {
            Variations = variations;
            Volume = volume;
            Priority = priority;
            PitchSpread = pitchSpread;
            MinInterval = minInterval;
            MaxVoices = maxVoices;
        }
    }

    /// <summary>Recipes for all sound effects. Plain C#, no Unity types.</summary>
    public static class SoundBank
    {
        public const int Rate = 44100;
        public static readonly int Count = Enum.GetValues(typeof(Sfx)).Length;

        static readonly SfxSpec[] Specs = BuildSpecs();

        static readonly float[] Metal = { 1f, 1.51f, 2.33f, 2.91f, 4.06f, 5.12f, 6.79f };
        static readonly float[] Pipe = { 1f, 2.76f, 5.4f, 8.93f };
        static readonly float[] BellRatios = { 0.5f, 1f, 1.19f, 1.5f, 2f, 2.52f, 3.01f, 4.1f };
        static readonly float[] WoodRatios = { 1f, 2.57f, 4.1f };
        static readonly float[] GlassRatios = { 1f, 1.83f, 2.71f, 3.9f };

        public static SfxSpec Spec(Sfx sound) => Specs[(int)sound];

        public static bool IsLoop(Sfx sound) => sound >= Sfx.CrowdLoop;

        static SfxSpec[] BuildSpecs()
        {
            var s = new SfxSpec[Count];
            for (int i = 0; i < s.Length; i++) s[i] = new SfxSpec(1, 0.6f, 5);
            void Set(Sfx id, SfxSpec spec) => s[(int)id] = spec;

            Set(Sfx.UiMove, new SfxSpec(2, 0.28f, 9, 0.03f, 0.03f));
            Set(Sfx.UiClick, new SfxSpec(2, 0.45f, 9, 0.03f, 0.03f));
            Set(Sfx.UiBack, new SfxSpec(1, 0.42f, 9, 0.02f));
            Set(Sfx.Count, new SfxSpec(1, 0.55f, 10, 0f, 0.3f));
            Set(Sfx.Fight, new SfxSpec(1, 0.72f, 10, 0f, 0.5f));
            Set(Sfx.RoundWin, new SfxSpec(1, 0.7f, 10, 0f, 1f));
            Set(Sfx.MatchWin, new SfxSpec(1, 0.75f, 10, 0f, 1f));

            Set(Sfx.PunchLight, new SfxSpec(4, 0.62f, 6, 0.09f, 0.03f, 4));
            Set(Sfx.PunchHeavy, new SfxSpec(4, 0.92f, 8, 0.07f, 0.03f, 4));
            Set(Sfx.Slap, new SfxSpec(3, 0.6f, 6, 0.09f));
            Set(Sfx.Bonk, new SfxSpec(3, 0.8f, 8, 0.07f));
            Set(Sfx.Block, new SfxSpec(3, 0.6f, 6, 0.06f));
            Set(Sfx.Whoosh, new SfxSpec(3, 0.2f, 2, 0.1f, 0.05f));
            Set(Sfx.WhooshBig, new SfxSpec(2, 0.34f, 3, 0.08f, 0.06f));
            Set(Sfx.Grunt, new SfxSpec(4, 0.4f, 4, 0.05f, 0.12f, 3));
            Set(Sfx.Yelp, new SfxSpec(4, 0.46f, 5, 0.05f, 0.15f, 3));
            Set(Sfx.Scream, new SfxSpec(3, 0.5f, 7, 0.05f, 0.4f, 2));
            Set(Sfx.BodyFall, new SfxSpec(3, 0.62f, 5, 0.08f, 0.08f));
            Set(Sfx.Step, new SfxSpec(3, 0.13f, 1, 0.1f, 0.05f, 4));
            Set(Sfx.Land, new SfxSpec(2, 0.32f, 2, 0.08f, 0.06f));

            Set(Sfx.KOWhistle, new SfxSpec(2, 0.55f, 8, 0.04f, 0.4f, 2));
            Set(Sfx.GrabSqueak, new SfxSpec(3, 0.3f, 4, 0.08f, 0.08f));
            Set(Sfx.Throw, new SfxSpec(2, 0.55f, 6, 0.06f));
            Set(Sfx.Clang, new SfxSpec(3, 0.6f, 7, 0.07f, 0.05f));
            Set(Sfx.Wood, new SfxSpec(3, 0.6f, 6, 0.08f, 0.05f));
            Set(Sfx.WoodCrack, new SfxSpec(2, 0.7f, 7, 0.06f));
            Set(Sfx.Glass, new SfxSpec(2, 0.65f, 8, 0.05f, 0.1f));
            Set(Sfx.GlassCrack, new SfxSpec(2, 0.5f, 6, 0.08f, 0.05f));
            Set(Sfx.Bell, new SfxSpec(1, 0.6f, 9, 0f, 0.15f));
            Set(Sfx.Splash, new SfxSpec(2, 0.6f, 6, 0.06f));
            Set(Sfx.Slip, new SfxSpec(2, 0.4f, 5, 0.05f, 0.2f));
            Set(Sfx.Rubber, new SfxSpec(2, 0.6f, 6, 0.08f, 0.05f));
            Set(Sfx.ItemBreak, new SfxSpec(2, 0.65f, 7, 0.06f));

            Set(Sfx.Boom, new SfxSpec(2, 0.95f, 10, 0.03f, 0.15f, 2));
            Set(Sfx.Shockwave, new SfxSpec(1, 0.85f, 9, 0.03f, 0.2f));
            Set(Sfx.Warning, new SfxSpec(1, 0.4f, 7, 0f, 0.3f, 1));
            Set(Sfx.Buzzer, new SfxSpec(1, 0.42f, 9, 0f, 0.5f, 1));
            Set(Sfx.RopeBoing, new SfxSpec(2, 0.5f, 5, 0.06f, 0.08f));
            Set(Sfx.RopeSnap, new SfxSpec(1, 0.6f, 7, 0.05f));
            Set(Sfx.WindGust, new SfxSpec(1, 0.6f, 6, 0.04f, 1f, 1));
            Set(Sfx.BeamSwing, new SfxSpec(1, 0.7f, 7, 0.04f, 0.5f, 1));

            Set(Sfx.Cheer, new SfxSpec(2, 0.5f, 6, 0.03f, 1.2f, 2));
            Set(Sfx.Gasp, new SfxSpec(1, 0.45f, 5, 0.04f, 1.5f, 1));
            Set(Sfx.Laugh, new SfxSpec(3, 0.45f, 5, 0.04f, 0.2f));
            Set(Sfx.Respawn, new SfxSpec(1, 0.45f, 6, 0.03f));
            Set(Sfx.WakeUp, new SfxSpec(1, 0.4f, 4, 0.05f, 0.1f));
            Set(Sfx.SlowDown, new SfxSpec(1, 0.5f, 8, 0f, 0.5f, 1));

            Set(Sfx.CrowdLoop, new SfxSpec(1, 0.16f, 10, 0f));
            Set(Sfx.WindLoop, new SfxSpec(1, 0.2f, 10, 0f));
            Set(Sfx.CraneLoop, new SfxSpec(1, 0.17f, 10, 0f));
            return s;
        }

        /// <summary>Renders one variation. Slow (milliseconds), so call it from a worker thread.</summary>
        public static float[] Render(Sfx sound, int variation)
        {
            int v = variation;
            int seed = (int)sound * 97 + v * 13 + 5;
            Synth s;
            switch (sound)
            {
                // ---------------------------------------------------------- menu and announcements
                case Sfx.UiMove:
                    s = new Synth(Rate, 0.09f, seed);
                    s.Tone(0f, 0.08f, 620f + v * 60f, 760f + v * 60f, 0.02f, 0.8f, 0.002f, 0.02f, Wave.Triangle);
                    s.Tone(0f, 0.05f, 1500f, 1500f, 1f, 0.15f, 0.001f, 0.01f);
                    return s.Finish(0.7f);
                case Sfx.UiClick:
                    s = new Synth(Rate, 0.22f, seed);
                    s.Tone(0f, 0.1f, 330f, 660f, 0.02f, 0.8f, 0.002f, 0.035f, Wave.Triangle);
                    s.Tone(0.05f, 0.16f, 990f + v * 40f, 990f + v * 40f, 1f, 0.5f, 0.002f, 0.04f);
                    s.Hiss(0f, 0.03f, 2500f, 1200f, 0.01f, 1f, 0.35f, 0.001f, 0.006f);
                    return s.Room(0.12f, 0.5f, 0.5f).Finish(0.8f);
                case Sfx.UiBack:
                    s = new Synth(Rate, 0.2f, seed);
                    s.Tone(0f, 0.18f, 700f, 260f, 0.05f, 0.8f, 0.002f, 0.05f, Wave.Triangle);
                    return s.Finish(0.75f);
                case Sfx.Count:
                    s = new Synth(Rate, 0.4f, seed);
                    s.Strike(0f, 0.4f, 523.25f, new[] { 1f, 2f, 3.01f }, 0.8f, 0.11f);
                    s.Tone(0f, 0.12f, 130f, 80f, 0.02f, 0.6f, 0.002f, 0.04f);
                    return s.Room(0.2f).Finish(0.85f);
                case Sfx.Fight:
                    s = new Synth(Rate, 1.1f, seed);
                    Brass(s, 0f, 0.14f, 392f, 0.5f);
                    Brass(s, 0.15f, 0.8f, 523.25f, 0.55f);
                    Brass(s, 0.15f, 0.8f, 659.25f, 0.4f);
                    Brass(s, 0.15f, 0.8f, 261.63f, 0.45f);
                    s.Tone(0.15f, 0.4f, 140f, 48f, 0.03f, 1.2f, 0.002f, 0.12f);
                    s.Hiss(0.15f, 0.5f, 5000f, 3500f, 0.2f, 0.8f, 0.2f, 0.002f, 0.14f);
                    return s.Drive(1.4f).Room(0.3f).Soften(7500f).Finish();
                case Sfx.RoundWin:
                    s = new Synth(Rate, 1.7f, seed);
                    Fanfare(s, new[] { 0f, 0.13f, 0.26f, 0.42f }, new[] { 392f, 523.25f, 659.25f, 783.99f }, 0.8f);
                    return s.Drive(1.2f).Room(0.35f).Soften(7500f).Finish();
                case Sfx.MatchWin:
                    s = new Synth(Rate, 3.6f, seed);
                    Fanfare(s, new[] { 0f, 0.14f, 0.28f, 0.42f, 0.76f, 0.93f }, new[] { 523.25f, 523.25f, 523.25f, 698.46f, 783.99f, 880f }, 0.12f);
                    Fanfare(s, new[] { 1.1f }, new[] { 1046.5f }, 1.5f);
                    for (int i = 0; i < 10; i++) s.Strike(1.15f + i * 0.09f, 0.6f, 1046.5f * (float)Math.Pow(2.0, new[] { 0, 4, 7, 12 }[i % 4] / 12.0), Pipe, 0.09f, 0.16f);
                    return s.Drive(1.2f).Room(0.4f, 1.2f).Soften(8000f).Finish();

                // ---------------------------------------------------------- hits
                case Sfx.PunchLight:
                    s = new Synth(Rate, 0.26f, seed);
                    s.Tone(0f, 0.2f, 250f + v * 22f, 82f + v * 5f, 0.022f, 1f, 0.0015f, 0.05f);
                    s.Tone(0.008f, 0.2f, 420f + v * 30f, 230f, 0.05f, 0.28f, 0.004f, 0.045f, Wave.Triangle, 0.16f, 26f); // rubbery wobble
                    s.Hiss(0f, 0.08f, 2600f, 900f, 0.012f, 0.9f, 0.9f, 0.0008f, 0.012f);
                    return s.Drive(1.8f).Soften(6500f).Finish();
                case Sfx.PunchHeavy:
                    s = new Synth(Rate, 0.55f, seed);
                    s.Tone(0f, 0.45f, 210f + v * 14f, 46f + v * 3f, 0.035f, 1.2f, 0.0015f, 0.11f);
                    s.Tone(0f, 0.25f, 480f + v * 35f, 130f, 0.04f, 0.4f, 0.002f, 0.06f, Wave.Triangle, 0.12f, 19f);
                    s.Hiss(0f, 0.2f, 3200f, 500f, 0.02f, 0.8f, 1f, 0.0008f, 0.022f);
                    s.Hiss(0.012f, 0.25f, 700f, 220f, 0.05f, 0.7f, 0.8f, 0.002f, 0.05f, false);
                    return s.Drive(2.6f).Room(0.14f, 0.7f, 0.6f).Soften(6000f).Finish(0.95f);
                case Sfx.Slap:
                    s = new Synth(Rate, 0.22f, seed);
                    s.Hiss(0f, 0.12f, 2300f + v * 350f, 1100f, 0.02f, 1.1f, 1.3f, 0.0007f, 0.016f);
                    s.Hiss(0.007f, 0.06f, 1500f, 900f, 0.02f, 1f, 0.6f, 0.001f, 0.012f);
                    s.Tone(0f, 0.12f, 300f, 140f, 0.02f, 0.5f, 0.001f, 0.03f);
                    return s.Drive(1.5f).Room(0.1f, 0.5f, 0.5f).Soften(7500f).Finish(0.85f);
                case Sfx.Bonk:
                    s = new Synth(Rate, 0.6f, seed);
                    s.Strike(0f, 0.5f, 330f + v * 45f, new[] { 1f, 1.48f, 2.72f }, 1f, 0.085f, 0.7f, 0.45f);
                    s.Tone(0f, 0.2f, 190f, 90f, 0.03f, 0.8f, 0.001f, 0.05f);
                    s.Tone(0.03f, 0.5f, 560f + v * 60f, 420f, 0.15f, 0.22f, 0.02f, 0.12f, Wave.Sine, 0.1f, 17f); // dizzy tail
                    s.Hiss(0f, 0.03f, 2500f, 1500f, 0.01f, 1f, 0.5f, 0.0006f, 0.006f);
                    return s.Drive(1.6f).Room(0.15f, 0.6f, 0.55f).Finish();
                case Sfx.Block:
                    s = new Synth(Rate, 0.24f, seed);
                    s.Tone(0f, 0.2f, 170f + v * 12f, 95f, 0.03f, 1f, 0.002f, 0.045f);
                    s.Hiss(0f, 0.12f, 800f, 350f, 0.03f, 0.8f, 1f, 0.0015f, 0.028f, false);
                    s.Strike(0f, 0.15f, 610f + v * 40f, WoodRatios, 0.16f, 0.025f);
                    return s.Drive(1.5f).Soften(3500f).Finish(0.85f);
                case Sfx.Whoosh:
                case Sfx.WhooshBig:
                {
                    bool big = sound == Sfx.WhooshBig;
                    float dur = big ? 0.42f : 0.24f;
                    s = new Synth(Rate, dur, seed);
                    Whoosh(s, 0f, dur, big ? 260f : 480f, (big ? 1100f : 1900f) + v * 220f, 1f);
                    return s.Soften(5000f).Finish(0.8f);
                }

                // ---------------------------------------------------------- bodies and voices
                case Sfx.Grunt:
                {
                    s = new Synth(Rate, 0.3f, seed);
                    float[][] mouths = { new[] { 640f, 1200f, 430f, 950f }, new[] { 480f, 1000f, 340f, 800f }, new[] { 720f, 1450f, 560f, 1150f }, new[] { 420f, 1650f, 560f, 1200f } };
                    float f = 250f + v * 18f;
                    s.Voice(0f, 0.2f + v * 0.015f, new[] { f * 1.25f, f * 1.05f, f * 0.66f }, mouths[v % 4], 1f, 0.16f, 0.02f);
                    return s.Drive(1.6f).Soften(5500f).Finish(0.85f);
                }
                case Sfx.Yelp:
                case Sfx.Scream:
                {
                    s = new Synth(Rate, 0.46f, seed);
                    float f = 430f + v * 35f;
                    float[][] pitches = { new[] { f, f * 1.9f, f * 0.9f }, new[] { f * 1.6f, f * 1.2f, f * 2f }, new[] { f * 0.9f, f * 1.5f, f * 0.55f }, new[] { f * 1.9f, f * 1.7f, f * 0.8f } };
                    s.Voice(0f, 0.3f + (v % 3) * 0.05f, pitches[v % 4], new[] { 780f, 1500f, 480f + v * 60f, 1750f }, 1f, 0.06f, 0.006f);
                    return s.Drive(1.4f).Soften(6000f).Room(0.08f, 0.6f, 0.5f).Finish(0.8f);
                }
                case Sfx.BodyFall:
                    s = new Synth(Rate, 0.42f, seed);
                    s.Tone(0f, 0.3f, 135f + v * 10f, 50f, 0.03f, 1f, 0.002f, 0.07f);
                    s.Hiss(0f, 0.25f, 900f, 250f, 0.04f, 0.7f, 0.9f, 0.002f, 0.045f, false);
                    s.Tone(0.085f + v * 0.012f, 0.2f, 110f, 55f, 0.03f, 0.55f, 0.002f, 0.045f); // limbs follow
                    s.Hiss(0.085f + v * 0.012f, 0.12f, 1200f, 400f, 0.03f, 0.8f, 0.35f, 0.001f, 0.02f);
                    return s.Drive(1.7f).Soften(3500f).Finish();
                case Sfx.Step:
                    s = new Synth(Rate, 0.09f, seed);
                    s.Tone(0f, 0.08f, 190f + v * 20f, 90f, 0.015f, 0.8f, 0.002f, 0.018f);
                    s.Hiss(0f, 0.06f, 1300f + v * 200f, 600f, 0.02f, 0.9f, 0.5f, 0.002f, 0.012f);
                    return s.Soften(3000f).Finish(0.8f);
                case Sfx.Land:
                    s = new Synth(Rate, 0.2f, seed);
                    s.Tone(0f, 0.16f, 165f + v * 15f, 65f, 0.025f, 1f, 0.002f, 0.04f);
                    s.Hiss(0f, 0.12f, 1100f, 400f, 0.03f, 0.8f, 0.6f, 0.002f, 0.025f);
                    return s.Soften(3000f).Finish(0.85f);
                case Sfx.KOWhistle:
                {
                    s = new Synth(Rate, 1.15f, seed);
                    SlideWhistle(s, 0.06f, 0.62f, 1350f + v * 130f, 330f, 0.5f);
                    s.Tone(0.7f, 0.4f, 150f, 44f, 0.04f, 1.2f, 0.002f, 0.1f);
                    s.Hiss(0.7f, 0.3f, 1400f, 300f, 0.04f, 0.7f, 0.9f, 0.001f, 0.05f, false);
                    return s.Drive(1.3f).Room(0.18f, 0.8f, 0.6f).Soften(7000f).Finish();
                }
                case Sfx.GrabSqueak:
                    s = new Synth(Rate, 0.2f, seed);
                    s.Voice(0f, 0.17f, new[] { 780f + v * 80f, 1250f + v * 90f, 900f }, new[] { 1300f, 2700f, 1700f, 3100f }, 1f, 0.25f, 0.01f, 0.006f);
                    return s.Soften(6000f).Finish(0.75f);
                case Sfx.Throw:
                    s = new Synth(Rate, 0.5f, seed);
                    Whoosh(s, 0f, 0.48f, 240f, 1500f + v * 200f, 1f);
                    s.Tone(0.02f, 0.4f, 260f, 620f, 0.2f, 0.22f, 0.05f, 0.16f, Wave.Triangle, 0.05f, 12f);
                    return s.Soften(5000f).Finish(0.85f);
                case Sfx.Laugh:
                    s = new Synth(Rate, 0.95f, seed);
                    for (int i = 0; i < 5; i++)
                    {
                        float f = (v == 1 ? 430f : 330f + v * 30f) * (1f + 0.1f * (4 - i)) * (i == 0 ? 0.9f : 1f);
                        s.Voice(0.01f + i * 0.17f, 0.13f, new[] { f, f * 1.18f, f * 0.8f }, v == 1 ? new[] { 420f, 2100f, 420f, 1900f } : new[] { 760f, 1300f, 620f, 1150f }, 1f - i * 0.1f, 0.22f, 0.01f);
                    }
                    return s.Drive(1.3f).Soften(6000f).Finish(0.8f);

                // ---------------------------------------------------------- things
                case Sfx.Clang:
                    s = new Synth(Rate, 1f, seed);
                    s.Strike(0f, 1f, 480f + v * 95f, v == 2 ? Pipe : Metal, 0.7f, 0.2f, 0.35f, 0.02f);
                    s.Tone(0f, 0.15f, 220f, 95f, 0.02f, 0.9f, 0.001f, 0.04f);
                    s.Hiss(0f, 0.05f, 4000f, 2500f, 0.02f, 0.8f, 0.6f, 0.0006f, 0.009f);
                    return s.Drive(1.5f).Room(0.12f).Soften(7000f).Finish();
                case Sfx.Wood:
                case Sfx.WoodCrack:
                {
                    bool crack = sound == Sfx.WoodCrack;
                    s = new Synth(Rate, crack ? 0.6f : 0.24f, seed);
                    s.Strike(0f, 0.2f, 250f + v * 45f, WoodRatios, 1f, 0.035f, 0.5f, 0.1f);
                    s.Hiss(0f, 0.1f, 1900f, 800f, 0.02f, 0.9f, 0.9f, 0.0006f, 0.014f);
                    if (crack)
                    {
                        float at = 0.015f;
                        for (int i = 0; i < 9; i++)
                        {
                            s.Hiss(at, 0.05f, s.Random(1500f, 3500f), 900f, 0.02f, 1.4f, 1.1f - i * 0.09f, 0.0005f, 0.007f);
                            s.Strike(at, 0.12f, s.Random(320f, 900f), WoodRatios, 0.4f - i * 0.03f, 0.018f);
                            at += s.Random(0.012f, 0.055f);
                        }
                        s.Tone(0f, 0.25f, 150f, 60f, 0.03f, 0.9f, 0.001f, 0.06f);
                    }
                    return s.Drive(1.5f).Room(0.1f, 0.6f, 0.5f).Soften(6500f).Finish();
                }
                case Sfx.Glass:
                case Sfx.GlassCrack:
                {
                    bool shatter = sound == Sfx.Glass;
                    s = new Synth(Rate, shatter ? 1.2f : 0.32f, seed);
                    s.Hiss(0f, 0.18f, 5200f, 3000f, 0.05f, 0.8f, shatter ? 1f : 0.6f, 0.0006f, shatter ? 0.045f : 0.012f);
                    int pieces = shatter ? 26 : 5;
                    for (int i = 0; i < pieces; i++)
                    {
                        float at = i * i / (float)(pieces * pieces) * (shatter ? 0.75f : 0.12f) + s.Random(0f, 0.02f);
                        s.Strike(at, 0.3f, s.Random(1400f, 3600f), GlassRatios, 0.34f * (1f - 0.7f * i / pieces), s.Random(0.02f, 0.06f));
                    }
                    if (shatter) s.Tone(0f, 0.2f, 210f, 80f, 0.03f, 0.6f, 0.001f, 0.05f);
                    return s.Drive(1.3f).Room(0.18f).Soften(8500f).Finish(0.85f);
                }
                case Sfx.Bell:
                    s = new Synth(Rate, 2.2f, seed);
                    for (int i = 0; i < 2; i++)
                    {
                        s.Strike(i * 0.19f, 2f, 1040f, BellRatios, 0.45f, 0.5f, 0.28f);
                        s.Hiss(i * 0.19f, 0.02f, 5000f, 3000f, 0.01f, 1f, 0.35f, 0.0006f, 0.004f);
                    }
                    return s.Room(0.15f).Soften(7500f).Finish(0.85f);
                case Sfx.Splash:
                    s = new Synth(Rate, 0.85f, seed);
                    s.Hiss(0f, 0.6f, 1300f, 3000f, 0.15f, 0.7f, 0.9f, 0.012f, 0.11f);
                    s.Tone(0f, 0.15f, 180f, 70f, 0.03f, 0.7f, 0.002f, 0.04f);
                    for (int i = 0; i < 11; i++) // droplets
                    {
                        float f = s.Random(450f, 1300f);
                        s.Tone(0.09f + i * 0.055f + s.Random(0f, 0.03f), 0.06f, f, f * 1.8f, 0.025f, 0.32f - i * 0.02f, 0.003f, 0.015f);
                    }
                    return s.Soften(6000f).Finish(0.85f);
                case Sfx.Slip:
                    s = new Synth(Rate, 0.5f, seed);
                    s.Tone(0f, 0.45f, 420f + v * 60f, 1650f, 0.18f, 0.6f, 0.01f, 0.2f, Wave.Triangle, 0.05f, 22f);
                    s.Hiss(0f, 0.3f, 1500f, 3000f, 0.1f, 2f, 0.3f, 0.01f, 0.08f);
                    return s.Soften(5500f).Finish(0.75f);
                case Sfx.Rubber:
                    s = new Synth(Rate, 0.3f, seed);
                    s.Tone(0f, 0.28f, 330f + v * 40f, 150f, 0.05f, 1f, 0.003f, 0.06f, Wave.Triangle, 0.22f, 21f);
                    s.Hiss(0f, 0.05f, 1600f, 800f, 0.02f, 0.9f, 0.5f, 0.001f, 0.01f);
                    return s.Drive(1.4f).Soften(4500f).Finish(0.85f);
                case Sfx.ItemBreak:
                    s = new Synth(Rate, 0.8f, seed);
                    s.Tone(0f, 0.2f, 190f, 65f, 0.03f, 1f, 0.001f, 0.06f);
                    s.Hiss(0f, 0.3f, 2600f, 700f, 0.05f, 0.8f, 0.9f, 0.0008f, 0.045f);
                    for (int i = 0; i < 9; i++) s.Strike(0.04f + i * 0.06f + s.Random(0f, 0.03f), 0.15f, s.Random(280f, 1100f), i % 3 == 0 ? Metal : WoodRatios, 0.4f - i * 0.03f, 0.03f);
                    return s.Drive(1.5f).Room(0.12f).Soften(6500f).Finish();

                // ---------------------------------------------------------- arena
                case Sfx.Boom:
                    s = new Synth(Rate, 1.8f, seed);
                    s.Tone(0f, 1.3f, 170f + v * 20f, 34f, 0.09f, 1.3f, 0.003f, 0.34f);
                    s.Hiss(0f, 1.5f, 2600f, 180f, 0.16f, 0.7f, 1.1f, 0.002f, 0.3f, false);
                    s.Hiss(0f, 0.3f, 3500f, 1200f, 0.05f, 0.8f, 0.7f, 0.001f, 0.04f);
                    s.Tone(0.05f, 0.9f, 220f, 1400f, 0.35f, 0.18f, 0.08f, 0.35f, Wave.Triangle, 0.03f, 9f); // the "wheee" of the exit
                    return s.Drive(2.4f).Room(0.3f, 1.3f, 0.78f).Soften(6000f).Finish(0.97f);
                case Sfx.Shockwave:
                    s = new Synth(Rate, 1.2f, seed);
                    s.Tone(0f, 1f, 110f, 36f, 0.12f, 1.2f, 0.004f, 0.26f, Wave.Sine, 0.08f, 11f);
                    s.Hiss(0f, 0.9f, 900f, 160f, 0.12f, 0.8f, 1f, 0.004f, 0.2f, false);
                    Whoosh(s, 0.05f, 0.7f, 200f, 1100f, 0.5f);
                    return s.Drive(2f).Room(0.2f).Soften(4000f).Finish(0.95f);
                case Sfx.Warning:
                    s = new Synth(Rate, 0.62f, seed);
                    for (int i = 0; i < 2; i++)
                    {
                        s.Tone(i * 0.28f, 0.2f, 587.33f, 587.33f, 1f, 0.6f, 0.008f, 0.12f, Wave.Triangle);
                        s.Tone(i * 0.28f, 0.2f, 440f, 440f, 1f, 0.4f, 0.008f, 0.12f, Wave.Triangle);
                    }
                    return s.Soften(3500f).Finish(0.8f);
                case Sfx.Buzzer:
                    s = new Synth(Rate, 1f, seed);
                    s.Tone(0f, 0.95f, 155f, 155f, 1f, 0.6f, 0.01f, 3f, Wave.Pulse);
                    s.Tone(0f, 0.95f, 196f, 196f, 1f, 0.45f, 0.01f, 3f, Wave.Saw);
                    return s.Drive(1.2f).Soften(1900f).Room(0.25f, 1.2f).Finish(0.85f);
                case Sfx.RopeBoing:
                    s = new Synth(Rate, 0.65f, seed);
                    s.Tone(0f, 0.6f, 150f + v * 25f, 105f + v * 20f, 0.12f, 1f, 0.003f, 0.15f, Wave.Triangle, 0.14f, 13f);
                    s.Tone(0f, 0.5f, 300f + v * 50f, 210f + v * 40f, 0.12f, 0.45f, 0.003f, 0.1f, Wave.Triangle, 0.14f, 13f);
                    s.Hiss(0f, 0.05f, 1300f, 600f, 0.02f, 0.9f, 0.4f, 0.001f, 0.012f);
                    return s.Soften(3500f).Finish(0.85f);
                case Sfx.RopeSnap:
                    s = new Synth(Rate, 0.7f, seed);
                    s.Hiss(0f, 0.1f, 3600f, 1400f, 0.02f, 0.9f, 1.2f, 0.0005f, 0.014f);
                    s.Tone(0f, 0.6f, 520f, 90f, 0.1f, 0.9f, 0.002f, 0.13f, Wave.Triangle, 0.1f, 16f);
                    Whoosh(s, 0.05f, 0.4f, 500f, 1800f, 0.4f);
                    return s.Drive(1.4f).Room(0.12f).Soften(6000f).Finish();
                case Sfx.WindGust:
                    s = new Synth(Rate, 2.6f, seed);
                    Whoosh(s, 0f, 2.6f, 260f, 850f, 1f);
                    Whoosh(s, 0.2f, 2.2f, 500f, 1500f, 0.35f);
                    return s.Soften(3500f).Finish(0.8f);
                case Sfx.BeamSwing:
                    s = new Synth(Rate, 1.3f, seed);
                    Whoosh(s, 0f, 1.25f, 120f, 520f, 1f);
                    s.Tone(0.1f, 1.1f, 62f, 95f, 0.5f, 0.45f, 0.4f, 0.4f, Wave.Triangle, 0.02f, 5f);
                    return s.Drive(1.3f).Soften(2500f).Finish(0.9f);

                // ---------------------------------------------------------- people and moments
                case Sfx.Cheer:
                    s = new Synth(Rate, 2.6f, seed);
                    Crowd(s, 0f, 2.6f, 26, 150f, 380f, 1.25f, new[] { 760f, 1350f }, 0.25f, 0.9f);
                    for (int i = 0; i < 3; i++) SlideWhistle(s, 0.3f + i * 0.5f + s.Random(0f, 0.2f), 0.28f, s.Random(1500f, 1800f), s.Random(2000f, 2400f), 0.035f);
                    return s.Room(0.35f, 1.4f, 0.78f).Soften(5500f).Finish(0.8f);
                case Sfx.Gasp:
                    s = new Synth(Rate, 1.3f, seed);
                    Crowd(s, 0f, 1.3f, 20, 160f, 360f, 0.68f, new[] { 560f, 980f }, 0.06f, 0.7f);
                    return s.Room(0.35f, 1.4f, 0.75f).Soften(4000f).Finish(0.75f);
                case Sfx.Respawn:
                    s = new Synth(Rate, 1f, seed);
                    for (int i = 0; i < 6; i++) s.Strike(i * 0.06f, 0.5f, 523.25f * (float)Math.Pow(2.0, new[] { 0, 4, 7, 12, 16, 19 }[i] / 12.0), Pipe, 0.45f, 0.13f, 1f);
                    return s.Room(0.3f).Soften(7500f).Finish(0.75f);
                case Sfx.WakeUp:
                    s = new Synth(Rate, 0.34f, seed);
                    s.Tone(0f, 0.3f, 260f, 780f, 0.09f, 0.8f, 0.01f, 0.09f, Wave.Triangle, 0.06f, 18f);
                    return s.Finish(0.7f);
                case Sfx.SlowDown:
                    s = new Synth(Rate, 1.2f, seed);
                    s.Tone(0f, 1.1f, 240f, 38f, 0.25f, 1f, 0.02f, 0.4f, Wave.Sine, 0.02f, 7f);
                    s.Hiss(0f, 1f, 1500f, 120f, 0.25f, 0.8f, 0.5f, 0.05f, 0.3f);
                    return s.Room(0.3f, 1.3f).Soften(2500f).Finish(0.85f);

                // ---------------------------------------------------------- loops
                case Sfx.CrowdLoop:
                    s = new Synth(Rate, 7f, seed);
                    Crowd(s, 0f, 7f, 22, 100f, 260f, 1f, new[] { 480f, 1050f }, -1f, -1f);
                    Synth.AddRoom(s.Data, Rate, 0.4f, 1.4f, 0.78f, false);
                    return s.Soften(2600f).FinishLoop(1.2f, 0.7f);
                case Sfx.WindLoop:
                    s = new Synth(Rate, 8f, seed);
                    MovingAir(s, 380f, 160f, 1f);
                    MovingAir(s, 900f, 350f, 0.3f);
                    return s.Soften(2200f).FinishLoop(1.5f, 0.7f);
                default: // CraneLoop
                    s = new Synth(Rate, 5f, seed);
                    s.Tone(0f, 5f, 55f, 55f, 1f, 0.7f, 0.001f, 1000f, Wave.Triangle, 0.004f, 0.8f);
                    s.Tone(0f, 5f, 110.4f, 110.4f, 1f, 0.35f, 0.001f, 1000f, Wave.Triangle, 0.006f, 1.2f);
                    s.Tone(0f, 5f, 165.3f, 165.3f, 1f, 0.12f, 0.001f, 1000f, Wave.Triangle, 0.004f, 0.6f);
                    MovingAir(s, 420f, 80f, 0.25f);
                    return s.Soften(900f).FinishLoop(1f, 0.7f);
            }
        }

        // ------------------------------------------------------------------ shared pieces

        /// <summary>Air that swells and fades while its colour rises and falls again.</summary>
        static void Whoosh(Synth s, float start, float dur, float low, float high, float amp)
        {
            int first = (int)(start * s.Rate), count = Math.Min((int)(dur * s.Rate), s.Data.Length - first);
            var filter = new SynthFilter();
            for (int i = 0; i < count; i++)
            {
                float u = i / (float)count, swell = (float)Math.Sin(Math.PI * Math.Pow(u, 0.75));
                if ((i & 15) == 0) filter.Set(low + (high - low) * swell, 1.6f, s.Rate);
                filter.Run(s.Random(-1f, 1f));
                s.Data[first + i] += filter.Band * swell * swell * amp;
            }
        }

        static void MovingAir(Synth s, float center, float sway, float amp)
        {
            var filter = new SynthFilter();
            float p1 = s.Random(0f, 6f), p2 = s.Random(0f, 6f);
            for (int i = 0; i < s.Data.Length; i++)
            {
                float t = i / (float)s.Rate;
                float slow = 0.6f * (float)Math.Sin(t * 0.9f + p1) + 0.4f * (float)Math.Sin(t * 2.1f + p2);
                if ((i & 31) == 0) filter.Set(center + sway * slow, 1.8f, s.Rate);
                filter.Run(s.Random(-1f, 1f));
                s.Data[i] += filter.Band * amp * (0.7f + 0.3f * slow);
            }
        }

        static void SlideWhistle(Synth s, float start, float dur, float from, float to, float amp)
        {
            int first = (int)(start * s.Rate), count = Math.Min((int)(dur * s.Rate), s.Data.Length - first);
            double phase = 0;
            var air = new SynthFilter();
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)s.Rate, u = i / (float)count;
                float f = from * (float)Math.Pow(to / from, Synth.Smooth(u)) * (1f + 0.012f * (float)Math.Sin(t * 44f));
                if ((i & 31) == 0) air.Set(f, 5f, s.Rate);
                air.Run(s.Random(-1f, 1f));
                float env = Math.Min(1f, t / 0.02f) * Math.Min(1f, (1f - u) / 0.12f);
                s.Data[first + i] += ((float)Math.Sin(phase) + 0.12f * (float)Math.Sin(phase * 2.0) + 0.05f * (float)Math.Sin(phase * 3.0) + air.Band * 0.35f) * amp * env;
                phase += 6.283185307 * f / s.Rate;
            }
        }

        /// <summary>Three detuned saws behind a filter that opens like a trumpet.</summary>
        public static void Brass(Synth s, float start, float dur, float frequency, float amp)
        {
            int first = (int)(start * s.Rate), count = Math.Min((int)((dur + 0.06f) * s.Rate), s.Data.Length - first);
            var filter = new SynthFilter();
            float a = 0f, b = 0.33f, c = 0.71f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)s.Rate;
                float open = Math.Min(1f, t / 0.035f) * (0.55f + 0.45f * (float)Math.Exp(-t / 0.18f));
                float vib = 1f + 0.006f * Math.Min(1f, t / 0.4f) * (float)Math.Sin(t * 34f) - 0.03f * (float)Math.Exp(-t / 0.015f);
                float step = frequency * vib / s.Rate;
                if ((i & 7) == 0) filter.Set(frequency + (frequency * 3f + 900f) * open, 0.9f, s.Rate);
                filter.Run((Synth.Oscillator(Wave.Saw, a, step) + Synth.Oscillator(Wave.Saw, b, step * 1.004f) + Synth.Oscillator(Wave.Saw, c, step * 0.9965f)) * 0.33f);
                a = Wrap(a + step);
                b = Wrap(b + step * 1.004f);
                c = Wrap(c + step * 0.9965f);
                float env = Math.Min(1f, t / 0.012f) * (t > dur ? Math.Max(0f, 1f - (t - dur) / 0.06f) : 1f);
                s.Data[first + i] += filter.Low * amp * env;
            }
        }

        static float Wrap(float phase) => phase >= 1f ? phase - 1f : phase;

        static void Fanfare(Synth s, float[] times, float[] notes, float last)
        {
            for (int i = 0; i < notes.Length; i++)
            {
                float dur = i == notes.Length - 1 ? last : times[i + 1] - times[i] - 0.02f;
                Brass(s, times[i], dur, notes[i], 0.5f);
                Brass(s, times[i], dur, notes[i] * 0.75f, 0.3f); // a fourth below
                Brass(s, times[i], dur, notes[i] * 0.5f, 0.35f);
                s.Tone(times[i], 0.15f, 150f, 65f, 0.02f, 0.5f, 0.002f, 0.05f);
                s.Hiss(times[i], 0.12f, 4500f, 3500f, 0.05f, 0.8f, 0.12f, 0.001f, 0.03f);
            }
        }

        /// <summary>Many voices, each with its own pitch and timing. rise below 0 = steady murmur.</summary>
        static void Crowd(Synth s, float start, float dur, int people, float low, float high, float bend, float[] mouth, float rise, float fall)
        {
            int first = (int)(start * s.Rate), count = Math.Min((int)(dur * s.Rate), s.Data.Length - first);
            var sum = new float[count];
            for (int p = 0; p < people; p++)
            {
                float f0 = s.Random(low, high), delay = rise < 0f ? 0f : s.Random(0f, 0.22f), phase = s.Random(0f, 1f);
                float r1 = s.Random(2f, 6f), r2 = s.Random(0f, 6.28f), r3 = s.Random(0.9f, 2.6f), gain = s.Random(0.5f, 1f) * (float)Math.Sqrt(low / f0);
                for (int i = 0; i < count; i++)
                {
                    float t = i / (float)s.Rate - delay;
                    if (t < 0f) continue;
                    float u = t / dur;
                    float f = f0 * (rise < 0f ? 1f + 0.12f * (float)Math.Sin(t * r1 + r2) : Synth.Lerp(1f, bend, Math.Min(1f, u * 3f)) * (1f - 0.18f * u) * (1f + 0.02f * (float)Math.Sin(t * r1 * 6f + r2)));
                    float step = f / s.Rate;
                    float talk = rise < 0f ? Math.Max(0f, (float)Math.Sin(t * r1 * 1.7f + r2) * (float)Math.Sin(t * r3 + r1)) : 1f;
                    sum[i] += Synth.Oscillator(Wave.Saw, phase, step) * gain * talk;
                    phase = Wrap(phase + step);
                }
            }
            SynthFilter a = default, b = default, c = default;
            a.Set(mouth[0], 2.5f, s.Rate);
            b.Set(mouth[1], 3f, s.Rate);
            c.Set(mouth[1] * 2.1f, 1.5f, s.Rate);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)s.Rate;
                float x = sum[i] * 0.3f + s.Random(-1f, 1f) * (rise < 0f ? 0.5f : 1.1f);
                a.Run(x);
                b.Run(x);
                c.Run(x);
                float env = rise < 0f ? 1f : Math.Min(1f, t / Math.Max(rise, 0.01f)) * (t > dur - fall ? Synth.Smooth(Math.Max(0f, (dur - t) / fall)) : 1f);
                s.Data[first + i] += (a.Band + b.Band * 0.7f + c.Band * 0.3f) * env;
            }
        }
    }
}
