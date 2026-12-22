using UnityEngine;

namespace Brawler
{
    /// <summary>Where a held item should be: grip point from the middle between the shoulders, X = right, Z = forward.</summary>
    internal struct ItemPose
    {
        public Vector3 Grip;
        public Quaternion Rotation;

        public static ItemPose Blend(in ItemPose a, in ItemPose b, float t) =>
            new ItemPose { Grip = Vector3.Lerp(a.Grip, b.Grip, t), Rotation = Quaternion.Slerp(a.Rotation, b.Rotation, t) };

        /// <summary>Mirrored to the other side of the body.</summary>
        public ItemPose Mirrored() =>
            new ItemPose { Grip = new Vector3(-Grip.x, Grip.y, Grip.z), Rotation = new Quaternion(Rotation.x, -Rotation.y, -Rotation.z, Rotation.w) };
    }

    /// <summary>
    /// One swing of a held item: wind-up, the arc that can hit, recovery. It decides where the item should be and what
    /// it hits; GrabController moves the item there. StrikeController owns and ticks it.
    /// </summary>
    internal sealed class ItemSwing
    {
        enum Phase { None, WindUp, Active, Recovery }

        const float BackhandWindow = 0.45f;                    // a second quick swing this soon comes from the other side
        const float SidewaysFrom = 115f, SidewaysTo = -75f;    // degrees from straight ahead
        const float OverheadFrom = -50f, OverheadTo = 118f;    // degrees from straight up, forward
        const float GripRadius = 0.3f;                         // body axis to grip while swinging
        const float SlowestOverhead = 8.5f;                    // m/s, also for things that are otherwise only pushed
        const float QuickKnockback = 90f, HeavyKnockback = 165f;

        FighterCombat combat;
        ActiveRagdollController controller;
        RagdollRig rig;

        Phase phase;
        float time, rate = 1f, windUp, active, recovery;
        bool heavy, backhand, landed, hadLast;
        float sinceSwing = 10f;
        ItemSwingStyle style;
        GrabbableItem item;
        FighterCombat target;
        Vector3 facing;
        float carrySpeed, slope, swingSpeed;

        public bool IsActive => phase != Phase.None;
        public bool IsHitting => phase == Phase.Active;
        public bool IsRecovering => phase == Phase.Recovery;
        public float MoveScale => heavy ? 0.4f : 0.65f;
        /// <summary>During the arc the item needs a hard, exact push.</summary>
        public bool IsHard => phase == Phase.WindUp || (phase == Phase.Active && !landed);

        public void Init(FighterCombat c)
        {
            combat = c;
            controller = c.Controller;
            rig = c.Rig;
        }

        public bool WantsBackhand(GrabbableItem next, bool nextHeavy) =>
            !nextHeavy && next.Data.Style == ItemSwingStyle.Sideways && hadLast && !heavy && !backhand && sinceSwing < BackhandWindow;

        public void Start(GrabbableItem with, bool big, bool back, float speed)
        {
            item = with;
            heavy = big;
            backhand = back;
            hadLast = true;
            sinceSwing = 0f;
            ItemDataSO data = item.Data;
            style = heavy ? ItemSwingStyle.Overhead : data.Style;
            rate = speed;
            landed = false;
            windUp = data.WindUp * (heavy ? 1.75f : backhand ? 0.8f : 1f);
            recovery = data.Recovery * (heavy ? 1.6f : 1f);
            swingSpeed = heavy ? Mathf.Max(data.SwingSpeed * 1.1f, SlowestOverhead) : data.SwingSpeed;
            active = ArcLength(data) / swingSpeed;
            phase = Phase.WindUp;
            time = 0f;
            Aim();
        }

        /// <summary>How far the end of the item travels in one swing.</summary>
        float ArcLength(ItemDataSO data)
        {
            if (style == ItemSwingStyle.Bash) return 0.6f;
            float degrees = style == ItemSwingStyle.Sideways ? SidewaysFrom - SidewaysTo : OverheadTo - OverheadFrom;
            return degrees * Mathf.Deg2Rad * Mathf.Max(0.6f, data.Reach);
        }

        public void Stop()
        {
            phase = Phase.None;
            item = null;
            target = null;
        }

        void Aim()
        {
            facing = controller.Facing;
            float reach = item.Data.Reach;
            target = combat.FindTarget(reach + 0.9f, 65f);
            slope = -0.05f;
            carrySpeed = Mathf.Max(0f, Vector3.Dot(rig.CenterOfMassVelocity, facing));
            if (target == null) return;
            Vector3 to = target.Rig.Body(BoneId.Chest).worldCenterOfMass - rig.Body(BoneId.Chest).worldCenterOfMass;
            slope = Mathf.Clamp((to.y + 0.05f) / Mathf.Max(0.5f, new Vector2(to.x, to.z).magnitude), -0.5f, 0.5f);
            to.y = 0f;
            if (to.sqrMagnitude > 0.0025f) facing = Vector3.RotateTowards(facing, to.normalized, 60f * Mathf.Deg2Rad, 0f).normalized;
        }

        // ------------------------------------------------------------------ step

        public void Tick(float dt)
        {
            if (item == null || combat.Grabs.HeldItem != item)
            {
                combat.Strikes.Cancel();
                return;
            }
            time += dt * rate;
            sinceSwing = 0f;
            switch (phase)
            {
                case Phase.WindUp:
                    if (time < windUp) return;
                    time -= windUp;
                    phase = Phase.Active;
                    item.Hitbox.Begin(combat, style == ItemSwingStyle.Bash ? 0.5f : 1.2f); // a bash may start chest to chest
                    break;
                case Phase.Active:
                    int hits = item.Hitbox.Sweep();
                    for (int i = 0; i < hits && phase == Phase.Active && !item.IsBroken; i++) Land(item.Hitbox[i]);
                    if (phase != Phase.Active || time < active) return; // stopped by a listener, or the item broke
                    phase = Phase.Recovery;
                    time = 0f;
                    break;
                case Phase.Recovery:
                    if (time >= recovery) combat.Strikes.Cancel();
                    break;
            }
        }

        /// <summary>Runs while no swing is going on.</summary>
        public void Rest(float dt) => sinceSwing += dt;

        void Land(ItemHitbox.Contact contact)
        {
            landed = true;
            ItemDataSO data = item.Data;
            float reference = swingSpeed * (style == ItemSwingStyle.Sideways ? 0.55f : 0.65f); // most contacts are not at the very tip
            float factor = Mathf.Clamp(contact.Speed / reference, 0.65f, 1.25f);
            float damage = data.BaseDamage * (heavy ? data.HeavyScale : 1f) * factor * HitboxDetector.WeakPoint(contact.Bone);
            float impulse = Mathf.Min((heavy ? HeavyKnockback : QuickKnockback) * data.KnockbackMultiplier * factor, 340f);
            combat.Strikes.SwingLanded(item.LandHit(contact, combat, damage, impulse, heavy, false));
        }

        // ------------------------------------------------------------------ body

        public void ApplyPose(float dt)
        {
            if (target != null && !target.isActiveAndEnabled) target = null;
            controller.SetFacing(facing);
            bool leftSide = combat.Grabs.CarriesLeft != backhand;
            float amount = phase == Phase.WindUp ? -0.6f * Mathf.Clamp01(time / windUp)
                : phase == Phase.Active ? Mathf.Lerp(-0.6f, 1f, time / active) : 1f - Mathf.SmoothStep(0f, 1f, time / recovery);
            float twist = (style == ItemSwingStyle.Sideways ? 34f : 8f) * amount * (leftSide ? 1f : -1f);
            float lean = (style == ItemSwingStyle.Overhead ? 26f : 8f) * amount;
            Quaternion bend = Quaternion.Euler(lean * 0.5f, twist * 0.5f, 0f);
            rig.Ghost(BoneId.Spine).localRotation *= bend;
            rig.Ghost(BoneId.Chest).localRotation *= bend;
            rig.Ghost(BoneId.Head).localRotation *= Quaternion.Euler(-lean * 0.7f, -twist * 0.7f, 0f);
            if (phase == Phase.Recovery) return;
            controller.Drives.Boost(BoneId.Spine, 1.5f);
            controller.Drives.Boost(BoneId.Chest, 1.5f);
            StepIn(dt);
        }

        /// <summary>Small lunge that brings the target into reach.</summary>
        void StepIn(float dt)
        {
            if (!controller.IsGrounded || landed) return;
            float speed = carrySpeed * MoveScale;
            if (target != null)
            {
                Vector3 to = target.Rig.CenterOfMass - rig.CenterOfMass;
                to.y = 0f;
                float gap = Vector3.Dot(to, facing) - item.Data.Reach * 0.9f;
                float left = (phase == Phase.WindUp ? windUp - time + active * 0.5f : active * 0.6f - time) / rate;
                speed = Mathf.Max(speed, Mathf.Clamp(gap / Mathf.Max(left, 0.05f), 0f, 3.2f));
                if (style == ItemSwingStyle.Bash) speed = Mathf.Max(speed, 2.2f); // the whole body goes in
            }
            if (speed < 0.2f) return;
            controller.Drives.ScaleBody(1f, 0f); // steering would brake the lunge
            Vector3 velocity = rig.CenterOfMassVelocity;
            velocity.y = 0f;
            Vector3 push = Vector3.ClampMagnitude((facing * speed - velocity) * (0.5f / dt), 45f);
            for (int i = 0; i < Bones.Count; i++) rig.Bodies[i].AddForce(push, ForceMode.Acceleration);
        }

        // ------------------------------------------------------------------ the arc

        /// <summary>Goal for the end of this step. "Carry" is the pose of an idle item.</summary>
        public ItemPose PoseAt(float ahead, in ItemPose carry)
        {
            float t = time + ahead * rate;
            switch (phase)
            {
                case Phase.WindUp: return ItemPose.Blend(carry, Arc(0f), Mathf.SmoothStep(0f, 1f, t / windUp * 1.15f));
                case Phase.Active: return Arc(Mathf.Pow(Mathf.Clamp01(t / active), item.Data.Snap));
                default: return ItemPose.Blend(Arc(1f), carry, Mathf.SmoothStep(0f, 1f, t / recovery));
            }
        }

        /// <summary>0 = pulled back, 1 = followed through.</summary>
        ItemPose Arc(float s)
        {
            Vector3 grip, tip, face;
            if (style == ItemSwingStyle.Sideways)
            {
                float angle = Mathf.Lerp(SidewaysFrom, SidewaysTo, s) * Mathf.Deg2Rad;
                var around = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                grip = new Vector3(0.1f, -0.06f, 0.04f) + around * GripRadius;
                tip = around + Vector3.up * slope;
                face = new Vector3(-Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }
            else if (style == ItemSwingStyle.Overhead)
            {
                float angle = Mathf.Lerp(OverheadFrom, OverheadTo, s) * Mathf.Deg2Rad;
                tip = new Vector3(0f, Mathf.Cos(angle), Mathf.Sin(angle));
                if (!combat.Grabs.IsCarryCentred) tip.x = -0.22f * Mathf.Clamp01(tip.z); // from the shoulder toward the middle
                face = new Vector3(0f, -Mathf.Sin(angle), Mathf.Cos(angle));
                grip = new Vector3(combat.Grabs.IsCarryCentred ? 0f : 0.16f, 0.02f + 0.3f * tip.y, 0.1f + 0.29f * tip.z);
            }
            else
            {
                grip = new Vector3(combat.Grabs.IsCarryCentred ? 0f : 0.2f, -0.02f, Mathf.Lerp(0.16f, 0.5f, s));
                bool hangs = item.Data.Tip.y < 0f;
                tip = hangs ? Vector3.forward : new Vector3(0f, 1f, Mathf.Lerp(-0.25f, 0.45f, s));
                face = hangs ? Vector3.up : Vector3.forward;
            }
            var pose = new ItemPose { Grip = grip, Rotation = Turn(item.Data, tip, face) };
            return combat.Grabs.CarriesLeft != backhand ? pose.Mirrored() : pose;
        }

        /// <summary>Rotation that points the item's tip and face in the given directions.</summary>
        public static Quaternion Turn(ItemDataSO data, Vector3 tip, Vector3 face) =>
            Quaternion.LookRotation(Vector3.ProjectOnPlane(face, tip), tip) * Quaternion.Inverse(Quaternion.LookRotation(data.Face, data.Tip));
    }
}
