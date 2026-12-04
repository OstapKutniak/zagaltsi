using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;

namespace Art.RiguliteArcher {
    /// The bat: the fast, fragile one. It weaves toward the archer, hangs in front of him while a purple charge
    /// gathers (Bat_Attack frames 0-12), darts in and bites (12-16), backs off and circles until the next go.
    /// One arrow drops it: it falls, lies for a moment and bursts into purple light and a handful of small black bats.
    ///
    /// The prefab (ArcherBatSetup builds it): this root stays on the floor like every pack enemy, the model hangs on
    /// the child "Visual" raised by <see cref="hover"/>, so dying is simply that child coming down.
    /// Its bite is a light hit: it hurts but doesn't break a skill being cast (see ArcherCombat.HeavyHitFrame).
    public class ArcherBatEnemy : PackEnemy {
        private static readonly int MoveHash = Animator.StringToHash("Move");
        private static readonly int IdleHash = Animator.StringToHash("Idle");

        [Header("Flight")]
        [Tooltip("The child that carries the model; raised over the floor")]
        public Transform body;
        public Transform shadow;
        [Tooltip("How high the model's ground point hangs over the floor, m")]
        public float hover = 0.5f;
        [Tooltip("It doesn't fly straight at the archer: degrees of swing to the sides, and swings per second")]
        public float weave = 32f;
        public float weaveRate = 1.3f;

        [Header("Bite (Bat_Attack: 12 frames of wind-up, 4 of lunge, 20 of recovery)")]
        public float attackRange = 1.7f;
        public float windup = 12f / 30f;
        [Tooltip("The direction of the lunge is fixed this long before it starts: a step aside in time dodges it")]
        public float aimLock = 4f / 30f;
        public float lungeTime = 4f / 30f;
        [Tooltip("The longest lunge, m; the clip itself throws the head another 0.5 m forward")]
        public float lungeDistance = 1.4f;
        [Tooltip("The bite lands if the archer is this close to the bat's head at any moment of the lunge, m")]
        public float biteReach = 0.55f;
        public float recover = 20f / 30f;
        public float cooldown = 0.9f;
        public int damage = 1;
        [Tooltip("A heavy hit breaks a skill being cast. The bat's is light")]
        public bool heavyHit;

        [Header("Death (Bat_Death: falls from frame 12, on the ground at 20)")]
        public float fallFrom = 12f / 30f;
        public float fallTo = 20f / 30f;
        [Tooltip("Seconds from the killing hit to the burst")]
        public float burstAt = 26f / 30f;
        public int smallBats = 10;
        public Color purple = new(0.66f, 0.3f, 1f);

        private float _nextAttack, _seed, _orbit = 1f, _nextSqueak, _phase = -1f;
        private int _phaseState;
        private ArcherBatCharge _charge;

        protected override void Awake() {
            base.Awake();
            _seed = Random.value * 20f;
            _orbit = Random.value < 0.5f ? -1f : 1f;
            _nextSqueak = Time.time + Random.Range(1.5f, 4f);
            if (body == null) body = transform.Find("Visual");
            if (shadow == null) shadow = transform.Find("Shadow");
        }

        protected override void OnAggro() {
            ArcherAudio.Play("bat_squeak", AimPoint, 0.6f);
        }

        protected override void Update() {
            base.Update();
            if (Dead) return;
            // Bat_Idle blinks by itself; the blink layer is for the flight only
            if (Current != State.Hit) visual.BlinkEnabled = Current == State.Chase && visual.Current == "Move";
            if (body != null && Current != State.Attack)
                body.localPosition = new Vector3(0f, hover + Mathf.Sin((Time.time + _seed) * 2.6f) * 0.035f, 0f);
            Wings();
            if (Current == State.Chase && Time.time >= _nextSqueak) {
                _nextSqueak = Time.time + Random.Range(2.5f, 6f);
                ArcherAudio.Play("bat_squeak", AimPoint, 0.35f, 1f, 0f, 0.1f);
            }
        }

        /// a soft flap on every down-beat of the wings (Fly: 2 beats in 24 frames, Idle: 4 in 64)
        private void Wings() {
            Animator a = visual != null ? visual.animator : null;
            if (a == null || a.IsInTransition(0)) { _phase = -1f; return; }
            AnimatorStateInfo st = a.GetCurrentAnimatorStateInfo(0);
            int beats = st.shortNameHash == MoveHash ? 2 : st.shortNameHash == IdleHash ? 4 : 0;
            if (beats == 0) { _phase = -1f; return; }
            float phase = Mathf.Repeat(st.normalizedTime * beats - 0.17f, 1f);
            if (_phase >= 0f && _phaseState == st.shortNameHash && phase < _phase)
                ArcherAudio.Play("bat_flap", AimPoint, beats == 2 ? 0.3f : 0.2f, 1f, 0f, 0.08f);
            _phase = phase;
            _phaseState = st.shortNameHash;
        }

        protected override void TickChase() {
            Vector3 to = Flat(target.transform.position - transform.position);
            float dist = to.magnitude;
            Vector3 fwd = dist > 0.01f ? to / dist : transform.forward;
            visual.Play("Move", 0.15f);

            if (Time.time < _nextAttack) {
                // between bites: back off a little and circle
                Vector3 side = Vector3.Cross(Vector3.up, fwd) * _orbit;
                float keep = attackRange + 0.9f;
                Vector3 dir = side + fwd * Mathf.Clamp((dist - keep) * 1.2f, -1f, 1f);
                Vector3 steered = Avoid(dir.normalized);
                if (Vector3.Dot(steered, dir.normalized) < 0.6f) _orbit = -_orbit;   // a wall: circle the other way
                Face(steered);
                Move(steered * moveSpeed * 0.75f * Time.deltaTime);
                return;
            }
            if (dist <= attackRange) {
                StartCoroutine(Bite());
                return;
            }
            float swing = Mathf.Sin((Time.time + _seed) * weaveRate * Mathf.PI * 2f) * weave * Mathf.Clamp01((dist - attackRange) / 2f);
            Steer(Quaternion.Euler(0f, swing, 0f) * fwd, moveSpeed);
        }

        private IEnumerator Bite() {
            Current = State.Attack;
            Report("BAT_WINDUP");
            visual.BlinkEnabled = false;
            visual.Play("Attack", 0.1f, true);
            ArcherAudio.Play("bat_charge", AimPoint, 0.8f);
            _charge = ArcherBatCharge.Spawn(body != null ? body : transform, purple, windup);

            Vector3 dir = transform.forward;
            float reach = lungeDistance;
            for (float t = 0f; t < windup; t += Time.deltaTime) {
                float k = t / windup;
                visual.SetCharge(k * k);
                if (target && t < windup - aimLock) {
                    Vector3 to = Flat(target.transform.position - transform.position);
                    Face(to);
                    if (to.sqrMagnitude > 1e-4f) dir = to.normalized;
                    reach = Mathf.Clamp(to.magnitude - 0.5f, 0.4f, lungeDistance);
                } else {
                    Face(dir);
                }
                yield return null;
            }

            Report("BAT_LUNGE");
            if (_charge != null) _charge.Release();
            _charge = null;
            ArcherAudio.Play("bat_bite", AimPoint);
            bool hit = false;
            for (float t = 0f; t < lungeTime; t += Time.deltaTime) {
                Face(dir);
                Move(dir * reach * Mathf.Min(Time.deltaTime, lungeTime - t) / lungeTime);
                visual.SetCharge(1f - t / lungeTime);
                if (!hit && target && !target.Dead) {
                    Vector3 head = transform.position + dir * 0.5f * (t / lungeTime);
                    if (Flat(target.transform.position - head).magnitude < biteReach) {
                        hit = true;
                        if (heavyHit) ArcherCombat.HeavyHitFrame = Time.frameCount;
                        target.TakeHit(damage, dir);
                    }
                }
                yield return null;
            }
            visual.SetCharge(0f);
            yield return new WaitForSeconds(recover);
            _nextAttack = Time.time + cooldown;
            _orbit = Random.value < 0.5f ? -1f : 1f;
            Current = target ? State.Chase : State.Idle;
        }

        protected override void InterruptAttack() {
            if (_charge != null) _charge.Cancel();
            _charge = null;
            if (visual != null) visual.SetCharge(0f);
        }

        public override void TakeHit(int amount, Vector3 direction) {
            if (Dead) return;
            base.TakeHit(amount, direction);
            if (!Dead) ArcherAudio.Play("bat_hit", AimPoint);
        }

        /// Runs after the pack's Die(): the Defeat clip is playing. The model comes down with it, lies, swells with
        /// purple light and bursts.
        protected override IEnumerator Vanish() {
            ArcherAudio.Play("bat_die", AimPoint);
            float from = body != null ? body.localPosition.y : 0f;
            Vector3 shadowScale = shadow != null ? shadow.localScale : Vector3.one;
            bool down = false;
            for (float t = 0f; t < burstAt; t += Time.deltaTime) {
                float k = Mathf.InverseLerp(fallFrom, fallTo, t);
                if (body != null) body.localPosition = new Vector3(0f, Mathf.Lerp(from, 0f, k * k), 0f);
                if (!down && t >= fallTo) {
                    down = true;
                    ArcherAudio.Play("bat_thud", transform.position, 0.8f);
                }
                float swell = Mathf.InverseLerp(fallTo, burstAt, t);
                visual.SetCharge(swell * swell);
                if (shadow != null) shadow.localScale = shadowScale * (1f + 0.25f * k);
                yield return null;
            }
            Vector3 at = transform.position + Vector3.up * 0.2f;
            ArcherBatBurst.Spawn(at, purple, smallBats);
            ArcherAudio.Play("bat_burst", at);
            Destroy(gameObject);
        }
    }

    /// The purple charge that gathers on a bat before it darts: a glow that grows on its head and sparks pulled into
    /// it. Release() - the dart: one bright flash that stays behind. Cancel() - the bat was stopped.
    public class ArcherBatCharge : MonoBehaviour {
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        private readonly List<Material> _mats = new();
        private Transform _glow, _core;
        private ParticleSystem _motes;
        private float _length = 0.4f, _time, _releasedAt = -1f;

        public static ArcherBatCharge Spawn(Transform parent, Color color, float length) {
            Shader shader = Shader.Find("RiguliteArcher/Additive Glow");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            if (shader == null || glow == null) return null;
            var go = new GameObject("BatCharge");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.3f, 0.12f);   // the head
            var c = go.AddComponent<ArcherBatCharge>();
            c._length = Mathf.Max(0.05f, length);
            c._glow = ArcherStaff.Quad("Glow", go.transform, c.Mat(shader, glow, color), 0.3f);
            c._core = ArcherStaff.Quad("Core", go.transform, c.Mat(shader, glow, Color.Lerp(color, Color.white, 0.6f)), 0.12f);
            c._motes = ArcherStaff.Motes("Motes", go.transform, c.Mat(shader, glow, color));
            c._mats[2].SetFloat(IntensityId, 2.2f);
            var main = c._motes.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = 0.34f;
            main.startSpeed = -1.9f;                                   // inward: from the shell to the head
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            var shape = c._motes.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.65f;
            shape.radiusThickness = 0f;
            var emission = c._motes.emission;
            emission.rateOverTime = 42f;
            c._motes.Play();
            c.Apply(0f);
            return c;
        }

        private Material Mat(Shader shader, Texture tex, Color color) {
            var m = new Material(shader) { name = "BatCharge" };
            m.SetTexture("_MainTex", tex);
            m.SetColor("_Color", color);
            _mats.Add(m);
            return m;
        }

        private void Apply(float k) {
            if (_glow != null) _glow.localScale = Vector3.one * Mathf.Lerp(0.25f, 0.95f, k);
            if (_core != null) _core.localScale = Vector3.one * Mathf.Lerp(0.08f, 0.34f, k * k);
            float flicker = 1f + 0.18f * Mathf.Sin(Time.time * 55f) * k;
            _mats[0].SetFloat(IntensityId, Mathf.Lerp(0.5f, 1.9f, k) * flicker);
            _mats[1].SetFloat(IntensityId, Mathf.Lerp(0.6f, 3.2f, k * k) * flicker);
        }

        public void Release() {
            if (_releasedAt >= 0f) return;
            _releasedAt = _time;
            transform.SetParent(null, true);   // the flash stays where the dart began
            if (_motes != null) _motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        public void Cancel() {
            Destroy(gameObject);
        }

        private void LateUpdate() {
            _time += Time.deltaTime;
            Camera cam = Camera.main;
            if (cam != null) {
                if (_glow != null) _glow.rotation = cam.transform.rotation;
                if (_core != null) _core.rotation = cam.transform.rotation;
            }
            if (_releasedAt < 0f) {
                Apply(Mathf.Clamp01(_time / _length));
                if (_time > _length + 1.5f) Destroy(gameObject);   // the bat is gone and nobody told us
                return;
            }
            const float flash = 0.22f;
            float k = (_time - _releasedAt) / flash;
            if (k >= 1f) {
                Destroy(gameObject);
                return;
            }
            if (_glow != null) _glow.localScale = Vector3.one * Mathf.Lerp(0.95f, 1.9f, k);
            if (_core != null) _core.localScale = Vector3.one * Mathf.Lerp(0.34f, 0.1f, k);
            _mats[0].SetFloat(IntensityId, 2.4f * (1f - k) * (1f - k));
            _mats[1].SetFloat(IntensityId, 3.2f * (1f - k));
        }

        private void OnDestroy() {
            foreach (Material m in _mats) Destroy(m);
        }
    }

    /// What is left of a bat: a purple flash, a ring running out over the floor, sparks, and a handful of small black
    /// bats (two-frame sprites, T_BatSwarm) that scatter upward and fade.
    public class ArcherBatBurst : MonoBehaviour {
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private const float Life = 2.4f;

        private readonly List<Material> _mats = new();
        private Transform _flash, _core, _ring;
        private float _time;

        public static void Spawn(Vector3 at, Color color, int bats) {
            Shader add = Shader.Find("RiguliteArcher/Additive Glow");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            var go = new GameObject("BatBurst");
            go.transform.position = at;
            var b = go.AddComponent<ArcherBatBurst>();
            if (add != null && glow != null) {
                b._flash = ArcherStaff.Quad("Flash", go.transform, b.Mat(add, glow, color), 0.5f);
                b._core = ArcherStaff.Quad("Core", go.transform, b.Mat(add, glow, Color.Lerp(color, Color.white, 0.7f)), 0.3f);
                Texture2D ringTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherRuneRing");
                if (ringTex != null) {
                    b._ring = ArcherStaff.Quad("Ring", go.transform, b.Mat(add, ringTex, color), 0.5f);
                    b._ring.SetPositionAndRotation(new Vector3(at.x, at.y - 0.16f, at.z), Quaternion.Euler(90f, Random.Range(0f, 360f), 0f));
                }

                ParticleSystem sparks = ArcherStaff.Motes("Sparks", go.transform, b.Mat(add, glow, color));
                b._mats[b._mats.Count - 1].SetFloat(IntensityId, 2.4f);
                var sm = sparks.main;
                sm.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
                sm.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 5f);
                sm.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
                sm.gravityModifier = 0.5f;
                var ss = sparks.shape;
                ss.enabled = true;
                ss.shapeType = ParticleSystemShapeType.Sphere;
                ss.radius = 0.12f;
                var drag = sparks.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.limit = 0.6f;
                drag.dampen = 0.12f;
                var se = sparks.emission;
                se.rateOverTime = 0f;
                sparks.Play();
                sparks.Emit(26);
            }

            Shader sprite = Shader.Find("RiguliteArcher/Alpha Sprite");
            Texture2D swarm = Resources.Load<Texture2D>("ArcherVfx/T_BatSwarm");
            if (sprite != null && swarm != null && bats > 0) {
                var m = new Material(sprite) { name = "BatSwarm" };
                m.SetTexture("_MainTex", swarm);
                m.SetColor("_Color", Color.white);
                b._mats.Add(m);
                ParticleSystem ps = ArcherStaff.Motes("SmallBats", go.transform, m);
                var main = ps.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
                main.startRotation = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone;        // up and out
                shape.angle = 62f;
                shape.radius = 0.1f;
                shape.rotation = new Vector3(-90f, 0f, 0f);
                var drag = ps.limitVelocityOverLifetime;               // a dash out of the burst, then fluttering
                drag.enabled = true;
                drag.limit = 1.3f;
                drag.dampen = 0.09f;
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 1.5f;
                noise.frequency = 0.9f;
                noise.scrollSpeed = 0.6f;
                var rise = ps.velocityOverLifetime;
                rise.enabled = true;
                rise.space = ParticleSystemSimulationSpace.World;
                rise.x = 0f;
                rise.y = 0.9f;
                rise.z = 0f;
                var sheet = ps.textureSheetAnimation;                  // wings up / wings down
                sheet.enabled = true;
                sheet.mode = ParticleSystemAnimationMode.Grid;
                sheet.numTilesX = 2;
                sheet.numTilesY = 1;
                sheet.animation = ParticleSystemAnimationType.WholeSheet;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
                sheet.cycleCount = 8;
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.12f, 1f), new Keyframe(1f, 0.7f)));
                var col = ps.colorOverLifetime;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var pe = ps.emission;
                pe.rateOverTime = 0f;
                ps.Play();
                ps.Emit(bats);
            }
            b.Apply();
        }

        private Material Mat(Shader shader, Texture tex, Color color) {
            var m = new Material(shader) { name = "BatBurst" };
            m.SetTexture("_MainTex", tex);
            m.SetColor("_Color", color);
            _mats.Add(m);
            return m;
        }

        private void Apply() {
            float k = Mathf.Clamp01(_time / 0.3f);
            float ease = 1f - (1f - k) * (1f - k);
            if (_flash != null) {
                _flash.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.5f, ease);
                _mats[0].SetFloat(IntensityId, 3f * (1f - k) * (1f - k));
            }
            if (_core != null) {
                _core.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.1f, ease);
                _mats[1].SetFloat(IntensityId, 4f * (1f - k));
            }
            if (_ring != null) {
                float r = Mathf.Clamp01(_time / 0.55f);
                _ring.localScale = Vector3.one * Mathf.Lerp(0.5f, 2.4f, 1f - (1f - r) * (1f - r));
                _mats[2].SetFloat(IntensityId, 1.7f * (1f - r) * (1f - r));
            }
        }

        private void LateUpdate() {
            _time += Time.deltaTime;
            if (_time >= Life) {
                Destroy(gameObject);
                return;
            }
            Camera cam = Camera.main;
            if (cam != null) {
                if (_flash != null) _flash.rotation = cam.transform.rotation;
                if (_core != null) _core.rotation = cam.transform.rotation;
            }
            Apply();
        }

        private void OnDestroy() {
            foreach (Material m in _mats) Destroy(m);
        }
    }
}
