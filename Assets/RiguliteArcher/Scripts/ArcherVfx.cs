using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Art.RiguliteArcher {
    /// Rune magic for the top grade (L3): the bow's gem glows and pulses, an aura (rune circle on the ground,
    /// rising motes and glyphs) surrounds the archer, and arrows become runic: glowing tip, light trail, glyphs
    /// shed along the flight and a burst where they hit. The gem flares while drawing and flashes on release.
    /// Everything is built at runtime from Resources/ArcherVfx textures and the two RiguliteArcher shaders.
    [DefaultExecutionOrder(200)]
    public class ArcherVfx : MonoBehaviour {
        private const string Res = "ArcherVfx/";

        [SerializeField, Range(1, 3)] private int _minGrade = 3;
        [SerializeField, ColorUsage(false, true)] private Color _runeColor = new(1f, 0.58f, 0.16f);

        [Header("Gem")]
        [SerializeField] private float _gemEmission = 2.6f;
        [SerializeField] private float _gemPulseSpeed = 2.4f;
        [Tooltip("Same emissive overlay on the crossbow's crystal bolt: 0.85 x 2.7 in red, level with the gem (0.9 x 2.6)")]
        [SerializeField] private float _boltCrystalEmission = 2.7f;
        [Tooltip("Warm light the gem throws on the hand / ground. Keep it low: the floor is lit URP and blows out fast")]
        [SerializeField] private float _gemLight = 0.35f;
        [SerializeField] private float _gemLightRange = 0.6f;

        [Header("Aura")]
        [SerializeField] private float _ringRadius = 0.62f;
        [SerializeField] private float _ringSpin = 14f;
        [SerializeField] private float _ringIntensity = 0.7f;
        [SerializeField] private float _motesPerSecond = 16f;

        [Header("Bloom (runtime global volume, only HDR glow passes the threshold)")]
        [SerializeField] private bool _addBloom = true;
        [SerializeField] private float _bloomThreshold = 1.15f;
        [SerializeField] private float _bloomIntensity = 0.8f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int PulseId = Shader.PropertyToID("_Pulse");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        private ArcherGrades _grades;
        private ArcherController _ctrl;
        private ArcherCrossbow _crossbow;
        private Shader _additive, _gemShader;
        private Texture2D _glowTex, _runesTex, _ringTex, _trailTex;
        private Mesh _quad;
        private bool _ready, _on;
        private float _flash, _ringScale;

        private Transform _world;
        private Renderer _gem;
        private Material[] _gemOriginal;
        private Renderer _crystal;
        private Material[] _crystalOriginal;
        private Material _crystalMat;
        private bool _crystalOn;
        private Material _gemMat, _gemGlowMat, _ringMat, _nockMat, _flashMat;
        private Transform _gemGlow, _ring, _nockGlow, _flashQuad;
        private Light _light;
        private ParticleSystem _motes, _auraRunes;
        private Camera _cam;
        /// false again after a script reload in Play mode: event subscriptions and part of the state are gone then
        [System.NonSerialized] private bool _live;

        public bool Active => _on;
        // shared by every runic arrow (no per-arrow material instances)
        public Material ArrowTipMat { get; private set; }
        public Material ArrowTrailMat { get; private set; }
        public Material ArrowGlyphMat { get; private set; }
        public Material ImpactGlyphMat { get; private set; }
        public Material ImpactFlashMat { get; private set; }

        private void Awake() {
            _grades = GetComponent<ArcherGrades>();
            _ctrl = GetComponent<ArcherController>();
        }

        private void Start() {
            _live = true;
            Init();
        }

        /// Builds everything from scratch. Also runs after a script reload in Play mode, where it first removes
        /// what the previous build left behind (otherwise the arrows silently lose their rune look).
        private void Init() {
            _ready = false;
            _on = false;
            if (_grades == null) _grades = GetComponent<ArcherGrades>();
            if (_ctrl == null) _ctrl = GetComponent<ArcherController>();
            if (_world != null) Destroy(_world.gameObject);
            else {
                GameObject stale = GameObject.Find(WorldName);
                if (stale != null) Destroy(stale);
            }
            _world = null;
            _additive = Shader.Find("RiguliteArcher/Additive Glow");
            _gemShader = Shader.Find("RiguliteArcher/Gem Glow Overlay");
            _glowTex = Resources.Load<Texture2D>(Res + "T_ArcherGlow");
            _runesTex = Resources.Load<Texture2D>(Res + "T_ArcherRunes");
            _ringTex = Resources.Load<Texture2D>(Res + "T_ArcherRuneRing");
            _trailTex = Resources.Load<Texture2D>(Res + "T_ArcherTrail");
            _quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (_additive == null || _glowTex == null || _quad == null) {
                Debug.LogWarning("[ArcherVfx] shader or textures missing, rune VFX disabled");
                enabled = false;
                return;
            }
            if (_ctrl != null) {
                _ctrl.ArrowFired -= OnArrowFired;
                _ctrl.ArrowFired += OnArrowFired;
            }
            Build();
            if (_addBloom) AddBloom();
            _ready = true;
        }

        private void OnDestroy() {
            if (_ctrl != null) _ctrl.ArrowFired -= OnArrowFired;
            if (_world != null) Destroy(_world.gameObject);
        }

        // ------------------------------------------------------------------ building blocks
        public Material AdditiveMat(Texture tex, float intensity) {
            var m = new Material(_additive) { name = "ArcherVfx " + (tex != null ? tex.name : "glow") };
            m.SetTexture(MainTexId, tex);
            m.SetColor(ColorId, _runeColor);
            m.SetFloat(IntensityId, intensity);
            return m;
        }

        private Transform Quad(string name, Transform parent, Material mat, float size) {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * size;
            go.AddComponent<MeshFilter>().sharedMesh = _quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            return go.transform;
        }

        /// glyphs / motes particle system with the shared look; caller tweaks emission & motion
        public ParticleSystem Particles(string name, Transform parent, Material mat, bool runes) {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = 120;
            main.playOnAwake = false;
            main.startColor = Color.white;
            var shape = ps.shape;
            shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            if (runes) {
                var tsa = ps.textureSheetAnimation;
                tsa.enabled = true;
                tsa.numTilesX = 4;
                tsa.numTilesY = 2;
                tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
                tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 7.99f);
                tsa.cycleCount = 1;
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private string WorldName => "ArcherVfx (" + name + ")";

        private void Build() {
            _world = new GameObject(WorldName).transform;

            // gem: emissive overlay material + halo + small light
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Bow_GemPlate") { _gem = t.GetComponent<Renderer>(); break; }
            if (_gem != null && _gemShader != null) {
                // without an overlay left over from an earlier build
                var plain = new System.Collections.Generic.List<Material>();
                foreach (Material m in _gem.sharedMaterials)
                    if (m == null || m.shader != _gemShader) plain.Add(m);
                _gemOriginal = plain.ToArray();
                _gem.sharedMaterials = _gemOriginal;
                _gemMat = new Material(_gemShader) { name = "ArcherVfx Gem" };
                Material src = _gemOriginal.Length > 0 ? _gemOriginal[0] : null;
                if (src != null) {
                    Texture atlas = src.HasProperty(BaseMapId) ? src.GetTexture(BaseMapId) : src.mainTexture;
                    _gemMat.SetTexture(BaseMapId, atlas);
                }
                _gemGlowMat = AdditiveMat(_glowTex, 1.2f);
                _gemGlow = Quad("GemHalo", _world, _gemGlowMat, 0.26f);
                var lg = new GameObject("GemLight");
                lg.transform.SetParent(_world, false);
                _light = lg.AddComponent<Light>();
                _light.type = LightType.Point;
                _light.range = _gemLightRange;
                _light.color = _runeColor;
                _light.shadows = LightShadows.None;
            }

            // aura: rune circle on the ground
            _ringMat = AdditiveMat(_ringTex != null ? _ringTex : _glowTex, _ringIntensity);
            _ring = Quad("RuneRing", _world, _ringMat, _ringRadius * 2f);

            // aura: motes rising from a ring around the feet
            _motes = Particles("AuraMotes", _world, AdditiveMat(_glowTex, 1.8f), false);
            {
                var main = _motes.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
                var em = _motes.emission;
                em.rateOverTime = _motesPerSecond;
                var shape = _motes.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = _ringRadius * 0.7f;
                shape.radiusThickness = 0.35f;
                shape.rotation = new Vector3(90f, 0f, 0f);
                var vel = _motes.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
                vel.y = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
                vel.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
                var noise = _motes.noise;
                noise.enabled = true;
                noise.strength = 0.25f;
                noise.frequency = 1.4f;
                var size = _motes.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            }

            // aura: an occasional glyph drifting up
            _auraRunes = Particles("AuraRunes", _world, AdditiveMat(_runesTex, 1.3f), true);
            {
                var main = _auraRunes.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.7f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.13f);
                var em = _auraRunes.emission;
                em.rateOverTime = 2.2f;
                var shape = _auraRunes.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = _ringRadius * 0.85f;
                shape.radiusThickness = 0.2f;
                shape.rotation = new Vector3(90f, 0f, 0f);
                var vel = _auraRunes.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);   // all three axes in the same mode, or Unity warns every frame
                vel.y = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
                vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            }

            // draw charge at the nocked arrow's tip, and the release flash
            _nockMat = AdditiveMat(_glowTex, 1.6f);
            _nockGlow = Quad("NockGlow", _world, _nockMat, 0.2f);
            _flashMat = AdditiveMat(_glowTex, 3f);
            _flashQuad = Quad("ReleaseFlash", _world, _flashMat, 0.5f);
            ArrowTipMat = AdditiveMat(_glowTex, 1.8f);
            ArrowTrailMat = AdditiveMat(_trailTex != null ? _trailTex : _glowTex, 1.6f);
            ArrowGlyphMat = AdditiveMat(_runesTex, 1.5f);
            ImpactGlyphMat = AdditiveMat(_runesTex, 1.8f);
            ImpactFlashMat = AdditiveMat(_glowTex, 3f);
            SetOn(false, true);
        }

        private void AddBloom() {
            var go = new GameObject("ArcherVfx Bloom");
            go.transform.SetParent(_world, false);
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.priority = 50f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(_bloomThreshold);
            bloom.intensity.Override(_bloomIntensity);
            bloom.scatter.Override(0.65f);
            v.sharedProfile = profile;
        }

        // ------------------------------------------------------------------ per frame
        private void SetOn(bool on, bool force = false) {
            if (on == _on && !force) return;
            _on = on;
            if (_gem != null && _gemMat != null) {
                if (on) {
                    var mats = new Material[_gemOriginal.Length + 1];
                    _gemOriginal.CopyTo(mats, 0);
                    mats[^1] = _gemMat;
                    _gem.sharedMaterials = mats;
                } else {
                    _gem.sharedMaterials = _gemOriginal;
                }
            }
            if (_gemGlow != null) _gemGlow.gameObject.SetActive(on);
            if (_light != null) _light.enabled = on;
            _ring.gameObject.SetActive(on);
            _nockGlow.gameObject.SetActive(false);
            _flashQuad.gameObject.SetActive(false);
            if (on) { _motes.Play(); _auraRunes.Play(); _ringScale = 0.4f; }
            else { _motes.Stop(true, ParticleSystemStopBehavior.StopEmitting); _auraRunes.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
        }

        /// The crossbow's crystal bolt glows like the bow's gem: the same emissive overlay as an extra material slot.
        /// The fired bolt is cloned from this renderer, so it leaves glowing as well.
        private void CrystalGlow(bool on) {
            if (_gemShader == null) return;
            if (_crystal == null) {
                if (_crossbow == null) _crossbow = GetComponent<ArcherCrossbow>();
                Renderer r = _crossbow != null ? _crossbow.CrystalRenderer : null;
                if (r == null) return;
                _crystal = r;
                var plain = new System.Collections.Generic.List<Material>();
                foreach (Material m in r.sharedMaterials)
                    if (m == null || m.shader != _gemShader) plain.Add(m);
                _crystalOriginal = plain.ToArray();
                _crystalMat = new Material(_gemShader) { name = "ArcherVfx Crystal" };
                Material src = _crystalOriginal.Length > 0 ? _crystalOriginal[0] : null;
                if (src != null)
                    _crystalMat.SetTexture(BaseMapId, src.HasProperty(BaseMapId) ? src.GetTexture(BaseMapId) : src.mainTexture);
                _crystalOn = !on;
            }
            if (on == _crystalOn) return;
            _crystalOn = on;
            if (on) {
                var mats = new Material[_crystalOriginal.Length + 1];
                _crystalOriginal.CopyTo(mats, 0);
                mats[^1] = _crystalMat;
                _crystal.sharedMaterials = mats;
            } else {
                _crystal.sharedMaterials = _crystalOriginal;
            }
        }

        private void LateUpdate() {
            if (!_live) {
                _live = true;
                Init();
            }
            if (!_ready) return;
            bool dead = _ctrl != null && _ctrl.IsDead;
            int grade = _grades != null ? _grades.Grade : 3;
            SetOn(grade >= _minGrade && !dead);
            CrystalGlow(_on);
            if (!_on) return;
            if (_cam == null) _cam = Camera.main;
            float dt = Time.deltaTime, t = Time.time;
            Quaternion face = _cam != null ? _cam.transform.rotation : Quaternion.identity;

            bool drawing = _ctrl != null && _ctrl.IsDrawing;
            float draw = drawing ? _ctrl.DrawProgress : 0f;
            _flash = Mathf.MoveTowards(_flash, 0f, dt * 5f);

            // gem: slow breathing pulse, flares while drawing, flashes on release
            float pulse = 0.75f + 0.25f * Mathf.Sin(t * _gemPulseSpeed) + 0.9f * draw + 1.5f * _flash;
            bool gemVisible = _gem != null && _gem.gameObject.activeInHierarchy;
            // with the crossbow in hand the glow sits on the crystal of the loaded bolt (and leaves with it)
            Renderer glowAt = gemVisible ? _gem : null;
            if (glowAt == null) {
                if (_crossbow == null) _crossbow = GetComponent<ArcherCrossbow>();
                if (_crossbow != null) glowAt = _crossbow.Crystal;
            }
            if (_gemMat != null) {
                _gemMat.SetColor(EmissionId, _runeColor * _gemEmission);
                _gemMat.SetFloat(PulseId, pulse);
            }
            if (_crystalMat != null) {
                _crystalMat.SetColor(EmissionId, _runeColor * _boltCrystalEmission);
                _crystalMat.SetFloat(PulseId, pulse);
            }
            if (_gemGlow != null) {
                _gemGlow.gameObject.SetActive(glowAt != null);
                if (_light != null) _light.enabled = glowAt != null;
                if (glowAt != null) {
                    Vector3 c = glowAt.bounds.center;
                    _gemGlow.SetPositionAndRotation(c, face);
                    _gemGlow.localScale = Vector3.one * (0.2f + 0.05f * pulse);
                    _gemGlowMat.SetFloat(IntensityId, 0.7f * pulse);
                    _light.transform.position = c;
                    // the light only breathes a little; the flare on draw / release stays in the gem and halo
                    _light.intensity = _gemLight * (0.85f + 0.15f * Mathf.Sin(t * _gemPulseSpeed) + 0.3f * _flash);
                    _light.range = _gemLightRange;
                }
            }

            // ground circle: stays on the ground under the archer (fades while high in the air), spins slowly
            Vector3 pos = transform.position;
            float ground = pos.y;
            if (Physics.Raycast(pos + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore)
                && !hit.collider.transform.IsChildOf(transform))
                ground = hit.point.y;
            float height = pos.y - ground;
            float airFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 1.2f, height));
            _ringScale = Mathf.MoveTowards(_ringScale, 1f + 0.12f * _flash, dt * 2.2f);
            _ring.SetPositionAndRotation(new Vector3(pos.x, ground + 0.02f, pos.z),
                Quaternion.Euler(90f, t * _ringSpin, 0f));
            _ring.localScale = Vector3.one * (_ringRadius * 2f * _ringScale);
            _ringMat.SetFloat(IntensityId, _ringIntensity * airFade * (0.85f + 0.15f * Mathf.Sin(t * 1.7f) + 0.8f * _flash + 0.4f * draw));
            _motes.transform.position = new Vector3(pos.x, ground + 0.05f, pos.z);
            _auraRunes.transform.position = new Vector3(pos.x, ground + 0.1f, pos.z);

            // draw charge on the arrow tip
            Transform nock = _ctrl != null ? _ctrl.NockedArrow : null;
            bool showNock = drawing && nock != null && nock.gameObject.activeInHierarchy;
            _nockGlow.gameObject.SetActive(showNock);
            if (showNock) {
                _nockGlow.SetPositionAndRotation(nock.position + nock.forward * 0.26f, face);
                _nockGlow.localScale = Vector3.one * Mathf.Lerp(0.06f, 0.24f, draw);
                _nockMat.SetFloat(IntensityId, Mathf.Lerp(0.4f, 1.8f, draw));
            }
            _flashQuad.gameObject.SetActive(_flash > 0.01f);
            if (_flash > 0.01f) {
                _flashQuad.rotation = face;
                _flashQuad.localScale = Vector3.one * Mathf.Lerp(0.7f, 0.25f, _flash);
                _flashMat.SetFloat(IntensityId, 3f * _flash);
            }
        }

        // ------------------------------------------------------------------ runic arrow
        private void OnArrowFired(ArcherArrow arrow, Vector3 releasePoint) {
            if (!_on || arrow == null) return;
            _flash = 1f;
            _flashQuad.position = releasePoint;
            if (arrow.GetComponent<ArcherStaffBolt>() != null) return;   // the staff's projectile has its own look
            var fx = arrow.gameObject.AddComponent<ArcherRuneArrow>();
            fx.Setup(this);
        }
    }

    /// Runic look for one fired arrow: glowing tip, light trail, glyphs shed along the flight, burst on impact.
    public class ArcherRuneArrow : MonoBehaviour {
        private ArcherVfx _vfx;
        private Transform _tip;
        private MeshRenderer _tipRenderer;
        private MaterialPropertyBlock _mpb;
        private ParticleSystem _glyphs;
        private TrailRenderer _trail;
        private float _stuckAge = -1f;
        private Camera _cam;
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        public void Setup(ArcherVfx vfx) {
            _vfx = vfx;
            var arrow = GetComponent<ArcherArrow>();
            if (arrow != null) arrow.Stuck += OnStuck;

            // tip glow
            var go = new GameObject("RuneTip");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.26f);
            go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = vfx.ArrowTipMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            _tipRenderer = mr;
            go.transform.localScale = Vector3.one * 0.2f;
            _tip = go.transform;

            // light trail: reuse the prefab's trail if it has one
            _trail = GetComponentInChildren<TrailRenderer>();
            if (_trail == null) _trail = gameObject.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = vfx.ArrowTrailMat;
            _trail.time = 0.22f;
            _trail.minVertexDistance = 0.03f;
            _trail.widthCurve = AnimationCurve.Linear(0f, 0.07f, 1f, 0f);
            _trail.textureMode = LineTextureMode.Stretch;
            _trail.shadowCastingMode = ShadowCastingMode.Off;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            _trail.colorGradient = g;
            _trail.emitting = true;

            // glyphs shed along the path
            _glyphs = vfx.Particles("RuneGlyphs", transform, vfx.ArrowGlyphMat, true);
            var main = _glyphs.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.12f);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            var em = _glyphs.emission;
            em.rateOverTime = 0f;
            em.rateOverDistance = 9f;
            var vel = _glyphs.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            vel.y = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            _glyphs.Play();
        }

        private void LateUpdate() {
            if (_cam == null) _cam = Camera.main;
            if (_tip != null && _cam != null) _tip.rotation = _cam.transform.rotation;
            if (_stuckAge >= 0f) {
                _stuckAge += Time.deltaTime;
                float k = Mathf.Clamp01(1f - _stuckAge / 1.2f);
                if (_tipRenderer != null) {
                    _mpb ??= new MaterialPropertyBlock();
                    _mpb.SetFloat(IntensityId, 1.8f * k);
                    _tipRenderer.SetPropertyBlock(_mpb);
                }
                if (k <= 0f && _tip != null) _tip.gameObject.SetActive(false);
            }
        }

        private void OnStuck(Vector3 point, Vector3 normal) {
            _stuckAge = 0f;
            if (_glyphs != null) _glyphs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (_vfx == null || !_vfx.isActiveAndEnabled) return;

            // burst: glyphs thrown off the surface + one flash
            var root = new GameObject("RuneImpact");
            root.transform.position = point + normal * 0.03f;
            var burst = _vfx.Particles("Glyphs", root.transform, _vfx.ImpactGlyphMat, true);
            var main = burst.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.75f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.gravityModifier = 0.15f;
            var shape = burst.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.05f;
            burst.transform.rotation = Quaternion.LookRotation(normal);
            shape.rotation = new Vector3(90f, 0f, 0f);
            var em = burst.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 9) });

            var flash = _vfx.Particles("Flash", root.transform, _vfx.ImpactFlashMat, false);
            var fm = flash.main;
            fm.startLifetime = 0.22f;
            fm.startSize = 0.55f;
            var fem = flash.emission;
            fem.rateOverTime = 0f;
            fem.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            var fs = flash.sizeOverLifetime;
            fs.enabled = true;
            fs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1f));
            burst.Play();
            flash.Play();
            Destroy(root, 1.5f);
        }

        private void OnDestroy() {
            var arrow = GetComponent<ArcherArrow>();
            if (arrow != null) arrow.Stuck -= OnStuck;
        }
    }
}
