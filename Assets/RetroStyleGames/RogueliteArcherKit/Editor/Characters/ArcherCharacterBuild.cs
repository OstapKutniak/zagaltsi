using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RSG.Archer.Characters;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RSG.Archer.Editor
{
    /// <summary>Re-runnable assembly of the character vertical slice (Gel, Wisp, Hero dummy).
    /// Source: Roguelite_Archer_Characters.blend -> Base/Characters/Models FBX. Never edits environment assets
    /// and never saves or closes the user's open scenes.</summary>
    public static class ArcherCharacterBuild
    {
        public const string R = "Assets/RetroStyleGames/RogueliteArcherKit";
        public const string Models = R + "/Base/Characters/Models";
        public const string Anim = R + "/Base/Characters/Animation";
        public const string Mats = R + "/URP/Characters/Materials";
        public const string Prefabs = R + "/URP/Characters/Prefabs";
        public const string VFX = R + "/URP/Characters/VFX";
        public const string ScenePath = R + "/URP/Scenes/Archer_CharacterTest_URP.unity";
        static string Out => Path.GetFullPath("../Context/Characters_20261126");

        // ------------------------------------------------------------------ entry points (bridge / menu)
        [MenuItem("Tools/RetroStyleGames/Archer/Characters/Build All")]
        public static string BuildAll()
        {
            var log = new List<string>();
            log.Add(BuildMaterials()); log.Add(ConfigureModels()); log.Add(BuildAnimators()); log.Add(BuildVfx()); log.Add(BuildPrefabs());
            // only our own assets are saved (SaveAssetIfDirty); never AssetDatabase.SaveAssets(), which would flush other people's unsaved edits
            return string.Join(" | ", log);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ materials
        static Material Mat(string name, string shader, Action<Material> setup)
        {
            EnsureFolder(Mats);
            string path = Mats + "/" + name + ".mat";
            var sh = Shader.Find(shader);
            if (!sh) throw new Exception("Missing shader " + shader);
            if (ShaderUtil.ShaderHasError(sh)) throw new Exception("Shader has errors: " + shader + " " + string.Join(";", ShaderUtil.GetShaderMessages(sh).Select(m => m.message + "@" + m.line)));
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            setup(m);
            EditorUtility.SetDirty(m); AssetDatabase.SaveAssetIfDirty(m);
            return m;
        }

        static Material Vfx(string name, int shape, bool additive, Color tint, float intensity, float soft, float core)
        {
            return Mat(name, "RetroStyleGames/Archer/VFX Particle", m =>
            {
                m.SetFloat("_Shape", shape); m.SetColor("_TintColor", tint); m.SetFloat("_Intensity", intensity);
                m.SetFloat("_Softness", soft); m.SetFloat("_CoreWhite", core);
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                m.renderQueue = 3100;
            });
        }

        public static string BuildMaterials()
        {
            Mat("M_RSG_Archer_Gel_Body_URP", "RetroStyleGames/Archer/Jelly", m => { m.SetFloat("_Opacity", 0.82f); m.SetColor("_BaseColor", new Color(0.06f, 0.62f, 1f)); m.SetColor("_DeepColor", new Color(0f, 0.22f, 0.62f)); });
            Mat("M_RSG_Archer_Wisp_Body_URP", "RetroStyleGames/Archer/Wisp Flame", m => { m.SetColor("_HeadColor", new Color(0.36f, 0.06f, 0.66f)); m.SetColor("_TailColor", new Color(0.62f, 0.10f, 0.80f)); m.SetColor("_ShadowColor", new Color(0.13f, 0.02f, 0.28f)); m.SetColor("_RimColor", new Color(0.85f, 0.30f, 1f)); m.SetColor("_GlowColor", new Color(0.75f, 0.15f, 1.2f)); m.SetFloat("_GlowStrength", 0.55f); });
            Mat("M_RSG_Archer_Character_Toon_URP", "RetroStyleGames/Archer/Character Toon", m => { });
            Mat("M_RSG_Archer_Character_Eyes_URP", "RetroStyleGames/Archer/Character Toon", m => { m.SetFloat("_SelfIllum", 0.2f); m.SetFloat("_Specular", 0.7f); m.SetFloat("_Gloss", 110); m.SetFloat("_RimStrength", 0f); });
            Vfx("M_RSG_Archer_VFX_FlameGlow_URP", 1, true, Color.white, 1.6f, 0.4f, 0.35f);
            Vfx("M_RSG_Archer_VFX_FlameSolid_URP", 1, false, Color.white, 1.0f, 0.15f, 0.25f);
            Vfx("M_RSG_Archer_VFX_Orb_URP", 0, true, Color.white, 1.4f, 0.5f, 0.5f);
            Vfx("M_RSG_Archer_VFX_Ring_URP", 2, true, Color.white, 1.4f, 0.25f, 0.2f);
            Vfx("M_RSG_Archer_VFX_Droplet_URP", 3, false, Color.white, 1.0f, 0.25f, 0.8f);
            return "materials ok";
        }

        static Material M(string name) { var m = AssetDatabase.LoadAssetAtPath<Material>(Mats + "/" + name + ".mat"); if (!m) throw new Exception("Missing material " + name); return m; }

        // ------------------------------------------------------------------ model import
        static readonly string[] Loops = { "_Idle", "_Move", "_Run" };

        public static string ConfigureModels()
        {
            var report = new List<string>();
            foreach (var n in new[] { "Gel", "Wisp", "Hero" })
            {
                string path = Models + "/SK_RSG_Archer_" + n + ".fbx";
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                if (mi == null) throw new Exception("Missing model " + path);
                mi.globalScale = 1; mi.useFileScale = true;
                mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false; mi.importVisibility = false;
                mi.meshCompression = ModelImporterMeshCompression.Off; mi.isReadable = false;
                mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.None;
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = true; mi.animationCompression = ModelImporterAnimationCompression.Off;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                var clips = new List<ModelImporterClipAnimation>();
                foreach (var c in mi.defaultClipAnimations)
                {
                    string clean = c.takeName.Substring(c.takeName.LastIndexOf('|') + 1);
                    c.name = clean;
                    c.loopTime = Loops.Any(s => clean.EndsWith(s));
                    c.loopPose = false;
                    c.keepOriginalOrientation = c.keepOriginalPositionY = c.keepOriginalPositionXZ = true;
                    c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = false;
                    clips.Add(c);
                }
                mi.clipAnimations = clips.ToArray();
                string body = n == "Hero" ? null : "M_RSG_Archer_" + n + "_Body";
                foreach (var key in mi.GetExternalObjectMap().Keys.ToList()) mi.RemoveRemap(key);
                if (body != null) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), body), M(body + "_URP"));
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_RSG_Archer_Character_VertexColor"),
                    M(n == "Hero" ? "M_RSG_Archer_Character_Toon_URP" : "M_RSG_Archer_Character_Eyes_URP"));
                mi.SaveAndReimport();
                report.Add(n + ":" + clips.Count + " clips");
            }
            {
                string path = Models + "/SM_RSG_Archer_Arrow.fbx";
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                mi.animationType = ModelImporterAnimationType.None; mi.importAnimation = false;
                mi.importCameras = false; mi.importLights = false; mi.importVisibility = false; mi.importBlendShapes = false;
                mi.importTangents = ModelImporterTangents.None;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                foreach (var key in mi.GetExternalObjectMap().Keys.ToList()) mi.RemoveRemap(key);
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_RSG_Archer_Character_VertexColor"), M("M_RSG_Archer_Character_Toon_URP"));
                mi.SaveAndReimport();
            }
            return "models ok " + string.Join(",", report);
        }

        static AnimationClip Clip(string model, string name)
        {
            var c = AssetDatabase.LoadAllAssetsAtPath(model).OfType<AnimationClip>().FirstOrDefault(x => x.name == name);
            if (!c) throw new Exception("Missing clip " + name + " in " + model);
            return c;
        }

        // ------------------------------------------------------------------ animators
        static string RelPath(Transform t, Transform root)
        {
            var parts = new List<string>();
            for (; t && t != root; t = t.parent) parts.Add(t.name);
            parts.Reverse(); return string.Join("/", parts);
        }

        static AvatarMask EyeMask(string character, GameObject model)
        {
            string path = Anim + "/AM_RSG_Archer_" + character + "_Eyes.mask";
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
            if (!mask) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, path); }
            var ts = model.GetComponentsInChildren<Transform>(true).Where(t => t != model.transform).ToArray();
            mask.transformCount = ts.Length;
            for (int i = 0; i < ts.Length; i++) { mask.SetTransformPath(i, RelPath(ts[i], model.transform)); mask.SetTransformActive(i, ts[i].name.StartsWith("Eye")); }
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++) mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            EditorUtility.SetDirty(mask); AssetDatabase.SaveAssetIfDirty(mask);
            return mask;
        }

        static AnimatorController Controller(string character, string[][] states, bool blink)
        {
            EnsureFolder(Anim);
            string model = Models + "/SK_RSG_Archer_" + character + ".fbx";
            string path = Anim + "/AC_RSG_Archer_" + character + ".controller";
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (!ac) ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            while (ac.layers.Length > 0) ac.RemoveLayer(0);
            ac.AddLayer("Base");
            var sm = ac.layers[0].stateMachine;
            foreach (var s in sm.states.ToArray()) sm.RemoveState(s.state);
            AnimatorState first = null;
            foreach (var s in states)
            {
                var st = sm.AddState(s[0]);
                st.motion = Clip(model, "A_RSG_Archer_" + character + "_" + s[1]);
                st.writeDefaultValues = true;
                if (first == null) first = st;
            }
            sm.defaultState = first;
            if (blink)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(model);
                var mask = EyeMask(character, go);
                var bsm = new AnimatorStateMachine { name = "Blink", hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(bsm, ac);
                var layer = new AnimatorControllerLayer { name = "Blink", defaultWeight = 0f, blendingMode = AnimatorLayerBlendingMode.Override, avatarMask = mask, stateMachine = bsm };
                ac.AddLayer(layer);
                var open = bsm.AddState("Open"); open.writeDefaultValues = false;
                var b = bsm.AddState("Blink"); b.motion = Clip(model, "A_RSG_Archer_" + character + "_Blink"); b.writeDefaultValues = false;
                var tr = b.AddTransition(open); tr.hasExitTime = true; tr.exitTime = 1f; tr.duration = 0f;
                bsm.defaultState = open;
            }
            EditorUtility.SetDirty(ac); AssetDatabase.SaveAssetIfDirty(ac);
            return ac;
        }

        public static string BuildAnimators()
        {
            Controller("Gel", new[] { new[] { "Idle", "Idle" }, new[] { "Move", "Move" }, new[] { "Attack", "Attack" }, new[] { "Hit", "Hit" }, new[] { "Defeat", "Defeat" } }, true);
            Controller("Wisp", new[] { new[] { "Idle", "Idle" }, new[] { "Move", "Move" }, new[] { "Attack", "Attack" }, new[] { "Hit", "Hit" }, new[] { "Defeat", "Defeat" } }, true);
            Controller("Hero", new[] { new[] { "Idle", "Idle" }, new[] { "Run", "Run" }, new[] { "Shoot", "Shoot" }, new[] { "Hit", "Hit" }, new[] { "Defeat", "Defeat" } }, false);
            // only our own assets are saved (SaveAssetIfDirty); never AssetDatabase.SaveAssets(), which would flush other people's unsaved edits
            return "animators ok";
        }

        // ------------------------------------------------------------------ VFX
        static Gradient Grad(Color a, Color b, float a0 = 1, float a1 = 0, float mid = 0.6f)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0), new GradientColorKey(b, 1) },
                      new[] { new GradientAlphaKey(a0, 0), new GradientAlphaKey(a0, mid), new GradientAlphaKey(a1, 1) });
            return g;
        }

        class PS
        {
            public string name; public Material mat; public bool world = true, loop = false, flat = false;
            public float duration = 1, rate = 0; public int burst = 0, max = 200;
            public Vector2 life = new Vector2(0.5f, 0.8f), speed = new Vector2(0, 0), size = new Vector2(0.1f, 0.1f);
            public Gradient color; public Color start = Color.white; public AnimationCurve sizeOverLife;
            public ParticleSystemShapeType shape = ParticleSystemShapeType.Sphere; public float radius = 0.05f, angle = 25;
            public Vector3 velocity = Vector3.zero, shapeRot = Vector3.zero; public float gravity = 0, drag = 0, noise = 0;
            public float distanceRate = 0; public float rotationRange = 0;
        }

        static ParticleSystem Make(Transform parent, PS c)
        {
            var go = new GameObject(c.name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = c.duration; main.loop = c.loop; main.playOnAwake = true; main.maxParticles = c.max;
            main.startLifetime = new ParticleSystem.MinMaxCurve(c.life.x, c.life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(c.speed.x, c.speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(c.size.x, c.size.y);
            main.startColor = c.start;
            main.gravityModifier = c.gravity;
            main.simulationSpace = c.world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            if (c.rotationRange > 0) main.startRotation = new ParticleSystem.MinMaxCurve(-c.rotationRange * Mathf.Deg2Rad, c.rotationRange * Mathf.Deg2Rad);
            if (c.flat) { main.startRotation3D = true; main.startRotationX = new ParticleSystem.MinMaxCurve(90 * Mathf.Deg2Rad); main.startRotationY = 0; main.startRotationZ = 0; }
            var em = ps.emission;
            em.rateOverTime = c.rate; em.rateOverDistance = c.distanceRate;
            em.SetBursts(c.burst > 0 ? new[] { new ParticleSystem.Burst(0, (short)c.burst) } : new ParticleSystem.Burst[0]);
            var sh = ps.shape; sh.enabled = true; sh.shapeType = c.shape; sh.radius = c.radius; sh.angle = c.angle; sh.rotation = c.shapeRot;
            if (c.color != null) { var col = ps.colorOverLifetime; col.enabled = true; col.color = new ParticleSystem.MinMaxGradient(c.color); }
            var sol = ps.sizeOverLifetime; sol.enabled = c.sizeOverLife != null;
            if (c.sizeOverLife != null) sol.size = new ParticleSystem.MinMaxCurve(1, c.sizeOverLife);
            var vol = ps.velocityOverLifetime; vol.enabled = c.velocity != Vector3.zero;
            if (vol.enabled) { vol.space = ParticleSystemSimulationSpace.World; vol.x = c.velocity.x; vol.y = c.velocity.y; vol.z = c.velocity.z; }
            var lim = ps.limitVelocityOverLifetime; lim.enabled = c.drag > 0; if (lim.enabled) { lim.drag = c.drag; lim.limit = 100; }
            var nz = ps.noise; nz.enabled = c.noise > 0; if (nz.enabled) { nz.strength = c.noise; nz.frequency = 1.5f; nz.scrollSpeed = 0.6f; }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = c.mat; r.renderMode = ParticleSystemRenderMode.Billboard;
            r.alignment = c.flat ? ParticleSystemRenderSpace.World : ParticleSystemRenderSpace.View;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.sortingFudge = 0;
            r.SetActiveVertexStreams(new List<ParticleSystemVertexStream> { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV, ParticleSystemVertexStream.StableRandomX });
            return ps;
        }

        static AnimationCurve Shrink() { return new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.2f, 1), new Keyframe(1, 0)); }
        static AnimationCurve Grow() { return new AnimationCurve(new Keyframe(0, 0.2f), new Keyframe(1, 1)); }
        static AnimationCurve Pop() { return new AnimationCurve(new Keyframe(0, 0.4f), new Keyframe(0.15f, 1), new Keyframe(1, 0.6f)); }

        static readonly Color Violet = new Color(0.62f, 0.18f, 1f), Magenta = new Color(0.95f, 0.3f, 0.95f), DeepViolet = new Color(0.35f, 0.05f, 0.6f);
        static readonly Color Cyan = new Color(0.35f, 0.85f, 1f), GelBlue = new Color(0.15f, 0.6f, 1f);

        static GameObject SaveRoot(GameObject root, string path)
        {
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var p = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return p;
        }

        static GameObject OneShot(string name, Action<Transform> fill)
        {
            var root = new GameObject(name);
            fill(root.transform);
            root.AddComponent<ArcherVfxAutoDestroy>();
            return SaveRoot(root, VFX + "/" + name + ".prefab");
        }

        public static string BuildVfx()
        {
            EnsureFolder(VFX);
            Material glow = M("M_RSG_Archer_VFX_FlameGlow_URP"), solid = M("M_RSG_Archer_VFX_FlameSolid_URP"), orb = M("M_RSG_Archer_VFX_Orb_URP"),
                ring = M("M_RSG_Archer_VFX_Ring_URP"), drop = M("M_RSG_Archer_VFX_Droplet_URP");

            // Wisp aura: detached flame flakes drifting up/back + soft glow (looping, child of the Body bone)
            {
                var root = new GameObject("P_RSG_Archer_VFX_WispAura");
                Make(root.transform, new PS { name = "Flakes", mat = solid, loop = true, rate = 16, life = new Vector2(0.7f, 1.2f), speed = new Vector2(0.2f, 0.5f), size = new Vector2(0.13f, 0.26f),
                    color = Grad(Magenta, Violet, 1, 0, 0.55f), sizeOverLife = Shrink(), radius = 0.17f, velocity = new Vector3(0, 0.55f, 0.15f), noise = 0.25f, rotationRange = 25 });
                Make(root.transform, new PS { name = "Embers", mat = glow, loop = true, rate = 10, life = new Vector2(0.35f, 0.6f), speed = new Vector2(0.1f, 0.3f), size = new Vector2(0.05f, 0.09f),
                    color = Grad(Magenta, Violet, 0.8f, 0, 0.4f), sizeOverLife = Shrink(), radius = 0.2f, velocity = new Vector3(0, 0.4f, 0), noise = 0.3f });
                Make(root.transform, new PS { name = "Glow", mat = orb, loop = true, world = false, rate = 5, life = new Vector2(0.6f, 0.8f), size = new Vector2(0.55f, 0.65f),
                    color = Grad(new Color(0.6f, 0.15f, 0.9f), DeepViolet, 0.16f, 0, 0.5f), radius = 0.01f });
                SaveRoot(root, VFX + "/P_RSG_Archer_VFX_WispAura.prefab");
            }
            // Wisp charge at the eye: converging sparks + growing core
            {
                var root = new GameObject("P_RSG_Archer_VFX_WispCharge");
                Make(root.transform, new PS { name = "Converge", mat = orb, world = false, loop = true, rate = 40, life = new Vector2(0.3f, 0.4f), speed = new Vector2(-1.3f, -1.0f), size = new Vector2(0.06f, 0.1f),
                    color = Grad(Magenta, Color.white, 1, 0.3f), radius = 0.45f });
                Make(root.transform, new PS { name = "Halo", mat = ring, world = false, loop = true, rate = 5, life = new Vector2(0.35f, 0.35f), size = new Vector2(0.7f, 0.7f),
                    color = Grad(Magenta, Violet, 0.9f, 0f), sizeOverLife = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0.25f)), radius = 0.001f });
                Make(root.transform, new PS { name = "Core", mat = orb, world = false, burst = 1, duration = 0.7f, life = new Vector2(0.7f, 0.7f), size = new Vector2(0.38f, 0.38f),
                    color = Grad(Magenta, new Color(1f, 0.8f, 1f), 0.9f, 0.9f), sizeOverLife = Grow(), radius = 0.001f });
                SaveRoot(root, VFX + "/P_RSG_Archer_VFX_WispCharge.prefab");
            }
            // Impacts / defeats
            var wispImpact = OneShot("P_RSG_Archer_VFX_WispImpact", t =>
            {
                Make(t, new PS { name = "Flames", mat = solid, burst = 16, duration = 0.5f, life = new Vector2(0.3f, 0.5f), speed = new Vector2(1.2f, 2.6f), size = new Vector2(0.1f, 0.2f), color = Grad(Magenta, Violet), sizeOverLife = Shrink(), radius = 0.05f, drag = 3, velocity = new Vector3(0, 0.8f, 0) });
                Make(t, new PS { name = "Ring", mat = ring, burst = 1, duration = 0.4f, life = new Vector2(0.3f, 0.3f), size = new Vector2(1.1f, 1.1f), color = Grad(Magenta, Violet), sizeOverLife = Grow(), radius = 0.001f });
                Make(t, new PS { name = "Flash", mat = orb, burst = 1, duration = 0.2f, life = new Vector2(0.14f, 0.14f), size = new Vector2(0.8f, 0.8f), color = Grad(Color.white, Magenta), radius = 0.001f });
            });
            var wispDefeat = OneShot("P_RSG_Archer_VFX_WispDefeat", t =>
            {
                var o = new GameObject("Offset"); o.transform.SetParent(t, false); o.transform.localPosition = new Vector3(0, 0.6f, 0);
                Make(o.transform, new PS { name = "Burst", mat = solid, burst = 26, duration = 1f, life = new Vector2(0.5f, 0.9f), speed = new Vector2(1.0f, 2.4f), size = new Vector2(0.1f, 0.22f), color = Grad(Magenta, DeepViolet), sizeOverLife = Shrink(), radius = 0.15f, drag = 2.5f, velocity = new Vector3(0, 1.2f, 0), rotationRange = 30 });
                Make(o.transform, new PS { name = "Rise", mat = glow, burst = 14, duration = 1.4f, life = new Vector2(0.9f, 1.4f), speed = new Vector2(0.2f, 0.6f), size = new Vector2(0.06f, 0.12f), color = Grad(Magenta, Violet), sizeOverLife = Shrink(), radius = 0.25f, velocity = new Vector3(0, 0.9f, 0), noise = 0.4f });
                Make(o.transform, new PS { name = "Flash", mat = orb, burst = 1, duration = 0.3f, life = new Vector2(0.25f, 0.25f), size = new Vector2(1.3f, 1.3f), color = Grad(Color.white, Violet), radius = 0.001f });
                Make(t, new PS { name = "GroundRing", mat = ring, burst = 1, flat = true, duration = 0.6f, life = new Vector2(0.5f, 0.5f), size = new Vector2(1.6f, 1.6f), color = Grad(Magenta, Violet), sizeOverLife = Grow(), radius = 0.001f });
            });
            var gelHit = OneShot("P_RSG_Archer_VFX_GelHit", t =>
            {
                Make(t, new PS { name = "Droplets", mat = drop, burst = 11, duration = 0.6f, life = new Vector2(0.35f, 0.6f), speed = new Vector2(1.4f, 2.8f), size = new Vector2(0.05f, 0.1f), color = Grad(Cyan, GelBlue, 1, 0, 0.7f), radius = 0.08f, gravity = 0.8f, shape = ParticleSystemShapeType.Hemisphere, shapeRot = new Vector3(-90, 0, 0) });
                Make(t, new PS { name = "Splash", mat = ring, burst = 1, duration = 0.3f, life = new Vector2(0.22f, 0.22f), size = new Vector2(0.7f, 0.7f), color = Grad(Color.white, Cyan), sizeOverLife = Grow(), radius = 0.001f });
            });
            var gelDefeat = OneShot("P_RSG_Archer_VFX_GelDefeat", t =>
            {
                Make(t, new PS { name = "Droplets", mat = drop, burst = 26, duration = 1f, life = new Vector2(0.5f, 0.9f), speed = new Vector2(1.8f, 3.6f), size = new Vector2(0.06f, 0.15f), color = Grad(Cyan, GelBlue, 1, 0, 0.75f), radius = 0.2f, gravity = 1.1f, shape = ParticleSystemShapeType.Hemisphere, shapeRot = new Vector3(-90, 0, 0) });
                Make(t, new PS { name = "GroundRing", mat = ring, burst = 1, flat = true, duration = 0.6f, life = new Vector2(0.45f, 0.45f), size = new Vector2(1.7f, 1.7f), color = Grad(Color.white, Cyan), sizeOverLife = Grow(), radius = 0.001f });
            });
            {
                var root = new GameObject("P_RSG_Archer_VFX_GelCharge");
                Make(root.transform, new PS { name = "TelegraphRing", mat = ring, world = false, flat = true, loop = true, rate = 3.5f, life = new Vector2(0.45f, 0.45f), size = new Vector2(1.5f, 1.5f),
                    color = Grad(new Color(0.6f, 0.95f, 1f), Cyan, 0.9f, 0.2f), sizeOverLife = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0.3f)), radius = 0.001f });
                Make(root.transform, new PS { name = "Sweat", mat = drop, world = true, loop = true, rate = 10, life = new Vector2(0.3f, 0.45f), speed = new Vector2(0.8f, 1.4f), size = new Vector2(0.035f, 0.06f),
                    color = Grad(Cyan, GelBlue), shape = ParticleSystemShapeType.Cone, angle = 35, radius = 0.12f, shapeRot = new Vector3(-90, 0, 0), gravity = 0.6f });
                root.transform.GetChild(0).localPosition = new Vector3(0, 0.02f, 0);
                root.transform.GetChild(1).localPosition = new Vector3(0, 0.38f, 0);
                SaveRoot(root, VFX + "/P_RSG_Archer_VFX_GelCharge.prefab");
            }
            var arrowHit = OneShot("P_RSG_Archer_VFX_ArrowHit", t =>
            {
                Make(t, new PS { name = "Sparks", mat = orb, burst = 9, duration = 0.3f, life = new Vector2(0.15f, 0.28f), speed = new Vector2(1.6f, 3.4f), size = new Vector2(0.04f, 0.07f), color = Grad(new Color(1f, 0.85f, 0.5f), new Color(1f, 0.5f, 0.2f)), radius = 0.03f, drag = 4 });
                Make(t, new PS { name = "Flash", mat = orb, burst = 1, duration = 0.15f, life = new Vector2(0.1f, 0.1f), size = new Vector2(0.45f, 0.45f), color = Grad(Color.white, new Color(1f, 0.8f, 0.5f)), radius = 0.001f });
            });

            // Hero arrow projectile
            {
                var root = new GameObject("P_RSG_Archer_Arrow");
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Models + "/SM_RSG_Archer_Arrow.fbx"));
                model.transform.SetParent(root.transform, false);
                AlignForward(model.transform);
                foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                var trail = Make(root.transform, new PS { name = "Trail", mat = orb, loop = true, distanceRate = 14, life = new Vector2(0.18f, 0.25f), size = new Vector2(0.06f, 0.08f), color = Grad(new Color(1f, 0.95f, 0.8f), new Color(1f, 0.6f, 0.3f), 0.6f, 0), radius = 0.01f, sizeOverLife = Shrink() });
                var a = root.AddComponent<ArcherArrow>();
                a.speed = 15; a.radius = 0.09f; a.lifetime = 1.6f; a.damage = 1; a.hitsEnemies = true; a.impactVfx = arrowHit; a.detachOnImpact = new[] { trail };
                SaveRoot(root, Prefabs + "/P_RSG_Archer_Arrow.prefab");
            }
            // Wisp fire bolt
            {
                var root = new GameObject("P_RSG_Archer_WispBolt");
                Make(root.transform, new PS { name = "Core", mat = orb, world = false, loop = true, rate = 28, life = new Vector2(0.12f, 0.18f), size = new Vector2(0.26f, 0.32f), color = Grad(new Color(0.95f, 0.55f, 1f), Violet, 0.9f, 0.3f), radius = 0.01f });
                Make(root.transform, new PS { name = "Body", mat = solid, world = false, loop = true, rate = 30, life = new Vector2(0.18f, 0.25f), speed = new Vector2(0.1f, 0.3f), size = new Vector2(0.2f, 0.3f), color = Grad(Violet, DeepViolet, 1, 0.2f), radius = 0.05f, sizeOverLife = Shrink(), rotationRange = 40 });
                var flames = Make(root.transform, new PS { name = "Trail", mat = solid, loop = true, distanceRate = 22, life = new Vector2(0.25f, 0.4f), speed = new Vector2(0.1f, 0.4f), size = new Vector2(0.09f, 0.17f), color = Grad(Magenta, DeepViolet), radius = 0.07f, sizeOverLife = Shrink(), velocity = new Vector3(0, 0.6f, 0), rotationRange = 30 });
                var sparks = Make(root.transform, new PS { name = "Sparks", mat = glow, loop = true, distanceRate = 10, life = new Vector2(0.3f, 0.5f), speed = new Vector2(0.2f, 0.6f), size = new Vector2(0.04f, 0.07f), color = Grad(Magenta, Violet), radius = 0.1f, noise = 0.6f });
                var a = root.AddComponent<ArcherArrow>();
                a.speed = 6.5f; a.radius = 0.14f; a.lifetime = 3f; a.damage = 1; a.hitsEnemies = false; a.impactVfx = wispImpact; a.detachOnImpact = new[] { flames, sparks };
                SaveRoot(root, Prefabs + "/P_RSG_Archer_WispBolt.prefab");
            }
            return "vfx ok";
        }

        // The arrow mesh points along -Y in Blender; rotate the model child so the tip looks down +Z.
        static void AlignForward(Transform model)
        {
            var mf = model.GetComponentInChildren<MeshFilter>();
            var b = mf.sharedMesh.bounds;
            model.localRotation = Quaternion.identity;
            // longest local axis -> forward; tip is the end with the narrow cone (negative side in Blender -Y)
            var verts = mf.sharedMesh.vertices;
            Vector3 longest = b.size.x > b.size.y && b.size.x > b.size.z ? Vector3.right : b.size.y > b.size.z ? Vector3.up : Vector3.forward;
            float minProj = verts.Min(v => Vector3.Dot(v, longest)), maxProj = verts.Max(v => Vector3.Dot(v, longest));
            // the arrow head sits at the far end opposite the fletching; the head end has fewer, narrower vertices
            int nearMin = verts.Count(v => Vector3.Dot(v, longest) < minProj + 0.05f), nearMax = verts.Count(v => Vector3.Dot(v, longest) > maxProj - 0.05f);
            Vector3 tipDirLocal = nearMin < nearMax ? -longest : longest;
            Vector3 tipWorld = mf.transform.TransformDirection(tipDirLocal);
            model.rotation = Quaternion.FromToRotation(tipWorld, model.parent.forward) * model.rotation;
        }

        // ------------------------------------------------------------------ character prefabs
        static GameObject Model(string character, Transform parent, string controller)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "/SK_RSG_Archer_" + character + ".fbx");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(src);
            model.transform.SetParent(parent, false);
            var an = model.GetComponent<Animator>(); if (!an) an = model.AddComponent<Animator>();
            an.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Anim + "/AC_RSG_Archer_" + controller + ".controller");
            an.avatar = AssetDatabase.LoadAllAssetsAtPath(Models + "/SK_RSG_Archer_" + character + ".fbx").OfType<Avatar>().First();
            an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>()) { smr.updateWhenOffscreen = true; smr.shadowCastingMode = ShadowCastingMode.On; }
            return model;
        }

        static Transform Find(Transform root, string name) { return root.GetComponentsInChildren<Transform>(true).First(t => t.name == name); }

        static SphereCollider Aggro(Transform root, ArcherEnemy enemy, float radius)
        {
            var go = new GameObject("AggroTrigger"); go.transform.SetParent(root, false);
            var sc = go.AddComponent<SphereCollider>(); sc.isTrigger = true; sc.radius = radius;
            var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            go.AddComponent<ArcherAggroTrigger>().enemy = enemy;
            return sc;
        }

        static T Vfx<T>(string name) where T : Object { var o = AssetDatabase.LoadAssetAtPath<T>(VFX + "/" + name + ".prefab"); if (!o) throw new Exception("Missing VFX " + name); return o; }

        public static string BuildPrefabs()
        {
            EnsureFolder(Prefabs);
            // Gel
            {
                var root = new GameObject("P_RSG_Archer_Gel");
                var cc = root.AddComponent<CharacterController>(); cc.center = new Vector3(0, 0.28f, 0); cc.radius = 0.27f; cc.height = 0.56f; cc.skinWidth = 0.02f; cc.stepOffset = 0.1f;
                var model = Model("Gel", root.transform, "Gel");
                var vis = root.AddComponent<ArcherCharacterVisual>(); vis.animator = model.GetComponent<Animator>(); vis.renderers = model.GetComponentsInChildren<Renderer>(); vis.blinkLayer = 1;
                var e = root.AddComponent<ArcherGelEnemy>();
                e.maxHealth = 4; e.moveSpeed = 2.0f; e.aggroRadius = 4.5f; e.aimHeight = 0.22f; e.visual = vis;
                e.hitVfx = Vfx<GameObject>("P_RSG_Archer_VFX_GelHit"); e.defeatVfx = Vfx<GameObject>("P_RSG_Archer_VFX_GelDefeat"); e.chargeVfx = Vfx<GameObject>("P_RSG_Archer_VFX_GelCharge");
                e.aggroTrigger = Aggro(root.transform, e, e.aggroRadius);
                SaveRoot(root, Prefabs + "/P_RSG_Archer_Gel.prefab");
            }
            // Wisp
            {
                var root = new GameObject("P_RSG_Archer_Wisp");
                var cc = root.AddComponent<CharacterController>(); cc.center = new Vector3(0, 0.6f, 0); cc.radius = 0.24f; cc.height = 0.6f; cc.skinWidth = 0.02f; cc.stepOffset = 0.05f;
                var model = Model("Wisp", root.transform, "Wisp");
                var body = Find(model.transform, "Tail_A");
                var aura = (GameObject)PrefabUtility.InstantiatePrefab(Vfx<GameObject>("P_RSG_Archer_VFX_WispAura"));
                aura.transform.SetParent(body, false); aura.transform.localPosition = Vector3.zero;
                var vis = root.AddComponent<ArcherCharacterVisual>(); vis.animator = model.GetComponent<Animator>(); vis.renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(); vis.blinkLayer = 1;
                var e = root.AddComponent<ArcherWispEnemy>();
                e.maxHealth = 2; e.moveSpeed = 1.9f; e.aggroRadius = 6f; e.aimHeight = 0.6f; e.visual = vis;
                e.eye = Find(model.transform, "Eye"); e.aura = aura.GetComponentInChildren<ParticleSystem>();
                e.projectilePrefab = AssetDatabase.LoadAssetAtPath<ArcherArrow>(Prefabs + "/P_RSG_Archer_WispBolt.prefab");
                e.chargeVfx = Vfx<GameObject>("P_RSG_Archer_VFX_WispCharge"); e.hitVfx = Vfx<GameObject>("P_RSG_Archer_VFX_WispImpact"); e.defeatVfx = Vfx<GameObject>("P_RSG_Archer_VFX_WispDefeat");
                e.aggroTrigger = Aggro(root.transform, e, e.aggroRadius);
                SaveRoot(root, Prefabs + "/P_RSG_Archer_Wisp.prefab");
            }
            // Hero
            {
                var root = new GameObject("P_RSG_Archer_Hero");
                var cc = root.AddComponent<CharacterController>(); cc.center = new Vector3(0, 0.43f, 0); cc.radius = 0.2f; cc.height = 0.86f; cc.skinWidth = 0.02f; cc.stepOffset = 0.15f;
                var model = Model("Hero", root.transform, "Hero");
                var vis = root.AddComponent<ArcherCharacterVisual>(); vis.animator = model.GetComponent<Animator>(); vis.renderers = model.GetComponentsInChildren<Renderer>(); vis.blinkLayer = -1;
                var muzzle = new GameObject("Muzzle").transform; muzzle.SetParent(root.transform, false); muzzle.localPosition = new Vector3(0, 0.45f, 0.4f);
                var h = root.AddComponent<ArcherHeroController>();
                h.visual = vis; h.muzzle = muzzle; h.arrowPrefab = AssetDatabase.LoadAssetAtPath<ArcherArrow>(Prefabs + "/P_RSG_Archer_Arrow.prefab");
                h.hitVfx = Vfx<GameObject>("P_RSG_Archer_VFX_ArrowHit");
                SaveRoot(root, Prefabs + "/P_RSG_Archer_Hero.prefab");
            }
            return "prefabs ok";
        }

        static GameObject P(string name) { var g = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "/" + name + ".prefab"); if (!g) throw new Exception("Missing prefab " + name); return g; }


        // ------------------------------------------------------------------ test scene
        static Scene LoadedOrOpen(string path, out bool openedHere)
        {
            var sc = SceneManager.GetSceneByPath(path);
            openedHere = !sc.isLoaded;
            if (openedHere) sc = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            return sc;
        }

        [MenuItem("Tools/RetroStyleGames/Archer/Characters/Build Test Scene")]
        public static string BuildScene()
        {
            var report = new List<string>();
            var prevActive = SceneManager.GetActiveScene();
            string courtyardPath = R + "/URP/Scenes/Archer_Courtyard_URP.unity";
            bool openedCourtyard;
            var court = LoadedOrOpen(courtyardPath, out openedCourtyard);
            var existing = SceneManager.GetSceneByPath(ScenePath);
            if (existing.isLoaded) EditorSceneManager.CloseScene(existing, true);
            var s = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                // lighting/render settings follow the Courtyard demo scene
                SceneManager.SetActiveScene(court);
                var ambMode = RenderSettings.ambientMode; var sky = RenderSettings.ambientSkyColor; var eq = RenderSettings.ambientEquatorColor; var gr = RenderSettings.ambientGroundColor;
                var ambLight = RenderSettings.ambientLight; var inten = RenderSettings.ambientIntensity; var box = RenderSettings.skybox; var fog = RenderSettings.fog; var fogColor = RenderSettings.fogColor;
                var fogMode = RenderSettings.fogMode; var fogStart = RenderSettings.fogStartDistance; var fogEnd = RenderSettings.fogEndDistance; var fogDensity = RenderSettings.fogDensity;
                var sub = RenderSettings.subtractiveShadowColor; var refl = RenderSettings.defaultReflectionMode;
                SceneManager.SetActiveScene(s);
                RenderSettings.ambientMode = ambMode; RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = eq; RenderSettings.ambientGroundColor = gr;
                RenderSettings.ambientLight = ambLight; RenderSettings.ambientIntensity = inten; RenderSettings.skybox = box; RenderSettings.fog = fog; RenderSettings.fogColor = fogColor;
                RenderSettings.fogMode = fogMode; RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd; RenderSettings.fogDensity = fogDensity;
                RenderSettings.subtractiveShadowColor = sub; RenderSettings.defaultReflectionMode = refl;

                Camera srcCam = null;
                foreach (var root in court.GetRootGameObjects())
                {
                    if (PrefabUtility.IsAnyPrefabInstanceRoot(root))
                    {
                        var src = PrefabUtility.GetCorrespondingObjectFromSource(root);
                        var inst = (GameObject)PrefabUtility.InstantiatePrefab(src, s);
                        inst.transform.SetPositionAndRotation(root.transform.position, root.transform.rotation); inst.transform.localScale = root.transform.localScale;
                        inst.name = root.name;
                        report.Add("prefab:" + root.name);
                    }
                    else if (root.GetComponent<Camera>() != null) { srcCam = root.GetComponent<Camera>(); }
                    else
                    {
                        var copy = Object.Instantiate(root); copy.name = root.name; SceneManager.MoveGameObjectToScene(copy, s);
                        report.Add("copy:" + root.name);
                    }
                }
                GameObject camGo = srcCam != null ? Object.Instantiate(srcCam.gameObject) : new GameObject("Main Camera", typeof(Camera));
                SceneManager.MoveGameObjectToScene(camGo, s);
                camGo.name = "Main Camera"; camGo.tag = "MainCamera";
                foreach (var mb in camGo.GetComponents<MonoBehaviour>()) if (mb.GetType() != typeof(UniversalAdditionalCameraData)) Object.DestroyImmediate(mb);
                var cam = camGo.GetComponent<Camera>(); cam.orthographic = false; cam.usePhysicalProperties = false; cam.lensShift = Vector2.zero; cam.ResetProjectionMatrix(); cam.rect = new Rect(0, 0, 1, 1); cam.fieldOfView = 38; cam.nearClipPlane = 0.3f; cam.farClipPlane = 80;
                var follow = camGo.AddComponent<ArcherTopDownCamera>();

                // walkable sample points on the arena floor
                var arena = s.GetRootGameObjects().First(g => g.name.StartsWith("P_RSG_Archer_Arena_"));
                Physics.SyncTransforms();
                var b = arena.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
                var pts = new List<Vector3>();
                for (float x = Mathf.Ceil(b.min.x) + 0.5f; x < b.max.x - 0.5f; x += 1f)
                    for (float z = Mathf.Ceil(b.min.z) + 0.5f; z < b.max.z - 0.5f; z += 1f)
                    {
                        RaycastHit hit;
                        if (!Physics.Raycast(new Vector3(x, 3f, z), Vector3.down, out hit, 6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (Mathf.Abs(hit.point.y) > 0.02f) continue;
                        if (Physics.CheckCapsule(new Vector3(x, 0.45f, z), new Vector3(x, 1.0f, z), 0.42f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        pts.Add(new Vector3(x, 0, z));
                    }
                if (pts.Count < 8) throw new Exception("Not enough walkable floor samples: " + pts.Count);
                var c = new Vector3(b.center.x, 0, b.center.z);
                Vector3 heroPos = pts.OrderBy(p => (p - new Vector3(c.x, 0, b.min.z + 2.0f)).sqrMagnitude).First();
                // spawns stay outside the aggro radius (Gel 4.5 m, Wisp 6 m) so the hero triggers them by approaching
                var chosen = new List<Vector3>();
                Func<float, Func<Vector3, float>, Vector3> pick = (minDist, score) => { var best = pts.Where(p => (p - heroPos).magnitude > minDist && chosen.All(q => (q - p).magnitude > 2.5f)).OrderByDescending(score).First(); chosen.Add(best); return best; };
                var gelA = pick(5.3f, p => -Mathf.Abs((p - heroPos).magnitude - 5.6f) - Mathf.Abs(p.x - c.x - 1.5f) * 0.4f);
                var gelB = pick(5.3f, p => -Mathf.Abs((p - heroPos).magnitude - 5.8f) - Mathf.Abs(p.x - c.x + 2.0f) * 0.4f);
                var wispA = pick(6.8f, p => (p.z - heroPos.z) - Mathf.Abs(p.x - c.x - 2.5f) * 0.6f);
                var wispB = pick(6.8f, p => (p.z - heroPos.z) - Mathf.Abs(p.x - c.x + 2.5f) * 0.6f);

                var hero = (GameObject)PrefabUtility.InstantiatePrefab(P("P_RSG_Archer_Hero"), s);
                hero.transform.position = heroPos;
                camGo.transform.position = heroPos + Vector3.forward * follow.lookAhead + follow.offset; camGo.transform.rotation = Quaternion.LookRotation(-follow.offset.normalized);
                follow.target = hero.transform;

                var dirGo = new GameObject("Character Test Director"); SceneManager.MoveGameObjectToScene(dirGo, s);
                var d = dirGo.AddComponent<ArcherCharacterTestDirector>();
                d.hero = hero.GetComponent<ArcherHeroController>();
                var start = new GameObject("HeroStart").transform; start.SetParent(dirGo.transform, false); start.position = heroPos;
                d.heroStart = start;
                var plan = new[] { "P_RSG_Archer_Gel", "P_RSG_Archer_Gel", "P_RSG_Archer_Wisp", "P_RSG_Archer_Wisp" };
                var where = new[] { gelA, gelB, wispA, wispB };
                for (int k = 0; k < plan.Length; k++)
                {
                    var sp = new GameObject("Spawn_" + plan[k].Replace("P_RSG_Archer_", "") + "_" + (char)('A' + k)).transform;
                    sp.SetParent(dirGo.transform, false); sp.position = where[k];
                    var look = heroPos - where[k]; look.y = 0; sp.rotation = Quaternion.LookRotation(look);
                    d.spawns.Add(new ArcherCharacterTestDirector.Spawn { prefab = P(plan[k]).GetComponent<ArcherEnemy>(), point = sp });
                }
                dirGo.AddComponent<ArcherCharacterAutoTest>();
                EditorSceneManager.MarkSceneDirty(s);
                if (!EditorSceneManager.SaveScene(s, ScenePath)) throw new Exception("Could not save " + ScenePath);
                report.Add("floorSamples=" + pts.Count + " hero=" + heroPos + " gels=" + gelA + gelB + " wisps=" + wispA + wispB);
            }
            finally
            {
                if (prevActive.IsValid() && prevActive.isLoaded) SceneManager.SetActiveScene(prevActive);
                EditorSceneManager.CloseScene(s, true);
                if (openedCourtyard) EditorSceneManager.CloseScene(court, true);
            }
            return string.Join("; ", report);
        }

        [MenuItem("Tools/RetroStyleGames/Archer/Characters/Build Temporary Test Player")]
        public static string BuildTestPlayer()
        {
            string outDir = Path.GetFullPath("../Context/Characters_20261126/_TestBuild");
            var opts = new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = Path.Combine(outDir, "ArcherCharacterTest.exe"), target = BuildTarget.StandaloneWindows64, options = BuildOptions.None };
            var rep = BuildPipeline.BuildPlayer(opts);
            return rep.summary.result + " errors=" + rep.summary.totalErrors + " time=" + rep.summary.totalTime + " size=" + rep.summary.totalSize;
        }

        // ------------------------------------------------------------------ showcase renders (temporary unsaved scene far from the arena)
        static Scene TempScene()
        {
            var s = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            return s;
        }

        static void CloseTemp(Scene s) { EditorSceneManager.CloseScene(s, true); }

        static void Render(Camera cam, string file, int w = 1400, int h = 900)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            rt.Create();
            var old = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                for (int i = 0; i < 2; i++) RenderPipeline.SubmitRenderRequest(cam, new UniversalRenderPipeline.SingleCameraRequest { destination = rt });
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally { RenderTexture.active = old; cam.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt); }
        }

        static readonly Vector3 Stage = new Vector3(1000, 0, 1000);

        static GameObject Place(Scene s, GameObject prefab, Vector3 local, float yaw)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, s);
            g.transform.SetPositionAndRotation(Stage + local, Quaternion.Euler(0, yaw, 0));
            return g;
        }

        static void Pose(GameObject character, string state, float time)
        {
            var an = character.GetComponentInChildren<Animator>();
            var clip = an.runtimeAnimatorController.animationClips.First(c => c.name.EndsWith("_" + state));
            clip.SampleAnimation(an.gameObject, Mathf.Min(time, clip.length));
        }

        static void Floor(Scene s, int nx, int nz)
        {
            var tiles = new[] { "BaseTile_A", "BaseTile_B", "BaseTile_C", "BaseTile_D" };
            for (int x = -nx; x < nx; x++)
                for (int z = -nz; z < nz; z++)
                {
                    var p = AssetDatabase.LoadAssetAtPath<GameObject>(R + "/URP/Prefabs/P_RSG_Archer_" + tiles[Mathf.Abs(x * 7 + z * 3) % 4] + ".prefab");
                    var g = (GameObject)PrefabUtility.InstantiatePrefab(p, s);
                    g.transform.position = Stage + new Vector3(x, 0, z);
                }
        }

        static Camera Cam(Scene s, Vector3 lookAt, Vector3 offset, float fov)
        {
            var go = new GameObject("ShowcaseCamera"); SceneManager.MoveGameObjectToScene(go, s);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = 0.05f; cam.farClipPlane = 60;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.16f, 0.22f, 0.2f);
            go.transform.position = Stage + lookAt + offset; go.transform.LookAt(Stage + lookAt);
            var data = go.GetComponent<UniversalAdditionalCameraData>(); if (!data) data = go.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            return cam;
        }

        static void Light(Scene s)
        {
            if (Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Any(l => l.type == LightType.Directional && l.isActiveAndEnabled)) return;
            var go = new GameObject("ShowcaseSun"); SceneManager.MoveGameObjectToScene(go, s);
            var l = go.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.3f; l.shadows = LightShadows.Soft;
            go.transform.rotation = Quaternion.Euler(50, -30, 0);
        }

        static void Simulate(GameObject root, float t)
        {
            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>()) ps.Simulate(t, false, true, true);
        }

        [MenuItem("Tools/RetroStyleGames/Archer/Characters/Render Showcase")]
        public static string RenderShowcase()
        {
            string dir = Path.Combine(Out, "Review", "Unity_Showcase");
            var s = TempScene();
            try
            {
                Light(s); Floor(s, 4, 3);
                var gel = Place(s, P("P_RSG_Archer_Gel"), new Vector3(-0.75f, 0, 0), 200);
                var wisp = Place(s, P("P_RSG_Archer_Wisp"), new Vector3(0.75f, 0, 0.1f), 160);
                var hero = Place(s, P("P_RSG_Archer_Hero"), new Vector3(0f, 0, -1.4f), 0);
                Pose(gel, "Idle", 0.3f); Pose(wisp, "Idle", 0.3f); Pose(hero, "Idle", 0.2f);
                Simulate(wisp, 2f);
                var cam = Cam(s, new Vector3(0, 0.35f, -0.2f), new Vector3(0.9f, 1.6f, -3.4f), 32);
                Render(cam, Path.Combine(dir, "Enemies_Closeup.png"));
                cam.transform.position = Stage + new Vector3(0, 0.3f, -0.3f) + new Vector3(0, 7.2f, -5f); cam.transform.LookAt(Stage + new Vector3(0, 0.3f, -0.3f)); cam.fieldOfView = 30;
                Render(cam, Path.Combine(dir, "TopDown_Game.png"));
                // single close-ups
                cam.fieldOfView = 24;
                cam.transform.position = gel.transform.position + new Vector3(0.6f, 1.0f, -1.9f); cam.transform.LookAt(gel.transform.position + Vector3.up * 0.2f);
                Render(cam, Path.Combine(dir, "Gel_Closeup.png"), 1000, 900);
                cam.transform.position = wisp.transform.position + new Vector3(0.4f, 1.3f, -2.2f); cam.transform.LookAt(wisp.transform.position + Vector3.up * 0.65f);
                Render(cam, Path.Combine(dir, "Wisp_Closeup.png"), 1000, 900);
                cam.transform.position = hero.transform.position + new Vector3(0.5f, 1.2f, -2.2f); cam.transform.LookAt(hero.transform.position + Vector3.up * 0.45f);
                Render(cam, Path.Combine(dir, "Hero_Closeup.png"), 1000, 900);
                hero.transform.rotation = Quaternion.Euler(0, 200, 0);
                cam.transform.position = hero.transform.position + new Vector3(0.45f, 1.05f, -1.9f); cam.transform.LookAt(hero.transform.position + Vector3.up * 0.5f);
                Render(cam, Path.Combine(dir, "Hero_Face.png"), 1000, 900);
                cam.transform.position = hero.transform.position + new Vector3(0.0f, 7.2f, -5f); cam.transform.LookAt(hero.transform.position + Vector3.up * 0.4f); cam.fieldOfView = 12;
                Render(cam, Path.Combine(dir, "Hero_Face_GameCamera.png"), 1000, 900);
                hero.transform.rotation = Quaternion.identity;
                // action frames: Gel wind-up telegraph, Wisp charge + bolt in flight
                cam.fieldOfView = 30;
                Pose(gel, "Attack", 0.55f); Pose(wisp, "Attack", 0.8f);
                var gc = (GameObject)PrefabUtility.InstantiatePrefab(Vfx<GameObject>("P_RSG_Archer_VFX_GelCharge"), s); gc.transform.SetPositionAndRotation(gel.transform.position, gel.transform.rotation); Simulate(gc, 0.4f);
                var eyeT = Find(wisp.transform, "Eye");
                var wc = (GameObject)PrefabUtility.InstantiatePrefab(Vfx<GameObject>("P_RSG_Archer_VFX_WispCharge"), s); wc.transform.position = eyeT.position + wisp.transform.forward * 0.16f; Simulate(wc, 0.5f);
                var mpb = new MaterialPropertyBlock();
                foreach (var r in wisp.GetComponentsInChildren<SkinnedMeshRenderer>()) { r.GetPropertyBlock(mpb); mpb.SetFloat("_Charge", 0.85f); r.SetPropertyBlock(mpb); }
                var bolt = (GameObject)PrefabUtility.InstantiatePrefab(P("P_RSG_Archer_WispBolt"), s); bolt.transform.SetPositionAndRotation(wisp.transform.position + new Vector3(-0.5f, 0.55f, -0.9f), Quaternion.LookRotation(new Vector3(-0.4f, 0, -1))); Simulate(bolt, 0.5f);
                var imp = (GameObject)PrefabUtility.InstantiatePrefab(Vfx<GameObject>("P_RSG_Archer_VFX_WispImpact"), s); imp.transform.position = Stage + new Vector3(1.6f, 0.3f, -1.4f); Simulate(imp, 0.12f);
                var gd = (GameObject)PrefabUtility.InstantiatePrefab(Vfx<GameObject>("P_RSG_Archer_VFX_GelHit"), s); gd.transform.position = Stage + new Vector3(-1.8f, 0.25f, -1.2f); Simulate(gd, 0.15f);
                cam.transform.position = Stage + new Vector3(0, 0.35f, -0.4f) + new Vector3(0.9f, 1.9f, -3.6f); cam.transform.LookAt(Stage + new Vector3(0, 0.35f, -0.4f));
                Render(cam, Path.Combine(dir, "Action_VFX.png"));
                cam.fieldOfView = 24;
                cam.transform.position = wisp.transform.position + new Vector3(-0.6f, 1.2f, -2.3f); cam.transform.LookAt(wisp.transform.position + new Vector3(-0.25f, 0.6f, -0.4f));
                Render(cam, Path.Combine(dir, "Wisp_Attack_VFX.png"), 1000, 900);
                cam.transform.position = Stage + new Vector3(0, 0.3f, -0.3f) + new Vector3(0, 7.2f, -5f); cam.transform.LookAt(Stage + new Vector3(0, 0.3f, -0.3f)); cam.fieldOfView = 30;
                Render(cam, Path.Combine(dir, "Action_TopDown_Game.png"));
            }
            finally { CloseTemp(s); }
            return "showcase " + dir;
        }
    }
}
