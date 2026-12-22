using UnityEngine;

namespace Brawler
{
    public enum StrikeKind { Jab, Cross, Overhand, FrontKick, Roundhouse, ClinchKnee, Headbutt, Dropkick }

    public enum StrikeLimb { Hand, Foot, Knee, Head, BothFeet }

    /// <summary>
    /// Every number of one strike. CreateDefault holds the tuned values; the .asset files are generated from it.
    /// Offsets are in fighter space: X = outward on the striking side, Y = up, Z = forward, measured from the
    /// shoulder (hands), hip joint (legs) or neck (head).
    /// </summary>
    [CreateAssetMenu(menuName = "Brawler/Strike", fileName = "Strike")]
    public class StrikeDataSO : ScriptableObject
    {
        public StrikeKind Kind;

        [Header("Limb")]
        public StrikeLimb Limb;
        [Tooltip("Preferred side. A hand that is busy grabbing is swapped for the other one.")]
        public bool LeftSide;

        [Header("Timing (seconds)")]
        [Min(0f)] public float WindUp = 0.07f;
        [Tooltip("The only time the strike can hit.")]
        [Min(0.02f)] public float Active = 0.09f;
        [Min(0f)] public float Recovery = 0.12f;
        [Tooltip("Pressing punch again within this time after the active phase continues the combo.")]
        [Min(0f)] public float ComboWindow;

        [Header("Damage")]
        [Tooltip("Damage at the reference speed on a normal body part.")]
        [Min(0f)] public float BaseDamage = 5f;
        [Min(0f)] public float MinDamage = 2f;
        [Min(0f)] public float MaxDamage = 10f;
        [Tooltip("Closing speed (m/s) that gives exactly the base damage.")]
        [Min(0.5f)] public float ReferenceSpeed = 8f;
        [Tooltip("1 = damage grows evenly with speed. Higher = running starts matter more.")]
        [Range(0.2f, 3f)] public float SpeedPower = 1f;
        [Tooltip("Bonus for hard body parts such as knees and boots.")]
        [Min(0f)] public float LimbMultiplier = 1f;

        [Header("Impact")]
        [Tooltip("Knockback (N·s) at the reference speed. 60 staggers, 350 knocks down.")]
        [Min(0f)] public float Knockback = 30f;
        [Tooltip("Upward share of the knockback.")]
        [Range(0f, 1f)] public float Lift;
        [Tooltip("The target's muscles go soft for this long (s).")]
        [Min(0f)] public float SoftenSeconds = 0.15f;
        [Tooltip("Radius of the hit test around the end of the limb (m).")]
        [Min(0.02f)] public float HitRadius = 0.1f;
        [Tooltip("Slower contacts than this do not count (m/s).")]
        [Min(0f)] public float MinHitSpeed = 1.5f;
        [Tooltip("Keeps swinging after the first hit, so it can hit several fighters.")]
        public bool SwingsThrough;

        [Header("Stamina")]
        [Min(0f)] public float StaminaCost = 2f;
        [Tooltip("Refuse the strike when too tired. Light strikes always come out.")]
        public bool NeedsStamina;

        [Header("Limb drive")]
        [Tooltip("Speed the limb is pushed to (m/s).")]
        [Min(0f)] public float DriveSpeed = 9f;
        [Tooltip("Strongest push on the limb (N). The torso feels the opposite force.")]
        [Min(0f)] public float DriveForce = 350f;
        [Tooltip("Muscle strength of the striking limb.")]
        [Min(0f)] public float MuscleBoost = 2f;

        [Header("Aim and movement")]
        public BoneId AimAt = BoneId.Head;
        [Tooltip("Distance from hips to the target's centre covered without stepping in (m).")]
        [Min(0f)] public float Reach = 0.6f;
        [Tooltip("Fastest step toward the target (m/s).")]
        [Min(0f)] public float LungeSpeed = 2.5f;
        [Tooltip("Targets this far away still attract the aim (m).")]
        [Min(0f)] public float AimRange = 1.6f;
        [Tooltip("Half width of the aim assist cone (degrees).")]
        [Range(0f, 90f)] public float AimCone = 50f;
        [Tooltip("Largest automatic turn toward the target (degrees).")]
        [Range(0f, 90f)] public float AimTurn = 35f;
        [Tooltip("Walking speed while striking.")]
        [Range(0f, 1f)] public float MoveScale = 0.6f;

        [Header("Pose")]
        [Tooltip("Where the limb goes before the strike.")]
        public Vector3 WindUpOffset;
        [Tooltip("Where the limb goes when there is no target.")]
        public Vector3 StrikeOffset = new Vector3(0f, 0.1f, 0.44f);
        [Tooltip("The path starts this far beside the aim point and bends into it. Zero = straight line.")]
        public Vector3 Arc;
        [Tooltip("Torso bend (degrees). Positive = forward.")]
        public float TorsoLean;
        [Tooltip("Torso twist (degrees) that brings the striking side forward.")]
        public float TorsoTwist;

        [Header("Dropkick only")]
        [Tooltip("Forward launch speed (m/s).")]
        [Min(0f)] public float LaunchSpeed;
        [Tooltip("How far the body leans back in the air (degrees).")]
        [Range(0f, 90f)] public float LaunchTilt;

        public float Duration => WindUp + Active + Recovery;

        /// <summary>The tuned numbers.</summary>
        public static StrikeDataSO CreateDefault(StrikeKind kind)
        {
            var s = CreateInstance<StrikeDataSO>();
            s.name = kind + "Strike";
            s.Kind = kind;
            switch (kind)
            {
                case StrikeKind.Jab:
                    s.LeftSide = true;
                    s.Time(0.07f, 0.09f, 0.12f);
                    s.ComboWindow = 0.4f;
                    s.Harm(5.6f, 4f, 9f, 7.5f, 0.7f, 1f);
                    s.Impact(30f, 0.05f, 0.15f, 0.10f);
                    s.Cost(2f, false);
                    s.Drive(5.5f, 280f, 1.5f);
                    s.Aim(BoneId.Head, 0.48f, 3.4f, 0.6f);
                    s.Pose(V(-0.05f, 0.18f, 0.10f), V(-0.12f, 0.12f, 0.42f), V(0f, 0.12f, 0f), 6f, 22f);
                    break;
                case StrikeKind.Cross:
                    s.Time(0.09f, 0.10f, 0.16f);
                    s.ComboWindow = 0.3f;
                    s.Harm(7f, 6f, 12f, 6.5f, 0.7f, 1f);
                    s.Impact(45f, 0.05f, 0.2f, 0.10f);
                    s.Cost(3f, false);
                    s.Drive(6.5f, 320f, 1.5f);
                    s.Aim(BoneId.Head, 0.54f, 3.4f, 0.6f);
                    s.Pose(V(0f, 0.18f, 0.02f), V(-0.15f, 0.12f, 0.42f), V(0f, 0.12f, 0f), 9f, 32f);
                    break;
                case StrikeKind.Overhand:
                    s.Time(0.20f, 0.14f, 0.28f);
                    s.Harm(12.5f, 14f, 46f, 8.6f, 3f, 1f);
                    s.Impact(190f, 0.22f, 0.4f, 0.12f);
                    s.Cost(12f, true);
                    s.Drive(7.5f, 420f, 1.8f);
                    s.Aim(BoneId.Head, 0.55f, 3f, 1f);
                    s.Pose(V(0.08f, 0.34f, -0.14f), V(-0.16f, 0.13f, 0.38f), V(0.04f, 0.34f, -0.05f), 16f, 34f);
                    break;
                case StrikeKind.FrontKick:
                    s.Time(0.14f, 0.13f, 0.24f);
                    s.Harm(9f, 11f, 18f, 8.5f, 0.7f, 1.15f);
                    s.Impact(130f, 0.1f, 0.25f, 0.12f);
                    s.Cost(10f, true);
                    s.Drive(10f, 700f, 2.5f);
                    s.Aim(BoneId.Spine, 0.46f, 3.6f, 0.4f);
                    s.Pose(V(0f, 0.02f, 0.22f), V(-0.06f, 0.16f, 0.35f), Vector3.zero, -16f, 0f);
                    break;
                case StrikeKind.Roundhouse:
                    s.Time(0.18f, 0.16f, 0.30f);
                    s.Harm(11f, 10f, 28f, 10f, 1f, 1.2f);
                    s.Impact(170f, 0.15f, 0.35f, 0.13f);
                    s.SwingsThrough = true;
                    s.Cost(16f, true);
                    s.Drive(12f, 850f, 2.8f);
                    s.Aim(BoneId.Spine, 0.52f, 3f, 0.5f);
                    s.Pose(V(0.22f, -0.10f, -0.10f), V(-0.1f, 0.15f, 0.34f), V(0.32f, 0f, -0.05f), -14f, 25f);
                    break;
                case StrikeKind.ClinchKnee:
                    s.Time(0.10f, 0.12f, 0.18f);
                    s.Harm(11f, 11f, 20f, 5f, 0.7f, 1.1f);
                    s.Impact(75f, 0.35f, 0.25f, 0.13f);
                    s.Cost(9f, true);
                    s.Drive(8f, 750f, 2.5f);
                    s.Aim(BoneId.Spine, 0.34f, 3.6f, 0.3f);
                    s.Pose(V(0.02f, -0.20f, -0.10f), V(-0.06f, 0.02f, 0.24f), Vector3.zero, -8f, 0f);
                    break;
                case StrikeKind.Headbutt:
                    s.Time(0.16f, 0.12f, 0.24f);
                    s.Harm(11f, 12f, 25f, 7f, 1f, 1.15f);
                    s.Impact(110f, 0f, 0.3f, 0.21f);
                    s.Cost(12f, true);
                    s.Drive(8f, 650f, 1.8f);
                    s.Aim(BoneId.Head, 0.45f, 3.2f, 0.4f);
                    s.Pose(V(0f, 0.17f, -0.10f), V(0f, 0.12f, 0.30f), Vector3.zero, 32f, 0f);
                    break;
                case StrikeKind.Dropkick:
                    s.Limb = StrikeLimb.BothFeet;
                    s.Time(0.12f, 0.45f, 0.5f);
                    s.Harm(22f, 25f, 50f, 7f, 1.3f, 1.3f);
                    s.Impact(390f, 0.25f, 0.4f, 0.14f);
                    s.SwingsThrough = true;
                    s.Cost(20f, true);
                    s.Drive(9f, 600f, 3f);
                    s.Aim(BoneId.Chest, 0.5f, 0f, 0f);
                    s.AimRange = 3f;
                    s.Pose(V(0f, -0.08f, 0.20f), V(0f, 0.05f, 0.38f), Vector3.zero, -5f, 0f);
                    s.LaunchSpeed = 5.5f;
                    s.LaunchTilt = 65f;
                    break;
            }
            if (kind == StrikeKind.FrontKick || kind == StrikeKind.Roundhouse) s.Limb = StrikeLimb.Foot;
            else if (kind == StrikeKind.ClinchKnee) s.Limb = StrikeLimb.Knee;
            else if (kind == StrikeKind.Headbutt) s.Limb = StrikeLimb.Head;
            return s;
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        void Time(float windUp, float active, float recovery)
        {
            WindUp = windUp;
            Active = active;
            Recovery = recovery;
        }

        void Harm(float damage, float min, float max, float referenceSpeed, float speedPower, float limb)
        {
            BaseDamage = damage;
            MinDamage = min;
            MaxDamage = max;
            ReferenceSpeed = referenceSpeed;
            SpeedPower = speedPower;
            LimbMultiplier = limb;
        }

        void Impact(float knockback, float lift, float soften, float radius)
        {
            Knockback = knockback;
            Lift = lift;
            SoftenSeconds = soften;
            HitRadius = radius;
        }

        void Cost(float stamina, bool required)
        {
            StaminaCost = stamina;
            NeedsStamina = required;
        }

        void Drive(float speed, float force, float boost)
        {
            DriveSpeed = speed;
            DriveForce = force;
            MuscleBoost = boost;
        }

        void Aim(BoneId bone, float reach, float lunge, float move)
        {
            AimAt = bone;
            Reach = reach;
            LungeSpeed = lunge;
            MoveScale = move;
        }

        void Pose(Vector3 windUp, Vector3 strike, Vector3 arc, float lean, float twist)
        {
            WindUpOffset = windUp;
            StrikeOffset = strike;
            Arc = arc;
            TorsoLean = lean;
            TorsoTwist = twist;
        }
    }
}
