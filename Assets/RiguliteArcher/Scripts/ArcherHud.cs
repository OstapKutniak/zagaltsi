using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;

namespace Art.RiguliteArcher {
    /// Fight HUD, drawn with IMGUI (no canvas or prefab to set up):
    ///  - the archer's health at the bottom of the screen: a heart, one pip per hit point, the number;
    ///    it shakes and flashes when hit, pips pop out one by one, the screen edge glows red, the heart beats when low;
    ///  - a red health bar above every enemy (with a pale "just lost" part that drains after a hit);
    ///  - a red arrow at the screen edge for enemies that are out of view.
    [DefaultExecutionOrder(300)]
    public class ArcherHud : MonoBehaviour {
        [SerializeField] private float _scale = 1f;
        [SerializeField] private Color _healthy = new(0.42f, 0.88f, 0.46f);
        [SerializeField] private Color _wounded = new(1f, 0.78f, 0.26f);
        [SerializeField] private Color _critical = new(1f, 0.34f, 0.31f);
        [SerializeField] private Color _enemyBar = new(0.93f, 0.17f, 0.17f);
        [SerializeField] private bool _offscreenArrows = true;

        private class EnemyBar {
            public CharacterController Body;
            public float Height;
            public float Ghost = 1f;      // the pale part: follows the real value with a delay
            public float Shown = 1f;
            public float HoldUntil;
            public float Alpha;
            public float HitTime = -10f;
            public int LastHealth;
        }

        [System.NonSerialized] private ArcherCombat _combat;
        [System.NonSerialized] private ArcherProgress _progress;
        [System.NonSerialized] private float _xpShown;
        [System.NonSerialized] private Camera _cam;
        [System.NonSerialized] private Texture2D _heart, _vignette, _chevron;
        [System.NonSerialized] private GUIStyle _number, _small, _title;
        [System.NonSerialized] private float[] _pipLost, _pipGained;
        [System.NonSerialized] private int _shownHealth = -1;
        [System.NonSerialized] private float _hitTime = -10f;
        [System.NonSerialized] private Dictionary<PackEnemy, EnemyBar> _bars;
        [System.NonSerialized] private List<PackEnemy> _gone;

        private void Update() {
            if (_combat == null) {
                _combat = GetComponent<ArcherCombat>();
                if (_combat == null) return;
            }
            Defeat();
            if (_cam == null) _cam = Camera.main;
            float dt = Time.unscaledDeltaTime;
            if (_progress == null) _progress = GetComponent<ArcherProgress>();
            if (_progress != null) {
                // the bar runs up to the new value; after a level up it starts again from empty
                float want = _progress.XpNeeded > 0f ? _progress.Xp / _progress.XpNeeded : 1f;
                if (want < _xpShown && Time.unscaledTime - _progress.LevelUpTime < 0.5f) _xpShown = 0f;
                _xpShown = Mathf.MoveTowards(_xpShown, want, dt * Mathf.Max(0.8f, Mathf.Abs(want - _xpShown) * 6f));
            }

            // ---- archer pips
            int max = Mathf.Max(1, _combat.MaxHealth);
            if (_pipLost == null || _pipLost.Length != max) {
                _pipLost = new float[max];
                _pipGained = new float[max];
                _shownHealth = _combat.Health;
            }
            int health = Mathf.Clamp(_combat.Health, 0, max);
            if (health < _shownHealth) {
                for (int i = health; i < _shownHealth && i < max; i++) _pipLost[i] = 1f;
                _hitTime = Time.unscaledTime;
            } else if (health > _shownHealth) {
                for (int i = Mathf.Max(0, _shownHealth); i < health; i++) _pipGained[i] = 1f + (i - _shownHealth) * 0.12f;   // one after another
            }
            _shownHealth = health;
            for (int i = 0; i < max; i++) {
                _pipLost[i] = Mathf.Max(0f, _pipLost[i] - dt / 0.4f);
                _pipGained[i] = Mathf.Max(0f, _pipGained[i] - dt / 0.3f);
            }

            // ---- enemy bars
            _bars ??= new Dictionary<PackEnemy, EnemyBar>();
            _gone ??= new List<PackEnemy>();
            var all = ArcherNet.Targets;
            for (int i = 0; i < all.Count; i++) {
                PackEnemy e = all[i];
                if (e == null) continue;
                if (!_bars.TryGetValue(e, out EnemyBar bar)) {
                    bar = new EnemyBar { Body = e.GetComponent<CharacterController>(), LastHealth = e.Health };
                    bar.Height = bar.Body != null ? bar.Body.center.y + bar.Body.height * 0.5f + 0.3f : 1f;
                    _bars.Add(e, bar);
                }
                float frac = Mathf.Clamp01(e.Health / (float)Mathf.Max(1, e.maxHealth));
                if (e.Health < bar.LastHealth) {
                    bar.HitTime = Time.unscaledTime;
                    bar.HoldUntil = Time.unscaledTime + 0.25f;
                }
                bar.LastHealth = e.Health;
                bar.Shown = Mathf.MoveTowards(bar.Shown, frac, dt * 6f);
                if (bar.Ghost < bar.Shown) bar.Ghost = bar.Shown;
                else if (Time.unscaledTime >= bar.HoldUntil) bar.Ghost = Mathf.MoveTowards(bar.Ghost, bar.Shown, dt * 1.4f);
                bar.Alpha = Mathf.MoveTowards(bar.Alpha, e.Dead ? 0f : 1f, dt * (e.Dead ? 2.5f : 6f));
            }
            _gone.Clear();
            foreach (PackEnemy key in _bars.Keys)
                if (key == null) _gone.Add(key);
            foreach (PackEnemy key in _gone) _bars.Remove(key);
        }

        // ------------------------------------------------------------------ drawing
        private void OnGUI() {
            if (Event.current.type != EventType.Repaint || _combat == null || _pipLost == null)
                return;
            BuildAssets();
            GUI.color = Color.white;
            float s = Mathf.Max(0.6f, Screen.height / 1080f) * _scale;
            float now = Time.unscaledTime;
            int max = _pipLost.Length;
            int health = _shownHealth;
            float frac = health / (float)max;
            bool dead = _combat.IsDead;
            float sinceHit = now - _hitTime;

            // red glow at the screen edge: a flash on every hit, a slow pulse when nearly dead
            float glow = 0.5f * Sq(Mathf.Clamp01(1f - sinceHit / 0.55f));
            if (dead) glow = Mathf.Max(glow, 0.34f);
            else if (frac <= 0.25f) glow = Mathf.Max(glow, 0.13f + 0.07f * Mathf.Sin(now * 5f));
            if (glow > 0.003f)
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _vignette, ScaleMode.StretchToFill, true, 0f,
                    new Color(0.85f, 0.05f, 0.05f, glow), 0f, 0f);

            Rect vis = ArcherScreen.Visible;
            DrawEnemies(s, now, vis);
            DrawHealth(s, now, max, health, frac, dead, sinceHit, vis);

            if (dead) {
                bool wiped = Wiped(out bool party);
                string title = party && wiped ? "THE PARTY HAS FALLEN" : party ? "DOWN" : "DEFEATED";
                string sub = !wiped ? "hold on: a friend can bring you back (R next to you)"
                    : CanRestart ? "press Enter to start a new run" : "waiting for the host to start a new run";
                Label(new Rect(vis.x, vis.y + vis.height * 0.36f, vis.width, 60f * s), title, _title, Mathf.RoundToInt(46 * s),
                    new Color(1f, 0.42f, 0.38f));
                Label(new Rect(vis.x, vis.y + vis.height * 0.36f + 56f * s, vis.width, 30f * s), sub, _small,
                    Mathf.RoundToInt(18 * s), new Color(1f, 1f, 1f, 0.85f));
            }
        }

        // ------------------------------------------------------------------ the end of a run
        // Alone, a fall ends the run: Enter starts a new one. In a party a fallen archer waits for a friend's revive
        // (ArcherRevive); when everyone is down the host's Enter starts a new run for the whole party.
        private float _deadSince = -1f;

        /// everyone is down (alone: he is); party = there are other players in the game
        private static bool Wiped(out bool party) {
            ArcherNetGame g = ArcherNetGame.Instance;
            party = g != null && g.OthersHere > 0;
            return !party || g.PartyDown;
        }

        /// alone, or the host of the party (a guest waits for the host; a guest left alone goes back to the menu)
        private static bool CanRestart => !ArcherNet.InMatch || ArcherNet.IsHost || ArcherNetGame.Instance == null
            || ArcherNetGame.Instance.OthersHere == 0;

        private void Defeat() {
            if (!_combat.IsDead) { _deadSince = -1f; return; }
            if (_deadSince < 0f) _deadSince = Time.unscaledTime;
            if (Time.unscaledTime - _deadSince < 1.2f || ArcherControlsScroll.IsOpen) return;
            if (!Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter)) return;
            if (!Wiped(out _) || !CanRestart) return;
            if (!ArcherNet.InMatch) SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            else if (ArcherNet.IsHost) ArcherNet.Instance.Restart();
            else {
                // a guest whose party is gone: back to the fire
                ArcherNet.Instance.Leave();
                SceneManager.LoadScene(ArcherNet.MenuScene);
            }
        }

        private void DrawHealth(float s, float now, int max, int health, float frac, bool dead, float sinceHit, Rect vis) {
            const float pad = 16f, heartSize = 34f, pipW = 30f, pipH = 22f, gap = 5f, textW = 66f, height = 56f;
            float pipsW = max * pipW + (max - 1) * gap;
            float width = pad + heartSize + 12f + pipsW + 12f + textW + pad;
            float x = vis.center.x - width * s * 0.5f;
            float y = vis.yMax - (height + 30f) * s;
            // shake on hit
            float shake = Sq(Mathf.Clamp01(1f - sinceHit / 0.3f));
            x += Mathf.Sin(sinceHit * 75f) * 7f * s * shake;
            y += Mathf.Cos(sinceHit * 61f) * 2.5f * s * shake;

            var panel = new Rect(x, y, width * s, height * s);
            DrawProgress(panel, s, now);
            float hitFlash = Mathf.Clamp01(1f - sinceHit / 0.35f);
            Box(new Rect(panel.x, panel.y + 3f * s, panel.width, panel.height), new Color(0f, 0f, 0f, 0.28f), panel.height * 0.5f);   // soft shadow
            Box(panel, Color.Lerp(new Color(0.07f, 0.08f, 0.11f, 0.8f), new Color(0.42f, 0.06f, 0.06f, 0.88f), hitFlash), panel.height * 0.5f);
            Outline(panel, Color.Lerp(new Color(1f, 1f, 1f, 0.14f), new Color(1f, 0.45f, 0.4f, 0.9f), hitFlash), 1.5f * s, panel.height * 0.5f);

            // heart: bumps when hit, beats when low
            Color tone = dead ? new Color(0.5f, 0.5f, 0.55f) : frac > 0.5f ? _healthy : frac > 0.25f ? _wounded : _critical;
            float beat = 1f + 0.3f * Sq(Mathf.Clamp01(1f - sinceHit / 0.3f));
            if (!dead && frac <= 0.25f) beat += 0.14f * Mathf.Max(0f, Mathf.Sin(now * 8f));
            else if (!dead) beat += 0.03f * Mathf.Sin(now * 2.4f);
            float hs = heartSize * s * beat;
            var heartCentre = new Vector2(x + (pad + heartSize * 0.5f) * s, y + height * s * 0.5f);
            GUI.DrawTexture(new Rect(heartCentre.x - hs * 0.5f, heartCentre.y - hs * 0.5f, hs, hs), _heart, ScaleMode.StretchToFill, true, 0f,
                dead ? new Color(0.45f, 0.45f, 0.5f) : new Color(1f, 0.33f, 0.4f), 0f, 0f);

            // pips
            float px = x + (pad + heartSize + 12f) * s;
            float py = y + (height - pipH) * 0.5f * s;
            for (int i = 0; i < max; i++) {
                var r = new Rect(px + i * (pipW + gap) * s, py, pipW * s, pipH * s);
                Box(r, new Color(1f, 1f, 1f, 0.09f), 6f * s);
                if (i < health) {
                    float pop = Mathf.Clamp01(_pipGained[i]);
                    Rect fr = Scale(r, 1f - 0.45f * pop);
                    Color c = tone;
                    c.a = 1f - pop * 0.6f;
                    Box(fr, c, 6f * s);
                    // gloss on the upper half
                    Box(new Rect(fr.x + 3f * s, fr.y + 2.5f * s, fr.width - 6f * s, fr.height * 0.34f), new Color(1f, 1f, 1f, 0.22f * c.a), 3f * s);
                }
                if (_pipLost[i] > 0f) {
                    // the lost pip flashes white, swells and fades
                    float k = _pipLost[i];
                    Box(Scale(r, 1f + 0.6f * (1f - k)), new Color(1f, 0.92f, 0.9f, k * k), 6f * s);
                }
            }

            // number
            var textRect = new Rect(px + pipsW * s + 12f * s, y, textW * s, height * s);
            Label(textRect, health + "/" + max, _number, Mathf.RoundToInt(23 * s), Color.Lerp(Color.white, new Color(1f, 0.55f, 0.5f), hitFlash));

            // small line above the panel: what is on the field
            int alive = 0;
            var all = ArcherNet.Targets;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && !all[i].Dead) alive++;
            if (alive > 0 || _combat.Kills > 0)
                Label(new Rect(x, y - (_progress != null ? 58f : 26f) * s, width * s, 22f * s), "enemies " + alive + "   ·   defeated " + _combat.Kills, _small,
                    Mathf.RoundToInt(14 * s), new Color(1f, 1f, 1f, 0.75f));
        }

        /// Experience and level, right above the health panel: the level on a plate, the bar, how much is gathered.
        private void DrawProgress(Rect panel, float s, float now) {
            if (_progress == null)
                return;
            float sinceUp = now - _progress.LevelUpTime, sinceXp = now - _progress.XpTime;
            float up = Mathf.Clamp01(1f - sinceUp / 0.9f), gain = Mathf.Clamp01(1f - sinceXp / 0.35f);
            var gold = new Color(1f, 0.78f, 0.26f);
            float h = 20f * s, gap = 8f * s;
            float y = panel.y - h - 8f * s;
            // the level
            float plateW = 64f * s;
            Rect plate = Scale(new Rect(panel.x, y - 2f * s, plateW, h + 4f * s), 1f + 0.28f * Sq(up));
            Box(plate, Color.Lerp(new Color(0.07f, 0.08f, 0.11f, 0.85f), new Color(1f, 0.86f, 0.5f, 0.95f), Sq(up)), plate.height * 0.5f);
            Outline(plate, new Color(gold.r, gold.g, gold.b, 0.75f), 1.5f * s, plate.height * 0.5f);
            Label(plate, "LV " + _progress.Level, _small, Mathf.RoundToInt(15 * s), Color.Lerp(new Color(1f, 0.9f, 0.62f), new Color(0.2f, 0.12f, 0.03f), Sq(up)));
            // the bar
            var bar = new Rect(panel.x + plateW + gap, y, panel.width - plateW - gap, h);
            Box(new Rect(bar.x, bar.y + 2f * s, bar.width, bar.height), new Color(0f, 0f, 0f, 0.25f), h * 0.5f);
            Box(bar, new Color(0.07f, 0.08f, 0.11f, 0.8f), h * 0.5f);
            var inner = new Rect(bar.x + 3f * s, bar.y + 3f * s, bar.width - 6f * s, bar.height - 6f * s);
            bool max = _progress.Level >= _progress.MaxLevel;
            if (_xpShown > 0.004f || max) {
                Color fill = Color.Lerp(gold, Color.white, 0.55f * Mathf.Max(gain, up));
                Fill(inner, max ? 1f : _xpShown, fill);
                float fw = Mathf.Max(inner.height, inner.width * (max ? 1f : _xpShown));
                Box(new Rect(inner.x + 3f * s, inner.y + 1.5f * s, fw - 6f * s, inner.height * 0.36f), new Color(1f, 1f, 1f, 0.3f), inner.height * 0.2f);
            }
            Outline(bar, new Color(1f, 1f, 1f, 0.14f + 0.6f * up), 1.5f * s, h * 0.5f);
            string text = max ? "MAX" : _progress.Xp.ToString("0.#") + " / " + _progress.XpNeeded.ToString("0.#");
            Label(bar, text, _small, Mathf.RoundToInt(12 * s), new Color(1f, 1f, 1f, 0.92f));

            // a level up: said in words over the panel for a moment
            if (sinceUp < 3f && _progress.Level > 0) {
                float a = Mathf.Clamp01(sinceUp / 0.15f) * Mathf.Clamp01((3f - sinceUp) / 0.6f);
                float rise = (1f - Mathf.Clamp01(sinceUp / 0.3f)) * 16f * s;
                string what = _progress.Level == 1 ? "Crossbow and staff unlocked: R switches the weapon"
                    : _progress.Level == 2 ? "Better gear, stronger weapons" : "The best gear: rune arrows hit twice as hard";
                Rect vis = ArcherScreen.Visible;
                Label(new Rect(vis.x, y - 124f * s + rise, vis.width, 50f * s), "LEVEL " + _progress.Level, _title, Mathf.RoundToInt(40 * s),
                    new Color(1f, 0.84f, 0.4f, a));
                Label(new Rect(vis.x, y - 78f * s + rise, vis.width, 26f * s), what, _small, Mathf.RoundToInt(17 * s), new Color(1f, 0.96f, 0.86f, a));
            }
        }

        private void DrawEnemies(float s, float now, Rect vis) {
            if (_cam == null || _bars == null)
                return;
            float sh = Screen.height;
            float margin = 40f * s;
            foreach (KeyValuePair<PackEnemy, EnemyBar> kv in _bars) {
                PackEnemy e = kv.Key;
                EnemyBar bar = kv.Value;
                if (e == null || bar.Alpha <= 0.01f)
                    continue;
                Vector3 sp = _cam.WorldToScreenPoint(e.transform.position + Vector3.up * bar.Height * e.transform.localScale.y);
                var gui = new Vector2(sp.x, sh - sp.y);
                bool inView = sp.z > 0.05f && gui.x > vis.xMin - 20f && gui.x < vis.xMax + 20f && gui.y > vis.yMin - 20f && gui.y < vis.yMax + 20f;
                if (inView) {
                    float w = Mathf.Clamp(40f + 9f * e.maxHealth, 56f, 150f) * s;
                    float h = 9f * s;
                    float bump = 1f + 0.25f * Sq(Mathf.Clamp01(1f - (now - bar.HitTime) / 0.18f));
                    var r = new Rect(gui.x - w * 0.5f * bump, gui.y - h * 0.5f * bump, w * bump, h * bump);
                    float a = bar.Alpha;
                    Box(new Rect(r.x - 2f * s, r.y - 2f * s, r.width + 4f * s, r.height + 4f * s), new Color(0.04f, 0.02f, 0.02f, 0.78f * a),
                        (r.height + 4f * s) * 0.5f);
                    if (bar.Ghost > 0.001f) Fill(r, bar.Ghost, new Color(1f, 0.86f, 0.8f, 0.95f * a));
                    if (bar.Shown > 0.001f) Fill(r, bar.Shown, new Color(_enemyBar.r, _enemyBar.g, _enemyBar.b, a));
                    // one notch per hit point
                    for (int k = 1; k < e.maxHealth && e.maxHealth <= 12; k++)
                        GUI.DrawTexture(new Rect(r.x + r.width * k / e.maxHealth - 0.75f * s, r.y, 1.5f * s, r.height), Texture2D.whiteTexture,
                            ScaleMode.StretchToFill, true, 0f, new Color(0.04f, 0.02f, 0.02f, 0.6f * a), 0f, 0f);
                } else if (_offscreenArrows && !e.Dead) {
                    // out of view: an arrow on the screen edge pointing at it
                    Vector2 centre = vis.center;
                    Vector2 dir = gui - centre;
                    if (sp.z <= 0.05f) dir = -dir;
                    if (dir.sqrMagnitude < 1f) dir = Vector2.up;
                    dir.Normalize();
                    float tx = Mathf.Abs(dir.x) > 1e-4f ? (vis.width * 0.5f - margin) / Mathf.Abs(dir.x) : float.MaxValue;
                    float ty = Mathf.Abs(dir.y) > 1e-4f ? (vis.height * 0.5f - margin) / Mathf.Abs(dir.y) : float.MaxValue;
                    Vector2 at = centre + dir * Mathf.Min(tx, ty);
                    float size = 26f * s * (1f + 0.12f * Mathf.Sin(now * 6f));
                    Matrix4x4 m = GUI.matrix;
                    GUIUtility.RotateAroundPivot(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, at);
                    GUI.DrawTexture(new Rect(at.x - size * 0.5f, at.y - size * 0.5f, size, size), _chevron, ScaleMode.StretchToFill, true, 0f,
                        new Color(_enemyBar.r, _enemyBar.g, _enemyBar.b, 0.9f * bar.Alpha), 0f, 0f);
                    GUI.matrix = m;
                }
            }
        }

        // ------------------------------------------------------------------ helpers
        private static float Sq(float v) => v * v;

        private static Rect Scale(Rect r, float k) {
            float w = r.width * k, h = r.height * k;
            return new Rect(r.center.x - w * 0.5f, r.center.y - h * 0.5f, w, h);
        }

        /// filled rounded rectangle
        private static void Box(Rect r, Color c, float radius) {
            if (r.width <= 0f || r.height <= 0f) return;
            radius = Mathf.Min(radius, Mathf.Min(r.width, r.height) * 0.5f);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, radius);
        }

        private static void Outline(Rect r, Color c, float width, float radius) {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, width, radius);
        }

        /// left part of a pill-shaped bar
        private static void Fill(Rect r, float fraction, Color c) {
            float w = Mathf.Max(r.height, r.width * Mathf.Clamp01(fraction));
            Box(new Rect(r.x, r.y, w, r.height), c, r.height * 0.5f);
        }

        private static void Label(Rect r, string text, GUIStyle style, int size, Color c) {
            style.fontSize = Mathf.Max(8, size);
            float o = Mathf.Max(1f, size * 0.07f);
            style.normal.textColor = new Color(0f, 0f, 0f, 0.6f * c.a);
            GUI.Label(new Rect(r.x + o, r.y + o, r.width, r.height), text, style);
            style.normal.textColor = c;
            GUI.Label(r, text, style);
        }

        private void BuildAssets() {
            if (_number == null) {
                _number = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, richText = false };
                _small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false };
                _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false };
            }
            if (_heart != null && _vignette != null && _chevron != null)
                return;
            // heart: (x^2 + y^2 - 1)^3 - x^2 y^3 <= 0
            _heart = Shape(64, (u, v) => {
                float x = (u - 0.5f) * 2.7f, y = (0.5f - v) * 2.7f + 0.12f;
                float q = x * x + y * y - 1f;
                return q * q * q - x * x * y * y * y <= 0f ? 1f : 0f;
            }, 3);
            // darkening toward the edges and corners
            _vignette = Shape(64, (u, v) => {
                float dx = Mathf.Abs(u - 0.5f) * 2f, dy = Mathf.Abs(v - 0.5f) * 2f;
                float d = Mathf.Max(Mathf.Sqrt(dx * dx + dy * dy) * 0.78f, Mathf.Max(dx, dy));
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1f, d));
            }, 1);
            // triangle pointing right
            _chevron = Shape(48, (u, v) => {
                float x = u, y = Mathf.Abs(v - 0.5f) * 2f;
                return x > 0.12f && x < 0.94f && y < (0.94f - x) * 0.95f ? 1f : 0f;
            }, 3);
        }

        /// white texture whose alpha is the given shape (v = 0 is the top row), anti-aliased by supersampling
        private static Texture2D Shape(int size, System.Func<float, float, float> alpha, int samples) {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) {
                    float a = 0f;
                    for (int sy = 0; sy < samples; sy++)
                        for (int sx = 0; sx < samples; sx++)
                            a += alpha((x + (sx + 0.5f) / samples) / size, 1f - (y + (sy + 0.5f) / samples) / size);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a / (samples * samples)));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private void OnDestroy() {
            if (_heart != null) Destroy(_heart);
            if (_vignette != null) Destroy(_vignette);
            if (_chevron != null) Destroy(_chevron);
        }
    }

    /// The part of the screen that is really on display, in GUI pixels.
    /// In a build that is the whole screen. In the editor the Game view's Scale slider zooms into the picture and
    /// crops its edges (even 1.1x hides a strip the height of the health bar), so HUD elements anchored to the screen
    /// edge would sit outside the window; they anchor to this rectangle instead.
    public static class ArcherScreen {
        private static int _frame = -1;
        private static Rect _visible;

        public static Rect Visible {
            get {
                if (_frame != Time.frameCount) {
                    _frame = Time.frameCount;
                    _visible = new Rect(0f, 0f, Screen.width, Screen.height);
#if UNITY_EDITOR
                    try { _visible = EditorVisible(_visible); } catch (System.Exception) { _failed = true; }
#endif
                }
                return _visible;
            }
        }

#if UNITY_EDITOR
        private static bool _resolved, _failed;
        private static System.Type _gameView;
        private static System.Reflection.FieldInfo _zoomArea;
        private static System.Reflection.PropertyInfo _shownArea, _targetInContent;

        private static Rect EditorVisible(Rect full) {
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic;
            if (_failed)
                return full;
            if (!_resolved) {
                _resolved = true;
                // internal editor API, looked up by name: if a Unity version renames it, the HUD just uses the whole screen
                _gameView = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
                for (System.Type t = _gameView; t != null && (_zoomArea == null || _targetInContent == null); t = t.BaseType) {
                    _zoomArea ??= t.GetField("m_ZoomArea", Any | System.Reflection.BindingFlags.DeclaredOnly);
                    _targetInContent ??= t.GetProperty("targetInContent", Any | System.Reflection.BindingFlags.DeclaredOnly);
                }
                if (_zoomArea != null) _shownArea = _zoomArea.FieldType.GetProperty("shownArea", Any);
            }
            if (_gameView == null || _zoomArea == null || _shownArea == null || _targetInContent == null
                || _shownArea.PropertyType != typeof(Rect) || _targetInContent.PropertyType != typeof(Rect)) {
                _failed = true;
                return full;
            }
            Object[] views = Resources.FindObjectsOfTypeAll(_gameView);
            if (views.Length == 0)
                return full;
            object zoom = _zoomArea.GetValue(views[0]);
            if (zoom == null)
                return full;
            var shown = (Rect)_shownArea.GetValue(zoom);                 // what the window shows, in the zoom area's units
            var target = (Rect)_targetInContent.GetValue(views[0]);     // the whole picture, same units
            if (target.width < 1f || target.height < 1f || shown.width < 1f || shown.height < 1f)
                return full;
            float x0 = Mathf.Clamp01((shown.xMin - target.xMin) / target.width);
            float x1 = Mathf.Clamp01((shown.xMax - target.xMin) / target.width);
            float y0 = Mathf.Clamp01((shown.yMin - target.yMin) / target.height);
            float y1 = Mathf.Clamp01((shown.yMax - target.yMin) / target.height);
            if (x1 - x0 < 0.2f || y1 - y0 < 0.2f)
                return full;   // zoomed in so far that a HUD makes no sense: leave it where it is
            return new Rect(full.width * x0, full.height * y0, full.width * (x1 - x0), full.height * (y1 - y0));
        }
#endif
    }
}
