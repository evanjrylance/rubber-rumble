using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// The part of the hands that deals with items: picking up by the handles, carrying, moving a swing, throwing.
    /// The item is pushed to where it should be, the torso takes the opposite push, and the hands follow along.
    /// </summary>
    public partial class GrabController
    {
        const float ItemLockout = 0.3f;
        const float ItemReach = 1.15f;        // chest to handle, on the floor plan
        const float ItemReachUp = 0.7f;       // handles this far above the shoulders are out of reach
        const float ItemCone = 80f;           // degrees
        const float HopRange = 0.8f;          // from here on the item hops into the hand
        const float SnapRange = 0.12f;        // hand to handle, close enough to hold
        const float DropImpulse = 125f;       // a harder shove (N·s) knocks the item out of the hands
        const float ThrowWindUp = 0.15f, ThrowFollow = 0.2f;
        const float ThrowRange = 8f, ThrowCone = 35f;
        const float ItemSpring = 2600f, ItemDamper = 90f;
        const float CarryReach = 0.41f;       // the grip never goes further from the shoulder than this

        float throwTime = -1f, followLeft, liftBuffer;
        bool liftWasDown;
        bool shaken;                          // hit hard since the last step
        GrabbableItem passingItem;            // pulled, held or thrown lately: no floor to stand on
        ItemPose carryNow;                    // softened carry pose, so changes of grip do not jerk
        bool carryReady;

        /// <summary>The item in either hand, or null.</summary>
        public GrabbableItem HeldItem
        {
            get
            {
                if (leftHand == null) return null;
                GrabbableItem item = rightHand.Holding && rightHand.Item != null ? rightHand.Item : leftHand.Holding ? leftHand.Item : null;
                return item != null ? item : null;
            }
        }

        /// <summary>Both hands on the same item.</summary>
        public bool HoldsItemWithBothHands => HeldItem != null && leftHand.Holding && rightHand.Holding && leftHand.Item == rightHand.Item;
        /// <summary>Winding up for a throw.</summary>
        public bool IsThrowingItem => throwTime >= 0f;
        /// <summary>Somebody else has hands on this fighter.</summary>
        public bool IsHeld => heldSteps > 0 || carriedSteps > 0;

        /// <summary>The item is led by the left hand, so poses are mirrored.</summary>
        internal bool CarriesLeft
        {
            get
            {
                if (!leftHand.Holding || leftHand.Item == null) return false;
                if (!rightHand.Holding || rightHand.Item == null) return true;
                return leftHand.Item.Data.Grip != ItemGrip.Sides && leftHand.Handle == 0;
            }
        }

        /// <summary>One hand on each side, or both hands on one stick.</summary>
        internal bool IsCarryCentred => HoldsItemWithBothHands;

        bool HoldsItem(GrabbableItem item) =>
            (leftHand.Holding && leftHand.Item == item) || (rightHand.Holding && rightHand.Item == item);

        static bool IsItem(Rigidbody body) => body != null && (body.TryGetComponent(out GrabbableItem _) || body.TryGetComponent(out ItemDebris _));

        /// <summary>Lets go of one item without throwing it.</summary>
        internal void DropItem(GrabbableItem item)
        {
            if (leftHand == null) return;
            if (leftHand.Holding && leftHand.Item == item) Release(leftHand);
            if (rightHand.Holding && rightHand.Item == item) Release(rightHand);
            leftHand.Lockout = rightHand.Lockout = ItemLockout;
            throwTime = -1f;
        }

        void OnShoved(Vector3 impulse, BoneId bone) => shaken |= impulse.sqrMagnitude > DropImpulse * DropImpulse;

        // ------------------------------------------------------------------ every step

        void TickItem(float dt)
        {
            GrabbableItem item = HeldItem;
            bool pressed = combat.Command.Lift && !liftWasDown;
            liftWasDown = combat.Command.Lift;
            liftBuffer = pressed ? 0.15f : liftBuffer - dt;
            followLeft -= dt;
            if (!combat.Strikes.IsSwingingItem) combat.Strikes.Swing.Rest(dt);

            if (item == null)
            {
                throwTime = -1f;
                carryReady = shaken = false;
                return;
            }
            if (shaken || IsHeld || !combat.CanAct)
            {
                shaken = false;
                DropItem(item);
                leftHand.Lockout = rightHand.Lockout = settings.Lockout;
                return;
            }
            if (throwTime >= 0f)
            {
                throwTime += dt;
                if (controller.State == RagdollState.Staggered) throwTime = -1f;
                else if (throwTime >= ThrowWindUp) ThrowItem(item);
            }
            else if (liftBuffer > 0f && !combat.Strikes.IsAttacking && !combat.Health.IsDodging && controller.State != RagdollState.Staggered)
            {
                liftBuffer = 0f;
                throwTime = 0f;
                combat.Health.Drain(4f + item.Data.Mass);
            }
        }

        // ------------------------------------------------------------------ reaching

        float FlatDistance(Vector3 point)
        {
            Vector3 to = point - rig.Body(BoneId.Chest).position;
            to.y = 0f;
            return to.magnitude;
        }

        /// <summary>Picks the item for this hand: the one in the other hand, or the nearest in front that beats a fighter.</summary>
        bool FindItem(HandState hand, float fighterDistance)
        {
            HandState other = Hand(!hand.Left);
            GrabbableItem before = hand.Item;
            hand.Item = null;
            if (other.Holding)
            {
                if (other.Item == null) return false;
                hand.Item = other.Item;
                hand.Handle = 1 - other.Handle;
                return true;
            }

            Vector3 shoulder = Shoulder(hand.Left);
            float best = fighterDistance;
            for (int i = 0; i < GrabbableItem.All.Count; i++)
            {
                GrabbableItem item = GrabbableItem.All[i];
                if (!item.CanBeTakenBy(combat)) continue;
                int handle = HandleFor(item, hand.Left);
                Vector3 to = item.HandlePosition(handle) - rig.Body(BoneId.Chest).position;
                if (to.y > ItemReachUp + 0.2f || to.y < -1.3f) continue;
                to.y = 0f;
                float distance = to.magnitude;
                if (distance > ItemReach || (distance > 0.35f && Vector3.Angle(controller.Facing, to) > ItemCone)) continue;
                if (item == before || item == other.Item) distance *= 0.7f; // both hands stay with one item
                if (distance >= best || IsBehindWall(shoulder, item)) continue;
                best = distance;
                hand.Item = item;
                hand.Handle = handle;
            }
            return hand.Item != null;
        }

        static int HandleFor(GrabbableItem item, bool left) => item.Data.Grip == ItemGrip.Sides && left ? 1 : 0;

        bool IsBehindWall(Vector3 from, GrabbableItem item)
        {
            Vector3 to = item.GrabPoint + Vector3.up * 0.1f - from;
            return Physics.Raycast(from, to, to.magnitude, LayerMask.GetMask(ToyShapes.GroundLayer), QueryTriggerInteraction.Ignore);
        }

        /// <summary>The hand goes for the handle, and the last bit of the way the item hops toward the hand.</summary>
        void ReachItem(HandState hand, Vector3 shoulder, Vector3 mitten)
        {
            GrabbableItem item = hand.Item;
            hand.Aim = null;
            Vector3 handle = item.HandlePosition(hand.Handle);
            bool second = item.Holder == combat;
            Vector3 toHandle = handle - mitten;
            float gap = toHandle.magnitude;
            if (gap < SnapRange || (second && gap < 0.25f && hand.ReachTime > 0.4f))
            {
                GripItem(hand, item, mitten);
                return;
            }

            Vector3 goal = shoulder + Vector3.ClampMagnitude(handle - shoulder, ArmReach);
            GhostLimbs.ReachHand(rig, hand.Left, goal, 1f);
            float bend = second ? 0f : Mathf.Clamp01((shoulder.y - handle.y - 0.25f) / 0.35f);
            if (bend > 0f) BendDown(bend * 0.8f);
            Vector3 speed = item.Body.linearVelocity + Vector3.ClampMagnitude((goal - mitten) * 14f, settings.HandSpeed);
            Vector3 force = Vector3.ClampMagnitude((speed - hand.Body.GetPointVelocity(mitten)) * 30f, settings.HandForce);
            hand.Body.AddForceAtPosition(force, mitten);
            rig.Body(BoneId.Hips).AddForce(-force);
            if (second) return;

            Lunge(new Candidate { Point = handle, Body = item.Body, Fighter = null }, shoulder, bend);
            // Only one hand pulls, the right one when both want it.
            if (hand.ReachTime < 0.12f || gap > HopRange || (hand.Left && rightHand.Reaching && rightHand.Item == item)) return;
            item.PullTo(combat, hand.Handle, mitten, WorldRotation(Carry(item, hand.Left, false)));
            passingItem = item;
        }

        void GripItem(HandState hand, GrabbableItem item, Vector3 mitten)
        {
            hand.Reaching = false;
            hand.ReachTime = 0f;
            hand.Aim = null;
            hand.Holding = true;
            hand.Static = false;
            hand.HeldLeg = false;
            hand.Fighter = null;
            hand.Item = item;
            hand.Held = item.Body;
            hand.HeldCollider = item.GetComponent<Collider>();
            hand.Point = item.Data.Handles[hand.Handle].position;
            hand.Ease = 0f;
            if (item.Holder != combat)
            {
                item.Grabbed(combat);
                shaken = false;
                carryReady = false;
                followLeft = 0f;
            }

            ConfigurableJoint joint = hand.Body.gameObject.AddComponent<ConfigurableJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = item.Body;
            joint.anchor = Quaternion.Inverse(hand.Body.rotation) * (mitten - hand.Body.position);
            joint.connectedAnchor = hand.Point;
            joint.linearLimit = new SoftJointLimit { limit = settings.Slack };
            joint.linearLimitSpring = new SoftJointLimitSpring { spring = 1f, damper = 10f }; // Firm raises it
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
            joint.enablePreprocessing = false;
            joint.enableCollision = true; // the item itself ignores its holder
            hand.Joint = joint;
            CombatEvents.Grab(combat, item.Body);
        }

        /// <summary>Tightens a fresh grip softly. The second hand on a stick opens during a swing, because it cannot follow.</summary>
        void Firm(HandState hand, bool open, float dt)
        {
            if (!hand.Holding || hand.Joint == null) return;
            float before = hand.Ease;
            hand.Ease = open ? 0f : Mathf.MoveTowards(hand.Ease, 1f, 6f * dt);
            if (hand.Ease == before && before > 0f) return;
            ConfigurableJointMotion motion = open ? ConfigurableJointMotion.Free : ConfigurableJointMotion.Limited;
            if (hand.Joint.xMotion != motion) hand.Joint.xMotion = hand.Joint.yMotion = hand.Joint.zMotion = motion;
            float share = hand.Ease * hand.Ease;
            hand.Joint.linearLimitSpring = new SoftJointLimitSpring
            {
                spring = Mathf.Lerp(150f, ItemSpring, share), damper = Mathf.Lerp(20f, ItemDamper, share)
            };
        }

        // ------------------------------------------------------------------ carrying and swinging

        /// <summary>Moves the held item. False when there is none.</summary>
        bool PoseItem(float dt)
        {
            GrabbableItem item = HeldItem;
            if (item == null)
            {
                if (passingItem is object)
                {
                    if (passingItem == null || !passingItem.Passes(combat)) passingItem = null;
                    if (!IsGrabbing) controller.Stabilizer.HeldRoot = passingItem != null ? passingItem.transform : null;
                }
                if (followLeft > 0f) FollowThrough();
                return false;
            }
            passingItem = item;
            controller.Stabilizer.HeldRoot = item.transform;

            bool both = HoldsItemWithBothHands, mirrored = CarriesLeft;
            ItemSwing swing = combat.Strikes.Swing;
            bool hard = (swing.IsActive && swing.IsHard) || throwTime >= 0f;
            bool stick = item.Data.Grip != ItemGrip.Sides;
            Firm(leftHand, both && stick && (swing.IsActive || throwTime >= 0f) && leftHand.Handle != 0, dt);
            Firm(rightHand, both && stick && (swing.IsActive || throwTime >= 0f) && rightHand.Handle != 0, dt);

            // While the second hand is on its way, the item already comes to the middle.
            bool centred = both || (leftHand.Reaching && leftHand.Item == item) || (rightHand.Reaching && rightHand.Item == item);
            ItemPose carry = Carry(item, mirrored, centred);
            if (combat.Health.IsBlocking) carry.Grip += new Vector3(0f, 0.2f, 0.03f);
            carryNow = carryReady ? ItemPose.Blend(carryNow, carry, Mathf.Clamp01(10f * dt)) : carry;
            carryReady = true;
            ItemPose goal = throwTime >= 0f
                ? ItemPose.Blend(carryNow, ThrowPose(item, mirrored, both), Mathf.SmoothStep(0f, 1f, (throwTime + dt) / ThrowWindUp))
                : swing.IsActive ? swing.PoseAt(dt, carryNow) : carryNow;

            // The point of the item that sits in the hand, or between both hands of a two-sided grip.
            Vector3 local = stick || !centred || swing.IsActive ? LeadHand().Point : (item.Data.Handles[0].position + item.Data.Handles[1].position) * 0.5f;
            if (!stick && both) local = (leftHand.Point + rightHand.Point) * 0.5f;
            Quaternion rotation = WorldRotation(goal);
            Vector3 grip = Pivot + Quaternion.LookRotation(controller.Facing) * goal.Grip;
            // Never further than the arms can follow.
            for (int pass = 0; pass < 2; pass++)
            {
                grip += Missing(leftHand, grip, rotation, local, stick && both && leftHand.Handle != 0);
                grip += Missing(rightHand, grip, rotation, local, stick && both && rightHand.Handle != 0);
            }

            Vector3 own = rig.CenterOfMassVelocity;
            Vector3 force = hard
                ? item.Drive(local, grip, rotation, own, 0.7f / dt, 14f, Mathf.Min(item.Body.mass * 260f, 1000f))
                : item.Drive(local, grip, rotation, own, 13f, 5f, item.Body.mass * 80f + 40f);
            if (hard)
            {
                rig.Body(BoneId.Chest).AddForce(force * -0.5f);
                rig.Body(BoneId.Hips).AddForce(force * -0.5f);
            }
            else rig.Body(BoneId.Hips).AddForce(-force);

            FollowHandle(leftHand);
            FollowHandle(rightHand);
            return true;
        }

        HandState LeadHand()
        {
            if (!leftHand.Holding || leftHand.Item == null) return rightHand;
            if (!rightHand.Holding || rightHand.Item == null) return leftHand;
            return leftHand.Handle == 0 ? leftHand : rightHand;
        }

        Vector3 Missing(HandState hand, Vector3 grip, Quaternion rotation, Vector3 local, bool loose)
        {
            if (!hand.Holding || loose) return Vector3.zero;
            Vector3 stretch = grip + rotation * (hand.Point - local) - Shoulder(hand.Left);
            return Vector3.ClampMagnitude(stretch, CarryReach) - stretch;
        }

        void FollowHandle(HandState hand)
        {
            if (!hand.Holding) return;
            GhostLimbs.ReachHand(rig, hand.Left, hand.Anchor, 1f);
            Boost(hand.Left, 2f);
        }

        Quaternion WorldRotation(in ItemPose pose) => Quaternion.LookRotation(controller.Facing) * pose.Rotation;

        /// <summary>The ready pose in front of the body.</summary>
        static ItemPose Carry(GrabbableItem item, bool mirrored, bool both)
        {
            ItemDataSO data = item.Data;
            Vector3 grip, tip, face = Vector3.forward;
            if (data.Grip == ItemGrip.Sides)
            {
                grip = both ? new Vector3(0f, -0.14f, 0.32f) : new Vector3(0.24f, -0.14f, 0.32f);
                tip = Vector3.up;
            }
            else if (data.Grip == ItemGrip.Hang)
            {
                grip = both ? new Vector3(0.05f, -0.2f, 0.27f) : new Vector3(0.28f, -0.24f, 0.24f);
                tip = Vector3.down;
            }
            else if (both)
            {
                // Across the chest, like a bat before the pitch.
                grip = new Vector3(0.09f, -0.16f, 0.25f);
                tip = new Vector3(-0.5f, 0.8f, 0.25f);
            }
            else
            {
                grip = new Vector3(0.25f, -0.18f, 0.26f);
                tip = new Vector3(0.05f, 0.85f, 0.5f);
            }
            var pose = new ItemPose { Grip = grip, Rotation = ItemSwing.Turn(data, tip, face) };
            return mirrored ? pose.Mirrored() : pose;
        }

        // ------------------------------------------------------------------ throwing

        /// <summary>Over the shoulder, ready to be hurled.</summary>
        static ItemPose ThrowPose(GrabbableItem item, bool mirrored, bool both)
        {
            var pose = new ItemPose
            {
                Grip = new Vector3(both ? 0.03f : 0.2f, 0.24f, 0.06f),
                Rotation = ItemSwing.Turn(item.Data, new Vector3(0f, 0.75f, -0.5f), new Vector3(0f, 0.5f, 0.75f))
            };
            return mirrored ? pose.Mirrored() : pose;
        }

        void ThrowItem(GrabbableItem item)
        {
            Vector3 direction = LaunchDirection(out _);
            Vector3 from = item.Body.worldCenterOfMass;
            Vector3 velocity = AimThrow(from, item.Data.ThrowSpeed, ref direction);
            Vector3 spin = Vector3.Cross(Vector3.up, direction) * item.Data.ThrowSpin;
            controller.SetFacing(direction);

            Release(leftHand);
            Release(rightHand);
            leftHand.Lockout = rightHand.Lockout = ItemLockout;
            throwTime = -1f;
            followLeft = ThrowFollow;
            item.Launch(combat, velocity, spin);
            Accelerate(rig, -direction * (0.3f * item.Data.ThrowSpeed * item.Data.Mass / rig.TotalMass), Vector3.zero, ForceMode.VelocityChange);
        }

        /// <summary>A flat arc that arrives at the chest of the nearest fighter in the cone, or simply far away.</summary>
        Vector3 AimThrow(Vector3 from, float speed, ref Vector3 direction)
        {
            FighterCombat best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < FighterCombat.All.Count; i++)
            {
                FighterCombat other = FighterCombat.All[i];
                if (other == combat || other.Health == null || other.Health.IsKO) continue;
                Vector3 flat = other.Rig.Body(BoneId.Chest).position - from;
                flat.y = 0f;
                float distance = flat.magnitude, angle = Vector3.Angle(direction, flat);
                if (distance > ThrowRange || angle > ThrowCone) continue;
                float score = distance * (1f + angle / 30f);
                if (score >= bestScore) continue;
                bestScore = score;
                best = other;
            }
            if (best == null) return direction * speed + Vector3.up * 1.5f;

            Vector3 to = best.Rig.Body(BoneId.Chest).worldCenterOfMass - from;
            float time = Mathf.Max(0.05f, new Vector2(to.x, to.z).magnitude / speed);
            Vector3 lead = best.Rig.CenterOfMassVelocity * (time * 0.7f);
            lead.y = 0f;
            to += Vector3.ClampMagnitude(lead, 1.5f);
            float rise = to.y / time - 0.5f * Physics.gravity.y * time;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f) direction = to.normalized;
            return direction * speed + Vector3.up * Mathf.Clamp(rise, -5f, 5f);
        }

        /// <summary>The arms point after the thrown item for a moment.</summary>
        void FollowThrough()
        {
            float weight = Mathf.Clamp01(followLeft / ThrowFollow);
            for (int side = 0; side < 2; side++)
            {
                if (Hand(side == 0).Holding || Hand(side == 0).Reaching) continue;
                GhostLimbs.ReachHand(rig, side == 0, Shoulder(side == 0) + controller.Facing * ArmReach, weight);
                Boost(side == 0, 1f + weight);
            }
        }
    }
}
