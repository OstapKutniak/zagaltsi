using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RSG.Archer.Characters;
using UnityEditor;
using UnityEngine;

namespace RSG.Archer.Editor
{
    /// <summary>Read-only checks of the character slice against the pipeline-kit rules that apply to it
    /// (naming, paths, dependencies, prefab roots, colliders, materials/shaders, rigs and clips, no lights).</summary>
    public static class ArcherCharacterValidate
    {
        [Serializable] public class Item { public string path, kind; public int triangles, vertices; }
        [Serializable] public class Report { public string utc, unity; public int prefabs, models, materials, shaders, controllers, clips, vfxPrefabs; public Item[] meshes; public string[] failures, warnings, checks; }

        static readonly string R = ArcherCharacterBuild.R;
        static IEnumerable<string> Owned()
        {
            var roots = new[] { R + "/Base/Characters", R + "/URP/Characters" };
            var files = AssetDatabase.GetAllAssetPaths().Where(p => roots.Any(r => p.StartsWith(r + "/")) && File.Exists(p)).ToList();
            files.AddRange(new[] { "ArcherJelly", "ArcherWispFlame", "ArcherCharacterToon", "ArcherVFXParticle" }.Select(s => R + "/URP/Shaders/" + s + ".shader"));
            files.AddRange(Directory.GetFiles(R + "/Runtime/Characters", "*.cs").Select(p => p.Replace('\\', '/')));
            files.Add(ArcherCharacterBuild.ScenePath);
            return files.Distinct();
        }

        [MenuItem("Tools/RetroStyleGames/Archer/Characters/Validate (Read Only)")]
        public static string Run()
        {
            var fails = new List<string>(); var warns = new List<string>(); var checks = new List<string>();
            var files = Owned().ToArray();
            foreach (var p in files)
            {
                if (p.Length >= 150) fails.Add("Path length >=150: " + p);
                if (Path.GetFileNameWithoutExtension(p).Any(char.IsDigit)) fails.Add("Digit in asset name: " + p);
                if (p.EndsWith(".blend") || p.EndsWith(".psd") || p.EndsWith(".tga") || p.Contains(".fbm/")) fails.Add("Source/embedded art inside Assets: " + p);
                foreach (var dep in AssetDatabase.GetDependencies(p, true))
                    if (dep.StartsWith("Assets/") && !dep.StartsWith(R + "/")) fails.Add("External dependency: " + p + " -> " + dep);
            }
            checks.Add("files=" + files.Length + " naming/path/dependency scan");
            // naming prefixes
            foreach (var p in files)
            {
                string n = Path.GetFileName(p), ext = Path.GetExtension(p);
                bool ok = ext == ".fbx" ? (n.StartsWith("SK_RSG_Archer_") || n.StartsWith("SM_RSG_Archer_")) :
                          ext == ".mat" ? n.StartsWith("M_RSG_Archer_") : ext == ".prefab" ? n.StartsWith("P_RSG_Archer_") :
                          ext == ".controller" ? n.StartsWith("AC_RSG_Archer_") : ext == ".mask" ? n.StartsWith("AM_RSG_Archer_") : true;
                if (!ok) fails.Add("Naming prefix: " + p);
            }
            // models / rigs / clips
            var meshes = new List<Item>(); int clipCount = 0;
            foreach (var p in files.Where(f => f.EndsWith(".fbx")))
            {
                var mi = (ModelImporter)AssetImporter.GetAtPath(p);
                if (mi.importCameras || mi.importLights) fails.Add("FBX imports cameras/lights: " + p);
                var map = mi.GetExternalObjectMap();
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        if (!m || AssetDatabase.GetAssetPath(m) == p) fails.Add("Unremapped embedded material on " + p);
                foreach (var mesh in AssetDatabase.LoadAllAssetsAtPath(p).OfType<Mesh>())
                    meshes.Add(new Item { path = p, kind = p.Contains("/SK_") ? "skinned" : "static", triangles = (int)(Enumerable.Range(0, mesh.subMeshCount).Sum(i => (long)mesh.GetIndexCount(i)) / 3), vertices = mesh.vertexCount });
                if (p.Contains("/SK_"))
                {
                    if (mi.animationType != ModelImporterAnimationType.Generic) fails.Add("Skinned model not Generic: " + p);
                    var clips = AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
                    clipCount += clips.Length;
                    foreach (var c in clips) if (!c.name.StartsWith("A_RSG_Archer_")) fails.Add("Clip naming: " + c.name);
                    if (clips.Select(c => c.name).Distinct().Count() != clips.Length) fails.Add("Duplicate clip names: " + p);
                    string ch = Path.GetFileNameWithoutExtension(p).Replace("SK_RSG_Archer_", "");
                    var need = ch == "Hero" ? new[] { "Idle", "Run", "Shoot", "Hit", "Defeat" } : new[] { "Idle", "Move", "Attack", "Hit", "Defeat", "Blink" };
                    foreach (var a in need) if (!clips.Any(c => c.name == "A_RSG_Archer_" + ch + "_" + a)) fails.Add("Missing clip " + ch + " " + a);
                    foreach (var c in clips) if (c.name.EndsWith("_Idle") || c.name.EndsWith("_Move") || c.name.EndsWith("_Run")) { if (!c.isLooping) fails.Add("Loop clip not looping: " + c.name); }
                }
                else if (go.transform.GetComponentsInChildren<Transform>().Any(t => t.localRotation != Quaternion.identity && t.GetComponent<MeshFilter>()))
                    warns.Add("Static FBX mesh node rotation not zero (validator WARN 'Check Model Orientation'): " + p);
            }
            foreach (var m in meshes.Where(x => x.path.Contains("Gel") || x.path.Contains("Wisp")))
                if (m.triangles > 800) fails.Add("Enemy over ~800 triangle budget: " + m.path + " " + m.triangles);
            checks.Add("models/rigs/clips");
            // materials and shaders
            foreach (var p in files.Where(f => f.EndsWith(".mat")))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (!m.shader || m.shader.name.Contains("InternalError") || ShaderUtil.ShaderHasError(m.shader)) fails.Add("Broken material/shader: " + p);
            }
            foreach (var p in files.Where(f => f.EndsWith(".shader")))
            {
                var s = AssetDatabase.LoadAssetAtPath<Shader>(p);
                if (!s || ShaderUtil.ShaderHasError(s)) fails.Add("Shader error: " + p);
            }
            // prefabs
            int vfx = 0;
            foreach (var p in files.Where(f => f.EndsWith(".prefab")))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                var t = go.transform;
                if (t.localPosition != Vector3.zero || t.localRotation != Quaternion.identity || t.localScale != Vector3.one) fails.Add("Prefab root transform not identity: " + p);
                if (go.GetComponentsInChildren<Light>(true).Length > 0) fails.Add("Light inside prefab: " + p);
                foreach (var tr in go.GetComponentsInChildren<Transform>(true)) if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject) > 0) fails.Add("Missing script: " + p);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (!m) fails.Add("Missing material in " + p + "/" + r.name);
                bool character = go.GetComponent<ArcherEnemy>() || go.GetComponent<ArcherHeroController>();
                if (character)
                {
                    if (!go.GetComponent<CharacterController>()) fails.Add("Character without capsule (CharacterController) collider: " + p);
                    var an = go.GetComponentInChildren<Animator>();
                    if (!an || !an.runtimeAnimatorController || !an.avatar) fails.Add("Animator not set up: " + p);
                    if (go.GetComponent<ArcherEnemy>() && !go.GetComponentsInChildren<SphereCollider>(true).Any(c => c.isTrigger)) fails.Add("Enemy without aggro trigger: " + p);
                }
                if (p.Contains("/VFX/")) vfx++;
            }
            checks.Add("prefabs: identity roots, no lights, colliders, animators, materials");
            var rep = new Report
            {
                utc = DateTime.UtcNow.ToString("o"), unity = Application.unityVersion,
                prefabs = files.Count(f => f.EndsWith(".prefab")), models = files.Count(f => f.EndsWith(".fbx")), materials = files.Count(f => f.EndsWith(".mat")),
                shaders = files.Count(f => f.EndsWith(".shader")), controllers = files.Count(f => f.EndsWith(".controller")), clips = clipCount, vfxPrefabs = vfx,
                meshes = meshes.ToArray(), failures = fails.Distinct().ToArray(), warnings = warns.Distinct().ToArray(), checks = checks.ToArray()
            };
            string outp = Path.GetFullPath("../Context/Characters_20261126/Review/05_Unity_Scene/Character_Validation.json");
            Directory.CreateDirectory(Path.GetDirectoryName(outp));
            File.WriteAllText(outp, JsonUtility.ToJson(rep, true));
            return (fails.Count == 0 ? "PASS" : "FAIL " + fails.Count) + " warnings=" + warns.Count + " -> " + outp;
        }
    }
}
