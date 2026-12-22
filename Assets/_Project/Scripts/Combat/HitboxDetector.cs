using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Finds what a striking limb touched between two physics steps and turns it into HitInfo.
    /// StrikeController calls it only during the active phase. One hit per strike and target.
    /// </summary>
    public sealed class HitboxDetector
    {
        const int MaxHits = 4;            // fighters hit in the same step
        const float PropShare = 0.35f;    // part of the knockback a loose prop receives
        const float PropMaxSpeed = 7f;    // light props do not fly faster than this
        const float MinSpeedFactor = 0.5f, MaxSpeedFactor = 2.6f;

        static readonly RaycastHit[] Casts = new RaycastHit[32];
        static readonly Collider[] Overlaps = new Collider[32];

        readonly HitInfo[] found = new HitInfo[MaxHits];
        readonly UnityEngine.Object[] alreadyHit = new UnityEngine.Object[16];
        readonly Vector3[] lastPosition = new Vector3[2], lastVelocity = new Vector3[2];
        int foundCount, alreadyCount;

        FighterCombat self;
        StrikeDataSO strike;
        bool left;

        public int EndCount => strike.Limb == StrikeLimb.BothFeet ? 2 : 1;
        public HitInfo this[int index] => found[index];

        public void Init(FighterCombat combat) => self = combat;

        /// <summary>Call when the active phase starts.</summary>
        public void Begin(StrikeDataSO data, bool leftSide)
        {
            strike = data;
            left = leftSide;
            Array.Clear(alreadyHit, 0, alreadyHit.Length);
            alreadyCount = foundCount = 0;
            for (int i = 0; i < EndCount; i++) Remember(i, EndPosition(i));
        }

        void Remember(int end, Vector3 position)
        {
            lastPosition[end] = position;
            lastVelocity[end] = Body(end).GetPointVelocity(position);
        }

        // ------------------------------------------------------------------ limb ends

        bool IsLeft(int end) => strike.Limb == StrikeLimb.BothFeet ? end == 0 : left;

        /// <summary>The body part that carries the hitbox.</summary>
        public Rigidbody Body(int end) => self.Rig.Body(LimbBone(strike.Limb, IsLeft(end)));

        public Vector3 EndPosition(int end) => EndPosition(self.Rig, strike.Limb, IsLeft(end));

        public static BoneId LimbBone(StrikeLimb limb, bool left)
        {
            switch (limb)
            {
                case StrikeLimb.Hand: return GhostLimbs.Hand(left);
                case StrikeLimb.Knee: return GhostLimbs.Thigh(left);
                case StrikeLimb.Head: return BoneId.Head;
                default: return GhostLimbs.Foot(left);
            }
        }

        public static Vector3 EndPosition(RagdollRig rig, StrikeLimb limb, bool left)
        {
            switch (limb)
            {
                case StrikeLimb.Hand: return GhostLimbs.HandPosition(rig, left);
                case StrikeLimb.Knee: return rig.Body(GhostLimbs.Foot(left)).position; // the shin starts at the knee
                case StrikeLimb.Head: return rig.Body(BoneId.Head).worldCenterOfMass;
                default: return GhostLimbs.FootPosition(rig, left);
            }
        }

        // ------------------------------------------------------------------ detection

        /// <summary>Sweeps every limb end from its previous to its current position. Returns the number of fighters hit.</summary>
        public int Sweep()
        {
            foundCount = 0;
            for (int end = 0; end < EndCount; end++)
            {
                Vector3 from = lastPosition[end], to = EndPosition(end);

                // Contact already slowed the limb down, so the faster of the last two steps is the real impact speed.
                Vector3 velocity = Body(end).GetPointVelocity(to);
                if (lastVelocity[end].sqrMagnitude > velocity.sqrMagnitude) velocity = lastVelocity[end];

                Vector3 path = to - from;
                float length = path.magnitude;
                if (length > 0.001f)
                {
                    int casts = Physics.SphereCastNonAlloc(from, strike.HitRadius, path / length, Casts, length,
                        ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < casts; i++) Consider(Casts[i].collider, to, velocity);
                }
                // A cast can miss what the limb already touches at the end of the step.
                int overlaps = Physics.OverlapSphereNonAlloc(to, strike.HitRadius, Overlaps, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < overlaps; i++) Consider(Overlaps[i], to, velocity);

                Remember(end, to);
            }

            for (int i = 0; i < foundCount; i++) MarkHit(found[i].Target);
            return foundCount;
        }

        void Consider(Collider collider, Vector3 end, Vector3 velocity)
        {
            Rigidbody body = collider.attachedRigidbody;
            if (body == null || self.Rig.Owns(body)) return;

            float speed = velocity.magnitude;
            if (speed < 0.1f) return;
            Vector3 direction = velocity / speed;
            Vector3 point = collider.ClosestPoint(end);
            if (Vector3.Dot(point - self.Rig.Body(BoneId.Hips).position, self.Controller.Facing) < 0f) return; // behind

            if (!Identify(body, self, out FighterCombat target, out BoneId bone))
            {
                PushProp(body, point, direction, speed);
                return;
            }
            // The helper ball is not part of the visible body.
            if (collider == target.Rig.HelperBall || WasHit(target)) return;

            speed = Vector3.Dot(velocity - target.Rig.CenterOfMassVelocity, direction);
            if (speed < strike.MinHitSpeed) return;

            // Touching several parts in one step counts as the weakest spot.
            float weakness = WeakPoint(bone);
            int slot = 0;
            while (slot < foundCount && found[slot].Target != target) slot++;
            if (slot == MaxHits || (slot < foundCount && WeakPoint(found[slot].Bone) >= weakness)) return;
            if (slot == foundCount) foundCount++;

            float factor = Mathf.Clamp(Mathf.Pow(speed / strike.ReferenceSpeed, strike.SpeedPower), MinSpeedFactor, MaxSpeedFactor);
            found[slot] = new HitInfo
            {
                Attacker = self, Target = target, Strike = strike, Bone = bone, Point = point,
                Direction = PushDirection(target, direction), Speed = speed,
                Damage = Mathf.Clamp(strike.BaseDamage * factor * strike.LimbMultiplier * weakness, strike.MinDamage, strike.MaxDamage),
                Impulse = strike.Knockback * Mathf.Clamp(speed / strike.ReferenceSpeed, 0.75f, 1.5f)
            };
        }

        public static float WeakPoint(BoneId bone)
        {
            switch (bone)
            {
                case BoneId.Head: return 1.5f;
                case BoneId.Hips: return 1.35f;
                case BoneId.Spine: return 1.2f;
                case BoneId.Chest: return 1f;
                default: return 0.8f;
            }
        }

        /// <summary>Half the way the limb moved, half away from the attacker, so a hook never pulls the target closer.</summary>
        Vector3 PushDirection(FighterCombat target, Vector3 swing)
        {
            Vector3 away = target.Rig.Body(BoneId.Chest).position - self.Rig.Body(BoneId.Chest).position;
            away.y = swing.y = 0f;
            Vector3 push = away.normalized + swing.normalized;
            if (push.sqrMagnitude < 0.01f) push = self.Controller.Facing;
            return (push.normalized + Vector3.up * strike.Lift).normalized;
        }

        void PushProp(Rigidbody prop, Vector3 point, Vector3 direction, float speed)
        {
            if (prop.isKinematic || speed < strike.MinHitSpeed || WasHit(prop)) return;
            MarkHit(prop);
            float impulse = Mathf.Min(strike.Knockback * PropShare, prop.mass * PropMaxSpeed);
            prop.AddForceAtPosition(direction * impulse, point, ForceMode.Impulse);
        }

        // ------------------------------------------------------------------ helpers

        bool WasHit(UnityEngine.Object thing)
        {
            for (int i = 0; i < alreadyCount; i++)
                if (ReferenceEquals(alreadyHit[i], thing)) return true;
            return false;
        }

        void MarkHit(UnityEngine.Object thing)
        {
            if (alreadyCount < alreadyHit.Length) alreadyHit[alreadyCount++] = thing;
        }

        /// <summary>Like FighterCombat.TryIdentify, but without reading names, which would allocate.</summary>
        internal static bool Identify(Rigidbody body, FighterCombat self, out FighterCombat owner, out BoneId bone)
        {
            for (int f = 0; f < FighterCombat.All.Count; f++)
            {
                owner = FighterCombat.All[f];
                if (owner == self || owner.Controller == null || owner.Rig == null || owner.Health == null) continue;
                Rigidbody[] bodies = owner.Rig.Bodies;
                for (int i = 0; i < bodies.Length; i++)
                    if (bodies[i] == body)
                    {
                        bone = (BoneId)i;
                        return true;
                    }
            }
            owner = null;
            bone = BoneId.Hips;
            return false;
        }
    }
}
