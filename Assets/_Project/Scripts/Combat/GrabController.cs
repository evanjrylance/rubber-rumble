using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Hands of one fighter: reach, hold, lift, throw and climb. Every grip is a temporary joint between the
    /// forearm (it includes the mitten) and whatever it touched. FighterCombat calls Tick and ApplyPose.
    /// </summary>
    [DisallowMultipleComponent]
    public partial class GrabController : MonoBehaviour
    {
        const float MaxArmGap = 0.03f; // m
        const float MittenRadius = 0.07f;
        const float ShoulderHeight = 0.44f;  // above the hips
        const float HeadTop = 0.90f;         // above the hips
        const float ArmReach = 0.43f;        // shoulder to mitten, almost straight
        const float TowLength = 0.40f;       // shoulder to grip, from here on the torso takes the load
        const float OverheadBack = -0.02f;   // lifted hands sit this far in front of the shoulders
        const float LiftedEnough = 0.55f;    // part of the way up from which letting go is a throw
        const float MinGripToGrab = 15f;
        const float BrakeGain = 15f;         // matches UprightStabilizer's braking, which a lunge has to beat

        class HandState
        {
            public bool Left;
            public Rigidbody Body;
            public Collider Collider;

            // Reaching
            public bool Reaching;
            public float ReachTime, Lockout;
            public Collider Aim;

            // Holding
            public ConfigurableJoint Joint;
            public bool Holding, Static, HeldLeg;
            public Rigidbody Held;
            public Collider HeldCollider;
            public FighterCombat Fighter;
            public GrabbableItem Item; // held by one of its handles
            public int Handle;
            public float Ease; // 0 = loose grip, 1 = firm
            public Vector3 Point; // on the held body, or in the world when static

            public Vector3 Anchor => Static ? Point : Held.position + Held.rotation * Point;
        }

        /// <summary>Something a hand could grab right now.</summary>
        struct Candidate
        {
            public Collider Collider;
            public Rigidbody Body; // null = scenery
            public FighterCombat Fighter;
            public Vector3 Point;
            public Vector3 Approach; // where the hand heads for, relative to Point
        }

        [Tooltip("Empty = built-in defaults.")]
        [SerializeField] GrabSettingsSO settings;

        FighterCombat combat;
        ActiveRagdollController controller;
        RagdollRig rig;
        Collider[] colliders; // one per bone, the helper ball last
        HandState leftHand, rightHand;
        int surfaceMask;

        float grip;
        float struggle, mash;
        int heldSteps, carriedSteps; // refreshed every step by whoever holds or carries this fighter
        Vector3 heldFacing;

        // Lifting
        float lift; // 0 = in front of the chest, 1 = overhead
        FighterCombat liftedFighter;
        Rigidbody liftedProp;
        Vector2 liftStart; // forward and up from the shoulders
        float headSign;
        Vector2 propHang; // centre of a lifted prop from the hands: forward, up
        bool inFront; // too big to clear the head

        float vaultLeft, vaultHeight; // seconds, world height of the edge

        // Collisions with a lifted or thrown target stay off until it is clear of this body.
        FighterCombat passFighter;
        Collider passProp;
        float passTime;
        bool passBalls;

        public GrabSettingsSO Settings { get => settings; set => settings = value; }
        public bool IsGrabbing => leftHand != null && (leftHand.Holding || rightHand.Holding);
        /// <summary>Both hands on the same fighter.</summary>
        public bool IsClinching => leftHand != null && leftHand.Holding && rightHand.Holding
            && leftHand.Fighter != null && leftHand.Fighter == rightHand.Fighter;
        /// <summary>Hands on a fighter, a loose prop or scenery. Carrying an item leaves the fighter free to move and defend.</summary>
        public bool IsWrestling => IsGrabbing && HeldItem == null;
        public bool IsLifting => lift > 0.15f;
        /// <summary>0 = in front of the chest, 1 = overhead.</summary>
        public float LiftAmount => lift;
        /// <summary>In the air in someone else's hands.</summary>
        public bool IsCarried => carriedSteps > 0;
        public FighterCombat HeldFighter =>
            leftHand == null ? null : leftHand.Holding && leftHand.Fighter != null ? leftHand.Fighter
            : rightHand.Holding && rightHand.Fighter != null ? rightHand.Fighter : null;
        public float GripFraction => settings == null ? 1f : grip / settings.MaxGrip;
        public float MoveScale =>
            settings == null ? 1f : HeldItem != null ? HeldItem.Data.MoveScale : IsLifting ? settings.LiftMoveScale : IsGrabbing ? settings.HoldMoveScale : 1f;

        public bool IsReaching(bool left) => leftHand != null && Hand(left).Reaching;
        /// <summary>Null when the hand is empty or holds scenery.</summary>
        public Rigidbody HeldBody(bool left) => leftHand != null && Hand(left).Holding ? Hand(left).Held : null;
        public bool IsHandBusy(bool left) => leftHand != null && (Hand(left).Holding || Hand(left).Reaching);

        internal Collider[] Colliders => colliders;

        HandState Hand(bool left) => left ? leftHand : rightHand;

        public void Init(FighterCombat c)
        {
            combat = c;
            controller = c.Controller;
            rig = c.Rig;
            if (settings == null) settings = GrabSettingsSO.CreateDefault();
            grip = settings.MaxGrip;
            surfaceMask = settings.Surfaces.value != 0 ? settings.Surfaces.value : LayerMask.GetMask("Ground", "Props");
            if (surfaceMask == 0) surfaceMask = Physics.DefaultRaycastLayers;

            colliders = new Collider[Bones.Count + 1];
            for (int i = 0; i < Bones.Count; i++) colliders[i] = rig.Body((BoneId)i).GetComponent<Collider>();
            colliders[Bones.Count] = rig.HelperBall;
            leftHand = NewHand(true);
            rightHand = NewHand(false);
            controller.Shoved -= OnShoved;
            controller.Shoved += OnShoved;
        }

        HandState NewHand(bool left) => new HandState
        {
            Left = left, Body = rig.Body(GhostLimbs.Hand(left)), Collider = colliders[(int)GhostLimbs.Hand(left)]
        };

        void OnDisable()
        {
            if (leftHand == null) return;
            ReleaseAll();
            EndPassThrough();
        }

        public void Fill(ref FighterState s)
        {
            s.Grip = grip;
            s.MaxGrip = settings != null ? settings.MaxGrip : 0f;
            s.Grabbing = IsGrabbing;
            s.Clinching = IsClinching;
            s.Lifting = IsLifting;
        }

        // ------------------------------------------------------------------ one physics step

        public void Tick(float dt)
        {
            if (leftHand == null) return;

            // The held fighter weakens itself, so it works whichever of the two is updated first.
            if (carriedSteps > 0) controller.Drives.ScaleBody(0f, 0f, 0f);
            else if (heldSteps > 0) controller.Drives.ScaleBody(0.8f, settings.HeldMoveScale);
            carriedSteps--;
            heldSteps--;

            TickPassThrough(dt);
            TickItem(dt);
            leftHand.Lockout -= dt;
            rightHand.Lockout -= dt;
            CheckGrip(leftHand);
            CheckGrip(rightHand);

            if (!combat.CanAct)
            {
                vaultLeft = 0f;
                ReleaseAll();
            }
            LetGo();
            TickGrip(dt);
        }

        /// <summary>The joint tore, or the thing it held was destroyed or switched off.</summary>
        void CheckGrip(HandState hand)
        {
            if (!hand.Holding) return;
            bool gone = hand.HeldCollider == null || !hand.HeldCollider.enabled || !hand.HeldCollider.gameObject.activeInHierarchy
                || (!hand.Static && hand.Held == null)
                || (hand.HeldLeg && hand.Fighter != null && hand.Fighter.CanAct); // it stood up
            if (hand.Joint != null && !gone && !Overstrained(hand)) return;
            hand.Lockout = hand.Item is object ? ItemLockout : settings.Lockout;
            Release(hand);
        }

        /// <summary>Lets go before an arm (ours or the victim's) is torn out of its shoulder.</summary>
        bool Overstrained(HandState hand)
        {
            float gap = Mathf.Max(rig.JointGap(GhostLimbs.Hand(hand.Left)), rig.JointGap(GhostLimbs.UpperArm(hand.Left)));
            if (hand.Fighter != null && Bones.TryParse(hand.Held.name, out BoneId bone))
            {
                gap = Mathf.Max(gap, hand.Fighter.Rig.JointGap(bone));
                int parent = Bones.ParentIndex(bone);
                if (parent > 0) gap = Mathf.Max(gap, hand.Fighter.Rig.JointGap((BoneId)parent));
            }
            return gap > MaxArmGap;
        }

        void LetGo()
        {
            bool dropLeft = leftHand.Holding && !combat.Command.GrabLeft;
            bool dropRight = rightHand.Holding && !combat.Command.GrabRight;
            if ((!dropLeft && !dropRight) || IsThrowingItem) return;

            // Only the last hand throws. Letting go with one hand leaves a one-hand hold.
            HandState last = dropLeft ? leftHand : rightHand;
            bool empty = (!leftHand.Holding || dropLeft) && (!rightHand.Holding || dropRight);
            FighterCombat fighter = HeldFighter;
            Rigidbody prop = last.Static || last.Item is object ? null : last.Held;
            float amount = lift;
            if (dropLeft) Release(leftHand);
            if (dropRight) Release(rightHand);
            if (!empty) return;

            if (fighter != null) LaunchFighter(fighter, amount);
            else if (prop != null) LaunchProp(prop, amount);
        }

        void TickGrip(float dt)
        {
            if (!IsWrestling)
            {
                struggle = mash = 0f;
                grip = Mathf.Min(settings.MaxGrip, grip + settings.GripRegen * dt);
                return;
            }

            // A victim on its feet fights the grip by walking and by hitting buttons.
            FighterCombat victim = HeldFighter;
            float wanted = 0f;
            if (victim != null && victim.CanAct)
            {
                CombatCommand c = victim.Command;
                if (c.AnyStrike || c.Dodge || c.Jump) {
                    mash = Mathf.Min(1f, mash + 0.3f);
                    grip -= settings.MashGrip; // every press counts, so quick fingers get out
                }
                wanted = Mathf.Clamp01(0.4f * c.Move.magnitude + mash);
            }
            mash = Mathf.MoveTowards(mash, 0f, dt);
            struggle = Mathf.MoveTowards(struggle, wanted, 5f * dt);

            grip -= (settings.HoldDrain + settings.LiftDrain * lift + settings.StruggleDrain * struggle) * dt;
            combat.Health.Drain(settings.StaminaDrain * dt);
            if (grip > 0f) return;

            grip = 0f;
            leftHand.Lockout = rightHand.Lockout = settings.Lockout;
            FighterCombat dropped = lift > LiftedEnough ? liftedFighter : null;
            ReleaseAll();
            if (dropped != null) Accelerate(dropped.Rig, controller.Facing * 1.5f, Vector3.zero, ForceMode.VelocityChange); // falls in front
        }

        /// <summary>Runs after the base pose, only while the fighter can act.</summary>
        public void ApplyPose(float dt)
        {
            if (leftHand == null) return;
            bool free = !IsCarried && !combat.Strikes.IsAttacking && !combat.Health.IsDodging;
            Reach(leftHand, free && combat.Command.GrabLeft, dt);
            Reach(rightHand, free && combat.Command.GrabRight, dt);
            Vault(dt);
            if (PoseItem(dt) || !IsGrabbing) return;

            FighterCombat victim = HeldFighter;
            Rigidbody held = leftHand.Held != null ? leftHand.Held : rightHand.Held;
            controller.Stabilizer.HeldRoot = victim != null ? victim.transform : held != null ? held.transform : null;
            if (victim != null && victim.Grabs != null) victim.Grabs.heldSteps = 2;
            HoldFacing(victim, dt);
            Lift(dt);
            Climb();
            Tow(leftHand);
            Tow(rightHand);
            PoseHold(leftHand);
            PoseHold(rightHand);
        }

        // ------------------------------------------------------------------ reaching

        void Reach(HandState hand, bool wanted, float dt)
        {
            bool may = wanted && !hand.Holding && hand.Lockout <= 0f && (IsGrabbing || grip >= Mathf.Min(MinGripToGrab, settings.MaxGrip));
            if (!may)
            {
                hand.Reaching = false;
                hand.ReachTime = 0f;
                hand.Aim = null;
                hand.Item = hand.Holding ? hand.Item : null;
                return;
            }

            hand.Reaching = true;
            hand.ReachTime += dt;
            Vector3 shoulder = Shoulder(hand.Left);
            Vector3 mitten = GhostLimbs.HandPosition(rig, hand.Left);
            Boost(hand.Left, 2f);

            bool person = FindFighter(hand, shoulder, mitten, out Candidate goal, out bool touching);
            if (FindItem(hand, person ? FlatDistance(goal.Point) : float.MaxValue))
            {
                ReachItem(hand, shoulder, mitten);
                return;
            }
            if (!person && !FindSurface(shoulder, mitten, out goal, out touching))
            {
                // Nothing there: hold the arm out, ready to catch something.
                hand.Aim = null;
                GhostLimbs.ReachHand(rig, hand.Left, shoulder + controller.Facing * ArmReach, 0.9f);
                return;
            }

            hand.Aim = goal.Collider;
            if (touching)
            {
                Grip(hand, goal);
                return;
            }

            Vector3 toGoal = goal.Point + goal.Approach - mitten;
            GhostLimbs.ReachHand(rig, hand.Left, goal.Point + goal.Approach + toGoal.normalized * 0.05f, 1f);
            float bend = Mathf.Clamp01((shoulder.y - goal.Point.y - 0.25f) / 0.35f);
            if (bend > 0f) BendDown(bend);

            // The muscles alone are too slow. Pull the hand along and push the torso back by the same amount.
            Vector3 goalVelocity = goal.Body != null ? goal.Body.linearVelocity : Vector3.zero;
            Vector3 handVelocity = hand.Body.GetPointVelocity(mitten);
            Vector3 speed = goalVelocity + Vector3.ClampMagnitude(toGoal * 14f, settings.HandSpeed);
            Vector3 force = Vector3.ClampMagnitude((speed - handVelocity) * 30f, settings.HandForce);
            hand.Body.AddForceAtPosition(force, mitten);
            rig.Body(bend > 0f ? BoneId.Hips : BoneId.Chest).AddForce(-force);

            Lunge(goal, shoulder, bend);
        }

        /// <summary>Steps toward something just out of reach. The stick stays in charge while it is used.</summary>
        void Lunge(in Candidate goal, Vector3 shoulder, float bend)
        {
            if (!controller.IsGrounded || controller.Command.Move.sqrMagnitude > 0.01f || IsGrabbing) return;
            Vector3 to = goal.Point - shoulder;
            to.y = 0f;
            if (goal.Fighter == null) to = controller.Facing * Vector3.Dot(to, controller.Facing); // straight at a wall
            float missing = to.magnitude - Mathf.Lerp(ArmReach - 0.05f, 0.3f, bend);
            if (missing <= 0f) return;
            Vector3 direction = to.normalized;
            float speed = settings.LungeSpeed * Mathf.Clamp01(missing / 0.1f);
            if (Vector3.Dot(rig.CenterOfMassVelocity, direction) > speed) return;
            // Both hands may ask in the same step, so each gives half unless it reaches alone.
            float share = leftHand.Reaching && rightHand.Reaching && combat.Command.GrabLeft && combat.Command.GrabRight ? 0.5f : 1f;
            Accelerate(rig, direction * (BrakeGain * speed * share), Vector3.zero, ForceMode.Acceleration);
        }

        /// <summary>Folds the torso forward to reach things near the floor.</summary>
        void BendDown(float amount)
        {
            Pitch(BoneId.Spine, 40f * amount);
            Pitch(BoneId.Chest, 35f * amount);
            controller.Drives.Boost(BoneId.Spine, 1f + amount);
            controller.Drives.Boost(BoneId.Chest, 1f + amount);
            // The balance keeps hips and chest upright on average, so help the fold with an inner torque.
            Vector3 torque = Vector3.Cross(Vector3.up, controller.Facing) * (90f * amount);
            rig.Body(BoneId.Chest).AddTorque(torque);
            rig.Body(BoneId.Hips).AddTorque(-torque);
        }

        void Pitch(BoneId bone, float degrees)
        {
            Transform ghost = rig.Ghost(bone);
            ghost.localRotation = Quaternion.Slerp(ghost.localRotation, Quaternion.AngleAxis(degrees, Vector3.right), Mathf.Clamp01(degrees / 20f));
        }

        bool FindFighter(HandState hand, Vector3 shoulder, Vector3 mitten, out Candidate best, out bool touching)
        {
            best = default;
            touching = false;
            float bestScore = float.MaxValue, bestTouch = MittenRadius + settings.ContactGap;
            HandState otherHand = Hand(!hand.Left);
            Vector3 facing = controller.Facing;

            for (int f = 0; f < FighterCombat.All.Count; f++)
            {
                FighterCombat other = FighterCombat.All[f];
                if (other == combat || other.Grabs == null || other.Grabs.colliders == null) continue;
                Vector3 between = other.Rig.Body(BoneId.Chest).position - shoulder;
                if (between.sqrMagnitude > 4f) continue;
                bool downed = other.Controller.State == RagdollState.KO;
                float reach = settings.Reach + (downed ? 0.2f : 0f);

                for (int i = 0; i < Bones.Count; i++)
                {
                    Collider c = other.Grabs.colliders[i];
                    // Forearms only on a downed fighter: standing arms swing too much, and lifting by them twists both rigs.
                    if (c == null || !c.enabled || (!downed && (IsLeg((BoneId)i) || IsForearm((BoneId)i)))) continue;
                    Vector3 point = c.ClosestPoint(shoulder);
                    Vector3 to = point - shoulder;
                    float distance = to.magnitude;
                    to.y = 0f;
                    float angle = to.sqrMagnitude > 0.0025f ? Vector3.Angle(facing, to) : 0f;
                    if (distance > reach || angle > settings.Cone) continue;

                    float score = distance * (1f + angle / 90f) * Preference((BoneId)i, downed);
                    if (c == hand.Aim) score *= 0.8f; // no flickering between two bones
                    if (otherHand.Holding && otherHand.Fighter == other) score *= 0.6f;

                    // After a moment any part that the hand bumps into will do.
                    float gap = (c.ClosestPoint(mitten) - mitten).magnitude;
                    bool contact = gap < bestTouch && (hand.ReachTime > 0.25f || c == hand.Aim);
                    if (contact)
                    {
                        bestTouch = gap;
                        touching = true;
                        best = new Candidate { Collider = c, Body = other.Rig.Body((BoneId)i), Fighter = other, Point = c.ClosestPoint(mitten) };
                    }
                    else if (!touching && score < bestScore)
                    {
                        bestScore = score;
                        best = new Candidate { Collider = c, Body = other.Rig.Body((BoneId)i), Fighter = other, Point = point };
                    }
                }
            }
            return best.Fighter != null;
        }

        static bool IsForearm(BoneId bone) => bone == BoneId.LowerArm_L || bone == BoneId.LowerArm_R;

        /// <summary>Hips included: too low to hold on a standing fighter.</summary>
        static bool IsLeg(BoneId bone) => bone == BoneId.Hips || bone > BoneId.LowerArm_R;

        /// <summary>Lower = more attractive.</summary>
        static float Preference(BoneId bone, bool downed)
        {
            switch (bone)
            {
                case BoneId.Chest: return 1f;
                case BoneId.UpperArm_L:
                case BoneId.UpperArm_R: return 1.1f;
                case BoneId.Head: return 1.3f;
                case BoneId.Spine: return downed ? 1.05f : 1.4f;
                default: return downed ? 1.15f : 2f;
            }
        }

        /// <summary>Walls, ledges and props in front. Uses casts only, because mesh colliders have no closest point.</summary>
        bool FindSurface(Vector3 shoulder, Vector3 mitten, out Candidate found, out bool touching)
        {
            found = default;
            touching = false;
            Vector3 facing = controller.Facing;
            Vector3 point, approach = Vector3.zero;
            // The hands reach a little inward, so narrow things work too.
            shoulder += Vector3.ProjectOnPlane(rig.Body(BoneId.Chest).position - shoulder, Vector3.up) * 0.5f;

            bool wall = Physics.SphereCast(shoulder, 0.05f, facing, out RaycastHit hit, 0.75f, surfaceMask, QueryTriggerInteraction.Ignore)
                && !IsFighter(hit.rigidbody) && Mathf.Abs(hit.normal.y) < 0.5f;
            if (wall)
            {
                point = hit.point;
                // Prefer the top edge if a hand can reach it.
                Vector3 above = new Vector3(point.x, shoulder.y + ArmReach + 0.1f, point.z) + facing * 0.05f;
                if (hit.rigidbody == null && Physics.Raycast(above, Vector3.down, out RaycastHit edge, ArmReach + 0.3f, surfaceMask, QueryTriggerInteraction.Ignore)
                    && edge.normal.y > 0.7f && edge.rigidbody == null)
                {
                    hit = edge;
                    point.y = edge.point.y;
                    // From below, fold the arm up first, or the hand gets stuck under the edge.
                    approach = mitten.y < point.y - 0.07f ? Vector3.up * 0.14f - facing * 0.25f : Vector3.up * 0.06f - facing * 0.07f;
                }
            }
            else
            {
                Vector3 above = shoulder + facing * (ArmReach * 0.85f) + Vector3.up * 0.3f;
                if (!Physics.SphereCast(above, 0.08f, Vector3.down, out hit, 1.15f, surfaceMask, QueryTriggerInteraction.Ignore)
                    || IsFighter(hit.rigidbody)) return false;
                float overFloor = hit.point.y - (rig.Body(BoneId.Hips).position.y - rig.StandingHipsHeight);
                if (hit.rigidbody == null && overFloor < 0.45f) return false; // that is just the floor
                point = hit.point;
            }

            if (IsItem(hit.rigidbody)) return false; // only held by their handles, and splinters not at all
            found = new Candidate { Collider = hit.collider, Body = hit.rigidbody, Point = point, Approach = approach };
            touching = (point - mitten).magnitude < MittenRadius + settings.ContactGap + 0.04f;
            return true;
        }

        static bool IsFighter(Rigidbody body) => body != null && FighterCombat.TryIdentify(body, out _, out _);

        // ------------------------------------------------------------------ grip

        void Grip(HandState hand, in Candidate target)
        {
            if (!IsGrabbing) heldFacing = controller.Facing;
            hand.Reaching = false;
            hand.ReachTime = 0f;
            hand.Aim = null;
            hand.Holding = true;
            hand.Held = target.Body;
            hand.Static = target.Body == null;
            hand.HeldCollider = target.Collider;
            hand.Fighter = target.Fighter;
            hand.HeldLeg = target.Fighter != null && FighterCombat.TryIdentify(target.Body, out _, out BoneId bone) && IsLeg(bone);
            hand.Point = hand.Static ? target.Point : Quaternion.Inverse(target.Body.rotation) * (target.Point - target.Body.position);

            // Both anchors start at the same world point, so nothing snaps.
            ConfigurableJoint joint = hand.Body.gameObject.AddComponent<ConfigurableJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = target.Body;
            joint.anchor = Quaternion.Inverse(hand.Body.rotation) * (target.Point - hand.Body.position);
            joint.connectedAnchor = hand.Point;
            joint.linearLimit = new SoftJointLimit { limit = settings.Slack };
            joint.linearLimitSpring = new SoftJointLimitSpring { spring = settings.GripSpring, damper = settings.GripDamper };
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
            joint.enablePreprocessing = false;
            joint.enableCollision = true; // the explicit pair below decides, so the state is the same after the release
            joint.breakForce = settings.BreakForce;
            hand.Joint = joint;

            // The hand arrives fast. Stop it on the target, or it swings past before the joint can act.
            Vector3 surfaceSpeed = hand.Static ? Vector3.zero : hand.Held.GetPointVelocity(target.Point);
            hand.Body.angularVelocity = hand.Static ? Vector3.zero : hand.Held.angularVelocity;
            hand.Body.linearVelocity = surfaceSpeed + Vector3.Cross(hand.Body.angularVelocity, hand.Body.worldCenterOfMass - target.Point);

            if (!hand.Static)
            {
                IgnorePair(hand.Collider, hand.HeldCollider, true);
                hand.Held.WakeUp();
            }
            if (!hand.Static) CombatEvents.Grab(combat, hand.Held);
        }

        void Release(HandState hand)
        {
            if (!hand.Holding) return;
            if (hand.Joint != null)
            {
                // Destroy waits for the end of the frame; this lets go now.
                hand.Joint.xMotion = hand.Joint.yMotion = hand.Joint.zMotion = ConfigurableJointMotion.Free;
                Destroy(hand.Joint);
            }
            FighterCombat fighter = hand.Fighter;
            Collider collider = hand.HeldCollider;
            GrabbableItem item = hand.Item;
            bool passing = collider != null && (collider == passProp
                || (fighter != null && (passFighter == fighter || (fighter.Grabs != null && fighter.Grabs.passFighter == combat))));
            if (!hand.Static && !passing && item is null) IgnorePair(hand.Collider, collider, false);

            bool wasStatic = hand.Static;
            hand.Joint = null;
            hand.Holding = hand.Static = false;
            hand.Held = null;
            hand.HeldCollider = null;
            hand.Fighter = null;
            hand.Item = null;
            if (item != null && !HoldsItem(item)) item.Released();
            if (!IsGrabbing)
            {
                EndLift();
                controller.Stabilizer.HeldRoot = null;
            }
            if (!wasStatic) CombatEvents.GrabReleased(combat);
        }

        /// <summary>Opens both hands without throwing.</summary>
        public void ReleaseAll()
        {
            if (leftHand == null) return;
            leftHand.Reaching = rightHand.Reaching = false;
            Release(leftHand);
            Release(rightHand);
            if (combat != null && !combat.isActiveAndEnabled) EndPassThrough(); // nobody would restore it later
        }

        // ------------------------------------------------------------------ holding

        /// <summary>Holding on limits turning. A clinch faces the victim; a lift ignores a backward pull (suplex).</summary>
        void HoldFacing(FighterCombat victim, float dt)
        {
            Vector3 wanted = heldFacing;
            Vector3 move = combat.Command.Move;
            move.y = 0f;
            bool scenery = (leftHand.Holding && leftHand.Static) || (rightHand.Holding && rightHand.Static);
            if (lift > 0f || (victim == null && !scenery))
            {
                if (move.sqrMagnitude > 0.04f && Vector3.Dot(move.normalized, heldFacing) > -0.5f) wanted = move;
            }
            else if (victim != null)
            {
                wanted = victim.Rig.Body(BoneId.Chest).position - rig.Body(BoneId.Chest).position;
                wanted.y = 0f;
                if (wanted.sqrMagnitude < 0.04f) wanted = heldFacing;
            }
            float angle = Vector3.SignedAngle(heldFacing, wanted, Vector3.up);
            float turn = Mathf.Clamp(angle, -settings.HoldTurnSpeed * dt, settings.HoldTurnSpeed * dt);
            heldFacing = (Quaternion.AngleAxis(turn, Vector3.up) * heldFacing).normalized;
            controller.SetFacing(heldFacing);
        }

        /// <summary>
        /// A light forearm cannot pass on the pull between two heavy bodies without stretching. When the arm is
        /// nearly straight, this carries the load from torso to torso: equal and opposite, like a rope.
        /// </summary>
        void Tow(HandState hand)
        {
            if (!hand.Holding || lift > 0f) return;
            Vector3 rope = hand.Anchor - Shoulder(hand.Left);
            if (!hand.Static) rope.y *= 0.3f; // mostly horizontal, so nobody is pulled off the floor
            float length = rope.magnitude, stretch = length - TowLength;
            if (stretch <= 0f || length < 0.01f) return;
            rope /= length;

            FighterCombat fighter = hand.Fighter;
            float mine = rig.TotalMass, other = fighter != null ? fighter.Rig.TotalMass : hand.Static ? 0f : hand.Held.mass;
            Vector3 otherVelocity = fighter != null ? fighter.Rig.CenterOfMassVelocity : hand.Static ? Vector3.zero : hand.Held.linearVelocity;
            float reduced = hand.Static ? mine : mine * other / (mine + other);
            float speed = Vector3.Dot(otherVelocity - rig.CenterOfMassVelocity, rope);
            float force = Mathf.Clamp(reduced * (settings.TowStiffness * settings.TowStiffness * stretch + settings.TowStiffness * speed), 0f, settings.MaxTowForce);
            Accelerate(rig, rope * (force / mine), Vector3.zero, ForceMode.Acceleration);
            if (fighter != null) Accelerate(fighter.Rig, rope * (-force / other), Vector3.zero, ForceMode.Acceleration);
            else if (!hand.Static) hand.Held.AddForce(rope * -force);
        }

        void PoseHold(HandState hand)
        {
            if (!hand.Holding) return;
            Vector3 anchor = hand.Anchor;
            if (hand.Static || lift > 0f)
            {
                GhostLimbs.ReachHand(rig, hand.Left, anchor, 1f);
                Boost(hand.Left, 2f);
                return;
            }
            // Keep the victim at half an arm's length in front of the chest.
            Vector3 right = Vector3.Cross(Vector3.up, controller.Facing);
            Vector3 goal = Pivot + controller.Facing * 0.36f + right * (hand.Left ? -0.22f : 0.22f) + Vector3.down * 0.08f;
            GhostLimbs.ReachHand(rig, hand.Left, goal, 1f);
            Boost(hand.Left, 2f);
        }

        // ------------------------------------------------------------------ lifting

        void Lift(float dt)
        {
            FighterCombat fighter = HeldFighter;
            Rigidbody prop = fighter != null ? null : leftHand.Held != null ? leftHand.Held : rightHand.Held;
            bool nothing = fighter == null && prop == null;
            if (nothing || (lift > 0f && (fighter != liftedFighter || prop != liftedProp))) EndLift();
            if (nothing) return;

            bool wanted = combat.Command.Lift && !IsCarried && (lift > 0f || controller.IsGrounded);
            bool useLeft = leftHand.Holding && (fighter != null ? leftHand.Fighter == fighter : leftHand.Held == prop);
            bool useRight = rightHand.Holding && (fighter != null ? rightHand.Fighter == fighter : rightHand.Held == prop);
            float strength = useLeft && useRight ? 1f : settings.OneHandStrength;
            if (lift <= 0f && !wanted) return;

            Vector3 anchor = useLeft && useRight ? (leftHand.Anchor + rightHand.Anchor) * 0.5f : useLeft ? leftHand.Anchor : rightHand.Anchor;
            if (lift <= 0f) BeginLift(fighter, prop, useLeft ? leftHand : rightHand, anchor);
            lift = Mathf.MoveTowards(lift, wanted ? 1f : 0f, dt * Mathf.Sqrt(strength) / settings.LiftSeconds);
            if (lift <= 0f)
            {
                EndLift();
                return;
            }
            if (fighter != null) fighter.Grabs.carriedSteps = 2;

            Vector3 center = fighter != null ? fighter.Rig.CenterOfMass : prop.worldCenterOfMass;
            Vector3 velocity = fighter != null ? fighter.Rig.CenterOfMassVelocity : prop.linearVelocity;
            float mass = fighter != null ? fighter.Rig.TotalMass : prop.mass;

            // Up first, then in over the head. Goals are for the hands, and the body follows.
            float rise = Mathf.SmoothStep(0f, 1f, lift), inward = Mathf.SmoothStep(0f, 1f, (lift - 0.35f) / 0.65f);
            float top = ArmReach + MittenRadius, front = OverheadBack;
            if (inFront)
            {
                top = 0.32f;
                front = 0.38f;
            }
            Vector3 offset = controller.Facing * Mathf.Lerp(liftStart.x, front, inward) + Vector3.up * Mathf.Lerp(liftStart.y, top, rise);
            // A fighter held by its arm would swing around the grip, so its centre never strays far from the hands.
            Vector3 hang = center - anchor;
            hang = fighter != null
                ? Vector3.ClampMagnitude(new Vector3(hang.x, 0f, hang.z), 0.25f) + Vector3.up * Mathf.Min(hang.y, 0.2f)
                : controller.Facing * propHang.x + Vector3.up * propHang.y;
            Vector3 error = Pivot + Vector3.ClampMagnitude(offset, ArmReach + MittenRadius) + hang - center;

            const float omega = 14f;
            Rigidbody hips = rig.Body(BoneId.Hips);
            Vector3 accel = Vector3.ClampMagnitude(error * (omega * omega), 45f) - (velocity - hips.linearVelocity) * (1.7f * omega);
            Vector3 force = Vector3.ClampMagnitude((accel - Physics.gravity) * mass, settings.MaxLiftForce * strength);

            if (fighter != null) Accelerate(fighter.Rig, force / mass, CarrySpin(fighter, rise), ForceMode.Acceleration);
            else
            {
                prop.AddForce(force);
                prop.AddTorque(prop.angularVelocity * -8f, ForceMode.Acceleration);
            }
            hips.AddForce(-force); // the lifter feels the load
        }

        void BeginLift(FighterCombat fighter, Rigidbody prop, HandState hand, Vector3 anchor)
        {
            liftedFighter = fighter;
            liftedProp = prop;
            Vector3 from = anchor - Pivot;
            liftStart = new Vector2(Mathf.Clamp(Vector3.Dot(from, controller.Facing), 0.2f, 0.45f), from.y);
            if (fighter != null)
            {
                fighter.Grabs.ReleaseAll();
                Vector3 up = fighter.Rig.Body(BoneId.Chest).rotation * Vector3.up;
                headSign = up.y > 0.5f || Vector3.Dot(up, controller.Facing) < 0f ? -1f : 1f;
                BeginPassThrough(fighter, null);
            }
            else BeginPassThrough(null, hand.HeldCollider);
            // The hands sit 0.5 above the shoulders, only 0.04 above the head.
            Vector3 hang = prop != null ? prop.worldCenterOfMass - anchor : Vector3.zero;
            propHang = new Vector2(Vector3.Dot(hang, controller.Facing), hang.y);
            inFront = prop != null && hang.y < hand.HeldCollider.bounds.extents.y - 0.1f;
        }

        void EndLift()
        {
            lift = 0f;
            liftedFighter = null;
            liftedProp = null;
        }

        /// <summary>Turns the lifted body until it lies back over the lifter's head.</summary>
        Vector3 CarrySpin(FighterCombat fighter, float rise)
        {
            float tilt = (fighter.CanAct ? settings.CarryTilt : 90f) * rise * Mathf.Deg2Rad;
            Vector3 goalUp = controller.Facing * (headSign * Mathf.Sin(tilt)) + Vector3.up * Mathf.Cos(tilt);
            Rigidbody chest = fighter.Rig.Body(BoneId.Chest);
            Vector3 up = chest.rotation * Vector3.up;
            Vector3 axis = Vector3.Cross(up, goalUp);
            float sin = axis.magnitude;
            float angle = Mathf.Atan2(sin, Vector3.Dot(up, goalUp));
            axis = sin > 0.001f ? axis / sin : Vector3.zero;
            Vector3 spin = (chest.angularVelocity + fighter.Rig.Body(BoneId.Hips).angularVelocity) * 0.5f;
            const float omega = 16f;
            return Vector3.ClampMagnitude(axis * (angle * omega * omega) - spin * (1.6f * omega), 120f);
        }

        // ------------------------------------------------------------------ throwing

        void LaunchFighter(FighterCombat target, float amount)
        {
            if (target.Rig == null || !target.isActiveAndEnabled) return;
            Vector3 direction = LaunchDirection(out bool moving);
            if (amount < LiftedEnough)
            {
                if (!moving) return;
                Vector3 shove = direction * settings.ShoveImpulse;
                target.Controller.ApplyShove(shove);
                CombatEvents.Throw(new ThrowInfo { Thrower = combat, Target = target, Impulse = shove });
                return;
            }

            bool suplex = Vector3.Dot(direction, heldFacing) < -0.4f;
            float mass = target.Rig.TotalMass;
            Vector3 change = LaunchSpeed(direction, suplex, mass) * Mathf.Sqrt(target.Health.KnockbackScale) - target.Rig.CenterOfMassVelocity;
            target.Controller.TriggerKnockdown(); // lands limp
            Accelerate(target.Rig, change, Vector3.Cross(Vector3.up, direction) * 2f, ForceMode.VelocityChange);
            BeginPassThrough(target, null);
            if (suplex) controller.ApplyShove(direction * settings.SuplexTopple);
            CombatEvents.Throw(new ThrowInfo { Thrower = combat, Target = target, Impulse = change * mass, Suplex = suplex });
        }

        void LaunchProp(Rigidbody prop, float amount)
        {
            Vector3 direction = LaunchDirection(out bool moving);
            if (amount < LiftedEnough && !moving) return;
            float mass = prop.mass;
            Vector3 speed = amount < LiftedEnough
                ? direction * Mathf.Min(2f, settings.ShoveImpulse / mass)
                : LaunchSpeed(direction, false, mass);
            prop.AddForce(speed - prop.linearVelocity, ForceMode.VelocityChange);
        }

        Vector3 LaunchDirection(out bool moving)
        {
            Vector3 move = combat.Command.Move;
            move.y = 0f;
            moving = move.sqrMagnitude > 0.09f;
            return moving ? move.normalized : controller.Facing;
        }

        Vector3 LaunchSpeed(Vector3 direction, bool suplex, float mass)
        {
            Vector2 speed = suplex ? settings.SuplexSpeed : settings.ThrowSpeed;
            Vector3 own = rig.CenterOfMassVelocity;
            own.y = 0f;
            Vector3 launch = direction * speed.x + Vector3.up * speed.y + own * settings.Momentum;
            return Vector3.ClampMagnitude(launch, settings.MaxThrowImpulse / mass);
        }

        // ------------------------------------------------------------------ climbing

        /// <summary>Both hands on scenery plus Lift: pull up, and vault once the shoulders are over the edge.</summary>
        void Climb()
        {
            if (!combat.Command.Lift || !leftHand.Holding || !rightHand.Holding || !leftHand.Static || !rightHand.Static) return;
            Vector3 hold = (leftHand.Point + rightHand.Point) * 0.5f;
            Vector3 up = Vector3.up * 0.38f - controller.Facing * 0.2f;
            Vector3 error = hold + up - Pivot;
            Vector3 velocity = rig.CenterOfMassVelocity;
            controller.Drives.ScaleBody(1f, 0.3f, 0f); // the hips spring would hold the feet on the floor
            Accelerate(rig, Vector3.ClampMagnitude(error * 60f - velocity * 12f, 12f) - Physics.gravity, Vector3.zero, ForceMode.Acceleration);

            // Only an edge can be vaulted, not the middle of a wall.
            if (Pivot.y - hold.y < 0.27f || Physics.Raycast(Pivot, controller.Facing, 0.7f, surfaceMask, QueryTriggerInteraction.Ignore)) return;
            ReleaseAll();
            leftHand.Lockout = rightHand.Lockout = settings.Lockout;
            vaultLeft = 0.9f;
            vaultHeight = hold.y;
        }

        /// <summary>Straight up until the feet clear the edge, then a short push onto it.</summary>
        void Vault(float dt)
        {
            if (vaultLeft <= 0f) return;
            vaultLeft -= dt;
            float missing = vaultHeight + rig.StandingHipsHeight + 0.06f - rig.Body(BoneId.Hips).position.y;
            Vector3 velocity = rig.CenterOfMassVelocity;
            bool over = missing <= 0f;
            if (over) vaultLeft = Mathf.Min(vaultLeft, 0.3f);
            controller.Drives.ScaleBody(1f, 0f, over ? 1f : 0f);
            Vector3 wanted = over
                ? controller.Facing * 2f + Vector3.up * velocity.y
                : controller.Facing * 0.2f + Vector3.up * Mathf.Clamp(missing * 8f + 0.5f, 0f, 3f);
            Vector3 accel = Vector3.ClampMagnitude((wanted - velocity) * 15f, 30f);
            if (!over) accel -= Physics.gravity;
            Accelerate(rig, accel, Vector3.zero, ForceMode.Acceleration);
        }

        // ------------------------------------------------------------------ collisions between thrower and target

        void BeginPassThrough(FighterCombat fighter, Collider prop)
        {
            passTime = 0f;
            if (passFighter == fighter && passProp == prop) return;
            EndPassThrough();
            passFighter = fighter;
            passProp = prop;
            passBalls = BallsOn();
            SetPassThrough(true);
        }

        void TickPassThrough(float dt)
        {
            if (passFighter is null && passProp is null) return;
            if (passFighter == null && passProp == null) // destroyed
            {
                passFighter = null;
                passProp = null;
                return;
            }

            if (passFighter != null && !passFighter.isActiveAndEnabled)
            {
                EndPassThrough();
                return;
            }

            // Unity forgets ignored pairs when a collider is switched off, and helper balls come and go.
            bool balls = BallsOn();
            if (balls && !passBalls) SetPassThrough(true);
            passBalls = balls;

            if (lift > 0f) return;
            passTime += dt;
            if (passTime < 0.35f) return;
            Vector3 other = passFighter != null ? passFighter.Rig.CenterOfMass : passProp.bounds.center;
            float clear = passFighter != null ? 0.95f : 0.45f + passProp.bounds.extents.magnitude;
            if (passTime > 2.5f || (other - rig.CenterOfMass).sqrMagnitude > clear * clear) EndPassThrough();
        }

        bool BallsOn() => rig.HelperBall.enabled && (passFighter == null || passFighter.Rig.HelperBall.enabled);

        void EndPassThrough()
        {
            FighterCombat fighter = passFighter;
            bool shared = fighter != null && fighter.Grabs != null && fighter.Grabs.passFighter == combat;
            if (!shared) SetPassThrough(false);
            passFighter = null;
            passProp = null;

            // Grips that are still closed keep their own ignored pair.
            KeepGripPairs();
            if (fighter != null && fighter.Grabs != null) fighter.Grabs.KeepGripPairs();
        }

        void KeepGripPairs()
        {
            if (leftHand.Holding && !leftHand.Static && leftHand.Item is null) IgnorePair(leftHand.Collider, leftHand.HeldCollider, true);
            if (rightHand.Holding && !rightHand.Static && rightHand.Item is null) IgnorePair(rightHand.Collider, rightHand.HeldCollider, true);
        }

        void SetPassThrough(bool ignore)
        {
            for (int a = 0; a < colliders.Length; a++)
            {
                if (passProp != null) IgnorePair(colliders[a], passProp, ignore);
                if (passFighter == null || passFighter.Grabs == null) continue;
                Collider[] others = passFighter.Grabs.colliders;
                for (int b = 0; b < others.Length; b++) IgnorePair(colliders[a], others[b], ignore);
            }
        }

        static void IgnorePair(Collider a, Collider b, bool ignore)
        {
            if (a == null || b == null || !a.enabled || !b.enabled || !a.gameObject.activeInHierarchy || !b.gameObject.activeInHierarchy) return;
            Physics.IgnoreCollision(a, b, ignore);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Middle between the shoulders of an upright body. Steadier than the real chest.</summary>
        Vector3 Pivot => rig.Body(BoneId.Hips).position + Vector3.up * ShoulderHeight;

        Vector3 Shoulder(bool left)
        {
            Rigidbody chest = rig.Body(BoneId.Chest);
            return chest.position + chest.rotation * FighterRigDefinition.Get(GhostLimbs.UpperArm(left)).LocalPosition;
        }

        void Boost(bool left, float strength)
        {
            controller.Drives.Boost(GhostLimbs.UpperArm(left), strength);
            controller.Drives.Boost(GhostLimbs.Hand(left), strength);
        }

        /// <summary>Moves and turns a whole fighter as one solid object, so its joints feel nothing.</summary>
        static void Accelerate(RagdollRig body, Vector3 linear, Vector3 angular, ForceMode mode)
        {
            Vector3 center = body.CenterOfMass;
            Rigidbody[] parts = body.Bodies;
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].AddForce(linear + Vector3.Cross(angular, parts[i].worldCenterOfMass - center), mode);
                if (angular != Vector3.zero) parts[i].AddTorque(angular, mode);
            }
        }
    }
}
