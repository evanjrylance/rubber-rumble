using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Brawler.EditorTools
{
    /// <summary>
    /// Builds the game from the scenes in the build settings: a Mac app, a web page for phones, or an Xcode project for the iPhone.
    /// Headless: Unity -batchmode -quit -projectPath . -executeMethod Brawler.EditorTools.GameBuilder.BuildBatch
    /// or BuildPhoneWebBatch (add -buildTarget WebGL) or BuildIPhoneBatch (add -buildTarget iOS).
    /// </summary>
    public static class GameBuilder
    {
        const string ProductName = "Ragdoll Brawler", CompanyName = "Ragdoll Brawler", Identifier = "com.ragdollbrawler.game";
        const string AppPath = "Builds/" + ProductName + ".app";
        const string WebPath = "Builds/iPhone Web", XcodePath = "Builds/iPhone Xcode";
        const int WindowWidth = 1600, WindowHeight = 900;

        [MenuItem("Brawler/Build Mac App", priority = 20)]
        static void BuildFromMenu()
        {
            if (Build()) EditorUtility.RevealInFinder(AppPath);
            else EditorUtility.DisplayDialog("Build Mac App", "The build failed. The Console window says why.", "OK");
        }

        [MenuItem("Brawler/Build iPhone Web Version", priority = 21)]
        static void BuildWebFromMenu()
        {
            if (BuildPhoneWeb()) EditorUtility.RevealInFinder(WebPath);
            else EditorUtility.DisplayDialog("Build iPhone Web Version", "The build failed. The Console window says why.", "OK");
        }

        [MenuItem("Brawler/Build iPhone App (Xcode Project)", priority = 22)]
        static void BuildIPhoneFromMenu()
        {
            if (BuildIPhone()) EditorUtility.RevealInFinder(XcodePath);
            else EditorUtility.DisplayDialog("Build iPhone App", "The build failed. The Console window says why.", "OK");
        }

        /// <summary>For -executeMethod. These set the process exit code.</summary>
        public static void BuildBatch() => Batch(Build);
        public static void BuildPhoneWebBatch() => Batch(BuildPhoneWeb);
        public static void BuildIPhoneBatch() => Batch(BuildIPhone);

        static void Batch(Func<bool> build)
        {
            bool built = false;
            try { built = build(); }
            catch (Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(built ? 0 : 1);
        }

        static bool Build()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX))
            {
                Debug.LogError("Mac Build Support is not installed. Add it to this editor in Unity Hub.");
                return false;
            }
            ConfigurePlayer();
            Directory.CreateDirectory(Path.GetDirectoryName(AppPath));
            return Build(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX, AppPath);
        }

        static bool Build(BuildTargetGroup group, BuildTarget target, string path)
        {
            string[] scenes = Array.ConvertAll(Array.FindAll(EditorBuildSettings.scenes, s => s.enabled), s => s.path);
            if (scenes.Length == 0)
            {
                Debug.LogError("There are no scenes in the build settings. Choose Brawler > Setup Project.");
                return false;
            }
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = scenes, locationPathName = path, targetGroup = group, target = target });
            BuildSummary summary = report.summary;
            Debug.Log($"{target} build {summary.result}: {path}, {summary.totalSize / 1048576f:F0} MB, {summary.totalTime.TotalSeconds:F0} s, {summary.totalErrors} errors");
            return summary.result == BuildResult.Succeeded;
        }

        // ------------------------------------------------------------------ phones

        /// <summary>A web page that Safari on an iPhone can play. Needs only a web server.</summary>
        static bool BuildPhoneWeb()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                Debug.LogError("Web Build Support is not installed. Add it to this editor in Unity Hub.");
                return false;
            }
            PlayerSettings.productName = ProductName;
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.WebGL.template = "PROJECT:Phone";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true; // works on any server
            PlayerSettings.WebGL.dataCaching = false;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.ASTC;
            Directory.CreateDirectory(WebPath);
            return Build(BuildTargetGroup.WebGL, BuildTarget.WebGL, WebPath);
        }

        /// <summary>An Xcode project. Xcode signs it with an Apple ID and puts it on the iPhone.</summary>
        static bool BuildIPhone()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
            {
                Debug.LogError("iOS Build Support is not installed. Add it to this editor in Unity Hub.");
                return false;
            }
            PlayerSettings.productName = ProductName;
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, Identifier);
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.statusBarHidden = true;
            PlayerSettings.iOS.requiresFullScreen = true;
            PlayerSettings.iOS.appleEnableAutomaticSigning = true;
            // A thumb near the edge must not open the control centre or close the game at the first swipe.
            PlayerSettings.iOS.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.All;
            Directory.CreateDirectory(XcodePath);
            return Build(BuildTargetGroup.iOS, BuildTarget.iOS, XcodePath);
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
