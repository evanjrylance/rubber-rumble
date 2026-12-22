using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Hit test of a moving item. Small spheres fill the item's own colliders and are swept from their last to their
    /// current place, so neither a fast swing nor a fast throw can pass through a fighter. One hit per fighter and swing.
    /// </summary>
    public sealed class ItemHitbox
    {
        public struct Contact
        {
            public FighterCombat Target;
            public BoneId Bone;
            public Vector3 Point, Velocity;
            /// <summary>Closing speed, m/s.</summary>
            public float Speed;
        }

        const int MaxProbes = 24, MaxContacts = 4;
        const float Margin = 0.03f, Overlap = 0.65f; // together they cover the corners of a box

        static readonly RaycastHit[] Casts = new RaycastHit[32];
        static readonly Collider[] Overlaps = new Collider[32];

        readonly Vector3[] points = new Vector3[MaxProbes], last = new Vector3[MaxProbes], lastVelocity = new Vector3[MaxProbes];
        readonly float[] radii = new float[MaxProbes];
        readonly Contact[] contacts = new Contact[MaxContacts];
        readonly FighterCombat[] already = new FighterCombat[8];
        readonly Rigidbody body;
        int probes, contactCount, alreadyCount;
        FighterCombat owner;
        float minSpeed;

        public Contact this[int index] => contacts[index];

        public ItemHitbox(Rigidbody body, ItemSolid[] solids)
        {
            this.body = body;
            foreach (ItemSolid solid in solids) Fill(solid);
        }

        void Fill(in ItemSolid solid)
        {
            Vector3 half = solid.Capsule ? new Vector3(solid.Size.x, solid.Size.y * 0.5f, solid.Size.x) : solid.Size * 0.5f;
            float radius = Mathf.Clamp(Mathf.Min(half.x, Mathf.Min(half.y, half.z)), 0.05f, 0.1f);
            int nx = Count(half.x, radius), ny = Count(half.y, radius), nz = Count(half.z, radius);
            for (int x = 0; x < nx; x++)
                for (int y = 0; y < ny; y++)
                    for (int z = 0; z < nz; z++)
                    {
                        if (probes == MaxProbes) return;
                        points[probes] = solid.Center + new Vector3(Along(half.x, radius, x, nx), Along(half.y, radius, y, ny), Along(half.z, radius, z, nz));
                        radii[probes++] = radius + Margin;
                    }
        }

        static int Count(float half, float radius) => half < radius * 1.05f ? 1 : half < radius * 3f ? 2 : half < radius * 5f ? 3 : 5;

        static float Along(float half, float radius, int index, int count) =>
            count == 1 ? 0f : Mathf.Lerp(radius * Overlap - half, half - radius * Overlap, index / (count - 1f));

        /// <summary>Starts a swing or a flight. The owner is never hit, and slower contacts (m/s) do not count.</summary>
        public void Begin(FighterCombat by, float slowest)
        {
            minSpeed = slowest;
            owner = by;
            Array.Clear(already, 0, already.Length);
            alreadyCount = contactCount = 0;
            for (int i = 0; i < probes; i++)
            {
                last[i] = World(i);
                lastVelocity[i] = body.GetPointVelocity(last[i]);
            }
        }

        Vector3 World(int probe) => body.position + body.rotation * points[probe];

        /// <summary>Call once per physics step. Returns the number of fighters hit for the first time.</summary>
        public int Sweep()
        {
            contactCount = 0;
            for (int p = 0; p < probes; p++)
            {
                Vector3 from = last[p], to = World(p);
                // Contact may already have slowed the item down for a step or two, so the speed before that fades slowly.
                Vector3 velocity = body.GetPointVelocity(to);
                if (lastVelocity[p].sqrMagnitude > velocity.sqrMagnitude) velocity = lastVelocity[p];

                Vector3 path = to - from;
                float length = path.magnitude;
                if (length > 0.001f)
                {
                    int casts = Physics.SphereCastNonAlloc(from, radii[p], path / length, Casts, length, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < casts; i++) Consider(Casts[i].collider, to, velocity);
                }
                int overlaps = Physics.OverlapSphereNonAlloc(to, radii[p], Overlaps, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < overlaps; i++) Consider(Overlaps[i], to, velocity);
                last[p] = to;
                lastVelocity[p] = velocity * 0.75f;
            }
            for (int i = 0; i < contactCount; i++)
                if (alreadyCount < already.Length) already[alreadyCount++] = contacts[i].Target;
            return contactCount;
        }

        void Consider(Collider collider, Vector3 at, Vector3 velocity)
        {
            Rigidbody other = collider.attachedRigidbody;
            if (other == null || other == body || !HitboxDetector.Identify(other, owner, out FighterCombat target, out BoneId bone)) return;
            if (collider == target.Rig.HelperBall) return;
            for (int i = 0; i < alreadyCount; i++)
                if (ReferenceEquals(already[i], target)) return;

            float speed = velocity.magnitude;
            if (speed < minSpeed) return;
            speed = Vector3.Dot(velocity - target.Rig.CenterOfMassVelocity, velocity / speed);
            if (speed < minSpeed) return;

            // Touching several parts in one step counts as the weakest spot.
            int slot = 0;
            while (slot < contactCount && contacts[slot].Target != target) slot++;
            if (slot == MaxContacts) return;
            if (slot < contactCount && HitboxDetector.WeakPoint(contacts[slot].Bone) >= HitboxDetector.WeakPoint(bone)) return;
            if (slot == contactCount) contactCount++;
            contacts[slot] = new Contact { Target = target, Bone = bone, Point = collider.ClosestPoint(at), Velocity = velocity, Speed = speed };
        }
    }
}
