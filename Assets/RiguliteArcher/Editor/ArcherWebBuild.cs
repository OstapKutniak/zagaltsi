using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Art.RiguliteArcher.Editor {
    /// The WebGL build for the Telegram Mini App (Project Wardens).
    /// From the command line (a separate copy of the project, so the open editor is not disturbed):
    ///   Unity.exe -batchmode -nographics -projectPath <copy> -buildTarget WebGL
    ///             -executeMethod Art.RiguliteArcher.Editor.ArcherWebBuild.Build -quit -logFile <log>
    /// Output: Exports/WebGL (gzip with decompression fallback: GitHub Pages sends no Content-Encoding headers).
    public static class ArcherWebBuild {
        public const string OutDir = "Exports/WebGL";
        private const string Template = "PROJECT:Wardens";
        private static readonly string[] Scenes = {
            "Assets/RiguliteArcher/Scenes/Archer_Menu.unity",
            "Assets/RiguliteArcher/Scenes/Archer_Pack_Playground.unity",
        };

        [MenuItem("Tools/Rigulite Archer/Build WebGL (Telegram)")]
        public static void Build() {
            // the setup scripts run on delayCall in the editor, which never comes in batch mode: run them here
            ArcherBatSetup.RunFromMenu();
            ArcherCrossbowSetup.Run();
            ArcherEmoteSetup.Run();
            ArcherJumpSetup.Run();
            ArcherStaffSetup.Run();
            ArcherPlantTurretSetup.RunFromMenu();
            ArcherBeetleSetup.RunFromMenu();
            ArcherTrapSetup.Run();
            ArcherTrapSetup.Run();   // the first call may only fix the importers and reimport
            ArcherDungeonSetup.Run();
            ArcherMenuSetup.Run(false);
            AssetDatabase.SaveAssets();

            IncludeOwnShaders();

            PlayerSettings.productName = "Project Wardens";
            PlayerSettings.WebGL.template = Template;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            PlayerSettings.runInBackground = true;   // the other player's game must not stop while this tab is hidden
            // no Unity splash (optional for Personal since Unity 6): the page has its own loading screen, the splash
            // only added seconds and a 2.7 MB logo texture to the download
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;

            // empty the folder but keep it (a local test server may be standing in it)
            if (Directory.Exists(OutDir)) {
                foreach (string f in Directory.GetFiles(OutDir)) File.Delete(f);
                foreach (string d in Directory.GetDirectories(OutDir)) Directory.Delete(d, true);
            }
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = Scenes,
                locationPathName = OutDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            });
            Debug.Log($"WARDENS_BUILD {report.summary.result} size={report.summary.totalSize / (1024 * 1024)} MB " +
                      $"errors={report.summary.totalErrors} time={report.summary.totalTime}");
            // what was added only for the build goes away again (the project stays as it is in git)
            AssetDatabase.DeleteAsset(KeepDir);
            var gs = new SerializedObject(AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset"));
            SerializedProperty list = gs.FindProperty("m_AlwaysIncludedShaders");
            for (int i = list.arraySize - 1; i >= 0; i--) {
                Object o = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (o is Shader s && System.Array.IndexOf(AlwaysShaders, s.name) >= 0 && !_hadShaders.Contains(s)) list.DeleteArrayElementAtIndex(i);
            }
            gs.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode)
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// keyword-free shaders the game finds by name (Shader.Find) and nothing in the build refers to
        private static readonly string[] AlwaysShaders = {
            "RiguliteArcher/Additive Glow", "RiguliteArcher/Alpha Sprite", "RiguliteArcher/Fog Of War",
            "RiguliteArcher/Gem Glow Overlay", "RiguliteArcher/Wisp Fire", "RiguliteArcher/Menu Character", "RiguliteArcher/Menu Layer",
            "RiguliteArcher/Menu Mask", "Sprites/Default",
        };
        private const string OccluderShader = "RiguliteArcher/Lit Occluder Cutout";
        private const string KeepDir = "Assets/RiguliteArcher/Resources/ArcherBuildOnly";
        private static HashSet<Object> _hadShaders = new();

        /// The game makes materials in code (Shader.Find): a shader nothing in the build refers to would be stripped.
        /// The simple ones go into "Always Included Shaders". The see-through wall shader is a copy of URP Lit with
        /// hundreds of thousands of variants, so it is kept alive by materials in Resources instead: one per keyword
        /// set the pack's Lit materials really use (the fader copies those materials and swaps the shader).
        private static void IncludeOwnShaders() {
            var gs = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
            var have = new HashSet<Object>();
            for (int i = 0; i < list.arraySize; i++) have.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);
            _hadShaders = new HashSet<Object>(have);
            foreach (string name in AlwaysShaders) {
                Shader sh = Shader.Find(name);
                if (sh == null) { Debug.LogWarning("WARDENS_BUILD no shader " + name); continue; }
                if (have.Contains(sh)) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = sh;
                have.Add(sh);
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            Shader occluder = Shader.Find(OccluderShader);
            if (occluder != null) {
                if (!AssetDatabase.IsValidFolder(KeepDir)) AssetDatabase.CreateFolder("Assets/RiguliteArcher/Resources", "ArcherBuildOnly");
                var sets = new HashSet<string>();
                foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/RetroStyleGames", "Assets/RiguliteArcher" })) {
                    var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                    if (m == null || m.shader == null || m.shader.name != "Universal Render Pipeline/Lit") continue;
                    var kw = new List<string>(m.shaderKeywords);
                    kw.Sort();
                    string key = string.Join(" ", kw);
                    if (!sets.Add(key)) continue;
                    var keep = new Material(m) { name = "Occluder " + sets.Count, shader = occluder };
                    AssetDatabase.CreateAsset(keep, $"{KeepDir}/M_Occluder_{sets.Count}.mat");
                }
                Debug.Log($"WARDENS_BUILD occluder keyword sets: {sets.Count}");
            }
            AssetDatabase.SaveAssets();
        }
    }
}
