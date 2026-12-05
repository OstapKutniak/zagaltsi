using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Art.RiguliteArcher.Editor {
    /// The kit's traps for the random rooms: the artist's Lows exported per moving part (Traps/Models/SM_RiguliteTrap_*,
    /// from Context/Bake_20261205), their albedo atlas, one material (the kit's decor URP/Lit settings, albedo only) and
    /// the room kit's references to them (ArcherDungeon builds the traps from these; see ArcherTrap).
    /// Runs by itself after a script reload; idempotent.
    [InitializeOnLoad]
    public static class ArcherTrapSetup {
        private const string Dir = "Assets/RiguliteArcher/Traps/";
        private const string TexturePath = Dir + "Textures/T_RiguliteTrap_BC.png";
        private const string MaterialPath = Dir + "M_RiguliteTrap.mat";
        private const string SourceMaterial = "Assets/RetroStyleGames/RogueliteArcherKit/URP/Materials/M_RSG_Archer_Decor_URP.mat";
        private const string KitPath = "Assets/RiguliteArcher/Resources/ArcherRoomKit.asset";
        private static readonly string[] Parts = {
            "SpikePlate", "Spikes", "Pit", "PitSpikes", "TurretBase", "TurretHead", "PendulumFrame", "PendulumBlade"
        };

        static ArcherTrapSetup() {
            EditorApplication.delayCall += RunWhenEditing;
            EditorApplication.playModeStateChanged += s => {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RunWhenEditing;
            };
        }

        private static void RunWhenEditing() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            try { Run(); } catch (System.Exception e) { Debug.LogWarning("[Archer] trap setup failed: " + e); }
        }

        [MenuItem("Tools/Rigulite Archer/Set Up Traps")]
        public static void Run() {
            if (!AssetDatabase.IsValidFolder(Dir + "Models"))
                return;
            bool reimported = false;
            foreach (string part in Parts) {
                string path = Dir + "Models/SM_RiguliteTrap_" + part + ".fbx";
                if (AssetImporter.GetAtPath(path) is not ModelImporter imp)
                    continue;
                bool changed = false;
                if (!imp.bakeAxisConversion) { imp.bakeAxisConversion = true; changed = true; }
                if (!imp.isReadable) { imp.isReadable = true; changed = true; }   // the pit's collider in a built player
                if (imp.materialImportMode != ModelImporterMaterialImportMode.None) { imp.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
                if (imp.importAnimation) { imp.importAnimation = false; changed = true; }
                if (changed) { imp.SaveAndReimport(); reimported = true; }
            }
            if (AssetImporter.GetAtPath(TexturePath) is TextureImporter tex) {
                bool changed = false;
                if (tex.textureType != TextureImporterType.Default) { tex.textureType = TextureImporterType.Default; changed = true; }
                if (tex.textureShape != TextureImporterShape.Texture2D) { tex.textureShape = TextureImporterShape.Texture2D; changed = true; }
                if (!tex.sRGBTexture) { tex.sRGBTexture = true; changed = true; }
                if (tex.alphaSource != TextureImporterAlphaSource.None) { tex.alphaSource = TextureImporterAlphaSource.None; changed = true; }
                if (tex.maxTextureSize != 2048) { tex.maxTextureSize = 2048; changed = true; }
                if (changed) { tex.SaveAndReimport(); reimported = true; }
            }
            if (reimported) { EditorApplication.delayCall += RunWhenEditing; return; }

            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null && texture != null) {
                var source = AssetDatabase.LoadAssetAtPath<Material>(SourceMaterial);
                material = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.name = "M_RiguliteTrap";
                material.SetTexture("_BaseMap", texture);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
                material.SetColor("_BaseColor", Color.white);
                if (material.HasProperty("_BumpMap")) material.SetTexture("_BumpMap", null);
                material.DisableKeyword("_NORMALMAP");
                material.enableInstancing = true;
                AssetDatabase.CreateAsset(material, MaterialPath);
                AssetDatabase.SaveAssetIfDirty(material);
            }

            var meshes = new List<Mesh>();
            foreach (string part in Parts) {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "Models/SM_RiguliteTrap_" + part + ".fbx");
                if (mesh != null) meshes.Add(mesh);
            }
            var ground = Shader.Find("RiguliteArcher/Ground With Holes");
            var kit = AssetDatabase.LoadAssetAtPath<ArcherRoomKit>(KitPath);
            if (kit == null)
                return;   // ArcherDungeonSetup makes it; it calls back after a reload
            bool same = kit.trapMaterial == material && kit.groundWithHoles == ground && kit.trapMeshes != null && kit.trapMeshes.Length == meshes.Count;
            for (int i = 0; same && i < meshes.Count; i++) same = kit.trapMeshes[i] == meshes[i];
            if (same)
                return;
            kit.trapMeshes = meshes.ToArray();
            kit.trapMaterial = material;
            kit.groundWithHoles = ground;
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssetIfDirty(kit);
            Debug.Log("[Archer] traps: " + meshes.Count + " parts, material " + (material != null) + ", ground with holes " + (ground != null));
        }
    }
}
