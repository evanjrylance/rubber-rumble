using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// The three ropes of one side of the ring. They throw fast fighters back, can be climbed (they end below shoulder
    /// height) and snap after enough hard bounces. The ropes themselves are one small mesh that bends while something happens.
    /// </summary>
    public class RingRopes : BreakableBarrier
    {
        const int Ropes = 3, Rings = 13, Sides = 6;
        const float RopeRadius = 0.035f;

        float flex, flexSpeed, hitAt; // metres outward, m/s, -1..1 along the side
        float drop;                   // 0 = tight, 1 = both halves hang down
        float length;
        Mesh mesh;
        Vector3[] vertices, normals;
        bool still;

        internal void SetMesh(MeshFilter filter, float sideLength)
        {
            length = sideLength;
            mesh = BuildMesh();
            filter.sharedMesh = mesh;
            Shape();
        }

        protected override void Impact(FighterTrack track, Vector3 direction, float speed)
        {
            Vector3 along = transform.right;
            hitAt = Mathf.Clamp(Vector3.Dot(track.Chest - transform.position, along) / Mathf.Max(0.1f, box.size.x * 0.5f), -0.8f, 0.8f);
            flexSpeed = Vector3.Dot(direction, outward) * speed * 1.3f;
            still = false;
            Damage((speed - MinSpeed + 1f) * DamagePerSpeed, track.Chest);
            BlastZoneEliminator.HazardHit(track.Fighter);
            if (IsBroken)
            {
                CarryThrough(track.Fighter, direction, speed);
                return;
            }
            // Everything the ropes swallowed comes back, and a little more.
            float left = Mathf.Max(0f, Vector3.Dot(track.Velocity, direction));
            float bounce = Mathf.Clamp(track.Fighter.Rig.TotalMass * (left + speed + 0.8f), 130f, MaxShove);
            track.Fighter.Controller.ApplyShove(-direction * bounce + Vector3.up * (0.15f * bounce));
            GameEvents.ArenaCue("rope_bounce", track.Chest, Mathf.Clamp01(speed / 7f));
        }

        protected override void OnBroken() => still = false;

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (mesh != null) Destroy(mesh);
        }

        public override void Restore()
        {
            base.Restore();
            flex = flexSpeed = drop = 0f;
            still = false;
        }

        // ------------------------------------------------------------------ look

        void Update()
        {
            if (mesh == null || still) return;
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            if (dt <= 0f) return;
            flexSpeed += (-420f * flex - 7f * flexSpeed) * dt;
            flex = Mathf.Clamp(flex + flexSpeed * dt, -0.45f, 0.45f);
            drop = Mathf.MoveTowards(drop, IsBroken ? 1f : 0f, dt * 3f);
            still = Mathf.Abs(flex) < 0.002f && Mathf.Abs(flexSpeed) < 0.02f && drop == (IsBroken ? 1f : 0f);
            if (still) flex = flexSpeed = 0f;
            Shape();
        }

        static float HeightOf(int rope) => ArenaPlan.RopeTop * (0.38f + 0.29f * rope);

        /// <summary>Points in local space: X along the side, Y up from the canvas, Z outward.</summary>
        Vector3 PointOn(int rope, float u)
        {
            float x = (u - 0.5f) * length, y = HeightOf(rope);
            float side = u * 2f - 1f;
            float reach = side < hitAt ? (side + 1f) / (hitAt + 1f) : (1f - side) / (1f - hitAt); // 0 at the posts, 1 at the hit
            float bend = Mathf.Sin(reach * Mathf.PI * 0.5f);
            Vector3 tight = new Vector3(x, y - 0.02f * bend, flex * bend * (0.7f + 0.3f * rope));
            if (drop <= 0f) return tight;

            // Torn in the middle: each half hangs from its post and curls on the floor.
            float fromPost = Mathf.Min(u, 1f - u) * length;
            float hang = Mathf.Max(0.04f, y - fromPost);
            float rest = Mathf.Max(0f, fromPost - y);
            Vector3 torn = new Vector3((u < 0.5f ? -1f : 1f) * (length * 0.5f - rest * 0.6f - 0.04f * rope), hang, 0.1f + 0.35f * rest + 0.05f * rope);
            return Vector3.Lerp(tight, torn, drop * drop);
        }

        void Shape()
        {
            int v = 0;
            for (int rope = 0; rope < Ropes; rope++)
                for (int ring = 0; ring < Rings; ring++)
                {
                    float u = ring / (Rings - 1f);
                    Vector3 center = PointOn(rope, u);
                    Vector3 tangent = PointOn(rope, Mathf.Min(1f, u + 0.02f)) - PointOn(rope, Mathf.Max(0f, u - 0.02f));
                    Quaternion frame = tangent.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(tangent, Vector3.up) : Quaternion.identity;
                    for (int side = 0; side < Sides; side++)
                    {
                        float angle = side * Mathf.PI * 2f / Sides;
                        Vector3 normal = frame * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                        normals[v] = normal;
                        vertices[v++] = center + normal * RopeRadius;
                    }
                }
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
        }

        /// <summary>One submesh for the two lower ropes, one for the top rope.</summary>
        Mesh BuildMesh()
        {
            vertices = new Vector3[Ropes * Rings * Sides];
            normals = new Vector3[vertices.Length];
            var made = new Mesh { name = "Ring Ropes", vertices = vertices, normals = normals, subMeshCount = 2 };
            var low = new int[(Ropes - 1) * (Rings - 1) * Sides * 6];
            var top = new int[(Rings - 1) * Sides * 6];
            for (int rope = 0; rope < Ropes; rope++)
            {
                int[] target = rope == Ropes - 1 ? top : low;
                int at = rope == Ropes - 1 ? 0 : rope * top.Length;
                for (int ring = 0; ring < Rings - 1; ring++)
                    for (int side = 0; side < Sides; side++)
                    {
                        int a = (rope * Rings + ring) * Sides + side, b = (rope * Rings + ring) * Sides + (side + 1) % Sides;
                        target[at++] = a;
                        target[at++] = b;
                        target[at++] = a + Sides;
                        target[at++] = b;
                        target[at++] = b + Sides;
                        target[at++] = a + Sides;
                    }
            }
            made.SetTriangles(low, 0);
            made.SetTriangles(top, 1);
            made.MarkDynamic();
            return made;
        }
    }
}
