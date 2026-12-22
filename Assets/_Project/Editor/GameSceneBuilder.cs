using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Brawler.EditorTools
{
    /// <summary>
    /// The scenes of the real game and the few assets it loads by name. The scenes hold one object each, because menu,
    /// arenas, fighters and HUD are built by code when play starts. Existing files are kept.
    /// </summary>
    public static class GameSceneBuilder
    {
        const string SceneFolder = "Assets/_Project/Scenes", ToyFolder = "Assets/_Project/Resources/Toy";
        const string ControlsPath = "Assets/_Project/Resources/BrawlerControls.inputactions";
        public const string MenuPath = SceneFolder + "/" + GameFlow.MenuScene + ".unity";

        static readonly ArenaId[] Arenas = { ArenaId.Rooftop, ArenaId.OctagonRing, ArenaId.SkylineCrane };

        static string PathOf(ArenaId arena) => SceneFolder + "/" + ArenaDefinitionSO.SceneOf(arena) + ".unity";

        public static bool IsMissing => !File.Exists(MenuPath);

        public static void CreateOrLoadAll()
        {
            Directory.CreateDirectory(SceneFolder);
            Directory.CreateDirectory(ToyFolder);
            AssetDatabase.Refresh();
            CreateMaterials();
            CopyControls();

            string open = SceneManager.GetActiveScene().path;
            bool created = false;
            if (!File.Exists(MenuPath))
            {
                Save<MainMenuUI>("Main Menu", MenuPath);
                created = true;
            }
            foreach (ArenaId arena in Arenas)
            {
                if (File.Exists(PathOf(arena))) continue;
                Save<ArenaBootstrap>("Arena", PathOf(arena), bootstrap => bootstrap.Arena = arena);
                created = true;
            }
            if (created && !Application.isBatchMode) EditorSceneManager.OpenScene(string.IsNullOrEmpty(open) ? MenuPath : open);

            ProjectSetup.AddToBuildSettings(MenuPath, 0);
            for (int i = 0; i < Arenas.Length; i++) ProjectSetup.AddToBuildSettings(PathOf(Arenas[i]), i + 1);
        }

        static void Save<T>(string name, string path, System.Action<T> prepare = null) where T : Component
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            T component = new GameObject(name).AddComponent<T>();
            prepare?.Invoke(component);
            EditorSceneManager.SaveScene(scene, path);
        }

        /// <summary>Templates for materials made at runtime. As assets they keep their shader variants in a build.</summary>
        static void CreateMaterials()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit"), particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Create("ToyBase", lit, m => { });
            Create("ToyGlow", lit, m =>
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.white);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            });
            Create("ToyParticle", particles, m => ParticleKit.Configure(m, true));
            Create("ToyParticleAlpha", particles, m => ParticleKit.Configure(m, false));
        }

        static void Create(string name, Shader shader, System.Action<Material> prepare)
        {
            string path = ToyFolder + "/" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            if (shader == null)
            {
                Debug.LogError("The shader for " + name + " was not found. Is the Universal Render Pipeline installed?");
                return;
            }
            var material = new Material(shader) { name = name };
            prepare(material);
            AssetDatabase.CreateAsset(material, path);
        }

        /// <summary>The game loads its controls by name, so a copy lies in Resources. It follows the original.</summary>
        static void CopyControls()
        {
            string source = Phase0SandboxBuilder.InputActionsPath;
            if (!File.Exists(source) || (File.Exists(ControlsPath) && File.ReadAllText(source) == File.ReadAllText(ControlsPath))) return;
            File.WriteAllText(ControlsPath, File.ReadAllText(source));
            AssetDatabase.ImportAsset(ControlsPath);
        }
    }
}
