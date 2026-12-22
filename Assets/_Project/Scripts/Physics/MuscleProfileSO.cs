using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// How strong every muscle is while the fighter is in one mood (standing, staggered, knocked out...).
    /// CreateDefault holds the tuned numbers; the .asset files are generated from it and can then be edited freely.
    /// </summary>
    [CreateAssetMenu(menuName = "Brawler/Muscle Profile", fileName = "MuscleProfile")]
    public class MuscleProfileSO : ScriptableObject
    {
        [Serializable]
        public struct BoneMuscle
        {
            public BoneId Bone;
            [Tooltip("How hard the joint pulls toward the pose (N·m per radian). Higher = stiffer.")]
            [Min(0f)] public float PositionSpring;
            [Tooltip("How quickly wobble dies out (N·m per radian/second). Higher = less wobble, more sluggish.")]
            [Min(0f)] public float PositionDamper;
            [Tooltip("The most torque this muscle may use (N·m). Lower = easier to overpower.")]
            [Min(0f)] public float MaximumForce;
        }

        [Tooltip("Which situation this profile is for. Do not change it on the six generated assets.")]
        public MuscleProfileKind Kind;

        [Header("Joints")]
        [Tooltip("One entry per bone. Hips has no joint, so its entry stays at zero.")]
        public BoneMuscle[] Muscles = new BoneMuscle[0];

        [Header("Balance and movement")]
        [Tooltip("Strength of the invisible hand that keeps the body upright. 1 = normal, 0 = off.")]
        [Range(0f, 2f)] public float UprightTorqueMultiplier = 1f;
        [Tooltip("How far the body tips forward while moving, in degrees.")]
        [Range(-15f, 25f)] public float ForwardLeanDegrees;
        [Tooltip("Strength of the support that holds the hips at standing height. 0 = collapses.")]
        [Range(0f, 2f)] public float HoverMultiplier = 1f;
        [Tooltip("How much of the walking force is available. 0 = cannot steer.")]
        [Range(0f, 2f)] public float MoveForceMultiplier = 1f;

        [Header("Blending")]
        [Tooltip("Seconds to blend into this profile. Getting Up is kept between 0.5 and 1.")]
        [Range(0f, 1f)] public float RampSeconds = 0.15f;

        public BoneMuscle Get(BoneId bone)
        {
            int index = (int)bone;
            if (Muscles == null) return default;
            if (index < Muscles.Length && Muscles[index].Bone == bone) return Muscles[index];

            // Only reached when someone reordered the list in the Inspector.
            for (int i = 0; i < Muscles.Length; i++)
                if (Muscles[i].Bone == bone) return Muscles[i];
            return default;
        }

        void OnValidate()
        {
            if (Kind == MuscleProfileKind.GettingUp) RampSeconds = Mathf.Clamp(RampSeconds, 0.5f, 1f);
        }

        // ------------------------------------------------------------------ tuned defaults

        /// <summary>Strength of each body region relative to the Standing numbers.</summary>
        struct Strength
        {
            public float Core, Head, Arms, Legs;
            public Strength(float core, float head, float arms, float legs) { Core = core; Head = head; Arms = arms; Legs = legs; }
        }

        public static MuscleProfileSO CreateDefault(MuscleProfileKind kind)
        {
            var p = CreateInstance<MuscleProfileSO>();
            p.name = kind + "Profile";
            p.Kind = kind;

            switch (kind)
            {
                case MuscleProfileKind.Standing:
                    p.Muscles = Build(new Strength(1f, 1f, 1f, 1f));
                    p.SetBody(upright: 1f, lean: 0f, hover: 1f, move: 1f, ramp: 0.15f);
                    break;
                case MuscleProfileKind.Moving:
                    p.Muscles = Build(new Strength(1.2f, 1f, 1.1f, 2f));
                    p.SetBody(upright: 1f, lean: 8f, hover: 1f, move: 1f, ramp: 0.12f);
                    break;
                case MuscleProfileKind.AttackReady:
                    p.Muscles = Build(new Strength(1.35f, 1.3f, 2.2f, 1.5f));
                    p.SetBody(upright: 1.1f, lean: 3f, hover: 1f, move: 0.85f, ramp: 0.08f);
                    break;
                case MuscleProfileKind.Staggered:
                    p.Muscles = Build(new Strength(0.3f, 0.4f, 0.5f, 0.35f));
                    p.SetBody(upright: 0.12f, lean: 0f, hover: 0.8f, move: 0.4f, ramp: 0.05f);
                    break;
                case MuscleProfileKind.KnockdownKO:
                    p.Muscles = BuildLimp();
                    p.SetBody(upright: 0f, lean: 0f, hover: 0f, move: 0f, ramp: 0.05f);
                    break;
                case MuscleProfileKind.GettingUp:
                    p.Muscles = Build(new Strength(1.7f, 1.4f, 1.8f, 2f));
                    p.SetBody(upright: 1.25f, lean: 0f, hover: 1.2f, move: 0.2f, ramp: 0.65f);
                    break;
            }
            return p;
        }

        void SetBody(float upright, float lean, float hover, float move, float ramp)
        {
            UprightTorqueMultiplier = upright;
            ForwardLeanDegrees = lean;
            HoverMultiplier = hover;
            MoveForceMultiplier = move;
            RampSeconds = ramp;
        }

        /// <summary>
        /// Standing strength per bone. Sized from the pitch inertia I that each joint carries (FighterRigDefinition):
        /// spring = I * (2 pi f)^2 and damper = 2 * zeta * sqrt(spring * I).
        /// PhysX delivers roughly a quarter of a slerp drive's spring, so on screen the muscles are softer than f suggests.
        /// </summary>
        static BoneMuscle Standing(BoneId bone)
        {
            switch (bone)
            {
                //                                               I kg·m²   f Hz  zeta
                case BoneId.Spine: return M(bone, 1800f, 76f, 600f); // 2.27  4.5  0.6
                case BoneId.Chest: return M(bone, 1100f, 40f, 400f); // 1.14  4.9  0.55
                case BoneId.Head: return M(bone, 160f, 4.3f, 60f);   // 0.18  4.8  0.4 (bobble head)
                case BoneId.UpperArm_L:
                case BoneId.UpperArm_R: return M(bone, 160f, 4.8f, 70f); // 0.18  4.7  0.45
                case BoneId.LowerArm_L:
                case BoneId.LowerArm_R: return M(bone, 32f, 1f, 20f);    // 0.032 5.0  0.5
                case BoneId.Thigh_L:
                case BoneId.Thigh_R: return M(bone, 330f, 10.5f, 180f);  // 0.235 6.0  0.6
                case BoneId.Shin_L:
                case BoneId.Shin_R: return M(bone, 45f, 1.4f, 40f);      // 0.029 6.3  0.6
                default: return M(bone, 0f, 0f, 0f);                     // Hips: no joint
            }
        }

        static BoneMuscle[] Build(Strength strength)
        {
            var muscles = new BoneMuscle[Bones.Count];
            for (int i = 0; i < muscles.Length; i++)
            {
                BoneMuscle m = Standing((BoneId)i);
                float k = RegionStrength((BoneId)i, strength);
                m.PositionSpring *= k;
                m.PositionDamper *= Mathf.Sqrt(k); // keeps the damping ratio, so stronger never means jittery
                m.MaximumForce *= k;
                muscles[i] = m;
            }
            return muscles;
        }

        /// <summary>1 % spring plus a little drag: floppy, but limbs do not spin like propellers.</summary>
        static BoneMuscle[] BuildLimp()
        {
            var muscles = new BoneMuscle[Bones.Count];
            for (int i = 0; i < muscles.Length; i++)
            {
                BoneMuscle m = Standing((BoneId)i);
                m.PositionSpring *= 0.01f;
                m.PositionDamper *= 0.08f;
                m.MaximumForce *= 0.1f;
                muscles[i] = m;
            }
            return muscles;
        }

        static float RegionStrength(BoneId bone, Strength s)
        {
            if (bone <= BoneId.Chest) return s.Core;
            if (bone == BoneId.Head) return s.Head;
            return bone <= BoneId.LowerArm_R ? s.Arms : s.Legs;
        }

        static BoneMuscle M(BoneId bone, float spring, float damper, float maxForce) =>
            new BoneMuscle { Bone = bone, PositionSpring = spring, PositionDamper = damper, MaximumForce = maxForce };
    }
}
