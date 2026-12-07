using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;

namespace Art.RiguliteArcher.Editor {
    /// Keeps Resources/ArcherRoomKit.asset in step with the Roguelite Archer Kit: its module prefabs, materials and
    /// the two enemies. ArcherDungeon builds the random rooms from it (in the editor it also finds everything by path,
    /// so the asset matters for a built player). Runs by itself after a script reload; idempotent.
    [InitializeOnLoad]
    public static class ArcherDungeonSetup {
        private const string KitPath = "Assets/RiguliteArcher/Resources/ArcherRoomKit.asset";
        private const string Pack = "Assets/RetroStyleGames/RogueliteArcherKit/URP/";
        private const string PrefabDir = Pack + "Prefabs";
        private const string MaterialDir = Pack + "Materials";
        private const string EnemyDir = Pack + "Characters/Prefabs/";

        static ArcherDungeonSetup() {
            EditorApplication.delayCall += RunWhenEditing;
            EditorApplication.playModeStateChanged += s => {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RunWhenEditing;
            };
        }

        private static void RunWhenEditing() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            try { Run(); } catch (System.Exception e) { Debug.LogWarning("[Archer] room kit setup failed: " + e); }
        }

        [MenuItem("Tools/Rigulite Archer/Set Up Room Kit")]
        public static void Run() {
            if (!AssetDatabase.IsValidFolder(PrefabDir))
                return;   // not the kit's project
            GameObject[] modules = Load<GameObject>("t:Prefab", PrefabDir).Where(g => g.name.StartsWith("P_RSG_Archer_") && !g.name.Contains("_Arena_")).ToArray();
            Material[] materials = AssetDatabase.IsValidFolder(MaterialDir) ? Load<Material>("t:Material", MaterialDir).ToArray() : new Material[0];
            var gel = AssetDatabase.LoadAssetAtPath<PackEnemy>(EnemyDir + "P_RSG_Archer_Gel.prefab");
            var wisp = AssetDatabase.LoadAssetAtPath<PackEnemy>(EnemyDir + "P_RSG_Archer_Wisp.prefab");
            var bat = AssetDatabase.LoadAssetAtPath<PackEnemy>(ArcherBatSetup.PrefabPath);
            var turret = AssetDatabase.LoadAssetAtPath<PackEnemy>(ArcherPlantTurretSetup.PrefabPath);
            var beetle = AssetDatabase.LoadAssetAtPath<PackEnemy>(ArcherBeetleSetup.PrefabPath);
            var archer = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RiguliteArcher/Prefabs/P_RiguliteArcher.prefab");
            if (modules.Length == 0)
                return;

            var kit = AssetDatabase.LoadAssetAtPath<ArcherRoomKit>(KitPath);
            if (kit == null) {
                if (!AssetDatabase.IsValidFolder("Assets/RiguliteArcher/Resources"))
                    AssetDatabase.CreateFolder("Assets/RiguliteArcher", "Resources");
                kit = ScriptableObject.CreateInstance<ArcherRoomKit>();
                AssetDatabase.CreateAsset(kit, KitPath);
            }
            if (Same(kit.modules, modules) && Same(kit.materials, materials) && kit.gel == gel && kit.wisp == wisp && kit.bat == bat && kit.turret == turret && kit.beetle == beetle && kit.archer == archer)
                return;
            kit.modules = modules;
            kit.materials = materials;
            kit.gel = gel;
            kit.wisp = wisp;
            kit.bat = bat;
            kit.turret = turret;
            kit.beetle = beetle;
            kit.archer = archer;
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssetIfDirty(kit);
            Debug.Log("[Archer] room kit: " + modules.Length + " modules, " + materials.Length + " materials, gel " + (gel != null) + ", wisp " + (wisp != null) + ", bat " + (bat != null) + ", turret " + (turret != null) + ", beetle " + (beetle != null));
        }

        private static List<T> Load<T>(string filter, string folder) where T : Object {
            var list = new List<T>();
            foreach (string guid in AssetDatabase.FindAssets(filter, new[] { folder })) {
                var asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null) list.Add(asset);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list;
        }

        private static bool Same<T>(T[] a, T[] b) where T : Object {
            if (a == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }
    }
}
