using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Slow motion for the big moments: heavy knockouts (rate limited) and the last elimination of a round.
    /// Works together with the two others that touch Time.timeScale:
    /// a hitstop goes first and is never overwritten (it restores the speed it found), and a paused game (timeScale 0)
    /// stops the clock here, so the slow motion goes on after the pause. If anybody else sets a new speed, that speed wins.
    /// Physics keeps its 60 Hz step in game time: muscles are tuned for it, and interpolated bodies stay smooth.
    /// </summary>
    [DisallowMultipleComponent]
    public class SlowMotionDirector : MonoBehaviour
    {
        public const float SlowScale = 0.25f, HoldSeconds = 0.8f, ReturnSeconds = 0.4f;
        /// <summary>Real seconds between two slow motions after ordinary knockouts.</summary>
        public const float KnockoutGap = 9f;
        const float FinaleGap = 3f;

        static SlowMotionDirector current;

        float clock = -1f;          // real seconds since the start, below 0 = idle
        bool applied;               // timeScale is ours right now
        float baseScale, appliedScale;
        float sinceLast = 1000f, sinceElimination = 1000f;

        /// <summary>0 = normal speed, 1 = fully slowed. Music and sound follow it.</summary>
        public static float Amount { get; private set; }
        public static bool IsActive => current != null && current.clock >= 0f;

        void OnEnable()
        {
            current = this;
            CombatEvents.OnHeavyKO += HeavyKnockout;
            GameEvents.OnFighterEliminated += Eliminated;
        }

        void OnDisable()
        {
            CombatEvents.OnHeavyKO -= HeavyKnockout;
            GameEvents.OnFighterEliminated -= Eliminated;
            Stop();
            if (current == this) current = null;
        }

        void HeavyKnockout(HitInfo hit) => Play(KnockoutGap);
        void Eliminated(FighterCombat fighter, FighterCombat attacker, Vector3 exit) => sinceElimination = 0f;

        /// <summary>The match counts an elimination one physics step after the event, so look at the scoreboard for a moment.</summary>
        void WatchFinale()
        {
            MatchManager match = MatchManager.Current;
            if (match == null || match.Phase != MatchPhase.Fighting || match.Entrants.Count < 2) return;
            int left = 0;
            for (int i = 0; i < match.Entrants.Count; i++)
                if (!match.Entrants[i].IsOut) left++;
            if (left > 1) return;
            sinceElimination = 1000f;
            Play(FinaleGap);
        }

        /// <summary>Starts a slow motion unless the last one began less than minGap real seconds ago.</summary>
        public bool Play(float minGap = 0f)
        {
            if (sinceLast < minGap) return false;
            sinceLast = 0f;
            clock = 0f;
            return true;
        }

        void Update()
        {
            if (sinceElimination < 0.3f) WatchFinale();
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>One frame. dt in real seconds.</summary>
        public void Tick(float dt)
        {
            if (Time.timeScale == 0f) return; // paused: the menu owns the time
            dt = Mathf.Min(dt, 0.1f);
            sinceLast += dt;
            sinceElimination += dt;
            if (clock < 0f || HitstopService.IsActive) return;

            if (!applied)
            {
                baseScale = Time.timeScale;
                applied = true;
            }
            else if (Time.timeScale != appliedScale)
            {
                Release(); // somebody chose another speed
                return;
            }

            clock += dt;
            float back = Mathf.Clamp01((clock - HoldSeconds) / ReturnSeconds);
            Amount = 1f - Mathf.SmoothStep(0f, 1f, back);
            Time.timeScale = Mathf.Lerp(baseScale, Mathf.Min(SlowScale, baseScale), Amount);
            appliedScale = Time.timeScale; // read back, so the comparison above is exact
            if (back >= 1f) Release();
        }

        void Stop()
        {
            if (applied && Time.timeScale == appliedScale) Time.timeScale = baseScale;
            Release();
        }

        void Release()
        {
            clock = -1f;
            applied = false;
            Amount = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            current = null;
            Amount = 0f;
        }
    }
}
