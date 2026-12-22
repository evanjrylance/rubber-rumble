using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Brawler.EditorTools
{
    /// <summary>Writes the eight strike assets and the library. Assets that already exist are left untouched.</summary>
    public static class StrikeAssetCreator
    {
        public const string Folder = "Assets/_Project/ScriptableObjects/Strikes";
        public const string LibraryPath = Folder + "/FighterStrikeLibrary.asset";

        [MenuItem("Brawler/Create Strikes")]
        static void CreateFromMenu()
        {
            StrikeLibrarySO library = CreateOrLoadAll();
            Selection.activeObject = library;
            EditorGUIUtility.PingObject(library);
            Debug.Log("Strikes are ready in " + Folder);
        }

        public static StrikeLibrarySO CreateOrLoadAll()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                Directory.CreateDirectory(Folder);
                AssetDatabase.Refresh();
            }

            var library = AssetDatabase.LoadAssetAtPath<StrikeLibrarySO>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<StrikeLibrarySO>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            foreach (StrikeKind kind in Enum.GetValues(typeof(StrikeKind)))
            {
                string path = Folder + "/" + kind + "Strike.asset";
                var strike = AssetDatabase.LoadAssetAtPath<StrikeDataSO>(path);
                if (strike == null)
                {
                    strike = StrikeDataSO.CreateDefault(kind);
                    AssetDatabase.CreateAsset(strike, path);
                }

                // Only fill empty slots, so a hand-picked strike in the library survives.
                if (!library.Has(kind))
                {
                    library.Set(strike);
                    EditorUtility.SetDirty(library);
                }
            }

            AssetDatabase.SaveAssets();
            return library;
        }
    }
}
