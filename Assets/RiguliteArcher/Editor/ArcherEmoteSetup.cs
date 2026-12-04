using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Art.RiguliteArcher.Editor {
    /// Wires the emotes into the project once SK_RiguliteArcher.fbx has been re-exported with them:
    ///  - the Archer_Emote_* takes become clips EmoteFacepalm, EmoteAngry, EmoteDance (the dance loops) and animator
    ///    states of the same names (ArcherController plays them by name from the emote wheel);
    ///  - the wheel's pictograms in Resources/ArcherEmotes are imported crisp (no mip maps, no compression).
    /// Runs by itself after a script reload and whenever the FBX changes; idempotent.
    [InitializeOnLoad]
    public static class ArcherEmoteSetup {
        private const string FbxPath = "Assets/RiguliteArcher/Models/SK_RiguliteArcher.fbx";
        private const string ControllerPath = "Assets/RiguliteArcher/Animations/AC_RiguliteArcher.controller";
        private const string IconFolder = "Assets/RiguliteArcher/Resources/ArcherEmotes";
        private const string UiFolder = "Assets/RiguliteArcher/Resources/ArcherUi";   // the controls scroll (ArcherControlsScroll)
        private const string SkillIconFolder = "Assets/RiguliteArcher/Resources/ArcherSkills";   // the staff's Q / E pictograms
        // take "Archer_Emote_" + name -> clip and state "Emote" + name
        private static readonly string[] Clips = { "Facepalm", "Angry", "Dance" };
        private static readonly string[] Looping = { "Dance" };

        static ArcherEmoteSetup() {
            EditorApplication.delayCall += RunWhenEditing;
            EditorApplication.playModeStateChanged += s => {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RunWhenEditing;
            };
        }

        private static void RunWhenEditing() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            try { Run(); } catch (System.Exception e) { Debug.LogWarning("[Archer] emote setup failed: " + e); }
        }

        private class Watcher : AssetPostprocessor {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
                if (System.Array.IndexOf(imported, FbxPath) >= 0)
                    EditorApplication.delayCall += RunWhenEditing;
            }
        }

        [MenuItem("Tools/Rigulite Archer/Set Up Emotes")]
        public static void Run() {
            EnsureIcons();
            EnsureClips();
            EnsureStates();
        }

        private static void EnsureIcons() {
            string[] folders = new[] { IconFolder, SkillIconFolder, UiFolder }.Where(AssetDatabase.IsValidFolder).ToArray();
            if (folders.Length == 0) return;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", folders)) {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter imp) continue;
                if (!imp.mipmapEnabled && imp.alphaIsTransparency && imp.textureCompression == TextureImporterCompression.Uncompressed
                    && imp.npotScale == TextureImporterNPOTScale.None && imp.wrapMode == TextureWrapMode.Clamp)
                    continue;
                imp.mipmapEnabled = false;
                imp.alphaIsTransparency = true;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
        }

        private static void EnsureClips() {
            if (AssetImporter.GetAtPath(FbxPath) is not ModelImporter imp)
                return;
            List<ModelImporterClipAnimation> clips = imp.clipAnimations.ToList();
            ModelImporterClipAnimation like = clips.FirstOrDefault(x => x.name == "Idle");
            bool changed = false;
            foreach (string c in Clips) {
                string name = "Emote" + c;
                ModelImporterClipAnimation src = imp.defaultClipAnimations.FirstOrDefault(x => x.takeName.EndsWith("Archer_Emote_" + c));
                if (src == null) continue;   // FBX not re-exported yet
                ModelImporterClipAnimation have = clips.FirstOrDefault(x => x.name == name);
                if (have != null) {
                    changed |= ArcherJumpSetup.SyncRange(have, src);   // a take that changed its length
                    continue;
                }
                src.name = name;
                src.loopTime = System.Array.IndexOf(Looping, c) >= 0;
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
            Debug.Log("[Archer] emote clips added to the FBX import settings");
        }

        private static void EnsureStates() {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) return;
            Dictionary<string, AnimationClip> motions = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
            bool changed = false;
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            for (int i = 0; i < Clips.Length; i++) {
                string name = "Emote" + Clips[i];
                if (!motions.TryGetValue(name, out AnimationClip clip)) continue;
                AnimatorState st = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
                if (st == null) {
                    st = sm.AddState(name, new Vector3(1280, 40 + i * 60, 0));
                    changed = true;
                }
                if (st.motion != clip) { st.motion = clip; changed = true; }
                if (!st.writeDefaultValues) { st.writeDefaultValues = true; changed = true; }
            }
            if (!changed) return;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log("[Archer] emote states added to the animator controller");
        }
    }
}
