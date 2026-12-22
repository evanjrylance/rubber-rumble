using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Brawler.EditorTools
{
    /// <summary>
    /// Import rules for everything under Assets/_Project/Art/. Other folders are never touched.
    /// The folder decides the rules: Characters/, Arena/ or Props/. See Docs/Pipeline_Setup.md.
    /// Raise Version after changing a rule, so Unity reimports the art.
    /// </summary>
    public sealed class AssetPipelinePostprocessor : AssetPostprocessor
    {
        const uint Version = 1;
        const string ArtRoot = "Assets/_Project/Art/";
        const string AnimatedSuffix = "_Anim";
        const string UrpLit = "Universal Render Pipeline/Lit";
        const float DefaultGlow = 2f;

        static readonly string[] LoopingClips = { "Idle", "Walk", "Run" };
        static readonly string[] EyeShapes = { "EyesSquint", "EyesKO" };

        enum Category { None, Character, Static }

        public override uint GetVersion() => Version;

        // ------------------------------------------------------------------ models

        void OnPreprocessModel()
        {
            Category category = CategoryOf(assetPath);
            if (category == Category.None) return;

            var importer = (ModelImporter)assetImporter;
            bool character = category == Category.Character;
            bool animated = character || IsAnimated(assetPath);

            // The exporter writes 1 unit = 1 m with Y up and Z forward, so no conversion is needed.
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;

            importer.isReadable = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.importBlendShapes = character;
            importer.importAnimation = animated;
            importer.animationType = animated ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;

            importer.addCollider = false; // colliders are hand-placed primitives
            importer.generateSecondaryUV = !character;
            importer.meshCompression = character ? ModelImporterMeshCompression.Off : ModelImporterMeshCompression.Medium;

            // Materials come in as sub-assets, then RemapMaterials points them at editable .mat files.
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;

            if (character)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.optimizeGameObjects = false; // the bone mapper needs real Transforms
                importer.optimizeBones = false;
                importer.skinWeights = ModelImporterSkinWeights.Standard; // 4 bones per vertex
            }
        }

        void OnPreprocessAnimation()
        {
            if (CategoryOf(assetPath) == Category.None) return;

            // "Rig|Walk" becomes "Walk". Clips that were already edited in the Inspector are kept.
            var importer = (ModelImporter)assetImporter;
            ModelImporterClipAnimation[] existing = importer.clipAnimations;
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            if (clips.Length == 0) return;

            for (int i = 0; i < clips.Length; i++)
            {
                string take = clips[i].takeName;
                ModelImporterClipAnimation edited = existing.FirstOrDefault(c => c.takeName == take);
                if (edited != null)
                {
                    clips[i] = edited;
                    continue;
                }
                clips[i].name = take.Substring(take.LastIndexOf('|') + 1);
                clips[i].loopTime = IsAnimated(assetPath) || LoopingClips.Any(l => clips[i].name.StartsWith(l, StringComparison.OrdinalIgnoreCase));
            }
            importer.clipAnimations = clips;
        }

        void OnPostprocessAnimation(GameObject root, AnimationClip clip)
        {
            if (CategoryOf(assetPath) != Category.Character) return;

            // Blender keys every blendshape in every clip. Constant ones would fight FighterVisuals over the eyes.
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (!binding.propertyName.StartsWith("blendShape.", StringComparison.Ordinal)) continue;
                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
                if (curve.keys.All(k => Mathf.Approximately(k.value, curve.keys[0].value)))
                    AnimationUtility.SetEditorCurve(clip, binding, null);
            }
        }

        void OnPostprocessModel(GameObject root)
        {
            if (CategoryOf(assetPath) != Category.Character) return;

            var names = new HashSet<string>(root.GetComponentsInChildren<Transform>(true).Select(t => t.name));
            string[] missing = Bones.All.Select(Bones.Name).Where(n => !names.Contains(n)).ToArray();
            if (missing.Length > 0)
                context.LogImportError($"{assetPath}: missing bones {string.Join(", ", missing)}. Export it with Tools/Blender/export_to_unity.py.");

            var shapes = new HashSet<string>();
            foreach (SkinnedMeshRenderer skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.sharedMesh == null) continue;
                for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++) shapes.Add(skin.sharedMesh.GetBlendShapeName(i));
            }
            // Some FBX files prefix the shape with its mesh, for example "Key.EyesKO".
            string[] missingShapes = EyeShapes.Where(e => !shapes.Any(s => s == e || s.EndsWith("." + e, StringComparison.Ordinal))).ToArray();
            if (missingShapes.Length > 0)
                context.LogImportWarning($"{assetPath}: missing blendshapes {string.Join(", ", missingShapes)}, so the eyes will not react.");
        }

        // ------------------------------------------------------------------ textures

        void OnPreprocessTexture()
        {
            if (!InArt(assetPath)) return;

            string name = Path.GetFileNameWithoutExtension(assetPath);
            bool normal = EndsWith(name, "_Normal");
            bool mask = EndsWith(name, "_MaskMap");
            bool color = EndsWith(name, "_Albedo") || EndsWith(name, "_Emission");
            if (!normal && !mask && !color) return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = color;
            importer.alphaSource = TextureImporterAlphaSource.FromInput; // the mask map keeps smoothness in alpha
            importer.alphaIsTransparency = false;
            importer.isReadable = false;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 2048;

            // Crunch makes blocky normals, so those use plain high quality compression instead.
            importer.textureCompression = normal ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
            importer.crunchedCompression = !normal;
            importer.compressionQuality = 75;

            TextureImporterFormat astc = normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
            SetMobile(importer, "Android", astc);
            SetMobile(importer, "iPhone", astc);
        }

        static void SetMobile(TextureImporter importer, string platform, TextureImporterFormat format)
        {
            TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(platform);
            settings.overridden = true;
            settings.maxTextureSize = 1024;
            settings.format = format;
            settings.compressionQuality = 50;
            settings.crunchedCompression = false;
            importer.SetPlatformTextureSettings(settings);
        }

        // ------------------------------------------------------------------ materials

        /// <summary>
        /// Runs after an import batch. Each step only writes when something is missing, so the imports it
        /// causes find nothing left to do and the chain stops after one extra round.
        /// </summary>
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom, bool didDomainReload)
        {
            var folders = new HashSet<string>();
            foreach (string path in imported.Concat(moved))
            {
                if (!InArt(path)) continue;
                if (IsModel(path))
                {
                    if (CategoryOf(path) == Category.None) continue;
                    RemapMaterials(path);
                    folders.Add(FolderOf(path));
                }
                else if (AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(Texture2D))
                {
                    folders.Add(FolderOf(path));
                }
            }
            foreach (string folder in folders) AssignMaps(folder);
        }

        /// <summary>Replaces materials embedded in a model with .mat files next to it.</summary>
        static void RemapMaterials(string modelPath)
        {
            if (AssetImporter.GetAtPath(modelPath) is not ModelImporter importer) return;

            Shader lit = Shader.Find(UrpLit);
            if (lit == null)
            {
                Debug.LogWarning($"{modelPath}: shader '{UrpLit}' not found, materials left as they are. Is URP installed?");
                return;
            }

            // Remapped materials are no longer generated inside the model. The map check guards against a reimport loop.
            var remapped = importer.GetExternalObjectMap();
            Material[] embedded = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>().ToArray();
            bool changed = false;
            foreach (Material source in embedded)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), source.name);
                if (remapped.TryGetValue(id, out UnityEngine.Object current) && current != null) continue;

                string path = $"{FolderOf(modelPath)}/{SafeFileName(source.name)}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = CreateLit(source, lit);
                    AssetDatabase.CreateAsset(material, path);
                }
                importer.AddRemap(id, material);
                changed = true;
            }
            if (changed) importer.SaveAndReimport();
        }

        static Material CreateLit(Material source, Shader lit)
        {
            var material = new Material(lit) { name = source.name };
            foreach (string property in new[] { "_BaseColor", "_EmissionColor" })
                if (source.HasProperty(property)) material.SetColor(property, source.GetColor(property));
            foreach (string property in new[] { "_Smoothness", "_Metallic" })
                if (source.HasProperty(property)) material.SetFloat(property, source.GetFloat(property));
            if (source.IsKeywordEnabled("_EMISSION"))
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmission;
            }
            return material;
        }

        /// <summary>Fills empty slots of Name.mat with Name_Albedo, Name_Normal, Name_MaskMap and Name_Emission from the same folder.</summary>
        static void AssignMaps(string folder)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (FolderOf(path) != folder || !path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null || material.shader.name != UrpLit) continue;

                string stem = $"{folder}/{Path.GetFileNameWithoutExtension(path)}";
                var mask = Load(stem + "_MaskMap");
                bool changed = false;

                if (Fill(material, "_BaseMap", Load(stem + "_Albedo")))
                {
                    material.SetColor("_BaseColor", Color.white); // the map already holds the colour
                    changed = true;
                }
                if (Fill(material, "_BumpMap", Load(stem + "_Normal")))
                {
                    material.EnableKeyword("_NORMALMAP");
                    changed = true;
                }
                // URP Lit reads metallic (R) and smoothness (A) from one slot and occlusion (G) from another.
                if (Fill(material, "_MetallicGlossMap", mask))
                {
                    material.SetFloat("_Smoothness", 1f); // multiplies the map
                    material.SetFloat("_SmoothnessTextureChannel", 0f);
                    material.EnableKeyword("_METALLICSPECGLOSSMAP");
                    changed = true;
                }
                if (Fill(material, "_OcclusionMap", mask))
                {
                    material.EnableKeyword("_OCCLUSIONMAP");
                    changed = true;
                }
                if (Fill(material, "_EmissionMap", Load(stem + "_Emission")))
                {
                    material.SetColor("_EmissionColor", Color.white * DefaultGlow);
                    material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmission;
                    material.EnableKeyword("_EMISSION");
                    changed = true;
                }
                if (!changed) continue;
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
        }

        static bool Fill(Material material, string slot, Texture2D texture)
        {
            if (texture == null || material.GetTexture(slot) != null) return false;
            material.SetTexture(slot, texture);
            return true;
        }

        static Texture2D Load(string pathWithoutExtension) => AssetDatabase.LoadAssetAtPath<Texture2D>(pathWithoutExtension + ".png");

        // ------------------------------------------------------------------ paths

        static bool InArt(string path) => path.StartsWith(ArtRoot, StringComparison.OrdinalIgnoreCase);

        static Category CategoryOf(string path)
        {
            if (!InArt(path)) return Category.None;
            string rest = path.Substring(ArtRoot.Length);
            if (rest.StartsWith("Characters/", StringComparison.OrdinalIgnoreCase)) return Category.Character;
            if (rest.StartsWith("Arena/", StringComparison.OrdinalIgnoreCase)) return Category.Static;
            if (rest.StartsWith("Props/", StringComparison.OrdinalIgnoreCase)) return Category.Static;
            return Category.None;
        }

        static bool IsModel(string path) => EndsWith(path, ".fbx") || EndsWith(path, ".obj");

        static bool IsAnimated(string path) => EndsWith(Path.GetFileNameWithoutExtension(path), AnimatedSuffix);

        static bool EndsWith(string text, string suffix) => text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);

        static string FolderOf(string path) => path.Substring(0, path.LastIndexOf('/'));

        static string SafeFileName(string name) => string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
    }
}
