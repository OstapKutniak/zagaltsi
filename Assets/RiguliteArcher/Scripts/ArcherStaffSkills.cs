using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;

namespace Art.RiguliteArcher {
    /// Two skills of the staff, on top of its normal shot:
    ///  - Z, shockwave: a crescent of force that runs along the ground and hits everything in its lane;
    ///  - X, rune blast: a circle is drawn on the ground while the archer draws a sign in the air with the staff,
    ///    then it goes off.
    /// Press the key: the ground lights up where the skill will go (it follows the mouse). Left click (or F) casts it,
    /// the same key again / right click / Esc puts it away. White magic for the L1 / L2 crystal, fire for the L3 one.
    /// Everything is built in code (meshes, textures, materials): nothing to set up. Added by ArcherController.
    [DefaultExecutionOrder(-40)]   // before the controller: the click that casts a skill must not also shoot
    public class ArcherStaffSkills : MonoBehaviour {
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        [Header("Keys")]
        [SerializeField] private KeyCode _waveKey = KeyCode.Z;
        [SerializeField] private KeyCode _blastKey = KeyCode.X;

        [Header("Shockwave (Z)")]
        [SerializeField] private float _waveRange = 6.5f;
        [SerializeField] private float _waveSpeed = 15f;
        [Tooltip("Width of the lane at the archer and at the far end, metres")]
        [SerializeField] private Vector2 _waveWidth = new(1.3f, 2.6f);
        [Tooltip("Damage at outfit grades 0, 1, 2, 3 (the staff is in hand from grade 1)")]
        [SerializeField] private int[] _waveDamageByGrade = { 1, 1, 2, 3 };
        [SerializeField] private float _waveCooldown = 2.5f;

        [Header("Rune blast (X)")]
        [SerializeField] private float _blastRange = 7f;
        [SerializeField] private float _blastRadius = 2.1f;
        [Tooltip("From the staff hitting the ground to the explosion, seconds")]
        [SerializeField] private float _blastFuse = 0.35f;
        [Tooltip("Damage at outfit grades 0, 1, 2, 3")]
        [SerializeField] private int[] _blastDamageByGrade = { 2, 2, 3, 4 };
        [SerializeField] private float _blastCooldown = 5f;

        [Header("What the skills leave on an enemy (ArcherEnemyStatus): ice from the first staff (grade 1), fire at grade 3")]
        [Tooltip("Seconds an enemy stays slowed after a skill hit (every grade)")]
        [SerializeField] private float _chillTime = 2.5f;
        [Tooltip("How much slower it moves: 0.4 = 40% slower")]
        [SerializeField, Range(0f, 0.9f)] private float _chillSlow = 0.4f;
        [Tooltip("Grade 3: seconds the enemy burns, and the damage of every tick of the fire")]
        [SerializeField] private float _burnTime = 3f;
        [SerializeField] private int _burnDamage = 1;
        [SerializeField] private float _burnInterval = 1f;

        [Header("Look")]
        [SerializeField, ColorUsage(false, true)] private Color _coldColor = new(0.85f, 0.93f, 1f);
        [Tooltip("Grade 2: the same magic gone icy")]
        [SerializeField, ColorUsage(false, true)] private Color _iceColor = new(0.5f, 0.82f, 1f);
        [SerializeField, ColorUsage(false, true)] private Color _fireColor = new(1f, 0.42f, 0.08f);
        [SerializeField, ColorUsage(false, true)] private Color _fireHot = new(1f, 0.82f, 0.35f);
        [SerializeField] private float _previewIntensity = 1.5f;
        [Tooltip("The faint ring on the ground that shows how far the staff's plain shot reaches")]
        [SerializeField] private float _reachIntensity = 0.38f;
        [SerializeField] private float _hudScale = 1f;

        /// what a skill's magic is made of for one crystal colour
        public class Palette {
            public bool Fire;
            /// what a hit leaves on the enemy: 0 nothing, 1 ice (slow), 2 fire (slow + burn)
            public int Effect;
            public float ChillTime, ChillSlow, BurnTime, BurnInterval;
            public int BurnDamage;
            public Color Main, Hot;
            public Shader Additive;
            public Texture2D Glow, Trail, Ring, Crescent, Sigil, Chevrons, RuneRing, Streak;

            public Material Make(Texture tex, Color color, float intensity) {
                var m = new Material(Additive) { name = "ArcherSkill " + (tex != null ? tex.name : "glow") };
                m.SetTexture(MainTexId, tex);
                m.SetColor(ColorId, color);
                m.SetFloat(IntensityId, intensity);
                return m;
            }
        }

        [System.NonSerialized] private bool _ready;
        [System.NonSerialized] private ArcherController _ctrl;
        [System.NonSerialized] private ArcherStaff _staff;
        [System.NonSerialized] private ArcherGrades _grades;
        [System.NonSerialized] private Camera _cam;
        [System.NonSerialized] private Shader _additive;
        [System.NonSerialized] private Texture2D _glowTex, _trailTex, _runeRingTex;
        [System.NonSerialized] private Transform _fx, _waveAim, _blastAim, _blastSigil, _rangeRing;
        [System.NonSerialized] private Material _waveAimMat, _waveEndMat, _blastAimMat, _blastSigilMat, _rangeMat, _drawMat;
        [System.NonSerialized] private TrailRenderer _draw;
        [System.NonSerialized] private int _aim, _usedFrame = -1;          // 0 none, 1 wave, 2 blast
        [System.NonSerialized] private float _aimK, _waveReadyAt, _blastReadyAt;
        [System.NonSerialized] private Transform _reach;
        [System.NonSerialized] private Material _reachMat;
        [System.NonSerialized] private float _reachK, _reachFlash, _floorY = float.MinValue;
        [System.NonSerialized] private CharacterController _body;
        [System.NonSerialized] private Vector3 _aimPoint;
        [System.NonSerialized] private ArcherRuneBlast _pending;
        [System.NonSerialized] private GUIStyle _label;
        // round pictograms of the two skills: [skill - 1, cold / fire] (Resources/ArcherSkills)
        [System.NonSerialized] private Texture2D[,] _icons;

        private static Texture2D s_ring, s_crescent, s_sigil, s_chevrons, s_disc, s_streak, s_reach;

        /// a skill is being aimed: the next shot input casts it
        public bool Aiming => _aim != 0;
        /// a shoot input this frame belongs to a skill (aiming, or this very click cast one)
        public bool BlocksShoot => _aim != 0 || _usedFrame == Time.frameCount;

        private int Grade => _grades != null ? _grades.Grade : 3;
        private bool FireGrade => Grade >= 3;
        private Color Main => FireGrade ? _fireColor : Grade == 2 ? _iceColor : _coldColor;

        private int ByGrade(int[] table, int fallback) =>
            table != null && table.Length > 0 ? table[Mathf.Clamp(Grade, 0, table.Length - 1)] : fallback;
        private string FxName => "ArcherStaffSkills FX (" + name + ")";

        // ------------------------------------------------------------------ setup
        private void Setup() {
            if (_ready)
                return;
            _ready = true;
            _ctrl = GetComponent<ArcherController>();
            _staff = GetComponent<ArcherStaff>();
            _grades = GetComponent<ArcherGrades>();
            _additive = Shader.Find("RiguliteArcher/Additive Glow");
            _glowTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            _trailTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherTrail");
            _runeRingTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherRuneRing");
            if (_additive == null || _glowTex == null)
                return;
            _icons = new Texture2D[2, 2];
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                    _icons[i, j] = Resources.Load<Texture2D>("ArcherSkills/T_Skill_" + (i == 0 ? "Wave" : "Blast") + (j == 0 ? "_Cold" : "_Fire"));
            BuildTextures();
            GameObject stale = GameObject.Find(FxName);
            if (stale != null) Destroy(stale);
            _fx = new GameObject(FxName).transform;

            Palette p = PaletteNow();
            // the lane of the wave: widens away from the archer, soft light flowing along it, a crescent where it ends
            _waveAimMat = p.Make(s_chevrons, _coldColor, 0f);
            var lane = new GameObject("WaveAim");
            lane.transform.SetParent(_fx, false);
            lane.AddComponent<MeshFilter>().sharedMesh = LaneMesh(_waveRange, _waveWidth.x, _waveWidth.y);
            Plain(lane.AddComponent<MeshRenderer>(), _waveAimMat);
            _waveAim = lane.transform;
            _waveEndMat = p.Make(s_crescent, _coldColor, 0f);
            Transform end = Flat("WaveAimEnd", _waveAim, _waveEndMat, 1f);
            float endDepth = _waveWidth.y * 0.62f;
            end.localPosition = new Vector3(0f, 0.01f, _waveRange - endDepth * 0.44f);
            end.localScale = new Vector3(_waveWidth.y * 1.2f, endDepth, 1f);
            // E: the circle where it will go off, the sign inside it, and how far it can be thrown
            _blastAimMat = p.Make(s_ring, _coldColor, 0f);
            _blastAim = Flat("BlastAim", _fx, _blastAimMat, _blastRadius * 2f);
            _blastSigilMat = p.Make(s_sigil, _coldColor, 0f);
            _blastSigil = Flat("BlastAimSigil", _fx, _blastSigilMat, _blastRadius * 1.7f);
            _rangeMat = p.Make(s_ring, _coldColor, 0f);
            _rangeRing = Flat("BlastRange", _fx, _rangeMat, _blastRange * 2f / 0.93f);
            _waveAim.gameObject.SetActive(false);
            _blastAim.gameObject.SetActive(false);
            _blastSigil.gameObject.SetActive(false);
            _rangeRing.gameObject.SetActive(false);
            // how far the plain shot reaches: there, faintly, whenever the staff is in hand
            _reachMat = p.Make(s_reach, _coldColor, 0f);
            _reach = Flat("StaffReach", _fx, _reachMat, 1f);
            _reach.gameObject.SetActive(false);

            // the light the crystal leaves in the air while it draws the sign
            _drawMat = p.Make(_trailTex != null ? _trailTex : _glowTex, _coldColor, 2.2f);
            var tgo = new GameObject("RuneDrawTrail");
            tgo.transform.SetParent(_fx, false);
            _draw = tgo.AddComponent<TrailRenderer>();
            _draw.sharedMaterial = _drawMat;
            _draw.time = 0.85f;
            _draw.minVertexDistance = 0.02f;
            _draw.widthCurve = AnimationCurve.Linear(0f, 0.075f, 1f, 0.02f);
            _draw.textureMode = LineTextureMode.Stretch;
            _draw.numCapVertices = 3;
            _draw.shadowCastingMode = ShadowCastingMode.Off;
            _draw.receiveShadows = false;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
            _draw.colorGradient = g;
            _draw.emitting = false;
        }

        private Palette PaletteNow() {
            bool fire = FireGrade;
            return new Palette {
                Fire = fire, Main = Main, Hot = fire ? _fireHot : Color.white,
                Effect = fire ? 2 : 1,
                ChillTime = _chillTime, ChillSlow = _chillSlow,
                BurnTime = _burnTime, BurnDamage = _burnDamage, BurnInterval = _burnInterval,
                Additive = _additive, Glow = _glowTex, Trail = _trailTex != null ? _trailTex : _glowTex,
                Ring = s_ring, Crescent = s_crescent, Sigil = s_sigil, Chevrons = s_chevrons, Streak = s_streak,
                RuneRing = _runeRingTex != null ? _runeRingTex : s_ring,
            };
        }

        private static void Plain(Renderer r, Material mat) {
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
        }

        /// a quad lying on the ground (its texture seen from above), size in metres
        public static Transform Flat(string name, Transform parent, Material mat, float size) {
            Transform t = ArcherStaff.Quad(name, parent, mat, size);
            t.localRotation = Quaternion.Euler(90f, 0f, 0f);
            return t;
        }

        /// a strip on the ground from the origin along +Z: v runs along it (the texture repeats), fading in and out
        private static Mesh LaneMesh(float length, float w0, float w1) {
            const int rows = 12;
            var v = new Vector3[(rows + 1) * 2];
            var uv = new Vector2[v.Length];
            var col = new Color[v.Length];
            var tri = new int[rows * 6];
            for (int i = 0; i <= rows; i++) {
                float k = i / (float)rows;
                float z = 0.45f + (length - 0.45f) * k, w = Mathf.Lerp(w0, w1, k) * 0.5f;
                float a = Mathf.SmoothStep(0f, 1f, k / 0.12f) * Mathf.SmoothStep(0f, 1f, (1f - k) / 0.3f);
                v[i * 2] = new Vector3(-w, 0f, z);
                v[i * 2 + 1] = new Vector3(w, 0f, z);
                uv[i * 2] = new Vector2(0f, z / 1.3f);
                uv[i * 2 + 1] = new Vector2(1f, z / 1.3f);
                col[i * 2] = col[i * 2 + 1] = new Color(1f, 1f, 1f, a);
                if (i < rows) {
                    int o = i * 6, b = i * 2;
                    tri[o] = b; tri[o + 1] = b + 2; tri[o + 2] = b + 1;
                    tri[o + 3] = b + 1; tri[o + 4] = b + 2; tri[o + 5] = b + 3;
                }
            }
            var m = new Mesh { name = "ArcherSkillLane", hideFlags = HideFlags.HideAndDontSave };
            m.vertices = v;
            m.uv = uv;
            m.colors = col;
            m.triangles = tri;
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ textures (white shapes in the alpha)
        private static void BuildTextures() {
            if (s_ring != null)
                return;
            s_disc = Shape("ArcherSkillDisc", 96, false, (x, y) => 1f - Edge(0.86f, 0.96f, Mathf.Sqrt(x * x + y * y)));
            // what the wave leaves behind it: bright at +y (the front), gone at -y, soft at the sides
            s_streak = Shape("ArcherSkillStreak", 64, false, (x, y) => {
                float along = Mathf.Clamp01(y * 0.5f + 0.5f), side = Mathf.Clamp01(1f - x * x);
                return along * along * side * side * (1f - Edge(0.85f, 1f, y));
            });
            // the reach of the plain shot: a thin line, light leaning inward from it, short marks across it all around
            s_reach = Shape("ArcherStaffReach", 512, false, (x, y) => {
                float r = Mathf.Sqrt(x * x + y * y);
                float line = Line(r - 0.955f, 0.011f);
                float inner = r < 0.955f ? 0.2f * Mathf.Exp(-(0.955f - r) * 13f) : 0f;
                float turn = Mathf.Atan2(y, x) / (2f * Mathf.PI) * 24f;
                float off = Mathf.Abs(turn - Mathf.Round(turn));
                float mark = (1f - Edge(0.02f, 0.045f, off)) * Edge(0.9f, 0.915f, r) * (1f - Edge(0.948f, 0.958f, r));
                return Mathf.Max(line, 0.75f * mark) + inner;
            });
            s_ring = Shape("ArcherSkillRing", 256, false, (x, y) => {
                float r = Mathf.Sqrt(x * x + y * y);
                return Line(r - 0.93f, 0.022f) + 0.3f * Mathf.Exp(-Mathf.Abs(r - 0.93f) * 18f) * (r < 0.99f ? 1f : 0f);
            });
            // the wave: an arc bulging toward +y, bright on its leading edge, fading back and toward its ends
            s_crescent = Shape("ArcherSkillCrescent", 256, false, (x, y) => {
                float r = Mathf.Sqrt(x * x + (y + 1.15f) * (y + 1.15f));          // arc centre below the quad
                float lead = 1f - Edge(1.98f, 2.04f, r);
                float body = Edge(1.45f, 2.02f, r);
                float side = Mathf.Clamp01(1f - x * x / 0.85f);
                return lead * body * Mathf.Sqrt(body) * side * side;
            });
            s_chevrons = Shape("ArcherSkillChevrons", 128, true, (x, y) => {
                float ax = Mathf.Abs(x);
                float edge = 0.6f * Line(ax - 0.9f, 0.035f) + 0.25f * Mathf.Exp(-Mathf.Abs(ax - 0.9f) * 14f) * (ax < 0.9f ? 1f : 0f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(y * Mathf.PI);            // one soft band per repeat
                float fill = (0.05f + 0.07f * pulse * pulse) * (1f - Edge(0.75f, 0.9f, ax));
                return edge + fill;
            });
            // the sign: two rings, a triangle with a knot on every corner, a small ring in its middle with a ray to each corner
            var big = new Vector2[3];
            for (int i = 0; i < 3; i++) {
                float a = (90f + i * 120f) * Mathf.Deg2Rad;
                big[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.78f;
            }
            s_sigil = Shape("ArcherSkillSigil", 256, false, (x, y) => {
                var p = new Vector2(x, y);
                float r = p.magnitude;
                float d = Mathf.Min(Mathf.Abs(r - 0.93f) - 0.012f, Mathf.Abs(r - 0.82f) - 0.004f);
                d = Mathf.Min(d, Mathf.Abs(r - 0.27f) - 0.007f);
                for (int i = 0; i < 3; i++) {
                    d = Mathf.Min(d, Segment(p, big[i], big[(i + 1) % 3]) - 0.014f);
                    d = Mathf.Min(d, Segment(p, big[i] * 0.35f, big[i] * 0.88f) - 0.005f);
                    d = Mathf.Min(d, Mathf.Abs((p - big[i]).magnitude - 0.075f) - 0.009f);
                }
                d = Mathf.Min(d, r - 0.035f);
                float a = 1f - Edge(0f, 0.012f, d);
                return Mathf.Clamp01(a + 0.3f * Mathf.Exp(-Mathf.Max(d, 0f) * 22f)) * (r < 0.99f ? 1f : 0f);
            });
        }

        /// 0 below e0, 1 above e1, smooth between (the shader smoothstep; Mathf.SmoothStep is a different thing)
        private static float Edge(float e0, float e1, float x) {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static float Line(float d, float half) => 1f - Edge(half * 0.5f, half, Mathf.Abs(d));

        private static float Segment(Vector2 p, Vector2 a, Vector2 b) {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        /// white texture, alpha = shape(x, y) with x and y in -1..1
        private static Texture2D Shape(string name, int n, bool repeatV, System.Func<float, float, float> shape) {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name, hideFlags = HideFlags.HideAndDontSave };
            t.wrapModeU = TextureWrapMode.Clamp;
            t.wrapModeV = repeatV ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            var px = new Color32[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++) {
                    float x = (i + 0.5f) / n * 2f - 1f, y = (j + 0.5f) / n * 2f - 1f;
                    px[j * n + i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(shape(x, y))));
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        // ------------------------------------------------------------------ aiming and casting
        private bool MouseOnGround(out Vector3 point) {
            point = transform.position + transform.forward * 3f;
            if (_cam == null) _cam = Camera.main;
            if (_cam == null)
                return false;
            Ray ray = _cam.ScreenPointToRay(Input.mousePosition);
            var ground = new Plane(Vector3.up, transform.position);
            if (!ground.Raycast(ray, out float d))
                return false;
            point = ray.GetPoint(d);
            return true;
        }

        private float GroundAt(Vector3 p) {
            float y = transform.position.y;
            if (Physics.Raycast(new Vector3(p.x, y + 2f, p.z), Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<PackEnemy>() == null && hit.collider.transform.root != transform.root)
                return hit.point.y;
            return y;
        }

        private void Update() {
            Setup();
            if (_ctrl == null || _fx == null)
                return;
            float dt = Time.unscaledDeltaTime;
            bool can = _ctrl.StaffEquipped && !_ctrl.IsDead && !_ctrl.IsEmoting && !_ctrl.InputOverride.HasValue && !ArcherControlsScroll.IsOpen;
            if (!can) {
                _aim = 0;
            } else {
                int before = _aim;
                if (Input.GetKeyDown(_waveKey)) _aim = _aim == 1 ? 0 : 1;
                if (Input.GetKeyDown(_blastKey)) _aim = _aim == 2 ? 0 : 2;
                if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape)) _aim = 0;
                if (_aim != 0 && _aim != before) ArcherAudio.Play("skill_aim");
            }

            if (_aim != 0) {
                MouseOnGround(out Vector3 p);
                Vector3 to = p - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude < 0.04f) to = transform.forward * 0.2f;
                if (_aim == 1) {
                    _aimPoint = transform.position + to.normalized * _waveRange;
                } else {
                    to = Vector3.ClampMagnitude(to, _blastRange);
                    _aimPoint = transform.position + to;
                    _aimPoint.y = GroundAt(_aimPoint);
                }
                bool ready = Time.time >= (_aim == 1 ? _waveReadyAt : _blastReadyAt);
                bool click = Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.F);
                if (click) {
                    _usedFrame = Time.frameCount;
                    if (ready && _ctrl.CastSkill(_aim, _aimPoint)) {
                        if (_aim == 1) _waveReadyAt = Time.time + _waveCooldown;
                        else _blastReadyAt = Time.time + _blastCooldown;
                        Begin(_aim, _aimPoint);
                        _aim = 0;
                    } else if (!ready) {
                        ArcherAudio.Play("deny");   // still cooling down
                    }
                }
            }
            _aimK = Mathf.MoveTowards(_aimK, _aim != 0 ? 1f : 0f, dt / 0.12f);
        }

        /// The archer broke the cast off himself (a roll or a dash before the release): the skill is ready again.
        public void Refund(int skill) {
            float soon = Time.time + 0.4f;
            if (skill == 1) _waveReadyAt = Mathf.Min(_waveReadyAt, soon);
            else _blastReadyAt = Mathf.Min(_blastReadyAt, soon);
        }

        /// the cast has started (the controller plays its animation): the blast's circle starts drawing itself
        private void Begin(int skill, Vector3 point) {
            if (skill != 2)
                return;
            var go = new GameObject("ArcherRuneBlast");
            go.transform.position = point + Vector3.up * 0.04f;
            _pending = go.AddComponent<ArcherRuneBlast>();
            _pending.Setup(PaletteNow(), _blastRadius, _blastFuse, ByGrade(_blastDamageByGrade, 3), transform);
            _pending.DrawSound = ArcherAudio.Play("rune_draw", point);
        }

        /// Called by the controller at the release frame of the skill's animation.
        public void Release(int skill, Vector3 point) {
            Setup();
            if (_fx == null)
                return;
            if (skill == 1) {
                Vector3 dir = point - transform.position;
                dir.y = 0f;
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : transform.forward;
                var go = new GameObject("ArcherShockwave");
                Vector3 from = transform.position + dir * 0.45f;
                from.y = transform.position.y + 0.05f;
                go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(dir, Vector3.up));
                go.AddComponent<ArcherShockwave>().Setup(PaletteNow(), _waveRange - 0.45f, _waveSpeed, _waveWidth, ByGrade(_waveDamageByGrade, 2));
                ArcherAudio.Play("shockwave", from);
            } else if (_pending != null) {
                _pending.Arm();
                _pending = null;
            }
        }

        private void LateUpdate() {
            if (_fx == null || _ctrl == null)
                return;
            // a blast whose cast was broken off before the staff hit the ground just goes out
            if (_pending != null && _ctrl.ActiveSkill != 2) {
                _pending.Fizzle();
                _pending = null;
            }
            Color c = Main;
            float t = Time.unscaledTime;
            float pulse = 0.85f + 0.15f * Mathf.Sin(t * 6f);
            Vector3 pos = transform.position;
            float y = pos.y + 0.05f;

            // the reach of the plain shot: a faint ring around the archer, brighter for a moment when the shot is cast,
            // dimmer while a skill is being aimed (that one has its own marks)
            bool reachOn = _ctrl.StaffEquipped && !_ctrl.IsDead && !_ctrl.IsEmoting && !_ctrl.InputOverride.HasValue;
            _reachK = Mathf.MoveTowards(_reachK, reachOn ? 1f : 0f, Time.unscaledDeltaTime / 0.3f);
            if (_reach.gameObject.activeSelf != (_reachK > 0f)) _reach.gameObject.SetActive(_reachK > 0f);
            if (_reachK > 0f) {
                if (_body == null) _body = GetComponent<CharacterController>();
                if (_body == null || _body.isGrounded || _floorY == float.MinValue) _floorY = pos.y;   // it stays on the floor in a jump
                if (_ctrl.IsCasting && _ctrl.ActiveSkill == 0) _reachFlash = 1f;
                else _reachFlash = Mathf.MoveTowards(_reachFlash, 0f, Time.deltaTime * 2.2f);
                _reach.SetPositionAndRotation(new Vector3(pos.x, _floorY + 0.04f, pos.z), Quaternion.Euler(90f, Time.time * 5f, 0f));
                _reach.localScale = Vector3.one * (_ctrl.StaffRange * 2f / 0.955f * (0.92f + 0.08f * Mathf.SmoothStep(0f, 1f, _reachK)));
                _reachMat.SetColor(ColorId, c);
                _reachMat.SetFloat(IntensityId, _reachIntensity * _reachK * (1f - 0.6f * _aimK) * (1f + 1.5f * _reachFlash)
                    * (0.9f + 0.1f * Mathf.Sin(t * 2.2f)));
            }

            bool wave = _aim == 1 || (_aimK > 0f && _waveAim.gameObject.activeSelf && _aim == 0);
            bool blast = _aim == 2 || (_aimK > 0f && _blastAim.gameObject.activeSelf && _aim == 0);
            if (_aimK <= 0f) wave = blast = false;
            float ready1 = Time.time >= _waveReadyAt ? 1f : 0.35f, ready2 = Time.time >= _blastReadyAt ? 1f : 0.35f;
            if (_waveAim.gameObject.activeSelf != wave) _waveAim.gameObject.SetActive(wave);
            if (wave) {
                Vector3 dir = _aimPoint - pos;
                dir.y = 0f;
                if (dir.sqrMagnitude > 1e-4f)
                    _waveAim.SetPositionAndRotation(new Vector3(pos.x, y, pos.z), Quaternion.LookRotation(dir.normalized, Vector3.up));
                _waveAimMat.SetColor(ColorId, c);
                _waveAimMat.SetFloat(IntensityId, _previewIntensity * 0.8f * _aimK * ready1);
                _waveAimMat.SetTextureOffset(MainTexId, new Vector2(0f, -Mathf.Repeat(t * 0.7f, 1f)));   // the light flows outward
                _waveEndMat.SetColor(ColorId, c);
                _waveEndMat.SetFloat(IntensityId, _previewIntensity * 1.2f * _aimK * pulse * ready1);
            }
            if (_blastAim.gameObject.activeSelf != blast) {
                _blastAim.gameObject.SetActive(blast);
                _blastSigil.gameObject.SetActive(blast);
                _rangeRing.gameObject.SetActive(blast);
            }
            if (blast) {
                var at = new Vector3(_aimPoint.x, _aimPoint.y + 0.05f, _aimPoint.z);
                float grow = 0.8f + 0.2f * Mathf.SmoothStep(0f, 1f, _aimK);
                _blastAim.position = at;
                _blastAim.localScale = Vector3.one * (_blastRadius * 2f / 0.93f * grow);
                _blastSigil.SetPositionAndRotation(at, Quaternion.Euler(90f, t * 25f, 0f));
                _blastSigil.localScale = Vector3.one * (_blastRadius * 1.75f * grow);
                _rangeRing.position = new Vector3(pos.x, y, pos.z);
                _blastAimMat.SetColor(ColorId, c);
                _blastAimMat.SetFloat(IntensityId, _previewIntensity * 1.3f * _aimK * pulse * ready2);
                _blastSigilMat.SetColor(ColorId, c);
                _blastSigilMat.SetFloat(IntensityId, _previewIntensity * 0.55f * _aimK * ready2);
                _rangeMat.SetColor(ColorId, c);
                _rangeMat.SetFloat(IntensityId, 0.3f * _aimK);
            }

            // the crystal draws while the sign is being traced
            if (_draw != null && _staff != null) {
                bool drawing = _ctrl.ActiveSkill == 2 && _ctrl.SkillDrawing;
                _draw.transform.position = _staff.CrystalPoint;
                if (drawing && !_draw.emitting) _draw.Clear();
                _draw.emitting = drawing;
                _drawMat.SetColor(ColorId, c);
            }
        }

        // ------------------------------------------------------------------ the two slots on the screen
        private void OnGUI() {
            if (Event.current.type != EventType.Repaint || _ctrl == null || _fx == null || !_ctrl.StaffEquipped
                || _ctrl.InputOverride.HasValue)
                return;
            if (_label == null)
                _label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false };
            Rect vis = ArcherScreen.Visible;
            float s = Mathf.Max(0.6f, Screen.height / 1080f) * _hudScale;
            float size = 78f * s, gap = 16f * s;
            float x = vis.xMax - 30f * s - size * 2f - gap, y = vis.yMax - 36f * s - size;
            Color old = GUI.color;
            int tone = FireGrade ? 1 : 0;
            Slot(new Rect(x, y, size, size), _waveKey.ToString(), _icons[0, tone], s_crescent, _aim == 1, _waveReadyAt, s);
            Slot(new Rect(x + size + gap, y, size, size), _blastKey.ToString(), _icons[1, tone], s_sigil, _aim == 2, _blastReadyAt, s);
            GUI.color = old;
        }

        private void Slot(Rect r, string key, Texture2D icon, Texture2D glyph, bool aiming, float readyAt, float s) {
            Color c = Main;
            c.a = 1f;
            float left = Mathf.Max(0f, readyAt - Time.time);
            bool ready = left <= 0f;
            if (aiming) {
                // the chosen skill: a halo in its colour, the pictogram a little bigger
                GUI.color = new Color(c.r, c.g, c.b, 0.75f + 0.2f * Mathf.Sin(Time.unscaledTime * 7f));
                GUI.DrawTexture(Grow(r, r.width * 0.3f), _glowTex, ScaleMode.StretchToFill, true);
                r = Grow(r, r.width * 0.05f);
            }
            if (icon != null) {
                GUI.color = ready ? Color.white : new Color(0.5f, 0.5f, 0.5f, 1f);
                GUI.DrawTexture(r, icon, ScaleMode.StretchToFill, true);
            } else {
                // no pictogram in Resources: the sign itself on a dark disc
                GUI.color = new Color(0.07f, 0.08f, 0.1f, 0.85f);
                GUI.DrawTexture(r, s_disc, ScaleMode.StretchToFill, true);
                GUI.color = new Color(c.r, c.g, c.b, ready ? 1f : 0.3f);
                GUI.DrawTexture(Grow(r, -r.width * 0.04f), s_ring, ScaleMode.StretchToFill, true);
                GUI.DrawTexture(Grow(r, -r.width * 0.2f), glyph, ScaleMode.StretchToFill, true);
            }
            if (!ready) {
                GUI.color = new Color(0.03f, 0.03f, 0.05f, 0.55f);
                GUI.DrawTexture(Grow(r, -r.width * 0.05f), s_disc, ScaleMode.StretchToFill, true);
                _label.fontSize = Mathf.RoundToInt(26f * s);
                GUI.color = Color.white;
                Text(r, left.ToString(left >= 1f ? "0" : "0.0"), Color.white, s);
            }
            // the key, on a small round plate at the corner (the frame colours of the pictograms)
            var k = new Rect(r.x - 5f * s, r.y - 5f * s, 28f * s, 28f * s);
            GUI.color = new Color(0.48f, 0.35f, 0.2f, 1f);
            GUI.DrawTexture(k, s_disc, ScaleMode.StretchToFill, true);
            GUI.color = new Color(0.15f, 0.09f, 0.06f, 1f);
            GUI.DrawTexture(Grow(k, -2f * s), s_disc, ScaleMode.StretchToFill, true);
            _label.fontSize = Mathf.RoundToInt(15f * s);
            GUI.color = Color.white;
            Text(k, key, ready ? new Color(1f, 0.95f, 0.82f) : new Color(1f, 0.95f, 0.82f, 0.55f), 0f);
        }

        /// centred text, with a dark edge when outline > 0
        private void Text(Rect r, string text, Color color, float outline) {
            if (outline > 0f) {
                _label.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
                float o = Mathf.Max(1f, 1.5f * outline);
                for (int i = 0; i < 4; i++)
                    GUI.Label(new Rect(r.x + (i < 2 ? -o : o), r.y + (i % 2 == 0 ? -o : o), r.width, r.height), text, _label);
            }
            _label.normal.textColor = color;
            GUI.Label(r, text, _label);
        }

        private static Rect Grow(Rect r, float by) => new(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

        private void OnDestroy() {
            if (_fx != null) Destroy(_fx.gameObject);
            foreach (Material m in new[] { _waveAimMat, _waveEndMat, _blastAimMat, _blastSigilMat, _rangeMat, _drawMat, _reachMat })
                if (m != null) Destroy(m);
        }
    }

    /// The staff's shockwave: a crescent that runs along the ground (the transform's forward) and hits every enemy its
    /// front passes, once. Leaves a short streak behind and throws sparks; the fire one also leaves flames.
    public class ArcherShockwave : MonoBehaviour {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        private ArcherStaffSkills.Palette _p;
        private float _range, _speed, _front, _age, _fade = 1f;
        private Vector2 _width;
        private int _damage;
        private Transform _arc, _arcHot, _streak;
        private Material _arcMat, _hotMat, _streakMat, _sparkMat, _flameMat;
        private ParticleSystem _sparks, _flames;
        private Light _light;
        private readonly HashSet<PackEnemy> _hit = new();

        public void Setup(ArcherStaffSkills.Palette p, float range, float speed, Vector2 width, int damage) {
            _p = p;
            _range = range;
            _speed = speed;
            _width = width;
            _damage = damage;
            _arcMat = p.Make(p.Crescent, p.Main, 2.6f);
            _hotMat = p.Make(p.Crescent, p.Hot, 2.2f);
            _streakMat = p.Make(p.Streak, p.Main, 1.1f);
            _sparkMat = p.Make(p.Glow, Color.Lerp(p.Main, p.Hot, 0.5f), 2.2f);
            _arc = ArcherStaffSkills.Flat("Arc", transform, _arcMat, 1f);
            _arcHot = ArcherStaffSkills.Flat("ArcHot", transform, _hotMat, 1f);
            _streak = ArcherStaffSkills.Flat("Streak", transform, _streakMat, 1f);

            _sparks = ArcherStaff.Motes("Sparks", transform, _sparkMat);
            var main = _sparks.main;
            main.maxParticles = 160;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.2f);
            main.gravityModifier = p.Fire ? -0.25f : 0.4f;
            var shape = _sparks.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;   // a line across the lane, throwing upward
            shape.radius = width.x * 0.5f;
            shape.rotation = new Vector3(-20f, 0f, 0f);   // up and a little back
            var em = _sparks.emission;
            em.rateOverTime = 0f;
            em.rateOverDistance = 16f;
            var size = _sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));
            _sparks.Play();

            if (p.Fire) {
                // tongues of flame left standing along the lane for a moment
                _flameMat = p.Make(p.Glow, p.Main, 1.5f);
                _flames = ArcherStaff.Motes("Flames", transform, _flameMat);
                var fm = _flames.main;
                fm.maxParticles = 120;
                fm.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                fm.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
                fm.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.5f);
                fm.gravityModifier = -0.5f;
                fm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.5f), new Color(1f, 0.35f, 0.1f));
                var fsh = _flames.shape;
                fsh.enabled = true;
                fsh.shapeType = ParticleSystemShapeType.SingleSidedEdge;
                fsh.radius = width.x * 0.45f;
                var fem = _flames.emission;
                fem.rateOverTime = 0f;
                fem.rateOverDistance = 9f;
                var fs = _flames.sizeOverLifetime;
                fs.enabled = true;
                fs.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.1f)));
                _flames.Play();
            }

            var lg = new GameObject("Light");
            lg.transform.SetParent(transform, false);
            lg.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            _light = lg.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.shadows = LightShadows.None;
            _light.color = p.Main;
            _light.range = 3.5f;
            _light.intensity = 0f;
            Place();
        }

        private float WidthAt(float d) => Mathf.Lerp(_width.x, _width.y, Mathf.Clamp01(d / Mathf.Max(_range, 0.01f)));

        private void Place() {
            float w = WidthAt(_front);
            float k = Mathf.Clamp01(_front / Mathf.Max(_range, 0.01f));
            float swell = Mathf.SmoothStep(0.35f, 1f, _age / 0.08f);
            // the arc's leading edge sits at 0.45 of the quad ahead of its centre (see the crescent texture)
            float depth = w * 0.62f;
            var centre = new Vector3(0f, 0.02f, _front - depth * 0.44f);
            _arc.localPosition = centre;
            _arc.localScale = new Vector3(w * 1.25f * swell, depth, 1f);
            _arcHot.localPosition = centre + new Vector3(0f, 0.01f, depth * 0.05f);
            _arcHot.localScale = new Vector3(w * 1.0f * swell, depth * 0.7f, 1f);
            float tail = Mathf.Min(_front, 2.4f);
            _streak.localPosition = new Vector3(0f, 0.01f, _front - tail * 0.5f - depth * 0.15f);
            _streak.localScale = new Vector3(w * 0.8f, tail, 1f);
            float a = _fade * (1f - 0.35f * k);
            _arcMat.SetFloat(IntensityId, 2.6f * a);
            _hotMat.SetFloat(IntensityId, 2.2f * a);
            _streakMat.SetFloat(IntensityId, 1.1f * a);
            _light.transform.localPosition = new Vector3(0f, 0.5f, _front);
            _light.intensity = 2.2f * a;
            _sparks.transform.localPosition = new Vector3(0f, 0.05f, _front);
            var shape = _sparks.shape;
            shape.radius = w * 0.5f;
            if (_flames != null) {
                _flames.transform.localPosition = new Vector3(0f, 0.05f, _front - 0.2f);
                var fsh = _flames.shape;
                fsh.radius = w * 0.45f;
            }
        }

        private void Update() {
            float dt = Time.deltaTime;
            _age += dt;
            float before = _front;
            bool running = _front < _range;
            if (running) {
                _front = Mathf.Min(_range, _front + _speed * dt);
                Strike(before, _front);
                if (_front >= _range) {
                    _sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    if (_flames != null) _flames.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    Destroy(gameObject, 1.1f);
                }
            } else {
                _fade = Mathf.MoveTowards(_fade, 0f, dt / 0.16f);
            }
            Place();
        }

        private void Strike(float from, float to) {
            Vector3 o = transform.position, fwd = transform.forward, right = transform.right;
            var all = PackEnemy.All;
            for (int i = 0; i < all.Count; i++) {
                PackEnemy e = all[i];
                if (e == null || e.Dead || _hit.Contains(e))
                    continue;
                Vector3 d = e.transform.position - o;
                if (Mathf.Abs(d.y) > 2f)
                    continue;
                float along = Vector3.Dot(d, fwd), side = Mathf.Abs(Vector3.Dot(d, right));
                if (along < from - 0.5f || along > to + 0.35f || side > WidthAt(along) * 0.5f + 0.3f)
                    continue;
                _hit.Add(e);
                if (!ArcherNet.Cosmetic) e.TakeHit(_damage, fwd);
                ArcherEnemyStatus.Apply(e, _p);
            }
        }

        private void OnDestroy() {
            foreach (Material m in new[] { _arcMat, _hotMat, _streakMat, _sparkMat, _flameMat })
                if (m != null) Destroy(m);
        }
    }

    /// The staff's rune blast: a circle with a sign in it draws itself on the ground while the cast lasts, flares when
    /// the staff hits the ground (Arm), and after a short fuse goes off, hitting everything inside. White for the cold
    /// crystal; the fire one bursts into flames.
    public class ArcherRuneBlast : MonoBehaviour {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        private ArcherStaffSkills.Palette _p;
        private float _radius, _fuse, _age, _armedAt = -1f, _blownAt = -1f, _fizzleAt = -1f;
        private int _damage;
        private Transform _owner, _ring, _sigil, _runes, _glow, _shock, _flash;
        private Material _ringMat, _sigilMat, _runeMat, _glowMat, _shockMat, _flashMat, _sparkMat, _flameMat;
        private Light _light;
        private Camera _cam;

        public void Setup(ArcherStaffSkills.Palette p, float radius, float fuse, int damage, Transform owner) {
            _p = p;
            _radius = radius;
            _fuse = fuse;
            _damage = damage;
            _owner = owner;
            _glowMat = p.Make(p.Glow, p.Main, 0f);
            _ringMat = p.Make(p.Ring, p.Main, 0f);
            _sigilMat = p.Make(p.Sigil, Color.Lerp(p.Main, p.Hot, 0.4f), 0f);
            _runeMat = p.Make(p.RuneRing, p.Main, 0f);
            _shockMat = p.Make(p.Ring, p.Hot, 0f);
            _flashMat = p.Make(p.Glow, p.Hot, 0f);
            _glow = ArcherStaffSkills.Flat("Glow", transform, _glowMat, radius * 2.3f);
            _ring = ArcherStaffSkills.Flat("Ring", transform, _ringMat, radius * 2f / 0.93f);
            _runes = ArcherStaffSkills.Flat("Runes", transform, _runeMat, radius * 1.62f);
            _sigil = ArcherStaffSkills.Flat("Sigil", transform, _sigilMat, radius * 1.75f);
            _shock = ArcherStaffSkills.Flat("Shock", transform, _shockMat, radius);
            _flash = ArcherStaff.Quad("Flash", transform, _flashMat, radius * 2f);
            _shock.gameObject.SetActive(false);
            _flash.gameObject.SetActive(false);
            _ring.localPosition = Vector3.up * 0.01f;
            _sigil.localPosition = Vector3.up * 0.02f;

            var lg = new GameObject("Light");
            lg.transform.SetParent(transform, false);
            lg.transform.localPosition = Vector3.up * 0.7f;
            _light = lg.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.shadows = LightShadows.None;
            _light.color = p.Main;
            _light.range = radius * 2.2f;
            _light.intensity = 0f;
        }

        /// the staff has hit the ground: the fuse is lit
        /// the sound of the circle drawing itself: cut short if the cast is broken off
        public ArcherAudio.Voice DrawSound { get; set; }

        public void Arm() {
            if (_armedAt < 0f && _fizzleAt < 0f) {
                _armedAt = _age;
                ArcherAudio.Play("blast_fuse", transform.position);
            }
        }

        /// the cast was broken off: the circle goes out without a blast
        public void Fizzle() {
            if (_armedAt < 0f && _fizzleAt < 0f) {
                _fizzleAt = _age;
                ArcherAudio.Stop(DrawSound, 0.15f);
                ArcherAudio.Play("orb_fizz", transform.position);
                Destroy(gameObject, 0.4f);
            }
        }

        private void Update() {
            _age += Time.deltaTime;
            float spin = _age * 40f;
            _runes.localRotation = Quaternion.Euler(90f, -spin, 0f);
            _sigil.localRotation = Quaternion.Euler(90f, spin * 0.5f, 0f);

            if (_blownAt >= 0f) {
                Blast(_age - _blownAt);
                return;
            }
            float draw = Mathf.SmoothStep(0f, 1f, _age / 0.8f);                      // the circle draws itself
            float k = 0.25f + 0.75f * draw;
            float flick = 1f;
            if (_armedAt >= 0f) {
                float f = Mathf.Clamp01((_age - _armedAt) / Mathf.Max(_fuse, 0.01f));
                k = 1.3f + 1.7f * f;
                flick = 0.75f + 0.25f * Mathf.Sin(f * f * 40f);                      // quickening
                if (f >= 1f) { Explode(); return; }
            }
            if (_fizzleAt >= 0f) k *= Mathf.Clamp01(1f - (_age - _fizzleAt) / 0.3f);
            float grow = 0.7f + 0.3f * draw;
            _ring.localScale = Vector3.one * (_radius * 2f / 0.93f * grow);
            _sigil.localScale = Vector3.one * (_radius * 1.75f * grow);
            _ringMat.SetFloat(IntensityId, 1.6f * k * flick);
            _sigilMat.SetFloat(IntensityId, 1.3f * k * flick * draw);
            _runeMat.SetFloat(IntensityId, 0.9f * k * draw);
            _glowMat.SetFloat(IntensityId, 0.22f * k);
            _light.intensity = 0.8f * k;
        }

        private void Explode() {
            _blownAt = _age;
            Vector3 c = transform.position;
            ArcherAudio.Play("rune_blast", c);
            var all = PackEnemy.All;
            var struck = new List<PackEnemy>();
            for (int i = 0; i < all.Count; i++) {
                PackEnemy e = all[i];
                if (e == null || e.Dead)
                    continue;
                Vector3 d = e.transform.position - c;
                if (Mathf.Abs(d.y) > 2.5f)
                    continue;
                d.y = 0f;
                if (d.magnitude <= _radius + 0.3f) struck.Add(e);
            }
            foreach (PackEnemy e in struck) {
                Vector3 d = e.transform.position - c;
                d.y = 0f;
                if (!ArcherNet.Cosmetic) e.TakeHit(_damage, d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward);
                ArcherEnemyStatus.Apply(e, _p);
            }

            _shock.gameObject.SetActive(true);
            _flash.gameObject.SetActive(true);
            _flash.localPosition = Vector3.up * 0.5f;

            _sparkMat = _p.Make(_p.Glow, Color.Lerp(_p.Main, _p.Hot, 0.5f), 2.4f);
            ParticleSystem sparks = ArcherStaff.Motes("Sparks", transform, _sparkMat);
            var main = sparks.main;
            main.maxParticles = 120;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6.5f);
            main.gravityModifier = _p.Fire ? 0.5f : 0.9f;
            var shape = sparks.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = _radius * 0.35f;
            shape.rotation = new Vector3(-90f, 0f, 0f);                              // opens upward
            var em = sparks.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 46) });
            var size = sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));
            sparks.Play();

            // what fills the circle: fire rolls up out of it / a white burst of light
            _flameMat = _p.Make(_p.Glow, _p.Main, _p.Fire ? 1.5f : 1.1f);
            ParticleSystem fill = ArcherStaff.Motes("Fill", transform, _flameMat);
            var fm = fill.main;
            fm.maxParticles = 90;
            fm.startLifetime = _p.Fire ? new ParticleSystem.MinMaxCurve(0.45f, 0.95f) : new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            fm.startSize = new ParticleSystem.MinMaxCurve(_radius * 0.3f, _radius * 0.62f);
            fm.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.6f);
            fm.gravityModifier = _p.Fire ? -0.7f : -0.15f;
            if (_p.Fire) fm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.55f), new Color(1f, 0.3f, 0.08f));
            var fsh = fill.shape;
            fsh.enabled = true;
            fsh.shapeType = ParticleSystemShapeType.Circle;
            fsh.radius = _radius * 0.8f;
            fsh.rotation = new Vector3(-90f, 0f, 0f);
            var fem = fill.emission;
            fem.rateOverTime = 0f;
            fem.SetBursts(_p.Fire
                ? new[] { new ParticleSystem.Burst(0f, 34), new ParticleSystem.Burst(0.12f, 18), new ParticleSystem.Burst(0.26f, 10) }
                : new[] { new ParticleSystem.Burst(0f, 30) });
            var fs = fill.sizeOverLifetime;
            fs.enabled = true;
            fs.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0.15f)));
            fill.Play();
            Destroy(gameObject, 1.6f);
        }

        private void Blast(float t) {
            if (_cam == null) _cam = Camera.main;
            float k = Mathf.Clamp01(t / 0.32f);
            float outK = 1f - (1f - k) * (1f - k);
            _shock.localScale = Vector3.one * (_radius * 2f / 0.93f * Mathf.Lerp(0.25f, 1.25f, outK));
            _shockMat.SetFloat(IntensityId, 3.2f * (1f - k));
            float f = Mathf.Clamp01(t / 0.22f);
            if (_cam != null) _flash.rotation = _cam.transform.rotation;
            _flash.localScale = Vector3.one * (_radius * Mathf.Lerp(1.2f, 3.2f, f));
            _flashMat.SetFloat(IntensityId, 2.8f * (1f - f) * (1f - f));
            // the sign stays burnt into the ground for a moment
            float ember = Mathf.Clamp01(1f - t / 0.9f);
            _ringMat.SetFloat(IntensityId, 1.4f * ember);
            _sigilMat.SetFloat(IntensityId, 1.6f * ember * ember);
            _runeMat.SetFloat(IntensityId, 0.6f * ember * ember);
            _glowMat.SetFloat(IntensityId, 0.5f * ember * ember);
            _light.intensity = 7f * Mathf.Clamp01(1f - t / 0.45f);
        }

        private void OnDestroy() {
            foreach (Material m in new[] { _ringMat, _sigilMat, _runeMat, _glowMat, _shockMat, _flashMat, _sparkMat, _flameMat })
                if (m != null) Destroy(m);
        }
    }
}
