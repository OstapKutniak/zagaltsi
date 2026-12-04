using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Art.RiguliteArcher.Editor {
    /// Wires the staff into the project once SK_RiguliteArcher.fbx has been re-exported with it:
    ///  - the Archer_ST_* takes become clips STIdle, STRun, STShoot, ... (import settings) and animator states;
    ///  - M_RiguliteArcher_Staff (the archer's material with the staff atlas) is created and put on the staff parts
    ///    inside P_RiguliteArcher; the staff starts hidden (ArcherStaff shows it on R).
    /// Runs by itself after a script reload and whenever the FBX changes; idempotent.
    [InitializeOnLoad]
    public static class ArcherStaffSetup {
        private const string FbxPath = "Assets/RiguliteArcher/Models/SK_RiguliteArcher.fbx";
        private const string ControllerPath = "Assets/RiguliteArcher/Animations/AC_RiguliteArcher.controller";
        private const string PrefabPath = "Assets/RiguliteArcher/Prefabs/P_RiguliteArcher.prefab";
        private const string ArcherMaterialPath = "Assets/RiguliteArcher/Materials/M_RiguliteArcher.mat";
        private const string MaterialPath = "Assets/RiguliteArcher/Materials/M_RiguliteArcher_Staff.mat";
        private const string AtlasPath = "Assets/RiguliteArcher/Resources/ArcherStaff/T_RiguliteArcher_Staff.png";
        private const string PhaseParam = "JumpPhase";
        // bow clip -> its staff twin "ST" + name, taken from the take "Archer_ST_" + name
        // ("Rune" has no bow twin: it is the cast of the staff's rune blast)
        private static readonly string[] Clips = { "Idle", "Run", "Shoot", "DodgeRoll", "HitReact", "Death", "JumpStart", "JumpAir", "JumpLand", "Rune" };
        // clips without a state of their own: STJumpLand blends them by the landing force
        private static readonly string[] BlendClips = { "JumpLandSoft", "JumpLandHard" };

        static ArcherStaffSetup() {
            EditorApplication.delayCall += RunWhenEditing;
            EditorApplication.playModeStateChanged += s => {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RunWhenEditing;
            };
        }

        private static void RunWhenEditing() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            try { Run(); } catch (System.Exception e) { Debug.LogWarning("[Archer] staff setup failed: " + e); }
        }

        private class Watcher : AssetPostprocessor {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
                if (System.Array.IndexOf(imported, FbxPath) >= 0)
                    EditorApplication.delayCall += RunWhenEditing;
            }
        }

        [MenuItem("Tools/Rigulite Archer/Set Up Staff")]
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
                string name = "ST" + c;
                ModelImporterClipAnimation src = imp.defaultClipAnimations.FirstOrDefault(x => x.takeName.EndsWith("Archer_ST_" + c));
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
            Debug.Log("[Archer] staff clips added to the FBX import settings");
        }

        private static void EnsureStates() {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) return;
            Dictionary<string, AnimationClip> motions = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
            bool changed = false;
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            for (int i = 0; i < Clips.Length; i++) {
                string name = "ST" + Clips[i];
                if (!motions.TryGetValue(name, out AnimationClip clip)) continue;
                AnimatorState st = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
                if (st == null) {
                    st = sm.AddState(name, new Vector3(1020, 40 + i * 60, 0));
                    changed = true;
                }
                if (name == "STJumpLand" && motions.TryGetValue("STJumpLandSoft", out AnimationClip soft)
                    && motions.TryGetValue("STJumpLandHard", out AnimationClip hard))
                    changed |= ArcherJumpSetup.EnsureLandTree(ctrl, st, soft, clip, hard);
                else if (st.motion != clip) { st.motion = clip; changed = true; }
                bool timed = name == "STJumpAir";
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
            Debug.Log("[Archer] staff states added to the animator controller");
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
                Transform staff = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Archer_Staff");
                if (staff == null) return;   // model without the staff yet
                bool changed = false;
                foreach (Renderer r in staff.GetComponentsInChildren<Renderer>(true)) {
                    if (r.sharedMaterial == mat) continue;
                    r.sharedMaterial = mat;
                    changed = true;
                }
                if (staff.gameObject.activeSelf) {
                    staff.gameObject.SetActive(false);
                    changed = true;
                }
                if (changed) {
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    Debug.Log("[Archer] staff material assigned in " + PrefabPath);
                }
            } finally {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
