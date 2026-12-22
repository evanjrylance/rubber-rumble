using System;
using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Recorded sounds and music in Resources/Audio, all from freesound.org (CC0, see CREDITS.md there). Files are found
    /// by the Freesound number at the start of their name. A sound without files keeps its synthesised version.
    /// </summary>
    public static class SoundFiles
    {
        public const string Folder = "Audio";
        const float LoudWindow = 0.05f, LoudTarget = 0.3f, LoopTarget = 0.12f, Peak = 0.95f; // one loudness for all recordings
        const float LoopBlend = 1.5f;

        readonly struct Entry
        {
            public readonly Sfx Sound;
            public readonly float MaxSeconds;
            public readonly int[] Files;

            public Entry(Sfx sound, float maxSeconds, params int[] files)
            {
                Sound = sound;
                MaxSeconds = maxSeconds;
                Files = files;
            }
        }

        static readonly Entry[] Effects =
        {
            new Entry(Sfx.UiMove, 0.2f, 448086, 657948), new Entry(Sfx.UiClick, 0.3f, 171697, 268108),
            new Entry(Sfx.RoundWin, 2.5f, 580310, 269198), new Entry(Sfx.MatchWin, 4.5f, 456966),
            new Entry(Sfx.PunchLight, 0.45f, 348242, 348243, 209765, 458867), new Entry(Sfx.PunchHeavy, 0.8f, 439747, 269028, 276600, 517744),
            new Entry(Sfx.Slap, 0.5f, 564230, 539163, 209764), new Entry(Sfx.Bonk, 0.8f, 882289, 540790, 518645),
            new Entry(Sfx.Block, 0.4f, 321810, 388028), new Entry(Sfx.Whoosh, 0.45f, 60013, 60009, 60030, 60007),
            new Entry(Sfx.WhooshBig, 0.5f, 59992, 60026, 389590), new Entry(Sfx.Grunt, 0.6f, 547209, 252235, 344004),
            new Entry(Sfx.Yelp, 0.5f, 45606, 515624, 50924), new Entry(Sfx.Scream, 1.2f, 416840, 458620, 577972),
            new Entry(Sfx.BodyFall, 0.7f, 346692, 500283, 447922), new Entry(Sfx.KOWhistle, 1.6f, 497093, 698605, 698606),
            new Entry(Sfx.GrabSqueak, 0.5f, 468443, 448819, 448821), new Entry(Sfx.Clang, 1.2f, 125404, 329961, 329962, 741357),
            new Entry(Sfx.WoodCrack, 0.9f, 164472, 536777), new Entry(Sfx.ItemBreak, 1.2f, 66780, 536777),
            new Entry(Sfx.Glass, 1.6f, 221528, 156578, 233607), new Entry(Sfx.Bell, 2.2f, 611113), new Entry(Sfx.Splash, 1.3f, 398032, 186748),
            new Entry(Sfx.Rubber, 0.8f, 882279, 540788), new Entry(Sfx.RopeBoing, 0.9f, 882272, 543641), new Entry(Sfx.Boom, 2.2f, 431174, 587184),
            new Entry(Sfx.Cheer, 4f, 333404, 32260, 182571), new Entry(Sfx.Gasp, 1.6f, 207779, 635110, 437667),
            new Entry(Sfx.CrowdLoop, 25f, 424295), new Entry(Sfx.WindLoop, 30f, 645305)
        };

        // Track, file, volume. A calm one for the menu, a fast one for every arena, brought to similar loudness.
        static readonly (string Track, int File, float Volume)[] Songs =
        {
            ("menu", 670039, 1f), ("rooftop", 676998, 0.92f), ("ring", 865574, 0.6f), ("crane", 466998, 0.7f)
        };

        static Dictionary<int, AudioClip> found;

        static void Find()
        {
            if (found != null) return;
            found = new Dictionary<int, AudioClip>();
            foreach (AudioClip clip in Resources.LoadAll<AudioClip>(Folder))
                if (NumberOf(clip.name, out int number)) found[number] = clip;
        }

        static bool NumberOf(string name, out int number)
        {
            int end = name.IndexOf('_');
            return int.TryParse(end > 0 ? name.Substring(0, end) : name, out number);
        }

        /// <summary>For the importer: music is streamed, effects are unpacked in memory.</summary>
        public static bool IsMusic(string fileName) =>
            NumberOf(fileName, out int number) && Array.Exists(Songs, s => s.File == number);

        /// <summary>The recording for a music track, or null. It is played as it is.</summary>
        public static AudioClip Song(string track, out float volume)
        {
            Find();
            volume = 1f;
            int index = Array.FindIndex(Songs, s => s.Track == track);
            if (index < 0 || !found.TryGetValue(Songs[index].File, out AudioClip clip) || clip == null) return null;
            volume = Songs[index].Volume;
            return clip;
        }

        /// <summary>The recordings of one effect, unprepared. Empty when there are none.</summary>
        public static List<AudioClip> Recordings(Sfx sound)
        {
            Find();
            var list = new List<AudioClip>();
            int index = Array.FindIndex(Effects, e => e.Sound == sound);
            if (index < 0) return list;
            foreach (int file in Effects[index].Files)
                if (found.TryGetValue(file, out AudioClip clip) && clip != null) list.Add(clip);
            return list;
        }

        /// <summary>Trimmed, mono and as loud as all the others. Null when the samples cannot be read.</summary>
        public static AudioClip Prepare(Sfx sound, AudioClip clip)
        {
            var samples = new float[clip.samples * clip.channels];
            if (samples.Length == 0 || !clip.GetData(samples, 0)) return null;
            float seconds = Array.Find(Effects, e => e.Sound == sound).MaxSeconds;
            float[] mono = Shape(samples, clip.channels, clip.frequency, seconds, SoundBank.IsLoop(sound));
            if (mono == null) return null;
            AudioClip made = AudioClip.Create(sound + " " + clip.name, mono.Length, 1, clip.frequency, false);
            made.SetData(mono, 0);
            return made;
        }

        /// <summary>Plain arithmetic, no Unity objects. Null for silence.</summary>
        public static float[] Shape(float[] samples, int channels, int rate, float maxSeconds, bool loop)
        {
            int count = samples.Length / channels;
            var mono = new float[count];
            float peak = 0f;
            for (int i = 0; i < count; i++)
            {
                float sum = 0f;
                for (int c = 0; c < channels; c++) sum += samples[i * channels + c];
                mono[i] = sum / channels;
                peak = Math.Max(peak, Math.Abs(mono[i]));
            }
            if (!(peak > 0.0001f)) return null;

            // A hit has to be heard in the frame it happens, so the silence in front goes.
            int first = 0, last = count - 1;
            while (Math.Abs(mono[first]) < peak * 0.06f) first++;
            while (Math.Abs(mono[last]) < peak * 0.01f) last--;
            first = Math.Max(0, first - rate * 3 / 1000);
            int length = Math.Min(last - first + 1, (int)(maxSeconds * rate));
            bool cut = length < last - first + 1;

            float[] result;
            int blend = (int)(LoopBlend * rate);
            if (loop && length > blend * 3)
            {
                // The end fades into the beginning, so there is no seam.
                result = new float[length - blend];
                Array.Copy(mono, first, result, 0, result.Length);
                for (int i = 0; i < blend; i++)
                {
                    double u = i / (double)blend * Math.PI * 0.5;
                    result[i] = (float)(mono[first + i] * Math.Sin(u) + mono[first + result.Length + i] * Math.Cos(u));
                }
            }
            else
            {
                result = new float[length];
                Array.Copy(mono, first, result, 0, length);
                int fade = Math.Min(length, (int)((cut ? Math.Min(0.25f * maxSeconds, 0.6f) : 0.01f) * rate));
                for (int i = 0; i < fade; i++) result[length - 1 - i] *= i / (float)fade;
            }

            // As loud as its loudest moment, but never clipped.
            int window = Math.Max(1, Math.Min(result.Length, (int)(LoudWindow * rate)));
            double energy = 0, loudest = 0;
            peak = 0f;
            for (int i = 0; i < result.Length; i++)
            {
                energy += result[i] * (double)result[i];
                if (i >= window) energy -= result[i - window] * (double)result[i - window];
                loudest = Math.Max(loudest, energy);
                peak = Math.Max(peak, Math.Abs(result[i]));
            }
            float rms = (float)Math.Sqrt(loudest / window);
            if (!(rms > 0f)) return null;
            float gain = Math.Min((loop ? LoopTarget : LoudTarget) / rms, Peak / peak);
            for (int i = 0; i < result.Length; i++) result[i] *= gain;
            return result;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => found = null;
    }
}
