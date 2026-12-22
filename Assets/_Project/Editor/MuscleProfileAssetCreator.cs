using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Brawler.EditorTools
{
    /// <summary>Writes the six muscle profile assets and the library. Assets that already exist are left untouched.</summary>
    public static class MuscleProfileAssetCreator
    {
        public const string Folder = "Assets/_Project/ScriptableObjects/MuscleProfiles";
        public const string LibraryPath = Folder + "/FighterMuscleLibrary.asset";

        [MenuItem("Brawler/Create Muscle Profiles")]
        static void CreateFromMenu()
        {
            MuscleProfileLibrarySO library = CreateOrLoadAll();
            Selection.activeObject = library;
            EditorGUIUtility.PingObject(library);
            Debug.Log("Muscle profiles are ready in " + Folder);
        }

        public static MuscleProfileLibrarySO CreateOrLoadAll()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                Directory.CreateDirectory(Folder);
                AssetDatabase.Refresh();
            }

            var library = AssetDatabase.LoadAssetAtPath<MuscleProfileLibrarySO>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<MuscleProfileLibrarySO>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            foreach (MuscleProfileKind kind in Enum.GetValues(typeof(MuscleProfileKind)))
            {
                string path = Folder + "/" + kind + "Profile.asset";
                var profile = AssetDatabase.LoadAssetAtPath<MuscleProfileSO>(path);
                if (profile == null)
                {
                    profile = MuscleProfileSO.CreateDefault(kind);
                    AssetDatabase.CreateAsset(profile, path);
                }

                // Only fill empty slots, so a hand-picked profile in the library survives.
                if (!library.Has(kind))
                {
                    library.Set(profile);
                    EditorUtility.SetDirty(library);
                }
            }

            AssetDatabase.SaveAssets();
            return library;
        }
    }
}
