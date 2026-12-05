using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackHero = RSG.Archer.Characters.ArcherHeroController;

namespace Art.RiguliteArcher {
    /// The plant turret: a stump with a carnivorous flower on a stem. It never walks. It comes up out of the floor
    /// (PlantTurret_Emerge: the stump first, then the head screws itself out of it), turns after the archer, rears back
    /// for a long, readable wind-up and lobs a big glob of green poison (PlantTurret_Attack, the spit at frame 24) - not
    /// at the archer but at the floor under his feet, where it bursts and hurts everyone within a tile of the point
    /// (two archers standing together both take it). A ring on the floor shows where it will land while it flies.
    /// When the archer stays out of its reach or out of its sight, it digs itself in (PlantTurret_Burrow), crawls under
    /// the floor and comes up again somewhere near him.
    ///
    /// The prefab (ArcherPlantTurretSetup builds it): this root stands on the floor, the model is on the child "Visual".
    /// Its splash is a heavy hit: it breaks a skill being cast (see ArcherCombat.HeavyHitFrame).
    /// While it is under the floor it is switched off (Update stops, it leaves ArcherEnemy.All, so nothing aims at it)
    /// and can't be hit; its coroutines go on, as they do on a disabled behaviour.
    public class ArcherPlantTurretEnemy : PackEnemy {
        private const int InvisibleMask = 1 << ArcherDungeon.InvisibleLayer;

        [Header("Rooted")]
        [Tooltip("The child that carries the model")]
        public Transform body;
        public Transform shadow;
        [Tooltip("The bone at the tip of the mouth (spit_socket): where the glob comes out")]
        public Transform spitSocket;

        [Header("Spit (PlantTurret_Attack: 24 frames of wind-up, the spit, 21 of recovery)")]
        public float fireRange = 7.5f;
        public float windup = 24f / 30f;
        [Tooltip("The aim is fixed this long before the spit: a step aside in time dodges it")]
        public float aimLock = 7f / 30f;
        public float recover = 21f / 30f;
        public float cooldown = 1.7f;
        [Tooltip("Before the first spit after it has come up, s")]
        public float firstShot = 0.6f;
        [Tooltip("The glob is lobbed at the archer's feet: seconds in the air, close and at full range")]
        public Vector2 globFlight = new(0.6f, 1.05f);
        [Tooltip("How high the lob goes over the straight line, m")]
        public float globHeight = 1.5f;
        [Tooltip("Everyone (every archer) within this of where it lands is hit, m: one floor tile around the point")]
        public float splashRadius = 1f;
        public int damage = 1;
        [Tooltip("A heavy hit breaks a skill being cast")]
        public bool heavyHit = true;
        public Color poison = new(0.42f, 1f, 0.18f);

        [Header("Burrow (the archer ran off or hid)")]
        [Tooltip("Farther than this, or out of sight, for burrowAfter seconds: it moves")]
        public float burrowDistance = 8f;
        public float burrowAfter = 1.4f;
        [Tooltip("PlantTurret_Burrow is 31 frames; arrows pass through it from this moment")]
        public float burrowTime = 31f / 30f;
        public float burrowSoftAt = 14f / 30f;
        public float underground = 0.75f;
        [Tooltip("It comes up this far from the archer, m")]
        public Vector2 reappear = new(3.4f, 5.6f);
        [Tooltip("PlantTurret_Emerge is 43 frames; arrows hit it from this moment (the stump is out)")]
        public float emergeTime = 43f / 30f;
        public float emergeSolidAt = 8f / 30f;

        [Header("Death (PlantTurret_Death: falls on its side, lies from frame 31)")]
        public float sinkFrom = 1.7f;
        public float sinkTime = 0.8f;
        public float sinkDepth = 0.6f;
        public Color soil = new(0.33f, 0.22f, 0.12f);

        private float _nextAttack, _outOfReach;
        private bool _hidden;
        private ArcherBatCharge _charge;

        private Vector3 MouthPos => spitSocket != null ? spitSocket.position : transform.position + Vector3.up * 0.67f + transform.forward * 0.37f;

        protected override void Awake() {
            base.Awake();
            if (body == null) body = transform.Find("Visual");
            if (shadow == null) shadow = transform.Find("Shadow");
            if (spitSocket == null && body != null) spitSocket = Find(body, "spit_socket");
        }

        private static Transform Find(Transform t, string name) {
            if (t.name == name) return t;
            foreach (Transform c in t) {
                Transform f = Find(c, name);
                if (f != null) return f;
            }
            return null;
        }

        protected override void Start() {
            base.Start();   // home, Idle
            StartCoroutine(Emerge());
        }

        protected override void OnAggro() {
            _nextAttack = Mathf.Max(_nextAttack, Time.time + firstShot);
        }

        protected override void Update() {
            base.Update();
            if (Dead) return;
            if (Current != State.Hit) visual.BlinkEnabled = Current != State.Attack;
        }

        /// rooted: no wandering
        protected override void TickIdle() {
            visual.Play("Idle", 0.2f);
        }

        protected override void TickChase() {
            Vector3 to = Flat(target.transform.position - transform.position);
            float dist = to.magnitude;
            Face(to);
            visual.Play("Idle", 0.2f);

            bool sees = Sees(MouthPos, target.AimPoint);
            _outOfReach = dist > burrowDistance || !sees ? _outOfReach + Time.deltaTime : 0f;
            if (_outOfReach >= burrowAfter) {
                _outOfReach = 0f;
                StartCoroutine(Relocate());
                return;
            }
            float off = Vector3.Angle(transform.forward, to);
            if (dist <= fireRange && sees && off < 30f && Time.time >= _nextAttack)
                StartCoroutine(Spit());
        }

        /// nothing solid between: it spits only at whom it sees, and digs in when he hides; the room's invisible walls don't count
        private bool Sees(Vector3 from, Vector3 to) {
            Vector3 d = to - from;
            foreach (RaycastHit h in Physics.RaycastAll(from, d.normalized, d.magnitude, ~InvisibleMask, QueryTriggerInteraction.Ignore)) {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<PackHero>() != null) continue;
                if (h.collider.GetComponentInParent<PackEnemy>() != null) continue;
                return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ the spit
        private IEnumerator Spit() {
            Current = State.Attack;
            Report("TURRET_WINDUP");
            visual.BlinkEnabled = false;
            visual.Play("Attack", 0.08f, true);
            ArcherAudio.Play("plant_charge", AimPoint, 0.85f);

            // not at the archer but at his feet: where he stands when the aim locks is where it comes down
            Vector3 aim = target ? target.transform.position : transform.position + transform.forward * 3f;
            for (float t = 0f; t < windup; t += Time.deltaTime) {
                float k = t / windup;
                if (_charge == null && t >= windup * 0.3f && body != null) {
                    _charge = ArcherBatCharge.Spawn(body, poison, windup * 0.7f);
                    if (_charge != null) _charge.transform.localScale = Vector3.one * 0.6f;
                }
                if (_charge != null) _charge.transform.position = MouthPos;
                visual.SetCharge(k * k * 0.8f);
                if (target && t < windup - aimLock) aim = target.transform.position;
                Face(Flat(aim - transform.position));
                yield return null;
            }

            Report("TURRET_SPIT");
            Vector3 from = MouthPos;
            if (_charge != null) {
                _charge.transform.position = from;
                _charge.Release();
            }
            _charge = null;
            visual.SetCharge(0f);
            ArcherAudio.Play("plant_spit", from);
            aim.y = home.y;
            float flight = Mathf.Lerp(globFlight.x, globFlight.y, Mathf.Clamp01(Flat(aim - from).magnitude / Mathf.Max(1f, fireRange)));
            ArcherPoisonGlob.Launch(from, aim, flight, globHeight, splashRadius, damage, heavyHit, poison);

            yield return new WaitForSeconds(recover);
            _nextAttack = Time.time + cooldown * Random.Range(0.85f, 1.2f);
            visual.BlinkEnabled = true;
            Current = target ? State.Chase : State.Idle;
        }

        protected override void InterruptAttack() {
            if (_charge != null) _charge.Cancel();
            _charge = null;
            if (visual != null) visual.SetCharge(0f);
        }

        // ------------------------------------------------------------------ in and out of the floor
        private IEnumerator Emerge() {
            Current = State.Attack;   // committed: a hit only flashes it
            Report("TURRET_EMERGE");
            visual.BlinkEnabled = false;
            cc.enabled = false;
            Show(true);
            visual.Play("Emerge", 0f, true);
            ArcherAudio.Play("plant_emerge", transform.position, 0.9f);
            ArcherDirtBurst.Spawn(transform.position, soil, poison, 16);
            if (target) transform.rotation = Quaternion.LookRotation(Flat(target.transform.position - transform.position) + transform.forward * 0.001f);
            for (float t = 0f; t < emergeTime; t += Time.deltaTime) {
                if (!cc.enabled && t >= emergeSolidAt) cc.enabled = true;
                if (target && t > emergeTime * 0.5f) Face(Flat(target.transform.position - transform.position));
                yield return null;
            }
            cc.enabled = true;
            _nextAttack = Mathf.Max(_nextAttack, Time.time + firstShot);
            visual.BlinkEnabled = true;
            Current = target ? State.Chase : State.Idle;
        }

        private IEnumerator Relocate() {
            Current = State.Attack;
            Report("TURRET_BURROW");
            visual.BlinkEnabled = false;
            visual.Play("Burrow", 0.1f, true);
            ArcherAudio.Play("plant_dig", transform.position, 0.9f);
            ArcherDirtBurst.Spawn(transform.position, soil, poison, 10, 0.35f);
            for (float t = 0f; t < burrowTime; t += Time.deltaTime) {
                if (cc.enabled && t >= burrowSoftAt) cc.enabled = false;
                yield return null;
            }
            ArcherDirtBurst.Spawn(transform.position, soil, poison, 8);
            Show(false);
            _hidden = true;
            enabled = false;   // out of ArcherEnemy.All: nothing aims at a hole in the floor

            yield return new WaitForSeconds(underground);
            if (target && PickSpot(target.transform.position, out Vector3 spot)) {
                transform.position = spot;
                home = spot;
            }
            _hidden = false;
            enabled = true;
            yield return Emerge();
        }

        /// A free spot at reappear distance from the archer, in the same room: nothing solid on it, nothing (walls,
        /// the room's invisible walls) between it and him, not on top of another enemy.
        private bool PickSpot(Vector3 hero, out Vector3 spot) {
            float r = Mathf.Max(0.3f, cc.radius);
            Vector3 eye = hero + Vector3.up * 0.4f;
            for (int i = 0; i < 30; i++) {
                float a = Random.Range(0f, Mathf.PI * 2f);
                float d = Random.Range(reappear.x, reappear.y) * (i < 20 ? 1f : 0.7f);
                Vector3 p = new(hero.x + Mathf.Cos(a) * d, home.y, hero.z + Mathf.Sin(a) * d);
                if (Physics.CheckSphere(p + Vector3.up * (r + 0.3f), r + 0.25f, ~0, QueryTriggerInteraction.Ignore))
                    continue;
                if (Blocked(eye, p + Vector3.up * 0.4f))
                    continue;
                if (OnTrap(p, r + 0.2f))
                    continue;
                bool crowded = false;
                foreach (PackEnemy e in All)
                    if (e != null && e != this && !e.Dead && Flat(e.transform.position - p).magnitude < 1.1f) { crowded = true; break; }
                if (crowded)
                    continue;
                spot = p;
                return true;
            }
            spot = transform.position;
            return false;
        }

        /// On or next to a trap: the spike plate and the pit's rim are floor to the physics (the sphere check passes over
        /// them), and the pendulum's blade sweeps an open area between its pillars. Footprints as ArcherRoomPlan keeps them.
        private static bool OnTrap(Vector3 p, float margin) {
            foreach (ArcherTrap t in ArcherTrap.All) {
                if (t == null) continue;
                float half = t.Type switch {
                    ArcherTrap.Kind.Spikes or ArcherTrap.Kind.Pit => 0.5f,
                    ArcherTrap.Kind.Turret => 0.25f,
                    _ => 1f,   // pendulum: the blade swings about a metre either side of the frame
                };
                Vector3 l = t.transform.InverseTransformPoint(p);
                if (Mathf.Abs(l.x) < half + margin && Mathf.Abs(l.z) < half + margin) return true;
            }
            return false;
        }

        private bool Blocked(Vector3 from, Vector3 to) {
            Vector3 d = to - from;
            foreach (RaycastHit h in Physics.RaycastAll(from, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore)) {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<PackHero>() != null) continue;
                if (h.collider.GetComponentInParent<PackEnemy>() != null) continue;
                return true;
            }
            return false;
        }

        private void Show(bool on) {
            if (visual != null && visual.renderers != null)
                foreach (Renderer r in visual.renderers)
                    if (r != null) r.enabled = on;
            if (shadow != null) shadow.gameObject.SetActive(on);
        }

        // ------------------------------------------------------------------ hits and death
        public override void TakeHit(int amount, Vector3 direction) {
            if (Dead || _hidden) return;
            base.TakeHit(amount, direction);
            if (!Dead) ArcherAudio.Play("plant_hit", AimPoint, 0.9f, 1f, 0f, 0.1f);
        }

        protected override void Die() {
            _hidden = false;
            enabled = true;
            Show(true);
            base.Die();
        }

        /// Runs after the pack's Die(): PlantTurret_Death is playing. It lies a moment, then the floor takes it back.
        protected override IEnumerator Vanish() {
            ArcherAudio.Play("plant_die", AimPoint);
            yield return new WaitForSeconds(sinkFrom);
            ArcherDirtBurst.Spawn(transform.position, soil, poison, 12, 0.5f);
            ArcherAudio.Play("plant_dig", transform.position, 0.6f, 0.85f);
            Vector3 from = body != null ? body.localPosition : Vector3.zero;
            Vector3 shadowScale = shadow != null ? shadow.localScale : Vector3.one;
            for (float t = 0f; t < sinkTime; t += Time.deltaTime) {
                float k = t / sinkTime;
                if (body != null) body.localPosition = from + Vector3.down * (sinkDepth * k * k);
                if (shadow != null) shadow.localScale = shadowScale * (1f - k);
                yield return null;
            }
            Destroy(gameObject);
        }

        private void OnDestroy() {
            if (_charge != null) _charge.Cancel();
        }
    }

    /// The glob a plant turret lobs: a big wobbling blob of green poison on a high arc, not at the archer but at the
    /// floor under his feet. From the moment it leaves the mouth a ring on the floor shows where it will come down and
    /// how far it reaches (one tile around the point); the fill inside the ring closes in as it falls. Where it lands
    /// it bursts (ArcherPoisonSplash) and hurts every archer standing in the ring - two players caught together both
    /// take the hit. It flies over everything: walls don't stop a lob.
    public class ArcherPoisonGlob : MonoBehaviour {
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private const float Size = 0.62f;   // the blob, m: big enough to read from the top-down camera

        private readonly List<Material> _mats = new();
        private Vector3 _from, _to;
        private float _flight, _height, _radius, _age;
        private int _damage;
        private bool _heavy;
        private Color _color;
        private Transform _body, _light, _core, _halo, _shadow;
        private ParticleSystem _drips;
        private ArcherPoisonMark _mark;
        private Vector3 _last;

        /// every glob thrown (from, to, flight, height, radius, colour): the host's game shows it in the guest's
        public static event System.Action<Vector3, Vector3, float, float, float, Color> Launched;

        public static ArcherPoisonGlob Launch(Vector3 from, Vector3 to, float flight, float height, float radius, int damage, bool heavy, Color color) {
            Launched?.Invoke(from, to, flight, height, radius, color);
            var go = new GameObject("PoisonGlob");
            go.transform.position = from;
            var g = go.AddComponent<ArcherPoisonGlob>();
            g._from = from;
            g._to = to;
            g._flight = Mathf.Max(0.2f, flight);
            g._height = height;
            g._radius = radius;
            g._damage = damage;
            g._heavy = heavy;
            g._color = color;
            g._last = from;
            g.Build();
            g._mark = ArcherPoisonMark.Spawn(to, radius, color, g._flight);
            return g;
        }

        private Material Mat(Shader shader, Texture tex, Color color, float intensity) {
            var m = new Material(shader) { name = "PoisonGlob" };
            m.SetTexture("_MainTex", tex);
            m.SetColor(ColorId, color);
            if (m.HasProperty(IntensityId)) m.SetFloat(IntensityId, intensity);
            _mats.Add(m);
            return m;
        }

        private void Build() {
            Shader add = Shader.Find("RiguliteArcher/Additive Glow");
            Shader alpha = Shader.Find("RiguliteArcher/Alpha Sprite");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            if (glow == null || alpha == null || add == null) return;
            // thick liquid: a dark, solid body, a lighter layer up and to one side (the light on a wet ball),
            // a hot core and a faint poisonous haze around
            Color dark = Color.Lerp(_color, new Color(0.03f, 0.2f, 0.02f), 0.6f);
            Color lit = Color.Lerp(_color, Color.white, 0.15f);
            _halo = ArcherStaff.Quad("Haze", transform, Mat(add, glow, _color, 0.7f), Size * 1.7f);
            _body = ArcherStaff.Quad("Body", transform, Mat(alpha, glow, new Color(dark.r, dark.g, dark.b, 1f), 1f), Size);
            _light = ArcherStaff.Quad("Lit", transform, Mat(alpha, glow, new Color(lit.r, lit.g, lit.b, 0.9f), 1f), Size * 0.66f);
            _core = ArcherStaff.Quad("Core", transform, Mat(add, glow, Color.Lerp(_color, Color.white, 0.4f), 1.6f), Size * 0.4f);
            // its shadow on the floor, under the flight: where it is over the ground
            _shadow = ArcherStaff.Quad("Shadow", transform, Mat(alpha, glow, new Color(0.02f, 0.08f, 0.02f, 0.55f), 1f), 0.5f);
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);

            _drips = ArcherStaff.Motes("Drips", transform, Mat(add, glow, _color, 1.5f));
            var main = _drips.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.15f);
            main.gravityModifier = 0.9f;
            var em = _drips.emission;
            em.rateOverTime = 45f;
            var shape = _drips.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Size * 0.3f;
            _drips.Play();
        }

        private Vector3 At(float u) {
            Vector3 p = Vector3.LerpUnclamped(_from, _to, u);
            p.y += _height * 4f * u * (1f - u);
            return p;
        }

        private void Update() {
            _age += Time.deltaTime;
            float u = Mathf.Clamp01(_age / _flight);
            Vector3 p = At(u);
            Vector3 vel = (p - _last) / Mathf.Max(1e-4f, Time.deltaTime);
            _last = p;
            transform.position = p;
            if (_shadow != null) {
                _shadow.position = new Vector3(p.x, _to.y + 0.025f, p.z);
                float near = 1f - Mathf.Clamp01((p.y - _to.y) / (_height + 0.8f));
                _shadow.localScale = Vector3.one * Mathf.Lerp(0.35f, 0.75f, near);
            }
            if (u >= 1f) {
                Land();
                return;
            }
            Camera cam = Camera.main;
            if (cam == null || _body == null) return;
            // a blob, not a ball: stretched along its flight on the screen, wobbling as it goes
            Vector3 a = cam.WorldToScreenPoint(p), b = cam.WorldToScreenPoint(p + vel * 0.05f);
            float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
            float wob = Mathf.Sin(_age * 26f) * 0.09f;
            float stretch = 1f + Mathf.Clamp01(vel.magnitude / 9f) * 0.3f + wob;
            Quaternion face = cam.transform.rotation * Quaternion.Euler(0f, 0f, ang);
            _body.rotation = face;
            _body.localScale = new Vector3(Size * stretch, Size / stretch, 1f);
            if (_halo != null) _halo.rotation = face;
            // the light on it stays up and to the left, a hair nearer the camera than the body
            Transform ct = cam.transform;
            Vector3 lit = p + (ct.up * 0.07f - ct.right * 0.06f) * Size * 1.6f - ct.forward * 0.02f;
            if (_light != null) _light.SetPositionAndRotation(lit, ct.rotation);
            if (_core != null) {
                _core.SetPositionAndRotation(lit + (ct.up * 0.02f - ct.right * 0.02f) - ct.forward * 0.02f, ct.rotation);
                _mats[3].SetFloat(IntensityId, 1.4f + 0.4f * Mathf.Sin(_age * 18f));
            }
        }

        private void Land() {
            Vector3 at = _to;
            int hits = 0;
            // every archer: ours carry a disabled target proxy (ArcherCombat), the pack's own hero is one itself
            var heroes = new HashSet<PackHero>();
            foreach (ArcherCombat c in Object.FindObjectsByType<ArcherCombat>(FindObjectsSortMode.None))
                if (c.TargetProxy != null) heroes.Add(c.TargetProxy);
            foreach (PackHero h in Object.FindObjectsByType<PackHero>(FindObjectsSortMode.None))
                heroes.Add(h);
            foreach (PackHero hero in heroes) {
                if (hero == null || hero.Dead) continue;
                Vector3 d = hero.transform.position - at;
                d.y = 0f;
                if (d.magnitude > _radius + 0.2f) continue;   // + about half a body: a foot in the ring counts
                if (_heavy) ArcherCombat.HeavyHitFrame = Time.frameCount;
                hero.TakeHit(_damage, d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward);
                hits++;
            }
            PackEnemy.Log?.Invoke("TURRET_SPLASH hits=" + hits + " at=" + at.ToString("F2"));
            ArcherAudio.Play("plant_splat", at);
            ArcherPoisonSplash.Spawn(at, _radius, _color);
            if (_mark != null) _mark.End();
            if (_drips != null) {
                _drips.transform.SetParent(null, true);
                _drips.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                var main = _drips.main;
                main.stopAction = ParticleSystemStopAction.Destroy;
                _drips = null;
            }
            Destroy(gameObject);
        }

        private void OnDestroy() {
            if (_mark != null) _mark.End();
            // the detached drips keep the last material alive for their last moments
            for (int i = 0; i < _mats.Count; i++)
                if (_mats[i] != null) Destroy(_mats[i], i == _mats.Count - 1 ? 0.7f : 0f);
        }
    }

    /// The warning on the floor while a glob is in the air: a ring as big as the hit, breathing, and a glow inside it
    /// that closes in from the edge to the middle as the glob comes down.
    public class ArcherPoisonMark : MonoBehaviour {
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private const float RingAt = 0.86f;   // where the ring sits on T_PoisonRing (half-size = 1)

        private readonly List<Material> _mats = new();
        private Transform _ring, _fill;
        private float _length, _time, _radius, _endAt = -1f;

        public static ArcherPoisonMark Spawn(Vector3 at, float radius, Color color, float length) {
            Shader add = Shader.Find("RiguliteArcher/Additive Glow");
            Texture2D ring = Resources.Load<Texture2D>("ArcherVfx/T_PoisonRing");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            if (add == null || ring == null || glow == null) return null;
            var go = new GameObject("PoisonMark");
            go.transform.SetPositionAndRotation(new Vector3(at.x, at.y + 0.03f, at.z), Quaternion.Euler(90f, Random.Range(0f, 360f), 0f));
            var m = go.AddComponent<ArcherPoisonMark>();
            m._length = length;
            m._radius = radius;
            m._ring = ArcherStaff.Quad("Ring", go.transform, m.Mat(add, ring, color), 1f);
            m._fill = ArcherStaff.Quad("Fill", go.transform, m.Mat(add, glow, color), 1f);
            m.Apply();
            return m;
        }

        private Material Mat(Shader shader, Texture tex, Color color) {
            var m = new Material(shader) { name = "PoisonMark" };
            m.SetTexture("_MainTex", tex);
            m.SetColor(ColorId, color);
            _mats.Add(m);
            return m;
        }

        public void End() {
            if (this != null && _endAt < 0f) _endAt = _time;
        }

        private void Apply() {
            float k = Mathf.Clamp01(_time / _length);
            float appear = Mathf.Clamp01(_time / 0.12f);
            float gone = _endAt < 0f ? 1f : 1f - Mathf.Clamp01((_time - _endAt) / 0.12f);
            float pulse = 1f + 0.06f * Mathf.Sin(_time * 16f);
            float full = _radius * 2f / RingAt;                    // the ring's edge exactly at the radius
            _ring.localScale = Vector3.one * full * Mathf.Lerp(1.25f, 1f, 1f - (1f - appear) * (1f - appear)) * pulse;
            _mats[0].SetFloat(IntensityId, (0.9f + 1.1f * k) * appear * gone);
            // the glow grows from the middle to the ring as the glob falls: when it fills the ring, it hits
            _fill.localScale = Vector3.one * _radius * 2.3f * Mathf.Lerp(0.15f, 1f, k * k);
            _mats[1].SetFloat(IntensityId, (0.25f + 0.6f * k * k) * appear * gone);
        }

        private void LateUpdate() {
            _time += Time.deltaTime;
            if (_endAt >= 0f && _time - _endAt > 0.13f || _time > _length + 3f) {
                Destroy(gameObject);
                return;
            }
            Apply();
        }

        private void OnDestroy() {
            foreach (Material m in _mats) Destroy(m);
        }
    }

    /// Where a poison glob comes down: a green flash, a shock ring running out to the edge of the hit, a crown of
    /// drops thrown up and falling back, a glowing splat of poison on the floor that bubbles, breathes out a sickly haze
    /// and soaks away.
    public class ArcherPoisonSplash : MonoBehaviour {
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private const float Life = 3.4f;
        private const float RingAt = 0.86f;

        private readonly List<Material> _mats = new();
        private Transform _flash, _wave, _puddle, _puddleGlow;
        private Material _flashMat, _waveMat, _puddleMat, _puddleGlowMat;
        private Color _puddleColor;
        private float _time, _radius, _spin;

        public static void Spawn(Vector3 at, float radius, Color color) {
            Shader add = Shader.Find("RiguliteArcher/Additive Glow");
            Shader alpha = Shader.Find("RiguliteArcher/Alpha Sprite");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            Texture2D ring = Resources.Load<Texture2D>("ArcherVfx/T_PoisonRing");
            Texture2D splat = Resources.Load<Texture2D>("ArcherVfx/T_PoisonSplat");
            if (add == null || alpha == null || glow == null) return;
            var go = new GameObject("PoisonSplash");
            go.transform.position = at;
            var s = go.AddComponent<ArcherPoisonSplash>();
            s._radius = radius;
            s._spin = Random.Range(0f, 360f);
            Quaternion flat = Quaternion.Euler(90f, s._spin, 0f);
            Vector3 floor = at + Vector3.up * 0.02f;

            if (splat != null) {
                s._puddleColor = Color.Lerp(color, new Color(0.05f, 0.25f, 0.03f), 0.35f);
                s._puddle = ArcherStaff.Quad("Puddle", go.transform, s._puddleMat = s.Mat(alpha, splat, s._puddleColor, 1f), 0.1f);
                s._puddle.SetPositionAndRotation(floor, flat);
                s._puddleGlow = ArcherStaff.Quad("PuddleGlow", go.transform, s._puddleGlowMat = s.Mat(add, splat, color, 0.8f), 0.1f);
                s._puddleGlow.SetPositionAndRotation(floor + Vector3.up * 0.005f, flat);
            }
            if (ring != null) {
                s._wave = ArcherStaff.Quad("Wave", go.transform, s._waveMat = s.Mat(add, ring, Color.Lerp(color, Color.white, 0.25f), 2.5f), 0.1f);
                s._wave.SetPositionAndRotation(floor + Vector3.up * 0.01f, flat);
            }
            s._flash = ArcherStaff.Quad("Flash", go.transform, s._flashMat = s.Mat(add, glow, color, 3f), radius * 2.6f);
            s._flash.position = at + Vector3.up * 0.3f;

            // the crown: bright drops and darker gobs thrown up and out, falling back
            ParticleSystem drops = ArcherStaff.Motes("Drops", go.transform, s.Mat(add, glow, color, 1.7f));
            Throw(drops, 2.2f, 5f, 0.06f, 0.15f, 36, radius);
            ParticleSystem gobs = ArcherStaff.Motes("Gobs", go.transform, s.Mat(alpha, glow, new Color(s._puddleColor.r, s._puddleColor.g, s._puddleColor.b, 1f), 1f));
            Throw(gobs, 1.6f, 3.6f, 0.12f, 0.24f, 14, radius);

            // the haze: slow, swelling puffs rising off the puddle, and small bubbles popping in it
            ParticleSystem haze = ArcherStaff.Motes("Haze", go.transform, s.Mat(alpha, glow, new Color(0.4f, 0.75f, 0.22f, 0.28f), 1f));
            var hm = haze.main;
            hm.duration = 1.8f;
            hm.loop = false;
            hm.startDelay = 0.1f;
            hm.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.7f);
            hm.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            hm.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.75f);
            hm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var hs = haze.shape;
            hs.enabled = true;
            hs.shapeType = ParticleSystemShapeType.Circle;
            hs.radius = radius * 0.7f;
            hs.rotation = new Vector3(-90f, 0f, 0f);
            var hsz = haze.sizeOverLifetime;
            hsz.enabled = true;
            hsz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 1.5f)));
            var hr = haze.rotationOverLifetime;
            hr.enabled = true;
            hr.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var he = haze.emission;
            he.rateOverTime = 9f;
            haze.Play();

            ParticleSystem bubbles = ArcherStaff.Motes("Bubbles", go.transform, s.Mat(add, glow, Color.Lerp(color, Color.white, 0.3f), 1.6f));
            var bm = bubbles.main;
            bm.duration = 2.2f;
            bm.loop = false;
            bm.startDelay = 0.15f;
            bm.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            bm.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.5f);
            bm.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            var bs = bubbles.shape;
            bs.enabled = true;
            bs.shapeType = ParticleSystemShapeType.Circle;
            bs.radius = radius * 0.8f;
            bs.rotation = new Vector3(-90f, 0f, 0f);
            var bsz = bubbles.sizeOverLifetime;
            bsz.enabled = true;
            bsz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.8f, 1f), new Keyframe(1f, 1.6f)));
            var be = bubbles.emission;
            be.rateOverTime = 16f;
            bubbles.Play();

            s.Apply();
        }

        private static void Throw(ParticleSystem ps, float vMin, float vMax, float sMin, float sMax, int count, float radius) {
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(vMin, vMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sMin, sMax);
            main.gravityModifier = 1.4f;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 55f;
            shape.radius = radius * 0.25f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var em = ps.emission;
            em.rateOverTime = 0f;
            ps.Play();
            ps.Emit(count);
        }

        private Material Mat(Shader shader, Texture tex, Color color, float intensity) {
            var m = new Material(shader) { name = "PoisonSplash" };
            m.SetTexture("_MainTex", tex);
            m.SetColor(ColorId, color);
            if (m.HasProperty(IntensityId)) m.SetFloat(IntensityId, intensity);
            _mats.Add(m);
            return m;
        }

        private static float EaseOut(float k) => 1f - (1f - k) * (1f - k);

        private void Apply() {
            float full = _radius * 2f / RingAt;
            float k = Mathf.Clamp01(_time / 0.22f);
            if (_flash != null) {
                _flash.localScale = Vector3.one * _radius * Mathf.Lerp(1.2f, 2.8f, EaseOut(k));
                _flashMat.SetFloat(IntensityId, 3f * (1f - k) * (1f - k));
            }
            if (_wave != null) {
                float w = Mathf.Clamp01(_time / 0.26f);
                _wave.localScale = Vector3.one * full * Mathf.Lerp(0.25f, 1.08f, EaseOut(w));
                float fade = 1f - Mathf.Clamp01((_time - 0.12f) / 0.4f);
                _waveMat.SetFloat(IntensityId, 2.6f * fade * fade);
            }
            if (_puddle != null) {
                // pops out past its size and settles, lies, then soaks away (shrinks a little and fades)
                float pop = Mathf.Clamp01(_time / 0.28f);
                float over = 1f + 0.18f * Mathf.Sin(pop * Mathf.PI) * (1f - pop * 0.4f);
                float soak = Mathf.Clamp01((_time - 1.8f) / (Life - 2.0f));
                float size = _radius * 2.3f * EaseOut(pop) * over * Mathf.Lerp(1f, 0.85f, soak);
                _puddle.localScale = Vector3.one * Mathf.Max(0.01f, size);
                _puddleGlow.localScale = _puddle.localScale;
                Color c = _puddleColor;
                c.a = 0.92f * (1f - soak * soak);
                _puddleMat.SetColor(ColorId, c);
                float breathe = 0.55f + 0.2f * Mathf.Sin(_time * 5f);
                float hot = Mathf.Lerp(1.6f, 1f, Mathf.Clamp01(_time / 0.5f));
                _puddleGlowMat.SetFloat(IntensityId, breathe * hot * (1f - soak));
            }
        }

        private void LateUpdate() {
            _time += Time.deltaTime;
            if (_time >= Life) {
                Destroy(gameObject);
                return;
            }
            Camera cam = Camera.main;
            if (cam != null && _flash != null) _flash.rotation = cam.transform.rotation;
            Apply();
        }

        private void OnDestroy() {
            foreach (Material m in _mats) Destroy(m);
        }
    }

    /// Soil thrown up where a plant turret goes into or comes out of the floor: brown clods on short arcs and a few
    /// green motes.
    public class ArcherDirtBurst : MonoBehaviour {
        private readonly List<Material> _mats = new();

        public static void Spawn(Vector3 at, Color soil, Color green, int clods, float delay = 0f) {
            Shader alpha = Shader.Find("RiguliteArcher/Alpha Sprite");
            Shader add = Shader.Find("RiguliteArcher/Additive Glow");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            if (glow == null || alpha == null) return;
            var go = new GameObject("DirtBurst");
            go.transform.position = at + Vector3.up * 0.05f;
            var b = go.AddComponent<ArcherDirtBurst>();
            ParticleSystem dirt = ArcherStaff.Motes("Clods", go.transform, b.Mat(alpha, glow, soil));
            var main = dirt.main;
            main.startDelay = delay;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.3f, 2.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.17f);
            main.gravityModifier = 1.3f;
            var shape = dirt.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.22f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var burst = dirt.emission;
            burst.rateOverTime = 0f;
            burst.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)clods) });
            dirt.Play();
            if (add != null) {
                ParticleSystem motes = ArcherStaff.Motes("Motes", go.transform, b.Mat(add, glow, green));
                var mm = motes.main;
                mm.startDelay = delay;
                mm.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                mm.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
                mm.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
                var ms = motes.shape;
                ms.enabled = true;
                ms.shapeType = ParticleSystemShapeType.Circle;
                ms.radius = 0.3f;
                ms.rotation = new Vector3(-90f, 0f, 0f);
                var me = motes.emission;
                me.rateOverTime = 0f;
                me.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Max(3, clods / 2)) });
                motes.Play();
            }
            Destroy(go, 1.6f + delay);
        }

        private Material Mat(Shader shader, Texture tex, Color color) {
            var m = new Material(shader) { name = "DirtBurst" };
            m.SetTexture("_MainTex", tex);
            m.SetColor("_Color", color);
            _mats.Add(m);
            return m;
        }

        private void OnDestroy() {
            foreach (Material m in _mats) Destroy(m);
        }
    }
}
