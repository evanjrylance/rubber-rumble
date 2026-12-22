using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Procedural animation for the invisible ghost skeleton. The physics body chases whatever pose is written here.
    /// Poses are Euler degrees per bone and are mixed by layer weight, so every change of state blends smoothly.
    /// Only localRotation is written, and never on Hips: whole-body tilt belongs to UprightStabilizer and KnockdownRecovery.
    ///
    /// Signs: arm/leg X negative = swing forward, torso/head X positive = bend forward, knee X positive = bend,
    /// elbow X negative = bend. Arm "out" is mirrored per side in SetArm.
    /// </summary>
    public class GhostPoseDriver : MonoBehaviour
    {
        [Tooltip("Turn on when a real Animator animates the ghost skeleton. This component then stops writing poses. " +
                 "Setup: put the Animator on the GhostRoot, Update Mode = Fixed, Apply Root Motion off, Culling = Always Animate. " +
                 "GetUpProgress can drive the normalised time of the get-up clip.")]
        public bool UseAnimator;

        [Header("Gait")]
        [Tooltip("Above this speed (m/s) the walk starts turning into a run.")]
        [Min(0.1f)] public float WalkSpeed = 2.5f;
        [Tooltip("At this speed (m/s) the run pose is fully on.")]
        [Min(0.2f)] public float RunSpeed = 4.5f;
        [Tooltip("Largest number of full strides per second. Prevents leg blur when the fighter is thrown.")]
        [Range(1f, 5f)] public float MaxCadence = 3.2f;
        [Tooltip("Size of the silly arm swing and body roll. 1 = tuned, 0 = none.")]
        [Range(0f, 1.5f)] public float Goofiness = 1f;
        [Tooltip("How fast poses blend into each other, in blends per second.")]
        [Range(1f, 20f)] public float BlendRate = 7f;

        /// <summary>0 = lying down, 1 = standing in the idle pose. KnockdownRecovery advances it.</summary>
        public float GetUpProgress { get; set; }

        const float Tau = Mathf.PI * 2f;
        const float AirDelay = 0.12f; // ignore tiny hops over steps

        enum Layer { Idle, Gait, Air, Stagger, Limp, GetUp }
        const int LayerCount = 6;

        ActiveRagdollController controller;
        readonly Transform[] ghosts = new Transform[Bones.Count];
        readonly Quaternion[] rest = new Quaternion[Bones.Count];
        readonly Vector3[] pose = new Vector3[Bones.Count];
        readonly Vector3[] mixed = new Vector3[Bones.Count];
        readonly float[] weights = new float[LayerCount];

        float clock, gaitPhase, runBlend, headYaw, airTime, getUpT;
        bool faceUp = true;

        public void Init(ActiveRagdollController c)
        {
            controller = c;
            for (int i = 0; i < Bones.Count; i++)
            {
                ghosts[i] = c.Rig.Ghost((BoneId)i);
                rest[i] = c.Rig.RestLocalRotation((BoneId)i);
            }
            for (int l = 0; l < LayerCount; l++) weights[l] = l == (int)Layer.Idle ? 1f : 0f;
            clock = gaitPhase = runBlend = headYaw = airTime = getUpT = 0f;
            GetUpProgress = 0f;
        }

        /// <summary>Call once when a get-up starts. faceUp = lying on the back.</summary>
        public void BeginGetUp(bool faceUp)
        {
            this.faceUp = faceUp;
            GetUpProgress = 0f;
            getUpT = 0f;
        }

        public void Tick(float dt)
        {
            if (controller == null || UseAnimator || dt <= 0f) return;

            clock += dt;
            if (clock > 1000f * Tau) clock -= 1000f * Tau; // whole turns, so the sines do not jump and floats stay precise

            Vector3 velocity = controller.Rig.Body(BoneId.Hips).linearVelocity;
            velocity.y = 0f;
            float speed = velocity.magnitude;
            RagdollState state = controller.State;

            AdvanceGait(velocity, speed, dt);
            AdvanceHeadLook(dt);
            airTime = controller.IsGrounded ? 0f : airTime + dt;
            // Latched, so the fade-out after a get-up keeps its final pose even if the progress is reset.
            if (state == RagdollState.GettingUp) getUpT = Mathf.Clamp01(GetUpProgress);

            UpdateWeights(state, speed, dt);
            MixLayers(speed);

            for (int i = 1; i < Bones.Count; i++)
            {
                if (ghosts[i] == null) continue;
                BoneSpec spec = FighterRigDefinition.Get((BoneId)i);
                Vector3 e = mixed[i];
                e.x = Mathf.Clamp(e.x, spec.LimitMin.x, spec.LimitMax.x);
                e.y = Mathf.Clamp(e.y, spec.LimitMin.y, spec.LimitMax.y);
                e.z = Mathf.Clamp(e.z, spec.LimitMin.z, spec.LimitMax.z);
                ghosts[i].localRotation = rest[i] * Quaternion.Euler(e.x, e.y, e.z);
            }
        }

        // ------------------------------------------------------------------ clocks and weights

        void AdvanceGait(Vector3 velocity, float speed, float dt)
        {
            // Walking pushes only half way into the run pose; Sprint unlocks all of it.
            float run = Mathf.Clamp01((speed - WalkSpeed) / Mathf.Max(0.1f, RunSpeed - WalkSpeed));
            if (!controller.Command.Sprint) run = Mathf.Min(run, 0.5f);
            runBlend = Mathf.MoveTowards(runBlend, run, dt * 4f);

            // One foot on the floor covers 2 * leg * sin(swing) metres during its stance share of the cycle,
            // so this stride length makes the planted foot move at exactly ground speed.
            float metresPerCycle = 2f * FighterRigDefinition.LegLength * Mathf.Sin(LegSwing(speed) * Mathf.Deg2Rad) / Stance;
            float cadence = Mathf.Min(speed / Mathf.Max(0.05f, metresPerCycle), MaxCadence);
            float direction = Vector3.Dot(velocity, controller.Facing) < -0.3f * speed ? -1f : 1f; // backpedal
            gaitPhase = Mathf.Repeat(gaitPhase + direction * cadence * dt, 1f);
        }

        /// <summary>Share of the cycle each foot is planted. Below 0.5 there is a moment with both feet off the floor.</summary>
        float Stance => Mathf.Lerp(0.5f, 0.35f, runBlend);

        /// <summary>Leg swing to each side in degrees. Slow movement uses small steps.</summary>
        float LegSwing(float speed) => Mathf.Lerp(Mathf.Lerp(12f, 34f, speed / WalkSpeed), 42f, runBlend);

        void AdvanceHeadLook(float dt)
        {
            // The head looks where the player wants to go before the body has turned.
            Vector3 move = controller.Command.Move;
            Vector3 facing = controller.Facing;
            float target = 0f;
            if (move.x * move.x + move.z * move.z > 0.01f)
                target = Mathf.Atan2(facing.z * move.x - facing.x * move.z, facing.x * move.x + facing.z * move.z) * Mathf.Rad2Deg;
            headYaw = Mathf.MoveTowards(headYaw, Mathf.Clamp(target, -35f, 35f), dt * 180f);
        }

        void UpdateWeights(RagdollState state, float speed, float dt)
        {
            Layer active;
            switch (state)
            {
                case RagdollState.Airborne: active = Layer.Air; break;
                case RagdollState.Staggered: active = Layer.Stagger; break;
                case RagdollState.KnockedDown: active = Layer.Limp; break;
                case RagdollState.GettingUp: active = Layer.GetUp; break;
                default: active = airTime > AirDelay ? Layer.Air : Layer.Idle; break;
            }

            float gait = active == Layer.Idle ? Mathf.SmoothStep(0f, 1f, (speed - 0.15f) / 0.6f) : 0f;
            for (int l = 0; l < LayerCount; l++)
            {
                float target = l == (int)active ? 1f - gait : 0f;
                if (l == (int)Layer.Gait) target = gait;
                weights[l] = Mathf.MoveTowards(weights[l], target, BlendRate * dt);
            }
        }

        void MixLayers(float speed)
        {
            float total = 0f;
            for (int l = 0; l < LayerCount; l++) total += weights[l];
            Array.Clear(mixed, 0, mixed.Length);
            if (total < 1e-4f) return;

            for (int l = 0; l < LayerCount; l++)
            {
                if (weights[l] <= 0f) continue;
                switch ((Layer)l)
                {
                    case Layer.Idle: PoseIdle(); break;
                    case Layer.Gait: PoseGait(speed); break;
                    case Layer.Air: PoseAir(); break;
                    case Layer.Stagger: PoseStagger(); break;
                    case Layer.Limp: Array.Copy(LimpPose, pose, pose.Length); break;
                    case Layer.GetUp: PoseGetUp(); break;
                }
                float w = weights[l] / total;
                for (int i = 0; i < mixed.Length; i++) mixed[i] += pose[i] * w;
            }
        }

        // ------------------------------------------------------------------ live poses

        void PoseIdle()
        {
            float breath = Mathf.Sin(clock * 2f);
            float sway = Mathf.Sin(clock);
            SetTorso(new Vector3(2f + breath, 0f, 2.5f * sway * Goofiness),
                     new Vector3(1f - 2.5f * breath, 0f, -1.5f * sway * Goofiness),
                     new Vector3(-1f + 1.5f * breath, headYaw, 3f * sway * Goofiness));
            for (int side = -1; side <= 1; side += 2)
            {
                SetArm(side, -4f + 3f * sway * side, 10f + 2.5f * breath, -20f - 4f * breath);
                SetLeg(side, -4f - breath, 2f, 7f + 2f * breath);
            }
        }

        void PoseGait(float speed)
        {
            float amount = Mathf.Clamp01(speed / WalkSpeed);
            float swing = LegSwing(speed);
            float roll = Mathf.Sin(gaitPhase * Tau) * Mathf.Lerp(9f, 6f, runBlend) * amount * Goofiness; // toward the planted leg
            float twist = Mathf.Cos(gaitPhase * Tau) * Mathf.Lerp(8f, 13f, runBlend) * amount * Goofiness;
            float bounce = Mathf.Cos(gaitPhase * Tau * 2f) * Mathf.Lerp(2f, 4f, runBlend) * amount;

            SetTorso(new Vector3(Mathf.Lerp(2f, 9f, runBlend) + bounce, twist * 0.5f, roll),
                     new Vector3(Mathf.Lerp(1f, 7f, runBlend) - bounce, twist, roll * 0.5f),
                     new Vector3(Mathf.Lerp(-2f, -12f, runBlend) + bounce, headYaw - twist, -roll));

            for (int side = -1; side <= 1; side += 2)
            {
                float u = side < 0 ? gaitPhase : Mathf.Repeat(gaitPhase + 0.5f, 1f);
                float stance = Stance;
                float reach, lift; // reach: +1 foot in front, -1 behind
                if (u < stance)
                {
                    reach = 1f - 2f * u / stance; // planted: constant speed, straight leg
                    lift = 0f;
                }
                else
                {
                    float v = (u - stance) / (1f - stance);
                    reach = -Mathf.Cos(v * Mathf.PI);
                    lift = Mathf.Sin(v * Mathf.PI);
                }

                float knee = lift * Mathf.Lerp(Mathf.Lerp(20f, 55f, amount), 95f, runBlend);
                float hip = -swing * reach - knee * Mathf.Lerp(0.45f, 0.5f, runBlend) - Mathf.Lerp(0f, 6f, runBlend);
                SetLeg(side, hip, 1f, 3f + knee);

                // Each arm swings opposite to the leg on its own side.
                float armSwing = Mathf.Cos(u * Tau) * Mathf.Lerp(42f, 62f, runBlend) * amount * Goofiness;
                SetArm(side, armSwing - Mathf.Lerp(6f, 12f, runBlend),
                       Mathf.Lerp(14f, 24f, runBlend) * Mathf.Lerp(0.8f, 1f, amount),
                       Mathf.Lerp(-28f, -80f, runBlend) - 0.25f * Mathf.Max(0f, -armSwing));
            }
        }

        void PoseAir()
        {
            float t = clock * 11f;
            SetTorso(new Vector3(-6f + 5f * Mathf.Sin(t * 0.5f), 0f, 6f * Mathf.Sin(t * 0.5f + 1f)),
                     new Vector3(-6f, 0f, 0f), new Vector3(-8f, 0f, 6f * Mathf.Sin(t * 0.5f)));
            for (int side = -1; side <= 1; side += 2)
            {
                float s = t + side * 0.9f;
                SetArm(side, -25f + 35f * Mathf.Sin(s), 95f + 20f * Mathf.Cos(s), -25f - 15f * Mathf.Sin(s));
                float kick = Mathf.Sin(t * 0.8f) * side;
                SetLeg(side, -25f + 30f * kick, 12f, 45f + 30f * kick);
            }
        }

        void PoseStagger()
        {
            // Arms draw big circles half a turn apart, the body wobbles off beat, feet shuffle.
            float t = clock * 10f;
            float wobble = Mathf.Sin(clock * 5f);
            SetTorso(new Vector3(-4f + 8f * Mathf.Cos(clock * 5f), 0f, 10f * wobble),
                     new Vector3(-4f, 10f * wobble, 6f * wobble),
                     new Vector3(6f * wobble, 0f, -12f * wobble));
            for (int side = -1; side <= 1; side += 2)
            {
                float s = t + (side > 0 ? Mathf.PI : 0f);
                SetArm(side, -55f + 75f * Mathf.Sin(s), 70f + 30f * Mathf.Cos(s), -15f);
                float step = Mathf.Sin(s);
                SetLeg(side, -14f - 14f * step, 9f, 18f + 14f * step);
            }
        }

        void PoseGetUp()
        {
            Vector3[][] keys = faceUp ? FaceUpKeys : FaceDownKeys;
            float t = getUpT;

            // Three keyed poses, then the live idle pose, so leaving the get-up never pops.
            if (t >= KeyTimes[2])
            {
                PoseIdle();
                float k = Mathf.SmoothStep(0f, 1f, (t - KeyTimes[2]) / (1f - KeyTimes[2]));
                for (int i = 0; i < pose.Length; i++) pose[i] = Vector3.Lerp(keys[2][i], pose[i], k);
                return;
            }
            int from = t >= KeyTimes[1] ? 1 : 0;
            float blend = Mathf.SmoothStep(0f, 1f, (t - KeyTimes[from]) / (KeyTimes[from + 1] - KeyTimes[from]));
            for (int i = 0; i < pose.Length; i++) pose[i] = Vector3.Lerp(keys[from][i], keys[from + 1][i], blend);
        }

        // ------------------------------------------------------------------ keyed poses (degrees)

        static readonly float[] KeyTimes = { 0f, 0.3f, 0.65f };

        static readonly Vector3[] LimpPose =
            Key(spine: 5f, chest: 5f, head: 5f, arm: -10f, armOut: 25f, elbow: -20f, thigh: -10f, thighOut: 6f, knee: 15f);

        // On the back: brace, sit up on the hands, tuck the legs, rise.
        static readonly Vector3[][] FaceUpKeys =
        {
            Key(spine: 5f, chest: 5f, head: 20f, arm: 20f, armOut: 35f, elbow: -30f, thigh: -15f, thighOut: 6f, knee: 30f),
            Key(spine: 32f, chest: 26f, head: 25f, arm: 45f, armOut: 30f, elbow: -10f, thigh: -65f, thighOut: 10f, knee: 75f),
            Key(spine: 28f, chest: 18f, head: 0f, arm: -65f, armOut: 20f, elbow: -35f, thigh: -92f, thighOut: 14f, knee: 115f)
        };

        // On the belly: hands by the shoulders, push up, pull the knees under, rise.
        static readonly Vector3[][] FaceDownKeys =
        {
            Key(spine: 0f, chest: 0f, head: -15f, arm: 25f, armOut: 25f, elbow: -125f, thigh: 0f, thighOut: 6f, knee: 5f),
            Key(spine: -12f, chest: -8f, head: -25f, arm: -80f, armOut: 15f, elbow: -12f, thigh: -10f, thighOut: 8f, knee: 25f),
            Key(spine: 24f, chest: 12f, head: -10f, arm: -70f, armOut: 18f, elbow: -15f, thigh: -92f, thighOut: 14f, knee: 112f)
        };

        /// <summary>Left/right symmetric pose.</summary>
        static Vector3[] Key(float spine, float chest, float head, float arm, float armOut, float elbow, float thigh, float thighOut, float knee)
        {
            var key = new Vector3[Bones.Count];
            WriteTorso(key, new Vector3(spine, 0f, 0f), new Vector3(chest, 0f, 0f), new Vector3(head, 0f, 0f));
            for (int side = -1; side <= 1; side += 2)
            {
                WriteArm(key, side, arm, armOut, elbow);
                WriteLeg(key, side, thigh, thighOut, knee);
            }
            return key;
        }

        // ------------------------------------------------------------------ pose writers (side: -1 left, +1 right)

        void SetTorso(Vector3 spine, Vector3 chest, Vector3 head) => WriteTorso(pose, spine, chest, head);
        void SetArm(int side, float x, float outward, float elbow) => WriteArm(pose, side, x, outward, elbow);
        void SetLeg(int side, float x, float outward, float knee) => WriteLeg(pose, side, x, outward, knee);

        static void WriteTorso(Vector3[] p, Vector3 spine, Vector3 chest, Vector3 head)
        {
            p[(int)BoneId.Hips] = Vector3.zero;
            p[(int)BoneId.Spine] = spine;
            p[(int)BoneId.Chest] = chest;
            p[(int)BoneId.Head] = head;
        }

        static void WriteArm(Vector3[] p, int side, float x, float outward, float elbow)
        {
            p[(int)(side < 0 ? BoneId.UpperArm_L : BoneId.UpperArm_R)] = new Vector3(x, 0f, side * outward);
            p[(int)(side < 0 ? BoneId.LowerArm_L : BoneId.LowerArm_R)] = new Vector3(elbow, 0f, 0f);
        }

        static void WriteLeg(Vector3[] p, int side, float x, float outward, float knee)
        {
            p[(int)(side < 0 ? BoneId.Thigh_L : BoneId.Thigh_R)] = new Vector3(x, 0f, side * outward);
            p[(int)(side < 0 ? BoneId.Shin_L : BoneId.Shin_R)] = new Vector3(knee, 0f, 0f);
        }
    }
}
