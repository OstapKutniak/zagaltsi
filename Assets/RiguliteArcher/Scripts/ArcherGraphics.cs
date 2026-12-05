using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Art.RiguliteArcher {
    /// The graphics setting (menu Settings: LOW / MEDIUM / HIGH), kept in PlayerPrefs.
    ///
    ///            textures        anti-aliasing   resolution   shadows                 fog of war
    ///   HIGH     full (2K)       MSAA 4x         100%         4096, 2 cascades, 40 m, soft high  7 layers
    ///   MEDIUM   half (1K)       MSAA 2x         85%          2048, 1 cascade, 28 m, soft low    5 layers
    ///   LOW      quarter (512)   off             70%          1024, 1 cascade, 18 m, hard        3 layers
    ///
    /// The soft shadows cost the most on a laptop's built-in graphics (where a browser runs the game even when the
    /// laptop has a gaming card): the sun's soft shadow is filtered for every pixel on screen, 16 samples at "high".
    /// Measured on Intel UHD at 1920x1080: shadows off 51 -> 67 fps; at 30% resolution 105 fps, so it is pixels, not
    /// the number of objects.
    ///
    /// Textures are cut through the engine's mipmap limit (every texture with mipmaps: the atlases, the kit), so no
    /// second set of 1K atlases is needed; the menu's pictures have no mipmaps and stay sharp. HDR and the cameras'
    /// post-processing are off at every level: the game has no post-processing volume, so they cost time and show nothing.
    /// The render pipeline asset is only changed in a build (in the editor it would be saved into the project).
    public static class ArcherGraphics {
        public const int Low = 0, Medium = 1, High = 2;
        private const string Key = "Wardens.Graphics";

        public static int Level { get; private set; } = High;
        public static string Name => Level == Low ? "LOW" : Level == Medium ? "MEDIUM" : "HIGH";

        /// the web build starts on MEDIUM: most players are on laptops
        private static int Default => Application.platform == RuntimePlatform.WebGLPlayer ? Medium : High;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init() {
            Level = Mathf.Clamp(PlayerPrefs.GetInt(Key, Default), Low, High);
            Apply();
            SceneManager.sceneLoaded += (scene, mode) => ApplyCameras();
        }

        public static void Set(int level) {
            level = Mathf.Clamp(level, Low, High);
            if (level == Level) return;
            Level = level;
            PlayerPrefs.SetInt(Key, level);
            PlayerPrefs.Save();
            Apply();
        }

        /// how many fog layers a fog of war gets (ArcherDungeon asks when it makes one)
        public static int FogLayers(int wanted) {
            int n = Level == Low ? Mathf.Min(wanted, 3) : Level == Medium ? Mathf.Min(wanted, 5) : wanted;
            return Test("fog", out float f) ? Mathf.Min(wanted, (int)f) : n;
        }

        /// A test of what costs how much, only in a build opened from this machine: the page address carries
        /// gfx=msaa1,scale100,shadow0,res1024,cascade1,fog3,mip0 (any of them) over the level's own values.
        private static bool Test(string name, out float value) {
            value = 0f;
            if (!ArcherNet.LocalBuild) return false;
            string url = Application.absoluteURL ?? "";
            int at = url.IndexOf("gfx=");
            if (at < 0) return false;
            string list = url.Substring(at + 4);
            int end = list.IndexOf('&');
            if (end >= 0) list = list.Substring(0, end);
            foreach (string item in list.Split(','))
                if (item.StartsWith(name) && float.TryParse(item.Substring(name.Length), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out value)) return true;
            return false;
        }

        private static void Apply() {
            QualitySettings.globalTextureMipmapLimit = Level == High ? 0 : Level == Medium ? 1 : 2;
#if !UNITY_EDITOR
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) {
                urp.msaaSampleCount = Level == High ? 4 : Level == Medium ? 2 : 1;
                urp.renderScale = Level == High ? 1f : Level == Medium ? 0.85f : 0.7f;
                urp.mainLightShadowmapResolution = Level == High ? 4096 : Level == Medium ? 2048 : 1024;
                urp.shadowCascadeCount = Level == High ? 2 : 1;
                urp.shadowDistance = Level == High ? 40f : Level == Medium ? 28f : 18f;
                urp.supportsHDR = false;
                if (Test("msaa", out float v)) urp.msaaSampleCount = (int)v;
                if (Test("scale", out v)) urp.renderScale = v / 100f;
                if (Test("shadow", out v) && v == 0f) urp.shadowDistance = 0f;
                if (Test("res", out v)) urp.mainLightShadowmapResolution = (int)v;
                if (Test("cascade", out v)) urp.shadowCascadeCount = (int)v;
            }
            if (Test("mip", out float mip)) QualitySettings.globalTextureMipmapLimit = (int)mip;
#endif
            ApplyCameras();
        }

        private static void ApplyCameras() {
#if !UNITY_EDITOR
            foreach (Camera cam in Camera.allCameras)
                if (cam.TryGetComponent(out UniversalAdditionalCameraData data)) data.renderPostProcessing = false;
#endif
            // the sun's shadow filter: 16 samples a pixel (high), 4 (low) or one (hard)
            int soft = Level == High ? 3 : Level == Medium ? 1 : 0;
            if (Test("soft", out float s)) soft = (int)s;
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) {
                if (light.type != LightType.Directional || light.shadows == LightShadows.None) continue;
                light.shadows = soft == 0 ? LightShadows.Hard : LightShadows.Soft;
                if (soft > 0) light.GetUniversalAdditionalLightData().softShadowQuality = (SoftShadowQuality)soft;
            }
        }
    }
}
