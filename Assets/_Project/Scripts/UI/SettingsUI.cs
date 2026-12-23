using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>Volumes, screen shake, graphics and window options. Used by the main menu and the pause menu.</summary>
    sealed class SettingsUI : UiScreen
    {
        const float Gap = 9f, Width = 1080f, Height = 950f, SideSpace = 36f, FirstRow = 74f;
        const float ResolutionDelay = 0.8f; // stepping through the list must not flash through every mode

        static readonly string[] OffOn = { "Off", "On" }, Qualities = { "Low", "Medium", "High" }, CapNames = { "30", "60", "120", "144", "No Limit" };
        static readonly int[] Caps = { 30, 60, 120, 144, 0 };

        readonly List<Vector2Int> sizes = new List<Vector2Int>();
        RectTransform panel;
        float rowHeight = 68f;
        int rows;
        Vector2Int wanted;
        float applyIn;

        public static SettingsUI Create(UiStack stack) => Create<SettingsUI>(stack);

        protected override void Build()
        {
            bool phone = Application.isMobilePlatform || TouchInput.IsActive; // no window to set up, and bigger rows for fingers
            if (phone) rowHeight = 104f;
            panel = UiKit.Panel("Panel", transform, UiKit.PlumDark, 44f);
            UiKit.Place(UiKit.RootOf(panel), UiKit.Middle, new Vector2(0f, -8f), new Vector2(Width, Height));
            UiKit.Place(UiKit.Tag(panel, "SETTINGS", 52f, UiKit.Teal), UiKit.Top, UiKit.Middle, new Vector2(0f, 4f), new Vector2(420f, 88f));

            First = Row(ToySlider.Create(panel, "Master Volume", GameSettings.MasterVolume, v => GameSettings.MasterVolume = v));
            Row(ToySlider.Create(panel, "Music", GameSettings.MusicVolume, v => GameSettings.MusicVolume = v));
            Row(ToySlider.Create(panel, "Effects", GameSettings.EffectsVolume, v => GameSettings.EffectsVolume = v));
            Row(ToySlider.Create(panel, "Screen Shake", GameSettings.ScreenShake, v => GameSettings.ScreenShake = v));
            Row(ToyChoice.Create(panel, "Graphics", Qualities, GameSettings.GraphicsQuality, i => GameSettings.GraphicsQuality = i));
            Row(ToyChoice.Create(panel, "Screen Effects", OffOn, GameSettings.PostProcessing ? 1 : 0, i => GameSettings.PostProcessing = i == 1));
            if (!phone) WindowRows();

            ToyButton back = ToyButton.Create(panel, "Back", UiKit.Yellow, 36f, Back);
            UiKit.Place(back, UiKit.Bottom, new Vector2(0f, 14f), new Vector2(300f, phone ? 100f : 74f)).Animate();
        }

        void WindowRows()
        {
            Row(ToyChoice.Create(panel, "Resolution", ListSizes(out int current), current, ChooseSize));
            Row(ToyChoice.Create(panel, "Fullscreen", OffOn, GameSettings.Fullscreen ? 1 : 0, i => GameSettings.Fullscreen = i == 1));
            Row(ToyChoice.Create(panel, "VSync", OffOn, GameSettings.VSync ? 1 : 0, i => GameSettings.VSync = i == 1));
            int cap = System.Array.IndexOf(Caps, GameSettings.FrameCap);
            Row(ToyChoice.Create(panel, "Frame Limit", CapNames, cap < 0 ? 1 : cap, i => GameSettings.FrameCap = Caps[i]));
        }

        T Row<T>(T control) where T : ToyControl
        {
            UiKit.Place(control, UiKit.Top, new Vector2(0f, -FirstRow - rows * (rowHeight + Gap)), new Vector2(Width - 2f * SideSpace, rowHeight));
            control.Animate();
            rows++;
            return control;
        }

        protected override void OnShown(bool opened)
        {
            if (opened) UiMotion.On(UiKit.RootOf(panel)).SlideFrom(new Vector2(0f, -90f)).SetAlpha(0f).FadeTo(1f);
        }

        // ------------------------------------------------------------------ resolution

        string[] ListSizes(out int current)
        {
            Resolution[] all = Screen.resolutions;
            for (int i = 0; i < all.Length; i++)
            {
                var size = new Vector2Int(all[i].width, all[i].height); // the list repeats sizes for each refresh rate
                if (size.x >= 1024 && !sizes.Contains(size)) sizes.Add(size);
            }
            Vector2Int now = GameSettings.Resolution;
            if (now.x <= 0) now = new Vector2Int(Screen.width, Screen.height);
            if (!sizes.Contains(now)) sizes.Add(now);
            sizes.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            current = sizes.IndexOf(now);
            wanted = now;
            var names = new string[sizes.Count];
            for (int i = 0; i < names.Length; i++) names[i] = sizes[i].x + " x " + sizes[i].y;
            return names;
        }

        void ChooseSize(int index)
        {
            wanted = sizes[index];
            applyIn = ResolutionDelay;
        }

        void Update()
        {
            if (applyIn <= 0f) return;
            applyIn -= Time.unscaledDeltaTime;
            if (applyIn <= 0f) GameSettings.Resolution = wanted;
        }

        protected override void OnClosed()
        {
            if (applyIn > 0f) GameSettings.Resolution = wanted;
            applyIn = 0f;
            PlayerPrefs.Save();
        }
    }
}
