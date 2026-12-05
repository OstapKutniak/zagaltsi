using UnityEngine;

namespace Art.RiguliteArcher {
    /// The hint in the corner ("K - Controls") and the scroll it opens: K unrolls a parchment with every hotkey,
    /// and the game stands still while it is open (Time.timeScale = 0; everything here runs on unscaled time).
    /// Other scripts ask IsOpen before they read keys or the mouse.
    [DefaultExecutionOrder(-60)]
    public class ArcherControlsScroll : MonoBehaviour {
        /// True while the scroll is open: the game is paused and input belongs to the scroll.
        public static bool IsOpen { get; private set; }

        [SerializeField] private KeyCode _key = KeyCode.K;
        [SerializeField] private float _openTime = 0.5f;
        [SerializeField] private float _closeTime = 0.22f;
        [SerializeField] private float _scale = 1f;
        [SerializeField] private Color _ink = new(0.24f, 0.145f, 0.075f);
        [SerializeField] private Color _capText = new(1f, 0.95f, 0.84f);

        private struct Row {
            public string[] Keys;
            public string Action;
            public Row(string action, params string[] keys) { Keys = keys; Action = action; }
        }

        private static readonly Row[] Left = {
            new("Run", "W", "A", "S", "D"),
            new("Jump", "Space"),
            new("Roll", "L Alt"),
            new("Dash", "L Shift"),
            new("Turn the camera", "Q", "E"),
            new("Zoom", "Wheel"),
            new("Close the scroll", "K"),
        };
        private static readonly Row[] Right = {
            new("Shoot / cast", "LMB", "F"),
            new("Bow / crossbow / staff (from level 1)", "1", "2", "3"),
            new("Shockwave (staff)", "Z"),
            new("Rune blast (staff)", "X"),
            new("Cancel the aim", "RMB", "Esc"),
            new("Emote wheel", "G"),
            new("Revive a fallen friend (next to him)", "R"),
        };
        private static readonly Row[] TestLeft = {
            new("Take a hit", "H"),
        };
        private static readonly Row[] TestRight = {
            new("Level up", "L"),
            new("Second player's colours", "P"),
        };

        [System.NonSerialized] private ArcherController _ctrl;
        [System.NonSerialized] private bool _init, _open;
        [System.NonSerialized] private float _unroll;          // 0 rolled up .. 1 open
        [System.NonSerialized] private float _scaleBefore = 1f;
        [System.NonSerialized] private Texture2D _paper, _roller, _cap;
        [System.NonSerialized] private GUIStyle _title, _head, _action, _capStyle, _hint, _foot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => IsOpen = false;

        private void Update() {
            if (!_init) {
                _init = true;
                _ctrl = GetComponent<ArcherController>();
                _paper = Resources.Load<Texture2D>("ArcherUi/T_Scroll_Paper");
                _roller = Resources.Load<Texture2D>("ArcherUi/T_Scroll_Roller");
                _cap = Resources.Load<Texture2D>("ArcherUi/T_Scroll_Key");
                // a pause left behind by a script reload or by a Play session that ended with the scroll open
                if (Time.timeScale == 0f) Time.timeScale = 1f;
                AudioListener.pause = false;
                IsOpen = false;
            }
            bool cinematic = _ctrl != null && _ctrl.InputOverride.HasValue;
            if (_open) {
                if (cinematic || Input.GetKeyDown(_key) || Input.GetKeyDown(KeyCode.Escape)) Close();
            } else if (!cinematic && Input.GetKeyDown(_key)) {
                Open();
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _unroll = Mathf.MoveTowards(_unroll, _open ? 1f : 0f, dt / Mathf.Max(0.01f, _open ? _openTime : _closeTime));
        }

        private void Open() {
            if (_open) return;
            _open = true;
            IsOpen = true;
            _scaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            ArcherAudio.PlayUi("scroll_open");
            AudioListener.pause = true;   // the game's sounds stop where they are; the scroll's own are still heard
        }

        private void Close(bool sound = true) {
            if (!_open) return;
            _open = false;
            IsOpen = false;
            Time.timeScale = _scaleBefore;
            AudioListener.pause = false;
            if (sound) ArcherAudio.PlayUi("scroll_close");
        }

        private void OnDisable() => Close(false);

        private void OnApplicationQuit() => Close();

        // ------------------------------------------------------------------ drawing
        private void OnGUI() {
            if (Event.current.type != EventType.Repaint || (_ctrl != null && _ctrl.InputOverride.HasValue))
                return;
            GUI.depth = -100;   // over the other HUD
            Rect vis = ArcherScreen.Visible;   // the Game view may be zoomed in and crop the screen edge
            float s = Mathf.Max(0.6f, Screen.height / 1080f) * _scale;
            if (_title == null) {
                _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false, wordWrap = false };
                _head = new GUIStyle(_title) { alignment = TextAnchor.MiddleLeft };
                _action = new GUIStyle(_title) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Normal };
                _capStyle = new GUIStyle(_title);
                _hint = new GUIStyle(_title) { alignment = TextAnchor.MiddleLeft };
                _foot = new GUIStyle(_title) { fontStyle = FontStyle.Italic };
            }
            Color old = GUI.color;
            GUI.color = Color.white;

            // the hint in the corner, gone while the scroll is out
            float hintAlpha = 1f - Mathf.Clamp01(_unroll * 3f);
            if (hintAlpha > 0.01f) {
                _hint.fontSize = Mathf.RoundToInt(16f * s);
                var r = new Rect(vis.x + 14f * s, vis.y + 10f * s, 300f * s, 24f * s);
                float o = Mathf.Max(1f, 1.5f * s);
                _hint.normal.textColor = new Color(0f, 0f, 0f, 0.8f * hintAlpha);
                for (int i = 0; i < 4; i++)
                    GUI.Label(new Rect(r.x + (i < 2 ? -o : o), r.y + (i % 2 == 0 ? -o : o), r.width, r.height), "K - Controls", _hint);
                _hint.normal.textColor = new Color(1f, 0.95f, 0.84f, hintAlpha);
                GUI.Label(r, "K - Controls", _hint);
            }
            if (_unroll <= 0.001f) {
                GUI.color = old;
                return;
            }

            // the sheet opens from the middle: fast at first, settling at the end
            float e = 1f - Mathf.Pow(1f - _unroll, 3f);
            float appear = Mathf.Clamp01(_unroll * 10f);
            const float PaperW = 760f, PaperH = 540f;
            s *= Mathf.Min(1f, vis.height / (690f * s), vis.width / (980f * s));
            float pw = PaperW * s, ph = PaperH * s, h = ph * e;
            float cx = vis.center.x, cy = vis.center.y;

            GUI.color = new Color(0f, 0f, 0f, 0.6f * e);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);

            var sheet = new Rect(cx - pw * 0.5f, cy - h * 0.5f, pw, h);
            GUI.color = new Color(1f, 1f, 1f, appear);
            if (_paper != null) {
                GUI.DrawTextureWithTexCoords(sheet, _paper, new Rect(0f, 0.5f - 0.5f * e, 1f, e), true);
            } else {
                GUI.color = new Color(0.9f, 0.81f, 0.63f, appear);
                GUI.DrawTexture(sheet, Texture2D.whiteTexture);
            }

            // what is written, cut by the sheet's opening
            GUI.color = Color.white;
            GUI.BeginGroup(sheet);
            Content(pw, -(ph - h) * 0.5f, s);
            GUI.EndGroup();

            // the rollers: one closed scroll at first, they part and get thinner as the sheet unwinds
            if (_roller != null) {
                float rw = pw * 1.22f;
                float rh = rw * _roller.height / _roller.width * Mathf.Lerp(1.4f, 1f, e);
                GUI.color = new Color(1f, 1f, 1f, appear);
                GUI.DrawTexture(new Rect(cx - rw * 0.5f, sheet.y - rh * 0.5f, rw, rh), _roller, ScaleMode.StretchToFill, true);
                GUI.DrawTexture(new Rect(cx - rw * 0.5f, sheet.yMax - rh * 0.5f, rw, rh), _roller, ScaleMode.StretchToFill, true);
            }
            GUI.color = old;
        }

        /// Everything on the sheet, in the sheet's own space (0..w across; y from its top edge when fully open).
        private void Content(float w, float top, float s) {
            Color ink = _ink;
            _title.fontSize = Mathf.RoundToInt(32f * s);
            _title.normal.textColor = ink;
            GUI.Label(new Rect(0f, top + 34f * s, w, 44f * s), "Controls", _title);
            // a rule under the title, thinner towards the ends
            GUI.color = new Color(ink.r, ink.g, ink.b, 0.55f);
            GUI.DrawTexture(new Rect(w * 0.5f - 150f * s, top + 84f * s, 300f * s, Mathf.Max(1f, 1.5f * s)), Texture2D.whiteTexture);
            GUI.color = new Color(ink.r, ink.g, ink.b, 0.8f);
            GUI.DrawTexture(new Rect(w * 0.5f - 60f * s, top + 83f * s, 120f * s, Mathf.Max(2f, 3f * s)), Texture2D.whiteTexture);
            GUI.color = Color.white;

            Column(Left, "MOVING AND CAMERA", 62f * s, top + 104f * s, 152f * s, s);
            Column(Right, "FIGHTING", 408f * s, top + 104f * s, 112f * s, s);
            Column(TestLeft, "FOR TESTING", 62f * s, top + 372f * s, 152f * s, s);
            Column(TestRight, "", 408f * s, top + 372f * s, 112f * s, s);

            _foot.fontSize = Mathf.RoundToInt(13f * s);
            _foot.normal.textColor = new Color(ink.r, ink.g, ink.b, 0.7f);
            GUI.Label(new Rect(0f, top + 480f * s, w, 22f * s), "Defeat 5, then 10, then 15 enemies for levels 1, 2 and 3  ·  the game is paused while the scroll is open", _foot);
        }

        private void Column(Row[] rows, string title, float x, float y, float keysWidth, float s) {
            Color ink = _ink;
            _head.fontSize = Mathf.RoundToInt(12f * s);
            _head.normal.textColor = new Color(ink.r, ink.g, ink.b, 0.62f);
            GUI.Label(new Rect(x, y, 300f * s, 20f * s), title, _head);
            y += 28f * s;
            float capH = 27f * s, gap = 5f * s;
            _capStyle.fontSize = Mathf.RoundToInt(14f * s);
            _action.fontSize = Mathf.RoundToInt(16f * s);
            _action.normal.textColor = ink;
            foreach (Row row in rows) {
                float kx = x;
                foreach (string key in row.Keys) {
                    float kw = Mathf.Max(capH, _capStyle.CalcSize(new GUIContent(key)).x + 16f * s);
                    Cap(new Rect(kx, y, kw, capH), key);
                    kx += kw + gap;
                }
                GUI.Label(new Rect(x + keysWidth, y, 320f * s, capH), row.Action, _action);
                y += 34f * s;
            }
        }

        /// a key cap: the plate cut in three across (ends keep their shape, the middle stretches)
        private void Cap(Rect r, string key) {
            if (_cap != null) {
                const float end = 20f / 64f;
                float ew = Mathf.Min(r.height * end, r.width * 0.5f);
                GUI.DrawTextureWithTexCoords(new Rect(r.x, r.y, ew, r.height), _cap, new Rect(0f, 0f, end, 1f), true);
                GUI.DrawTextureWithTexCoords(new Rect(r.xMax - ew, r.y, ew, r.height), _cap, new Rect(1f - end, 0f, end, 1f), true);
                if (r.width - ew * 2f > 0.5f)
                    GUI.DrawTextureWithTexCoords(new Rect(r.x + ew, r.y, r.width - ew * 2f, r.height), _cap, new Rect(end, 0f, 1f - end * 2f, 1f), true);
            } else {
                GUI.color = new Color(0.3f, 0.19f, 0.11f, 1f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            _capStyle.normal.textColor = _capText;
            GUI.Label(r, key, _capStyle);
        }
    }
}
