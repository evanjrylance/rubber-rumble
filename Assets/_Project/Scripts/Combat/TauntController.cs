using UnityEngine;

namespace Brawler
{
    /// <summary>A short, silly show for the crowd: one of three poses. Any hit or other action ends it.</summary>
    [DisallowMultipleComponent]
    public class TauntController : MonoBehaviour
    {
        public const float Seconds = 1.2f;
        const float WalkScale = 0.3f;
        const int Poses = 3;

        FighterCombat combat;
        ActiveRagdollController controller;
        RagdollRig rig;
        float left;
        int pose;
        float damageBefore;

        public bool IsTaunting => left > 0f;
        /// <summary>0 = double biceps, 1 = chest thumping, 2 = "come on then".</summary>
        public int Pose => pose;
        public float MoveScale => IsTaunting ? WalkScale : 1f;

        public void Init(FighterCombat c)
        {
            combat = c;
            controller = c.Controller;
            rig = c.Rig;
            controller.Shoved -= OnShoved;
            controller.Shoved += OnShoved;
        }

        void OnShoved(Vector3 impulse, BoneId bone) => left = 0f;

        public void Cancel() => left = 0f;

        /// <summary>On its feet with free hands and nothing else to do.</summary>
        bool Calm => combat.CanAct && (controller.State == RagdollState.Standing || controller.State == RagdollState.Moving)
            && !combat.Strikes.IsAttacking && !combat.Grabs.IsHandBusy(true) && !combat.Grabs.IsHandBusy(false)
            && !combat.Grabs.IsCarried && !combat.Grabs.IsHeld && !combat.Health.IsBlocking && !combat.Health.IsDodging;

        public void Tick(float dt)
        {
            if (IsTaunting)
            {
                left -= dt;
                if (!Calm || combat.Command.Jump || combat.Health.DamageTaken > damageBefore) left = 0f;
                return;
            }
            if (!Calm || !combat.TakeTaunt()) return;
            left = Seconds;
            pose = Random.Range(0, Poses);
            damageBefore = combat.Health.DamageTaken;
            GameEvents.Taunt(combat);
        }

        public void ApplyPose(float dt)
        {
            if (!IsTaunting) return;
            float t = Seconds - left;
            float weight = Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01(left / 0.15f);
            float beat = Mathf.Sin(t * Mathf.PI * 2f * 2.5f); // three bounces
            switch (pose)
            {
                case 0: // arms out, fists up beside the head, pumping
                    Hands(new Vector3(0.24f, 0.24f + 0.05f * beat, 0.05f), new Vector3(0.24f, 0.24f + 0.05f * beat, 0.05f), weight);
                    Lean(-8f, 9f * beat, weight);
                    break;
                case 1: // fists drum on the chest by turns
                    Hands(new Vector3(-0.12f, -0.04f, beat > 0f ? 0.20f : 0.34f), new Vector3(-0.12f, -0.04f, beat > 0f ? 0.34f : 0.20f), weight);
                    Lean(-14f, 0f, weight);
                    break;
                default: // arms wide, hips wiggle
                    Hands(new Vector3(0.36f, 0.02f + 0.10f * beat, 0.12f), new Vector3(0.36f, 0.02f - 0.10f * beat, 0.12f), weight);
                    Lean(-4f, 12f * beat, weight);
                    break;
            }
        }

        /// <summary>Offsets from the shoulders: outward, up, forward.</summary>
        void Hands(Vector3 right, Vector3 leftOffset, float weight)
        {
            Hand(false, right, weight);
            Hand(true, leftOffset, weight);
        }

        void Hand(bool leftSide, Vector3 offset, float weight)
        {
            Vector3 side = Vector3.Cross(Vector3.up, controller.Facing) * (leftSide ? -offset.x : offset.x);
            Vector3 shoulder = rig.Body(GhostLimbs.UpperArm(leftSide)).position;
            GhostLimbs.ReachHand(rig, leftSide, shoulder + side + Vector3.up * offset.y + controller.Facing * offset.z, weight);
            float strength = Mathf.Lerp(1f, 3f, weight);
            controller.Drives.Boost(GhostLimbs.UpperArm(leftSide), strength);
            controller.Drives.Boost(GhostLimbs.Hand(leftSide), strength);
        }

        void Lean(float back, float sway, float weight)
        {
            Quaternion bend = Quaternion.Euler(back * weight, 0f, sway * weight);
            rig.Ghost(BoneId.Spine).localRotation *= bend;
            rig.Ghost(BoneId.Head).localRotation *= Quaternion.Euler(-back * 0.5f * weight, 0f, -sway * 0.6f * weight);
        }
    }
}
