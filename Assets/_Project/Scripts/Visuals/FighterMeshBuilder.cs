using System;
using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Generates the placeholder fighter: one seamless body skinned to the 12 physics bones, plus face meshes.
    /// The body is surface nets over a smooth union of simple shapes. It is meshed with the arms swung out, so
    /// arms and torso never fuse, then the skinning is inverted to return it to the arms-down rest pose.
    /// </summary>
    public static class FighterMeshBuilder
    {
        /// <summary>Plain arrays, so the generator can also be tested outside the editor.</summary>
        public sealed class MeshData
        {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Vector4[] Tangents;
            public Vector2[] Uvs;
            public BoneWeight[] Weights;
            /// <summary>Body: [0] skin, [1] mittens, boots and comb. Eyes: [0] white, [1] dark.</summary>
            public int[][] Triangles;
        }

        const float Voxel = 0.0235f;
        const float ArmSpreadDegrees = 42f;
        const float GrainTilesPerMetre = 7f;
        /// <summary>Colour border height above the cuff centre, in cuff radii. Just past the cuff, where the limb is straight.</summary>
        const float CuffBorder = 1.3f;

        static readonly Vector3 GridMin = new Vector3(-0.86f, -0.05f, -0.27f);
        static readonly Vector3 GridMax = new Vector3(0.86f, 1.56f, 0.29f);

        static readonly float SpreadSin = Mathf.Sin(ArmSpreadDegrees * Mathf.Deg2Rad);
        static readonly float SpreadCos = Mathf.Cos(ArmSpreadDegrees * Mathf.Deg2Rad);

        // ---------------------------------------------------------------- Shapes

        struct Shape
        {
            public bool IsBox;
            public Vector3 A;          // capsule start, or box centre
            public Vector3 B;          // capsule start-to-end, or box half size without the rounding
            public float InvLengthSq;
            public float R0, R1;       // capsule end radii, or R0 = box rounding
            public float Blend;        // smooth union width in metres
        }

        struct Ring { public Vector3 Center, Axis; public float Major, Minor; }

        /// <summary>Weighting line for one bone. Points nearest to a line belong mostly to that bone.</summary>
        struct BoneLine { public Vector3 A, B; public float Radius; }

        // The body is symmetric, so limbs are described once for the +X side and sampled with |x|.
        static readonly Vector3 Shoulder, Elbow, Hip, Knee, HeadJoint;
        static readonly Shape[] Torso, Arm, Leg;
        const int CombShapes = 3; // the last entries of Torso
        static bool withComb = true;
        static readonly Ring ArmCuff, LegCuff;
        static readonly BoneLine[] Lines = new BoneLine[Bones.Count];

        static FighterMeshBuilder()
        {
            Vector3 hips = FighterRigDefinition.RestPosition(BoneId.Hips);
            Vector3 spine = FighterRigDefinition.RestPosition(BoneId.Spine);
            Vector3 chest = FighterRigDefinition.RestPosition(BoneId.Chest);
            HeadJoint = FighterRigDefinition.RestPosition(BoneId.Head);
            Shoulder = FighterRigDefinition.RestPosition(BoneId.UpperArm_R);
            Elbow = FighterRigDefinition.RestPosition(BoneId.LowerArm_R);
            Hip = FighterRigDefinition.RestPosition(BoneId.Thigh_R);
            Knee = FighterRigDefinition.RestPosition(BoneId.Shin_R);

            Torso = new[]
            {
                Capsule(hips + V(-0.07f, 0.02f, 0f), hips + V(0.07f, 0.02f, 0f), 0.160f, 0.160f, 0.05f),
                Capsule(spine + V(-0.055f, 0.05f, 0.032f), spine + V(0.055f, 0.05f, 0.032f), 0.187f, 0.187f, 0.06f), // belly
                Capsule(chest + V(-0.105f, 0.09f, 0f), chest + V(0.105f, 0.09f, 0f), 0.158f, 0.158f, 0.08f),
                Capsule(chest + V(-0.215f, 0.155f, 0f), chest + V(0.215f, 0.155f, 0f), 0.092f, 0.092f, 0.07f),     // shoulders
                Box(HeadJoint + V(0f, 0.195f, 0.005f), V(0.232f, 0.185f, 0.190f), 0.155f, 0.045f),                 // loaf head
                Capsule(HeadJoint + V(-0.125f, 0.110f, 0.055f), HeadJoint + V(0.125f, 0.110f, 0.055f), 0.120f, 0.120f, 0.05f), // jowls
                // Three-lobed dough comb, the silhouette's signature: tall in front, tapering backwards.
                Capsule(HeadJoint + V(0f, 0.35f, 0.075f), HeadJoint + V(0f, 0.415f, 0.112f), 0.062f, 0.067f, 0.025f),
                Capsule(HeadJoint + V(0f, 0.35f, -0.015f), HeadJoint + V(0f, 0.405f, -0.005f), 0.056f, 0.059f, 0.022f),
                Capsule(HeadJoint + V(0f, 0.32f, -0.095f), HeadJoint + V(0f, 0.365f, -0.110f), 0.048f, 0.049f, 0.022f)
            };

            Vector3 wrist = Elbow + V(0f, -0.115f, 0f);
            Arm = new[]
            {
                SpreadCapsule(Shoulder + V(0f, -0.025f, 0f), Elbow, 0.078f, 0.071f, 0.05f),
                SpreadCapsule(Elbow, wrist, 0.074f, 0.066f, 0.04f),
                SpreadCapsule(Elbow + V(-0.004f, -0.185f, 0.006f), Elbow + V(-0.004f, -0.225f, 0.010f), 0.090f, 0.098f, 0.02f), // mitten
                SpreadCapsule(Elbow + V(-0.030f, -0.165f, 0.055f), Elbow + V(-0.040f, -0.215f, 0.098f), 0.036f, 0.033f, 0.022f) // thumb
            };
            ArmCuff = new Ring { Center = Spread(wrist), Axis = SpreadDirection(Vector3.down), Major = 0.060f, Minor = 0.032f };

            Vector3 ankle = Knee + V(0f, -0.09f, 0.004f);
            Leg = new[]
            {
                Capsule(Hip, Knee, 0.108f, 0.088f, 0.05f),
                Capsule(Knee, ankle, 0.088f, 0.084f, 0.04f),
                Box(Knee + V(0.008f, -0.180f, 0.050f), V(0.092f, 0.070f, 0.132f), 0.066f, 0.035f) // boot, sole at y = 0
            };
            LegCuff = new Ring { Center = ankle + V(0f, 0.015f, 0f), Axis = Vector3.up, Major = 0.072f, Minor = 0.034f };

            Line(BoneId.Hips, hips + V(-0.07f, 0f, 0f), hips + V(0.07f, 0f, 0f), 0.13f);
            Line(BoneId.Spine, spine + V(-0.06f, 0.055f, 0f), spine + V(0.06f, 0.055f, 0f), 0.13f);
            Line(BoneId.Chest, chest + V(-0.17f, 0.13f, 0f), chest + V(0.17f, 0.13f, 0f), 0.13f);
            Line(BoneId.Head, HeadJoint + V(0f, 0.12f, 0f), HeadJoint + V(0f, 0.42f, 0f), 0.17f);
            Line(BoneId.UpperArm_R, Spread(Shoulder + V(0f, -0.045f, 0f)), Spread(Elbow), 0.08f);
            Line(BoneId.LowerArm_R, Spread(Elbow), Spread(Elbow + V(0f, -0.24f, 0f)), 0.08f);
            Line(BoneId.Thigh_R, Hip + V(0f, -0.07f, 0f), Knee, 0.09f);
            Line(BoneId.Shin_R, Knee, Knee + V(0f, -0.2f, 0f), 0.09f);
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        static Shape Capsule(Vector3 a, Vector3 b, float r0, float r1, float blend) =>
            new Shape { A = a, B = b - a, InvLengthSq = 1f / (b - a).sqrMagnitude, R0 = r0, R1 = r1, Blend = blend };

        static Shape SpreadCapsule(Vector3 a, Vector3 b, float r0, float r1, float blend) =>
            Capsule(Spread(a), Spread(b), r0, r1, blend);

        static Shape Box(Vector3 center, Vector3 halfSize, float rounding, float blend) =>
            new Shape { IsBox = true, A = center, B = halfSize - Vector3.one * rounding, R0 = rounding, Blend = blend };

        static void Line(BoneId bone, Vector3 a, Vector3 b, float radius) =>
            Lines[(int)bone] = new BoneLine { A = a, B = b, Radius = radius };

        static Vector3 SpreadDirection(Vector3 d) =>
            new Vector3(d.x * SpreadCos - d.y * SpreadSin, d.x * SpreadSin + d.y * SpreadCos, d.z);

        static Vector3 Spread(Vector3 p) => Shoulder + SpreadDirection(p - Shoulder);

        // ---------------------------------------------------------------- Distance field

        static float Union(float a, float b, float k)
        {
            float h = k - Math.Abs(a - b);
            float m = a < b ? a : b;
            return h > 0f ? m - h * h / (4f * k) : m;
        }

        static float Distance(in Shape s, float x, float y, float z)
        {
            x -= s.A.x; y -= s.A.y; z -= s.A.z;
            if (s.IsBox)
            {
                x = Math.Abs(x) - s.B.x; y = Math.Abs(y) - s.B.y; z = Math.Abs(z) - s.B.z;
                float inside = Math.Min(Math.Max(x, Math.Max(y, z)), 0f);
                x = Math.Max(x, 0f); y = Math.Max(y, 0f); z = Math.Max(z, 0f);
                return MathF.Sqrt(x * x + y * y + z * z) + inside - s.R0;
            }
            float t = (x * s.B.x + y * s.B.y + z * s.B.z) * s.InvLengthSq;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            x -= s.B.x * t; y -= s.B.y * t; z -= s.B.z * t;
            return MathF.Sqrt(x * x + y * y + z * z) - (s.R0 + (s.R1 - s.R0) * t);
        }

        static float Distance(in Ring r, float x, float y, float z)
        {
            x -= r.Center.x; y -= r.Center.y; z -= r.Center.z;
            float along = x * r.Axis.x + y * r.Axis.y + z * r.Axis.z;
            float radial = MathF.Sqrt(Math.Max(x * x + y * y + z * z - along * along, 0f)) - r.Major;
            return MathF.Sqrt(radial * radial + along * along) - r.Minor;
        }

        static float Chain(Shape[] shapes, int count, float x, float y, float z)
        {
            float d = Distance(shapes[0], x, y, z);
            for (int i = 1; i < count; i++) d = Union(d, Distance(shapes[i], x, y, z), shapes[i].Blend);
            return d;
        }

        /// <summary>Signed distance to the arms-out body, relative to the fighter root.</summary>
        static float Body(float x, float y, float z)
        {
            float d = Chain(Torso, withComb ? Torso.Length : Torso.Length - CombShapes, x, y, z);
            float ax = Math.Abs(x);
            if (ax > 0.15f) d = Union(d, Union(Chain(Arm, Arm.Length, ax, y, z), Distance(ArmCuff, ax, y, z), 0.022f), 0.07f);
            if (y < 0.75f)
            {
                // The blend fades down the leg so the inner thighs stay separate.
                float k = Mathf.Lerp(0.012f, 0.06f, (y - 0.30f) / 0.14f);
                d = Union(d, Union(Chain(Leg, Leg.Length, ax, y, z), Distance(LegCuff, ax, y, z), 0.022f), k);
            }
            return d;
        }

        static Vector3 Gradient(Vector3 p)
        {
            const float e = 0.002f; // tetrahedron differences: four samples instead of six
            float a = Body(p.x + e, p.y - e, p.z - e), b = Body(p.x - e, p.y - e, p.z + e);
            float c = Body(p.x - e, p.y + e, p.z - e), d = Body(p.x + e, p.y + e, p.z + e);
            return new Vector3(a - b - c + d, -a - b + c + d, -a + b - c + d).normalized;
        }

        // ---------------------------------------------------------------- Body

        static readonly MeshData[] bodyData = new MeshData[2]; // [0] with comb, [1] without

        /// <param name="comb">False leaves the three-lobed comb off, for characters with a hat or hair.</param>
        public static MeshData GetBodyData(bool comb = true)
        {
            ref MeshData data = ref bodyData[comb ? 0 : 1];
            if (data != null) return data;
            withComb = comb;
            data = BuildBody();
            withComb = true;
            return data;
        }

        static MeshData BuildBody()
        {
            var points = new List<Vector3>(8000);
            var quads = new List<int>(32000);
            SurfaceNets(points, quads);

            int count = points.Count;
            for (int i = 0; i < count; i++)
                for (int pass = 0; pass < 2; pass++)
                    points[i] -= Gradient(points[i]) * Body(points[i].x, points[i].y, points[i].z);

            Relax(points, quads);
            var accent = SnapAccentBorders(points, quads);
            var normals = new Vector3[count];
            var weights = new BoneWeight[count];
            var armWeight = new float[count];
            for (int i = 0; i < count; i++)
            {
                normals[i] = Gradient(points[i]);
                weights[i] = Skin(points[i], out armWeight[i]);
            }
            return Assemble(points, normals, weights, armWeight, accent, quads);
        }

        /// <summary>Naive surface nets: one vertex per surface cell, one quad per crossing grid edge.</summary>
        static void SurfaceNets(List<Vector3> points, List<int> quads)
        {
            int nx = (int)((GridMax.x - GridMin.x) / Voxel) + 2;
            int ny = (int)((GridMax.y - GridMin.y) / Voxel) + 2;
            int nz = (int)((GridMax.z - GridMin.z) / Voxel) + 2;
            var field = new float[nx * ny * nz];

            // The distance field also says how many samples are certain to miss the surface, so skip those.
            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                {
                    int row = (z * ny + y) * nx;
                    for (int x = 0; x < nx;)
                    {
                        float d = Body(GridMin.x + x * Voxel, GridMin.y + y * Voxel, GridMin.z + z * Voxel);
                        int run = Math.Max(1, (int)(Math.Abs(d) * 0.85f / Voxel - 1f));
                        for (int end = Math.Min(nx, x + run); x < end; x++) field[row + x] = d;
                    }
                }

            var cell = new int[field.Length];
            int[] step = { 1, nx, nx * ny };
            var corner = new float[8];
            for (int z = 0; z < nz - 1; z++)
                for (int y = 0; y < ny - 1; y++)
                    for (int x = 0; x < nx - 1; x++)
                    {
                        int index = (z * ny + y) * nx + x;
                        int inside = 0;
                        for (int c = 0; c < 8; c++)
                        {
                            corner[c] = field[index + (c & 1) + ((c >> 1) & 1) * step[1] + (c >> 2) * step[2]];
                            if (corner[c] < 0f) inside++;
                        }
                        if (inside == 0 || inside == 8) continue;

                        Vector3 sum = Vector3.zero;
                        int crossings = 0;
                        for (int a = 0; a < 8; a++)
                            for (int axis = 0; axis < 3; axis++)
                            {
                                int b = a | (1 << axis);
                                if (b == a || corner[a] < 0f == corner[b] < 0f) continue;
                                var p = new Vector3(a & 1, (a >> 1) & 1, a >> 2);
                                p[axis] = corner[a] / (corner[a] - corner[b]);
                                sum += p;
                                crossings++;
                            }
                        cell[index] = points.Count;
                        points.Add(GridMin + (new Vector3(x, y, z) + sum / crossings) * Voxel);

                        // Emit the three quads around this cell's minimum corner. Neighbours already exist.
                        for (int axis = 0; axis < 3; axis++)
                        {
                            bool startInside = corner[0] < 0f;
                            if (startInside == corner[1 << axis] < 0f) continue;
                            int u = step[(axis + 1) % 3], v = step[(axis + 2) % 3];
                            quads.Add(cell[index]);
                            quads.Add(cell[startInside ? index - u : index - v]);
                            quads.Add(cell[index - u - v]);
                            quads.Add(cell[startInside ? index - v : index - u]);
                        }
                    }
        }

        /// <summary>One tangential smoothing step: evens out triangle sizes without shrinking the shape.</summary>
        static void Relax(List<Vector3> points, List<int> quads)
        {
            var sum = new Vector3[points.Count];
            var count = new int[points.Count];
            for (int q = 0; q < quads.Count; q += 4)
                for (int e = 0; e < 4; e++)
                {
                    int a = quads[q + e], b = quads[q + (e + 1) % 4];
                    sum[a] += points[b]; sum[b] += points[a];
                    count[a]++; count[b]++;
                }
            for (int i = 0; i < sum.Length; i++)
            {
                Vector3 p = Vector3.Lerp(points[i], sum[i] / count[i], 0.6f);
                points[i] = p - Gradient(p) * Body(p.x, p.y, p.z);
            }
        }

        /// <summary>Positive on mittens, boots and comb, negative elsewhere, zero exactly on the colour border.</summary>
        static float AccentSide(Vector3 p, out Vector3 direction)
        {
            float ax = Math.Abs(p.x);
            Vector3 arm = ArmCuff.Axis;
            float hand = (ax - ArmCuff.Center.x) * arm.x + (p.y - ArmCuff.Center.y) * arm.y + ArmCuff.Minor * CuffBorder;
            if (ax > Shoulder.x && p.y > Knee.y)
            {
                direction = new Vector3(p.x < 0f ? -arm.x : arm.x, arm.y, 0f);
                return hand;
            }
            if (p.y > HeadJoint.y)
            {
                // The border drops towards the back to follow the skull.
                direction = Vector3.up;
                if (!withComb) return -1f;
                return p.y - HeadJoint.y - 0.396f + Math.Max(0f, -0.02f - p.z) * 0.20f;
            }
            direction = Vector3.down;
            return LegCuff.Center.y + LegCuff.Minor * CuffBorder - p.y;
        }

        /// <summary>
        /// Slides the vertices next to the colour border onto it, so the two materials meet on a clean line.
        /// Afterwards no edge crosses the border and every triangle belongs to one side.
        /// </summary>
        static float[] SnapAccentBorders(List<Vector3> points, List<int> quads)
        {
            var side = new float[points.Count];
            for (int i = 0; i < side.Length; i++) side[i] = AccentSide(points[i], out _);
            void Snap(int a, int b)
            {
                if (side[a] * side[b] >= 0f || (points[a] - points[b]).sqrMagnitude > 0.01f) return;
                int i = Math.Abs(side[a]) < Math.Abs(side[b]) ? a : b;
                AccentSide(points[i], out Vector3 direction);
                points[i] -= direction * side[i];
                side[i] = 0f;
            }
            for (int q = 0; q < quads.Count; q += 4)
            {
                for (int e = 0; e < 4; e++) Snap(quads[q + e], quads[q + (e + 1) % 4]);
                Snap(quads[q], quads[q + 2]);
                Snap(quads[q + 1], quads[q + 3]);
            }
            return side;
        }

        static float LineDistance(in BoneLine line, float x, float y, float z)
        {
            Vector3 p = new Vector3(x, y, z) - line.A, ab = line.B - line.A;
            float t = Mathf.Clamp01(Vector3.Dot(p, ab) / ab.sqrMagnitude);
            return (p - ab * t).magnitude - line.Radius;
        }

        static readonly float[] skinDistance = new float[Bones.Count];

        /// <summary>Weights fall off with how much further a bone is than the nearest one. At most four survive.</summary>
        static BoneWeight Skin(Vector3 p, out float armWeight)
        {
            const float falloff = 0.085f;
            float nearest = float.MaxValue;
            for (int i = 0; i < Bones.Count; i++)
            {
                // Left limbs reuse the right side's line, mirrored.
                bool left = i == (int)BoneId.UpperArm_L || i == (int)BoneId.LowerArm_L || i == (int)BoneId.Thigh_L || i == (int)BoneId.Shin_L;
                skinDistance[i] = LineDistance(Lines[left ? i + 2 : i], left ? -p.x : p.x, p.y, p.z);
                nearest = Math.Min(nearest, skinDistance[i]);
            }

            Span<int> bone = stackalloc int[4];
            Span<float> weight = stackalloc float[4];
            for (int i = 0; i < Bones.Count; i++)
            {
                float w = 1f - (skinDistance[i] - nearest) / falloff;
                if (w <= 0f) continue;
                w *= w;
                int slot = 3;
                if (w <= weight[slot]) continue;
                for (; slot > 0 && w > weight[slot - 1]; slot--) { weight[slot] = weight[slot - 1]; bone[slot] = bone[slot - 1]; }
                weight[slot] = w;
                bone[slot] = i;
            }

            float scale = 1f / (weight[0] + weight[1] + weight[2] + weight[3]);
            armWeight = 0f;
            for (int i = 0; i < 4; i++)
            {
                weight[i] *= scale;
                if (bone[i] >= (int)BoneId.UpperArm_L && bone[i] <= (int)BoneId.LowerArm_R) armWeight += weight[i];
            }
            return new BoneWeight
            {
                boneIndex0 = bone[0], boneIndex1 = bone[1], boneIndex2 = bone[2], boneIndex3 = bone[3],
                weight0 = weight[0], weight1 = weight[1], weight2 = weight[2], weight3 = weight[3]
            };
        }

        /// <summary>
        /// Moves arms-out geometry to rest and splits vertices by UV projection axis. Normals stay shared across
        /// the splits, so only the micro-grain has seams and they are invisible.
        /// </summary>
        static MeshData Assemble(List<Vector3> points, Vector3[] normals, BoneWeight[] weights, float[] armWeight, float[] accent, List<int> quads)
        {
            var vertices = new List<Vector3>(points.Count * 5 / 4);
            var outNormals = new List<Vector3>(vertices.Capacity);
            var tangents = new List<Vector4>(vertices.Capacity);
            var uvs = new List<Vector2>(vertices.Capacity);
            var outWeights = new List<BoneWeight>(vertices.Capacity);
            var triangles = new[] { new List<int>(36000), new List<int>(12000) };
            var remap = new int[points.Count * 3];

            int Vertex(int i, int axis)
            {
                int key = i * 3 + axis;
                if (remap[key] != 0) return remap[key] - 1;

                Vector3 p = points[i], n = normals[i];
                Vector3 uAxis = axis == 0 ? Vector3.forward : Vector3.right;
                Vector3 vAxis = axis == 1 ? Vector3.forward : Vector3.up;
                Vector3 t = (uAxis - n * Vector3.Dot(uAxis, n)).normalized;
                float handedness = Vector3.Dot(Vector3.Cross(n, t), vAxis) < 0f ? -1f : 1f;
                uvs.Add(new Vector2(Vector3.Dot(p, uAxis), Vector3.Dot(p, vAxis)) * GrainTilesPerMetre);

                // Skinning would apply M = (1 - w) * identity + w * spread rotation. Undo it exactly.
                float w = armWeight[i], mirror = p.x < 0f ? -1f : 1f;
                float c = 1f - w + w * SpreadCos, s = w * SpreadSin * mirror, det = c * c + s * s;
                Vector3 InverseM(Vector3 v) => new Vector3((c * v.x + s * v.y) / det, (c * v.y - s * v.x) / det, v.z);
                var pivot = new Vector3(Shoulder.x * mirror, Shoulder.y, 0f);
                n = new Vector3(c * n.x + s * n.y, c * n.y - s * n.x, n.z).normalized;
                t = InverseM(t);
                t = (t - n * Vector3.Dot(t, n)).normalized;

                vertices.Add(pivot + InverseM(p - pivot));
                outNormals.Add(n);
                tangents.Add(new Vector4(t.x, t.y, t.z, handedness));
                outWeights.Add(weights[i]);
                remap[key] = vertices.Count;
                return vertices.Count - 1;
            }

            // Signed against the surface normal, so a folded triangle counts as worse than a sliver.
            float Area(int a, int b, int c) =>
                Vector3.Dot(Vector3.Cross(points[b] - points[a], points[c] - points[a]), normals[a] + normals[b] + normals[c]);

            void Triangle(int a, int b, int c)
            {
                if (Vector3.Cross(points[b] - points[a], points[c] - points[a]).sqrMagnitude < 1e-13f) return;
                Vector3 n = normals[a] + normals[b] + normals[c];
                float x = Math.Abs(n.x), y = Math.Abs(n.y), z = Math.Abs(n.z);
                int axis = x > y && x > z ? 0 : y > z ? 1 : 2;
                List<int> target = triangles[accent[a] + accent[b] + accent[c] > 0f ? 1 : 0];
                target.Add(Vertex(a, axis));
                target.Add(Vertex(b, axis));
                target.Add(Vertex(c, axis));
            }

            for (int q = 0; q < quads.Count; q += 4)
            {
                int a = quads[q], b = quads[q + 1], c = quads[q + 2], d = quads[q + 3];
                // Split along the diagonal that avoids slivers and whose normals agree best, which keeps creases smooth.
                float ac = Math.Min(Area(a, b, c), Area(a, c, d)), bd = Math.Min(Area(b, c, d), Area(b, d, a));
                bool splitAC = ac < bd * 0.3f ? false : bd < ac * 0.3f || Vector3.Dot(normals[a], normals[c]) >= Vector3.Dot(normals[b], normals[d]);
                if (splitAC) { Triangle(a, b, c); Triangle(a, c, d); }
                else { Triangle(b, c, d); Triangle(b, d, a); }
            }

            return new MeshData
            {
                Vertices = vertices.ToArray(), Normals = outNormals.ToArray(), Tangents = tangents.ToArray(),
                Uvs = uvs.ToArray(), Weights = outWeights.ToArray(),
                Triangles = new[] { triangles[0].ToArray(), triangles[1].ToArray() }
            };
        }

        // ---------------------------------------------------------------- Face

        const float EyeX = 0.076f, EyeY = 0.212f; // from the head joint

        sealed class Patch
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<int>[] Triangles = { new List<int>(), new List<int>() };

            /// <summary>
            /// Lays a domed sticker on the head. `outline` gives the shape's edge for an angle, in face-plane metres.
            /// </summary>
            public void Add(int submesh, Vector2 center, Func<float, Vector2> outline, float lift, float dome)
            {
                const int rings = 5, sides = 32;
                int first = Vertices.Count;
                for (int r = 0; r <= rings; r++)
                    for (int s = 0; s < sides; s++)
                    {
                        // The last ring dives into the head, which closes the sticker's edge.
                        float radius = Math.Min(1f, r / (rings - 1f));
                        Vector2 offset = outline(s * Mathf.PI * 2f / sides) * Mathf.Max(radius, 0.02f);
                        float height = r == rings ? -0.006f : lift + dome * MathF.Sqrt(Math.Max(0f, 1f - radius * radius));
                        Vector3 p = OnFace(center + offset, out Vector3 n);
                        Vertices.Add(p + n * height - HeadJoint);
                        Normals.Add(n);
                    }
                for (int r = 0; r < rings; r++)
                    for (int s = 0; s < sides; s++)
                    {
                        int a = first + r * sides + s, b = first + r * sides + (s + 1) % sides;
                        Triangles[submesh].AddRange(new[] { a, a + sides, b, b, a + sides, b + sides });
                    }
            }
        }

        /// <summary>Projects a face-plane point (relative to the head joint) back onto the front of the head.</summary>
        static Vector3 OnFace(Vector2 point, out Vector3 normal)
        {
            var p = new Vector3(point.x, HeadJoint.y + point.y, 0.4f);
            for (int i = 0; i < 40; i++)
            {
                float d = Body(p.x, p.y, p.z);
                p.z -= d;
                if (d < 1e-5f) break;
            }
            normal = Gradient(p);
            return p;
        }

        static Func<float, Vector2> Ellipse(float rx, float ry) => a => new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry);

        /// <summary>Ellipse with everything above a slanted lid line cut away.</summary>
        static Func<float, Vector2> LiddedEllipse(float rx, float ry, float lid, float slope) => a =>
        {
            var p = new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry);
            float limit = lid + slope * p.x;
            if (p.y > limit) p *= lid / (p.y - slope * p.x); // slide along the ray to the lid line
            return p;
        };

        static Func<float, Vector2> Bar(float halfLength, float halfWidth, float degrees) => a =>
        {
            // Superellipse: a rounded bar that is still star-shaped around its centre.
            float cos = MathF.Cos(a), sin = MathF.Sin(a);
            float x = Math.Sign(cos) * MathF.Pow(Math.Abs(cos), 0.45f) * halfLength;
            float y = Math.Sign(sin) * MathF.Pow(Math.Abs(sin), 0.45f) * halfWidth;
            float c = MathF.Cos(degrees * Mathf.Deg2Rad), s = MathF.Sin(degrees * Mathf.Deg2Rad);
            return new Vector2(x * c - y * s, x * s + y * c);
        };

        /// <summary>Both eyes for one look, in head-bone space. Triangles: [0] white, [1] dark.</summary>
        public static MeshData BuildEyes(EyeState state)
        {
            var patch = new Patch();
            for (int side = -1; side <= 1; side += 2)
            {
                var eye = new Vector2(EyeX * side, EyeY);
                switch (state)
                {
                    case EyeState.Open:
                        patch.Add(0, eye, Ellipse(0.062f, 0.077f), 0.001f, 0.013f);
                        patch.Add(1, eye + new Vector2(-0.012f * side, -0.004f), Ellipse(0.035f, 0.048f), 0.012f, 0.005f);
                        patch.Add(0, eye + new Vector2(-0.002f, 0.018f), Ellipse(0.012f, 0.014f), 0.0175f, 0.002f);
                        break;
                    case EyeState.Squint:
                        patch.Add(0, eye, LiddedEllipse(0.060f, 0.040f, 0.010f, 0.32f * side), 0.001f, 0.010f);
                        patch.Add(1, eye + new Vector2(-0.012f * side, -0.010f), Ellipse(0.022f, 0.019f), 0.010f, 0.004f);
                        patch.Add(1, eye + new Vector2(0f, 0.014f), Bar(0.066f, 0.0095f, 17f * side), 0.011f, 0.006f); // heavy lid
                        break;
                    default:
                        patch.Add(1, eye, Bar(0.062f, 0.0135f, 45f), 0.002f, 0.009f);
                        patch.Add(1, eye, Bar(0.062f, 0.0135f, -45f), 0.0025f, 0.009f);
                        break;
                }
            }
            // Small lopsided mouth: smirk, flat grimace, or a surprised "o".
            var mouth = new Vector2(0.012f, 0.088f);
            patch.Add(1, mouth, state == EyeState.KO ? Ellipse(0.017f, 0.021f) : Bar(0.027f, 0.0075f, state == EyeState.Open ? 9f : 0f), 0.001f, 0.005f);

            return new MeshData
            {
                Vertices = patch.Vertices.ToArray(), Normals = patch.Normals.ToArray(),
                Triangles = new[] { patch.Triangles[0].ToArray(), patch.Triangles[1].ToArray() }
            };
        }

        // ---------------------------------------------------------------- Unity meshes

        static readonly Mesh[] bodyMeshes = new Mesh[2]; // [0] with comb, [1] without
        static readonly Mesh[] eyeMeshes = new Mesh[3];

        /// <summary>Shared body mesh, generated on first use. Bones are in BoneId order.</summary>
        public static Mesh GetBodyMesh(bool comb = true)
        {
            Mesh bodyMesh = bodyMeshes[comb ? 0 : 1];
            if (bodyMesh != null) return bodyMesh;
            MeshData data = GetBodyData(comb);
            bodyMesh = ToMesh(data, comb ? "FighterBody" : "FighterBodyPlain");
            bodyMesh.tangents = data.Tangents;
            bodyMesh.uv = data.Uvs;
            bodyMesh.boneWeights = data.Weights;
            // Every rest rotation is identity, so a bind pose is only a translation.
            var bindPoses = new Matrix4x4[Bones.Count];
            foreach (BoneId bone in Bones.All)
                bindPoses[(int)bone] = Matrix4x4.Translate(-FighterRigDefinition.RestPosition(bone));
            bodyMesh.bindposes = bindPoses;
            bodyMeshes[comb ? 0 : 1] = bodyMesh;
            return bodyMesh;
        }

        public static Mesh GetEyeMesh(EyeState state)
        {
            int i = (int)state;
            if (eyeMeshes[i] == null) eyeMeshes[i] = ToMesh(BuildEyes(state), "FighterEyes_" + state);
            return eyeMeshes[i];
        }

        static Mesh ToMesh(MeshData data, string name)
        {
            var mesh = new Mesh { name = name, vertices = data.Vertices, normals = data.Normals, subMeshCount = data.Triangles.Length };
            for (int i = 0; i < data.Triangles.Length; i++) mesh.SetTriangles(data.Triangles[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
