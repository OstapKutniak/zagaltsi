using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Art.RiguliteArcher {
    /// The main menu ("Project Wardens"): a clearing by a campfire at night, the archers sitting around it, a forest
    /// and mountains behind, the logo and four buttons.
    ///
    /// The archers are the only 3D thing here and the fire is the only VFX. Everything else is ONE generated 2D
    /// painting (Pipeline/menu_pit.py, menu_paint.py), cut into three layers that hang behind each other:
    /// sky with mountains - forest - clearing (grass, log, stump, fire pit). The two far layers shift a little with
    /// the mouse and drift by themselves (the parallax), mist floats between them; the clearing does not move.
    /// The log and the stump the archers sit on are painted too. So that a cape or a leg that gets behind them is
    /// cut off, an invisible shape stands where each of them is painted (RiguliteArcher/Menu Mask: it draws
    /// nothing, only hides what is behind it). Tick "Show masks" to see and fit them.
    ///
    /// Everything is built here at start; the scene (Scenes/Archer_Menu, made by ArcherMenuSetup) holds only the
    /// camera and this component. The camera, the masks, the seats and the fire are fitted to the painting:
    /// another painting needs them fitted again (menu_paint.py draws the masks over it as a check).
    public class ArcherMenu : MonoBehaviour {
        private const string Art = "ArcherMenu/";
        private static readonly int FireId = Shader.PropertyToID("_ArcherMenuFire");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        [Header("Set by ArcherMenuSetup")]
        [SerializeField] private GameObject _archerModel;
        [SerializeField] private RuntimeAnimatorController _controller;
        [SerializeField] private Texture2D _atlas;
        [Tooltip("Scene the game starts in (must be in Build Settings)")]
        [SerializeField] private string _gameScene = "Archer_Pack_Playground";

        [Header("Camera - the masks and the seats are fitted to the painting as this camera sees it")]
        [SerializeField] private Vector3 _cameraPos = new(0f, 1.30f, -5f);
        [SerializeField] private Vector3 _cameraLookAt = new(0f, 0.62f, 0f);
        [SerializeField] private float _fieldOfView = 28f;

        [Header("Who sits where (y of a seat lifts the archer)")]
        [Tooltip("The middle of the painted fire pit, on the ground")]
        [SerializeField] private Vector3 _fire = new(-0.49f, 0f, -0.30f);
        [Tooltip("On the log")]
        [SerializeField] private Vector3 _seat1 = new(-1.44f, 0.09f, 0.10f);
        [SerializeField] private Vector3 _facing1 = new(0.845f, 0f, -0.535f);
        [Tooltip("On the stump")]
        [SerializeField] private Vector3 _seat2 = new(0.415f, 0f, 0.16f);
        [SerializeField] private Vector3 _facing2 = new(-0.62f, 0f, -0.78f);
        [Tooltip("The third player: standing behind the one on the log, arms folded")]
        [SerializeField] private Vector3 _seat3 = new(-2.08f, 0f, 0.98f);
        [SerializeField] private Vector3 _facing3 = new(0.55f, 0f, -0.84f);
        [Tooltip("Size of the archers against the painting")]
        [SerializeField] private float _archerScale = 1.15f;

        [Header("Masks - invisible shapes where the log and the stump are painted")]
        [SerializeField] private Vector3 _logFrom = new(-1.74f, 0f, -0.36f);
        [SerializeField] private Vector3 _logTo = new(-1.17f, 0f, 0.54f);
        [SerializeField] private float _logRadius = 0.15f;
        [SerializeField] private Vector3 _stumpAt = new(0.415f, 0f, 0.16f);
        [SerializeField] private float _stumpRadius = 0.21f;
        [SerializeField] private float _stumpHeight = 0.20f;
        [Tooltip("Draw the masks in red, to fit them to the painting")]
        [SerializeField] private bool _showMasks;

        [Tooltip("Outfit of the archers in the menu (0..3)")]
        [SerializeField, Range(0, 3)] private int _grade = 3;
        [Tooltip("Is the second player (purple) at the fire. For now a test switch; later the lobby decides")]
        [SerializeField] private bool _secondSeated = true;
        [SerializeField] private KeyCode _secondKey = KeyCode.Alpha2;
        [Tooltip("Is the third player (pink) standing by the fire. A test switch; in a party the lobby decides")]
        [SerializeField] private bool _thirdStanding;
        [SerializeField] private KeyCode _thirdKey = KeyCode.Alpha3;

        [Header("Look")]
        [SerializeField] private Color _dark = new(0.012f, 0.022f, 0.035f);
        [Tooltip("Colour of the mist between the layers")]
        [SerializeField] private Color _fog = new(0.038f, 0.072f, 0.098f);
        [Tooltip("How thick the mist is")]
        [SerializeField, Range(0f, 1f)] private float _fogAmount = 0.5f;
        [SerializeField, ColorUsage(false, true)] private Color _fireColor = new(1f, 0.5f, 0.14f);
        [Tooltip("Size of the flames")]
        [SerializeField] private float _fireSize = 1.15f;
        [Tooltip("How much the fire flickers")]
        [SerializeField, Range(0f, 0.5f)] private float _flicker = 0.14f;

        [Header("Parallax")]
        [Tooltip("How far the sky moves with the mouse (part of the screen height); the forest moves less, the clearing stays")]
        [SerializeField] private float _parallax = 0.016f;
        [Tooltip("The same, by itself, slowly")]
        [SerializeField] private float _drift = 0.008f;

        [Header("Buttons (in screen heights)")]
        [Tooltip("Distance of the button column from the right edge")]
        [SerializeField] private float _buttonsFromRight = 0.30f;
        [SerializeField] private float _buttonWidth = 0.38f;
        [SerializeField] private float _buttonsTop = 0.69f;
        [SerializeField] private float _buttonStep = 0.15f;
        [SerializeField] private float _logoWidth = 0.66f;
        [SerializeField] private float _logoY = 0.82f;

        private class Layer {
            public Transform T;
            public Vector3 Base;
            public float Move;             // 1 the sky ... 0 does not move
            public float Height;           // frustum height where it hangs
        }

        private class Item {
            public Transform T;
            public Material M;
            public float Anchor, X, Y, W, Aspect;      // anchor 0..1 across the screen; X, Y, W in screen heights
            public int Group;                          // 0 always, otherwise the screen it is on (Main, Settings, Host)
            public System.Action Click;
            public System.Func<bool> Shown;
            public float Hover, Alpha = 1f;
            public Rect Pixels;
        }

        private readonly List<Layer> _layers = new();
        private readonly List<Item> _items = new();
        private readonly List<Material> _mats = new();
        private readonly GameObject[] _archers = new GameObject[3];
        private Camera _cam;
        private Transform _root, _second, _secondShadow, _third, _thirdShadow, _glow;
        private Material _glowMat, _groundMat;
        private Vector2 _mouse;
        // the screens of the menu; the logo and the vignette (group 0) are on all of them
        private const int Main = 1, Settings = 2, Host = 3;
        private int _screen = Main;
        private bool _built, _full, _starting;
        private int _volume = 5;
        private float _noteUntil = -1f;
        private Item _over;

        public GameObject ArcherAt(int i) => _archers[Mathf.Clamp(i, 0, _archers.Length - 1)];
        public Camera View => _cam;

        private void Awake() {
            Build();
            _volume = Mathf.Clamp(PlayerPrefs.GetInt("ArcherMenu.Volume", 5), 0, 5);
            AudioListener.volume = _volume / 5f;
            _full = Screen.fullScreen;
            Time.timeScale = 1f;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            ArcherAudio.Loop("campfire", 0.55f);
        }

        /// Makes the whole menu. Also called by the editor to render a preview without entering Play.
        public void Build() {
            if (_built)
                return;
            _built = true;
            _root = new GameObject("MenuWorld").transform;
            _root.SetParent(transform, false);
            SetUpCamera();
            Shader.SetGlobalVector(FireId, new Vector4(_fire.x, _fire.y + 0.35f, _fire.z, 1f));
            BuildLandscape();
            BuildMasks();
            BuildArchers();
            BuildFire();
            BuildUi();
            Tick(0f, new Vector2(0.5f, 0.5f), 0f);
        }

        // ------------------------------------------------------------------ helpers
        private Texture2D Tex(string name) {
            var t = Resources.Load<Texture2D>(Art + name);
            if (t == null) Debug.LogWarning("[ArcherMenu] Resources/" + Art + name + " is missing");
            return t;
        }

        private Material Mat(string shader, int queue) {
            Shader s = Shader.Find(shader);
            if (s == null) {
                Debug.LogWarning("[ArcherMenu] shader " + shader + " is missing");
                s = Shader.Find("Sprites/Default");
            }
            var m = new Material(s) { name = "ArcherMenu" };
            if (queue > 0) m.renderQueue = queue;
            _mats.Add(m);
            return m;
        }

        /// a flat picture: texture x tint; test 8 = always on top of what is drawn before it, 4 = behind nearer things
        private Material Picture(Texture tex, Color tint, int queue, int test = 8) {
            Material m = Mat("RiguliteArcher/Menu Layer", queue);
            m.SetTexture("_MainTex", tex);
            m.SetColor(ColorId, tint);
            m.SetFloat("_ZTest", test);
            return m;
        }

        private Material Glow(Texture tex, Color color, float intensity) {
            Material m = Mat("RiguliteArcher/Additive Glow", 0);
            m.SetTexture("_MainTex", tex);
            m.SetColor(ColorId, color);
            m.SetFloat(IntensityId, intensity);
            return m;
        }

        private float FrustumHeight(float depth) => 2f * depth * Mathf.Tan(_fieldOfView * 0.5f * Mathf.Deg2Rad);

        private void SetUpCamera() {
            _cam = Camera.main;
            if (_cam == null) _cam = FindFirstObjectByType<Camera>();
            if (_cam == null) {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                _cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            Transform t = _cam.transform;
            t.position = _cameraPos;
            t.rotation = Quaternion.LookRotation(_cameraLookAt - _cameraPos, Vector3.up);
            _cam.orthographic = false;
            _cam.fieldOfView = _fieldOfView;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 120f;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = _dark;
        }

        // ------------------------------------------------------------------ the painting, in layers
        /// scale and height are in screen heights; height is where the middle of the picture hangs (0 = screen centre).
        /// A picture of scale 1 at height 0 covers the screen exactly as it was painted (on a wider screen it is
        /// continued to the sides by its mirror image).
        private Material Hang(string name, Texture2D tex, float depth, float scale, float height, float move, Color tint, int queue, bool mirror) {
            if (tex == null)
                return null;
            tex.wrapModeU = mirror ? TextureWrapMode.Mirror : TextureWrapMode.Repeat;
            tex.wrapModeV = TextureWrapMode.Clamp;
            float h = FrustumHeight(depth);
            float one = scale * h * tex.width / tex.height;                 // width of one copy of the picture
            int copies = Mathf.Max(1, Mathf.CeilToInt(h * 3.4f / one));     // wide enough for any screen and the shift
            if (mirror && copies % 2 == 0) copies++;                        // an odd number: the middle copy is not mirrored
            Material m = Picture(tex, tint, queue);
            m.mainTextureScale = new Vector2(copies, 1f);
            m.mainTextureOffset = new Vector2(0.5f - copies * 0.5f, 0f);      // the middle of the picture in the middle
            Transform q = ArcherStaff.Quad(name, _cam.transform, m, 1f);
            q.localScale = new Vector3(one * copies, scale * h, 1f);
            var layer = new Layer { T = q, Base = new Vector3(0f, height * h, depth), Move = move, Height = h };
            q.localPosition = layer.Base;
            _layers.Add(layer);
            return m;
        }

        private void Fog(string name, Texture2D tex, float depth, float scale, float height, float move, float alpha, float speed, int queue, float offset) {
            Color c = _fog;
            c.a = alpha * _fogAmount * 2f;
            Material m = Hang(name, tex, depth, scale, height, move, c, queue, false);
            if (m == null) return;
            m.SetVector("_Scroll", new Vector4(speed, 0f, 0f, 0f));
            m.SetVector("_Fade", new Vector4(0.0f, 0.3f, 0.7f, 1f));
            m.mainTextureOffset += new Vector2(offset, 0f);
        }

        private void BuildLandscape() {
            Texture2D fog = Tex("T_Menu_Fog");
            // far to near. The far layers are a little bigger than the screen, so their shift never shows an edge
            Hang("Sky", Tex("T_Menu_Sky"), 60f, 1.05f, 0.012f, 1f, Color.white, 1000, true);
            if (fog != null) Fog("Mist_Mountains", fog, 50f, 0.50f, 0.07f, 0.75f, 0.5f, 0.004f, 1001, 0f);
            Hang("Forest", Tex("T_Menu_Forest"), 40f, 1.025f, 0.004f, 0.45f, Color.white, 1002, true);
            if (fog != null) Fog("Mist_Forest", fog, 30f, 0.30f, 0.0f, 0.2f, 0.4f, -0.007f, 1003, 0.37f);
            Hang("Clearing", Tex("T_Menu_Clearing"), 20f, 1f, 0f, 0f, Color.white, 1004, true);
        }

        // ------------------------------------------------------------------ masks: what hides a leg behind the painted stump
        private void BuildMasks() {
            Material mask = Mat("RiguliteArcher/Menu Mask", 1940);
            Material show = _showMasks ? Picture(Texture2D.whiteTexture, new Color(1f, 0.1f, 0.1f, 0.4f), 3980) : null;
            Vector3 lift = Vector3.up * _logRadius;
            Solid("Mask_Log", Flat(_logFrom) + lift, Flat(_logTo) + lift, _logRadius, mask, show);
            Solid("Mask_Stump", Flat(_stumpAt), Flat(_stumpAt) + Vector3.up * _stumpHeight, _stumpRadius, mask, show);
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        /// a closed cylinder from a to b
        private void Solid(string name, Vector3 a, Vector3 b, float radius, Material mat, Material show) {
            const int n = 24;
            Vector3 axis = (b - a).normalized;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 other = Vector3.Cross(axis, side);
            var v = new Vector3[n * 2 + 2];
            var tri = new List<int>(n * 12);
            for (int i = 0; i < n; i++) {
                float ang = i * Mathf.PI * 2f / n;
                Vector3 off = (side * Mathf.Cos(ang) + other * Mathf.Sin(ang)) * radius;
                v[i] = a + off;
                v[n + i] = b + off;
            }
            v[n * 2] = a;
            v[n * 2 + 1] = b;
            for (int i = 0; i < n; i++) {
                int j = (i + 1) % n;
                tri.AddRange(new[] { i, n + i, n + j, i, n + j, j, n * 2, j, i, n * 2 + 1, n + i, n + j });
            }
            var mesh = new Mesh { name = name };
            mesh.vertices = v;
            mesh.triangles = tri.ToArray();
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = show != null ? new[] { mat, show } : new[] { mat };
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ the archers
        private void BuildArchers() {
            if (_archerModel == null) {
                Debug.LogWarning("[ArcherMenu] the archer model is not set: run Tools/Rigulite Archer/Rebuild Menu Scene");
                return;
            }
            Material first = Mat("RiguliteArcher/Menu Character", 0);
            first.SetTexture("_BaseMap", _atlas);
            first.SetColor("_FireColor", _fireColor * 1.5f);
            var purple = Resources.Load<Texture2D>("ArcherPalette/T_RiguliteArcher_Atlas_P2");
            var secondMat = new Material(first) { name = "ArcherMenuSecond" };
            _mats.Add(secondMat);
            if (purple != null) secondMat.SetTexture("_BaseMap", purple);
            var pink = Resources.Load<Texture2D>("ArcherPalette/T_RiguliteArcher_Atlas_P3");
            var thirdMat = new Material(first) { name = "ArcherMenuThird" };
            _mats.Add(thirdMat);
            if (pink != null) thirdMat.SetTexture("_BaseMap", pink);

            Texture2D blob = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            Material shadow = Picture(blob, new Color(0f, 0f, 0f, 0.62f), 1950, 4);
            Seat(0, "Archer_OnLog", _seat1, _facing1, "Sit", 0f, first, shadow, out _);
            Transform seat = Seat(1, "Archer_OnStump", _seat2, _facing2, "SitBack", 0.37f, secondMat, shadow, out _secondShadow);
            _second = seat;
            ShowSecond(_secondSeated);
            _third = Seat(2, "Archer_Standing", _seat3, _facing3, "Stand", 0.21f, thirdMat, shadow, out _thirdShadow);
            if (_archers[2] != null) _archers[2].AddComponent<ArcherFoldArms>();
            ShowThird(_thirdStanding);
        }

        private Transform Seat(int index, string name, Vector3 at, Vector3 facing, string state, float offset, Material mat, Material shadowMat, out Transform shadow) {
            var seat = new GameObject(name).transform;
            seat.SetParent(_root, false);
            seat.position = at;
            seat.localScale = Vector3.one * _archerScale;
            facing.y = 0f;
            seat.rotation = Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? facing.normalized : Vector3.forward, Vector3.up);
            GameObject model = Instantiate(_archerModel, seat);
            model.name = "Archer";
            _archers[index] = model;
            var grades = model.GetComponent<ArcherGrades>();
            if (grades == null) grades = model.AddComponent<ArcherGrades>();
            grades.SetGrade(_grade);
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) {
                string n = t.name;
                // nobody holds a weapon by the fire
                if (n == "Archer_Bow" || n == "Archer_Crossbow" || n == "Archer_Staff" || n == "Arrow" || n.StartsWith("Bow_") || n.StartsWith("Crossbow_") || n.StartsWith("Staff_"))
                    t.gameObject.SetActive(false);
            }
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true)) {
                var all = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < all.Length; i++) all[i] = mat;
                r.sharedMaterials = all;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (r is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            }
            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = _controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (Application.isPlaying && _controller != null) animator.Play(state, 0, offset);

            // the shadow the fire throws behind the one sitting
            Vector3 away = Flat(at - _fire);
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            shadow = ArcherStaff.Quad(name + "_Shadow", _root, shadowMat, 1f);
            shadow.position = Flat(at) + away * (0.30f * _archerScale) + Vector3.up * 0.006f;
            shadow.rotation = Quaternion.LookRotation(Vector3.down, away);
            shadow.localScale = new Vector3(0.85f, 1.5f, 1f) * _archerScale;
            return seat;
        }

        public void ShowSecond(bool on) {
            _secondSeated = on;
            if (_second != null) _second.gameObject.SetActive(on);
            if (_secondShadow != null) _secondShadow.gameObject.SetActive(on);
        }

        public void ShowThird(bool on) {
            _thirdStanding = on;
            if (_third != null) _third.gameObject.SetActive(on);
            if (_thirdShadow != null) _thirdShadow.gameObject.SetActive(on);
        }

        // ------------------------------------------------------------------ the fire
        private static Gradient Ramp(Color a, Color b, Color c) {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 0.45f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        private ParticleSystem Rising(string name, Transform parent, Material mat, float rate, Vector2 life, Vector2 speed, Vector2 width, Vector2 height,
            float radius, float spread, Gradient colour) {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);       // the cone opens upward
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(width.x, width.y);
            main.startSizeY = new ParticleSystem.MinMaxCurve(height.x, height.y);
            main.startSizeZ = 1f;
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.16f, 0.16f);
            main.startColor = Color.white;
            main.maxParticles = 160;
            var emission = ps.emission;
            emission.rateOverTime = rate;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = spread;
            shape.radius = radius;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = colour;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.22f, 1f), new Keyframe(1f, 0.18f)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.pivot = new Vector3(0f, 0.22f, 0f);                               // a flame stands on the point it is born at
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        private void BuildFire() {
            var fire = new GameObject("Fire").transform;
            fire.SetParent(_root, false);
            fire.position = _fire + Vector3.up * 0.03f;
            Texture2D flame = Tex("T_Menu_Flame");
            Texture2D dot = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            Color hot = new(1f, 0.86f, 0.5f), mid = _fireColor, low = new(0.75f, 0.12f, 0.03f);
            float k = _fireSize;

            Rising("Flames", fire, Glow(flame, Color.white, 0.55f), 20f, new Vector2(0.55f, 0.9f), new Vector2(0.45f, 0.8f) * k,
                new Vector2(0.22f, 0.34f) * k, new Vector2(0.44f, 0.64f) * k, 0.085f * k, 5f, Ramp(mid, mid, low));
            Rising("Flames_Core", fire, Glow(flame, Color.white, 0.7f), 12f, new Vector2(0.4f, 0.65f), new Vector2(0.35f, 0.6f) * k,
                new Vector2(0.13f, 0.20f) * k, new Vector2(0.26f, 0.40f) * k, 0.05f * k, 3f, Ramp(hot, hot, mid));
            ParticleSystem sparks = Rising("Sparks", fire, Glow(dot, Color.white, 2.2f), 8f, new Vector2(1.2f, 2.4f), new Vector2(0.5f, 1.1f) * k,
                new Vector2(0.02f, 0.045f) * k, new Vector2(0.02f, 0.045f) * k, 0.07f * k, 16f, Ramp(hot, mid, low));
            var noise = sparks.noise;
            noise.enabled = true;
            noise.strength = 0.3f;
            noise.frequency = 0.7f;

            _glowMat = Glow(dot, _fireColor, 0.16f);
            _glow = ArcherStaff.Quad("Fire_Glow", fire, _glowMat, 2.0f);
            _glow.localPosition = Vector3.up * (0.2f * k);
            _glow.rotation = _cam.transform.rotation;
            // the light of the fire on the grass around the pit: it flickers, the painting does not
            _groundMat = Glow(dot, _fireColor, 0.14f);
            Transform ground = ArcherStaff.Quad("Fire_OnGrass", fire, _groundMat, 3.4f);
            ground.position = Flat(_fire) + Vector3.up * 0.012f;
            ground.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        }

        // ------------------------------------------------------------------ logo, buttons, settings
        private Item Add(string texture, int group, float anchor, float x, float y, float w, System.Action click = null, int order = 0) {
            Texture2D tex = Tex(texture);
            if (tex != null) tex.wrapMode = TextureWrapMode.Clamp;
            Material m = Picture(tex, Color.white, 4000 + group * 10 + order);
            var item = new Item {
                M = m, Anchor = anchor, X = x, Y = y, W = w, Group = group, Click = click,
                Aspect = tex != null ? (float)tex.width / tex.height : 1f,
                T = ArcherStaff.Quad("Ui_" + texture, _cam.transform, m, 1f),
            };
            _items.Add(item);
            return item;
        }

        private void BuildUi() {
            Item vignette = Add("T_Menu_Vignette", 0, 0.5f, 0f, 0.5f, 4f);
            vignette.Aspect = 4f;                                       // stretched over any screen
            vignette.M.renderQueue = 3990;
            Add("T_Menu_Logo", 0, 0.5f, 0f, _logoY, _logoWidth);

            float x = -_buttonsFromRight;
            // Host Game opens a party (ArcherNet: a room on the server, its code and the invite are in the lobby panel);
            // Find Game asks for a friend's code (the invite link joins by itself)
            Add("T_Menu_Btn_Host", Main, 1f, x, _buttonsTop, _buttonWidth, () => { _screen = Host; ArcherNet.Ensure().Host(); });
            Add("T_Menu_Btn_Find", Main, 1f, x, _buttonsTop - _buttonStep, _buttonWidth, () => ArcherNet.Ensure().ShowJoin(true));
            Add("T_Menu_Btn_Settings", Main, 1f, x, _buttonsTop - _buttonStep * 2f, _buttonWidth, () => _screen = Settings);
            Add("T_Menu_Btn_Quit", Main, 1f, x, _buttonsTop - _buttonStep * 3f, _buttonWidth, Quit);
            Item note = Add("T_Menu_Note_Soon", Main, 1f, x, _buttonsTop - _buttonStep * 3.75f, _buttonWidth * 0.9f);
            note.Shown = () => Time.unscaledTime < _noteUntil;

            // the Host screen: for now the host alone starts the match; the lobby (who sits at the fire) comes here later
            Add("T_Menu_Btn_Start", Host, 1f, x, _buttonsTop, _buttonWidth, StartGame);
            Add("T_Menu_Btn_Back", Host, 1f, x, _buttonsTop - _buttonStep, _buttonWidth, () => { _screen = Main; ArcherNet.Instance?.Leave(); });

            // the settings scroll: rows are where menu_art.py has written "SOUND" and "FULL SCREEN" on it
            const float pw = 0.62f, py = 0.47f;
            Item panel = Add("T_Menu_Panel", Settings, 0.5f, 0f, py, pw);
            float ph = pw / panel.Aspect, top = py + ph * 0.5f, left = -pw * 0.5f;
            for (int i = 0; i < 5; i++) {
                int level = i + 1;
                Item pip = Add("T_Menu_Pip", Settings, 0.5f, left + pw * (0.53f + i * 0.058f), top - ph * 0.43f, 0.036f, () => SetVolume(_volume == level ? level - 1 : level), 1);
                pip.Shown = null;
                _pips.Add(pip);
            }
            float boxX = left + pw * 0.70f, boxY = top - ph * 0.58f;
            Add("T_Menu_Box", Settings, 0.5f, boxX, boxY, 0.05f, ToggleFullScreen, 1);
            Item tick = Add("T_Menu_Tick", Settings, 0.5f, boxX + 0.004f, boxY + 0.004f, 0.05f, null, 2);
            tick.Shown = () => _full;
            // GRAPHICS (menu_gfx.py wrote it at row 0.67) and below it LOW / MEDIUM / HIGH, the chosen one in full ink
            float px = pw / 820f, gx = left + pw * 0.25f - 10f * px;   // the words' pictures have 10 px of margin
            string[] names = { "Low", "Medium", "High" };
            for (int i = 0; i < names.Length; i++) {
                int level = i;
                Texture2D t = Tex("T_Menu_Gfx_" + names[i]);
                float w = (t != null ? t.width : 120f) * px;
                Item opt = Add("T_Menu_Gfx_" + names[i], Settings, 0.5f, gx + w * 0.5f, top - ph * 0.745f, w, () => ArcherGraphics.Set(level), 1);
                _gfx.Add(opt);
                gx += w + 14f * px;
            }
            Add("T_Menu_Btn_Back", Settings, 0.5f, 0f, top - ph * 0.86f, 0.24f, () => _screen = Main, 1);
        }

        private readonly List<Item> _gfx = new();

        /// for the menu preview: the settings scroll instead of the main buttons
        public void ShowSettings(bool on) => _screen = on ? Settings : Main;

        private readonly List<Item> _pips = new();

        private void SetVolume(int level) {
            _volume = Mathf.Clamp(level, 0, 5);
            AudioListener.volume = _volume / 5f;
            PlayerPrefs.SetInt("ArcherMenu.Volume", _volume);
        }

        private void ToggleFullScreen() {
            _full = !_full;
            Screen.fullScreen = _full;
        }

        /// Start Game on the Host screen: the host starts the match
        private void StartGame() {
            if (_starting)
                return;
            if (!Application.CanStreamedLevelBeLoaded(_gameScene)) {
                Debug.LogWarning("[ArcherMenu] scene " + _gameScene + " is not in Build Settings (Tools/Rigulite Archer/Rebuild Menu Scene adds it)");
                return;
            }
            _starting = true;
            if (ArcherNet.IsHost) ArcherNet.Instance.StartMatch();   // the friend's game starts with this one
            else {
                ArcherNet.Instance?.Leave();
                SceneManager.LoadScene(_gameScene);
            }
        }

        private static void Quit() {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ every frame
        private void Update() {
            if (Input.GetKeyDown(_secondKey)) ShowSecond(!_secondSeated);
            if (Input.GetKeyDown(_thirdKey)) ShowThird(!_thirdStanding);
            // in a party the fire has as many archers as there are players
            if (ArcherNet.Mode != ArcherNet.Role.None) {
                int players = ArcherNet.PlayerCount;
                if ((players >= 2) != _secondSeated) ShowSecond(players >= 2);
                if ((players >= 3) != _thirdStanding) ShowThird(players >= 3);
            }
            if (_screen != Main && Input.GetKeyDown(KeyCode.Escape)) _screen = Main;
            Vector2 mouse = new(Input.mousePosition.x / Mathf.Max(1, Screen.width), Input.mousePosition.y / Mathf.Max(1, Screen.height));
            Tick(Time.time, mouse, Time.unscaledDeltaTime);

            Item over = null;
            for (int i = _items.Count - 1; i >= 0 && over == null; i--) {
                Item it = _items[i];
                if (it.Click != null && Visible(it) && it.Pixels.Contains(Input.mousePosition)) over = it;
            }
            _over = over;
            if (over != null && Input.GetMouseButtonDown(0)) {
                ArcherAudio.PlayUi("ui_pick", 0.7f);
                over.Click();
            }
        }

        private bool Visible(Item it) =>
            (it.Group == 0 || it.Group == _screen) && (it.Shown == null || it.Shown());

        /// One frame of the menu: the flicker, the parallax, the layout. mouse: 0..1 across the screen.
        public void Tick(float time, Vector2 mouse, float dt) {
            if (_cam == null)
                return;
            // the fire: one flicker for the light on the grass, on the archers and for the glow
            float f = 1f + _flicker * (0.55f * Mathf.Sin(time * 11.3f) + 0.3f * Mathf.Sin(time * 23.7f + 1.3f)
                + 0.6f * (Mathf.PerlinNoise(time * 3.1f, 0.37f) - 0.5f));
            Shader.SetGlobalVector(FireId, new Vector4(_fire.x, _fire.y + 0.35f, _fire.z, f));
            if (_glowMat != null) {
                _glowMat.SetFloat(IntensityId, 0.16f * f * f);
                _glow.localScale = Vector3.one * (2.0f * (0.94f + 0.06f * f));
            }
            if (_groundMat != null) _groundMat.SetFloat(IntensityId, 0.14f * f * f);

            // the sky and the forest shift behind the clearing: against the mouse, and slowly by itself
            Vector2 target = new(Mathf.Clamp01(mouse.x) * 2f - 1f, Mathf.Clamp01(mouse.y) * 2f - 1f);
            _mouse = dt > 0f ? Vector2.Lerp(_mouse, target, 1f - Mathf.Exp(-dt * 4f)) : target;
            float drift = Mathf.Sin(time * 0.11f);
            foreach (Layer l in _layers) {
                float dx = (-_mouse.x * _parallax + drift * _drift) * l.Move * l.Height;
                float dy = -_mouse.y * _parallax * 0.35f * l.Move * l.Height;
                l.T.localPosition = l.Base + new Vector3(dx, dy, 0f);
            }

            // pictures in front of the camera, sized from the screen height
            float w = _cam.pixelWidth, h = _cam.pixelHeight;
            const float depth = 0.6f;
            float perPixel = FrustumHeight(depth) / h;
            for (int i = 0; i < _pips.Count; i++) _pips[i].Alpha = i < _volume ? 1f : 0.22f;
            for (int i = 0; i < _gfx.Count; i++) _gfx[i].Alpha = i == ArcherGraphics.Level ? 1f : 0.45f;
            foreach (Item it in _items) {
                bool shown = Visible(it);
                if (it.T.gameObject.activeSelf != shown) it.T.gameObject.SetActive(shown);
                if (!shown) continue;
                float pw = it.W * h, ph = pw / it.Aspect;
                var centre = new Vector2(it.Anchor * w + it.X * h, it.Y * h);
                it.Pixels = new Rect(centre.x - pw * 0.47f, centre.y - ph * 0.42f, pw * 0.94f, ph * 0.84f);
                it.Hover = Mathf.MoveTowards(it.Hover, it == _over ? 1f : 0f, dt * 9f);
                float grow = 1f + 0.06f * it.Hover;
                it.T.localPosition = new Vector3((centre.x - w * 0.5f) * perPixel, (centre.y - h * 0.5f) * perPixel, depth);
                it.T.localScale = new Vector3(pw * perPixel * grow, ph * perPixel * grow, 1f);
                float light = 1f + 0.22f * it.Hover;
                it.M.SetColor(ColorId, new Color(light, light, light, it.Alpha));
            }
        }

        private void OnDestroy() {
            foreach (Material m in _mats)
                if (m != null) {
                    if (Application.isPlaying) Destroy(m);
                    else DestroyImmediate(m);
                }
        }
    }
}
