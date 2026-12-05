using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Art.RiguliteArcher {
    /// The graphics setting (menu Settings: LOW / MEDIUM / HIGH), kept in PlayerPrefs.
    ///
    ///            textures        anti-aliasing   resolution   shadows                 fog of war
    ///   HIGH     full (2K)       MSAA 4x         100%         4096, 2 cascades, 40 m  7 layers
    ///   MEDIUM   half (1K)       MSAA 2x         85%          2048, 1 cascade, 28 m   5 layers
    ///   LOW      quarter (512)   off             70%          1024, 1 cascade, 18 m   3 layers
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
        public static int FogLayers(int wanted) => Level == Low ? Mathf.Min(wanted, 3) : Level == Medium ? Mathf.Min(wanted, 5) : wanted;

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
            }
            ApplyCameras();
#endif
        }

        private static void ApplyCameras() {
#if !UNITY_EDITOR
            foreach (Camera cam in Camera.allCameras)
                if (cam.TryGetComponent(out UniversalAdditionalCameraData data)) data.renderPostProcessing = false;
#endif
        }
    }
}
