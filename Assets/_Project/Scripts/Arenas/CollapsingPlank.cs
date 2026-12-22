using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// A tired board. Standing on it for a while or landing hard on it makes it crack, a moment later it drops away,
    /// and after some seconds the crane brings a new one. Late in a round boards also give up by themselves.
    /// </summary>
    [DisallowMultipleComponent]
    public class CollapsingPlank : MonoBehaviour, IHazardZone
    {
        public enum Phase { Solid, Cracking, Fallen, Returning }

        const float ReturnSeconds = 0.7f;

        [Tooltip("Seconds one fighter can stand on it, at round start and at full intensity.")]
        public Vector2 HoldSeconds = new Vector2(2.2f, 1.1f);
        [Tooltip("Seconds between the crack and the fall.")]
        public float WarnSeconds = 0.9f;
        public float GoneSeconds = 7f;
        [Tooltip("Landing faster than this cracks it at once (m/s).")]
        public float SlamSpeed = 3.6f;

        ArenaRuntime arena;
        BoxCollider box;
        Transform look;
        float load, timer, ownTime;
        Vector3 fall, spin;

        public Phase State { get; private set; }

        internal void Init(ArenaRuntime runtime, Transform model)
        {
            arena = runtime;
            box = GetComponent<BoxCollider>();
            look = model;
            arena.ArenaReset += Restore;
            Restore();
        }

        void OnEnable() => HazardRegistry.Add(this);
        void OnDisable() => HazardRegistry.Remove(this);

        void OnDestroy()
        {
            if (arena != null) arena.ArenaReset -= Restore;
        }

        public void Restore()
        {
            State = Phase.Solid;
            load = timer = 0f;
            ownTime = Random.Range(6f, 22f);
            box.enabled = true;
            if (look == null) return;
            look.localPosition = Vector3.zero;
            look.localRotation = Quaternion.identity;
            look.gameObject.SetActive(true);
        }

        bool IsOver(Vector3 point, float margin)
        {
            Vector3 p = Quaternion.Inverse(transform.rotation) * (point - transform.position);
            return Mathf.Abs(p.x) < box.size.x * 0.5f + margin && Mathf.Abs(p.z) < box.size.z * 0.5f + margin && p.y > -0.4f && p.y < 1.4f;
        }

        void FixedUpdate()
        {
            if (arena == null) return;
            float dt = Time.fixedDeltaTime;
            timer += dt;
            switch (State)
            {
                case Phase.Solid:
                    Carry(dt);
                    break;
                case Phase.Cracking:
                    if (timer < WarnSeconds) break;
                    Enter(Phase.Fallen);
                    box.enabled = false;
                    fall = Vector3.zero;
                    spin = new Vector3(Random.Range(-50f, 50f), 0f, Random.Range(-70f, 70f));
                    GameEvents.ArenaCue("plank_fall", transform.position, 0.9f);
                    break;
                case Phase.Fallen:
                    if (timer >= GoneSeconds && !Blocked()) Enter(Phase.Returning);
                    break;
                case Phase.Returning:
                    if (timer < ReturnSeconds) break;
                    if (Blocked()) timer = ReturnSeconds * 0.5f; // never closes inside somebody
                    else Restore();
                    break;
            }
        }

        void Enter(Phase next)
        {
            State = next;
            timer = 0f;
        }

        void Carry(float dt)
        {
            int people = 0;
            bool slammed = false;
            for (int i = 0; i < arena.Tracks.Count; i++)
            {
                FighterTrack track = arena.Tracks[i];
                if (track.Fighter is null || !IsOver(track.Hips, 0.05f)) continue;
                people++;
                slammed |= track.WasStopped(Vector3.down, SlamSpeed, out _);
            }
            float hold = Mathf.Lerp(HoldSeconds.x, HoldSeconds.y, arena.Intensity);
            load = people > 0 ? load + people * dt / hold : Mathf.Max(0f, load - 0.4f * dt);

            if (arena.ClockRunning && arena.Intensity > 0.35f) ownTime -= dt * (arena.SuddenDeath ? 2.5f : 1f);
            if (load < 1f && !slammed && ownTime > 0f) return;
            Crack();
        }

        /// <summary>Starts the collapse.</summary>
        public void Crack()
        {
            if (State != Phase.Solid) return;
            Enter(Phase.Cracking);
            GameEvents.ArenaCue("plank_crack", transform.position, 0.7f);
        }

        bool Blocked()
        {
            for (int i = 0; i < arena.Tracks.Count; i++)
                if (!(arena.Tracks[i].Fighter is null) && IsOver(arena.Tracks[i].Hips, 0.4f)) return true;
            return false;
        }

        void Update()
        {
            if (look == null || State == Phase.Solid) return;
            float dt = Time.deltaTime;
            switch (State)
            {
                case Phase.Cracking:
                    if (dt <= 0f) break;
                    float shake = 0.4f + timer / WarnSeconds;
                    look.localPosition = new Vector3(Random.Range(-0.02f, 0.02f), -0.05f * shake, Random.Range(-0.02f, 0.02f)) * shake;
                    look.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-2f, 2f) * shake);
                    break;
                case Phase.Fallen:
                    if (!look.gameObject.activeSelf) break;
                    fall += Physics.gravity * dt;
                    look.position += fall * dt;
                    look.Rotate(spin * dt);
                    if (timer > 2.5f) look.gameObject.SetActive(false);
                    break;
                case Phase.Returning:
                    look.gameObject.SetActive(true);
                    float missing = 1f - Mathf.Clamp01(timer / ReturnSeconds);
                    look.position = transform.position + Vector3.down * (2.5f * missing * missing);
                    look.localRotation = Quaternion.identity;
                    break;
            }
        }

        public bool IsDangerous(Vector3 point, float lookAhead)
        {
            if (arena == null || !IsOver(point + Vector3.up * 0.3f, 0.15f)) return false;
            if (State != Phase.Solid) return true;
            float hold = Mathf.Lerp(HoldSeconds.x, HoldSeconds.y, arena.Intensity);
            return load > 0f && (1f - load) * hold < Mathf.Min(lookAhead, hold * 0.6f);
        }
    }
}
