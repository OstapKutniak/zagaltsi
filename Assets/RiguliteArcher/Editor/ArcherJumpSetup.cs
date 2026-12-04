using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Art.RiguliteArcher.Editor {
    /// Wires the jump clips (Archer_JumpStart / Archer_JumpAir / Archer_JumpLand* in SK_RiguliteArcher.fbx) into the
    /// import settings and the animator controller. Runs by itself after a script reload and whenever the FBX changes;
    /// idempotent. JumpAir is driven by the "JumpPhase" parameter (normalized time from vertical speed). The JumpLand
    /// state is a blend of the soft / plain / hard landing by "LandForce" (0..1, from the impact speed).
    [InitializeOnLoad]
    public static class ArcherJumpSetup {
        private const string FbxPath = "Assets/RiguliteArcher/Models/SK_RiguliteArcher.fbx";
        private const string ControllerPath = "Assets/RiguliteArcher/Animations/AC_RiguliteArcher.controller";
        public const string PhaseParam = "JumpPhase";
        public const string ForceParam = "LandForce";
        private static readonly string[] States = { "JumpStart", "JumpAir", "JumpLand" };
        private static readonly string[] Clips = { "JumpStart", "JumpAir", "JumpLand", "JumpLandSoft", "JumpLandHard" };

        static ArcherJumpSetup() {
            EditorApplication.delayCall += RunWhenEditing;
            EditorApplication.playModeStateChanged += s => {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RunWhenEditing;
            };
        }

        private static void RunWhenEditing() {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) Run();
        }

        /// the FBX was re-exported: wire the new takes as soon as we're out of Play mode
        private class Watcher : AssetPostprocessor {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
                if (System.Array.IndexOf(imported, FbxPath) >= 0)
                    EditorApplication.delayCall += RunWhenEditing;
            }
        }

        [MenuItem("Tools/Rigulite Archer/Set Up Jump Clips")]
        public static void Run() {
            if (EnsureClips()) {
                AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
            }
            EnsureStates();
        }

        private static bool EnsureClips() {
            if (AssetImporter.GetAtPath(FbxPath) is not ModelImporter imp)
                return false;
            List<ModelImporterClipAnimation> clips = imp.clipAnimations.ToList();
            bool changed = false;
            foreach (string c in Clips) {
                ModelImporterClipAnimation src = imp.defaultClipAnimations.FirstOrDefault(x => x.takeName.EndsWith("Archer_" + c));
                if (src == null) continue;   // FBX not re-exported yet
                ModelImporterClipAnimation have = clips.FirstOrDefault(x => x.name == c);
                if (have != null) {
                    changed |= SyncRange(have, src);
                    continue;
                }
                src.name = c;
                src.loopTime = false;
                src.keepOriginalPositionY = true;
                clips.Add(src);
                changed = true;
            }
            if (!changed) return false;
            imp.clipAnimations = clips.ToArray();
            imp.SaveAndReimport();
            Debug.Log("[Archer] jump clips added to the FBX import settings");
            return true;
        }

        /// a take that changed its length in a re-export: the clip keeps the frame range it was created with
        internal static bool SyncRange(ModelImporterClipAnimation clip, ModelImporterClipAnimation take) {
            if (Mathf.Approximately(clip.firstFrame, take.firstFrame) && Mathf.Approximately(clip.lastFrame, take.lastFrame))
                return false;
            clip.firstFrame = take.firstFrame;
            clip.lastFrame = take.lastFrame;
            return true;
        }

        internal static bool EnsureParameter(AnimatorController ctrl, string name, float value) {
            if (ctrl.parameters.Any(p => p.name == name)) return false;
            ctrl.AddParameter(new AnimatorControllerParameter {
                name = name, type = AnimatorControllerParameterType.Float, defaultFloat = value
            });
            return true;
        }

        /// the landing state: soft / plain / hard clips blended by LandForce (the tree lives inside the controller asset)
        internal static bool EnsureLandTree(AnimatorController ctrl, AnimatorState st, Motion soft, Motion mid, Motion hard) {
            bool changed = EnsureParameter(ctrl, ForceParam, 0.5f);
            Motion[] want = { soft, mid, hard };
            var tree = st.motion as BlendTree;
            if (tree != null && tree.blendParameter == ForceParam && tree.blendType == BlendTreeType.Simple1D
                && tree.children.Select(c => c.motion).SequenceEqual(want))
                return changed;
            if (tree == null) {
                tree = new BlendTree { name = st.name + "Blend", hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(tree, ctrl);
            }
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = ForceParam;
            tree.useAutomaticThresholds = false;
            tree.children = new[] {
                new ChildMotion { motion = soft, threshold = 0f, timeScale = 1f },
                new ChildMotion { motion = mid, threshold = 0.5f, timeScale = 1f },
                new ChildMotion { motion = hard, threshold = 1f, timeScale = 1f },
            };
            EditorUtility.SetDirty(tree);
            st.motion = tree;
            return true;
        }

        private static void EnsureStates() {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) return;
            var motions = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name);
            if (!States.All(motions.ContainsKey)) return;

            bool changed = false;
            if (ctrl.parameters.All(p => p.name != PhaseParam)) {
                ctrl.AddParameter(PhaseParam, AnimatorControllerParameterType.Float);
                changed = true;
            }
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            for (int i = 0; i < States.Length; i++) {
                string name = States[i];
                AnimatorState st = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
                if (st == null) {
                    st = sm.AddState(name, new Vector3(520, 40 + i * 70, 0));
                    changed = true;
                }
                if (name == "JumpLand" && motions.TryGetValue("JumpLandSoft", out AnimationClip soft)
                    && motions.TryGetValue("JumpLandHard", out AnimationClip hard))
                    changed |= EnsureLandTree(ctrl, st, soft, motions[name], hard);
                else if (st.motion != motions[name]) { st.motion = motions[name]; changed = true; }
                bool timed = name == "JumpAir";
                if (st.timeParameterActive != timed || (timed && st.timeParameter != PhaseParam)) {
                    st.timeParameterActive = timed;
                    st.timeParameter = timed ? PhaseParam : "";
                    changed = true;
                }
                st.writeDefaultValues = true;
            }
            if (!changed) return;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log("[Archer] jump states added to the animator controller");
        }
    }
}
