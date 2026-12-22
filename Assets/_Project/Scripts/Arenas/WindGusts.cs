using UnityEngine;

namespace Brawler
{
    /// <summary>Gusts that push everybody across the roof. The windsock swings round first. Big units give shelter.</summary>
    public class WindGusts : HazardCycle
    {
        const float FootingGain = 15f; // how hard a standing fighter holds its ground (UprightStabilizer.moveGain)

        [Tooltip("How fast a gust carries someone who stands still, at round start and at full intensity (m/s).")]
        public Vector2 DriftSpeed = new Vector2(0.8f, 1.6f);

        /// <summary>Unit vector, where the current or next gust blows to.</summary>
        public Vector3 Direction { get; private set; } = Vector3.right;
        /// <summary>0..1, rises and falls smoothly.</summary>
        public float Strength { get; private set; }

        protected override void OnWarn()
        {
            float angle = Random.Range(-28f, 28f) + (Random.value < 0.5f ? 0f : 180f); // mostly along the wide side
            Direction = Quaternion.Euler(0f, angle, 0f) * Vector3.right;
            GameEvents.ArenaCue("wind_warn", -Direction * 4f + Vector3.up, 0.4f + 0.5f * arena.Intensity);
        }

        protected override void OnStrike() => GameEvents.ArenaCue("wind", -Direction * 3f + Vector3.up, 0.5f + 0.5f * arena.Intensity);

        protected override void OnRest()
        {
            Strength = 0f;
            arena.Wind = Vector3.zero;
        }

        protected override void Step(float dt)
        {
            if (State != Phase.Active) return;
            Strength = Mathf.Clamp01(Mathf.Min(Progress / 0.15f, (1f - Progress) / 0.25f));
            float drift = Mathf.Lerp(DriftSpeed.x, DriftSpeed.y, arena.Intensity) * Strength;
            arena.Wind = Direction * (drift * 6f);

            for (int i = 0; i < arena.Tracks.Count; i++)
            {
                FighterTrack track = arena.Tracks[i];
                if (track.Fighter is null) continue;
                float push = drift * (Sheltered(track.Chest) ? 0.25f : 1f);
                RagdollState state = track.Fighter.Controller.State;
                bool footing = track.Fighter.Controller.IsGrounded && state != RagdollState.KO;
                // On their feet people lean into it. Lying or flying they are dragged toward a multiple of the drift speed.
                float acceleration = footing
                    ? push * FootingGain
                    : Mathf.Clamp((2.2f * push - Vector3.Dot(track.Velocity, Direction)) * 6f, 0f, 9f);
                if (acceleration > 0.01f) ArenaParts.Accelerate(track.Fighter.Rig, Direction * acceleration);
            }

            for (int i = 0; i < GrabbableItem.All.Count; i++)
            {
                GrabbableItem item = GrabbableItem.All[i];
                if (item.Holder != null || item.Body == null || item.Body.isKinematic) continue;
                float missing = 1.5f * drift - Vector3.Dot(item.Body.linearVelocity, Direction);
                if (missing > 0f) item.Body.AddForce(Direction * Mathf.Min(6f, missing * 6f), ForceMode.Acceleration);
            }
        }

        /// <summary>Something solid stands close by on the windward side.</summary>
        bool Sheltered(Vector3 chest) =>
            Physics.Raycast(chest + Vector3.down * 0.25f, -Direction, 1.6f, LayerMask.GetMask(ToyShapes.GroundLayer), QueryTriggerInteraction.Ignore);

        /// <summary>Places from which the gust carries someone over the edge.</summary>
        public override bool IsDangerous(Vector3 point, float lookAhead)
        {
            if (arena == null || State == Phase.Resting || (State == Phase.Warning && TimeLeft > lookAhead)) return false;
            float drift = Mathf.Lerp(DriftSpeed.x, DriftSpeed.y, arena.Intensity);
            float left = State == Phase.Active ? TimeLeft : ActiveSeconds;
            float reach = Mathf.Clamp(drift * left, 0.4f, 2.5f);
            return !arena.HasFloor(point + Direction * reach) || !arena.HasFloor(point + Direction * (reach * 0.5f));
        }
    }
}
