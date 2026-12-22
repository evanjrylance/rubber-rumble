using UnityEngine;
using UnityEngine.SceneManagement;

namespace Brawler
{
    /// <summary>Moves between scenes: menu, match, rematch. A short colour wipe hides each load.</summary>
    public static class GameFlow
    {
        public const string MenuScene = "MainMenu";
        const int Arenas = 3;

        /// <summary>A wipe covers the screen; nothing should react to buttons.</summary>
        public static bool IsBusy => SceneWipe.IsRunning;

        public static void StartMatch(MatchSetup setup)
        {
            if (IsBusy) return;
            MatchSetup.Current = setup;
            Load(ArenaDefinitionSO.SceneOf(setup.Arena));
        }

        public static void ToMenu() => Load(MenuScene);

        /// <summary>The same match once more.</summary>
        public static void Rematch() => StartMatch(MatchSetup.Current);

        /// <summary>The same rules in one of the other arenas.</summary>
        public static void NextRandomArena()
        {
            if (IsBusy) return;
            MatchSetup setup = MatchSetup.Current;
            setup.Arena = (ArenaId)(((int)setup.Arena + Random.Range(1, Arenas)) % Arenas);
            StartMatch(setup);
        }

        public static ArenaId RandomArena() => (ArenaId)Random.Range(0, Arenas);

        static void Load(string scene)
        {
            if (IsBusy) return;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogError("Scene '" + scene + "' is not in the build settings. Choose Brawler > Setup Project.");
                return;
            }
            SceneWipe.Run(scene);
        }
    }

    /// <summary>Slanted colour bands that sweep in, wait for the scene behind them and sweep out. Lives across scenes.</summary>
    [DisallowMultipleComponent]
    sealed class SceneWipe : MonoBehaviour
    {
        const float SweepSeconds = 0.32f, Stagger = 0.05f, LongestStep = 1f / 30f;
        const int Bands = 5, FramesBehind = 3; // the first frames of a scene build it and are slow

        enum Step { Idle, Covering, Loading, Settling, Leaving }

        static SceneWipe instance;

        readonly RectTransform[] bands = new RectTransform[Bands];
        RectTransform canvas;
        AsyncOperation loading;
        Step step;
        string scene;
        float time;
        int frames;

        public static bool IsRunning => instance != null && instance.step != Step.Idle && instance.step != Step.Leaving;

        public static void Run(string scene)
        {
            if (instance == null)
            {
                var host = new GameObject("Scene Wipe");
                DontDestroyOnLoad(host);
                instance = host.AddComponent<SceneWipe>();
                instance.Build();
            }
            instance.scene = scene;
            instance.time = 0f;
            instance.step = Step.Covering;
            instance.canvas.gameObject.SetActive(true);
            instance.Place(-1f);
        }

        void Build()
        {
            canvas = UiKit.Canvas("Wipe", transform, 1000);
            Color[] colors = { UiKit.Coral, UiKit.Yellow, UiKit.Teal, UiKit.Blue, UiKit.Plum };
            for (int i = 0; i < Bands; i++)
            {
                var band = UiKit.Empty("Band", canvas).gameObject.AddComponent<UnityEngine.UI.Image>();
                band.color = colors[i];
                band.raycastTarget = true; // clicks stop here
                bands[i] = band.rectTransform;
                bands[i].localRotation = Quaternion.Euler(0f, 0f, -12f);
            }
        }

        // The bands lie on top of each other: each later one covers the one before, the last is the resting colour.
        void Place(float phase)
        {
            Vector2 size = canvas.rect.size;
            float width = size.x + size.y * 0.5f + 200f, height = size.y + size.x * 0.4f; // enough to cover the screen while slanted
            for (int i = 0; i < Bands; i++)
            {
                float x = phase < 0f
                    ? -width * (1f - Ease((time - i * Stagger) / SweepSeconds))
                    : width * Ease((time - (Bands - 1 - i) * Stagger) / SweepSeconds);
                UiKit.Place(bands[i], UiKit.Middle, new Vector2(x, 0f), new Vector2(width, height));
            }
        }

        static float Ease(float t)
        {
            t = 1f - Mathf.Clamp01(t);
            return 1f - t * t * t;
        }

        void Update()
        {
            const float whole = SweepSeconds + (Bands - 1) * Stagger;
            time += Mathf.Min(Time.unscaledDeltaTime, LongestStep);
            switch (step)
            {
                case Step.Covering:
                    Place(-1f);
                    if (time < whole) return;
                    Time.timeScale = 1f; // whatever paused or slowed the old scene ends with it
                    loading = SceneManager.LoadSceneAsync(scene);
                    step = Step.Loading;
                    return;
                case Step.Loading:
                    if (loading != null && !loading.isDone) return;
                    loading = null;
                    Time.timeScale = 1f;
                    frames = 0;
                    step = Step.Settling;
                    return;
                case Step.Settling:
                    if (++frames < FramesBehind) return;
                    time = 0f;
                    step = Step.Leaving;
                    return;
                case Step.Leaving:
                    Place(1f);
                    if (time < whole) return;
                    step = Step.Idle;
                    canvas.gameObject.SetActive(false);
                    return;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => instance = null;
    }
}
