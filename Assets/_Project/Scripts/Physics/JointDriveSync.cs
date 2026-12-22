using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Muscles: points every joint at the ghost pose with the strength of the active profile.
    /// Also blends the profile's balance numbers, so the stabiliser never sees a sudden jump.
    /// </summary>
    [DisallowMultipleComponent]
    public class JointDriveSync : MonoBehaviour
    {
        struct Muscle { public float Spring, Damper, Force; }

        [Tooltip("Scales every spring of every profile. Raise for stiffer poses, lower for floppier ones.")]
        [SerializeField, Range(0.1f, 3f)] float springScale = 1f;
        [Tooltip("Scales every damper of every profile. Raise if limbs wobble too long.")]
        [SerializeField, Range(0.1f, 3f)] float damperScale = 1f;

        // Blended body numbers of the active profile, before CurrentMuscleWeight.
        public float Upright { get; private set; }
        public float Lean { get; private set; }
        public float Hover { get; private set; }
        public float Move { get; private set; }

        ActiveRagdollController controller;
        MuscleProfileSO active;
        float blend = 1f;

        readonly Muscle[] current = new Muscle[Bones.Count];
        readonly Muscle[] from = new Muscle[Bones.Count];
        readonly Muscle[] sent = new Muscle[Bones.Count];
        readonly Quaternion[] sentTarget = new Quaternion[Bones.Count];
        readonly Quaternion[] jointSpace = new Quaternion[Bones.Count];
        float baseUpright, baseMove;
        float baseHover;
        float fromUpright, fromLean, fromHover, fromMove;

        // One-step requests from combat code. Consumed by the next Tick, so nothing needs switching off again.
        readonly float[] boost = new float[Bones.Count];
        float uprightScale = 1f, moveScale = 1f, hoverScale = 1f;

        /// <summary>Multiplies one muscle's strength for this step (0..1 weakens, above 1 strengthens). Call from GhostPosed.</summary>
        public void Boost(BoneId bone, float strength) => boost[(int)bone] *= Mathf.Max(0f, strength);

        /// <summary>Scales balance, steering and the hips spring for this step, for example while being carried.</summary>
        public void ScaleBody(float upright, float move, float hover = 1f)
        {
            hoverScale *= Mathf.Max(0f, hover);
            uprightScale *= Mathf.Max(0f, upright);
            moveScale *= Mathf.Max(0f, move);
        }

        public void Init(ActiveRagdollController c)
        {
            controller = c;
            active = null;
            for (int i = 0; i < Bones.Count; i++) boost[i] = 1f;
            uprightScale = moveScale = hoverScale = 1f;
            for (int i = 1; i < Bones.Count; i++)
            {
                ConfigurableJoint joint = c.Rig.Joint((BoneId)i);
                Vector3 forward = Vector3.Cross(joint.axis, joint.secondaryAxis).normalized;
                Vector3 up = Vector3.Cross(forward, joint.axis).normalized;
                jointSpace[i] = Quaternion.LookRotation(forward, up);
                sent[i].Spring = -1f; // forces the first write
            }
        }

        public void Tick(float dt)
        {
            BlendProfile(dt);

            float weight = controller.CurrentMuscleWeight;
            MuscleProfileSO limp = controller.Library.Get(MuscleProfileKind.KnockdownKO);

            for (int i = 1; i < Bones.Count; i++)
            {
                var id = (BoneId)i;
                ConfigurableJoint joint = controller.Rig.Joint(id);

                // Weight 0 leaves the tiny KO strength, which only stops limbs spinning like propellers.
                MuscleProfileSO.BoneMuscle floor = limp.Get(id);
                Muscle m;
                m.Spring = Mathf.Lerp(floor.PositionSpring, current[i].Spring, weight) * springScale;
                m.Damper = Mathf.Lerp(floor.PositionDamper, current[i].Damper, weight) * damperScale;
                m.Force = Mathf.Lerp(floor.MaximumForce, current[i].Force, weight);
                if (boost[i] != 1f)
                {
                    m.Spring *= boost[i];
                    m.Damper *= Mathf.Sqrt(boost[i]); // keeps the damping ratio
                    m.Force *= boost[i];
                    boost[i] = 1f;
                }

                if (m.Spring != sent[i].Spring || m.Damper != sent[i].Damper || m.Force != sent[i].Force)
                {
                    joint.slerpDrive = new JointDrive { positionSpring = m.Spring, positionDamper = m.Damper, maximumForce = m.Force };
                    if (sent[i].Spring < 0f) sentTarget[i] = new Quaternion(0f, 0f, 0f, 0f);
                    sent[i] = m;
                }

                Quaternion target = TargetRotation(id, controller.Rig.Ghost(id).localRotation);
                if (Mathf.Abs(Quaternion.Dot(target, sentTarget[i])) < 0.9999999f)
                {
                    joint.targetRotation = target;
                    sentTarget[i] = target;
                }
            }
        }

        /// <summary>Converts a local bone rotation to joint space. Unity's targetRotation is the inverse of the child's rotation.</summary>
        Quaternion TargetRotation(BoneId id, Quaternion targetLocal)
        {
            Quaternion space = jointSpace[(int)id];
            return Quaternion.Inverse(space) * Quaternion.Inverse(targetLocal) * controller.Rig.RestLocalRotation(id) * space;
        }

        void BlendProfile(float dt)
        {
            MuscleProfileSO profile = controller.ActiveProfile;
            if (profile != active)
            {
                // KO must be instant. Getting up is ramped by CurrentMuscleWeight instead, so it is not blended twice.
                bool instant = active == null || profile.Kind == MuscleProfileKind.KnockdownKO || profile.Kind == MuscleProfileKind.GettingUp;
                blend = instant || profile.RampSeconds <= 0f ? 1f : 0f;
                active = profile;
                current.CopyTo(from, 0);
                fromUpright = baseUpright;
                fromLean = Lean;
                fromHover = baseHover;
                fromMove = baseMove;
            }

            if (blend < 1f) blend = Mathf.Min(1f, blend + dt / Mathf.Max(profile.RampSeconds, 0.001f));

            // Read every step, so Inspector edits to a profile are felt immediately in play mode.
            for (int i = 1; i < Bones.Count; i++)
            {
                MuscleProfileSO.BoneMuscle to = profile.Get((BoneId)i);
                current[i].Spring = Mathf.Lerp(from[i].Spring, to.PositionSpring, blend);
                current[i].Damper = Mathf.Lerp(from[i].Damper, to.PositionDamper, blend);
                current[i].Force = Mathf.Lerp(from[i].Force, to.MaximumForce, blend);
            }
            baseUpright = Mathf.Lerp(fromUpright, profile.UprightTorqueMultiplier, blend);
            Lean = Mathf.Lerp(fromLean, profile.ForwardLeanDegrees, blend);
            baseHover = Mathf.Lerp(fromHover, profile.HoverMultiplier, blend);
            baseMove = Mathf.Lerp(fromMove, profile.MoveForceMultiplier, blend);
            Upright = baseUpright * uprightScale;
            Move = baseMove * moveScale;
            Hover = baseHover * hoverScale;
            uprightScale = moveScale = hoverScale = 1f;
        }
    }
}
