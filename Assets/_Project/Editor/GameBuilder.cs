using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Brawler.EditorTools
{
    /// <summary>
    /// Builds the game as a Mac app from the scenes in the build settings.
    /// Headless: Unity -batchmode -quit -projectPath . -executeMethod Brawler.EditorTools.GameBuilder.BuildBatch
    /// </summary>
    public static class GameBuilder
    {
        const string ProductName = "Ragdoll Brawler", CompanyName = "Ragdoll Brawler", Identifier = "com.ragdollbrawler.game";
        const string AppPath = "Builds/" + ProductName + ".app";
        const int WindowWidth = 1600, WindowHeight = 900;

        [MenuItem("Brawler/Build Mac App", priority = 20)]
        static void BuildFromMenu()
        {
            if (Build()) EditorUtility.RevealInFinder(AppPath);
            else EditorUtility.DisplayDialog("Build Mac App", "The build failed. The Console window says why.", "OK");
        }

        /// <summary>For -executeMethod. Sets the process exit code.</summary>
        public static void BuildBatch()
        {
            bool built = false;
            try { built = Build(); }
            catch (Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(built ? 0 : 1);
        }

        static bool Build()
        {
            string[] scenes = Array.ConvertAll(Array.FindAll(EditorBuildSettings.scenes, s => s.enabled), s => s.path);
            if (scenes.Length == 0)
            {
                Debug.LogError("There are no scenes in the build settings. Choose Brawler > Setup Project.");
                return false;
            }
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX))
            {
                Debug.LogError("Mac Build Support is not installed. Add it to this editor in Unity Hub.");
                return false;
            }
            ConfigurePlayer();
            Directory.CreateDirectory(Path.GetDirectoryName(AppPath));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, locationPathName = AppPath, targetGroup = BuildTargetGroup.Standalone, target = BuildTarget.StandaloneOSX
            });
            BuildSummary summary = report.summary;
            Debug.Log($"Mac app {summary.result}: {AppPath}, {summary.totalSize / 1048576f:F0} MB, {summary.totalTime.TotalSeconds:F0} s, {summary.totalErrors} errors");
            return summary.result == BuildResult.Succeeded;
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, Identifier);
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = WindowWidth;
            PlayerSettings.defaultScreenHeight = WindowHeight;
            PlayerSettings.resizableWindow = true;
#if UNITY_STANDALONE_OSX
            UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
#endif
        }
    }
}
