using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Art.RiguliteArcher.Editor {
    /// Wires the crossbow into the project once SK_RiguliteArcher.fbx has been re-exported with it:
    ///  - the Archer_CB_* takes become clips CBIdle, CBRun, CBShoot, ... (import settings) and animator states;
    ///  - M_RiguliteArcher_Crossbow (the archer's material with the crossbow atlas) is created and put on the crossbow
    ///    parts inside P_RiguliteArcher; the crossbow starts hidden (ArcherCrossbow shows it on R).
    /// Runs by itself after a script reload and whenever the FBX changes; idempotent.
    [InitializeOnLoad]
    public static class ArcherCrossbowSetup {
        private const string FbxPath = "Assets/RiguliteArcher/Models/SK_RiguliteArcher.fbx";
        private const string ControllerPath = "Assets/RiguliteArcher/Animations/AC_RiguliteArcher.controller";
        private const string PrefabPath = "Assets/RiguliteArcher/Prefabs/P_RiguliteArcher.prefab";
        private const string ArcherMaterialPath = "Assets/RiguliteArcher/Materials/M_RiguliteArcher.mat";
        private const string MaterialPath = "Assets/RiguliteArcher/Materials/M_RiguliteArcher_Crossbow.mat";
        private const string AtlasPath = "Assets/RiguliteArcher/Resources/ArcherCrossbow/T_RiguliteArcher_Crossbow.png";
        private const string PhaseParam = "JumpPhase";
        // bow clip -> its crossbow twin "CB" + name, taken from the take "Archer_CB_" + name
        private static readonly string[] Clips = { "Idle", "Run", "Shoot", "DodgeRoll", "HitReact", "Death", "JumpStart", "JumpAir", "JumpLand" };
        // clips without a state of their own: CBJumpLand blends them by the landing force
        private static readonly string[] BlendClips = { "JumpLandSoft", "JumpLandHard" };

        static ArcherCrossbowSetup() {
            EditorApplication.delayCall += RunWhenEditing;
            EditorApplication.playModeStateChanged += s => {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RunWhenEditing;
            };
        }

        private static void RunWhenEditing() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            try { Run(); } catch (System.Exception e) { Debug.LogWarning("[Archer] crossbow setup failed: " + e); }
        }

        private class Watcher : AssetPostprocessor {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
                if (System.Array.IndexOf(imported, FbxPath) >= 0)
                    EditorApplication.delayCall += RunWhenEditing;
            }
        }

        [MenuItem("Tools/Rigulite Archer/Set Up Crossbow")]
        public static void Run() {
            EnsureClips();
            EnsureStates();
            EnsurePrefab();
        }

        private static void EnsureClips() {
            if (AssetImporter.GetAtPath(FbxPath) is not ModelImporter imp)
                return;
            List<ModelImporterClipAnimation> clips = imp.clipAnimations.ToList();
            bool changed = false;
            foreach (string c in Clips.Concat(BlendClips)) {
                string name = "CB" + c;
                ModelImporterClipAnimation src = imp.defaultClipAnimations.FirstOrDefault(x => x.takeName.EndsWith("Archer_CB_" + c));
                if (src == null) continue;   // FBX not re-exported yet
                ModelImporterClipAnimation have = clips.FirstOrDefault(x => x.name == name);
                if (have != null) {
                    changed |= ArcherJumpSetup.SyncRange(have, src);   // a take that changed its length
                    continue;
                }
                ModelImporterClipAnimation like = clips.FirstOrDefault(x => x.name == c);
                src.name = name;
                src.loopTime = like != null ? like.loopTime : c is "Idle" or "Run";
                src.loopPose = like != null && like.loopPose;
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
            Debug.Log("[Archer] crossbow clips added to the FBX import settings");
        }

        private static void EnsureStates() {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) return;
            Dictionary<string, AnimationClip> motions = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
            bool changed = false;
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            for (int i = 0; i < Clips.Length; i++) {
                string name = "CB" + Clips[i];
                if (!motions.TryGetValue(name, out AnimationClip clip)) continue;
                AnimatorState st = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
                if (st == null) {
                    st = sm.AddState(name, new Vector3(780, 40 + i * 60, 0));
                    changed = true;
                }
                if (name == "CBJumpLand" && motions.TryGetValue("CBJumpLandSoft", out AnimationClip soft)
                    && motions.TryGetValue("CBJumpLandHard", out AnimationClip hard))
                    changed |= ArcherJumpSetup.EnsureLandTree(ctrl, st, soft, clip, hard);
                else if (st.motion != clip) { st.motion = clip; changed = true; }
                bool timed = name == "CBJumpAir";
                if (timed && ctrl.parameters.All(p => p.name != PhaseParam)) {
                    ctrl.AddParameter(PhaseParam, AnimatorControllerParameterType.Float);
                    changed = true;
                }
                if (st.timeParameterActive != timed || (timed && st.timeParameter != PhaseParam)) {
                    st.timeParameterActive = timed;
                    st.timeParameter = timed ? PhaseParam : "";
                    changed = true;
                }
                if (!st.writeDefaultValues) { st.writeDefaultValues = true; changed = true; }
            }
            if (!changed) return;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log("[Archer] crossbow states added to the animator controller");
        }

        private static void EnsurePrefab() {
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            var archer = AssetDatabase.LoadAssetAtPath<Material>(ArcherMaterialPath);
            if (atlas == null || archer == null) return;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null) {
                mat = new Material(archer);
                mat.SetTexture("_BaseMap", atlas);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", atlas);
                AssetDatabase.CreateAsset(mat, MaterialPath);
                Debug.Log("[Archer] created " + MaterialPath);
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) return;
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try {
                Transform crossbow = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Archer_Crossbow");
                if (crossbow == null) return;   // model without the crossbow yet
                bool changed = false;
                foreach (Renderer r in crossbow.GetComponentsInChildren<Renderer>(true)) {
                    if (r.sharedMaterial == mat) continue;
                    r.sharedMaterial = mat;
                    changed = true;
                }
                if (crossbow.gameObject.activeSelf) {
                    crossbow.gameObject.SetActive(false);
                    changed = true;
                }
                if (changed) {
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    Debug.Log("[Archer] crossbow material assigned in " + PrefabPath);
                }
            } finally {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
