using UnityEngine;

namespace Brawler
{
    /// <summary>See-through things: light shafts, warning marks and blob shadows, drawn with the shader in Resources.</summary>
    public static class ArenaFade
    {
        public static readonly int ColorId = Shader.PropertyToID("_Color");

        const float One = 1f, OneMinusSourceAlpha = 10f; // UnityEngine.Rendering.BlendMode

        static Mesh patch, ring;

        /// <param name="light">True adds light, false paints over what is behind.</param>
        /// <param name="shaft">True for cones: bright at the lamp, soft at the sides.</param>
        /// <returns>Null when the shader is missing. The caller owns the material.</returns>
        public static Material Create(string name, Color color, bool light, bool shaft = false)
        {
            var shader = Resources.Load<Shader>("Models/Arenas/ArenaFade");
            if (shader == null) return null;
            var material = new Material(shader) { name = name };
            material.SetColor(ColorId, color);
            material.SetFloat("_Blend", light ? One : OneMinusSourceAlpha);
            material.SetFloat("_Shaft", shaft ? 1f : 0f);
            return material;
        }

        public static Transform Show(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = material != null;
            return go.transform;
        }

        /// <summary>A flat 1 x 1 m patch that looks up, with soft edges.</summary>
        public static Mesh Patch()
        {
            if (patch != null) return patch;
            patch = new Mesh
            {
                name = "Fade Patch",
                vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) },
                normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up },
                uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            return patch;
        }

        /// <summary>A low rounded ring with radius 1.</summary>
        public static Mesh Ring()
        {
            if (ring != null) return ring;
            const int steps = 64;
            var vertices = new Vector3[(steps + 1) * 3];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[steps * 12];
            for (int i = 0; i <= steps; i++)
            {
                float angle = i * Mathf.PI * 2f / steps;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                for (int k = 0; k < 3; k++)
                {
                    int v = i * 3 + k;
                    vertices[v] = direction * (0.82f + 0.09f * k) + Vector3.up * (k == 1 ? 0.06f : 0f);
                    normals[v] = Vector3.up;
                    uvs[v] = new Vector2(0.5f, k * 0.5f);
                }
            }
            int t = 0;
            for (int i = 0; i < steps; i++)
                for (int k = 0; k < 2; k++)
                {
                    int a = i * 3 + k, b = a + 1, c = a + 3, d = a + 4;
                    triangles[t++] = a;
                    triangles[t++] = c;
                    triangles[t++] = b;
                    triangles[t++] = b;
                    triangles[t++] = c;
                    triangles[t++] = d;
                }
            ring = new Mesh { name = "Fade Ring", vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
            return ring;
        }

        /// <summary>An open cone from the origin along +Z, for light shafts.</summary>
        public static Mesh Cone(float startRadius, float endRadius, float length)
        {
            const int steps = 32;
            var vertices = new Vector3[(steps + 1) * 2];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[steps * 6];
            float slope = (endRadius - startRadius) / length;
            for (int i = 0; i <= steps; i++)
            {
                float angle = i * Mathf.PI * 2f / steps;
                var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Vector3 normal = (direction - Vector3.forward * slope).normalized;
                vertices[i * 2] = direction * startRadius;
                vertices[i * 2 + 1] = direction * endRadius + Vector3.forward * length;
                normals[i * 2] = normals[i * 2 + 1] = normal;
                uvs[i * 2] = new Vector2(0.5f, 1f);
                uvs[i * 2 + 1] = new Vector2(0.5f, 0f);
            }
            for (int i = 0; i < steps; i++)
            {
                int a = i * 2, t = i * 6;
                triangles[t] = a;
                triangles[t + 1] = a + 1;
                triangles[t + 2] = a + 2;
                triangles[t + 3] = a + 2;
                triangles[t + 4] = a + 1;
                triangles[t + 5] = a + 3;
            }
            return new Mesh { name = "Light Shaft", vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
        }
    }
}
