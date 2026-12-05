using UnityEditor;
using UnityEngine;

namespace Art.RiguliteArcher.Editor {
    /// Smaller textures for the web build (Project Wardens in Telegram); the Windows settings of the textures stay as they are.
    /// The textures are 95% of the build: the kit's 2K maps and the menu's pictures came to ~140 MB, ~55 MB to download;
    /// with this, 35 MB and 28 MB (Unity's data file), the whole download 63 -> 37 MB.
    /// While the project's platform is WebGL, every texture without its own WebGL override is imported:
    ///  - compressed in its settings (the kit, the atlases, the enemies) -> crunched (DXT made several times smaller
    ///    for the download; the browser unpacks it while loading, the graphics card gets the same DXT as before);
    ///  - uncompressed (the menu's pictures, the logo, the scroll) and large -> DXT5 (no crunch: crunch blurs the
    ///    painted gradients); small icons and odd sizes stay as they are.
    /// Unity writes that WebGL override into the textures' .meta files (the pack's ones too). The web build is made in
    /// a separate copy of the project (the git worktree RiguliteArcher_Web), and those .meta changes are not committed;
    /// the Windows import is the same either way. A texture that already has a WebGL override is left alone, so to
    /// redo them after a change here, revert those .meta files in the build copy and raise the version.
    public class ArcherWebTextures : AssetPostprocessor {
        private const int Quality = 60;        // crunch quality of colour maps
        private const int NormalQuality = 80;  // normal maps show crunch artefacts as bumps, so better

        public override uint GetVersion() => 1;

        private void OnPreprocessTexture() {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL) return;
            if (!assetPath.StartsWith("Assets/") || assetImporter is not TextureImporter imp) return;
            if (imp.GetPlatformTextureSettings("WebGL").overridden) return;   // set by hand: left alone

            TextureImporterPlatformSettings def = imp.GetDefaultPlatformTextureSettings();
            var web = new TextureImporterPlatformSettings {
                name = "WebGL",
                overridden = true,
                maxTextureSize = def.maxTextureSize,
                resizeAlgorithm = def.resizeAlgorithm,
                format = TextureImporterFormat.Automatic,
                textureCompression = TextureImporterCompression.Compressed,
            };
            if (def.textureCompression == TextureImporterCompression.Uncompressed) {
                imp.GetSourceTextureWidthAndHeight(out int w, out int h);
                if (w < 512 || h < 512 || w % 4 != 0 || h % 4 != 0) return;
                web.format = TextureImporterFormat.DXT5;
                web.crunchedCompression = false;
            } else {
                web.crunchedCompression = true;
                web.compressionQuality = imp.textureType == TextureImporterType.NormalMap ? NormalQuality : Quality;
            }
            imp.SetPlatformTextureSettings(web);
        }
    }
}
