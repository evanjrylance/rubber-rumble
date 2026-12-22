using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Brawler.EditorTools
{
    /// <summary>
    /// Generates the arena and fighter materials with their textures. Everything is saved as a normal asset and
    /// existing assets are left alone, so you can repaint or replace any of them.
    /// </summary>
    public static class SandboxMaterials
    {
        public const string Folder = "Assets/_Project/Art/Materials";
        const string TextureFolder = "Assets/_Project/Art/Textures/Generated";
        const int Size = 512;

        public static Material Concrete, Metal, Wood, Hazard, FighterCream, EyeWhite, EyeDark;

        /// <summary>One texel of a surface. Roughness and Metallic are 0..1.</summary>
        public struct Texel { public Color Albedo; public float Roughness, Metallic, Glow; }

        public static void CreateOrLoadAll()
        {
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(TextureFolder);
            AssetDatabase.Refresh();

            // Arena shapes use 1 UV unit per metre, so the scale is repeats per metre.
            Concrete = Surface("PaintedConcrete", ConcreteTexel, 0.25f);
            Metal = Surface("BrushedMetal", MetalTexel, 0.5f);
            Wood = Surface("ScuffedWood", WoodTexel, 0.8f);
            Hazard = Surface("HazardStripe", HazardTexel, 1f, 1.6f);

            FighterCream = Rubber("FighterCream", FighterPalette.Cream);
            EyeWhite = LoadOrCreate("FighterEyeWhite", m => FighterVisuals.ConfigureGloss(m, FighterPalette.EyeWhite));
            EyeDark = LoadOrCreate("FighterEyeDark", m => FighterVisuals.ConfigureGloss(m, FighterPalette.EyeDark));
            AssetDatabase.SaveAssets();
        }

        /// <summary>Skin material for one fighter colour, for example Fighter_Tangerine.</summary>
        public static Material Rubber(string name, Color color) => LoadOrCreate(name, m =>
        {
            Texture2D grain = SaveTexture("RubberGrain_N", 128, TextureImporterType.NormalMap, false, () => FighterVisuals.CreateGrainPixels(128));
            FighterVisuals.ConfigureRubber(m, color, grain);
        });

        static Material Surface(string name, Func<float, float, Texel> sample, float repeatsPerMetre, float glow = 0f) => LoadOrCreate(name, m =>
        {
            Color32[] albedo = null, mask = null, emission = null;
            void Bake()
            {
                if (albedo != null) return;
                albedo = new Color32[Size * Size];
                mask = new Color32[Size * Size];
                emission = new Color32[Size * Size];
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        Texel t = sample((x + 0.5f) / Size, (y + 0.5f) / Size);
                        int i = y * Size + x;
                        albedo[i] = t.Albedo;
                        // URP Lit reads metallic from red and smoothness from alpha.
                        mask[i] = new Color(t.Metallic, t.Metallic, t.Metallic, 1f - t.Roughness);
                        emission[i] = t.Albedo * t.Glow;
                    }
            }

            m.SetTexture("_BaseMap", SaveTexture(name + "_Albedo", Size, TextureImporterType.Default, true, () => { Bake(); return albedo; }));
            m.SetTexture("_MetallicGlossMap", SaveTexture(name + "_MetallicSmoothness", Size, TextureImporterType.Default, false, () => { Bake(); return mask; }));
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f); // multiplies the map
            m.SetTextureScale("_BaseMap", Vector2.one * repeatsPerMetre);
            if (glow <= 0f) return;
            m.SetTexture("_EmissionMap", SaveTexture(name + "_Emission", Size, TextureImporterType.Default, true, () => { Bake(); return emission; }));
            m.SetColor("_EmissionColor", Color.white * glow);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmission;
        });

        static Material LoadOrCreate(string name, Action<Material> configure)
        {
            string path = Folder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new InvalidOperationException("URP Lit shader not found. Check that the Universal RP package is installed.");
            material = new Material(lit);
            configure(material);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Texture2D SaveTexture(string name, int size, TextureImporterType type, bool sRgb, Func<Color32[]> pixels)
        {
            string path = TextureFolder + "/" + name + ".png";
            if (!File.Exists(path))
            {
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, !sRgb);
                texture.SetPixels32(pixels());
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);

                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = type;
                if (type == TextureImporterType.Default) importer.sRGBTexture = sRgb;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.anisoLevel = 8;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------------------------------------------------------------- Surfaces (u and v run 0..1 and tile)

        static Texel ConcreteTexel(float u, float v)
        {
            float cloud = Noise(u, v, 4, 4, 1) * 0.5f + Noise(u, v, 9, 9, 2) * 0.3f + Noise(u, v, 23, 23, 3) * 0.2f;
            float grain = Noise(u, v, 256, 256, 4);
            // Paint has worn through in soft-edged patches.
            float worn = Smooth(0.60f, 0.68f, cloud * 0.85f + Noise(u, v, 48, 48, 5) * 0.15f);
            Color paint = Color.Lerp(Rgb(0x837A70), Rgb(0x978D81), cloud);
            Color bare = Color.Lerp(Rgb(0x6A645D), Rgb(0x7A736A), grain);
            Color albedo = Color.Lerp(paint, bare, worn) * (0.95f + 0.1f * grain);
            // Expansion joints every half tile (2 m).
            float joint = Smooth(0.0035f, 0.0015f, Mathf.Min(EdgeDistance(u, 2), EdgeDistance(v, 2)));
            return new Texel { Albedo = Opaque(albedo * (1f - 0.45f * joint)), Roughness = Mathf.Lerp(0.62f, 0.85f, Mathf.Max(worn, joint)) };
        }

        static Texel MetalTexel(float u, float v)
        {
            float brush = Noise(u, v, 3, 256, 11) * 0.6f + Noise(u, v, 8, 512, 12) * 0.4f;
            float smudge = Noise(u, v, 5, 5, 13);
            Color albedo = Color.Lerp(Rgb(0x6E6B69), Rgb(0x96918C), brush * 0.7f + smudge * 0.3f);
            return new Texel { Albedo = Opaque(albedo), Metallic = 0.85f, Roughness = Mathf.Clamp(0.25f + 0.2f * brush + 0.2f * smudge, 0.25f, 0.6f) };
        }

        static Texel WoodTexel(float u, float v)
        {
            const int planks = 4;
            int plank = Mathf.Min((int)(v * planks), planks - 1);
            float shade = Hash(plank, 0, 21);
            float grain = Noise(u + shade, v, 4, 96, 22) * 0.55f + Noise(u, v, 9, 220, 23) * 0.45f;
            Color albedo = Color.Lerp(Rgb(0x6E5038), Rgb(0x977250), grain * 0.7f + shade * 0.3f);
            // Pale scuffs, stretched along the plank.
            float scuff = Smooth(0.70f, 0.82f, Noise(u, v, 12, 40, 24)) * Smooth(0.45f, 0.7f, Noise(u, v, 5, 5, 25));
            albedo = Color.Lerp(albedo, Rgb(0xC9AE8C), scuff * 0.4f);
            float gap = Smooth(0.007f, 0.003f, EdgeDistance(v, planks));
            return new Texel { Albedo = Opaque(albedo * (1f - 0.7f * gap)), Roughness = Mathf.Lerp(0.5f, 0.8f, Mathf.Max(scuff, gap)) };
        }

        static Texel HazardTexel(float u, float v)
        {
            const float edge = 0.012f;
            float phase = Mathf.Repeat((u + v) * 2f, 1f);
            float stripe = Smooth(0.25f - edge, 0.25f + edge, Mathf.Abs(phase - 0.5f));
            float wear = Smooth(0.62f, 0.74f, Noise(u, v, 10, 10, 31) * 0.6f + Noise(u, v, 40, 40, 32) * 0.4f);
            Color albedo = Color.Lerp(Rgb(0x2A2725), Rgb(0xFFA21A), stripe * (1f - 0.6f * wear));
            return new Texel { Albedo = Opaque(albedo), Roughness = Mathf.Lerp(0.4f, 0.75f, wear), Glow = stripe * (1f - wear) };
        }

        static Color Rgb(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
        static Color Opaque(Color c) => new Color(c.r, c.g, c.b, 1f);

        static float Smooth(float from, float to, float x)
        {
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Distance (in tiles) to the nearest of n evenly spaced lines, one of them at 0.</summary>
        static float EdgeDistance(float x, int lines) => Mathf.Abs(x * lines - Mathf.Round(x * lines)) / lines;

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>Tileable value noise with separate cell counts per axis, 0..1.</summary>
        static float Noise(float u, float v, int cellsX, int cellsY, int seed)
        {
            float x = Mathf.Repeat(u, 1f) * cellsX, y = Mathf.Repeat(v, 1f) * cellsY;
            int x0 = (int)x, y0 = (int)y;
            float fx = Smooth(0f, 1f, x - x0), fy = Smooth(0f, 1f, y - y0);
            int x1 = (x0 + 1) % cellsX, y1 = (y0 + 1) % cellsY;
            x0 %= cellsX;
            y0 %= cellsY;
            return Mathf.Lerp(Mathf.Lerp(Hash(x0, y0, seed), Hash(x1, y0, seed), fx),
                Mathf.Lerp(Hash(x0, y1, seed), Hash(x1, y1, seed), fx), fy);
        }
    }
}
