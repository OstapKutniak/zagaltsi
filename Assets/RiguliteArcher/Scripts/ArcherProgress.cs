using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Art.RiguliteArcher {
    /// Experience and levels. Added by ArcherController; nothing to set up.
    ///
    /// The archer starts at level 0: outfit grade 0 and only the bow. Every defeated enemy is 1 point of experience
    /// (with two players, a kill both had a hand in gives each of them half: AddXp(0.5f)). 5 points make level 1,
    /// 10 more level 2, 15 more level 3. The level is the outfit grade (ArcherGrades), and the weapons follow it;
    /// from level 1 R switches between the bow, the crossbow and the staff. ArcherHud draws the bar above the health.
    [DefaultExecutionOrder(-20)]
    public class ArcherProgress : MonoBehaviour {
        [Tooltip("Experience needed for level 1, then for level 2, then for level 3 (a defeated enemy is 1)")]
        [SerializeField] private float[] _xpPerLevel = { 5f, 10f, 15f };
        [Tooltip("For testing: a level up at once")]
        [SerializeField] private KeyCode _testLevelKey = KeyCode.L;
        [SerializeField, ColorUsage(false, true)] private Color _levelUpColor = new(1f, 0.74f, 0.22f);

        [System.NonSerialized] private bool _ready;
        [System.NonSerialized] private ArcherController _ctrl;
        [System.NonSerialized] private ArcherGrades _grades;

        public int Level { get; private set; }
        public int MaxLevel => _xpPerLevel.Length;
        /// experience gathered towards the next level
        public float Xp { get; private set; }
        /// experience the next level takes (0 at the last level)
        public float XpNeeded => Level < MaxLevel ? _xpPerLevel[Level] : 0f;
        /// from level 1 the crossbow and the staff can be taken (R)
        public bool WeaponsUnlocked => Level >= 1;
        /// Time.unscaledTime of the last level up / of the last experience gained; very negative = never
        public float LevelUpTime { get; private set; } = -100f;
        public float XpTime { get; private set; } = -100f;

        /// A whole point for a defeated enemy; half for each of two players who brought it down together.
        public void AddXp(float amount) {
            if (amount <= 0f || Level >= MaxLevel)
                return;
            Setup();
            Xp += amount;
            XpTime = Time.unscaledTime;
            int before = Level;
            while (Level < MaxLevel && Xp >= _xpPerLevel[Level] - 1e-4f) {
                Xp = Mathf.Max(0f, Xp - _xpPerLevel[Level]);
                Level++;
                LevelUpTime = Time.unscaledTime;
                StartCoroutine(Burst(Level));   // the outfit changes inside the flash
            }
            if (Level >= MaxLevel) Xp = 0f;
            // a level up has its own sound (the light gathers for 0.32 s, as in Burst); a point of experience rings
            // higher the fuller the bar is
            if (Level > before) {
                ArcherAudio.Play("level_up");
                // each level up gives two points of health back
                var combat = GetComponent<ArcherCombat>();
                if (combat != null) combat.Heal(2 * (Level - before));
            }
            else ArcherAudio.Play("xp", 0.9f, 1f + 0.4f * Mathf.Clamp01(Xp / Mathf.Max(XpNeeded, 1e-3f)), 0.12f);
        }

        private void Setup() {
            if (_ready) return;
            _ready = true;
            _ctrl = GetComponent<ArcherController>();
            _grades = GetComponent<ArcherGrades>();
            if (_grades != null) _grades.SetGrade(Level);   // the run starts in the plain outfit
        }

        private void Update() {
            Setup();
            if (ArcherControlsScroll.IsOpen || (_ctrl != null && _ctrl.InputOverride.HasValue))
                return;
            if (Input.GetKeyDown(_testLevelKey) && Level < MaxLevel)
                AddXp(_xpPerLevel[Level] - Xp);
        }

        /// A level up. A sign on the ground closes in on the archer while light gathers; at the flash the outfit of the
        /// new grade is put on (hidden by the flash), sparks fly up, and a ring runs out over the floor.
        private IEnumerator Burst(int grade) {
            Shader shader = Shader.Find("RiguliteArcher/Additive Glow");
            Texture2D ring = Resources.Load<Texture2D>("ArcherVfx/T_ArcherRuneRing");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            Mesh quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (shader == null || glow == null || quad == null) {
                if (_grades != null && _grades.Grade < grade) _grades.SetGrade(grade);
                yield break;
            }
            var root = new GameObject("ArcherLevelUp");
            var mats = new List<Material>();
            Material Mat(Texture tex) {
                var m = new Material(shader);
                m.SetTexture("_MainTex", tex);
                m.SetColor("_Color", _levelUpColor);
                m.SetFloat("_Intensity", 0f);
                mats.Add(m);
                return m;
            }
            Transform Layer(Texture tex, bool flat) {
                var go = new GameObject(tex.name);
                go.transform.SetParent(root.transform, false);
                if (flat) go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = Mat(tex);
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return go.transform;
            }
            Transform sign = Layer(ring != null ? ring : glow, true);     // 0
            Transform floor = Layer(glow, true);                          // 1
            Transform pillar = Layer(glow, false);                        // 2
            Transform flash = Layer(glow, false);                         // 3
            Transform wave = Layer(ring != null ? ring : glow, true);     // 4
            ParticleSystem sparks = ArcherStaff.Motes("Sparks", root.transform, Mat(glow));   // 5
            mats[5].SetFloat("_Intensity", 2.4f);
            var main = sparks.main;
            main.maxParticles = 90;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            var vel = sparks.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
            vel.y = new ParticleSystem.MinMaxCurve(1.2f, 3.6f);
            vel.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
            var size = sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));
            sparks.transform.localPosition = Vector3.up * 0.55f;
            sparks.Play();
            Camera cam = Camera.main;

            const float gather = 0.32f, length = 1.5f;
            bool changed = false;
            for (float t = 0f; t < length; t += Time.deltaTime) {
                Vector3 at = transform.position;
                root.transform.position = at + Vector3.up * 0.05f;
                Quaternion face = Quaternion.identity;
                if (cam != null) {
                    Vector3 to = cam.transform.position - at;
                    to.y = 0f;
                    if (to.sqrMagnitude > 1e-4f) face = Quaternion.LookRotation(-to.normalized, Vector3.up);
                }
                if (t < gather) {
                    // the sign closes in, the light gathers on the archer
                    float k = t / gather, kk = k * k;
                    sign.localScale = Vector3.one * Mathf.Lerp(3.2f, 1.3f, k);
                    sign.localRotation = Quaternion.Euler(90f, -k * 120f, 0f);
                    mats[0].SetFloat("_Intensity", 2.4f * kk);
                    floor.localScale = Vector3.one * Mathf.Lerp(3f, 1.6f, k);
                    mats[1].SetFloat("_Intensity", 0.9f * kk);
                    pillar.rotation = face;
                    pillar.localPosition = Vector3.up * 0.6f;
                    pillar.localScale = new Vector3(Mathf.Lerp(0.5f, 1.1f, k), Mathf.Lerp(0.8f, 1.9f, k), 1f);
                    mats[2].SetFloat("_Intensity", 1.6f * kk);
                } else {
                    if (!changed) {
                        changed = true;
                        if (_grades != null && _grades.Grade < grade) _grades.SetGrade(grade);
                        sparks.Emit(60);
                    }
                    float k = (t - gather) / (length - gather);
                    float open = 1f - (1f - k) * (1f - k) * (1f - k), fade = (1f - k) * (1f - k);
                    sign.localScale = Vector3.one * Mathf.Lerp(1.3f, 2.2f, open);
                    sign.localRotation = Quaternion.Euler(90f, -120f + k * 90f, 0f);
                    mats[0].SetFloat("_Intensity", 2.4f * fade);
                    floor.localScale = Vector3.one * Mathf.Lerp(1.6f, 3.6f, open);
                    mats[1].SetFloat("_Intensity", 1.1f * fade);
                    pillar.rotation = face;
                    pillar.localPosition = Vector3.up * Mathf.Lerp(0.6f, 1.4f, open);
                    pillar.localScale = new Vector3(Mathf.Lerp(1.1f, 0.5f, k), Mathf.Lerp(1.9f, 4.2f, open), 1f);
                    mats[2].SetFloat("_Intensity", 1.6f * fade);
                    // the flash that covers the change of clothes: big and short
                    float f = Mathf.Clamp01(1f - (t - gather) / 0.28f);
                    flash.rotation = face;
                    flash.localPosition = Vector3.up * 0.55f;
                    flash.localScale = Vector3.one * Mathf.Lerp(3.4f, 1.6f, f);
                    mats[3].SetFloat("_Intensity", 4.5f * f * f);
                    // the ring that runs out over the floor
                    wave.localScale = Vector3.one * Mathf.Lerp(1f, 7.5f, open);
                    mats[4].SetFloat("_Intensity", 1.8f * fade * (1f - k));
                }
                yield return null;
            }
            if (!changed && _grades != null && _grades.Grade < grade) _grades.SetGrade(grade);
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            foreach (Renderer r in root.GetComponentsInChildren<MeshRenderer>()) r.enabled = false;
            yield return new WaitForSeconds(1.2f);   // the last sparks
            foreach (Material m in mats) Destroy(m);
            Destroy(root);
        }
    }
}
