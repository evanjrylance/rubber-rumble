using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Throws punches, kicks, knees, headbutts and dropkicks. Picks a strike from the buffered presses, runs its
    /// wind-up, active and recovery phases on the ghost skeleton, and pushes the real limb at the target.
    /// Every push on a limb has an equal and opposite push on the torso.
    /// </summary>
    [DisallowMultipleComponent]
    public class StrikeController : MonoBehaviour
    {
        enum Phase { None, WindUp, Active, Recovery }

        const float JumpKickWindow = 0.15f;   // a kick this soon after a jump press becomes a dropkick
        const float SoftestMuscles = 0.35f;   // muscle strength right after being hit
        const float FullStretch = 0.96f;      // limbs are not pushed beyond this share of their length
        const float WindUpGain = 25f;         // how eagerly the limb is pulled back (1/s)
        const float WindUpSpeed = 9f;
        const float LimbLoad = 1.7f;          // a pushed limb also drags its upper half along
        const float TiltFrequency = 16f;      // how fast a dropkick leans back (rad/s)
        const float LandingDelay = 0.12f;     // ignore the floor right after a dropkick launch

        FighterCombat combat;
        ActiveRagdollController controller;
        RagdollRig rig;
        readonly HitboxDetector hitbox = new HitboxDetector();

        Phase phase;
        float phaseTime, rate = 1f;           // rate: tired fighters strike slower
        bool left, landed;
        FighterCombat target;
        Collider passedBall;
        Vector3 facing, pushDirection;
        float carrySpeed;                     // forward speed when the strike started
        StrikeKind? comboNext;
        float comboLeft, jumpAge = 10f;
        float softLeft, softTotal = 1f;

        public StrikeDataSO Current { get; private set; }
        /// <summary>A strike of its own or a swing with the item in hand.</summary>
        public bool IsAttacking => phase != Phase.None || IsSwingingItem;
        /// <summary>From the wind-up to the end of the recovery. Current is null meanwhile.</summary>
        public bool IsSwingingItem => Swing.IsActive;
        internal ItemSwing Swing { get; } = new ItemSwing();
        /// <summary>True only while the strike can hit.</summary>
        public bool IsActivePhase => phase == Phase.Active || Swing.IsHitting;
        public float MoveScale => phase != Phase.None ? Current.MoveScale : IsSwingingItem ? Swing.MoveScale : 1f;
        /// <summary>The last strike this fighter landed.</summary>
        public HitInfo LastHit { get; private set; }

        public event Action<StrikeDataSO> StrikeStarted;
        /// <summary>A swing with an item starts, true = the big overhead one.</summary>
        public event Action<GrabbableItem, bool> SwingStarted;

        public void Init(FighterCombat c)
        {
            combat = c;
            controller = c.Controller;
            rig = controller.Rig;
            hitbox.Init(c);
            Swing.Init(c);
        }

        // ------------------------------------------------------------------ step

        /// <summary>Runs before the state machine: phases, hit test, new input.</summary>
        public void Tick(float dt)
        {
            softLeft -= dt;
            comboLeft -= dt;
            jumpAge = combat.Command.Jump ? 0f : jumpAge + dt;

            if (IsAttacking && (!combat.CanAct || controller.State == RagdollState.Staggered)) Cancel();
            if (IsSwingingItem) Swing.Tick(dt);
            else if (IsAttacking) Advance(dt);
            if (!IsAttacking || Swing.IsRecovering || (phase == Phase.Recovery && Current.Kind != StrikeKind.Dropkick)) ReadInput();
        }

        void Advance(float dt)
        {
            phaseTime += dt * rate;
            switch (phase)
            {
                case Phase.WindUp:
                    if (phaseTime < Current.WindUp) return;
                    phaseTime -= Current.WindUp;
                    phase = Phase.Active;
                    hitbox.Begin(Current, left);
                    if (Current.Limb == StrikeLimb.BothFeet) Launch();
                    break;

                case Phase.Active:
                    int hits = hitbox.Sweep();
                    for (int i = 0; i < hits && phase == Phase.Active; i++) Land(hitbox[i]);
                    if (phase != Phase.Active) return; // cancelled by a listener
                    bool stop = (landed && !Current.SwingsThrough) || phaseTime >= Current.Active || DropkickOver();
                    if (!stop) return;
                    phase = Phase.Recovery;
                    phaseTime = 0f;
                    comboLeft = Current.ComboWindow;
                    comboNext = Current.Kind == StrikeKind.Jab ? StrikeKind.Cross : (StrikeKind?)null;
                    break;

                case Phase.Recovery:
                    bool dropkick = Current.Limb == StrikeLimb.BothFeet;
                    if (phaseTime < Current.Recovery && !(dropkick && controller.IsGrounded)) return;
                    Cancel();
                    // Nobody lands a dropkick on their feet. The health layer decides when to get up.
                    if (dropkick) controller.TriggerKnockdown();
                    break;
            }
        }

        bool DropkickOver() => Current.Limb == StrikeLimb.BothFeet && phaseTime > LandingDelay && controller.IsGrounded;

        void Land(HitInfo hit)
        {
            landed = true;
            hit.Target.Health.ReceiveHit(ref hit);
            LastHit = hit;
            if (!hit.Blocked) hit.Target.Strikes.Soften(Current.SoftenSeconds);
            if (hit.Damage > 0f) HitstopService.ForDamage(hit.Damage);
            CombatEvents.StrikeHit(hit);
            if (hit.CausedKO && hit.Damage >= 40f) CombatEvents.HeavyKO(hit);
        }

        /// <summary>Loosens the muscles for a moment, so a hit ripples through the body.</summary>
        public void Soften(float seconds)
        {
            if (seconds <= 0f || seconds < softLeft) return;
            softLeft = softTotal = seconds;
        }

        /// <summary>Stops at once, also in mid-strike.</summary>
        public void Cancel()
        {
            if (IsSwingingItem)
            {
                Swing.Stop();
                controller.OverrideProfile(null);
            }
            if (phase == Phase.None) return;
            phase = Phase.None;
            LegsPassBall(false);
            Current = null;
            target = null;
            controller.OverrideProfile(null);
        }

        void OnDisable()
        {
            if (controller != null) Cancel();
        }

        // ------------------------------------------------------------------ choosing a strike

        void ReadInput()
        {
            // Unused presses stay buffered for a moment, so they still count right after a dodge or block.
            if (!Ready) return;
            if (combat.Grabs.IsClinching)
            {
                if (combat.TakeHeadbutt() || combat.TakeOverhand()) TryStrike(StrikeKind.Headbutt);
                else if (combat.TakeJab() || combat.TakeCross() || combat.TakeFrontKick() || combat.TakeRoundhouse())
                    TryStrike(StrikeKind.ClinchKnee);
                return;
            }

            if (combat.Grabs.HeldItem != null)
            {
                if (combat.TakeOverhand())
                {
                    TrySwing(true);
                    return;
                }
                if (combat.TakeJab() | combat.TakeCross())
                {
                    TrySwing(false);
                    return;
                }
            }

            bool jumping = controller.State == RagdollState.Airborne || jumpAge <= JumpKickWindow;
            if (combat.TakeHeadbutt()) TryStrike(StrikeKind.Headbutt);
            else if (combat.TakeRoundhouse()) TryStrike(jumping ? StrikeKind.Dropkick : StrikeKind.Roundhouse);
            else if (combat.TakeFrontKick()) TryStrike(jumping ? StrikeKind.Dropkick : StrikeKind.FrontKick);
            else if (combat.TakeOverhand()) TryStrike(StrikeKind.Overhand);
            else if (combat.TakeCross()) TryStrike(StrikeKind.Cross);
            else if (combat.TakeJab()) TryStrike(comboLeft > 0f && comboNext.HasValue ? comboNext.Value : StrikeKind.Jab);
        }

        bool Ready => combat.CanAct && controller.State != RagdollState.Staggered
            && !combat.Health.IsBlocking && !combat.Health.IsDodging && !combat.Grabs.IsLifting && !combat.Grabs.IsCarried;

        /// <summary>Nothing is going on, or only the recovery of the last move.</summary>
        bool CanStart => phase != Phase.WindUp && phase != Phase.Active && (!IsSwingingItem || Swing.IsRecovering) && !combat.Grabs.IsThrowingItem;

        /// <summary>Swings the held item now. False when there is none or when it is impossible.</summary>
        public bool TrySwing(bool heavy)
        {
            GrabbableItem item = combat.Grabs.HeldItem;
            if (controller == null || item == null || !Ready || !CanStart) return false;
            float stamina = combat.Health.StaminaFactor, cost = (3f + item.Data.Mass) * (heavy ? 1.8f : 0.8f);
            if (!heavy) combat.Health.Drain(cost);
            else if (!combat.Health.TrySpend(cost)) return false;

            bool backhand = Swing.WantsBackhand(item, heavy);
            Cancel();
            Swing.Start(item, heavy, backhand, Mathf.Clamp(stamina, 0.3f, 1f));
            controller.OverrideProfile(MuscleProfileKind.AttackReady);
            SwingStarted?.Invoke(item, heavy);
            return true;
        }

        internal void SwingLanded(in HitInfo hit) => LastHit = hit;

        /// <summary>Starts a strike now. False when it is impossible (down, busy, too tired, hands full).</summary>
        public bool TryStrike(StrikeKind kind)
        {
            if (controller == null || !Ready || !CanStart) return false;
            StrikeDataSO data = combat.StrikeLibrary.Get(kind);
            if (data == null) return false;

            bool side = data.LeftSide;
            if (data.Limb == StrikeLimb.Hand && combat.Grabs.IsHandBusy(side))
            {
                side = !side;
                if (combat.Grabs.IsHandBusy(side)) return false;
            }
            if (data.Limb == StrikeLimb.BothFeet && combat.Grabs.IsWrestling) return false;

            float stamina = combat.Health.StaminaFactor; // before paying, so the last strike is not punished
            if (data.NeedsStamina)
            {
                if (!combat.Health.TrySpend(data.StaminaCost)) return false;
            }
            else combat.Health.Drain(data.StaminaCost);

            Cancel(); // ends the recovery of the previous strike
            Current = data;
            left = side;
            rate = Mathf.Clamp(stamina, 0.3f, 1f);
            phase = Phase.WindUp;
            phaseTime = comboLeft = 0f;
            comboNext = null;
            landed = false;
            Aim();
            LegsPassBall(true);
            if (kind == StrikeKind.Dropkick)
            {
                if (controller.IsGrounded) controller.Stabilizer.Jump();
            }
            else controller.OverrideProfile(MuscleProfileKind.AttackReady);
            StrikeStarted?.Invoke(data);
            return true;
        }

        /// <summary>Soft aim assist: a limited turn toward the nearest target in front.</summary>
        void Aim()
        {
            facing = controller.Facing;
            target = combat.FindTarget(Current.AimRange, Current.AimCone);
            if (target != null)
            {
                Vector3 to = target.Rig.Body(BoneId.Chest).position - rig.Body(BoneId.Chest).position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.0025f)
                    facing = Vector3.RotateTowards(facing, to.normalized, Current.AimTurn * Mathf.Deg2Rad, 0f).normalized;
            }
            pushDirection = facing;
            carrySpeed = Mathf.Max(0f, Vector3.Dot(rig.CenterOfMassVelocity, facing));
        }

        /// <summary>The target's invisible helper ball would stop kicks before they reach the body.</summary>
        void LegsPassBall(bool pass)
        {
            if (Current.Limb == StrikeLimb.Hand || Current.Limb == StrikeLimb.Head || (pass && target == null)) return;
            Collider ball = pass ? target.Rig.HelperBall : passedBall;
            passedBall = pass ? ball : null;
            // Unity forgets ignored pairs of disabled colliders by itself.
            if (ball == null || !ball.enabled || !ball.gameObject.activeInHierarchy) return;
            for (int i = (int)BoneId.Thigh_L; i <= (int)BoneId.Shin_R; i++)
            {
                Collider leg = rig.BoneCollider((BoneId)i);
                if (leg != null && leg.enabled && leg.gameObject.activeInHierarchy) Physics.IgnoreCollision(leg, ball, pass);
            }
        }

        // ------------------------------------------------------------------ pose and forces

        /// <summary>Runs after the base ghost pose, before the muscles.</summary>
        public void ApplyPose(float dt)
        {
            if (softLeft > 0f) LoosenMuscles();
            if (IsSwingingItem)
            {
                Swing.ApplyPose(dt);
                return;
            }
            if (!IsAttacking) return;
            if (target != null && !target.isActiveAndEnabled) target = null;

            controller.SetFacing(facing);
            bool dropkick = Current.Limb == StrikeLimb.BothFeet;
            if (dropkick) TiltBack();
            else PoseTorso();

            for (int end = 0; end < EndCount; end++) PoseLimb(dropkick ? end == 0 : left, dt);
            if (Current.Limb == StrikeLimb.Hand && !combat.Grabs.IsHandBusy(!left)) GuardChin();
            if (!dropkick && phase != Phase.Recovery) StepIn(dt);
        }

        int EndCount => Current.Limb == StrikeLimb.BothFeet ? 2 : 1;

        void LoosenMuscles()
        {
            float strength = Mathf.Lerp(1f, SoftestMuscles, softLeft / softTotal);
            for (int i = 1; i < Bones.Count; i++) controller.Drives.Boost((BoneId)i, strength);
        }

        /// <summary>0 = wind-up pose, 1 = strike pose, back to 0 during the recovery.</summary>
        float StrikeAmount()
        {
            if (phase == Phase.WindUp) return 0f;
            if (phase == Phase.Active) return Mathf.Clamp01(phaseTime / Current.Active * 2f + 0.3f);
            return 1f - Mathf.SmoothStep(0f, 1f, phaseTime / Mathf.Max(Current.Recovery, 0.01f));
        }

        void PoseTorso()
        {
            // The wind-up turns a little the other way, like loading a spring.
            float amount = phase == Phase.WindUp ? -0.35f : StrikeAmount();
            float twist = Current.TorsoTwist * amount * 0.5f * (left ? 1f : -1f);
            float lean = Current.TorsoLean * amount * 0.5f;
            Quaternion bend = Quaternion.Euler(lean, twist, 0f);
            rig.Ghost(BoneId.Spine).localRotation *= bend;
            rig.Ghost(BoneId.Chest).localRotation *= bend;
            // The head keeps looking at the target, except when it is the weapon.
            if (Current.Limb == StrikeLimb.Head) rig.Ghost(BoneId.Head).localRotation *= Quaternion.Euler(lean, 0f, 0f);
            else rig.Ghost(BoneId.Head).localRotation *= Quaternion.Euler(-lean, -twist, 0f);

            if (phase == Phase.Recovery) return;
            controller.Drives.Boost(BoneId.Spine, 1.5f);
            controller.Drives.Boost(BoneId.Chest, 1.5f);
        }

        void PoseLimb(bool leftSide, float dt)
        {
            StrikeLimb limb = Current.Limb;
            Vector3 root = LimbRoot(limb, leftSide);
            Vector3 windUp = root + FromFighterSpace(Current.WindUpOffset, leftSide);
            Vector3 aim = AimPoint(root, leftSide);
            Vector3 goal = windUp;
            float weight = 1f;

            if (phase == Phase.WindUp)
            {
                // Arrives at the wind-up pose without overshooting.
                float speed = Mathf.Min((windUp - HitboxDetector.EndPosition(rig, limb, leftSide)).magnitude * WindUpGain, WindUpSpeed);
                PushLimb(limb, leftSide, root, windUp, speed, dt);
            }
            else if (phase == Phase.Active)
            {
                // Curved strikes start beside the aim point and bend into it.
                float bend = 1f - Mathf.Clamp01(phaseTime / Current.Active * 1.6f);
                goal = aim + FromFighterSpace(Current.Arc, leftSide) * bend;
                if (!landed || Current.SwingsThrough) PushLimb(limb, leftSide, root, goal, Current.DriveSpeed, dt);
            }
            else if (phase == Phase.Recovery)
            {
                float t = phaseTime / Mathf.Max(Current.Recovery, 0.01f);
                goal = Vector3.Lerp(aim, windUp, t * 2f);
                weight = 1f - Mathf.SmoothStep(0f, 1f, t);
            }

            float boost = phase == Phase.Recovery ? 1f : Current.MuscleBoost;
            switch (limb)
            {
                case StrikeLimb.Hand:
                    GhostLimbs.ReachHand(rig, leftSide, goal, weight);
                    controller.Drives.Boost(GhostLimbs.UpperArm(leftSide), boost);
                    controller.Drives.Boost(GhostLimbs.Hand(leftSide), boost);
                    break;
                case StrikeLimb.Head:
                    controller.Drives.Boost(BoneId.Head, boost);
                    break;
                case StrikeLimb.Knee:
                    // Aim the thigh at the goal and tuck the foot under it.
                    Vector3 local = Quaternion.Inverse(rig.Body(BoneId.Hips).rotation) * (goal - root);
                    Transform thigh = rig.Ghost(GhostLimbs.Thigh(leftSide)), shin = rig.Ghost(GhostLimbs.Foot(leftSide));
                    if (local.sqrMagnitude > 0.0001f)
                        thigh.localRotation = Quaternion.Slerp(thigh.localRotation, Quaternion.FromToRotation(Vector3.down, local), weight);
                    shin.localRotation = Quaternion.Slerp(shin.localRotation, Quaternion.Euler(105f, 0f, 0f), weight);
                    BoostLeg(leftSide, boost);
                    break;
                default:
                    GhostLimbs.ReachFoot(rig, leftSide, goal, weight);
                    BoostLeg(leftSide, boost);
                    break;
            }
        }

        void BoostLeg(bool leftSide, float boost)
        {
            controller.Drives.Boost(GhostLimbs.Thigh(leftSide), boost);
            controller.Drives.Boost(GhostLimbs.Foot(leftSide), boost);
        }

        /// <summary>The free hand protects the chin.</summary>
        void GuardChin()
        {
            Vector3 chin = LimbRoot(StrikeLimb.Hand, !left) + FromFighterSpace(new Vector3(-0.14f, 0.08f, 0.24f), !left);
            GhostLimbs.ReachHand(rig, !left, chin, phase == Phase.Recovery ? 0.5f * StrikeAmount() : 0.7f);
        }

        /// <summary>Muscles alone are too soft for a snappy strike, so the limb gets a direct push toward the goal.</summary>
        void PushLimb(StrikeLimb limb, bool leftSide, Vector3 root, Vector3 goal, float speed, float dt)
        {
            Vector3 end = HitboxDetector.EndPosition(rig, limb, leftSide);
            Vector3 toGoal = goal - end;
            // Close to the goal the direction would flip around, so keep going the same way.
            if (toGoal.sqrMagnitude > 0.0064f) pushDirection = toGoal.normalized;

            Vector3 stretch = end - root;
            if (stretch.magnitude > FullStretch * LimbLength(limb) && Vector3.Dot(stretch, pushDirection) > 0f) return;

            Rigidbody body = rig.Body(HitboxDetector.LimbBone(limb, leftSide));
            Rigidbody chest = rig.Body(BoneId.Chest), hips = rig.Body(BoneId.Hips);
            Vector3 torsoVelocity = (chest.linearVelocity + hips.linearVelocity) * 0.5f;
            Vector3 wanted = torsoVelocity + pushDirection * (speed * rate);
            Vector3 force = (wanted - body.GetPointVelocity(end)) * (body.mass * (phase == Phase.WindUp ? LimbLoad : 1f) / dt);
            force = Vector3.ClampMagnitude(force, Current.DriveForce * rate);

            body.AddForce(force);
            bool upper = limb == StrikeLimb.Hand || limb == StrikeLimb.Head;
            chest.AddForce(force * (upper ? -0.5f : -0.3f));
            hips.AddForce(force * (upper ? -0.5f : -0.7f));
        }

        /// <summary>Small lunge, just enough to bring the target into reach. Running fighters keep their momentum.</summary>
        void StepIn(float dt)
        {
            if (!controller.IsGrounded || landed) return;
            float speed = carrySpeed * Current.MoveScale;
            if (target != null)
            {
                Vector3 to = target.Rig.CenterOfMass - rig.CenterOfMass;
                to.y = 0f;
                float gap = Vector3.Dot(to, facing) - Current.Reach;
                float left = Current.WindUp + Current.Active * 0.4f - (phase == Phase.Active ? Current.WindUp : 0f) - phaseTime;
                speed = Mathf.Max(speed, Mathf.Clamp(gap / Mathf.Max(left, 0.05f), 0f, Current.LungeSpeed));
            }
            if (speed < 0.2f) return;

            controller.Drives.ScaleBody(1f, 0f); // steering would brake the lunge
            Vector3 velocity = rig.CenterOfMassVelocity;
            velocity.y = 0f;
            Vector3 push = Vector3.ClampMagnitude((facing * speed - velocity) * (0.5f / dt), 45f);
            for (int i = 0; i < Bones.Count; i++) rig.Bodies[i].AddForce(push, ForceMode.Acceleration);
        }

        // ------------------------------------------------------------------ dropkick

        /// <summary>Throws the whole body at the target, feet arriving at chest height.</summary>
        void Launch()
        {
            Vector3 velocity = rig.CenterOfMassVelocity;
            Vector3 center = rig.CenterOfMass;
            float speed = Mathf.Max(Current.LaunchSpeed * rate, Vector3.Dot(velocity, facing) + 1.5f);
            float rise = Mathf.Max(velocity.y, 1.5f);
            Vector3 direction = facing;
            if (target != null)
            {
                Vector3 to = target.Rig.Body(Current.AimAt).worldCenterOfMass - center;
                float height = to.y;
                to.y = 0f;
                float time = Mathf.Clamp((to.magnitude - Current.Reach) / speed, 0.08f, 0.5f);
                rise = Mathf.Clamp(height / time - 0.5f * Physics.gravity.y * time, -1f, 3.5f);
                if (to.sqrMagnitude > 0.01f) direction = Vector3.RotateTowards(facing, to.normalized, 0.35f, 0f);
            }
            Vector3 change = direction * speed + Vector3.up * rise - velocity;
            for (int i = 0; i < Bones.Count; i++) rig.Bodies[i].AddForce(change, ForceMode.VelocityChange);
        }

        /// <summary>Rotates the body as one piece until the feet lead.</summary>
        void TiltBack()
        {
            if (landed || phase == Phase.Recovery)
            {
                controller.Drives.ScaleBody(0f, 0f); // free fall after the kick
                return;
            }
            controller.Drives.ScaleBody(0f, 0f);
            float share = phase == Phase.WindUp ? Mathf.Clamp01(phaseTime / Mathf.Max(Current.WindUp, 0.01f)) : 1f;
            Vector3 right = Vector3.Cross(Vector3.up, facing);
            Vector3 wantedUp = Quaternion.AngleAxis(-Current.LaunchTilt * share, right) * Vector3.up;

            Rigidbody hips = rig.Body(BoneId.Hips), chest = rig.Body(BoneId.Chest);
            Vector3 up = (hips.rotation * Vector3.up + chest.rotation * Vector3.up).normalized;
            Vector3 axis = Vector3.Cross(up, wantedUp);
            float angle = Vector3.Angle(up, wantedUp) * Mathf.Deg2Rad;
            axis = axis.sqrMagnitude > 0.0001f ? axis.normalized : -right;
            Vector3 spin = (hips.angularVelocity + chest.angularVelocity) * 0.5f;
            Vector3 turn = axis * (TiltFrequency * TiltFrequency * angle) - spin * (1.6f * TiltFrequency);
            turn = Vector3.ClampMagnitude(turn, 250f);

            Vector3 center = rig.CenterOfMass;
            for (int i = 0; i < Bones.Count; i++)
            {
                Rigidbody body = rig.Bodies[i];
                body.AddForce(Vector3.Cross(turn, body.worldCenterOfMass - center), ForceMode.Acceleration);
                body.AddTorque(turn, ForceMode.Acceleration);
            }
        }

        // ------------------------------------------------------------------ geometry

        Vector3 AimPoint(Vector3 root, bool leftSide)
        {
            if (target != null) return target.Rig.Body(Current.AimAt).worldCenterOfMass;
            return root + FromFighterSpace(Current.StrikeOffset, leftSide);
        }

        Vector3 LimbRoot(StrikeLimb limb, bool leftSide)
        {
            BoneId bone = limb == StrikeLimb.Hand ? GhostLimbs.UpperArm(leftSide)
                : limb == StrikeLimb.Head ? BoneId.Head : GhostLimbs.Thigh(leftSide);
            return rig.Body(bone).position;
        }

        static float LimbLength(StrikeLimb limb)
        {
            switch (limb)
            {
                case StrikeLimb.Hand: return GhostLimbs.ArmLength;
                case StrikeLimb.Knee: return FighterRigDefinition.Get(BoneId.Shin_L).LocalPosition.magnitude * 2f; // never the limit
                case StrikeLimb.Head: return 1f;
                default: return GhostLimbs.LegLength;
            }
        }

        /// <summary>Offsets are written for the right side (X = outward), so the left side mirrors them.</summary>
        Vector3 FromFighterSpace(Vector3 offset, bool leftSide)
        {
            Vector3 right = Vector3.Cross(Vector3.up, facing);
            return right * (leftSide ? -offset.x : offset.x) + Vector3.up * offset.y + facing * offset.z;
        }
    }
}
