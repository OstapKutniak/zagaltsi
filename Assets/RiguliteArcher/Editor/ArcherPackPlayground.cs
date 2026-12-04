using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Art.RiguliteArcher.Editor {
    /// Builds a playground for the Rigulite Archer inside a Roguelite Archer Kit room and enters Play.
    /// Unity -projectPath <Unity_URP> -executeMethod Art.RiguliteArcher.Editor.ArcherPackPlayground.BuildAndPlay
    public static class ArcherPackPlayground {
        private const string RoomScene = "Assets/RetroStyleGames/RogueliteArcherKit/URP/Scenes/Archer_Courtyard_URP.unity";
        private const string ScenePath = "Assets/RiguliteArcher/Scenes/Archer_Pack_Playground.unity";
        private const string PrefabPath = "Assets/RiguliteArcher/Prefabs/P_RiguliteArcher.prefab";

        [MenuItem("Tools/Rigulite Archer/Build Pack Playground")]
        public static void Build() {
            if (!AssetDatabase.IsValidFolder("Assets/RiguliteArcher/Scenes"))
                AssetDatabase.CreateFolder("Assets/RiguliteArcher", "Scenes");

            // Work on a copy so the pack's own scene stays untouched.
            AssetDatabase.CopyAsset(RoomScene, ScenePath);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            Physics.SyncTransforms();
            Bounds b = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;
            foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)) {
                if (c.isTrigger) continue;
                if (!hasBounds) { b = c.bounds; hasBounds = true; } else b.Encapsulate(c.bounds);
            }
            Debug.Log($"[ArcherPack] collider bounds {b}");

            // Free floor spot closest to the room centre.
            Vector3 spawn = b.center;
            float best = float.MaxValue;
            bool found = false;
            for (int i = -10; i <= 10; i++)
            for (int k = -10; k <= 10; k++) {
                var top = new Vector3(b.center.x + i * b.extents.x / 11f, b.max.y + 5f, b.center.z + k * b.extents.z / 11f);
                if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, b.size.y + 20f)) continue;
                if (hit.normal.y < 0.9f) continue;
                Vector3 p = hit.point;
                if (Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.4f, 0.4f)) continue;
                float score = new Vector2(i, k).magnitude;
                if (score < best) { best = score; spawn = p; found = true; }
            }
            Debug.Log($"[ArcherPack] spawn {spawn} found={found}");

            var archer = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            archer.transform.position = spawn + Vector3.up * 0.05f;

            // Reuse the room's camera (keeps the pack's URP camera settings); switch off the pack's own camera logic.
            Camera cam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(c => c.CompareTag("MainCamera"))
                         ?? Object.FindFirstObjectByType<Camera>();
            if (cam == null) {
                cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
                cam.gameObject.AddComponent<AudioListener>();
            }
            foreach (MonoBehaviour mb in cam.GetComponents<MonoBehaviour>())
                if (mb != null && mb.GetType().Namespace != null && mb.GetType().Namespace.StartsWith("RSG")) mb.enabled = false;
            cam.orthographic = false; // the pack's presentation camera is orthographic; the archer camera is a perspective follow cam
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            var follow = cam.gameObject.AddComponent<ArcherCamera>();
            follow.Target = archer.transform;
            follow.Snap();
            cam.gameObject.AddComponent<ArcherOccluderFader>().Target = archer.transform;

            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[ArcherPack] playground saved " + ScenePath);
        }

        public static void BuildAndPlay() {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) Build();
            else EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.delayCall += EditorApplication.EnterPlaymode;
        }
    }
}
