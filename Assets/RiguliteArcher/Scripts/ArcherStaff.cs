using UnityEngine;
using UnityEngine.Rendering;

namespace Art.RiguliteArcher {
    /// The archer's third weapon: the staff in the right hand ("Archer_Staff" inside SK_RiguliteArcher.fbx, one child per
    /// grade: Staff_L1 / L2 / L3; the crystal is the part Staff_Lx_Crystal). Shows the staff, keeps its grade in step
    /// with the outfit grade, and does the magic: the crystal glows all the time (emissive bright enough for the bloom,
    /// a halo and a small light, like the bow's gem), fills with light during the cast and flashes as the projectile
    /// leaves it. The magic is white for the L1 / L2 crystal and gold for the L3 one.
    [DefaultExecutionOrder(121)]
    public class ArcherStaff : MonoBehaviour {
        private const string AtlasPath = "ArcherStaff/T_RiguliteArcher_Staff";
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int PulseId = Shader.PropertyToID("_Pulse");
        private static readonly int KeyLowId = Shader.PropertyToID("_KeyLow");
        private static readonly int KeyHighId = Shader.PropertyToID("_KeyHigh");

        [Tooltip("The weapon pops in when switched (R)")]
        [SerializeField] private float _swapPopTime = 0.16f;

        [Header("Magic")]
        [Tooltip("Crystal of grades 1 and 2: white")]
        [SerializeField, ColorUsage(false, true)] private Color _coldColor = new(0.92f, 0.96f, 1f);
        [Tooltip("Crystal of grade 3")]
        [SerializeField, ColorUsage(false, true)] private Color _goldColor = new(1f, 0.7f, 0.2f);
        [Tooltip("Emissive glow of the crystal itself (HDR: above 1 it feeds the bloom), as on the bow's gem")]
        [SerializeField] private float _crystalEmission = 2f;
        [Tooltip("The same for the gold crystal of grade 3. Only its red channel gets above the bloom threshold, so it needs\n"
            + "more to bloom like the bow's gem (gem: 0.9 x 2.6 = 2.3 in red; this crystal: 0.88 x 2.7)")]
        [SerializeField] private float _goldEmission = 2.7f;
        [SerializeField] private float _pulseSpeed = 2.4f;
        [Tooltip("Light sprite on the crystal: size in metres and brightness at rest (the cast adds to both)")]
        [SerializeField] private float _haloSize = 0.3f;
        [SerializeField] private float _haloIntensity = 0.7f;
        [Tooltip("Small light the crystal throws on the hood and the hand. Keep it low: lit surfaces blow out fast")]
        [SerializeField] private float _crystalLight = 0.35f;
        [SerializeField] private float _crystalLightRange = 0.7f;
        [Tooltip("How fast the flash of the cast dies out, 1/s")]
        [SerializeField] private float _flashFade = 4.5f;

        /// what one crystal colour looks like in flight; shared by all its projectiles
        public class Look {
            public Color Color;
            public Material Core, Halo, Trail, Spark, Flash;
        }

        private class Part {
            public GameObject Root;
            public Renderer Crystal;
            public Material Overlay;      // emissive copy of the crystal drawn on top of it
        }

        [System.NonSerialized] private bool _ready;
        [System.NonSerialized] private Part[] _parts;
        [System.NonSerialized] private Look _cold, _gold;
        [System.NonSerialized] private Transform _halo;
        [System.NonSerialized] private Material _haloMat;
        [System.NonSerialized] private Light _light;
        [System.NonSerialized] private Shader _additive;
        [System.NonSerialized] private Texture2D _glowTex, _trailTex;
        private Transform _root;
        private Vector3 _rootScale = Vector3.one;
        private ArcherGrades _grades;
        private ArcherController _ctrl;
        private Material _material;
        private bool _equipped;
        private int _shownGrade = -1;
        private bool _shownEquipped;
        private float _pop = 1f, _charge, _flash;
        private bool _stowed;
        private Camera _cam;

        public bool Equipped => _equipped;
        public Transform Root => _root;
        /// the model with the staff has been imported (SK_RiguliteArcher.fbx re-exported with Archer_Staff)
        public bool Available {
            get {
                Setup();
                return _root != null;
            }
        }

        private int Grade => Mathf.Clamp(_grades != null ? _grades.Grade : 3, 1, 3);
        private Part Current => _parts != null ? _parts[Grade - 1] : null;
        private string FxName => "ArcherStaff FX (" + name + ")";

        private static Transform Find(Transform under, string n) {
            foreach (Transform t in under.GetComponentsInChildren<Transform>(true))
                if (t.name == n) return t;
            return null;
        }

        private void Setup() {
            if (_ready)
                return;
            _ready = true;
            _grades = GetComponent<ArcherGrades>();
            _ctrl = GetComponent<ArcherController>();
            if (_root == null) _root = Find(transform, "Archer_Staff");
            _parts = new Part[3];
            if (_root == null)
                return;
            _rootScale = _root.localScale;
            _additive = Shader.Find("RiguliteArcher/Additive Glow");
            _glowTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            _trailTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherTrail");
            Shader gem = Shader.Find("RiguliteArcher/Gem Glow Overlay");
            var atlas = Resources.Load<Texture2D>(AtlasPath);
            for (int i = 0; i < 3; i++) {
                string prefix = "Staff_L" + (i + 1);
                Transform g = Find(_root, prefix);
                if (g == null) continue;
                var p = new Part { Root = g.gameObject };
                Transform crystal = Find(g, prefix + "_Crystal");
                if (crystal != null) p.Crystal = crystal.GetComponent<Renderer>();
                _parts[i] = p;
            }
            ApplyMaterial(atlas);
            // the crystal glows by itself: its own texture again, added on top (an extra material slot)
            for (int i = 0; i < 3; i++) {
                Part p = _parts[i];
                if (p == null || p.Crystal == null || gem == null || atlas == null) continue;
                var plain = new System.Collections.Generic.List<Material>();
                foreach (Material m in p.Crystal.sharedMaterials)
                    if (m == null || m.shader != gem) plain.Add(m);   // without an overlay left by an earlier setup
                p.Overlay = new Material(gem) { name = "ArcherStaff Crystal L" + (i + 1) };
                p.Overlay.SetTexture(BaseMapId, atlas);
                // the shader keys the bow's gem out of the wood around it; here the whole mesh is crystal
                p.Overlay.SetFloat(KeyLowId, -2f);
                p.Overlay.SetFloat(KeyHighId, -1f);
                p.Overlay.SetColor(EmissionId, ColorOf(i + 1) * EmissionOf(i + 1));
                p.Overlay.SetFloat(PulseId, 0.75f);
                plain.Add(p.Overlay);
                p.Crystal.sharedMaterials = plain.ToArray();
            }
            if (_additive != null && _glowTex != null) {
                GameObject stale = GameObject.Find(FxName);
                if (stale != null) Destroy(stale);
                var fx = new GameObject(FxName);
                _haloMat = Additive(_glowTex, _coldColor, 0f);
                _halo = Quad("CrystalHalo", fx.transform, _haloMat, _haloSize);
                _halo.gameObject.SetActive(false);
                var lg = new GameObject("CrystalLight");
                lg.transform.SetParent(fx.transform, false);
                _light = lg.AddComponent<Light>();
                _light.type = LightType.Point;
                _light.shadows = LightShadows.None;
                _light.enabled = false;
            }
            _shownGrade = -1;
        }

        private Color ColorOf(int grade) => grade >= 3 ? _goldColor : _coldColor;
        private float EmissionOf(int grade) => grade >= 3 ? _goldEmission : _crystalEmission;

        /// The staff has its own atlas. If the importer didn't give its renderers a material with that atlas
        /// (the editor setup does), make one from the archer's material here.
        private void ApplyMaterial(Texture2D atlas) {
            if (atlas == null)
                return;
            Material source = null;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) {
                if (r.transform.IsChildOf(_root) || r.sharedMaterial == null || !r.sharedMaterial.HasProperty(BaseMapId)) continue;
                if (r.name.StartsWith("Archer_")) { source = r.sharedMaterial; break; }
            }
            foreach (Renderer r in _root.GetComponentsInChildren<Renderer>(true)) {
                Material m = r.sharedMaterial;
                if (m != null && m.HasProperty(BaseMapId) && m.GetTexture(BaseMapId) == atlas) continue;
                if (_material == null) {
                    if (source == null) return;
                    _material = new Material(source) { name = "M_RiguliteArcher_Staff (runtime)" };
                    _material.SetTexture(BaseMapId, atlas);
                    if (_material.HasProperty(MainTexId)) _material.SetTexture(MainTexId, atlas);
                }
                r.sharedMaterial = _material;
            }
        }

        // ------------------------------------------------------------------ building blocks (also for the projectile)
        private Material Additive(Texture tex, Color color, float intensity) {
            var m = new Material(_additive) { name = "ArcherStaff " + (tex != null ? tex.name : "glow") };
            m.SetTexture(MainTexId, tex);
            m.SetColor(ColorId, color);
            m.SetFloat(IntensityId, intensity);
            return m;
        }

        public static Transform Quad(string name, Transform parent, Material mat, float size) {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * size;
            go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            return go.transform;
        }

        /// a particle system of glowing dots that fade out; the caller sets emission and motion
        public static ParticleSystem Motes(string name, Transform parent, Material mat) {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = 80;
            main.playOnAwake = false;
            main.startColor = Color.white;
            var shape = ps.shape;
            shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private Look LookFor(int grade) {
            bool gold = grade >= 3;
            Look look = gold ? _gold : _cold;
            if (look != null || _additive == null || _glowTex == null)
                return look;
            Color c = ColorOf(grade);
            look = new Look {
                Color = c,
                Core = Additive(_glowTex, Color.Lerp(c, Color.white, 0.7f), 2.4f),
                Halo = Additive(_glowTex, c, 1.3f),
                Trail = Additive(_trailTex != null ? _trailTex : _glowTex, c, 1.7f),
                Spark = Additive(_glowTex, Color.Lerp(c, Color.white, 0.35f), 2f),
                Flash = Additive(_glowTex, c, 2.6f),
            };
            if (gold) _gold = look; else _cold = look;
            return look;
        }

        // ------------------------------------------------------------------ weapon
        public void Equip(bool staff) {
            Setup();
            if (_root == null)
                staff = false;
            if (_equipped == staff)
                return;
            _equipped = staff;
            _pop = 0f;
            _charge = _flash = 0f;
            Refresh();
        }

        /// Put away for an emote: hidden (with its glow) until it is taken out again (with a pop).
        public void Stow(bool stowed) {
            Setup();
            if (_stowed == stowed)
                return;
            _stowed = stowed;
            if (!stowed) _pop = 0f;
            Refresh();
        }

        private void Refresh() {
            int grade = Grade;
            _shownGrade = grade;
            _shownEquipped = _equipped;
            if (_root == null)
                return;
            bool shown = _equipped && !_stowed;
            if (_root.gameObject.activeSelf != shown) _root.gameObject.SetActive(shown);
            for (int i = 0; i < 3; i++)
                if (_parts[i] != null && _parts[i].Root.activeSelf != (i + 1 == grade)) _parts[i].Root.SetActive(i + 1 == grade);
        }

        /// the middle of the crystal of the grade in hand, in the world
        public Vector3 CrystalPoint {
            get {
                Setup();
                Part p = Current;
                if (p != null && p.Crystal != null)
                    return p.Crystal.bounds.center;
                return transform.position + Vector3.up * 0.9f;
            }
        }

        /// The cast: a magic projectile appears in the crystal, which flashes. The caller aims and launches it.
        /// Null when the staff is not in hand.
        public ArcherArrow Fire(out Vector3 origin) {
            Setup();
            origin = transform.position;
            Part p = Current;
            if (!_equipped || p == null)
                return null;
            origin = CrystalPoint;
            var go = new GameObject("ArcherStaffBolt");
            go.transform.position = origin;
            var arrow = go.AddComponent<ArcherArrow>();
            go.AddComponent<ArcherStaffBolt>().Setup(arrow, LookFor(Grade));
            _flash = 1f;
            _charge = 0f;
            return arrow;
        }

        private void LateUpdate() {
            Setup();
            if (_root == null)
                return;
            int grade = Grade;
            if (grade != _shownGrade || _shownEquipped != _equipped)
                Refresh();
            float dt = Time.deltaTime;

            // weapon switch: a quick pop with a little overshoot
            if (_pop < 1f) {
                _pop = Mathf.MoveTowards(_pop, 1f, dt / Mathf.Max(_swapPopTime, 1e-3f));
                float k = _pop - 1f;
                _root.localScale = _rootScale * Mathf.Max(0.3f, 1f + 2.6f * k * k * k + 1.6f * k * k);
            }

            // the crystal: glows and breathes at rest, fills with light through the wind-up, flashes on the release
            bool casting = _equipped && _ctrl != null && _ctrl.IsCasting;
            float want = casting ? Mathf.SmoothStep(0f, 1f, _ctrl.CastProgress) : 0f;
            _charge = want > _charge ? want : Mathf.MoveTowards(_charge, want, dt * 6f);
            _flash = Mathf.MoveTowards(_flash, 0f, dt * _flashFade);
            Part p = Current;
            if (p == null)
                return;
            Color color = ColorOf(grade);
            float breathe = Mathf.Sin(Time.time * _pulseSpeed);
            float pulse = 0.75f + 0.25f * breathe + 0.9f * _charge + 1.5f * _flash;
            if (p.Overlay != null) {
                p.Overlay.SetColor(EmissionId, color * EmissionOf(grade));
                p.Overlay.SetFloat(PulseId, pulse);
            }
            if (_halo == null)
                return;
            bool show = _equipped && p.Crystal != null && p.Crystal.gameObject.activeInHierarchy;
            if (_halo.gameObject.activeSelf != show) _halo.gameObject.SetActive(show);
            if (_light != null && _light.enabled != show) _light.enabled = show;
            if (!show)
                return;
            if (_cam == null) _cam = Camera.main;
            Vector3 c = p.Crystal.bounds.center;
            // the halo swells with the charge; the flash opens it up as it fades
            _halo.SetPositionAndRotation(c, _cam != null ? _cam.transform.rotation : Quaternion.identity);
            _halo.localScale = Vector3.one * (_haloSize * (0.85f + 0.15f * pulse + 0.9f * Mathf.Sin(_flash * Mathf.PI)));
            _haloMat.SetColor(ColorId, color);
            _haloMat.SetFloat(IntensityId, _haloIntensity * pulse + 1.6f * _flash);
            if (_light != null) {
                _light.transform.position = c;
                _light.color = color;
                _light.range = _crystalLightRange;
                // the light only breathes a little; the flare of the cast stays in the crystal and the halo
                _light.intensity = _crystalLight * (0.85f + 0.15f * breathe + 0.25f * _charge + 0.4f * _flash);
            }
        }

        private void OnDestroy() {
            if (_halo != null && _halo.parent != null) Destroy(_halo.parent.gameObject);
        }
    }

    /// The look of one magic projectile of the staff: a glowing orb with a light trail and sparks, and a burst where it
    /// hits. It flies and deals damage as an ArcherArrow, but doesn't stay stuck in what it hit.
    public class ArcherStaffBolt : MonoBehaviour {
        private const float CoreSize = 0.13f, HaloSize = 0.36f;

        private ArcherStaff.Look _look;
        private ArcherArrow _arrow;
        private Transform _core, _halo;
        private TrailRenderer _trail;
        private ParticleSystem _sparks;
        private Camera _cam;
        private float _age, _fadeFrom = -1f;
        private bool _started, _hit;

        public void Setup(ArcherArrow arrow, ArcherStaff.Look look) {
            _arrow = arrow;
            _look = look;
            if (arrow != null) {
                arrow.Silent = true;   // the orb has its own sounds
                arrow.Stuck += OnStuck;
                arrow.Expired += OnExpired;
            }
            if (look == null)
                return;
            // the arrow script tests for hits from its tip: the orb sits there
            var tip = new Vector3(0f, 0f, arrow != null ? arrow.TipOffset : 0f);
            _halo = ArcherStaff.Quad("Halo", transform, look.Halo, HaloSize);
            _halo.localPosition = tip;
            _core = ArcherStaff.Quad("Core", transform, look.Core, CoreSize);
            _core.localPosition = tip;

            var tgo = new GameObject("Trail");
            tgo.transform.SetParent(transform, false);
            tgo.transform.localPosition = tip;
            _trail = tgo.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = look.Trail;
            _trail.time = 0.3f;
            _trail.minVertexDistance = 0.03f;
            _trail.widthCurve = AnimationCurve.Linear(0f, 0.13f, 1f, 0f);
            _trail.textureMode = LineTextureMode.Stretch;
            _trail.shadowCastingMode = ShadowCastingMode.Off;
            _trail.receiveShadows = false;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            _trail.colorGradient = g;
            _trail.emitting = false;      // from the first frame in flight, once the caller has aimed the projectile

            _sparks = ArcherStaff.Motes("Sparks", transform, look.Spark);
            _sparks.transform.localPosition = tip;
            var main = _sparks.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.065f);
            var em = _sparks.emission;
            em.rateOverTime = 0f;
            em.rateOverDistance = 14f;
            var vel = _sparks.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.1f, 0.4f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            var size = _sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        }

        private void LateUpdate() {
            if (_look == null || _hit)
                return;
            if (!_started) {
                // placed and aimed by now: start the trail and the sparks from here, not from where it was created
                _started = true;
                _trail.Clear();
                _trail.emitting = true;
                _sparks.Play();
            }
            _age += Time.deltaTime;
            if (_cam == null) _cam = Camera.main;
            Quaternion face = _cam != null ? _cam.transform.rotation : Quaternion.identity;
            float grow = Mathf.SmoothStep(0.4f, 1f, _age / 0.07f);       // swells out of the crystal
            if (_fadeFrom >= 0f) {
                // out of reach: it thins away to nothing
                float k = Mathf.Clamp01((_age - _fadeFrom) / 0.18f);
                grow *= (1f - k) * (1f - k);
            }
            float t = Time.time;
            _core.rotation = face;
            _core.localScale = Vector3.one * (CoreSize * grow * (1f + 0.14f * Mathf.Sin(t * 41f)));
            _halo.rotation = face;
            _halo.localScale = Vector3.one * (HaloSize * grow * (1f + 0.1f * Mathf.Sin(t * 23f + 1f)));
        }

        /// the orb reached the end of the staff's short range without hitting anything
        private void OnExpired(Vector3 point) {
            if (_hit || _fadeFrom >= 0f)
                return;
            _fadeFrom = _age;
            ArcherAudio.Play("orb_fizz", point);
            if (_look != null) {
                _trail.emitting = false;
                _sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            Destroy(gameObject, 0.45f);
        }

        private void OnStuck(Vector3 point, Vector3 normal) {
            if (_hit)
                return;
            _hit = true;
            ArcherAudio.Play("orb_hit", point);
            if (_look != null) {
                _core.gameObject.SetActive(false);
                _halo.gameObject.SetActive(false);
                _trail.emitting = false;
                _sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                Burst(point, normal);
            }
            Destroy(gameObject, 0.45f);   // the trail and the last sparks fade first
        }

        private void Burst(Vector3 point, Vector3 normal) {
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            var root = new GameObject("StaffBoltImpact");
            root.transform.SetPositionAndRotation(point + normal * 0.04f, Quaternion.LookRotation(normal));

            var flash = ArcherStaff.Motes("Flash", root.transform, _look.Flash);
            var fm = flash.main;
            fm.startLifetime = 0.24f;
            fm.startSize = 0.75f;
            var fem = flash.emission;
            fem.rateOverTime = 0f;
            fem.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            var fs = flash.sizeOverLifetime;
            fs.enabled = true;
            fs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.35f, 1f, 1f));

            var sparks = ArcherStaff.Motes("Sparks", root.transform, _look.Spark);
            var main = sparks.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.085f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 2.4f);
            main.gravityModifier = 0.35f;
            var shape = sparks.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;   // opens along the surface normal (local +Z)
            shape.radius = 0.05f;
            var em = sparks.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
            var size = sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));

            flash.Play();
            sparks.Play();
            Destroy(root, 1.2f);
        }

        private void OnDestroy() {
            if (_arrow != null) _arrow.Stuck -= OnStuck;
        }
    }
}
