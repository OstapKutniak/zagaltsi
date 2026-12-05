using System.Collections.Generic;
using UnityEngine;

namespace Art.RiguliteArcher {
    /// Shaders compiled before they are needed. A browser (WebGL) compiles a shader the first time something is drawn
    /// with it, and on Windows that takes a tenth of a second or more per shader. The game stalled whenever a new thing
    /// showed up: the next room, a kind of enemy not seen yet, a level-up flash. And every shader comes twice: once
    /// as it is drawn with only the sun, once with a point light about (an open gate glows, the staff's crystal,
    /// the archer's gem): the first point light of a run made everything on screen compile again.
    ///
    /// At the start of a run (ArcherDungeon) every material that is loaded (the kit, the enemies, the archer, the
    /// effects), plus one material for every RiguliteArcher shader that only scripts use, is drawn with the game's own
    /// camera, its light and its shadows: a few per frame, first with the sun alone, then with a faint point light.
    /// In a browser GPU instancing is switched off for every material: an instanced draw is a shader of its own, and
    /// there it is even compiled anew for every size of batch (two pieces, a room's shadow pass of 256...), so the
    /// rooms kept compiling on entering (measured in Chrome on D3D11: 0.5-1 s a program). The SRP batcher draws the
    /// repeated pieces cheaply anyway, and in a browser the game is held back by pixels, not by the number of draws.
    /// The draws go under the floor in the camera's view (the floor hides them). Meanwhile the game stands still
    /// (time scale 0) under a "preparing" screen with a bar, so the wait reads as loading, not as a frozen game.
    public class ArcherPrewarm : MonoBehaviour {
        private const int PerFrame = 6;

        /// true while the shaders are being prepared (the game stands still)
        public static bool Running { get; private set; }

        private readonly List<Material> _mats = new();
        private readonly List<Material> _made = new();
        private readonly List<Mesh> _meshes = new();
        private const int MeshesPerFrame = 40;
        private Mesh _mesh;
        private Camera _cam;
        private Light _light;
        private int _next, _total;
        private Texture2D _white;
        private GUIStyle _style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Running = false;

        public static void Run(GameObject host, Camera cam) {
            if (cam == null || host.GetComponent<ArcherPrewarm>() != null) return;
            host.AddComponent<ArcherPrewarm>()._cam = cam;
        }

        private void Start() {
            var used = new HashSet<Shader>();
            foreach (Material m in Resources.FindObjectsOfTypeAll<Material>()) {
                if (m == null || m.shader == null || !Wanted(m.shader)) continue;
                if (Application.platform == RuntimePlatform.WebGLPlayer) m.enableInstancing = false;
                _mats.Add(m);
                used.Add(m.shader);
            }
            // shaders whose materials are made by scripts (glows, the fog of war, the ground with holes)
            foreach (Shader s in Resources.FindObjectsOfTypeAll<Shader>()) {
                if (s == null || used.Contains(s) || !s.name.StartsWith("RiguliteArcher/") || !s.isSupported) continue;
                var m = new Material(s) { name = "ArcherPrewarm " + s.name, hideFlags = HideFlags.HideAndDontSave };
                _made.Add(m);
                _mats.Add(m);
            }
            _mesh = new Mesh { name = "ArcherPrewarm", hideFlags = HideFlags.HideAndDontSave };
            _mesh.SetVertices(new List<Vector3> { new(-0.05f, 0f, 0f), new(0.05f, 0f, 0f), new(0f, 0.1f, 0f) });
            _mesh.SetNormals(new List<Vector3> { Vector3.back, Vector3.back, Vector3.back });
            _mesh.SetUVs(0, new List<Vector2> { Vector2.zero, Vector2.right, Vector2.up });
            _mesh.SetColors(new List<Color> { Color.white, Color.white, Color.white });
            _mesh.SetTangents(new List<Vector4> { new(1, 0, 0, 1), new(1, 0, 0, 1), new(1, 0, 0, 1) });
            _mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one);

            // the faint point light of the second pass (no shadows, like every point light of the game)
            var lg = new GameObject("ArcherPrewarm Light");
            lg.transform.SetParent(transform, false);
            _light = lg.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.shadows = LightShadows.None;
            _light.range = 4f;
            _light.intensity = 0.02f;
            _light.enabled = false;

            // every loaded mesh drawn once too (a browser may send a mesh to the graphics card only when it is first drawn)
            foreach (Mesh m in Resources.FindObjectsOfTypeAll<Mesh>())
                if (m != null && m.vertexCount > 0 && m.subMeshCount > 0) _meshes.Add(m);
            _total = _mats.Count * 2 + _meshes.Count;
            Running = true;
            Time.timeScale = 0f;
            Debug.Log($"[Perf] prewarm: {_mats.Count} materials, twice; {_meshes.Count} meshes");
        }

        private static bool Wanted(Shader s) {
            string n = s.name;
            return !n.StartsWith("Hidden/") && !n.StartsWith("UI/") && !n.StartsWith("GUI/") && !n.Contains("InternalErrorShader")
                && s.isSupported;
        }

        private void Update() {
            if (_cam == null || _next >= _total) { Finish(); return; }
            // under the floor, along the camera's view (the camera looks down at the archer): in view, hidden
            Transform c = _cam.transform;
            Vector3 at = c.position + c.forward * 12f + Vector3.down * 3f;
            Quaternion face = Quaternion.LookRotation(-c.forward);
            if (_next >= _mats.Count * 2) {
                // the meshes, with the first material (already compiled), lit
                _light.enabled = true;
                using (ArcherPerf.Scope("Prewarm meshes")) {
                    Material mat = _mats.Count > 0 ? _mats[0] : null;
                    for (int n = 0; n < MeshesPerFrame && _next < _total; n++, _next++) {
                        Mesh mesh = _meshes[_next - _mats.Count * 2];
                        if (mesh == null || mat == null) continue;
                        var mx = Matrix4x4.TRS(at, face, Vector3.one * 0.01f);
                        for (int sub = 0; sub < mesh.subMeshCount; sub++) Graphics.DrawMesh(mesh, mx, mat, 0, _cam, sub, null, false, false);
                    }
                }
                return;
            }
            bool lit = _next >= _mats.Count;
            _light.enabled = lit;
            _light.transform.position = at + Vector3.up * 0.5f;
            using (ArcherPerf.Scope("Prewarm")) {
                for (int n = 0; n < PerFrame && _next < _total && (_next >= _mats.Count) == lit; n++, _next++) {
                    Material m = _mats[_next % _mats.Count];
                    if (m == null) continue;
                    var matrix = Matrix4x4.TRS(at + c.right * ((_next % 12) - 6) * 0.12f, face, Vector3.one);
                    Graphics.DrawMesh(_mesh, matrix, m, 0, _cam, 0, null, true, true);
                }
            }
        }

        private void Finish() {
            if (!Running) return;
            Running = false;
            if (Time.timeScale == 0f && !ArcherControlsScroll.IsOpen) Time.timeScale = 1f;
            Destroy(this);
        }

        private void OnGUI() {
            if (!Running || Event.current.type != EventType.Repaint) return;
            if (_white == null) { _white = Texture2D.whiteTexture; }
            float s = Screen.height / 1080f;
            GUI.color = new Color(0.03f, 0.06f, 0.05f, 0.94f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _white);
            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _style.fontSize = Mathf.Max(14, Mathf.RoundToInt(34 * s));
            _style.normal.textColor = new Color(0.85f, 0.95f, 0.85f);
            GUI.color = Color.white;
            float k = _total > 0 ? _next / (float)_total : 1f;
            GUI.Label(new Rect(0, Screen.height * 0.45f - 30 * s, Screen.width, 60 * s), "Preparing the dungeon...", _style);
            float w = Mathf.Min(Screen.width * 0.6f, 520 * s), h = Mathf.Max(6f, 10 * s);
            var bar = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.45f + 40 * s, w, h);
            GUI.color = new Color(1f, 1f, 1f, 0.15f);
            GUI.DrawTexture(bar, _white);
            GUI.color = new Color(0.45f, 0.9f, 0.55f, 1f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * k, bar.height), _white);
            GUI.color = Color.white;
        }

        private void OnDestroy() {
            if (Running) { Running = false; if (Time.timeScale == 0f) Time.timeScale = 1f; }
            foreach (Material m in _made) if (m != null) Destroy(m);
            if (_mesh != null) Destroy(_mesh);
            if (_light != null) Destroy(_light.gameObject);
        }
    }
}
