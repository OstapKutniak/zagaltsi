using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackVisual = RSG.Archer.Characters.ArcherCharacterVisual;

namespace Art.RiguliteArcher.Editor {
    /// Turns Models/SK_RiguliteTurret.fbx (the plant turret) into an enemy: names its clips, makes the material, the
    /// eye mask, the animator controller (Idle, Move, Attack, Hit, Defeat like the pack's enemies, plus Emerge - the
    /// default state, so a fresh one is under the floor from its first frame - and Burrow; a Blink layer on the eyes)
    /// and the prefab P_RiguliteArcher_Turret, then hands it to the room kit. Runs by itself after a script reload;
    /// idempotent. The prefab is built once ("Rebuild Plant Turret Prefab" builds it anew).
    [InitializeOnLoad]
    public static class ArcherPlantTurretSetup {
        private const string Dir = "Assets/RiguliteArcher/";
        private const string FbxPath = Dir + "Models/SK_RiguliteTurret.fbx";
        private const string TexturePath = Dir + "Textures/T_RiguliteTurret_BaseColor.png";
        private const string MaterialPath = Dir + "Materials/M_RiguliteTurret.mat";
        private const string ShadowMaterialPath = Dir + "Materials/M_RiguliteArcher_BlobShadow.mat";
        private const string MaskPath = Dir + "Animations/AM_RiguliteTurret_Eyes.mask";
        private const string ControllerPath = Dir + "Animations/AC_RiguliteTurret.controller";
        public const string PrefabPath = Dir + "Prefabs/P_RiguliteArcher_Turret.prefab";
        private const string WispPath = "Assets/RetroStyleGames/RogueliteArcherKit/URP/Characters/Prefabs/P_RSG_Archer_Wisp.prefab";
        private const string ShaderName = "RiguliteArcher/Creature Unlit";
        private static readonly Color ChargeColor = new(0.55f, 2.2f, 0.35f, 1f);   // HDR green

        // take "…PlantTurret_<name>" -> clip "PlantTurret_<name>"
        private static readonly string[] Clips = { "Idle", "Emerge", "Burrow", "Attack", "Hit", "Death", "Blink" };
        // animator state (what ArcherCharacterVisual.Play is called with) -> clip; the first is the default state
        private static readonly (string state, string clip)[] States = {
            ("Emerge", "PlantTurret_Emerge"), ("Idle", "PlantTurret_Idle"), ("Move", "PlantTurret_Idle"),
            ("Attack", "PlantTurret_Attack"), ("Hit", "PlantTurret_Hit"), ("Defeat", "PlantTurret_Death"),
            ("Burrow", "PlantTurret_Burrow")
        };

        static ArcherPlantTurretSetup() {
            EditorApplication.delayCall += RunWhenEditing;
            EditorApplication.playModeStateChanged += s => {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RunWhenEditing;
            };
        }

        private static void RunWhenEditing() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            try { Run(false); } catch (System.Exception e) { Debug.LogWarning("[Archer] plant turret setup failed: " + e); }
        }

        private class Watcher : AssetPostprocessor {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
                if (System.Array.IndexOf(imported, FbxPath) >= 0)
                    EditorApplication.delayCall += RunWhenEditing;
            }
        }

        [MenuItem("Tools/Rigulite Archer/Set Up Plant Turret")]
        public static void RunFromMenu() => Run(false);

        [MenuItem("Tools/Rigulite Archer/Rebuild Plant Turret Prefab")]
        public static void Rebuild() => Run(true);

        private static void Run(bool rebuild) {
            if (!EnsureImport())
                return;   // no turret here, or it is being imported again (the watcher calls back)
            EnsureTexture();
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
                string name = "PlantTurret_" + c;
                bool loop = c == "Idle";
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

        /// A texture that came with a hand-written .meta may be imported as a cubemap: make sure it is plain 2D.
        private static void EnsureTexture() {
            if (AssetImporter.GetAtPath(TexturePath) is TextureImporter imp && imp.textureShape != TextureImporterShape.Texture2D) {
                imp.textureShape = TextureImporterShape.Texture2D;
                imp.SaveAndReimport();
            }
        }

        private static Material EnsureMaterial() {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return null;
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bool dirty = false;
            if (material == null) {
                material = new Material(shader) { name = "M_RiguliteTurret" };
                if (material.HasProperty("_ChargeColor")) material.SetColor("_ChargeColor", ChargeColor);
                AssetDatabase.CreateAsset(material, MaterialPath);
                dirty = true;
            } else if (material.shader != shader && shader.name == ShaderName) {
                material.shader = shader;
                if (material.HasProperty("_ChargeColor")) material.SetColor("_ChargeColor", ChargeColor);
                dirty = true;
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (texture == null) {
                Debug.LogWarning("[Archer] plant turret: no 2D texture at " + TexturePath + " - it stays white");
            } else if (material.GetTexture("_BaseMap") != texture) {
                material.SetTexture("_BaseMap", texture);
                dirty = true;
                Debug.Log("[Archer] plant turret material: texture set");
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
                mask = new AvatarMask { name = "AM_RiguliteTurret_Eyes" };
                AssetDatabase.CreateAsset(mask, MaskPath);
            }
            mask.transformCount = 0;
            mask.AddTransformPath(model.transform, true);
            int eyes = 0;
            for (int i = 0; i < mask.transformCount; i++) {
                string path = mask.GetTransformPath(i);
                string last = path.Split('/').Last().ToLowerInvariant();
                bool eye = last.StartsWith("eye");
                mask.SetTransformActive(i, eye);
                if (eye) eyes++;
            }
            if (eyes == 0) Debug.LogWarning("[Archer] plant turret: no eye bones found for the blink mask");
            EditorUtility.SetDirty(mask);
            AssetDatabase.SaveAssetIfDirty(mask);
            return mask;
        }

        private static AnimatorController EnsureController(AvatarMask mask) {
            Dictionary<string, AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
            if (!clips.ContainsKey("PlantTurret_Emerge") || !clips.ContainsKey("PlantTurret_Death")) {
                Debug.LogWarning("[Archer] plant turret: the model has no PlantTurret_Emerge / PlantTurret_Death clips (found: " + string.Join(", ", clips.Keys) + ")");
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
                if (i == 0 && sm.defaultState != st) {
                    sm.defaultState = st;
                    dirty = true;
                }
            }
            if (ctrl.layers.Length < 2 && clips.TryGetValue("PlantTurret_Blink", out AnimationClip blinkClip)) {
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

            var root = new GameObject("P_RiguliteArcher_Turret");
            try {
                if (wisp != null) root.layer = wisp.gameObject.layer;
                var plant = root.AddComponent<ArcherPlantTurretEnemy>();   // brings the CharacterController
                var cc = root.GetComponent<CharacterController>();

                var visualRoot = new GameObject("Visual");
                visualRoot.transform.SetParent(root.transform, false);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.name = "SK_RiguliteTurret";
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
                    if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;   // the death throws it on its side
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
                    go.transform.localScale = Vector3.one * 0.8f;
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
                visual.blinkInterval = new Vector2(2.5f, 5.5f);

                // the stump and the stem: what arrows hit
                cc.center = new Vector3(0f, 0.45f, 0f);
                cc.radius = 0.3f;
                cc.height = 0.9f;
                cc.stepOffset = 0.1f;
                cc.skinWidth = 0.02f;

                plant.body = visualRoot.transform;
                plant.shadow = shadow;
                plant.visual = visual;
                plant.hitVfx = wisp != null ? wisp.hitVfx : null;
                // rooted and sturdy: a wisp has 2 health, a gel 4; it doesn't move, so it doesn't get pushed either
                plant.maxHealth = 3;
                plant.moveSpeed = 0f;
                plant.turnSpeed = 170f;
                plant.aggroRadius = 9f;
                plant.wanderRadius = 0f;
                plant.hitStun = 0.45f;
                plant.knockback = 0f;
                plant.aimHeight = 0.55f;

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Vector3 size = bounds.size;
                string note = size.y < 0.3f || size.y > 2.5f ? "  <-- the size looks wrong: check the FBX scale" : "";
                Debug.Log("[Archer] plant turret prefab built: model " + size.x.ToString("F2") + " x " + size.y.ToString("F2") + " x " + size.z.ToString("F2")
                    + " m, clips on " + controller.layers.Length + " layer(s)" + note);
            } finally {
                Object.DestroyImmediate(root);
            }
        }
    }
}
