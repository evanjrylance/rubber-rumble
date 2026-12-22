using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Brain of one fighter: owns the state machine and runs every helper in a fixed order once per physics step.
    /// This is the only script of the rig with a FixedUpdate.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RagdollRig))]
    public class ActiveRagdollController : MonoBehaviour
    {
        [SerializeField] RagdollRig rig;
        [SerializeField] MuscleProfileLibrarySO library;

        [Header("Knockdown")]
        [Tooltip("Get up automatically after a knockdown.")]
        [SerializeField] bool autoGetUp = true;
        [Tooltip("Seconds on the floor before getting up.")]
        [SerializeField] float knockdownSeconds = 1.5f;
        [Tooltip("Leaning further than this (degrees) for Fall Seconds counts as falling over.")]
        [SerializeField] float fallAngle = 75f;
        [SerializeField] float fallSeconds = 0.4f;

        [Header("Shoves")]
        [Tooltip("Impulse (N·s) that makes the fighter stagger. 50 N·s changes the speed of a 50 kg fighter by 1 m/s.")]
        [SerializeField] float staggerImpulse = 60f;
        [Tooltip("Impulse (N·s) that knocks the fighter out at once.")]
        [SerializeField] float knockdownImpulse = 350f;
        [SerializeField] float staggerSeconds = 0.6f;
        [Tooltip("Part of a shove that lands on the hit bone. The rest moves the whole body.")]
        [SerializeField, Range(0f, 1f)] float shoveFocus = 0.4f;
        [Tooltip("How much a stagger tips the body over in the direction of the shove. 0 = slides upright, higher = bigger stumble.")]
        [SerializeField, Range(0f, 1.5f)] float shoveTip = 0.8f;

        [Header("Steering")]
        [Tooltip("How fast the fighter turns to where it walks (degrees/s).")]
        [SerializeField] float turnSpeed = 600f;
        [Tooltip("A jump pressed this long before landing still counts (s).")]
        [SerializeField] float jumpBuffer = 0.12f;

        [Header("Safety")]
        [Tooltip("Largest impulse (N·s) one body part may gain in one step.")]
        [SerializeField] float maxStepImpulse = 120f;
        [Tooltip("Largest speed gain of one body part in one step (m/s).")]
        [SerializeField] float maxStepSpeedGain = 12f;
        [SerializeField] float maxRiseSpeed = 7f;

        const float AirborneDelay = 0.1f; // small bumps do not count as jumping
        const float WorldLimit = 5000f;   // further from the origin than this is treated as an explosion

        bool initialized;
        MuscleProfileKind? profileOverride;
        float airTime, fallTime, staggerLeft, jumpQueued;

        // Last pose without errors, restored if the physics ever produces an invalid number.
        readonly Vector3[] goodPositions = new Vector3[Bones.Count];
        readonly Quaternion[] goodRotations = new Quaternion[Bones.Count];
        readonly Vector3[] lastVelocities = new Vector3[Bones.Count];

        public RagdollRig Rig { get => rig; set => rig = value; }
        public MuscleProfileLibrarySO Library { get => library; set => library = value; }
        public MuscleProfileSO ActiveProfile { get; private set; }
        public RagdollState State { get; private set; } = RagdollState.Standing;
        public FighterCommand Command { get; private set; }
        public bool IsGrounded => Stabilizer != null && Stabilizer.IsGrounded;
        public Vector3 GroundNormal => Stabilizer != null ? Stabilizer.GroundNormal : Vector3.up;
        /// <summary>Horizontal unit vector the body turns toward.</summary>
        public Vector3 Facing { get; private set; } = Vector3.forward;
        public bool AutoGetUp { get => autoGetUp; set => autoGetUp = value; }
        public float KnockdownSeconds { get => knockdownSeconds; set => knockdownSeconds = value; }

        public JointDriveSync Drives { get; private set; }
        public UprightStabilizer Stabilizer { get; private set; }
        public KnockdownRecovery Recovery { get; private set; }
        public GhostPoseDriver GhostPose { get; private set; }

        /// <summary>Chest tilt from vertical, degrees.</summary>
        public float UprightAngle { get; private set; }
        /// <summary>Fastest spin of any bone relative to its parent in the last step, rad/s.</summary>
        public float PeakJointSpeed { get; private set; }
        /// <summary>Seconds spent upright (under 35 degrees) and grounded without a break.</summary>
        public float StableTime { get; private set; }
        /// <summary>0 = limp, 1 = full strength.</summary>
        public float CurrentMuscleWeight { get; internal set; } = 1f;

        public event Action<RagdollState, RagdollState> StateChanged; // (old, new)
        public event Action<Vector3, BoneId> Shoved;
        public event Action KnockedDown;
        public event Action Recovered;

        // Extension points for combat (Part 2) and later systems. Same order every physics step, argument = dt.
        /// <summary>After ground check and telemetry, before the state machine.</summary>
        public event Action<float> StepStarted;
        /// <summary>After the base ghost pose, before the muscles read it: layer extra poses and muscle boosts here.</summary>
        public event Action<float> GhostPosed;

        void Awake()
        {
            if (rig != null) Initialize();
        }

        void FixedUpdate() => Tick(Time.fixedDeltaTime);

        /// <summary>Safe to call more than once.</summary>
        public void Initialize()
        {
            if (initialized) return;
            if (rig == null) rig = GetComponent<RagdollRig>();
            if (rig == null || rig.Bodies == null || rig.Bodies.Length != Bones.Count)
            {
                Debug.LogError("RagdollRig is missing or incomplete. Build the fighter with Brawler/Ragdoll Rig Builder.", this);
                return;
            }
            if (library == null) library = MuscleProfileLibrarySO.CreateDefault();

            Drives = Helper<JointDriveSync>();
            Stabilizer = Helper<UprightStabilizer>();
            Recovery = Helper<KnockdownRecovery>();
            GhostPose = Helper<GhostPoseDriver>();

            SetFacing(rig.Bone(BoneId.Hips).rotation * Vector3.forward);
            ActiveProfile = library.Get(MuscleProfileKind.Standing);
            CurrentMuscleWeight = 1f;

            rig.ApplyRuntimeSettings();
            Drives.Init(this);
            Recovery.Init(this);
            Stabilizer.Init(this);
            GhostPose.Init(this);

            for (int i = 0; i < Bones.Count; i++)
            {
                goodPositions[i] = rig.Bodies[i].position;
                goodRotations[i] = rig.Bodies[i].rotation;
                lastVelocities[i] = rig.Bodies[i].linearVelocity;
            }
            initialized = true;
        }

        T Helper<T>() where T : Component
        {
            T found = GetComponent<T>();
            return found != null ? found : gameObject.AddComponent<T>();
        }

        // ------------------------------------------------------------------ one physics step

        public void Tick(float dt)
        {
            if (!initialized || dt <= 0f) return;
            RestoreIfBroken(); // first, so nothing below reads an invalid number

            RepairJoints();
            jumpQueued -= dt;
            Stabilizer.ProbeGround(dt);
            UpdateTelemetry(dt);
            StepStarted?.Invoke(dt);
            UpdateState(dt);
            Recovery.Tick(dt);

            ActiveProfile = library.Get(ProfileKind());
            AlignGhost();
            GhostPose.Tick(dt);
            GhostPosed?.Invoke(dt);
            Drives.Tick(dt);
            Stabilizer.Tick(dt);
            ClampSpeedGain();
        }

        void UpdateState(float dt)
        {
            if (State == RagdollState.KO || State == RagdollState.GettingUp) return; // KnockdownRecovery decides

            airTime = IsGrounded ? 0f : airTime + dt;
            fallTime = UprightAngle > fallAngle ? fallTime + dt : 0f;
            if (fallTime >= fallSeconds)
            {
                TriggerKnockdown();
                return;
            }

            if (State == RagdollState.Staggered)
            {
                staggerLeft -= dt;
                if (staggerLeft > 0f) return;
            }

            Vector3 move = Command.Move;
            move.y = 0f;
            bool wantsMove = move.sqrMagnitude > 0.01f;
            if (wantsMove) TurnToward(move, dt);

            if (jumpQueued > 0f && IsGrounded)
            {
                jumpQueued = 0f;
                airTime = AirborneDelay;
                Stabilizer.Jump();
            }

            if (airTime >= AirborneDelay) SetState(RagdollState.Airborne);
            else if (wantsMove) SetState(RagdollState.Moving);
            else if (State != RagdollState.Moving || HorizontalSpeed() < 0.5f) SetState(RagdollState.Standing);
        }

        MuscleProfileKind ProfileKind()
        {
            switch (State)
            {
                case RagdollState.Staggered: return MuscleProfileKind.Staggered;
                case RagdollState.KO: return MuscleProfileKind.KnockdownKO;
                case RagdollState.GettingUp: return MuscleProfileKind.GettingUp;
            }
            if (profileOverride.HasValue) return profileOverride.Value;
            return State == RagdollState.Moving ? MuscleProfileKind.Moving : MuscleProfileKind.Standing;
        }

        void SetState(RagdollState next)
        {
            if (next == State) return;
            RagdollState old = State;
            State = next;
            StateChanged?.Invoke(old, next);
        }

        // ------------------------------------------------------------------ public actions

        /// <summary>The command stays active until the next call. Jump is remembered briefly, so no press gets lost.</summary>
        public void SetCommand(FighterCommand command)
        {
            Command = command;
            if (command.Jump) jumpQueued = jumpBuffer;
        }

        /// <summary>Pushes the fighter. The impulse size (N·s) decides between nothing, a stagger and a knockdown.</summary>
        public void ApplyShove(Vector3 impulse, BoneId bone = BoneId.Chest)
        {
            if (!initialized || !IsFinite(impulse)) return;

            Rigidbody[] bodies = rig.Bodies;
            // A light forearm cannot swallow a heavy hit: whatever would speed it up too much goes to the whole body.
            const float maxFocusSpeed = 6f; // m/s
            float focus = Mathf.Min(shoveFocus, maxFocusSpeed * rig.Body(bone).mass / Mathf.Max(impulse.magnitude, 0.001f));
            Vector3 spread = impulse * ((1f - focus) / rig.TotalMass);
            for (int i = 0; i < bodies.Length; i++) bodies[i].AddForce(spread * bodies[i].mass, ForceMode.Impulse);
            rig.Body(bone).AddForce(impulse * focus, ForceMode.Impulse);

            float size = impulse.magnitude;
            if (State != RagdollState.KO)
            {
                if (size >= knockdownImpulse) TriggerKnockdown();
                else if (size >= staggerImpulse && State != RagdollState.GettingUp)
                {
                    staggerLeft = staggerSeconds * Mathf.Clamp(size / 130f, 0.75f, 1.8f); // harder hits stumble longer
                    TipOver(impulse);
                    SetState(RagdollState.Staggered);
                }
            }
            Shoved?.Invoke(impulse, bone);
        }

        /// <summary>Starts the whole body rotating around its centre as one piece, so the joints feel no extra strain.</summary>
        void TipOver(Vector3 impulse)
        {
            impulse.y = 0f;
            Vector3 spin = Vector3.Cross(Vector3.up, impulse) * (shoveTip / (rig.TotalMass * rig.StandingHipsHeight));
            spin = Vector3.ClampMagnitude(spin, 7f);
            Vector3 center = rig.CenterOfMass;
            foreach (Rigidbody body in rig.Bodies)
            {
                body.AddForce(Vector3.Cross(spin, body.worldCenterOfMass - center), ForceMode.VelocityChange);
                body.AddTorque(spin, ForceMode.VelocityChange);
            }
        }

        public void TriggerKnockdown()
        {
            if (!initialized || State == RagdollState.KO) return;
            fallTime = airTime = staggerLeft = jumpQueued = 0f;
            Recovery.BeginKnockdown();
            SetState(RagdollState.KO);
            KnockedDown?.Invoke();
        }

        /// <summary>Starts the get-up right now. Returns false when the fighter is not lying down.</summary>
        public bool TriggerGetUp()
        {
            if (!initialized || State != RagdollState.KO) return false;
            Recovery.BeginGetUp();
            SetState(RagdollState.GettingUp);
            return true;
        }

        /// <summary>Forces a profile while on the feet (debug cycle, attack wind-up). Null returns to normal.</summary>
        public void OverrideProfile(MuscleProfileKind? kind) => profileOverride = kind;

        internal void FinishRecovery()
        {
            jumpQueued = 0f;
            SetState(RagdollState.Standing);
            Recovered?.Invoke();
        }

        internal void SetFacing(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f) Facing = direction.normalized;
        }

        // ------------------------------------------------------------------ helpers

        void TurnToward(Vector3 direction, float dt)
        {
            float current = Mathf.Atan2(Facing.x, Facing.z) * Mathf.Rad2Deg;
            float wanted = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float yaw = Mathf.MoveTowardsAngle(current, wanted, turnSpeed * dt) * Mathf.Deg2Rad;
            Facing = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
        }

        float HorizontalSpeed()
        {
            Vector3 v = rig.CenterOfMassVelocity;
            v.y = 0f;
            return v.magnitude;
        }

        /// <summary>The ghost stands under the real hips. Only its bone angles matter; the position is for debugging.</summary>
        void AlignGhost()
        {
            Vector3 feet = rig.Body(BoneId.Hips).position + Vector3.down * rig.StandingHipsHeight;
            rig.GhostRoot.SetPositionAndRotation(feet, Quaternion.LookRotation(Facing, Vector3.up));
        }

        void UpdateTelemetry(float dt)
        {
            Rigidbody[] bodies = rig.Bodies;
            UprightAngle = Vector3.Angle(bodies[(int)BoneId.Chest].rotation * Vector3.up, Vector3.up);

            float peak = 0f;
            for (int i = 1; i < bodies.Length; i++)
            {
                Rigidbody parent = bodies[Bones.ParentIndex((BoneId)i)];
                peak = Mathf.Max(peak, (bodies[i].angularVelocity - parent.angularVelocity).magnitude);
            }
            PeakJointSpeed = peak;
            StableTime = IsGrounded && UprightAngle < 35f ? StableTime + dt : 0f;
        }

        /// <summary>If any part has an invalid position or speed, the whole body returns to its last good pose at rest.</summary>
        void RestoreIfBroken()
        {
            Rigidbody[] bodies = rig.Bodies;
            bool broken = false;
            for (int i = 0; i < bodies.Length && !broken; i++)
            {
                Vector3 p = bodies[i].position;
                Quaternion q = bodies[i].rotation;
                broken = !IsFinite(p) || p.sqrMagnitude > WorldLimit * WorldLimit
                    || !IsFinite(q.x + q.y + q.z + q.w)
                    || !IsFinite(bodies[i].linearVelocity) || !IsFinite(bodies[i].angularVelocity);
            }

            for (int i = 0; i < bodies.Length; i++)
            {
                if (broken)
                {
                    bodies[i].position = goodPositions[i];
                    bodies[i].rotation = goodRotations[i];
                    bodies[i].linearVelocity = Vector3.zero;
                    bodies[i].angularVelocity = Vector3.zero;
                    lastVelocities[i] = Vector3.zero;
                }
                else
                {
                    goodPositions[i] = bodies[i].position;
                    goodRotations[i] = bodies[i].rotation;
                }
            }
            if (broken) Debug.LogWarning("Fighter physics broke and was reset to its last good pose.", this);
        }

        /// <summary>
        /// A limb wedged between two bodies can be pulled out of its socket faster than the solver closes the gap.
        /// Slides the limb back, a part per step, and removes the speed that opened the gap.
        /// </summary>
        void RepairJoints()
        {
            const float allowed = 0.015f;
            for (int i = 1; i < Bones.Count; i++)
            {
                ConfigurableJoint joint = rig.Joint((BoneId)i);
                Rigidbody body = rig.Bodies[i], parent = joint.connectedBody;
                Vector3 socket = parent.position + parent.rotation * joint.connectedAnchor;
                Vector3 gap = socket - (body.position + body.rotation * joint.anchor);
                float size = gap.magnitude;
                if (size <= allowed) continue;

                Vector3 direction = gap / size;
                Vector3 shift = direction * ((size - allowed) * 0.85f);
                float opening = Vector3.Dot(parent.GetPointVelocity(socket) - body.GetPointVelocity(socket), direction);
                Vector3 pull = direction * Mathf.Max(0f, opening);
                // Everything further out on the same limb moves along.
                for (int child = i; child < Bones.Count; child++)
                {
                    if (child != i && !IsBelow(child, i)) continue;
                    rig.Bodies[child].position += shift;
                    rig.Bodies[child].linearVelocity += pull;
                }
            }
        }

        static bool IsBelow(int bone, int ancestor)
        {
            for (int i = Bones.ParentIndex((BoneId)bone); i >= 0; i = Bones.ParentIndex((BoneId)i))
                if (i == ancestor) return true;
            return false;
        }

        /// <summary>Stops a part from shooting off. Only speeding up is limited: braking on impact must stay instant.</summary>
        void ClampSpeedGain()
        {
            Rigidbody[] bodies = rig.Bodies;
            for (int i = 0; i < bodies.Length; i++)
            {
                Vector3 v = bodies[i].linearVelocity;
                Vector3 gain = v - lastVelocities[i];
                float limit = Mathf.Min(maxStepImpulse / bodies[i].mass, maxStepSpeedGain);
                if (gain.sqrMagnitude > limit * limit && v.sqrMagnitude > lastVelocities[i].sqrMagnitude)
                {
                    v = lastVelocities[i] + gain.normalized * limit;
                    bodies[i].linearVelocity = v;
                }
                if (v.y > maxRiseSpeed)
                {
                    v.y = maxRiseSpeed; // big hits send people sideways, not over the scenery
                    bodies[i].linearVelocity = v;
                }
                lastVelocities[i] = v;
            }
        }

        static bool IsFinite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        static bool IsFinite(Vector3 v) => IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z);
    }
}
