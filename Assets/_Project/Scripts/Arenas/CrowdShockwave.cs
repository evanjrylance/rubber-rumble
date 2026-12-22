using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// The crowd stomps: a ring lights up on the canvas, then a wave runs outward and shoves everyone who is on the
    /// ground. A well-timed jump clears it. Strongest near its centre.
    /// </summary>
    public class CrowdShockwave : HazardCycle
    {
        const float Reach = 5.2f, StrongRadius = 3f;

        [Tooltip("Shove near the centre, at round start and at full intensity (N·s).")]
        public Vector2 Shove = new Vector2(150f, 250f);
        public Vector2 HitDamage = new Vector2(3f, 8f);

        readonly bool[] caught = new bool[ArenaRuntime.MaxFighters];
        Transform ring;    // unit ring, scaled to the front of the wave
        Material ringLook; // its own material
        float waveSpeed;

        public Vector3 Center { get; private set; }
        /// <summary>Radius of the wave front (m).</summary>
        public float Front { get; private set; }

        /// <summary>For the cheering crowd: 0 calm, 1 stomping.</summary>
        public float Excitement => State == Phase.Warning ? Progress : State == Phase.Active ? 1f - 0.5f * Progress : 0f;

        internal void SetRing(Transform unitRing, Material material)
        {
            ring = unitRing;
            ringLook = material;
            ring.gameObject.SetActive(false);
        }

        protected override void OnWarn()
        {
            Vector2 spot = Random.insideUnitCircle * 1.6f;
            Center = new Vector3(spot.x, 0f, spot.y);
            Front = 0f;
            GameEvents.ArenaCue("shockwave_warn", Center, 0.5f + 0.5f * arena.Intensity);
        }

        protected override void OnStrike()
        {
            waveSpeed = Reach / ActiveSeconds;
            for (int i = 0; i < caught.Length; i++) caught[i] = false;
            GameEvents.ArenaCue("shockwave", Center, 0.6f + 0.4f * arena.Intensity);
        }

        protected override void OnRest()
        {
            Front = 0f;
            if (ring != null) ring.gameObject.SetActive(false);
        }

        protected override void Step(float dt)
        {
            if (State != Phase.Active) return;
            Front += waveSpeed * dt;
            for (int i = 0; i < arena.Tracks.Count; i++)
            {
                FighterTrack track = arena.Tracks[i];
                if (caught[i] || track.Fighter is null) continue;
                Vector3 to = track.Hips - Center;
                float height = to.y;
                to.y = 0f;
                float distance = to.magnitude;
                if (distance > Front || distance < Front - 0.6f) continue;
                caught[i] = true;
                // Hips stand at 0.5 m. Whoever is well above that jumped over the wave, whoever is below fell off.
                if (height > 0.85f || height < 0f) continue;
                Vector3 direction = distance > 0.05f ? to / distance : track.Fighter.Controller.Facing;
                float share = Mathf.Lerp(1f, 0.45f, Mathf.InverseLerp(StrongRadius * 0.5f, Reach, distance));
                float shove = Mathf.Lerp(Shove.x, Shove.y, arena.Intensity) * share;
                ArenaParts.Hit(track.Fighter, Mathf.Lerp(HitDamage.x, HitDamage.y, arena.Intensity) * share, BoneId.Hips,
                    direction * shove + Vector3.up * (0.25f * shove), null);
            }
        }

        void Update()
        {
            if (ring == null || State == Phase.Resting) return;
            if (!ring.gameObject.activeSelf) ring.gameObject.SetActive(true);
            ring.localPosition = Center + Vector3.up * 0.03f;
            bool warning = State == Phase.Warning;
            // The warning ring closes in on the centre and blinks faster and faster, then the wave runs out.
            float radius = warning ? Mathf.Lerp(StrongRadius, 0.35f, Progress * Progress) : Mathf.Max(0.3f, Front);
            ring.localScale = new Vector3(radius, warning ? 1f : 1f + 5f * (1f - Progress), radius);
            float alpha = warning ? 0.55f + 0.45f * Mathf.Sin(Progress * Progress * 40f) : 1f - 0.8f * Progress;
            if (ringLook != null) ringLook.SetColor(ArenaFade.ColorId, new Color(1f, warning ? 0.75f : 0.45f, 0.25f, alpha));
        }

        public override bool IsDangerous(Vector3 point, float lookAhead)
        {
            if (arena == null || State == Phase.Resting) return false;
            Vector3 to = point - Center;
            to.y = 0f;
            float distance = to.magnitude;
            if (distance > StrongRadius) return false;
            if (State == Phase.Warning) return TimeLeft + distance * ActiveSeconds / Reach < lookAhead;
            return distance > Front - 0.3f && distance < Front + waveSpeed * lookAhead;
        }
    }
}
