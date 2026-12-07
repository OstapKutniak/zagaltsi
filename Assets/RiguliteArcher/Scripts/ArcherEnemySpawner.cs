using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackGel = RSG.Archer.Characters.ArcherGelEnemy;
using PackWisp = RSG.Archer.Characters.ArcherWispEnemy;

namespace Art.RiguliteArcher {
    /// Puts the pack's enemies (Gel, Wisp) into the world for ArcherDungeon: where it says, with a pop and a ring of
    /// light on the floor, hunting the archer from anywhere, counted as kills when they fall.
    [DefaultExecutionOrder(40)]
    public class ArcherEnemySpawner : MonoBehaviour {
        private const string PrefabDir = "Assets/RetroStyleGames/RogueliteArcherKit/URP/Characters/Prefabs/";

        [Tooltip("Left empty, the pack prefabs come from the room kit asset or are found by path in the editor")]
        [SerializeField] private PackEnemy _gelPrefab;
        [SerializeField] private PackEnemy _wispPrefab;
        [Tooltip("Our own third enemy (P_RiguliteArcher_Bat)")]
        [SerializeField] private PackEnemy _batPrefab;
        [Tooltip("Our fourth enemy (P_RiguliteArcher_Turret)")]
        [SerializeField] private PackEnemy _turretPrefab;
        [Tooltip("Our fifth enemy (P_RiguliteArcher_Beetle)")]
        [SerializeField] private PackEnemy _beetlePrefab;
        [Tooltip("Spawned enemies notice the archer from anywhere in the room and don't give up the chase")]
        [SerializeField] private float _huntRadius = 60f;
        [SerializeField] private Color _gelColor = new(0.3f, 1f, 0.72f);
        [SerializeField] private Color _wispColor = new(0.72f, 0.38f, 1f);
        [SerializeField] private Color _batColor = new(0.62f, 0.22f, 1f);
        [SerializeField] private Color _turretColor = new(0.45f, 1f, 0.2f);
        [SerializeField] private Color _beetleColor = new(1f, 0.6f, 0.18f);

        [System.NonSerialized] private bool _warned;
        [System.NonSerialized] private Transform _nursery;

        /// A Gel (the drop) or a Wisp (the eye) at this point of the floor, facing the archer. Null if the prefab is missing.
        public PackEnemy SpawnAt(bool wisp, Vector3 point) => SpawnAt(wisp ? 1 : 0, point);

        /// An enemy with its health multiplied. The pack's enemy takes its health from maxHealth in Awake, so the
        /// copy is made under a switched-off parent (Awake waits), given the new maxHealth and only then let out.
        private PackEnemy Make(PackEnemy prefab, Vector3 point, Quaternion rot, float health) {
            int scaled = Mathf.Max(1, Mathf.CeilToInt(prefab.maxHealth * health - 0.5f));   // halves round down: 2.5 -> 2
            if (scaled == prefab.maxHealth)
                return Instantiate(prefab, point, rot);
            if (_nursery == null) {
                var go = new GameObject("EnemyNursery");
                go.SetActive(false);
                _nursery = go.transform;
            }
            PackEnemy enemy = Instantiate(prefab, point, rot, _nursery);
            enemy.maxHealth = scaled;
            enemy.transform.SetParent(null, true);
            return enemy;
        }

        /// every enemy that comes (enemy, kind asked for, point, health factor): the host's game tells the guest's
        public static event System.Action<PackEnemy, int, Vector3, float> Spawned;

        /// 0 - a Gel, 1 - a Wisp, 2 - a bat, 3 - a plant turret, 4 - a beetle tank (a Wisp instead of one of ours that
        /// hasn't been set up in this project).
        public PackEnemy SpawnAt(int kind, Vector3 point, float health = 1f) {
            PackEnemy e = Spawn(kind, point, health);
            if (e != null) Spawned?.Invoke(e, kind, point, health);
            return e;
        }

        private PackEnemy Spawn(int kind, Vector3 point, float health) {
            if (kind == 4) {
                PackEnemy beetle = SpawnBeetle(point, health);
                if (beetle != null) return beetle;
                kind = 1;
            }
            if (kind == 3) {
                PackEnemy turret = SpawnTurret(point, health);
                if (turret != null) return turret;
                kind = 1;
            }
            if (kind == 2) {
                PackEnemy bat = SpawnBat(point, health);
                if (bat != null) return bat;
                kind = 1;
            }
            bool wisp = kind == 1;
            PackEnemy prefab = wisp ? _wispPrefab : _gelPrefab;
            string prefabName = wisp ? "P_RSG_Archer_Wisp" : "P_RSG_Archer_Gel";
            if (prefab == null) {
                var kit = Resources.Load<ArcherRoomKit>("ArcherRoomKit");
                if (kit != null) prefab = wisp ? kit.wisp : kit.gel;
#if UNITY_EDITOR
                if (prefab == null)
                    prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<PackEnemy>(PrefabDir + prefabName + ".prefab");
#endif
                if (wisp) _wispPrefab = prefab; else _gelPrefab = prefab;
            }
            if (prefab == null) {
                if (!_warned) Debug.LogWarning("[ArcherEnemySpawner] enemy prefab " + prefabName + " not found");
                _warned = true;
                return null;
            }
            Vector3 look = transform.position - point;
            look.y = 0f;
            Quaternion rot = look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look, Vector3.up) : Quaternion.identity;
            PackEnemy enemy = Make(prefab, point, rot, health);
            enemy.aggroRadius = Mathf.Max(enemy.aggroRadius, _huntRadius);   // ArcherCombat sends it after the archer
            enemy.Defeated += OnDefeated;
            // our own polish on top of the pack's animation (see ArcherEnemyPolish.cs)
            if (enemy is PackGel) enemy.gameObject.AddComponent<ArcherGelSplat>();
            else if (enemy is PackWisp) {
                enemy.gameObject.AddComponent<ArcherWispStrain>();
                enemy.gameObject.AddComponent<ArcherWispFlame>();   // the Wisp as a piece of fire (ArcherWispFlame.cs)
            }
            StartCoroutine(PopIn(enemy.transform));
            StartCoroutine(Flash(point, wisp ? _wispColor : _gelColor));
            enemy.gameObject.AddComponent<ArcherEnemyAudio>();
            ArcherAudio.Play("spawn", point, 1f, wisp ? 1.25f : 0.9f);
            return enemy;
        }

        private PackEnemy SpawnBat(Vector3 point, float health) {
            if (_batPrefab == null) {
                var kit = Resources.Load<ArcherRoomKit>("ArcherRoomKit");
                if (kit != null) _batPrefab = kit.bat;
#if UNITY_EDITOR
                if (_batPrefab == null)
                    _batPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<PackEnemy>("Assets/RiguliteArcher/Prefabs/P_RiguliteArcher_Bat.prefab");
#endif
            }
            if (_batPrefab == null)
                return null;
            Vector3 look = transform.position - point;
            look.y = 0f;
            Quaternion rot = look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look, Vector3.up) : Quaternion.identity;
            PackEnemy enemy = Make(_batPrefab, point, rot, health);
            enemy.aggroRadius = Mathf.Max(enemy.aggroRadius, _huntRadius);
            enemy.Defeated += OnDefeated;
            StartCoroutine(PopIn(enemy.transform));
            StartCoroutine(Flash(point, _batColor));
            ArcherAudio.Play("spawn", point, 0.9f, 1.45f);   // the bat makes its own sounds (ArcherBatEnemy)
            return enemy;
        }

        /// The plant comes up out of the floor by itself (PlantTurret_Emerge): no pop, only the ring of light.
        private PackEnemy SpawnTurret(Vector3 point, float health) {
            if (_turretPrefab == null) {
                var kit = Resources.Load<ArcherRoomKit>("ArcherRoomKit");
                if (kit != null) _turretPrefab = kit.turret;
#if UNITY_EDITOR
                if (_turretPrefab == null)
                    _turretPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<PackEnemy>("Assets/RiguliteArcher/Prefabs/P_RiguliteArcher_Turret.prefab");
#endif
            }
            if (_turretPrefab == null)
                return null;
            Vector3 look = transform.position - point;
            look.y = 0f;
            Quaternion rot = look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look, Vector3.up) : Quaternion.identity;
            PackEnemy enemy = Make(_turretPrefab, point, rot, health);
            enemy.aggroRadius = Mathf.Max(enemy.aggroRadius, _huntRadius);
            enemy.Defeated += OnDefeated;
            StartCoroutine(Flash(point, _turretColor));
            return enemy;   // it makes its own sounds (ArcherPlantTurretEnemy)
        }

        /// The beetle tank: a pop and a ring of orange light, like the pack's enemies.
        private PackEnemy SpawnBeetle(Vector3 point, float health) {
            if (_beetlePrefab == null) {
                var kit = Resources.Load<ArcherRoomKit>("ArcherRoomKit");
                if (kit != null) _beetlePrefab = kit.beetle;
#if UNITY_EDITOR
                if (_beetlePrefab == null)
                    _beetlePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<PackEnemy>("Assets/RiguliteArcher/Prefabs/P_RiguliteArcher_Beetle.prefab");
#endif
            }
            if (_beetlePrefab == null)
                return null;
            Vector3 look = transform.position - point;
            look.y = 0f;
            Quaternion rot = look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look, Vector3.up) : Quaternion.identity;
            PackEnemy enemy = Make(_beetlePrefab, point, rot, health);
            enemy.aggroRadius = Mathf.Max(enemy.aggroRadius, _huntRadius);
            enemy.Defeated += OnDefeated;
            StartCoroutine(PopIn(enemy.transform));
            StartCoroutine(Flash(point, _beetleColor));
            ArcherAudio.Play("spawn", point, 1f, 0.7f);
            return enemy;   // it makes its own sounds (ArcherBeetleEnemy)
        }

        private void OnDefeated(PackEnemy enemy) {
            var combat = GetComponent<ArcherCombat>();
            if (combat != null) combat.CountKill();
        }

        // ------------------------------------------------------------------ how it looks
        private static IEnumerator PopIn(Transform enemy) {
            const float length = 0.32f;
            for (float t = 0f; t < length; t += Time.deltaTime) {
                if (enemy == null) yield break;
                float k = t / length;
                // ease out with a small overshoot
                float s = 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f);
                enemy.localScale = Vector3.one * Mathf.Max(0.05f, s);
                yield return null;
            }
            if (enemy != null) enemy.localScale = Vector3.one;
        }

        /// a ring of light on the floor where the enemy appears
        private IEnumerator Flash(Vector3 point, Color color) {
            Shader shader = Shader.Find("RiguliteArcher/Additive Glow");
            Texture2D ring = Resources.Load<Texture2D>("ArcherVfx/T_ArcherRuneRing");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            Mesh quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (shader == null || glow == null || quad == null)
                yield break;
            var root = new GameObject("EnemySpawnFlash");
            root.transform.SetPositionAndRotation(point + Vector3.up * 0.04f, Quaternion.Euler(90f, Random.Range(0f, 360f), 0f));
            var mats = new List<Material>();
            Transform Layer(Texture tex, float size) {
                var go = new GameObject(tex.name);
                go.transform.SetParent(root.transform, false);
                go.transform.localScale = Vector3.one * size;
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                var m = new Material(shader);
                m.SetTexture("_MainTex", tex);
                m.SetColor("_Color", color);
                mr.sharedMaterial = m;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mats.Add(m);
                return go.transform;
            }
            Transform ringT = ring != null ? Layer(ring, 1f) : null;
            Transform glowT = Layer(glow, 1f);

            const float length = 0.6f;
            for (float t = 0f; t < length; t += Time.deltaTime) {
                float k = t / length;
                float fade = (1f - k) * (1f - k);
                if (ringT != null) ringT.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.7f, 1f - (1f - k) * (1f - k));
                glowT.localScale = Vector3.one * Mathf.Lerp(1.6f, 0.6f, k);
                root.transform.Rotate(0f, 0f, 90f * Time.deltaTime, Space.Self);
                mats[0].SetFloat("_Intensity", 1.6f * fade);
                if (mats.Count > 1) mats[1].SetFloat("_Intensity", 1.1f * fade);
                yield return null;
            }
            foreach (Material m in mats) Destroy(m);
            Destroy(root);
        }
    }
}
