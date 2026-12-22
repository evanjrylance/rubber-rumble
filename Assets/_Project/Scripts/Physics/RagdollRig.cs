using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// The body parts of one fighter: 12 rigidbodies, 11 joints, the ghost skeleton and the helper ball.
    /// Holds references only; behaviour lives in ActiveRagdollController and its helpers.
    /// </summary>
    [DisallowMultipleComponent]
    public class RagdollRig : MonoBehaviour
    {
        // All arrays are indexed by BoneId.
        [SerializeField] Rigidbody[] bodies;
        [SerializeField] ConfigurableJoint[] joints;
        [SerializeField] Collider[] boneColliders;
        [SerializeField] Transform[] ghosts;
        [SerializeField] Transform ghostRoot;
        [SerializeField] SphereCollider helperBall;
        [SerializeField] Quaternion[] restRotations;
        [SerializeField] Vector3[] inertias;
        [SerializeField] Vector3[] massCenters;
        [SerializeField] float standingHipsHeight = 0.5f;
        [SerializeField] float ballRadius = 0.24f;

        [Header("Body limits")]
        [Tooltip("Invisible ball under the hips that carries the weight. When off, only the hover force holds the fighter up.")]
        [SerializeField] bool useHelperBall = true;
        [Tooltip("Higher = stiffer, more stable joints, but more CPU.")]
        [SerializeField, Range(6, 30)] int solverIterations = 12;
        [SerializeField, Range(1, 15)] int solverVelocityIterations = 4;
        [Tooltip("Fastest any part may spin (rad/s).")]
        [SerializeField] float maxAngularSpeed = 20f;
        [Tooltip("Fastest any part may fly (m/s).")]
        [SerializeField] float maxLinearSpeed = 20f;
        [Tooltip("Same for hips, spine, chest and head (m/s). Keeps launches readable.")]
        [SerializeField] float maxTorsoSpeed = 14f;
        [Tooltip("How fast overlapping colliders are pushed apart (m/s). Low = no popping.")]
        [SerializeField] float maxDepenetrationSpeed = 3f;
        [Tooltip("Grip of the body on the floor. The helper ball has no grip.")]
        [SerializeField, Range(0f, 1f)] float bodyFriction = 0.4f;

        static PhysicsMaterial ballMaterial;
        PhysicsMaterial bodyMaterial;

        public Rigidbody[] Bodies => bodies;
        public SphereCollider HelperBall => helperBall;
        public Transform GhostRoot => ghostRoot;
        public bool UseHelperBall { get => useHelperBall; set => useHelperBall = value; }
        /// <summary>Hips height above the floor when standing.</summary>
        public float StandingHipsHeight => standingHipsHeight;
        /// <summary>Full-size helper ball radius (the collider itself shrinks during get-up).</summary>
        public float BallRadius => ballRadius;
        public float TotalMass { get; private set; }

        public Rigidbody Body(BoneId bone) => bodies[(int)bone];
        public ConfigurableJoint Joint(BoneId bone) => joints[(int)bone];
        public Transform Bone(BoneId bone) => bodies[(int)bone].transform;
        public Transform Ghost(BoneId bone) => ghosts[(int)bone];
        public Collider BoneCollider(BoneId bone) => boneColliders[(int)bone];
        public Quaternion RestLocalRotation(BoneId bone) => restRotations[(int)bone];

        public Vector3 CenterOfMass
        {
            get
            {
                Vector3 sum = Vector3.zero;
                float mass = 0f;
                for (int i = 0; i < bodies.Length; i++)
                {
                    sum += bodies[i].worldCenterOfMass * bodies[i].mass;
                    mass += bodies[i].mass;
                }
                return sum / mass;
            }
        }

        public Vector3 CenterOfMassVelocity
        {
            get
            {
                Vector3 sum = Vector3.zero;
                float mass = 0f;
                for (int i = 0; i < bodies.Length; i++)
                {
                    sum += bodies[i].linearVelocity * bodies[i].mass;
                    mass += bodies[i].mass;
                }
                return sum / mass;
            }
        }

        /// <summary>Called once by RagdollRigFactory.</summary>
        internal void Assign(Rigidbody[] bodies, ConfigurableJoint[] joints, Collider[] colliders, Transform[] ghosts,
            Transform ghostRoot, SphereCollider ball, Vector3[] inertias, Vector3[] massCenters, float hipsHeight, bool useBall)
        {
            this.bodies = bodies;
            this.joints = joints;
            boneColliders = colliders;
            this.ghosts = ghosts;
            this.ghostRoot = ghostRoot;
            helperBall = ball;
            this.inertias = inertias;
            this.massCenters = massCenters;
            standingHipsHeight = hipsHeight;
            ballRadius = ball.radius;
            useHelperBall = useBall;

            restRotations = new Quaternion[bodies.Length];
            for (int i = 0; i < bodies.Length; i++) restRotations[i] = bodies[i].transform.localRotation;
        }

        /// <summary>How far a bone is pulled out of its socket right now (m). 0 for the hips.</summary>
        public float JointGap(BoneId bone)
        {
            ConfigurableJoint joint = Joint(bone);
            if (joint == null) return 0f;
            Rigidbody body = Body(bone), parent = joint.connectedBody;
            return Vector3.Distance(body.position + body.rotation * joint.anchor, parent.position + parent.rotation * joint.connectedAnchor);
        }

        /// <summary>Applies everything Unity does not save with a prefab: solver settings, inertia, materials, self-collision.</summary>
        internal void ApplyRuntimeSettings()
        {
            if (ballMaterial == null) ballMaterial = CreateMaterial("HelperBall", 0f, PhysicsMaterialCombine.Minimum);
            if (bodyMaterial == null) bodyMaterial = CreateMaterial("FighterBody", bodyFriction, PhysicsMaterialCombine.Average);

            TotalMass = 0f;
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody body = bodies[i];
                TotalMass += body.mass;
                body.solverIterations = solverIterations;
                body.solverVelocityIterations = solverVelocityIterations;
                body.maxAngularVelocity = maxAngularSpeed;
                body.maxLinearVelocity = i <= (int)BoneId.Head ? maxTorsoSpeed : maxLinearSpeed;
                body.maxDepenetrationVelocity = i > (int)BoneId.Head ? maxDepenetrationSpeed * 2f : maxDepenetrationSpeed;
                // A flung mitten moves further in one step than it is thick, so plain detection would let it sink into the floor.
                if (i > (int)BoneId.Head) body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

                // Explicit values: otherwise switching the helper ball would change the hips' balance point.
                body.centerOfMass = massCenters[i];
                body.inertiaTensor = inertias[i];
                body.inertiaTensorRotation = Quaternion.identity;
                boneColliders[i].sharedMaterial = bodyMaterial;
            }
            helperBall.sharedMaterial = ballMaterial;
            IgnoreSelfCollisions();
            SetHelperBall(useHelperBall ? 1f : 0f);
        }

        /// <summary>Not saved by Unity, so it runs on every Initialize.</summary>
        public void IgnoreSelfCollisions()
        {
            for (int a = 0; a < boneColliders.Length; a++)
            {
                for (int b = a + 1; b < boneColliders.Length; b++)
                    Physics.IgnoreCollision(boneColliders[a], boneColliders[b], true);
            }
            IgnoreBallCollisions();
        }

        /// <summary>0 = off, 1 = full size. In between is used while getting up.</summary>
        public void SetHelperBall(float size)
        {
            bool on = useHelperBall && size > 0f;
            if (on) helperBall.radius = ballRadius * Mathf.Clamp(size, 0.1f, 1f);
            if (helperBall.enabled == on) return;
            helperBall.enabled = on;
            if (on) IgnoreBallCollisions(); // Unity forgets ignored pairs when a collider is disabled.
        }

        public bool Owns(Rigidbody body)
        {
            if (body == null) return false;
            for (int i = 0; i < bodies.Length; i++)
                if (bodies[i] == body) return true;
            return false;
        }

        void IgnoreBallCollisions()
        {
            if (!helperBall.enabled) return;
            for (int i = 0; i < boneColliders.Length; i++) Physics.IgnoreCollision(helperBall, boneColliders[i], true);
        }

        static PhysicsMaterial CreateMaterial(string name, float friction, PhysicsMaterialCombine combine) =>
            new PhysicsMaterial(name)
            {
                staticFriction = friction, dynamicFriction = friction, bounciness = 0f,
                frictionCombine = combine, bounceCombine = PhysicsMaterialCombine.Minimum
            };
    }
}
