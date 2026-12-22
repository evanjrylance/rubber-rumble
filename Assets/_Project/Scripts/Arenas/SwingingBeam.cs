using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// A steel beam on two long cables. It waits high up at one side, a buzzer and its shadow on the deck announce it,
    /// then it swings across the main deck and back. Lying down lets it pass.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class SwingingBeam : HazardCycle
    {
        static readonly Vector3 Size = new Vector3(ArenaPlan.BeamWidth, ArenaPlan.BeamHeight, ArenaPlan.BeamLength);

        public Vector2 HitDamage = new Vector2(14f, 28f);
        [Tooltip("Knockback at round start and at full intensity (N·s). 350 knocks down.")]
        public Vector2 HitImpulse = new Vector2(240f, 360f);

        static readonly float[] Lanes = { -1.2f, -0.4f, 0.5f };

        readonly float[] rest = new float[ArenaRuntime.MaxFighters];
        Rigidbody body;
        Transform cables, shadow;
        Material shadowLook;
        float lane = -0.4f, laneNow = -0.4f;

        /// <summary>Degrees from hanging straight down, negative = left.</summary>
        public float Angle { get; private set; } = -ArenaPlan.BeamSwing;

        internal override void Init(ArenaRuntime runtime)
        {
            base.Init(runtime);
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.position = transform.position = PositionAt(Angle, laneNow);
        }

        /// <param name="cableRoot">Its origin is the suspension point. It is turned with the swing.</param>
        internal void SetLook(Transform cableRoot, Transform shadowStrip, Material shadowMaterial)
        {
            cables = cableRoot;
            shadow = shadowStrip;
            shadowLook = shadowMaterial;
            shadow.gameObject.SetActive(false);
        }

        static Vector3 PositionAt(float angle, float z)
        {
            float a = angle * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * ArenaPlan.BeamCable, ArenaPlan.BeamPivot - Mathf.Cos(a) * ArenaPlan.BeamCable, z);
        }

        /// <summary>Two passes, there and back, in the rhythm of a pendulum.</summary>
        static float AngleAt(float progress) => -ArenaPlan.BeamSwing * Mathf.Cos(Mathf.Clamp01(progress) * 2f * Mathf.PI);

        protected override void OnWarn()
        {
            lane = Lanes[Random.Range(0, Lanes.Length)];
            // Escalation makes the swing faster, not only stronger.
            ActiveSeconds = Mathf.Lerp(5.4f, 4.2f, arena.Intensity);
            GameEvents.ArenaCue("beam_warn", PositionAt(Angle, lane), 0.6f + 0.4f * arena.Intensity);
        }

        protected override void OnStrike() { }

        protected override void OnRest() => Angle = -ArenaPlan.BeamSwing;

        protected override void Step(float dt)
        {
            for (int i = 0; i < rest.Length; i++) rest[i] -= dt;
            laneNow = Mathf.MoveTowards(laneNow, lane, 1.6f * dt);
            float before = Angle;
            if (State == Phase.Active) Angle = AngleAt(Progress);
            // It trembles while the buzzer sounds.
            float shake = State == Phase.Warning ? Mathf.Sin(Time.fixedTime * 45f) * 0.5f : 0f;
            Vector3 next = PositionAt(Angle + shake, laneNow);
            body.MovePosition(next);
            if (State != Phase.Active) return;

            Vector3 speed = (PositionAt(Angle, laneNow) - PositionAt(before, laneNow)) / dt;
            if (speed.sqrMagnitude < 2.25f) return;
            for (int i = 0; i < arena.Tracks.Count; i++)
            {
                FighterTrack track = arena.Tracks[i];
                if (rest[i] > 0f || track.Fighter is null) continue;
                BoneId bone = Touched(track.Fighter.Rig, next, speed * (2f * dt));
                if (bone == BoneId.Hips && !hitHips) continue;
                rest[i] = 1.2f;
                float share = Mathf.InverseLerp(1f, 6f, speed.magnitude);
                float impulse = Mathf.Lerp(HitImpulse.x, HitImpulse.y, arena.Intensity) * Mathf.Lerp(0.5f, 1f, share);
                Vector3 direction = new Vector3(Mathf.Sign(speed.x), 0.3f, Random.Range(-0.15f, 0.15f)).normalized;
                ArenaParts.Hit(track.Fighter, Mathf.Lerp(HitDamage.x, HitDamage.y, arena.Intensity) * Mathf.Lerp(0.5f, 1f, share), bone, direction * impulse, "beam_hit");
            }
        }

        bool hitHips;

        /// <summary>The torso part that the beam reaches in this step. Hips count only if hitHips is set.</summary>
        BoneId Touched(RagdollRig rig, Vector3 at, Vector3 ahead)
        {
            hitHips = false;
            float best = 0.24f;
            BoneId found = BoneId.Hips;
            for (int i = 0; i <= (int)BoneId.Head; i++)
            {
                Vector3 p = rig.Bodies[i].worldCenterOfMass;
                float gap = Mathf.Min(ArenaParts.DistanceToBox(p, at, Quaternion.identity, Size), ArenaParts.DistanceToBox(p, at + ahead, Quaternion.identity, Size));
                if (gap >= best) continue;
                best = gap;
                found = (BoneId)i;
                hitHips = i == 0;
            }
            return found;
        }

        void LateUpdate()
        {
            if (cables != null)
            {
                Vector3 pivot = new Vector3(0f, ArenaPlan.BeamPivot, transform.position.z);
                cables.localPosition = pivot;
                cables.localRotation = Quaternion.FromToRotation(Vector3.down, transform.localPosition - pivot);
            }
            if (shadow == null) return;
            bool visible = State != Phase.Resting;
            if (shadow.gameObject.activeSelf != visible) shadow.gameObject.SetActive(visible);
            if (!visible) return;
            // While warning it marks the whole lane, then it follows the beam.
            bool warning = State == Phase.Warning;
            float x = Mathf.Clamp(transform.localPosition.x, -2.35f, 2.35f);
            shadow.localPosition = new Vector3(warning ? 0f : x, 0.02f, lane);
            shadow.localScale = new Vector3(warning ? 5.2f : 0.9f, 1f, ArenaPlan.BeamLength + 0.2f);
            float height = Mathf.InverseLerp(5f, 0.5f, transform.localPosition.y);
            if (shadowLook != null) shadowLook.SetColor(ArenaFade.ColorId, warning
                ? new Color(0.75f, 0.08f, 0.05f, 0.3f + 0.25f * Mathf.Sin(TimeLeft * 14f))
                : new Color(0.05f, 0.03f, 0.08f, 0.25f + 0.45f * height));
        }

        public override bool IsDangerous(Vector3 point, float lookAhead)
        {
            if (arena == null || State == Phase.Resting || Mathf.Abs(point.z - lane) > ArenaPlan.BeamLength * 0.5f + 0.45f) return false;
            const float step = 0.1f;
            for (float t = 0f; t <= lookAhead; t += step)
            {
                float active = State == Phase.Warning ? t - TimeLeft : ActiveSeconds - TimeLeft + t;
                if (active < 0f) continue;
                if (active > ActiveSeconds) return false;
                Vector3 at = PositionAt(AngleAt(active / ActiveSeconds), lane);
                if (Mathf.Abs(at.x - point.x) < 0.9f && at.y - ArenaPlan.BeamHeight * 0.5f < point.y + 1.45f) return true;
            }
            return false;
        }
    }
}
