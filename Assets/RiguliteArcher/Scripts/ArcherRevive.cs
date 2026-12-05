using UnityEngine;
using UnityEngine.Rendering;

namespace Art.RiguliteArcher {
    /// Bringing a fallen friend back in a party (ArcherNetGame). On every archer, the player's own and the copies of
    /// the others.
    ///
    /// The player's own archer: R next to a fallen friend (within Reach) puts him on one knee (the Revive clip,
    /// ArcherController.Kneel) facing the friend. Blue magic grows between his hands and the friend for 2.5 s, and
    /// a ring next to him fills up. Moving, shooting, rolling or a hit break it off (the controller leaves the knee);
    /// R again starts over. At 2.5 s the friend's game is told (ArcherNetGame.SendRevive) and he gets up with
    /// Health points; the reviver finishes the clip (the push, then up).
    ///
    /// A copy of another player shows the same: ArcherNetGame tells it whom that player is reviving (Remote), the
    /// copy kneels and the magic and the ring grow on its own clock.
    [DefaultExecutionOrder(70)]
    public class ArcherRevive : MonoBehaviour {
        /// how close to the fallen friend R works, metres between the two
        public const float Reach = 1.3f;
        /// when in the Revive clip the friend gets up (the push, frame 75 of 30 fps)
        public const float Duration = 2.5f;
        /// the health he gets up with
        public const int Health = 2;

        private static readonly Color Blue = new(0.3f, 0.62f, 1f);
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private ArcherController _ctrl;
        private Transform _lHand, _rHand;
        private bool _active, _sent;
        private float _t;
        /// the friend being revived and his place (slot) in the party; -1 = nobody
        public int TargetSlot { get; private set; } = -1;
        public Transform Target { get; private set; }
        /// how far the revive is, 0..1 (1 = he is up)
        public float Progress => _active ? Mathf.Clamp01(_t / Duration) : 0f;
        /// on the knee for a friend (the whole clip, the push and the getting up too): what goes over the network
        public bool Busy => _active && _ctrl != null && _ctrl.IsKneeling;

        // ---- the magic
        private Transform _fx, _ring, _halo, _hands, _beam;
        private Material _ringMat, _haloMat, _handsMat, _beamMat;
        private ParticleSystem _motes;
        private Light _light;
        private float _show, _burst = -10f, _spin;
        private Vector3 _burstAt;
        private static Texture2D s_disc;
        private static Mesh s_quad;

        private void Awake() => _ctrl = GetComponent<ArcherController>();

        /// a copy of another player (ArcherNetGame): whom he is reviving now (-1 nobody)
        public void SetRemote(int slot, Transform target) {
            if (slot >= 0 && target != null) {
                if (!_active || slot != TargetSlot) {
                    _active = true;
                    _sent = false;
                    _t = 0f;
                    TargetSlot = slot;
                    Target = target;
                }
            } else if (_active) {
                if (!_sent && _t >= Duration - 0.4f) Burst();   // he was up to the end: the friend is up
                Stop();
            }
        }

        private void Update() {
            if (_ctrl == null) return;
            if (!_ctrl.Remote) Local();
            else if (_active) {
                _t += Time.deltaTime;
                if (!_sent && _t >= Duration) { _sent = true; Burst(); }
            }
            Fx();
        }

        private void Local() {
            ArcherNetGame net = ArcherNetGame.Instance;
            if (!_active) {
                if (net == null || _ctrl.IsDead || ArcherControlsScroll.IsOpen || ArcherPrewarm.Running || !Input.GetKeyDown(KeyCode.R))
                    return;
                if (!net.NearestDowned(transform.position, Reach, out int slot, out Transform friend))
                    return;
                Vector3 to = friend.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);
                if (!_ctrl.Kneel()) return;
                _active = true;
                _sent = false;
                _t = 0f;
                TargetSlot = slot;
                Target = friend;
                ArcherAudio.Play("cast_start", transform.position, 0.7f, 0.8f);
                return;
            }
            // broken off: up from the knee (moved, shot, hit, fell), or the friend is gone / up already
            if (!_ctrl.IsKneeling || Target == null || (!_sent && !net.IsDown(TargetSlot))) {
                Stop();
                return;
            }
            _t += Time.deltaTime;
            if (!_sent && _t >= Duration) {
                _sent = true;
                net.SendRevive(TargetSlot);
                Burst();
            }
        }

        private void Stop() {
            _active = false;
            _sent = false;
            TargetSlot = -1;
            Target = null;
            _t = 0f;
        }

        // ------------------------------------------------------------------ the magic
        private void Build() {
            Shader add = Shader.Find("RiguliteArcher/Additive Glow");
            if (add == null) return;
            _fx = new GameObject("ArcherRevive (" + name + ")").transform;
            var glowTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            var ringTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherRuneRing");
            var trailTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherTrail");
            s_quad ??= Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            _ringMat = Mat(add, ringTex != null ? ringTex : glowTex);
            _haloMat = Mat(add, glowTex);
            _handsMat = Mat(add, glowTex);
            _beamMat = Mat(add, trailTex != null ? trailTex : glowTex);
            _ring = Quad("Ring", _ringMat);
            _halo = Quad("Halo", _haloMat);
            _hands = Quad("Hands", _handsMat);
            _beam = Quad("Beam", _beamMat);

            var go = new GameObject("Motes");
            go.transform.SetParent(_fx, false);
            _motes = go.AddComponent<ParticleSystem>();
            _motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _motes.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.startColor = Blue * 1.6f;
            main.maxParticles = 160;
            main.playOnAwake = false;
            var shape = _motes.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.45f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = _motes.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            vel.y = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            var col = _motes.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var emission = _motes.emission;
            emission.rateOverTime = 0f;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = Mat(add, glowTex);
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            _motes.Play();

            var lg = new GameObject("Light");
            lg.transform.SetParent(_fx, false);
            _light = lg.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = Blue;
            _light.range = 2.6f;
            _light.shadows = LightShadows.None;
            _light.intensity = 0f;
            _light.enabled = false;

            foreach (Transform t in GetComponentsInChildren<Transform>(true)) {
                if (t.name == "LeftHand") _lHand = t;
                else if (t.name == "RightHand") _rHand = t;
            }
        }

        private Material Mat(Shader s, Texture tex) {
            var m = new Material(s) { name = "ArcherRevive " + (tex != null ? tex.name : "glow") };
            m.SetTexture(MainTexId, tex);
            m.SetColor(ColorId, Blue);
            m.SetFloat(IntensityId, 0f);
            return m;
        }

        private Transform Quad(string n, Material mat) {
            var go = new GameObject(n);
            go.transform.SetParent(_fx, false);
            go.AddComponent<MeshFilter>().sharedMesh = s_quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            go.SetActive(false);
            return go.transform;
        }

        private void Burst() {
            _burst = Time.time;
            _burstAt = Target != null ? Target.position : transform.position + transform.forward * 0.7f;
            ArcherAudio.Play("fog_reveal", _burstAt, 0.8f, 1.25f);
            if (_motes != null) {
                var ep = new ParticleSystem.EmitParams { position = _burstAt + Vector3.up * 0.15f, applyShapeToPosition = true };
                _motes.Emit(ep, 45);
            }
        }

        private void Fx() {
            bool on = _active && !_sent && Target != null;
            float burst = Mathf.Clamp01(1f - (Time.time - _burst) / 0.7f);
            if (_fx == null) {
                if (!on && burst <= 0f) return;
                Build();
                if (_fx == null) return;
            }
            float dt = Time.deltaTime;
            _show = Mathf.MoveTowards(_show, on ? 1f : 0f, dt / (on ? 0.25f : 0.35f));
            float p = Mathf.Clamp01(_t / Duration);
            float k = _show * (0.25f + 0.75f * p * p);       // grows as it goes
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * Mathf.Lerp(5f, 13f, p));
            Vector3 friend = Target != null ? Target.position : _burstAt;
            Camera cam = Camera.main;
            Quaternion face = cam != null ? cam.transform.rotation : Quaternion.identity;

            // the rune ring on the ground under the friend: wider, brighter and faster as it goes; the push throws it out
            bool showRing = k > 0.003f || burst > 0f;
            _ring.gameObject.SetActive(showRing);
            if (showRing) {
                _spin += dt * Mathf.Lerp(40f, 220f, p);
                float size = Mathf.Lerp(0.8f, 1.35f, p) + 1.6f * (1f - burst) * (burst > 0f ? 1f : 0f);
                _ring.SetPositionAndRotation((on ? friend : _burstAt) + Vector3.up * 0.04f, Quaternion.Euler(90f, _spin, 0f));
                _ring.localScale = Vector3.one * size;
                _ringMat.SetFloat(IntensityId, Mathf.Max(k * 2.4f * pulse, burst * 3f));
            }
            // a soft glow over the friend's body
            _halo.gameObject.SetActive(showRing);
            if (showRing) {
                _halo.SetPositionAndRotation((on ? friend : _burstAt) + Vector3.up * 0.3f, face);
                _halo.localScale = Vector3.one * (Mathf.Lerp(0.5f, 1.1f, p) * (0.6f + 0.4f * _show) + 0.9f * burst);
                _haloMat.SetFloat(IntensityId, Mathf.Max(k * 1.3f * pulse, burst * 2.5f));
            }
            // light between the hands, and a stream from the hands down to the friend
            Vector3 hands = _lHand != null && _rHand != null ? (_lHand.position + _rHand.position) * 0.5f
                : transform.position + transform.forward * 0.35f + Vector3.up * 0.35f;
            bool showHands = k > 0.003f;
            _hands.gameObject.SetActive(showHands);
            _beam.gameObject.SetActive(showHands && Target != null);
            if (showHands) {
                _hands.SetPositionAndRotation(hands, face);
                _hands.localScale = Vector3.one * Mathf.Lerp(0.18f, 0.42f, p) * pulse;
                _handsMat.SetFloat(IntensityId, k * 2.2f);
                if (Target != null) {
                    Vector3 to = friend + Vector3.up * 0.2f;
                    Vector3 axis = to - hands;
                    float len = axis.magnitude;
                    if (len > 0.05f && cam != null) {
                        axis /= len;
                        Vector3 view = Vector3.ProjectOnPlane(cam.transform.forward, axis);
                        if (view.sqrMagnitude < 1e-4f) view = Vector3.Cross(axis, Vector3.right);
                        _beam.SetPositionAndRotation((hands + to) * 0.5f, Quaternion.LookRotation(view.normalized, axis));
                        _beam.localScale = new Vector3(Mathf.Lerp(0.08f, 0.22f, p) * pulse, len, 1f);
                        _beamMat.SetFloat(IntensityId, k * 1.6f);
                    }
                }
            }
            if (_motes != null) {
                _motes.transform.position = (on ? friend : _burstAt) + Vector3.up * 0.05f;
                var emission = _motes.emission;
                emission.rateOverTime = on ? Mathf.Lerp(8f, 60f, p) * _show : 0f;
            }
            if (_light != null) {
                float li = Mathf.Max(k * 2.6f * pulse, burst * 5f);
                _light.enabled = li > 0.02f;
                _light.intensity = li;
                _light.transform.position = (on ? friend : _burstAt) + Vector3.up * 0.45f;
            }
        }

        // ------------------------------------------------------------------ the ring next to the reviver
        private void OnGUI() {
            if (Event.current.type != EventType.Repaint || !_active || _sent || _show <= 0.01f || Camera.main == null) return;
            Camera cam = Camera.main;
            Vector3 at = transform.position + Vector3.up * 0.85f + cam.transform.right * 0.55f;
            Vector3 sp = cam.WorldToScreenPoint(at);
            if (sp.z <= 0f) return;
            float s = Mathf.Max(0.6f, Screen.height / 1080f);
            var c = new Vector2(sp.x, Screen.height - sp.y);
            float p = Mathf.Clamp01(_t / Duration);
            Color keep = GUI.color;
            s_disc ??= Disc();
            float r = 30f * s;
            GUI.color = new Color(0.02f, 0.05f, 0.12f, 0.7f * _show);
            GUI.DrawTexture(new Rect(c.x - r, c.y - r, r * 2f, r * 2f), s_disc);
            // 40 dashes around: lit up to the progress, from the top, clockwise
            const int n = 40;
            float ring = 22f * s, w = 3.2f * s, h = 8f * s;
            Matrix4x4 m = GUI.matrix;
            for (int i = 0; i < n; i++) {
                bool lit = (i + 0.5f) / n <= p;
                GUI.color = lit ? new Color(0.55f, 0.85f, 1f, _show) : new Color(1f, 1f, 1f, 0.18f * _show);
                GUI.matrix = m;
                GUIUtility.RotateAroundPivot(360f * i / n, c);
                GUI.DrawTexture(new Rect(c.x - w * 0.5f, c.y - ring - h * 0.5f, w, h), Texture2D.whiteTexture);
            }
            GUI.matrix = m;
            // a healing cross in the middle, brighter as it fills
            GUI.color = new Color(0.55f, 0.85f, 1f, (0.35f + 0.65f * p) * _show);
            float a = 14f * s, b = 4.5f * s;
            GUI.DrawTexture(new Rect(c.x - a * 0.5f, c.y - b * 0.5f, a, b), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - b * 0.5f, c.y - a * 0.5f, b, a), Texture2D.whiteTexture);
            GUI.color = keep;
        }

        private static Texture2D Disc() {
            const int size = 64;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "ArcherRevive Disc", hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01((1f - d) * size * 0.5f)));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        private void OnDestroy() {
            if (_fx != null) Destroy(_fx.gameObject);
            foreach (Material m in new[] { _ringMat, _haloMat, _handsMat, _beamMat })
                if (m != null) Destroy(m);
        }
    }
}
