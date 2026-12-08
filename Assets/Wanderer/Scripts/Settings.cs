using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wanderer
{
    /// <summary>The original's settings (volume, mouse, field of view, quality, screen), kept between runs.</summary>
    public static class Settings
    {
        public static float Master = 1f, Music = 0.6f, Sens = 1f, Fov = 75f;
        public static string Quality = "medium";
        public static bool Fullscreen = true, VSync = true, ShowFps, Glow = true;
        public static int FpsLimit;

        static bool loaded;

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            Master = PlayerPrefs.GetFloat("set_master", 1f);
            Music = PlayerPrefs.GetFloat("set_music", 0.6f);
            Sens = PlayerPrefs.GetFloat("set_sens", 1f);
            Fov = PlayerPrefs.GetFloat("set_fov", 75f);
            Quality = PlayerPrefs.GetString("set_quality", "medium");
            Fullscreen = PlayerPrefs.GetInt("set_full", 1) == 1;
            VSync = PlayerPrefs.GetInt("set_vsync", 1) == 1;
            ShowFps = PlayerPrefs.GetInt("set_fps", 0) == 1;
            Glow = PlayerPrefs.GetInt("set_glow", 1) == 1;
            FpsLimit = PlayerPrefs.GetInt("set_fpslimit", 0);
            Apply();
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("set_master", Master);
            PlayerPrefs.SetFloat("set_music", Music);
            PlayerPrefs.SetFloat("set_sens", Sens);
            PlayerPrefs.SetFloat("set_fov", Fov);
            PlayerPrefs.SetString("set_quality", Quality);
            PlayerPrefs.SetInt("set_full", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("set_vsync", VSync ? 1 : 0);
            PlayerPrefs.SetInt("set_fps", ShowFps ? 1 : 0);
            PlayerPrefs.SetInt("set_glow", Glow ? 1 : 0);
            PlayerPrefs.SetInt("set_fpslimit", FpsLimit);
            PlayerPrefs.Save();
            Apply();
        }

        public static void Apply()
        {
            AudioListener.volume = Master;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = FpsLimit > 0 ? FpsLimit : -1;
            if (!Application.isEditor)
            {
                // always the screen's own resolution: a smaller one stretched to fill the screen makes everything blurry
                int w = Display.main.systemWidth, h = Display.main.systemHeight;
                if (Fullscreen) Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
                else Screen.SetResolution(Mathf.RoundToInt(w * 0.8f), Mathf.RoundToInt(h * 0.8f), FullScreenMode.Windowed);
            }

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = 1f;                                  // never render below the screen resolution
                urp.shadowDistance = Quality == "low" ? 140f : Quality == "medium" ? 260f : 420f;
                urp.shadowCascadeCount = Quality == "low" ? 2 : Quality == "medium" ? 3 : 4;
                // the cameras already smooth edges with SMAA, so MSAA on top is only kept for high
                urp.msaaSampleCount = Quality == "high" ? 4 : 1;
            }
            ApplyToScene();
        }

        /// <summary>Things that live in each scene: grass and tree distances.</summary>
        public static void ApplyToScene()
        {
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
                if (v.sharedProfile != null && v.sharedProfile.TryGet<Bloom>(out var bloom)) bloom.active = Glow;
            // softer (more expensive) sun shadow filtering only where it is worth it
            var soft = Quality == "low" ? SoftShadowQuality.Low : Quality == "medium" ? SoftShadowQuality.Medium : SoftShadowQuality.High;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && l.shadows == LightShadows.Soft)
                    l.GetUniversalAdditionalLightData().softShadowQuality = soft;
            // edge smoothing: SMAA on high; FXAA elsewhere looks nearly the same and costs about half
            // (measured on Intel UHD at 1080p: 2.0 ms against 0.8 ms)
            var aa = Quality == "high" ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.FastApproximateAntialiasing;
            foreach (var c in Object.FindObjectsByType<UniversalAdditionalCameraData>(FindObjectsSortMode.None))
                if (c.antialiasing != AntialiasingMode.None && c.renderType == CameraRenderType.Base) c.antialiasing = aa;
            var t = Terrain.activeTerrain;
            if (t == null) return;
            // grass past ~140 m is a few pixels per blade and fades into the green ground layer anyway
            t.detailObjectDistance = Quality == "low" ? 90f : Quality == "medium" ? 140f : 230f;
            t.detailObjectDensity = Quality == "low" ? 0.6f : 1f;
            t.treeDistance = Quality == "low" ? 1000f : Quality == "medium" ? 1800f : 2600f;
            t.heightmapPixelError = Quality == "low" ? 6f : Quality == "medium" ? 3f : 2f;
        }
    }
}
