using UnityEngine;

namespace Brawler
{
    /// <summary>Builds a complete fighter from FighterRigDefinition. Used by tests, the sandbox and the editor window.</summary>
    public static class RagdollRigFactory
    {
        const string LayerName = "FighterSelf";
        /// <summary>Thin limbs get at least the inertia of a body this wide (metres), so they do not twitch.</summary>
        const float MinGyrationRadius = 0.09f;
        const float ProjectionDistance = 0.02f;
        const float ProjectionAngle = 5f;

        /// <summary>Position is the point on the floor between the feet.</summary>
        public static GameObject Build(Vector3 position, Quaternion rotation, MuscleProfileLibrarySO library, bool addVisuals) =>
            Build(position, rotation, library, addVisuals, null, true);

        /// <param name="restPositions">Bone positions relative to the fighter root, indexed by BoneId. Null = placeholder proportions.</param>
        public static GameObject Build(Vector3 position, Quaternion rotation, MuscleProfileLibrarySO library, bool addVisuals,
            Vector3[] restPositions, bool useHelperBall)
        {
            float hipsHeight = restPositions != null ? restPositions[0].y : FighterRigDefinition.StandingHipsHeight;
            float scale = hipsHeight / FighterRigDefinition.StandingHipsHeight;

            var root = new GameObject("Fighter");
            root.transform.SetPositionAndRotation(position, rotation);
            Transform physicsRoot = CreateChild("PhysicsRig", root.transform, Vector3.zero);
            Transform ghostRoot = CreateChild("GhostRig", root.transform, Vector3.zero);

            int count = Bones.Count;
            var bones = new Transform[count];
            var ghosts = new Transform[count];
            var bodies = new Rigidbody[count];
            var joints = new ConfigurableJoint[count];
            var colliders = new Collider[count];
            var inertias = new Vector3[count];
            var massCenters = new Vector3[count];
            int layer = LayerMask.NameToLayer(LayerName);

            for (int i = 0; i < count; i++)
            {
                var id = (BoneId)i;
                BoneSpec spec = FighterRigDefinition.Get(id);
                int parent = Bones.ParentIndex(id);
                Vector3 local = spec.LocalPosition;
                if (restPositions != null) local = restPositions[i] - (parent < 0 ? Vector3.zero : restPositions[parent]);

                bones[i] = CreateChild(Bones.Name(id), parent < 0 ? physicsRoot : bones[parent], local);
                ghosts[i] = CreateChild(Bones.Name(id), parent < 0 ? ghostRoot : ghosts[parent], local);
                if (layer >= 0) bones[i].gameObject.layer = layer;

                colliders[i] = AddCollider(bones[i].gameObject, spec, scale);
                massCenters[i] = spec.Center * scale;
                inertias[i] = Inertia(spec, scale);

                var body = bones[i].gameObject.AddComponent<Rigidbody>();
                body.mass = spec.Mass;
                body.useGravity = true;
                body.linearDamping = 0f;
                body.angularDamping = 0.05f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                bodies[i] = body;

                if (parent >= 0) joints[i] = AddJoint(bones[i].gameObject, bodies[parent], local, spec);
            }

            var ball = bones[0].gameObject.AddComponent<SphereCollider>();
            ball.radius = FighterRigDefinition.HelperBallRadius * scale;
            ball.center = FighterRigDefinition.HelperBallCenter * scale;

            var rig = root.AddComponent<RagdollRig>();
            rig.Assign(bodies, joints, colliders, ghosts, ghostRoot, ball, inertias, massCenters, hipsHeight, useHelperBall);

            root.AddComponent<JointDriveSync>();
            root.AddComponent<UprightStabilizer>();
            root.AddComponent<KnockdownRecovery>();
            root.AddComponent<GhostPoseDriver>();
            var controller = root.AddComponent<ActiveRagdollController>();
            controller.Rig = rig;
            controller.Library = library != null ? library : MuscleProfileLibrarySO.CreateDefault();
            controller.Initialize();

            if (addVisuals) FighterVisuals.Attach(rig, FighterPalette.Tangerine);
            return root;
        }

        static Transform CreateChild(string name, Transform parent, Vector3 localPosition)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPosition;
            return t;
        }

        static Collider AddCollider(GameObject go, in BoneSpec spec, float scale)
        {
            switch (spec.Shape)
            {
                case ColliderShape.Box:
                    var box = go.AddComponent<BoxCollider>();
                    box.center = spec.Center * scale;
                    box.size = spec.Size * scale;
                    return box;
                case ColliderShape.Sphere:
                    var sphere = go.AddComponent<SphereCollider>();
                    sphere.center = spec.Center * scale;
                    sphere.radius = spec.Size.x * scale;
                    return sphere;
                default:
                    var capsule = go.AddComponent<CapsuleCollider>();
                    capsule.center = spec.Center * scale;
                    capsule.radius = spec.Size.x * scale;
                    capsule.height = spec.Size.y * scale;
                    capsule.direction = spec.CapsuleAxis;
                    return capsule;
            }
        }

        static ConfigurableJoint AddJoint(GameObject go, Rigidbody parent, Vector3 connectedAnchor, in BoneSpec spec)
        {
            var joint = go.AddComponent<ConfigurableJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = parent;
            joint.axis = Vector3.right;
            joint.secondaryAxis = Vector3.up;
            joint.anchor = Vector3.zero;
            joint.connectedAnchor = connectedAnchor;

            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;

            // Unity measures joint X angles as the inverse of the child's rotation, so min and max swap and flip sign.
            joint.lowAngularXLimit = Limit(-spec.LimitMax.x);
            joint.highAngularXLimit = Limit(-spec.LimitMin.x);
            joint.angularYLimit = Limit(Mathf.Max(Mathf.Abs(spec.LimitMin.y), Mathf.Abs(spec.LimitMax.y)));
            joint.angularZLimit = Limit(Mathf.Max(Mathf.Abs(spec.LimitMin.z), Mathf.Abs(spec.LimitMax.z)));

            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = ProjectionDistance;
            joint.projectionAngle = ProjectionAngle;
            joint.enablePreprocessing = false;
            joint.enableCollision = false;
            return joint;
        }

        static SoftJointLimit Limit(float degrees) => new SoftJointLimit { limit = degrees, bounciness = 0f };

        /// <summary>Inertia around the shape's centre. A capsule is treated as a cylinder, which is close enough.</summary>
        static Vector3 Inertia(in BoneSpec spec, float scale)
        {
            Vector3 size = spec.Size * scale;
            float m = spec.Mass;
            Vector3 inertia;
            switch (spec.Shape)
            {
                case ColliderShape.Box:
                    inertia = new Vector3(size.y * size.y + size.z * size.z, size.x * size.x + size.z * size.z,
                        size.x * size.x + size.y * size.y) * (m / 12f);
                    break;
                case ColliderShape.Sphere:
                    inertia = Vector3.one * (0.4f * m * size.x * size.x);
                    break;
                default:
                    float along = 0.5f * m * size.x * size.x;
                    inertia = Vector3.one * (m * (3f * size.x * size.x + size.y * size.y) / 12f);
                    inertia[spec.CapsuleAxis] = along;
                    break;
            }
            return Vector3.Max(inertia, Vector3.one * (m * MinGyrationRadius * MinGyrationRadius));
        }
    }
}
