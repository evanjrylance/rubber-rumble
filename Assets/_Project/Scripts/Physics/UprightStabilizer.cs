using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// The invisible hand: keeps the body upright, holds the hips at standing height and moves the fighter.
    /// Works in accelerations scaled by real mass and inertia, so tuning stays stable at 60 Hz whatever the body weighs.
    /// </summary>
    [DisallowMultipleComponent]
    public class UprightStabilizer : MonoBehaviour
    {
        [Header("Balance")]
        [Tooltip("How fast the body snaps upright (rad/s). Higher = stiffer, lower = wobblier.")]
        [SerializeField, Range(4f, 25f)] float uprightFrequency = 18f;
        [Tooltip("1 = no overshoot. Lower = goofy sway.")]
        [SerializeField, Range(0.2f, 1.5f)] float uprightDamping = 0.85f;
        [Tooltip("How fast the body turns to its facing direction (rad/s).")]
        [SerializeField, Range(4f, 25f)] float yawFrequency = 14f;
        [Tooltip("Largest balancing torque on the whole body (N·m). Hits stronger than this tip the fighter.")]
        [SerializeField] float maxUprightTorque = 700f;
        [Tooltip("Hardest turn (rad/s²).")]
        [SerializeField] float maxYawAcceleration = 120f;
        [Tooltip("How much balancing and moving force arms and legs feel directly. Low = limbs trail behind.")]
        [SerializeField, Range(0f, 1f)] float limbShare = 0.5f;

        [Header("Hover")]
        [Tooltip("How fast the hips return to standing height (rad/s).")]
        [SerializeField, Range(3f, 25f)] float hoverFrequency = 11f;
        [SerializeField, Range(0.2f, 1.5f)] float hoverDamping = 0.9f;
        [Tooltip("Strongest lift (m/s²). Must stay above gravity (9.81).")]
        [SerializeField] float maxHoverAcceleration = 45f;
        [Tooltip("Hips may be this far above standing height and still count as grounded (m).")]
        [SerializeField] float groundTolerance = 0.12f;

        [Header("Movement")]
        [SerializeField] float walkSpeed = 2.6f;
        [SerializeField] float runSpeed = 5f;
        [Tooltip("How eagerly speed errors are corrected (1/s). Higher = snappier.")]
        [SerializeField] float moveGain = 15f;
        [Tooltip("Hardest push while moving (m/s²).")]
        [SerializeField] float maxAcceleration = 22f;
        [Tooltip("Hardest braking when the stick is released (m/s²).")]
        [SerializeField] float maxDeceleration = 26f;
        [Tooltip("Steering strength in the air (m/s²).")]
        [SerializeField] float airAcceleration = 4f;
        [Tooltip("Take-off speed (m/s). 4.5 jumps about one metre.")]
        [SerializeField] float jumpSpeed = 4.5f;
        [Tooltip("Steepest walkable slope (degrees).")]
        [SerializeField, Range(10f, 60f)] float maxSlope = 48f;
        [Tooltip("Highest step the fighter walks up without jumping (m).")]
        [SerializeField] float maxStepHeight = 0.32f;

        [Tooltip("Which layers count as floor.")]
        [SerializeField] LayerMask groundMask = ~0;

        const float ProbeLift = 0.35f;      // casts start above the hips so they also work when lying on the floor
        const float StepProbeRadius = 0.06f;
        const float JumpLockSeconds = 0.2f; // ignore the floor right after take-off

        static readonly RaycastHit[] Hits = new RaycastHit[24];

        ActiveRagdollController controller;
        RagdollRig rig;
        JointDriveSync drives;
        KnockdownRecovery recovery;
        readonly float[] share = new float[Bones.Count];
        float jumpLock;
        float stepRise;
        UprightStabilizer support; // the fighter this one stands on

        public bool IsGrounded { get; private set; }
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        /// <summary>Hips height above the floor, measured as if the helper ball rested on it.</summary>
        public float HipsHeight { get; private set; }

        /// <summary>Root of the fighter or prop in this fighter's hands. Set by GrabController.</summary>
        internal Transform HeldRoot { get; set; }

        public void Init(ActiveRagdollController c)
        {
            controller = c;
            rig = c.Rig;
            drives = c.Drives;
            recovery = c.Recovery;
            jumpLock = stepRise = 0f;
            support = null;
        }

        // ------------------------------------------------------------------ ground

        /// <summary>Runs before the state machine each step.</summary>
        public void ProbeGround(float dt)
        {
            jumpLock = Mathf.Max(0f, jumpLock - dt);
            stepRise = 0f;

            // The cast ball matches the helper ball, so its resting height is right on slopes and edges too.
            float radius = rig.BallRadius * 0.9f;
            Vector3 hips = rig.Body(BoneId.Hips).position;
            float reach = ProbeLift + rig.StandingHipsHeight + 1f;

            if (!CastDown(hips, radius, reach, out RaycastHit hit))
            {
                IsGrounded = false;
                support = null;
                GroundNormal = Vector3.up;
                HipsHeight = float.PositiveInfinity;
                return;
            }

            HipsHeight = hit.distance + radius - ProbeLift;
            IsGrounded = jumpLock <= 0f && HipsHeight <= rig.StandingHipsHeight + groundTolerance;
            GroundNormal = IsGrounded ? hit.normal : Vector3.up;
            support = IsGrounded && hit.rigidbody != null ? hit.rigidbody.GetComponentInParent<UprightStabilizer>() : null;
            if (IsGrounded) ProbeStep(hips);
        }

        /// <summary>Looks one stride ahead for a step up, so the body starts to rise before it hits the edge.</summary>
        void ProbeStep(Vector3 hips)
        {
            Vector3 move = controller.Command.Move;
            move.y = 0f;
            if (move.sqrMagnitude < 0.01f) return;

            float speed = controller.Command.Sprint ? runSpeed : walkSpeed;
            Vector3 offset = move.normalized * (rig.BallRadius + speed * 0.1f);
            if (!CastDown(hips + offset, StepProbeRadius, ProbeLift + rig.StandingHipsHeight, out RaycastHit hit)) return;
            if (hit.normal.y < 0.7f) return;

            float aheadHeight = hit.distance + StepProbeRadius - ProbeLift;
            Vector3 n = GroundNormal;
            float slopeRise = n.y > 0.3f ? -(n.x * offset.x + n.z * offset.z) / n.y : 0f;
            float rise = HipsHeight - aheadHeight - Mathf.Max(0f, slopeRise);
            if (rise > 0.03f && rise <= maxStepHeight) stepRise = rise;
        }

        bool CastDown(Vector3 from, float radius, float distance, out RaycastHit best)
        {
            best = default;
            int count = Physics.SphereCastNonAlloc(from + Vector3.up * ProbeLift, radius, Vector3.down, Hits, distance,
                groundMask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                // Distance 0 means the cast started inside the collider: no usable surface.
                if (Hits[i].distance <= 0f || Hits[i].distance >= nearest || rig.Owns(Hits[i].rigidbody) || IsNoFloor(Hits[i].rigidbody)) continue;
                nearest = Hits[i].distance;
                best = Hits[i];
            }
            return nearest < float.MaxValue;
        }

        /// <summary>
        /// Limbs and heads of other fighters, and whatever this fighter holds, are no floor. Otherwise a grabbing arm
        /// below the hips lifts the victim, and a carried crate lifts its carrier.
        /// </summary>
        bool IsNoFloor(Rigidbody body)
        {
            if (body == null) return false;
            if (body.mass < 4f && body.gameObject.layer == rig.Body(BoneId.Hips).gameObject.layer) return true;
            // Nor is anything that is itself carried upwards: the two would lift each other into the sky.
            if (body.TryGetComponent(out GrabbableItem item)) return item.Holder != null || body.linearVelocity.y > 0.5f;
            if (IsNoSupport(body)) return true;
            return HeldRoot != null && body.transform.IsChildOf(HeldRoot);
        }

        /// <summary>True for the body of a fighter who is in the air, or who stands on this one, directly or through others.</summary>
        bool IsNoSupport(Rigidbody body)
        {
            UprightStabilizer other = body.GetComponentInParent<UprightStabilizer>();
            if (other == null) return false;
            if (!other.IsGrounded) return true;
            for (int i = 0; i < 4 && other != null && other != this; i++) other = other.support;
            return other == this;
        }

        // ------------------------------------------------------------------ forces

        public void Tick(float dt)
        {
            RagdollState state = controller.State;
            if (state == RagdollState.KO) return;

            bool rising = state == RagdollState.GettingUp;
            float weight = controller.CurrentMuscleWeight;
            float assist = rising ? recovery.Assist : 1f;

            Vector3 linear = Movement(rising ? Vector3.zero : controller.Command.Move, drives.Move * weight, state);
            linear.y += Hover(rising, assist, dt);

            // Getting up keeps a minimum strength, or the first third of the ramp would do nothing.
            float upright = drives.Upright * assist * (rising ? Mathf.Max(0.4f, weight) : weight);
            Vector3 angular = Balance(upright, rising);

            ApplyToBody(linear, angular, maxUprightTorque * assist);
        }

        /// <summary>Acceleration that brings the body to the wanted speed along the ground.</summary>
        Vector3 Movement(Vector3 move, float strength, RagdollState state)
        {
            move.y = 0f;
            move = Vector3.ClampMagnitude(move, 1f);
            Vector3 wanted = move * (controller.Command.Sprint ? runSpeed : walkSpeed);
            Vector3 velocity = rig.CenterOfMassVelocity;

            if (!IsGrounded)
            {
                // No steering input keeps the momentum.
                if (move.sqrMagnitude < 0.01f) return Vector3.zero;
                Vector3 airError = new Vector3(wanted.x - velocity.x, 0f, wanted.z - velocity.z);
                return Vector3.ClampMagnitude(airError * moveGain, airAcceleration * strength);
            }

            Vector3 normal = GroundNormal;
            Vector3 hold = Vector3.zero;
            if (normal.y >= Mathf.Cos(maxSlope * Mathf.Deg2Rad))
            {
                // The helper ball has no friction, so cancel the downhill pull ourselves.
                float speed = wanted.magnitude;
                wanted = Vector3.ProjectOnPlane(wanted, normal).normalized * speed;
                hold = -Vector3.ProjectOnPlane(Physics.gravity, normal) * Mathf.Clamp01(strength);
            }
            else
            {
                // Too steep: slide off instead of climbing, unless it is just the edge of a step.
                Vector3 outward = new Vector3(normal.x, 0f, normal.z).normalized;
                float into = Vector3.Dot(wanted, outward);
                if (stepRise <= 0f && into < 0f) wanted -= outward * into;
                normal = Vector3.up;
            }

            Vector3 error = wanted - Vector3.ProjectOnPlane(velocity, normal);
            float limit = move.sqrMagnitude > 0.01f ? maxAcceleration : maxDeceleration;
            return Vector3.ClampMagnitude(error * (moveGain * strength), limit * strength) + hold;
        }

        /// <summary>Vertical acceleration of the hips spring. The helper ball carries the weight in normal standing.</summary>
        float Hover(bool rising, float assist, float dt)
        {
            bool nearFloor = IsGrounded || (rising && HipsHeight < rig.StandingHipsHeight + 0.4f);
            if (!nearFloor || jumpLock > 0f) return 0f;

            float strength = drives.Hover * assist;
            if (strength <= 0f) return 0f;

            float target = rising ? recovery.TargetHipsHeight : rig.StandingHipsHeight + stepRise;
            float omega = hoverFrequency * Mathf.Sqrt(strength);

            // On a slope the hips rise or fall with the ground; only damp what is left over.
            Vector3 v = rig.Body(BoneId.Hips).linearVelocity;
            Vector3 n = GroundNormal;
            float groundRise = n.y > 0.5f ? -(n.x * v.x + n.z * v.z) / n.y : 0f;
            float damping = Mathf.Min(2f * hoverDamping * omega, 0.7f / dt);
            float accel = omega * omega * (target - HipsHeight) - damping * (v.y - groundRise);

            bool ballCarries = rig.UseHelperBall && !rising && stepRise <= 0f;
            if (!ballCarries) accel -= Physics.gravity.y * Mathf.Min(1f, strength);

            return Mathf.Clamp(accel, rising ? 0f : -12f, maxHoverAcceleration * Mathf.Max(1f, assist));
        }

        /// <summary>Angular acceleration toward upright (plus lean) and toward Facing.</summary>
        Vector3 Balance(float strength, bool rising)
        {
            if (strength <= 0f) return Vector3.zero;

            Rigidbody hips = rig.Body(BoneId.Hips);
            Rigidbody chest = rig.Body(BoneId.Chest);
            Vector3 facing = controller.Facing;
            Vector3 right = Vector3.Cross(Vector3.up, facing);

            Vector3 targetUp = rising
                ? recovery.TargetUp
                : Quaternion.AngleAxis(drives.Lean, right) * Vector3.up;
            Vector3 bodyUp = (hips.rotation * Vector3.up + chest.rotation * Vector3.up).normalized;
            Vector3 spin = AverageCoreSpin();

            // Tilt. The axis vanishes when upside down, so fall back to pitching.
            Vector3 axis = Vector3.Cross(bodyUp, targetUp);
            float sin = axis.magnitude;
            float dot = Vector3.Dot(bodyUp, targetUp);
            float angle = Mathf.Atan2(sin, dot);
            axis = sin > 0.001f ? axis / sin : (dot < 0f ? hips.rotation * Vector3.right : Vector3.zero);

            float omega = uprightFrequency * Mathf.Sqrt(strength);
            Vector3 yawSpin = Vector3.up * spin.y;
            Vector3 tilt = axis * (omega * omega * angle) - (spin - yawSpin) * (2f * uprightDamping * omega);

            // Yaw, only meaningful once the body is roughly vertical.
            float vertical = Mathf.Clamp01(bodyUp.y);
            Vector3 forward = hips.rotation * Vector3.forward + chest.rotation * Vector3.forward;
            forward.y = 0f;
            float yawError = forward.sqrMagnitude > 0.04f ? Vector3.SignedAngle(forward, facing, Vector3.up) * Mathf.Deg2Rad : 0f;
            float yawOmega = yawFrequency * Mathf.Sqrt(Mathf.Min(strength, 1.5f));
            float yaw = yawOmega * yawOmega * yawError * vertical - 2f * yawOmega * spin.y;
            yaw = Mathf.Clamp(yaw, -maxYawAcceleration, maxYawAcceleration);

            return tilt + Vector3.up * yaw;
        }

        Vector3 AverageCoreSpin()
        {
            Vector3 sum = Vector3.zero;
            float mass = 0f;
            for (int i = 0; i <= (int)BoneId.Chest; i++)
            {
                Rigidbody body = rig.Body((BoneId)i);
                sum += body.angularVelocity * body.mass;
                mass += body.mass;
            }
            return sum / mass;
        }

        /// <summary>
        /// Moves and rotates the fighter as one solid object: each part gets exactly the force and torque it needs,
        /// so joints feel no extra strain. (Putting all torque on the light hips would make them jitter.)
        /// </summary>
        void ApplyToBody(Vector3 linear, Vector3 angular, float torqueLimit)
        {
            Rigidbody[] bodies = rig.Bodies;
            Vector3 center = Vector3.zero;
            float sharedMass = 0f;
            for (int i = 0; i < bodies.Length; i++)
            {
                share[i] = i <= (int)BoneId.Head ? 1f : limbShare;
                float m = bodies[i].mass * share[i];
                center += bodies[i].worldCenterOfMass * m;
                sharedMass += m;
            }
            center /= sharedMass;

            // Limit the total torque: inertia of the shared body around the rotation axis.
            float size = angular.magnitude;
            if (size > 0.001f)
            {
                Vector3 axis = angular / size;
                float inertia = 0f;
                for (int i = 0; i < bodies.Length; i++)
                {
                    float arm = Vector3.Cross(axis, bodies[i].worldCenterOfMass - center).sqrMagnitude;
                    inertia += share[i] * (bodies[i].mass * arm + Vector3.Dot(axis, WorldInertia(bodies[i], axis)));
                }
                float limit = torqueLimit / Mathf.Max(inertia, 0.01f);
                if (size > limit) angular *= limit / size;
            }

            linear *= rig.TotalMass / sharedMass;
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody body = bodies[i];
                Vector3 swing = Vector3.Cross(angular, body.worldCenterOfMass - center);
                body.AddForce((linear + swing) * (body.mass * share[i]), ForceMode.Force);
                body.AddTorque(WorldInertia(body, angular) * share[i], ForceMode.Force);
            }
        }

        static Vector3 WorldInertia(Rigidbody body, Vector3 v)
        {
            Quaternion q = body.rotation * body.inertiaTensorRotation;
            return q * Vector3.Scale(body.inertiaTensor, Quaternion.Inverse(q) * v);
        }

        // ------------------------------------------------------------------ jump

        /// <summary>Launches the whole body. The controller decides when jumping is allowed.</summary>
        public void Jump()
        {
            jumpLock = JumpLockSeconds;
            IsGrounded = false;
            float boost = jumpSpeed - Mathf.Max(0f, rig.CenterOfMassVelocity.y);
            Rigidbody[] bodies = rig.Bodies;
            for (int i = 0; i < bodies.Length; i++) bodies[i].AddForce(Vector3.up * boost, ForceMode.VelocityChange);
        }
    }
}
