using UnityEngine;

namespace Brawler
{
    /// <summary>Lies limp after a knockdown, waits for the body to settle, then ramps the muscles back and stands up.</summary>
    [DisallowMultipleComponent]
    public class KnockdownRecovery : MonoBehaviour
    {
        [Header("Lying down")]
        [Tooltip("The body counts as settled below this average speed (m/s).")]
        [SerializeField] float settleSpeed = 0.5f;
        [Tooltip("Longest extra wait for the body to settle after Knockdown Seconds.")]
        [SerializeField] float maxSettleWait = 1.5f;

        [Header("Getting up")]
        [Tooltip("The hips start lifting after this part of the ramp.")]
        [SerializeField, Range(0f, 0.5f)] float liftDelay = 0.05f;
        [Tooltip("Tilt below which the fighter counts as standing again (degrees).")]
        [SerializeField] float standingAngle = 20f;
        [Tooltip("Seconds after the start of the get-up before help is added.")]
        [SerializeField] float assistAfter = 0.9f;
        [Tooltip("Strength multiplier reached at the deadline if the fighter is still struggling.")]
        [SerializeField] float maxAssist = 2.5f;
        [Tooltip("Must be back on its feet within this many seconds.")]
        [SerializeField] float deadline = 1.5f;
        [Tooltip("Something is in the way: drop again after this many seconds and retry.")]
        [SerializeField] float giveUpAfter = 3f;

        const float BallGrowth = 3f; // sizes per second, once standing

        ActiveRagdollController controller;
        RagdollRig rig;
        float timer;
        float ballSize = 1f;
        float startHeight;
        Vector3 startUp;

        /// <summary>1 normally, higher when the get-up needs help.</summary>
        public float Assist { get; private set; } = 1f;
        /// <summary>Direction the spine should point right now. Swings from lying to vertical.</summary>
        public Vector3 TargetUp { get; private set; } = Vector3.up;
        public float TargetHipsHeight { get; private set; }

        public void Init(ActiveRagdollController c)
        {
            controller = c;
            rig = c.Rig;
            timer = 0f;
            ballSize = 1f;
            Assist = 1f;
            TargetUp = Vector3.up;
            TargetHipsHeight = rig.StandingHipsHeight;
        }

        public void BeginKnockdown()
        {
            timer = 0f;
            Assist = 1f;
            controller.CurrentMuscleWeight = 0f;
            ballSize = 0f;
            rig.SetHelperBall(0f); // lets the body lie flat
        }

        public void BeginGetUp()
        {
            timer = 0f;
            Assist = 1f;

            Rigidbody chest = rig.Body(BoneId.Chest);
            Rigidbody hips = rig.Body(BoneId.Hips);
            Vector3 chestForward = chest.rotation * Vector3.forward;
            bool faceUp = chestForward.y > 0f;

            startUp = (hips.rotation * Vector3.up + chest.rotation * Vector3.up).normalized;
            startHeight = Mathf.Clamp(controller.Stabilizer.HipsHeight, 0f, rig.StandingHipsHeight);
            TargetUp = startUp;
            TargetHipsHeight = startHeight;

            // Sitting up from the back ends facing the feet, pushing up from the belly ends facing the head side.
            Vector3 headDirection = new Vector3(startUp.x, 0f, startUp.z);
            Vector3 facing = faceUp ? -headDirection : headDirection;
            if (headDirection.sqrMagnitude < 0.1f) facing = new Vector3(chestForward.x, 0f, chestForward.z);
            controller.SetFacing(facing);

            Rigidbody[] bodies = rig.Bodies;
            for (int i = 0; i < bodies.Length; i++) bodies[i].WakeUp();
            controller.GhostPose.BeginGetUp(faceUp);
            controller.GhostPose.GetUpProgress = 0f;
        }

        public void Tick(float dt)
        {
            timer += dt;
            if (controller.State == RagdollState.KnockedDown) TickLying();
            else if (controller.State == RagdollState.GettingUp) TickRising();
            else if (ballSize < 1f)
            {
                ballSize = Mathf.Min(1f, ballSize + BallGrowth * dt);
                rig.SetHelperBall(ballSize);
            }
        }

        void TickLying()
        {
            controller.CurrentMuscleWeight = 0f;
            if (!controller.AutoGetUp || timer < controller.KnockdownSeconds) return;

            bool settled = rig.CenterOfMassVelocity.magnitude < settleSpeed && controller.IsGrounded;
            // Never start in mid-air, unless we have waited far too long (stuck on a prop, for example).
            if (settled || (timer > controller.KnockdownSeconds + maxSettleWait && controller.IsGrounded)
                || timer > controller.KnockdownSeconds + 4f * maxSettleWait)
                controller.TriggerGetUp();
        }

        void TickRising()
        {
            float ramp = Mathf.Clamp(controller.Library.Get(MuscleProfileKind.GettingUp).RampSeconds, 0.5f, 1f);
            float progress = Mathf.Clamp01(timer / ramp);
            float smooth = Mathf.SmoothStep(0f, 1f, progress);

            controller.CurrentMuscleWeight = smooth;
            controller.GhostPose.GetUpProgress = progress;
            TargetUp = SwingUp(startUp, smooth);
            TargetHipsHeight = Mathf.Lerp(startHeight, rig.StandingHipsHeight,
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(liftDelay, 1f, progress)));
            Assist = Mathf.Lerp(1f, maxAssist, Mathf.InverseLerp(assistAfter, deadline, timer));

            // The ball only fills the gap between hips and floor, so it never starts inside the floor and never pops.
            float hipsUp = (rig.Body(BoneId.Hips).rotation * Vector3.up).y;
            float gap = 1f - (rig.StandingHipsHeight - controller.Stabilizer.HipsHeight) / rig.BallRadius;
            ballSize = Mathf.Clamp01(Mathf.Min(hipsUp, gap));
            rig.SetHelperBall(ballSize > 0.1f ? ballSize : 0f);

            if (progress < 1f) return;

            bool highEnough = controller.Stabilizer.HipsHeight > rig.StandingHipsHeight * 0.85f;
            float allowedAngle = timer >= deadline ? 35f : standingAngle;
            if (highEnough && controller.IsGrounded && controller.UprightAngle < allowedAngle) FinishGetUp();
            else if (timer > giveUpAfter) controller.TriggerKnockdown();
        }

        void FinishGetUp()
        {
            Assist = 1f;
            controller.CurrentMuscleWeight = 1f;
            controller.GhostPose.GetUpProgress = 1f;
            controller.FinishRecovery();
        }

        /// <summary>Rotates the start direction toward vertical. Pitches forward if the fighter is exactly upside down.</summary>
        Vector3 SwingUp(Vector3 from, float t)
        {
            Vector3 axis = Vector3.Cross(from, Vector3.up);
            axis = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.Cross(Vector3.up, controller.Facing);
            float angle = Vector3.Angle(from, Vector3.up);
            return Quaternion.AngleAxis(angle * t, axis) * from;
        }
    }
}
