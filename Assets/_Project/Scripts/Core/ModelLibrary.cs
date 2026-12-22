using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Loads models made in Blender. Tools/Blender/toymesh.py writes them to Resources/Models as .bytes files that
    /// are already in Unity coordinates, with one submesh per material name of ToyMaterials.
    /// </summary>
    public static class ModelLibrary
    {
        sealed class Entry
        {
            public Mesh Mesh;
            public Material[] Materials;
        }

        static readonly Dictionary<string, Entry> Loaded = new Dictionary<string, Entry>();

        public static bool Exists(string path) => Load(path) != null;

        /// <summary>Adds the model as a render-only child. Null (and no child) when the file does not exist.</summary>
        public static GameObject Spawn(string path, Transform parent, Vector3 localPosition = default, Quaternion? localRotation = null, float scale = 1f)
        {
            Entry entry = Load(path);
            if (entry == null) return null;
            var go = new GameObject(Path.GetFileName(path));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation ?? Quaternion.identity;
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = entry.Mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = entry.Materials;
            return go;
        }

        public static Mesh GetMesh(string path) => Load(path)?.Mesh;

        static Entry Load(string path)
        {
            if (Loaded.TryGetValue(path, out Entry entry) && (entry == null || entry.Mesh != null)) return entry;
            var file = Resources.Load<TextAsset>("Models/" + path);
            entry = file == null ? null : Read(path, file.bytes);
            if (entry == null) Debug.LogWarning("Model not found: Resources/Models/" + path);
            Loaded[path] = entry;
            return entry;
        }

        // "TOY1", vertex count, submesh count, positions, normals, uvs, then per submesh: material name, index count, indices.
        static Entry Read(string path, byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes));
            if (new string(reader.ReadChars(4)) != "TOY1") return null;
            int vertices = reader.ReadInt32(), parts = reader.ReadInt32();
            var positions = new Vector3[vertices];
            var normals = new Vector3[vertices];
            var uvs = new Vector2[vertices];
            for (int i = 0; i < vertices; i++) positions[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            for (int i = 0; i < vertices; i++) normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            for (int i = 0; i < vertices; i++) uvs[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());

            var mesh = new Mesh { name = path, vertices = positions, normals = normals, uv = uvs, subMeshCount = parts };
            var materials = new Material[parts];
            for (int p = 0; p < parts; p++)
            {
                materials[p] = ToyMaterials.Get(reader.ReadString());
                var indices = new int[reader.ReadInt32()];
                for (int i = 0; i < indices.Length; i++) indices[i] = reader.ReadUInt16();
                mesh.SetTriangles(indices, p);
            }
            mesh.RecalculateBounds();
            return new Entry { Mesh = mesh, Materials = materials };
        }
    }
}
