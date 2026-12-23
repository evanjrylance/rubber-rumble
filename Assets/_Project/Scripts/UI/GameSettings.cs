using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>Player preferences, saved at once. Listeners apply them.</summary>
    public static class GameSettings
    {
        const string Prefix = "Brawler.";

        static float master = 0.8f, music = 0.6f, effects = 0.9f, shake = 1f;
        static int quality = 2, frameCap = 60, width, height, touchSize = 1;
        static bool postProcessing = true, vSync = true, fullscreen, leftHanded, vibration = true;
        static bool loaded;

        /// <summary>Any value changed.</summary>
        public static event Action Changed;

        /// <summary>0..1.</summary>
        public static float MasterVolume { get { Load(); return master; } set => Set("Master", ref master, Mathf.Clamp01(value)); }
        public static float MusicVolume { get { Load(); return music; } set => Set("Music", ref music, Mathf.Clamp01(value)); }
        public static float EffectsVolume { get { Load(); return effects; } set => Set("Effects", ref effects, Mathf.Clamp01(value)); }
        /// <summary>0..1, multiplies camera shake.</summary>
        public static float ScreenShake { get { Load(); return shake; } set => Set("Shake", ref shake, Mathf.Clamp01(value)); }
        /// <summary>0 = Low, 1 = Medium, 2 = High.</summary>
        public static int GraphicsQuality { get { Load(); return quality; } set => Set("Quality", ref quality, Mathf.Clamp(value, 0, 2)); }
        /// <summary>Bloom, colour grading and the like.</summary>
        public static bool PostProcessing { get { Load(); return postProcessing; } set => Set("PostProcessing", ref postProcessing, value); }
        public static bool VSync { get { Load(); return vSync; } set => Set("VSync", ref vSync, value); }
        /// <summary>Frames per second without vsync. 0 = no limit.</summary>
        public static int FrameCap { get { Load(); return frameCap; } set => Set("FrameCap", ref frameCap, Mathf.Max(0, value)); }
        public static bool Fullscreen { get { Load(); return fullscreen; } set => Set("Fullscreen", ref fullscreen, value); }
        /// <summary>Touch buttons: 0 = small, 1 = medium, 2 = large.</summary>
        public static int TouchSize { get { Load(); return touchSize; } set => Set("TouchSize", ref touchSize, Mathf.Clamp(value, 0, 2)); }
        /// <summary>Joystick on the right, buttons on the left.</summary>
        public static bool LeftHanded { get { Load(); return leftHanded; } set => Set("LeftHanded", ref leftHanded, value); }
        /// <summary>The phone ticks when buttons and hits land.</summary>
        public static bool Vibration { get { Load(); return vibration; } set => Set("Vibration", ref vibration, value); }
        /// <summary>Zero = never chosen, the window stays as it is.</summary>
        public static Vector2Int Resolution
        {
            get { Load(); return new Vector2Int(width, height); }
            set
            {
                Load();
                if (width == value.x && height == value.y) return;
                width = value.x;
                height = value.y;
                PlayerPrefs.SetInt(Prefix + "Width", width);
                PlayerPrefs.SetInt(Prefix + "Height", height);
                Notify();
            }
        }

        internal static void Notify() => Changed?.Invoke();

        static void Set(string key, ref float field, float value)
        {
            Load();
            if (field == value) return;
            field = value;
            PlayerPrefs.SetFloat(Prefix + key, value);
            Notify();
        }

        static void Set(string key, ref int field, int value)
        {
            Load();
            if (field == value) return;
            field = value;
            PlayerPrefs.SetInt(Prefix + key, value);
            Notify();
        }

        static void Set(string key, ref bool field, bool value)
        {
            Load();
            if (field == value) return;
            field = value;
            PlayerPrefs.SetInt(Prefix + key, value ? 1 : 0);
            Notify();
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            master = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Master", 0.8f));
            music = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Music", 0.6f));
            effects = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Effects", 0.9f));
            shake = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Shake", 1f));
            quality = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Quality", Application.isMobilePlatform ? 1 : 2), 0, 2);
            postProcessing = PlayerPrefs.GetInt(Prefix + "PostProcessing", 1) != 0;
            vSync = PlayerPrefs.GetInt(Prefix + "VSync", 1) != 0;
            frameCap = Mathf.Max(0, PlayerPrefs.GetInt(Prefix + "FrameCap", 60));
            fullscreen = PlayerPrefs.GetInt(Prefix + "Fullscreen", 0) != 0;
            touchSize = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "TouchSize", 1), 0, 2);
            leftHanded = PlayerPrefs.GetInt(Prefix + "LeftHanded", 0) != 0;
            vibration = PlayerPrefs.GetInt(Prefix + "Vibration", 1) != 0;
            width = PlayerPrefs.GetInt(Prefix + "Width", 0);
            height = PlayerPrefs.GetInt(Prefix + "Height", 0);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            Changed = null;
            loaded = false;
        }
    }
}
