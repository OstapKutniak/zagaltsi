using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Art.RiguliteArcher.Editor {
    /// Wires the Revive clip into the project (ArcherRevive / ArcherController.Kneel play the animator state "Revive").
    /// The clip comes in its own FBX, SK_RiguliteArcher_Revive.fbx: only the rig with one take
    /// (96 frames at 30 fps, the friend is up on frame 75), made at home from Archer_Rigged.blend with the work PC's
    /// pose library (pose_lib / anims), so the character's own FBX and its other clips are not touched.
    ///  - the FBX is imported as Generic with the character's avatar, no materials; its take becomes clip "Revive"
    ///    with the same root settings as Idle;
    ///  - the archer's animator gets a state "Revive" with that clip.
    /// Runs by itself after a script reload and whenever the FBX changes; idempotent.
    [InitializeOnLoad]
    public static class ArcherReviveSetup {
        private const string FbxPath = "Assets/RiguliteArcher/Models/SK_RiguliteArcher_Revive.fbx";
        private const string CharacterFbx = "Assets/RiguliteArcher/Models/SK_RiguliteArcher.fbx";
        private const string ControllerPath = "Assets/RiguliteArcher/Animations/AC_RiguliteArcher.controller";
        private const string State = "Revive";

        static ArcherReviveSetup() {
            EditorApplication.delayCall += RunWhenEditing;
        }

        private static void RunWhenEditing() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            try { Run(); } catch (System.Exception e) { Debug.LogWarning("[Archer] revive setup failed: " + e); }
        }

        private class Watcher : AssetPostprocessor {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
                if (System.Array.IndexOf(imported, FbxPath) >= 0)
                    EditorApplication.delayCall += RunWhenEditing;
            }
        }

        [MenuItem("Tools/Rigulite Archer/Set Up Revive")]
        public static void Run() {
            EnsureImport();
            EnsureState();
        }

        private static void EnsureImport() {
            if (AssetImporter.GetAtPath(FbxPath) is not ModelImporter imp) return;
            var character = AssetImporter.GetAtPath(CharacterFbx) as ModelImporter;
            ModelImporterClipAnimation like = character != null ? character.clipAnimations.FirstOrDefault(x => x.name == "Idle") : null;
            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(CharacterFbx).OfType<Avatar>().FirstOrDefault();

            bool changed = false;
            if (imp.animationType != ModelImporterAnimationType.Generic) { imp.animationType = ModelImporterAnimationType.Generic; changed = true; }
            if (avatar != null && (imp.avatarSetup != ModelImporterAvatarSetup.CopyFromOther || imp.sourceAvatar != avatar)) {
                imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                imp.sourceAvatar = avatar;
                changed = true;
            }
            if (imp.materialImportMode != ModelImporterMaterialImportMode.None) { imp.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
            if (!imp.importAnimation) { imp.importAnimation = true; changed = true; }
            // the rig is the file's only root: without this Unity folds Archer_Rig into the root and its curves
            // (the axis turn) land on the archer himself, who then lies flat; paths must read Archer_Rig/Hips/...
            if (!imp.preserveHierarchy) { imp.preserveHierarchy = true; changed = true; }
            if (character != null && imp.useFileScale != character.useFileScale) { imp.useFileScale = character.useFileScale; changed = true; }

            // the take: Archer_Revive, or the file's only take (Blender may name it after the scene)
            ModelImporterClipAnimation[] takes = imp.defaultClipAnimations;
            ModelImporterClipAnimation src = takes.FirstOrDefault(x => x.takeName.EndsWith("Archer_Revive"))
                ?? (takes.Length == 1 ? takes[0] : null);
            if (src != null) {
                ModelImporterClipAnimation have = imp.clipAnimations.FirstOrDefault(x => x.name == State);
                if (have == null) {
                    src.name = State;
                    src.loopTime = false;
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
                    imp.clipAnimations = new[] { src };
                    changed = true;
                } else {
                    var clips = imp.clipAnimations;
                    if (ArcherJumpSetup.SyncRange(clips[0], src)) { imp.clipAnimations = clips; changed = true; }
                }
            }
            if (!changed) return;
            imp.SaveAndReimport();
            Debug.Log("[Archer] revive FBX import set up");
        }

        private static void EnsureState() {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == State);
            if (ctrl == null || clip == null) return;
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            AnimatorState st = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == State);
            bool changed = false;
            if (st == null) {
                st = sm.AddState(State, new Vector3(1280, 260, 0));
                changed = true;
            }
            if (st.motion != clip) { st.motion = clip; changed = true; }
            if (!st.writeDefaultValues) { st.writeDefaultValues = true; changed = true; }
            if (!changed) return;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log("[Archer] revive state added to the animator controller");
        }
    }
}
