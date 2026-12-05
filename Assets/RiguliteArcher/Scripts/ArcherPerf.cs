using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Art.RiguliteArcher {
    /// Where the time goes, in a build too (the WebGL build has no profiler).
    /// - Code wraps a piece of work: `using (ArcherPerf.Scope("Room build")) { ... }`.
    /// - A frame longer than 50 ms is logged ("[Perf] hitch ...") with the pieces of work in it and in the frame
    ///   before (a stall shows in the frame after the work that caused it, e.g. a shader compiled on first draw).
    /// - F3 shows frames per second, the average and the worst frame of the last two seconds.
    [DefaultExecutionOrder(10000)]
    public class ArcherPerf : MonoBehaviour {
        public readonly struct Timer : System.IDisposable {
            private readonly string _label;
            private readonly long _start;
            public Timer(string label) { _label = label; _start = Stopwatch.GetTimestamp(); }
            public void Dispose() => Add(_label, (Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency);
        }

        public static Timer Scope(string label) => new(label);

        private static readonly Dictionary<string, double> s_now = new(), s_before = new();
        // where a frame's time went: scripts (first Update .. last LateUpdate, animators included), physics (last
        // FixedUpdate .. first Update), and the rest (rendering, garbage collection, the browser)
        private static long s_frameStart, s_fixedEnd, s_lastLate;
        private static double s_physics;
        private static int s_gcBefore;

        [DefaultExecutionOrder(-10000)]
        private class First : MonoBehaviour {
            private void Update() {
                long now = Stopwatch.GetTimestamp();
                s_physics = s_fixedEnd > s_lastLate ? (now - s_fixedEnd) * 1000.0 / Stopwatch.Frequency : 0.0;
                s_frameStart = now;
            }
        }

        [DefaultExecutionOrder(10000)]
        private class LastFixed : MonoBehaviour {
            private void FixedUpdate() => s_fixedEnd = Stopwatch.GetTimestamp();
        }
        private static ArcherPerf s_instance;
        private static bool s_show;

        private readonly Queue<(float at, float ms)> _frames = new();
        private GUIStyle _style;
        private string _text = "";
        private float _textAt;
        private static string s_gpu;

        public static void Add(string label, double ms) {
            s_now.TryGetValue(label, out double have);
            s_now[label] = have + ms;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create() {
            if (s_instance != null) return;
            var go = new GameObject("ArcherPerf");
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<ArcherPerf>();
            go.AddComponent<First>();
            go.AddComponent<LastFixed>();
            // a local build with "shaderlog" in its address writes every shader variant sent to the graphics card
            if (ArcherNet.LocalBuild && (Application.absoluteURL ?? "").Contains("shaderlog"))
                UnityEngine.Rendering.GraphicsSettings.logWhenShaderIsCompiled = true;
        }

        /// the graphics card, short: "ANGLE (Intel, Intel(R) UHD Graphics (0x..) Direct3D11 ...)" -> "Intel(R) UHD Graphics"
        private static string Gpu() {
            string n = SystemInfo.graphicsDeviceName ?? "";
            int comma = n.IndexOf(", ");
            if (n.StartsWith("ANGLE (") && comma > 0) n = n.Substring(comma + 2);
            foreach (string cut in new[] { " (0x", " Direct3D", " OpenGL", " Vulkan", ", " }) {
                int i = n.IndexOf(cut);
                if (i > 0) n = n.Substring(0, i);
            }
            return n;
        }

        private void LateUpdate() {
            float ms = Time.unscaledDeltaTime * 1000f;
            float now = Time.unscaledTime;
            long stamp = Stopwatch.GetTimestamp();
            double scripts = s_frameStart != 0 ? (stamp - s_frameStart) * 1000.0 / Stopwatch.Frequency : 0.0;
            int gc = System.GC.CollectionCount(0);
            if (ms > 50f && Time.frameCount > 5)
                Debug.Log($"[Perf] hitch {ms:0} ms (frame {Time.frameCount}): scripts {scripts:0} physics {s_physics:0} gc {gc - s_gcBefore} "
                    + $"heap {System.GC.GetTotalMemory(false) / 1048576} MB | now {List(s_now)} | before {List(s_before)}");
            s_gcBefore = gc;
            s_lastLate = stamp;
            s_before.Clear();
            foreach (var kv in s_now) s_before[kv.Key] = kv.Value;
            s_now.Clear();

            _frames.Enqueue((now, ms));
            while (_frames.Count > 0 && now - _frames.Peek().at > 2f) _frames.Dequeue();
            if (Input.GetKeyDown(KeyCode.F3)) s_show = !s_show;
            if (s_show && now - _textAt > 0.25f) {
                _textAt = now;
                float sum = 0f, worst = 0f;
                foreach (var f in _frames) { sum += f.ms; worst = Mathf.Max(worst, f.ms); }
                float avg = sum / Mathf.Max(1, _frames.Count);
                _text = $"{1000f / Mathf.Max(avg, 0.01f):0} fps   avg {avg:0.0} ms   worst {worst:0} ms   {Screen.width}x{Screen.height}   {ArcherGraphics.Name}   {s_gpu ??= Gpu()}";
            }
        }

        private static string List(Dictionary<string, double> d) {
            if (d.Count == 0) return "-";
            var sb = new StringBuilder();
            foreach (var kv in d) {
                if (kv.Value < 0.5) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(kv.Key).Append(' ').Append(kv.Value.ToString("0.0"));
            }
            return sb.Length > 0 ? sb.ToString() : "-";
        }

        private void OnGUI() {
            if (!s_show || Event.current.type != EventType.Repaint) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            _style.fontSize = Mathf.Max(12, Screen.height / 50);
            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(11, 31, 1200, 40), _text, _style);
            _style.normal.textColor = Color.yellow;
            GUI.Label(new Rect(10, 30, 1200, 40), _text, _style);
        }
    }
}
