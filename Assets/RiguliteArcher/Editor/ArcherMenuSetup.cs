using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Art.RiguliteArcher.Editor {
    /// Wires the main menu (ArcherMenu) into the project:
    ///  - the Archer_Menu_* takes of SK_RiguliteArcher.fbx become the looping clips MenuSit and MenuSitBack;
    ///  - Animations/AC_RiguliteMenu.controller gets the states Sit and SitBack;
    ///  - the pictures in Resources/ArcherMenu are imported as plain 2D pictures of full quality;
    ///  - Scenes/Archer_Menu.unity is made (a camera and the ArcherMenu component with its references);
    ///  - the menu scene goes first into Build Settings, the game scene after it;
    ///  - Play in the editor starts from the menu (Tools/Rigulite Archer/Play From Menu switches it).
    /// Runs by itself after a script reload; idempotent. Tools/Rigulite Archer/Rebuild Menu Scene makes the scene anew.
    [InitializeOnLoad]
    public static class ArcherMenuSetup {
        private const string FbxPath = "Assets/RiguliteArcher/Models/SK_RiguliteArcher.fbx";
        private const string AtlasPath = "Assets/RiguliteArcher/Textures/T_RiguliteArcher_Atlas.png";
        private const string ControllerPath = "Assets/RiguliteArcher/Animations/AC_RiguliteMenu.controller";
        private const string ArtFolder = "Assets/RiguliteArcher/Resources/ArcherMenu";
        public const string ScenePath = "Assets/RiguliteArcher/Scenes/Archer_Menu.unity";
        private const string GameScenePath = "Assets/RiguliteArcher/Scenes/Archer_Pack_Playground.unity";
        // take -> clip -> animator state
        private static readonly (string take, string clip, string state)[] Clips = {
            ("Archer_Menu_Sit", "MenuSit", "Sit"), ("Archer_Menu_SitBack", "MenuSitBack", "SitBack"),
            ("Archer_Idle", "Idle", "Stand"),   // the third player stands (ArcherFoldArms folds his arms over it)
        };

        // Play in the editor starts from the menu, whatever scene is open (as a build does). Switch off in
        // Tools/Rigulite Archer/Play From Menu to press Play straight into the scene that is open.
        private const string PlayFromMenuPref = "RiguliteArcher.PlayFromMenu";
        private const string PlayFromMenuItem = "Tools/Rigulite Archer/Play From Menu";

        private static bool PlayFromMenu {
            get => EditorPrefs.GetBool(PlayFromMenuPref, true);
            set => EditorPrefs.SetBool(PlayFromMenuPref, value);
        }

        [MenuItem(PlayFromMenuItem)]
        private static void TogglePlayFromMenu() {
            PlayFromMenu = !PlayFromMenu;
            ApplyPlayStart();
            Debug.Log(PlayFromMenu ? "[Archer] Play starts from the main menu" : "[Archer] Play starts in the open scene");
        }

        [MenuItem(PlayFromMenuItem, true)]
        private static bool TogglePlayFromMenuCheck() {
            Menu.SetChecked(PlayFromMenuItem, PlayFromMenu);
            return true;
        }

        private static void ApplyPlayStart() {
            SceneAsset menu = PlayFromMenu ? AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) : null;
            if (EditorSceneManager.playModeStartScene != menu) EditorSceneManager.playModeStartScene = menu;
        }

        static ArcherMenuSetup() {
            EditorApplication.delayCall += RunWhenEditing;
            EditorApplication.playModeStateChanged += s => {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RunWhenEditing;
            };
        }

        private static void RunWhenEditing() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            ApplyPlayStart();
            try { Run(false); } catch (System.Exception e) { Debug.LogWarning("[Archer] menu setup failed: " + e); }
        }

        [MenuItem("Tools/Rigulite Archer/Rebuild Menu Scene")]
        public static void Rebuild() => Run(true);

        public static void Run(bool remakeScene) {
            EnsureArt();
            EnsureClips();
            EnsureController();
            EnsureScene(remakeScene);
            EnsureBuildSettings();
            ApplyPlayStart();
        }

        private static void EnsureArt() {
            if (!AssetDatabase.IsValidFolder(ArtFolder)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture", new[] { ArtFolder })) {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter imp) continue;
                string name = Path.GetFileNameWithoutExtension(path);
                bool wide = name.Contains("Sky") || name.Contains("Forest") || name.Contains("Clearing") || name.Contains("Fog");
                TextureWrapMode wrap = name.Contains("Fog") ? TextureWrapMode.Repeat : wide ? TextureWrapMode.Mirror : TextureWrapMode.Clamp;
                bool alpha = !path.EndsWith(".jpg");
                if (imp.textureShape == TextureImporterShape.Texture2D && imp.textureType == TextureImporterType.Default && !imp.mipmapEnabled
                    && imp.alphaIsTransparency == alpha && imp.textureCompression == TextureImporterCompression.Uncompressed
                    && imp.npotScale == TextureImporterNPOTScale.None && imp.wrapMode == wrap && imp.maxTextureSize == 2048 && imp.sRGBTexture)
                    continue;
                imp.textureType = TextureImporterType.Default;
                imp.textureShape = TextureImporterShape.Texture2D;     // a bare .meta makes this Unity import a cubemap
                imp.sRGBTexture = true;
                imp.mipmapEnabled = false;
                imp.alphaIsTransparency = alpha;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.wrapMode = wrap;
                imp.maxTextureSize = 2048;
                imp.SaveAndReimport();
            }
        }

        private static void EnsureClips() {
            if (AssetImporter.GetAtPath(FbxPath) is not ModelImporter imp)
                return;
            List<ModelImporterClipAnimation> clips = imp.clipAnimations.ToList();
            ModelImporterClipAnimation like = clips.FirstOrDefault(x => x.name == "Idle");
            bool changed = false;
            foreach ((string take, string clip, string _) in Clips) {
                if (!take.StartsWith("Archer_Menu_")) continue;   // the game's own clips (Idle) are set up elsewhere
                ModelImporterClipAnimation src = imp.defaultClipAnimations.FirstOrDefault(x => x.takeName.EndsWith(take));
                if (src == null) continue;   // FBX not re-exported yet
                ModelImporterClipAnimation have = clips.FirstOrDefault(x => x.name == clip);
                if (have != null) {
                    changed |= ArcherJumpSetup.SyncRange(have, src);
                    continue;
                }
                src.name = clip;
                src.loopTime = true;
                src.loopPose = false;
                src.keepOriginalPositionY = like == null || like.keepOriginalPositionY;
                if (like != null) {
                    src.keepOriginalOrientation = like.keepOriginalOrientation;
                    src.keepOriginalPositionXZ = like.keepOriginalPositionXZ;
                    src.lockRootRotation = like.lockRootRotation;
                    src.lockRootHeightY = like.lockRootHeightY;
                    src.lockRootPositionXZ = like.lockRootPositionXZ;
                    src.heightFromFeet = like.heightFromFeet;
                }
                clips.Add(src);
                changed = true;
            }
            if (!changed) return;
            imp.clipAnimations = clips.ToArray();
            imp.SaveAndReimport();
            Debug.Log("[Archer] menu clips added to the FBX import settings");
        }

        private static Dictionary<string, AnimationClip> Motions() =>
            AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());

        private static void EnsureController() {
            Dictionary<string, AnimationClip> motions = Motions();
            if (!Clips.All(c => motions.ContainsKey(c.clip)))
                return;
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            bool changed = false;
            if (ctrl == null) {
                ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
                changed = true;
            }
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            for (int i = 0; i < Clips.Length; i++) {
                AnimatorState st = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == Clips[i].state);
                if (st == null) {
                    st = sm.AddState(Clips[i].state, new Vector3(300, 40 + i * 70, 0));
                    changed = true;
                }
                if (st.motion != motions[Clips[i].clip]) { st.motion = motions[Clips[i].clip]; changed = true; }
                if (i == 0 && sm.defaultState != st) { sm.defaultState = st; changed = true; }
            }
            if (!changed) return;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log("[Archer] menu animator controller ready");
        }

        private static void EnsureScene(bool remake) {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            if (model == null || ctrl == null || atlas == null)
                return;   // not everything is imported yet
            if (!remake && AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
                return;
            Scene active = SceneManager.GetActiveScene();
            if (active.path == ScenePath) {
                Debug.LogWarning("[Archer] the menu scene is open: open another scene and run Tools/Rigulite Archer/Rebuild Menu Scene again");
                return;
            }
            bool untitled = string.IsNullOrEmpty(active.path);
            if (untitled && active.isDirty) {
                Debug.LogWarning("[Archer] menu scene not made: save the scene that is open first");
                return;
            }
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, untitled ? NewSceneMode.Single : NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.012f, 0.022f, 0.035f);
            cam.fieldOfView = 28f;
            camGo.transform.position = new Vector3(0f, 1.3f, -5f);
            camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0.62f, 0f) - camGo.transform.position);
            camGo.AddComponent<AudioListener>();
            var menu = new GameObject("Menu").AddComponent<ArcherMenu>();
            var so = new SerializedObject(menu);
            so.FindProperty("_archerModel").objectReferenceValue = model;
            so.FindProperty("_controller").objectReferenceValue = ctrl;
            so.FindProperty("_atlas").objectReferenceValue = atlas;
            so.FindProperty("_gameScene").stringValue = Path.GetFileNameWithoutExtension(GameScenePath);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene, ScenePath);
            if (!untitled) {
                SceneManager.SetActiveScene(active);
                EditorSceneManager.CloseScene(scene, true);
            }
            Debug.Log("[Archer] menu scene saved: " + ScenePath);
        }

        private static void EnsureBuildSettings() {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) return;
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            bool hasGame = scenes.Any(s => s.path == GameScenePath) || AssetDatabase.LoadAssetAtPath<SceneAsset>(GameScenePath) == null;
            if (scenes.Count > 0 && scenes[0].path == ScenePath && scenes[0].enabled && hasGame)
                return;
            scenes.RemoveAll(s => s.path == ScenePath || s.path == GameScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(GameScenePath) != null)
                scenes.Insert(1, new EditorBuildSettingsScene(GameScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("[Archer] Build Settings: the menu scene comes first, the game scene after it");
        }

        /// A picture of the menu without entering Play (also from the command line:
        /// Unity -batchmode -projectPath . -executeMethod Art.RiguliteArcher.Editor.ArcherMenuSetup.RenderPreview -quit).
        /// Writes MenuPreview/menu_*.png next to Assets.
        [MenuItem("Tools/Rigulite Archer/Render Menu Preview")]
        public static void RenderPreview() {
            Run(false);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) {
                Debug.LogError("[Archer] menu preview: no menu scene");
                return;
            }
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var menu = Object.FindFirstObjectByType<ArcherMenu>();
            menu.Build();
            Dictionary<string, AnimationClip> motions = Motions();
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "MenuPreview");
            Directory.CreateDirectory(folder);
            var shots = new (string name, float time, Vector2 mouse, bool second, int w, int h)[] {
                ("menu_a", 1.3f, new Vector2(0.5f, 0.5f), true, 1920, 1080),
                ("menu_b", 3.1f, new Vector2(0.95f, 0.5f), false, 1920, 1080),
                ("menu_wide", 2.2f, new Vector2(0.1f, 0.6f), true, 2560, 1080),
                ("menu_settings", 1.0f, new Vector2(0.5f, 0.1f), false, 1920, 1080),
            };
            Camera cam = menu.View;
            foreach (var shot in shots) {
                for (int i = 0; i < Clips.Length; i++) {
                    GameObject archer = menu.ArcherAt(i);
                    if (archer != null && motions.TryGetValue(Clips[i].clip, out AnimationClip clip))
                        clip.SampleAnimation(archer, shot.time + i * 0.9f);
                }
                menu.ShowSecond(shot.second);
                menu.ShowThird(shot.second);
                menu.ShowSettings(shot.name == "menu_settings");
                foreach (ArcherFoldArms fold in Object.FindObjectsByType<ArcherFoldArms>(FindObjectsSortMode.None)) fold.Apply(shot.time);
                foreach (ParticleSystem ps in menu.GetComponentsInChildren<ParticleSystem>())
                    ps.Simulate(2f + shot.time, true, true);
                var rt = new RenderTexture(shot.w, shot.h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                cam.targetTexture = rt;
                menu.Tick(shot.time, shot.mouse, 0f);
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(shot.w, shot.h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, shot.w, shot.h), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;
                File.WriteAllBytes(Path.Combine(folder, shot.name + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
            Debug.Log("[Archer] menu preview written to " + folder);
            // the built menu is not saved into the scene
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
