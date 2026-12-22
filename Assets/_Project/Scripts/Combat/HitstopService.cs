using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Freezes the whole game for two to four frames when a heavy strike lands. Light hits keep the flow.
    /// Dips Time.timeScale and counts in unscaled time. Overlapping requests merge into the longest one.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HitstopService : MonoBehaviour
    {
        public const float MinSeconds = 0.034f, MaxSeconds = 0.067f;
        const float HeavyDamage = 9f;   // from here on a hit stops the game
        const float FullDamage = 35f;   // damage that gives the longest stop
        const float FrozenScale = 0.05f; // not zero, so nothing mistakes it for a paused game

        static HitstopService runner;
        static bool enabledFlag = true;
        static bool active;
        static float savedScale = 1f, appliedScale, endTime;

        /// <summary>Tests and accessibility options turn it off.</summary>
        public static bool Enabled
        {
            get => enabledFlag;
            set
            {
                enabledFlag = value;
                if (!value) Restore();
            }
        }

        public static bool IsActive => active;

        public static void ForDamage(float damage)
        {
            if (damage >= HeavyDamage) Play(Mathf.Lerp(MinSeconds, MaxSeconds, Mathf.InverseLerp(HeavyDamage, FullDamage, damage)));
        }

        public static void Play(float seconds)
        {
            if (!enabledFlag || !Application.isPlaying || !(seconds > 0f) || Time.timeScale <= 0f) return;
            seconds = Mathf.Min(seconds, MaxSeconds);

            if (active && Time.timeScale == appliedScale)
            {
                endTime = Mathf.Max(endTime, Time.unscaledTime + seconds);
                return;
            }
            if (runner == null)
            {
                var host = new GameObject("Hitstop") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(host);
                runner = host.AddComponent<HitstopService>();
            }
            savedScale = Time.timeScale;
            Time.timeScale = savedScale * FrozenScale;
            appliedScale = Time.timeScale; // read back, so later comparisons are exact
            endTime = Time.unscaledTime + seconds;
            active = true;
        }

        void Update()
        {
            if (!active || Time.timeScale == 0f) return; // paused: wait, the pause menu will bring the dipped scale back
            if (Time.timeScale != appliedScale) active = false; // someone else set a new speed, keep it
            else if (Time.unscaledTime >= endTime) Restore();
        }

        void OnDisable() => Restore();

        static void Restore()
        {
            if (!active || Time.timeScale == 0f) return; // paused: Update finishes the job afterwards
            if (Time.timeScale == appliedScale) Time.timeScale = savedScale;
            active = false;
        }

        /// <summary>Statics survive when Enter Play Mode skips the domain reload.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            runner = null;
            enabledFlag = true;
            active = false;
        }
    }
}
