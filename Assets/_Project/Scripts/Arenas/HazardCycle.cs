using UnityEngine;

namespace Brawler
{
    /// <summary>A hazard that rests, warns and then strikes, again and again. It comes more often as the round escalates.</summary>
    public abstract class HazardCycle : MonoBehaviour, IHazardZone
    {
        public enum Phase { Resting, Warning, Active }

        [Tooltip("Pause between two attacks at round start and at full intensity (s).")]
        public Vector2 PauseSeconds = new Vector2(14f, 5f);
        public float FirstPause = 9f;
        public float WarnSeconds = 1.5f;
        public float ActiveSeconds = 2f;

        protected ArenaRuntime arena;

        public Phase State { get; private set; }
        /// <summary>Seconds until the current phase ends.</summary>
        public float TimeLeft { get; private set; }
        /// <summary>0..1 through the current phase.</summary>
        protected float Progress => 1f - Mathf.Clamp01(TimeLeft / Mathf.Max(0.01f, State == Phase.Warning ? WarnSeconds : ActiveSeconds));

        internal virtual void Init(ArenaRuntime runtime)
        {
            arena = runtime;
            TimeLeft = FirstPause;
            arena.ArenaReset += Restart;
        }

        protected virtual void OnDestroy()
        {
            if (arena != null) arena.ArenaReset -= Restart;
        }

        protected virtual void OnEnable() => HazardRegistry.Add(this);
        protected virtual void OnDisable() => HazardRegistry.Remove(this);

        void Restart()
        {
            State = Phase.Resting;
            TimeLeft = FirstPause;
            OnRest();
        }

        /// <summary>Starts the warning now, for tests and scripted moments.</summary>
        public void Trigger()
        {
            if (State == Phase.Resting) TimeLeft = 0f;
        }

        void FixedUpdate()
        {
            if (arena == null) return;
            float dt = Time.fixedDeltaTime;
            if (State != Phase.Resting || arena.ClockRunning) TimeLeft -= dt;
            float pause = Mathf.Lerp(PauseSeconds.x, PauseSeconds.y, arena.Intensity);
            if (State == Phase.Resting && arena.SuddenDeath) TimeLeft = Mathf.Min(TimeLeft, pause);

            if (TimeLeft <= 0f)
            {
                switch (State)
                {
                    case Phase.Resting:
                        State = Phase.Warning;
                        TimeLeft = WarnSeconds;
                        OnWarn();
                        break;
                    case Phase.Warning:
                        State = Phase.Active;
                        TimeLeft = ActiveSeconds;
                        OnStrike();
                        break;
                    default:
                        State = Phase.Resting;
                        TimeLeft = pause * Random.Range(0.8f, 1.2f);
                        OnRest();
                        break;
                }
            }
            Step(dt);
        }

        protected abstract void OnWarn();
        protected abstract void OnStrike();
        protected abstract void OnRest();
        /// <summary>Every physics step in every phase.</summary>
        protected abstract void Step(float dt);

        public abstract bool IsDangerous(Vector3 point, float lookAhead);
    }
}
