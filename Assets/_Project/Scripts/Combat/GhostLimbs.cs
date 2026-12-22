using UnityEngine;

namespace Brawler
{
    /// <summary>Two-bone reach for the ghost skeleton: strikes, grabs and the guard aim hands and feet with it.</summary>
    public static class GhostLimbs
    {
        const float HandReach = 0.23f; // elbow to the middle of the mitten
        const float FootReach = 0.17f; // knee to the middle of the foot

        public static BoneId UpperArm(bool left) => left ? BoneId.UpperArm_L : BoneId.UpperArm_R;
        public static BoneId Hand(bool left) => left ? BoneId.LowerArm_L : BoneId.LowerArm_R;
        public static BoneId Thigh(bool left) => left ? BoneId.Thigh_L : BoneId.Thigh_R;
        public static BoneId Foot(bool left) => left ? BoneId.Shin_L : BoneId.Shin_R;

        public static Vector3 HandPosition(RagdollRig rig, bool left) => End(rig.Body(Hand(left)), HandReach);
        public static Vector3 FootPosition(RagdollRig rig, bool left) => End(rig.Body(Foot(left)), FootReach);
        /// <summary>Straight arm length, shoulder to mitten.</summary>
        public static float ArmLength => FighterRigDefinition.Get(BoneId.LowerArm_L).LocalPosition.magnitude + HandReach;
        public static float LegLength => FighterRigDefinition.Get(BoneId.Shin_L).LocalPosition.magnitude + FootReach;

        static Vector3 End(Rigidbody body, float reach) => body.position + body.rotation * (Vector3.down * reach);

        /// <summary>Bends the ghost arm so the real hand would arrive at a world position. Weight blends from the current pose.</summary>
        public static void ReachHand(RagdollRig rig, bool left, Vector3 worldTarget, float weight) =>
            Reach(rig, UpperArm(left), Hand(left), HandReach, -1f, worldTarget, weight);

        public static void ReachFoot(RagdollRig rig, bool left, Vector3 worldTarget, float weight) =>
            Reach(rig, Thigh(left), Foot(left), FootReach, 1f, worldTarget, weight);

        /// <param name="bendSign">Elbows flex around -X, knees around +X.</param>
        static void Reach(RagdollRig rig, BoneId upper, BoneId lower, float lowerLength, float bendSign, Vector3 worldTarget, float weight)
        {
            // Solved relative to the real parent bone, because joint targets are relative to it as well.
            Rigidbody parent = rig.Body((BoneId)Bones.ParentIndex(upper));
            Vector3 root = parent.position + parent.rotation * FighterRigDefinition.Get(upper).LocalPosition;
            Vector3 target = Quaternion.Inverse(parent.rotation) * (worldTarget - root);

            float a = FighterRigDefinition.Get(lower).LocalPosition.magnitude, b = lowerLength;
            float distance = Mathf.Clamp(target.magnitude, Mathf.Abs(a - b) + 0.02f, (a + b) * 0.995f);
            if (target.sqrMagnitude < 0.0001f) return;

            float inner = Mathf.Acos(Mathf.Clamp((a * a + b * b - distance * distance) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;
            Quaternion bend = Quaternion.AngleAxis(bendSign * (180f - inner), Vector3.right);
            Vector3 end = Vector3.down * a + bend * (Vector3.down * b);
            Quaternion swing = Quaternion.FromToRotation(end, target);

            Transform upperGhost = rig.Ghost(upper), lowerGhost = rig.Ghost(lower);
            upperGhost.localRotation = Quaternion.Slerp(upperGhost.localRotation, swing, weight);
            lowerGhost.localRotation = Quaternion.Slerp(lowerGhost.localRotation, bend, weight);
        }
    }
}
