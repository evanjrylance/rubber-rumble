using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Brawler
{
    /// <summary>
    /// Applies the graphics part of GameSettings. The pipeline asset is only changed in memory: its own values count as
    /// High and come back when play ends, so the project file never changes.
    /// </summary>
    static class GraphicsOptions
    {
        static UniversalRenderPipelineAsset pipeline;
        static float renderScale, shadowDistance;
        static int msaa, shadowResolution, cascades;

        // What was applied last, so moving a volume slider touches nothing here.
        static int shownQuality, shownCap, shownWidth, shownHeight;
        static bool shownVSync, shownFullscreen, first;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Begin()
        {
            pipeline = null;
            first = true;
            shownQuality = -1;
            GameSettings.Changed += Apply;
            Application.quitting -= Restore;
            Application.quitting += Restore; // in the Editor this is the end of play mode
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
            Apply();
        }

        static void SceneLoaded(Scene scene, LoadSceneMode mode) => ApplyToCameras();

        static void Apply()
        {
            ApplyPipeline();
            ApplyScreen();
            ApplyToCameras();
        }

        static void ApplyPipeline()
        {
            int quality = GameSettings.GraphicsQuality;
            if (quality == shownQuality) return;
            if (pipeline == null)
            {
                pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (pipeline == null) return;
                renderScale = pipeline.renderScale;
                shadowDistance = pipeline.shadowDistance;
                msaa = pipeline.msaaSampleCount;
                shadowResolution = pipeline.mainLightShadowmapResolution;
                cascades = pipeline.shadowCascadeCount;
            }
            shownQuality = quality;
            pipeline.renderScale = renderScale * (quality == 0 ? 0.7f : quality == 1 ? 0.88f : 1f);
            pipeline.msaaSampleCount = quality == 0 ? 1 : quality == 1 ? Mathf.Min(2, msaa) : msaa;
            pipeline.shadowDistance = shadowDistance * (quality == 0 ? 0.7f : 1f);
            pipeline.mainLightShadowmapResolution = quality == 0 ? Mathf.Min(1024, shadowResolution) : shadowResolution;
            pipeline.shadowCascadeCount = quality == 0 ? 1 : cascades;
            if (Application.isMobilePlatform) SwitchOcclusion(quality == 2);
        }

        /// <summary>The contact shadows read the whole picture several times, which phones are slow at.</summary>
        static void SwitchOcclusion(bool on)
        {
            foreach (ScriptableRendererData renderer in pipeline.rendererDataList)
            {
                if (renderer == null) continue;
                foreach (ScriptableRendererFeature feature in renderer.rendererFeatures)
                    if (feature is ScreenSpaceAmbientOcclusion) feature.SetActive(on);
            }
        }

        static void Restore()
        {
            if (pipeline == null) return;
            pipeline.renderScale = renderScale;
            pipeline.shadowDistance = shadowDistance;
            pipeline.msaaSampleCount = msaa;
            pipeline.mainLightShadowmapResolution = shadowResolution;
            pipeline.shadowCascadeCount = cascades;
            pipeline = null;
        }

        static void ApplyScreen()
        {
            if (first || shownVSync != GameSettings.VSync || shownCap != GameSettings.FrameCap)
            {
                shownVSync = GameSettings.VSync;
                shownCap = GameSettings.FrameCap;
                QualitySettings.vSyncCount = shownVSync ? 1 : 0;
                // A browser paces the game itself. An iPhone would stay at 30 without a number.
                Application.targetFrameRate = shownCap > 0 && Application.platform != RuntimePlatform.WebGLPlayer ? shownCap : -1;
            }

            Vector2Int size = GameSettings.Resolution;
            bool fullscreen = GameSettings.Fullscreen;
            bool changed = size.x != shownWidth || size.y != shownHeight || fullscreen != shownFullscreen;
            // At the start the player settings already opened a window. Only a choice the player made overrules it.
            if (!Application.isEditor && !Application.isMobilePlatform && (first ? size.x > 0 : changed))
            {
                FullScreenMode mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                if (size.x > 0) Screen.SetResolution(size.x, size.y, mode);
                else if (fullscreen) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, mode);
                else Screen.SetResolution(1280, 720, mode);
            }
            shownWidth = size.x;
            shownHeight = size.y;
            shownFullscreen = fullscreen;
            first = false;
        }

        /// <summary>Call after creating a camera.</summary>
        public static void ApplyToCameras()
        {
            bool on = GameSettings.PostProcessing;
            foreach (Camera camera in Camera.allCameras)
            {
                if (camera.cameraType != CameraType.Game) continue;
                UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = on;
                // Phones smooth edges almost for free with multisampling, so the slower second pass goes.
                if (Application.isMobilePlatform) data.antialiasing = AntialiasingMode.None;
            }
        }
    }
}
