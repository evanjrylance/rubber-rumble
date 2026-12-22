using System;
using UnityEngine;

namespace Brawler
{
    public enum ColliderShape { Capsule, Box, Sphere }

    /// <summary>Everything needed to build one bone. All rest rotations are identity.</summary>
    [Serializable]
    public struct BoneSpec
    {
        /// <summary>Offset from the parent bone. For Hips: offset from the fighter root on the floor.</summary>
        public Vector3 LocalPosition;
        public float Mass;
        public ColliderShape Shape;
        /// <summary>Collider centre in bone space.</summary>
        public Vector3 Center;
        /// <summary>Box: full size. Capsule: x = radius, y = total height including caps. Sphere: x = radius.</summary>
        public Vector3 Size;
        /// <summary>0 = X, 1 = Y, 2 = Z (same as CapsuleCollider.direction).</summary>
        public int CapsuleAxis;
        /// <summary>Degrees of natural rotation from rest. +X swings a hanging limb backward. Y and Z are symmetric.</summary>
        public Vector3 LimitMin;
        public Vector3 LimitMax;
    }

    /// <summary>
    /// Single source of truth for the fighter's size, mass and joint limits.
    /// 1.40 m tall, 50 kg. The helper ball rests on the floor and the feet hang 2 cm above it.
    /// </summary>
    public static class FighterRigDefinition
    {
        public const float StandingHipsHeight = 0.50f;
        public const float HelperBallRadius = 0.24f;
        public const float FootClearance = 0.02f;
        public const float TotalHeight = 1.40f;
        /// <summary>Hip joint to sole with a straight leg. The walk cycle uses it to stop feet skating.</summary>
        public const float LegLength = 0.44f;

        /// <summary>Hips-local, places the bottom of the ball exactly at y = 0.</summary>
        public static readonly Vector3 HelperBallCenter = new Vector3(0f, HelperBallRadius - StandingHipsHeight, 0f);

        // Indexed by BoneId.
        static readonly BoneSpec[] Specs = BuildSpecs();

        public static BoneSpec Get(BoneId bone) => Specs[(int)bone];

        public static float TotalMass
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < Specs.Length; i++) sum += Specs[i].Mass;
                return sum;
            }
        }

        /// <summary>Rest position of a bone relative to the fighter root on the floor.</summary>
        public static Vector3 RestPosition(BoneId bone)
        {
            Vector3 p = Vector3.zero;
            for (int i = (int)bone; i >= 0; i = Bones.ParentIndex((BoneId)i)) p += Specs[i].LocalPosition;
            return p;
        }

        static BoneSpec[] BuildSpecs()
        {
            var s = new BoneSpec[Bones.Count];

            // Torso: sideways capsules, so the body rolls instead of landing on corners.
            s[(int)BoneId.Hips] = Capsule(V(0f, StandingHipsHeight, 0f), 15f, V(0f, 0.02f, 0f), 0.13f, 0.40f, 0, V(0f, 0f, 0f), V(0f, 0f, 0f));
            s[(int)BoneId.Spine] = Capsule(V(0f, 0.10f, 0f), 8f, V(0f, 0.06f, 0f), 0.13f, 0.38f, 0, V(-25f, -30f, -25f), V(40f, 30f, 25f));
            s[(int)BoneId.Chest] = Capsule(V(0f, 0.14f, 0f), 8f, V(0f, 0.10f, 0f), 0.16f, 0.50f, 0, V(-20f, -25f, -20f), V(35f, 25f, 20f));
            s[(int)BoneId.Head] = new BoneSpec
            {
                LocalPosition = V(0f, 0.28f, 0f), Mass = 3.5f, Shape = ColliderShape.Sphere,
                Center = V(0f, 0.19f, 0f), Size = V(0.19f, 0f, 0f), CapsuleAxis = 1,
                LimitMin = V(-35f, -40f, -30f), LimitMax = V(40f, 40f, 30f)
            };

            for (int side = -1; side <= 1; side += 2)
            {
                bool left = side < 0;

                // Arms start outside the chest (1.5 cm gap). The forearm capsule includes the mitten hand.
                s[(int)(left ? BoneId.UpperArm_L : BoneId.UpperArm_R)] =
                    Capsule(V(0.33f * side, 0.20f, 0f), 1.8f, V(0f, -0.10f, 0f), 0.065f, 0.30f, 1, V(-145f, -70f, -110f), V(60f, 70f, 110f));
                s[(int)(left ? BoneId.LowerArm_L : BoneId.LowerArm_R)] =
                    Capsule(V(0.02f * side, -0.21f, 0f), 1.2f, V(0f, -0.13f, 0f), 0.07f, 0.34f, 1, V(-140f, -10f, -5f), V(0f, 10f, 5f));

                // Legs: short and stubby. The shin capsule sits slightly forward so its round end is the foot.
                s[(int)(left ? BoneId.Thigh_L : BoneId.Thigh_R)] =
                    Capsule(V(0.12f * side, -0.04f, 0f), 3f, V(0f, -0.10f, 0f), 0.085f, 0.30f, 1, V(-100f, -30f, -35f), V(35f, 30f, 35f));
                s[(int)(left ? BoneId.Shin_L : BoneId.Shin_R)] =
                    Capsule(V(0f, -0.21f, 0f), 1.75f, V(0f, -0.10f, 0.02f), 0.09f, 0.26f, 1, V(0f, -5f, -5f), V(130f, 5f, 5f));
            }
            return s;
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        static BoneSpec Capsule(Vector3 position, float mass, Vector3 center, float radius, float height, int axis, Vector3 min, Vector3 max) =>
            new BoneSpec
            {
                LocalPosition = position, Mass = mass, Shape = ColliderShape.Capsule,
                Center = center, Size = V(radius, height, 0f), CapsuleAxis = axis,
                LimitMin = min, LimitMax = max
            };
    }
}
