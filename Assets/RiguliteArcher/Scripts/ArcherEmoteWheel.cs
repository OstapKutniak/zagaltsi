using System.Collections.Generic;
using UnityEngine;

namespace Art.RiguliteArcher {
    /// Emote wheel on G, drawn with IMGUI (no canvas or prefab to set up): round pictograms with captions in a ring
    /// around the character.
    ///  - hold G, move the mouse toward an emote, release G: it plays;
    ///  - or tap G: the wheel stays open, click an emote (G / Esc / right click / a click in the middle closes it).
    /// The controller plays the emote and puts the weapon away for as long as it runs; moving, jumping, rolling,
    /// shooting or getting hit ends it. Added by ArcherController at runtime.
    [DefaultExecutionOrder(-50)]   // before the controller: a click on the wheel must not also shoot
    public class ArcherEmoteWheel : MonoBehaviour {
        [SerializeField] private KeyCode _key = KeyCode.G;
        [Tooltip("Ring radius as a fraction of the visible screen height, and its limits in pixels")]
        [SerializeField] private float _radius = 0.2f;
        [SerializeField] private Vector2 _radiusPixels = new(105f, 230f);
        [Tooltip("Pictogram size as a fraction of the ring radius")]
        [SerializeField] private float _iconSize = 0.62f;
        [Tooltip("Mouse closer to the centre than this part of the radius picks nothing")]
        [SerializeField] private float _deadZone = 0.38f;
        [Tooltip("G released sooner than this with nothing picked: the wheel stays open for a click")]
        [SerializeField] private float _tapTime = 0.22f;
        [SerializeField] private float _openTime = 0.14f;
        [Tooltip("Height above the feet the wheel is centred on, metres")]
        [SerializeField] private float _centreHeight = 0.5f;

        private class Emote {
            public string Label, State, IconName;
            public float Length;
            public bool Loop, Available;
            public Texture2D Icon;
            public float Hover;
        }

        [System.NonSerialized] private ArcherController _ctrl;
        [System.NonSerialized] private Animator _animator;
        [System.NonSerialized] private Camera _cam;
        [System.NonSerialized] private List<Emote> _emotes;
        [System.NonSerialized] private bool _open, _sticky, _centreValid;
        [System.NonSerialized] private float _openedAt, _k, _ring;
        [System.NonSerialized] private int _selected = -1, _closedFrame = -1;
        [System.NonSerialized] private Vector2 _centre;
        [System.NonSerialized] private Texture2D _glow, _band, _disc;
        [System.NonSerialized] private GUIStyle _label;

        public bool IsOpen => _open;
        /// a left click this frame belongs to the wheel (it is open, or this very click closed it)
        public bool BlocksClick => _open || _closedFrame == Time.frameCount;

        private void EnsureEmotes() {
            if (_emotes != null)
                return;
            _emotes = new List<Emote> {
                new() { Label = "/facepalm", State = "EmoteFacepalm", IconName = "T_Emote_Facepalm", Length = 54f / 30f },
                new() { Label = "/angry", State = "EmoteAngry", IconName = "T_Emote_Angry", Length = 46f / 30f },
                new() { Label = "/dance", State = "EmoteDance", IconName = "T_Emote_Dance", Length = 168f / 30f, Loop = true },
            };
            foreach (Emote e in _emotes)
                e.Icon = Resources.Load<Texture2D>("ArcherEmotes/" + e.IconName);
        }

        private void Open() {
            EnsureEmotes();
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            foreach (Emote e in _emotes)
                e.Available = _animator != null && _animator.HasState(0, Animator.StringToHash(e.State));
            _open = true;
            _sticky = false;
            _centreValid = false;
            _selected = -1;
            _openedAt = Time.unscaledTime;
            ArcherAudio.Play("ui_open");
        }

        private void Close() {
            if (!_open)
                return;
            _open = false;
            _closedFrame = Time.frameCount;
        }

        private void Choose(int i) {
            if (i >= 0 && i < _emotes.Count && _emotes[i].Available && _ctrl != null) {
                Emote e = _emotes[i];
                if (_ctrl.PlayEmote(e.State, e.Length, e.Loop)) ArcherAudio.Play("ui_pick");
            }
            Close();
        }

        private static Vector2 Direction(int i, int count) {
            float a = (-90f + i * 360f / count) * Mathf.Deg2Rad;   // the first one on top, then clockwise (GUI y points down)
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }

        private int Pick() {
            if (!_centreValid)
                return -1;
            Vector3 m = Input.mousePosition;
            Vector2 v = new Vector2(m.x, Screen.height - m.y) - _centre;
            if (v.magnitude < _ring * _deadZone)
                return -1;
            v.Normalize();
            int best = -1;
            float bestDot = -2f;
            for (int i = 0; i < _emotes.Count; i++) {
                float d = Vector2.Dot(v, Direction(i, _emotes.Count));
                if (d > bestDot) { bestDot = d; best = i; }
            }
            return best;
        }

        private void Update() {
            if (_ctrl == null) {
                _ctrl = GetComponent<ArcherController>();
                if (_ctrl == null) return;
            }
            float dt = Time.unscaledDeltaTime;
            if (_ctrl.InputOverride.HasValue || ArcherControlsScroll.IsOpen) {
                Close();
            } else if (!_open) {
                if (Input.GetKeyDown(_key) && !_ctrl.IsDead) Open();
            } else {
                _selected = Pick();
                if (_ctrl.IsDead || Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)) {
                    Close();
                } else if (Input.GetMouseButtonDown(0)) {
                    Choose(_selected);
                } else if (_sticky) {
                    if (Input.GetKeyDown(_key)) Close();
                } else if (!Input.GetKey(_key)) {
                    if (_selected >= 0) Choose(_selected);
                    else if (Time.unscaledTime - _openedAt < _tapTime) _sticky = true;
                    else Close();
                }
            }
            _k = Mathf.MoveTowards(_k, _open ? 1f : 0f, dt / Mathf.Max(_openTime, 1e-3f));
            if (_emotes != null)
                for (int i = 0; i < _emotes.Count; i++)
                    _emotes[i].Hover = Mathf.MoveTowards(_emotes[i].Hover, _open && i == _selected ? 1f : 0f, dt * 9f);
        }

        private void OnGUI() {
            if (_k <= 0.001f || _emotes == null || Event.current.type != EventType.Repaint)
                return;
            BuildAssets();
            Rect vis = ArcherScreen.Visible;   // the Game view may be zoomed in and crop the screen edge
            float ring = Mathf.Clamp(vis.height * _radius, _radiusPixels.x, _radiusPixels.y);
            float icon = ring * _iconSize;
            if (_cam == null) _cam = Camera.main;
            Vector2 c = vis.center;
            if (_cam != null) {
                Vector3 p = _cam.WorldToScreenPoint(transform.position + Vector3.up * _centreHeight);
                if (p.z > 0f) c = new Vector2(p.x, Screen.height - p.y);
            }
            float mx = ring + icon * 0.8f, top = ring + icon * 0.8f, bottom = ring + icon * 1.05f;
            c.x = Mathf.Clamp(c.x, vis.xMin + mx, Mathf.Max(vis.xMin + mx, vis.xMax - mx));
            c.y = Mathf.Clamp(c.y, vis.yMin + top, Mathf.Max(vis.yMin + top, vis.yMax - bottom));
            _centre = c;
            _ring = ring;
            _centreValid = true;

            float k = _k - 1f;
            float open = 1f + 2.4f * k * k * k + 1.4f * k * k;   // out with a little overshoot
            Color old = GUI.color;

            // a soft dark band under the pictograms, the character stays clear in the middle
            float bandSize = (ring + icon * 0.95f) * 2f * open;
            GUI.color = new Color(0f, 0f, 0f, 0.42f * _k);
            GUI.DrawTexture(Centred(c, bandSize), _band, ScaleMode.StretchToFill, true);

            int count = _emotes.Count;
            for (int i = 0; i < count; i++) {
                Emote e = _emotes[i];
                Vector2 pos = c + Direction(i, count) * (ring * open);
                float size = icon * (1f + 0.24f * Mathf.SmoothStep(0f, 1f, e.Hover)) * Mathf.Lerp(0.55f, 1f, _k);
                if (e.Hover > 0.01f && e.Available) {
                    GUI.color = new Color(1f, 0.9f, 0.55f, 0.9f * e.Hover * _k);
                    GUI.DrawTexture(Centred(pos, size * 1.55f), _glow, ScaleMode.StretchToFill, true);
                }
                float lit = _selected < 0 ? 1f : Mathf.Lerp(0.72f, 1f, e.Hover);
                GUI.color = e.Available ? new Color(lit, lit, lit, _k) : new Color(0.45f, 0.45f, 0.45f, 0.55f * _k);
                GUI.DrawTexture(Centred(pos, size), e.Icon != null ? e.Icon : _disc, ScaleMode.StretchToFill, true);

                int font = Mathf.RoundToInt(icon * 0.23f * (1f + 0.12f * e.Hover));
                Color text = e.Available ? Color.Lerp(Color.white, new Color(1f, 0.88f, 0.42f), e.Hover) : new Color(0.7f, 0.7f, 0.7f);
                text.a = _k;
                Label(new Rect(pos.x - icon * 1.5f, pos.y + size * 0.5f - icon * 0.02f, icon * 3f, font * 1.6f), e.Label, font, text);
            }
            bool any = false;
            foreach (Emote e in _emotes) any |= e.Available;
            if (!any) {
                int font = Mathf.RoundToInt(icon * 0.2f);
                Label(new Rect(c.x - ring * 2f, c.y + ring + icon * 0.95f, ring * 4f, font * 1.6f),
                    "emote clips are not set up yet: leave Play mode once", font, new Color(1f, 0.8f, 0.5f, _k));
            }
            GUI.color = old;
        }

        private static Rect Centred(Vector2 c, float size) => new(c.x - size * 0.5f, c.y - size * 0.5f, size, size);

        private void Label(Rect r, string text, int size, Color c) {
            _label.fontSize = Mathf.Max(9, size);
            float o = Mathf.Max(1f, size * 0.08f);
            GUI.color = Color.white;
            _label.normal.textColor = new Color(0.1f, 0.06f, 0.03f, 0.85f * c.a);
            for (int i = 0; i < 8; i++) {
                float a = i * Mathf.PI / 4f;
                GUI.Label(new Rect(r.x + Mathf.Cos(a) * o, r.y + Mathf.Sin(a) * o, r.width, r.height), text, _label);
            }
            _label.normal.textColor = c;
            GUI.Label(r, text, _label);
        }

        private void BuildAssets() {
            if (_label == null)
                _label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, richText = false };
            if (_glow == null) _glow = Radial(96, r => { float v = Mathf.Clamp01(1f - r); return v * v * (3f - 2f * v) * (r < 0.6f ? 1f : 1f); });
            if (_band == null) _band = Radial(192, r => Mathf.SmoothStep(0f, 1f, (r - 0.34f) / 0.2f) * Mathf.SmoothStep(0f, 1f, (1f - r) / 0.22f));
            if (_disc == null) _disc = Radial(96, r => r < 0.86f ? 1f : Mathf.Clamp01((0.92f - r) / 0.06f));
        }

        /// white texture, alpha from the distance to the centre (0 in the middle .. 1 at the edge)
        private static Texture2D Radial(int n, System.Func<float, float> alpha) {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[n * n];
            float h = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) {
                    float r = Mathf.Sqrt((x - h) * (x - h) + (y - h) * (y - h)) / h;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(r >= 1f ? 0f : alpha(r))));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        private void OnDestroy() {
            if (_glow != null) Destroy(_glow);
            if (_band != null) Destroy(_band);
            if (_disc != null) Destroy(_disc);
        }
    }
}
