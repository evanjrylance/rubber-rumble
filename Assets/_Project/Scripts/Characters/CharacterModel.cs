using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Outfit, springy bones and faces of one character, read from Resources/Models/Characters. The files are written
    /// by Tools/Blender/character_output.py. All characters share three materials and one palette texture.
    /// </summary>
    public sealed class CharacterModel
    {
        /// <summary>A bone that swings behind the body part it hangs on, in rest pose.</summary>
        public struct SpringBone
        {
            /// <summary>Body bone, or Bones.Count + index of an earlier spring bone.</summary>
            public int Parent;
            public Vector3 LocalPosition, Tip;
            public float Stiffness, Damping, Gravity, MaxAngle;
            /// <summary>May not swing to the front of the body part (capes, headband tails).</summary>
            public bool StaysBehind;
        }

        sealed class Part
        {
            public Mesh Mesh;
            public Material[] Materials;
            public BoneWeight[] Weights;
        }

        const float Unit = 6e-5f; // metres per step of a 16-bit coordinate
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        static readonly CharacterModel[] Loaded = new CharacterModel[CharacterTable.Count];
        static readonly Material[] Shared = new Material[3]; // matte, metal, gloss
        static readonly Material[] Skins = new Material[CharacterTable.Count], Accents = new Material[CharacterTable.Count];
        static Texture2D palette;
        static int paletteCount;

        public SpringBone[] Springs { get; private set; }
        public Mesh Outfit { get; private set; }
        Material[] outfitMaterials;
        readonly Mesh[] faces = new Mesh[FaceExpressions.Count], pupils = new Mesh[FaceExpressions.Count];

        public Mesh Face(FaceExpression expression) => faces[(int)expression];
        /// <summary>Null when the expression has closed or crossed eyes.</summary>
        public Mesh Pupils(FaceExpression expression) => pupils[(int)expression];

        public static Material Gloss => Shared[2];

        /// <summary>Null, with a warning, when the file is missing.</summary>
        public static CharacterModel Get(CharacterId id)
        {
            CharacterModel model = Loaded[(int)id];
            // The materials are checked as well: both die when a play session ends without a domain reload.
            if (model != null && model.Outfit != null && Shared[0] != null) return model;
            if (!LoadPalette()) return null;
            var file = Resources.Load<TextAsset>("Models/Characters/" + id);
            if (file == null)
            {
                Debug.LogWarning("Character model not found: " + id);
                return null;
            }
            return Loaded[(int)id] = Read(id, file.bytes);
        }

        public static Material SkinOf(CharacterId id) => BodyMaterial(Skins, id, CharacterTable.Get(id).Skin);
        public static Material AccentOf(CharacterId id) => BodyMaterial(Accents, id, CharacterTable.Get(id).Accent);

        static Material BodyMaterial(Material[] cache, CharacterId id, Color color)
        {
            ref Material material = ref cache[(int)id];
            if (material == null) material = FighterVisuals.CreateRubber(id.ToString(), color);
            return material;
        }

        // ---------------------------------------------------------------- Building

        /// <summary>Hangs the outfit on a skeleton in rest pose. Returns the created spring transforms.</summary>
        public Transform[] Dress(Transform root, Transform[] bones, out SkinnedMeshRenderer renderer)
        {
            var all = new Transform[Bones.Count + Springs.Length];
            var springs = new Transform[Springs.Length];
            for (int i = 0; i < Bones.Count; i++) all[i] = bones[i];
            for (int i = 0; i < Springs.Length; i++)
            {
                Transform spring = new GameObject("Spring_" + i).transform;
                spring.gameObject.layer = root.gameObject.layer;
                spring.SetParent(all[Springs[i].Parent], false);
                spring.localPosition = Springs[i].LocalPosition;
                all[Bones.Count + i] = springs[i] = spring;
            }
            renderer = CreateSkin(root, "Outfit", Outfit, outfitMaterials, all);
            return springs;
        }

        /// <summary>A skinned renderer whose fixed bounds hold any pose.</summary>
        public static SkinnedMeshRenderer CreateSkin(Transform root, string name, Mesh mesh, Material[] materials, Transform[] bones)
        {
            var go = new GameObject(name) { layer = root.gameObject.layer };
            go.transform.SetParent(root, false);
            var skin = go.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            skin.sharedMaterials = materials;
            skin.bones = bones;
            skin.rootBone = bones[(int)BoneId.Hips];
            skin.quality = SkinQuality.Bone4;
            skin.localBounds = new Bounds(Vector3.zero, Vector3.one * 2.8f);
            return skin;
        }

        // ---------------------------------------------------------------- Reading

        static bool LoadPalette()
        {
            if (palette != null && Shared[0] != null) return true;
            var file = Resources.Load<TextAsset>("Models/Characters/Palette");
            if (file == null)
            {
                Debug.LogWarning("Character palette not found.");
                return false;
            }
            byte[] bytes = file.bytes;
            paletteCount = bytes[0];
            var pixels = new Color32[paletteCount];
            for (int i = 0; i < paletteCount; i++) pixels[i] = new Color32(bytes[1 + i * 3], bytes[2 + i * 3], bytes[3 + i * 3], 255);
            palette = new Texture2D(paletteCount, 1, TextureFormat.RGBA32, false) { name = "CharacterPalette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            palette.SetPixels32(pixels);
            palette.Apply(false, true);

            Shared[0] = ToyMaterials.Create("CharacterMatte", Color.white, 0.42f);
            Shared[1] = ToyMaterials.Create("CharacterMetal", Color.white, 0.66f, 0.75f);
            Shared[2] = ToyMaterials.Create("CharacterGloss", Color.white, 0.7f);
            for (int i = 0; i < Shared.Length; i++) Shared[i].SetTexture(BaseMapId, palette);
            return true;
        }

        // Format: "CHR1", spring bones, then named meshes; see _mesh_bytes in character_output.py.
        static CharacterModel Read(CharacterId id, byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes));
            if (new string(reader.ReadChars(4)) != "CHR1") return null;
            var model = new CharacterModel { Springs = new SpringBone[reader.ReadByte()] };
            for (int i = 0; i < model.Springs.Length; i++)
                model.Springs[i] = new SpringBone
                {
                    Parent = reader.ReadByte(), LocalPosition = ReadVector(reader), Tip = ReadVector(reader),
                    Stiffness = reader.ReadSingle(), Damping = reader.ReadSingle(), Gravity = reader.ReadSingle(), MaxAngle = reader.ReadSingle(),
                    StaysBehind = reader.ReadByte() != 0
                };

            int count = reader.ReadByte();
            for (int i = 0; i < count; i++)
            {
                string name = reader.ReadString();
                Part part = ReadPart(reader, id + "_" + name);
                if (name == "Outfit")
                {
                    part.Mesh.boneWeights = part.Weights;
                    part.Mesh.bindposes = model.BindPoses();
                    model.Outfit = part.Mesh;
                    model.outfitMaterials = part.Materials;
                    continue;
                }
                for (int e = 0; e < FaceExpressions.Count; e++)
                {
                    string expression = FaceExpressions.Names[e];
                    if (name == "Face" + expression) model.faces[e] = part.Mesh;
                    else if (name == "Pupils" + expression) model.pupils[e] = part.Mesh;
                }
            }
            return model;
        }

        static Vector3 ReadVector(BinaryReader reader) => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        /// <summary>Every rest rotation is identity, so a bind pose is only a translation.</summary>
        Matrix4x4[] BindPoses()
        {
            var rest = new Vector3[Bones.Count + Springs.Length];
            var poses = new Matrix4x4[rest.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                rest[i] = i < Bones.Count
                    ? FighterRigDefinition.RestPosition((BoneId)i)
                    : rest[Springs[i - Bones.Count].Parent] + Springs[i - Bones.Count].LocalPosition;
                poses[i] = Matrix4x4.Translate(-rest[i]);
            }
            return poses;
        }

        static Part ReadPart(BinaryReader reader, string name)
        {
            int count = reader.ReadInt32();
            bool skinned = reader.ReadByte() != 0;
            int submeshes = reader.ReadByte();
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var uvs = new Vector2[count];
            for (int i = 0; i < count; i++) positions[i] = new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) * Unit;
            for (int i = 0; i < count; i++) normals[i] = new Vector3(reader.ReadSByte(), reader.ReadSByte(), reader.ReadSByte()).normalized;
            for (int i = 0; i < count; i++) uvs[i] = new Vector2((reader.ReadByte() + 0.5f) / paletteCount, 0.5f);

            BoneWeight[] weights = null;
            if (skinned)
            {
                weights = new BoneWeight[count];
                for (int i = 0; i < count; i++)
                {
                    weights[i].boneIndex0 = reader.ReadByte();
                    weights[i].boneIndex1 = reader.ReadByte();
                    weights[i].boneIndex2 = reader.ReadByte();
                    weights[i].boneIndex3 = reader.ReadByte();
                }
                for (int i = 0; i < count; i++)
                {
                    weights[i].weight0 = reader.ReadByte() / 255f;
                    weights[i].weight1 = reader.ReadByte() / 255f;
                    weights[i].weight2 = reader.ReadByte() / 255f;
                    weights[i].weight3 = reader.ReadByte() / 255f;
                }
            }

            var mesh = new Mesh { name = name, vertices = positions, normals = normals, uv = uvs, subMeshCount = submeshes };
            var materials = new Material[submeshes];
            for (int s = 0; s < submeshes; s++)
            {
                materials[s] = Shared[reader.ReadByte()];
                var indices = new int[reader.ReadInt32()];
                for (int i = 0; i < indices.Length; i++) indices[i] = reader.ReadUInt16();
                mesh.SetTriangles(indices, s);
            }
            mesh.RecalculateBounds();
            return new Part { Mesh = mesh, Materials = materials, Weights = weights };
        }

        /// <summary>Loads files and creates meshes ahead of time, so nobody waits when a fighter appears.</summary>
        public static void Preload(IReadOnlyList<CharacterId> ids)
        {
            FighterMeshBuilder.GetBodyMesh(false);
            for (int i = 0; i < ids.Count; i++) Get(ids[i]);
        }
    }
}
