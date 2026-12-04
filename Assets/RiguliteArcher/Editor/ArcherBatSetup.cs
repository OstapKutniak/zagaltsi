using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackVisual = RSG.Archer.Characters.ArcherCharacterVisual;

namespace Art.RiguliteArcher.Editor {
    /// Turns Models/SK_RiguliteBat.fbx into an enemy: names its clips, makes the material, the eye mask, the animator
    /// controller (the state names the pack's enemies use: Idle, Move, Attack, Hit, Defeat + a Blink layer on the
    /// eyes) and the prefab P_RiguliteArcher_Bat, then hands the prefab to the room kit. Runs by itself after a script
    /// reload; idempotent. The prefab is built once: numbers changed in its inspector stay
    /// ("Rebuild Bat Prefab" in the menu builds it anew).
    [InitializeOnLoad]
    public static class ArcherBatSetup {
        private const string Dir = "Assets/RiguliteArcher/";
        private const string FbxPath = Dir + "Models/SK_RiguliteBat.fbx";
        private const string TexturePath = Dir + "Textures/T_RiguliteBat_BaseColor.png";
        private const string SwarmPath = Dir + "Resources/ArcherVfx/T_BatSwarm.png";
        private const string MaterialPath = Dir + "Materials/M_RiguliteBat.mat";
        private const string ShadowMaterialPath = Dir + "Materials/M_RiguliteArcher_BlobShadow.mat";
        private const string MaskPath = Dir + "Animations/AM_RiguliteBat_Eyes.mask";
        private const string ControllerPath = Dir + "Animations/AC_RiguliteBat.controller";
        public const string PrefabPath = Dir + "Prefabs/P_RiguliteArcher_Bat.prefab";
        private const string WispPath = "Assets/RetroStyleGames/RogueliteArcherKit/URP/Characters/Prefabs/P_RSG_Archer_Wisp.prefab";
        private const string ShaderName = "RiguliteArcher/Creature Unlit";

        // take "…Bat_<name>" -> clip "Bat_<name>"
        private static readonly string[] Clips = { "Idle", "Fly", "Attack", "Hit", "Death", "Blink" };
        // animator state (what ArcherCharacterVisual.Play is called with) -> clip
        private static readonly (string state, string clip)[] States = {
            ("Idle", "Bat_Idle"), ("Move", "Bat_Fly"), ("Attack", "Bat_Attack"), ("Hit", "Bat_Hit"), ("Defeat", "Bat_Death")
        };

        static ArcherBatSetup() {
            EditorApplication.delayCall += RunWhenEditing;
            EditorApplication.playModeStateChanged += s => {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RunWhenEditing;
            };
        }

        private static void RunWhenEditing() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            try { Run(false); } catch (System.Exception e) { Debug.LogWarning("[Archer] bat setup failed: " + e); }
        }

        private class Watcher : AssetPostprocessor {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
                if (System.Array.IndexOf(imported, FbxPath) >= 0)
                    EditorApplication.delayCall += RunWhenEditing;
            }
        }

        [MenuItem("Tools/Rigulite Archer/Set Up Bat")]
        public static void RunFromMenu() => Run(false);

        [MenuItem("Tools/Rigulite Archer/Rebuild Bat Prefab")]
        public static void Rebuild() => Run(true);

        private static void Run(bool rebuild) {
            if (!EnsureImport())
                return;   // no bat here, or it is being imported again (the watcher calls back)
            EnsureSwarmTexture();
            Material material = EnsureMaterial();
            AvatarMask mask = EnsureMask();
            AnimatorController controller = EnsureController(mask);
            if (material == null || controller == null)
                return;
            EnsurePrefab(material, controller, rebuild);
            ArcherDungeonSetup.Run();
        }

        // ------------------------------------------------------------------ the model
        private static bool EnsureImport() {
            if (AssetImporter.GetAtPath(FbxPath) is not ModelImporter imp)
                return false;
            bool changed = false;
            if (imp.animationType != ModelImporterAnimationType.Generic) { imp.animationType = ModelImporterAnimationType.Generic; changed = true; }
            if (imp.materialImportMode != ModelImporterMaterialImportMode.None) { imp.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
            if (!imp.importAnimation) { imp.importAnimation = true; changed = true; }

            ModelImporterClipAnimation[] takes = imp.defaultClipAnimations;
            List<ModelImporterClipAnimation> clips = imp.clipAnimations.ToList();
            foreach (string c in Clips) {
                string name = "Bat_" + c;
                bool loop = c is "Idle" or "Fly";
                ModelImporterClipAnimation src = takes.FirstOrDefault(x => x.takeName.EndsWith(name));
                ModelImporterClipAnimation have = clips.FirstOrDefault(x => x.name == name);
                if (have != null) {
                    if (have.loopTime != loop) { have.loopTime = loop; changed = true; }
                    continue;
                }
                if (src == null)
                    continue;
                src.name = name;
                src.loopTime = loop;
                clips.Add(src);
                changed = true;
            }
            if (changed) {
                imp.clipAnimations = clips.ToArray();
                imp.SaveAndReimport();
                return false;
            }
            return clips.Count > 0;
        }

        /// A texture that came with a two-line .meta is imported by this Unity as a cubemap: make sure both are plain 2D.
        private static void EnsureSwarmTexture() {
            if (AssetImporter.GetAtPath(TexturePath) is TextureImporter body && body.textureShape != TextureImporterShape.Texture2D) {
                body.textureShape = TextureImporterShape.Texture2D;
                body.SaveAndReimport();
            }
            if (AssetImporter.GetAtPath(SwarmPath) is not TextureImporter imp)
                return;
            if (imp.textureShape == TextureImporterShape.Texture2D && imp.alphaIsTransparency && imp.wrapMode == TextureWrapMode.Clamp && !imp.mipmapEnabled)
                return;
            imp.textureShape = TextureImporterShape.Texture2D;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
        }

        private static Material EnsureMaterial() {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return null;
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bool dirty = false;
            if (material == null) {
                material = new Material(shader) { name = "M_RiguliteBat" };
                AssetDatabase.CreateAsset(material, MaterialPath);
                dirty = true;
            } else if (material.shader != shader && shader.name == ShaderName) {
                material.shader = shader;
                dirty = true;
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (texture == null) {
                Debug.LogWarning("[Archer] bat: no 2D texture at " + TexturePath + " - the bat stays white");
            } else if (material.GetTexture("_BaseMap") != texture) {
                material.SetTexture("_BaseMap", texture);
                dirty = true;
                Debug.Log("[Archer] bat material: texture set");
            }
            if (dirty) {
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            return material;
        }

        /// only the eye bones: the Blink layer must not touch anything else
        private static AvatarMask EnsureMask() {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null)
                return null;
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask != null) {
                for (int i = 0; i < mask.transformCount; i++)
                    if (mask.GetTransformActive(i)) return mask;
            } else {
                mask = new AvatarMask { name = "AM_RiguliteBat_Eyes" };
                AssetDatabase.CreateAsset(mask, MaskPath);
            }
            mask.transformCount = 0;
            mask.AddTransformPath(model.transform, true);
            int eyes = 0;
            for (int i = 0; i < mask.transformCount; i++) {
                string path = mask.GetTransformPath(i);
                bool eye = path.Split('/').Any(part => part.ToLowerInvariant().StartsWith("eye"));
                mask.SetTransformActive(i, eye);
                if (eye) eyes++;
            }
            if (eyes == 0) Debug.LogWarning("[Archer] bat: no eye bones found for the blink mask");
            EditorUtility.SetDirty(mask);
            AssetDatabase.SaveAssetIfDirty(mask);
            return mask;
        }

        private static AnimatorController EnsureController(AvatarMask mask) {
            Dictionary<string, AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
            if (!clips.ContainsKey("Bat_Fly") || !clips.ContainsKey("Bat_Death")) {
                Debug.LogWarning("[Archer] bat: the model has no Bat_Fly / Bat_Death clips (found: " + string.Join(", ", clips.Keys) + ")");
                return null;
            }
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            bool dirty = false;
            if (ctrl == null) {
                ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
                dirty = true;
            }
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            for (int i = 0; i < States.Length; i++) {
                (string state, string clip) = States[i];
                AnimatorState st = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == state);
                if (st == null) {
                    st = sm.AddState(state, new Vector3(300, 40 + i * 60, 0));
                    dirty = true;
                }
                clips.TryGetValue(clip, out AnimationClip motion);
                if (st.motion != motion) {
                    st.motion = motion;
                    dirty = true;
                }
                if (state == "Idle" && sm.defaultState != st) {
                    sm.defaultState = st;
                    dirty = true;
                }
            }
            if (ctrl.layers.Length < 2 && clips.TryGetValue("Bat_Blink", out AnimationClip blinkClip)) {
                var layer = new AnimatorControllerLayer {
                    name = "Blink",
                    defaultWeight = 0f,
                    blendingMode = AnimatorLayerBlendingMode.Override,
                    avatarMask = mask,
                    stateMachine = new AnimatorStateMachine { name = "Blink", hideFlags = HideFlags.HideInHierarchy }
                };
                AssetDatabase.AddObjectToAsset(layer.stateMachine, ctrl);
                AnimatorState open = layer.stateMachine.AddState("Open", new Vector3(300, 40, 0));
                AnimatorState blink = layer.stateMachine.AddState("Blink", new Vector3(300, 100, 0));
                blink.motion = blinkClip;
                layer.stateMachine.defaultState = open;
                AnimatorStateTransition back = blink.AddTransition(open);
                back.hasExitTime = true;
                back.exitTime = 1f;
                back.duration = 0f;
                ctrl.AddLayer(layer);
                dirty = true;
            } else if (ctrl.layers.Length >= 2 && mask != null && ctrl.layers[1].avatarMask != mask) {
                AnimatorControllerLayer[] layers = ctrl.layers;
                layers[1].avatarMask = mask;
                ctrl.layers = layers;
                dirty = true;
            }
            if (dirty) {
                EditorUtility.SetDirty(ctrl);
                AssetDatabase.SaveAssetIfDirty(ctrl);
            }
            return ctrl;
        }

        // ------------------------------------------------------------------ the prefab
        private static void EnsurePrefab(Material material, AnimatorController controller, bool rebuild) {
            if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
                return;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null)
                return;
            var wisp = AssetDatabase.LoadAssetAtPath<PackEnemy>(WispPath);

            var root = new GameObject("P_RiguliteArcher_Bat");
            try {
                if (wisp != null) root.layer = wisp.gameObject.layer;
                var bat = root.AddComponent<ArcherBatEnemy>();           // brings the CharacterController
                var cc = root.GetComponent<CharacterController>();

                var visualRoot = new GameObject("Visual");
                visualRoot.transform.SetParent(root.transform, false);
                visualRoot.transform.localPosition = new Vector3(0f, bat.hover, 0f);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.name = "SK_RiguliteBat";
                instance.transform.SetParent(visualRoot.transform, false);
                var animator = instance.GetComponent<Animator>();
                if (animator == null) animator = instance.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                var bounds = new Bounds(Vector3.zero, Vector3.zero);
                bool measured = false;
                foreach (Renderer r in renderers) {
                    r.sharedMaterials = Enumerable.Repeat(material, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;   // the lunge throws the head 0.5 m out
                    if (measured) bounds.Encapsulate(r.bounds);
                    else bounds = r.bounds;
                    measured = true;
                }

                var shadowMaterial = AssetDatabase.LoadAssetAtPath<Material>(ShadowMaterialPath);
                Transform shadow = null;
                if (shadowMaterial != null) {
                    var go = new GameObject("Shadow");
                    go.transform.SetParent(root.transform, false);
                    go.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                    go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    go.transform.localScale = Vector3.one * 0.62f;
                    go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = shadowMaterial;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    shadow = go.transform;
                }

                var visual = root.AddComponent<PackVisual>();
                visual.animator = animator;
                visual.renderers = renderers;
                visual.blinkLayer = controller.layers.Length > 1 ? 1 : -1;
                visual.blinkInterval = new Vector2(3f, 6f);

                // the body of the bat in the air: what arrows hit and what stops at walls
                float mid = bat.hover + Mathf.Clamp(bounds.center.y - bat.hover, 0.15f, 0.45f);
                cc.center = new Vector3(0f, mid, 0f);
                cc.radius = 0.26f;
                cc.height = 0.62f;
                cc.stepOffset = 0.1f;
                cc.skinWidth = 0.02f;

                bat.body = visualRoot.transform;
                bat.shadow = shadow;
                bat.visual = visual;
                bat.hitVfx = wisp != null ? wisp.hitVfx : null;
                // the fast, fragile one: a wisp has 2 health and flies at 1.9 m/s, a gel 4 and 2.0, the archer runs at 2.6
                bat.maxHealth = 1;
                bat.moveSpeed = 3.4f;
                bat.turnSpeed = 540f;
                bat.aggroRadius = 8f;
                bat.wanderRadius = 1.5f;
                bat.hitStun = 0.3f;
                bat.knockback = 4f;
                bat.aimHeight = mid;

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Vector3 size = bounds.size;
                string note = size.y < 0.2f || size.y > 2f ? "  <-- the size looks wrong: check the FBX scale" : "";
                Debug.Log("[Archer] bat prefab built: model " + size.x.ToString("F2") + " x " + size.y.ToString("F2") + " x " + size.z.ToString("F2")
                    + " m, clips on " + controller.layers.Length + " layer(s), body at " + mid.ToString("F2") + " m" + note);
            } finally {
                Object.DestroyImmediate(root);
            }
        }
    }
}
