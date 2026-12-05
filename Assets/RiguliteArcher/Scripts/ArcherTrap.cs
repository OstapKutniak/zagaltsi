using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Art.RiguliteArcher {
    /// The kit's traps in the random rooms, built by ArcherDungeon from the artist's meshes (ArcherRoomKit.trapMeshes):
    ///  - Spikes: a 1 x 1 m plate with spikes in place of a floor tile. Walking or rolling over them hurts (1); a jump clears them.
    ///  - Pit: a 1 x 1 m pit with spikes at the bottom. Whoever falls in is hurt (1) and thrown back out the way he came.
    ///    Enemies walk around it (a blocker only they bump into).
    ///  - Turret: idle with its head sunk onto the base; it rises, gathers light in its two windows, fires a bolt out of
    ///    each (opposite sides), turns 90 degrees and sinks again; so every two cycles it has fired all around. A bolt hurts (1).
    ///  - Pendulum: a 2 m frame with a blade swinging under the beam. The blade hurts (1) and knocks the archer along its swing.
    /// Traps work only in the room the archer is in (ActiveRoom); the pendulum swings always.
    public class ArcherTrap : MonoBehaviour {
        public enum Kind { Spikes, Pit, Turret, Pendulum }

        /// the room the archer is in (set by ArcherDungeon): turrets in other rooms stay sunk
        public static Transform ActiveRoom;
        public static readonly List<ArcherTrap> All = new();

        // the meshes' own numbers (Blender export, see Context/Bake_20261205): heights in metres from the floor top
        private const float SpikeTop = 0.21f;             // spike tips above the floor
        private const float PitDepth = 0.4533f;
        private const float HeadUp = 0.57f, HeadDown = 0.38f;   // turret head bottom: raised / sunk onto the base box
        private const float WindowX = 0.235f, WindowY = 0.299f; // window centre in the head (both +X and -X faces)
        private const float Hinge = 1.45f;                // pendulum hinge above the floor
        private static readonly Vector3 HingeOffset = new(0f, Hinge, 0.0082f);

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly Color BoltColor = new(0.55f, 1f, 0.22f);

        public Kind Type;
        [System.NonSerialized] public Transform Room;
        [System.NonSerialized] private Transform _head, _blade;
        [System.NonSerialized] private float _t, _phase;
        [System.NonSerialized] private int _step;                 // turret: which cycle (its yaw = 90 * step)
        [System.NonSerialized] private bool _fired;
        [System.NonSerialized] private Vector3 _lastOutside;       // pit: where the archer stood before he fell in
        [System.NonSerialized] private bool _hasOutside;
        [System.NonSerialized] private ArcherController _ignoredBy;
        [System.NonSerialized] private float _prevSwing;
        [System.NonSerialized] private readonly List<Transform> _windowGlows = new();
        [System.NonSerialized] private readonly List<Material> _mats = new();
        [System.NonSerialized] private readonly List<Bolt> _bolts = new();
        [System.NonSerialized] private readonly List<Puff> _puffs = new();

        // ------------------------------------------------------------------ building
        /// a trap at `pos` (floor top, centre of its footprint), turned by yaw; renderers get the trap material
        public static ArcherTrap Build(Kind kind, Transform room, Vector3 pos, float yaw, System.Func<string, Mesh> mesh, Material mat,
                                       out List<Renderer> renderers) {
            renderers = new List<Renderer>();
            var root = new GameObject("Trap " + kind);
            root.transform.SetParent(room, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var trap = root.AddComponent<ArcherTrap>();
            trap.Type = kind;
            trap.Room = room;
            switch (kind) {
                case Kind.Spikes: {
                    Part(root.transform, mesh("SpikePlate"), mat, renderers);
                    Part(root.transform, mesh("Spikes"), mat, renderers);
                    var box = root.AddComponent<BoxCollider>();   // the plate is the floor here
                    box.center = new Vector3(0f, -0.0625f, 0f);
                    box.size = new Vector3(1f, 0.125f, 1f);
                    break;
                }
                case Kind.Pit: {
                    Transform pit = Part(root.transform, mesh("Pit"), mat, renderers);
                    Part(root.transform, mesh("PitSpikes"), mat, renderers);
                    if (pit != null) pit.gameObject.AddComponent<MeshCollider>().sharedMesh = pit.GetComponent<MeshFilter>().sharedMesh;
                    // enemies go round: a block only they bump into (the archer's own controller ignores it, see Update)
                    var block = new GameObject("EnemyBlock") { layer = ArcherDungeon.InvisibleLayer };
                    block.transform.SetParent(root.transform, false);
                    block.transform.localPosition = new Vector3(0f, 1f, 0f);
                    block.AddComponent<BoxCollider>().size = new Vector3(0.9f, 2f, 0.9f);
                    break;
                }
                case Kind.Turret: {
                    Part(root.transform, mesh("TurretBase"), mat, renderers);
                    trap._head = Part(root.transform, mesh("TurretHead"), mat, renderers);
                    if (trap._head != null) trap._head.localPosition = new Vector3(0f, HeadDown, 0f);
                    var box = root.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.55f, 0f);
                    box.size = new Vector3(0.5f, 1.1f, 0.5f);
                    trap._phase = Random.value * 1.5f;   // turrets of one room don't fire in step
                    break;
                }
                case Kind.Pendulum: {
                    Transform frame = Part(root.transform, mesh("PendulumFrame"), mat, renderers);
                    if (frame != null) {
                        // the two pillars (the beam is far over the archer's head)
                        foreach (float x in new[] { -0.8f, 0.8f }) {
                            var box = frame.gameObject.AddComponent<BoxCollider>();
                            box.center = new Vector3(x, 0.8f, 0f);
                            box.size = new Vector3(0.4f, 1.6f, 0.45f);
                        }
                    }
                    var pivot = new GameObject("BladePivot").transform;
                    pivot.SetParent(root.transform, false);
                    pivot.localPosition = HingeOffset;
                    trap._blade = pivot;
                    Part(pivot, mesh("PendulumBlade"), mat, renderers);
                    trap._phase = Random.value * 10f;
                    break;
                }
            }
            return trap;
        }

        private static Transform Part(Transform parent, Mesh mesh, Material mat, List<Renderer> renderers) {
            if (mesh == null) return null;
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            renderers.Add(mr);
            return go.transform;
        }

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);

        private void OnDestroy() {
            foreach (Bolt b in _bolts) b.Dispose();
            foreach (Puff p in _puffs) p.Dispose();
            foreach (Material m in _mats) if (m != null) Destroy(m);
        }

        // ------------------------------------------------------------------ every frame
        private void Update() {
            ArcherController archer = ArcherTrapTarget.Archer;
            float dt = Time.deltaTime;
            bool active = Room != null && Room == ActiveRoom;
            switch (Type) {
                case Kind.Spikes: if (active) Spikes(archer); break;
                case Kind.Pit: if (active) Pit(archer); break;
                case Kind.Turret: Turret(archer, dt, active); break;
                case Kind.Pendulum: Pendulum(archer, dt, active); break;
            }
            for (int i = _bolts.Count - 1; i >= 0; i--)
                if (_bolts[i].Tick(this, archer, dt)) _bolts.RemoveAt(i);
            for (int i = _puffs.Count - 1; i >= 0; i--)
                if (_puffs[i].Tick(dt)) _puffs.RemoveAt(i);
        }

        /// the archer's feet in this trap's space
        private Vector3 Local(ArcherController a) => transform.InverseTransformPoint(a.transform.position);

        private static bool Hurt(ArcherController a, Vector3 from, bool heavy, bool dodgeable) {
            var combat = a != null ? a.GetComponent<ArcherCombat>() : null;
            return combat != null && combat.TrapHit(1, from, heavy, dodgeable);
        }

        private void Spikes(ArcherController a) {
            if (a == null || a.IsDead) return;
            Vector3 p = Local(a);
            // on the plate, feet below the spike tips (a jump over them is safe)
            if (Mathf.Abs(p.x) < 0.5f + 0.1f && Mathf.Abs(p.z) < 0.5f + 0.1f && p.y < SpikeTop - 0.05f)
                if (Hurt(a, transform.position, false, false)) ArcherAudio.Play("arrow_hit_2", a.transform.position, 0.8f, 0.8f);
        }

        private void Pit(ArcherController a) {
            if (a == null) return;
            if (_ignoredBy != a) {
                // the block in the pit is for enemies only
                _ignoredBy = a;
                var cc = a.GetComponent<CharacterController>();
                Transform block = transform.Find("EnemyBlock");
                if (cc != null && block != null) Physics.IgnoreCollision(cc, block.GetComponent<Collider>(), true);
            }
            if (a.IsDead) return;
            Vector3 p = Local(a);
            bool over = Mathf.Abs(p.x) < 0.5f && Mathf.Abs(p.z) < 0.5f;
            if (!over && p.y > -0.05f) {
                _lastOutside = a.transform.position;
                _hasOutside = true;
                return;
            }
            if (!over || p.y > -0.2f)
                return;   // not yet down in it (the funnel may hold him before the very bottom)
            // down on the spikes: hurt, and out the way he came in
            Vector3 back = _hasOutside ? _lastOutside - transform.position : -a.transform.forward;
            back.y = 0f;
            if (back.sqrMagnitude < 1e-4f) back = -a.transform.forward;
            back = back.normalized;
            Hurt(a, transform.position - back, false, false);
            a.Launch(back * 2.6f + Vector3.up * 7.2f);
            ArcherAudio.Play("shockwave", transform.position, 0.6f, 1.5f);
            Burst(transform.position + Vector3.up * 0.05f, new Color(1f, 0.85f, 0.6f), 1.3f, 0.35f);
        }

        // ------------------------------------------------------------------ turret
        private const float Idle = 1.3f, Rise = 0.38f, Charge = 0.55f, Hold = 0.35f, Turn = 0.5f, Sink = 0.35f;

        private void Turret(ArcherController a, float dt, bool active) {
            if (_head == null) return;
            if (_windowGlows.Count == 0) MakeWindows();
            if (!active) {
                // asleep: head down, the cycle starts over when the archer comes in
                _t = -_phase;
                SetHead(HeadDown, _step);
                SetGlow(0f);
                return;
            }
            _t += dt;
            float t = _t;
            float y = HeadDown, turn = 0f, glow = 0.15f;
            if (t < Idle) {
                y = HeadDown;
            } else if ((t -= Idle) < Rise) {
                float k = t / Rise;
                y = Mathf.LerpUnclamped(HeadDown, HeadUp, BackOut(k));
                if (k < dt / Rise + 1e-3f) ArcherAudio.Play("gate_seal", transform.position, 0.35f, 1.7f);
            } else if ((t -= Rise) < Charge) {
                y = HeadUp;
                float k = t / Charge;
                glow = 0.15f + 2.8f * k * k;
                y += Mathf.Sin(k * 60f) * 0.004f * k;   // trembles as it gathers
                if (!_fired && t < dt + 1e-3f) ArcherAudio.Play("wisp_charge", transform.position, 0.55f, 1.25f);
            } else if ((t -= Charge) < Hold) {
                if (!_fired) { _fired = true; Fire(); }
                float k = t / Hold;
                y = HeadUp - 0.035f * (1f - k) * (1f - k);   // recoil
                glow = 3.2f * (1f - k);
            } else if ((t -= Hold) < Turn) {
                y = HeadUp;
                float k = t / Turn;
                turn = k * k * (3f - 2f * k);
                if (t < dt + 1e-3f) ArcherAudio.Play("crossbow_reload", transform.position, 0.4f, 0.8f);
            } else if ((t -= Turn) < Sink) {
                float k = t / Sink;
                y = Mathf.Lerp(HeadUp, HeadDown, k * k);
                turn = 1f;
                if (k >= 1f - dt / Sink) ArcherAudio.Play("land", transform.position, 0.4f, 0.7f);
            } else {
                _t = 0f;
                _step = (_step + 1) % 4;
                _fired = false;
                turn = 0f;
            }
            SetHead(y, _step + turn);
            SetGlow(glow);
        }

        private static float BackOut(float k) {
            const float s = 1.7f;
            k -= 1f;
            return k * k * ((s + 1f) * k + s) + 1f;
        }

        private void SetHead(float y, float steps) {
            _head.localPosition = new Vector3(0f, y, 0f);
            _head.localRotation = Quaternion.Euler(0f, 90f * steps, 0f);
        }

        private void MakeWindows() {
            Material glow = Glow(ArcherTrapTarget.GlowTex, BoltColor, 0f);
            if (glow == null) return;
            foreach (float side in new[] { 1f, -1f }) {
                Transform q = ArcherStaff.Quad("WindowGlow", _head, glow, 0.3f);
                q.localPosition = new Vector3(side * (WindowX + 0.01f), WindowY, 0f);
                q.localRotation = Quaternion.LookRotation(new Vector3(-side, 0f, 0f));
                _windowGlows.Add(q);
            }
        }

        private void SetGlow(float k) {
            if (_windowGlows.Count == 0) return;
            Material m = _windowGlows[0].GetComponent<MeshRenderer>().sharedMaterial;
            m.SetFloat(IntensityId, k);
            float s = 0.24f + 0.12f * Mathf.Clamp01(k / 3f);
            foreach (Transform q in _windowGlows) q.localScale = new Vector3(s * 0.75f, s, s);
        }

        private void Fire() {
            ArcherAudio.Play("wisp_shot", transform.position, 0.9f, 0.85f);
            ArcherAudio.Play("orb_fizz", transform.position, 0.5f, 1.3f);
            foreach (float side in new[] { 1f, -1f }) {
                Vector3 dir = _head.TransformDirection(new Vector3(side, 0f, 0f));
                dir.y = 0f;
                dir.Normalize();
                Vector3 at = _head.TransformPoint(new Vector3(side * (WindowX + 0.06f), WindowY, 0f));
                _bolts.Add(new Bolt(this, at, dir));
                Burst(at, BoltColor, 0.9f, 0.22f);          // muzzle flash
                Burst(at + dir * 0.12f, Color.white, 0.35f, 0.12f);
            }
            _puffs.Add(new Puff(this, transform.position + Vector3.up * 0.02f, new Color(0.8f, 1f, 0.5f), 1.4f, 0.4f, true));
        }

        private class Bolt {
            private const float Speed = 6.5f, Range = 10f, Radius = 0.09f;
            private readonly Transform _t;
            private readonly TrailRenderer _trail;
            private readonly Material _mat, _trailMat;
            private readonly Vector3 _dir;
            private float _flown, _age;

            public Bolt(ArcherTrap trap, Vector3 at, Vector3 dir) {
                _dir = dir;
                _mat = trap.Glow(ArcherTrapTarget.GlowTex, BoltColor, 3.2f);
                if (_mat == null) return;
                _t = ArcherStaff.Quad("TurretBolt", null, _mat, 0.34f);
                _t.position = at;
                var core = ArcherStaff.Quad("Core", _t, trap.Glow(ArcherTrapTarget.GlowTex, Color.white, 2.2f), 0.45f);
                core.localPosition = Vector3.zero;
                _trailMat = trap.Glow(ArcherTrapTarget.TrailTex != null ? ArcherTrapTarget.TrailTex : ArcherTrapTarget.GlowTex, BoltColor, 2f);
                _trail = _t.gameObject.AddComponent<TrailRenderer>();
                _trail.sharedMaterial = _trailMat;
                _trail.time = 0.22f;
                _trail.widthMultiplier = 0.13f;
                _trail.widthCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
                _trail.shadowCastingMode = ShadowCastingMode.Off;
                _trail.receiveShadows = false;
                _trail.minVertexDistance = 0.04f;
            }

            /// true when it is gone
            public bool Tick(ArcherTrap trap, ArcherController a, float dt) {
                if (_t == null) return true;
                _age += dt;
                Camera cam = Camera.main;
                if (cam != null) _t.rotation = cam.transform.rotation;
                _t.localScale = Vector3.one * (0.34f * (1f + 0.12f * Mathf.Sin(_age * 40f)));
                Vector3 from = _t.position;
                float step = Speed * dt;
                Vector3 to = from + _dir * step;
                // the archer: a hit unless he rolls through
                if (a != null && !a.IsDead) {
                    Vector3 p = a.transform.position;
                    Vector3 rel = new(p.x - to.x, 0f, p.z - to.z);
                    float h = to.y - p.y;
                    if (rel.magnitude < 0.22f + Radius + 0.04f && h > -0.05f && h < 1f) {
                        if (Hurt(a, from - _dir, false, true)) {
                            trap.Burst(to, BoltColor, 1.1f, 0.25f);
                            ArcherAudio.Play("orb_hit", to, 0.8f, 1.2f);
                            Dispose();
                            return true;
                        }
                    }
                }
                // walls, columns, stones (not the invisible room walls: like arrows, it flies over the low walls)
                if (Physics.SphereCast(from, Radius * 0.6f, _dir, out RaycastHit hit, step, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<ArcherTrap>() != trap && hit.collider.GetComponentInParent<ArcherController>() == null) {
                    trap.Burst(hit.point - _dir * 0.05f, BoltColor, 0.8f, 0.22f);
                    ArcherAudio.Play("arrow_wall_1", hit.point, 0.5f, 1.4f);
                    Dispose();
                    return true;
                }
                _t.position = to;
                _flown += step;
                if (_flown < Range) return false;
                trap.Burst(to, BoltColor, 0.5f, 0.2f);
                Dispose();
                return true;
            }

            public void Dispose() {
                if (_t != null) Destroy(_t.gameObject);
                if (_mat != null) Destroy(_mat);
                if (_trailMat != null) Destroy(_trailMat);
            }
        }

        // ------------------------------------------------------------------ pendulum
        private const float SwingAmp = 72f, SwingPeriod = 2.6f;

        private void Pendulum(ArcherController a, float dt, bool active) {
            if (_blade == null) return;
            _phase += dt;
            float w = Mathf.PI * 2f / SwingPeriod;
            float s = Mathf.Sin(_phase * w);
            float angle = SwingAmp * s;
            _blade.localRotation = Quaternion.Euler(angle, 0f, 0f);
            // a whoosh as it passes the bottom
            if (Mathf.Sign(s) != Mathf.Sign(_prevSwing) && active) ArcherAudio.Play("dash", _blade.position + Vector3.down * 1.1f, 0.45f, 0.75f);
            _prevSwing = s;
            if (!active || a == null || a.IsDead) return;
            // the crescent: around a point 0.95 m under the hinge, 0.46 m across, the blade 0.1 m thick
            Vector3 c = _blade.TransformPoint(new Vector3(0f, -0.95f, 0f));
            Vector3 bladeX = _blade.right;
            Vector3 feet = a.transform.position;
            for (float y = 0.12f; y <= 0.9f; y += 0.26f) {
                Vector3 p = feet + Vector3.up * y;
                Vector3 d = p - c;
                float across = Mathf.Abs(Vector3.Dot(d, bladeX));
                Vector3 inPlane = d - bladeX * Vector3.Dot(d, bladeX);
                Vector3 down = -_blade.up;
                if (across > 0.05f + 0.22f || inPlane.magnitude > 0.48f || Vector3.Dot(inPlane, down) < -0.3f)
                    continue;
                // knocked along the swing
                Vector3 swing = Vector3.Cross(bladeX, down) * Mathf.Sign(Mathf.Cos(_phase * w));
                if (Hurt(a, feet - swing, true, true)) {
                    ArcherAudio.Play("arrow_hit_3", p, 0.9f, 0.7f);
                    Burst(p, new Color(1f, 0.9f, 0.75f), 0.8f, 0.18f);
                }
                break;
            }
        }

        // ------------------------------------------------------------------ small effects
        private Material Glow(Texture tex, Color color, float intensity) {
            Shader s = ArcherTrapTarget.Additive;
            if (s == null || tex == null) return null;
            var m = new Material(s) { name = "ArcherTrap glow" };
            m.SetTexture(MainTexId, tex);
            m.SetColor(ColorId, color);
            m.SetFloat(IntensityId, intensity);
            _mats.Add(m);
            return m;
        }

        private void Burst(Vector3 at, Color color, float size, float time) => _puffs.Add(new Puff(this, at, color, size, time, false));

        /// a flash facing the camera (or a ring lying on the ground) that grows and fades
        private class Puff {
            private readonly Transform _t;
            private readonly Material _mat;
            private readonly float _size, _time;
            private readonly bool _ground;
            private float _age;

            public Puff(ArcherTrap trap, Vector3 at, Color color, float size, float time, bool ground) {
                _size = size; _time = time; _ground = ground;
                _mat = trap.Glow(ground ? ArcherTrapTarget.RingTex : ArcherTrapTarget.GlowTex, color, 0f);
                if (_mat == null) return;
                _t = ArcherStaff.Quad("TrapFlash", null, _mat, 0.1f);
                _t.position = at;
                if (ground) _t.rotation = Quaternion.Euler(90f, 0f, 0f);
            }

            public bool Tick(float dt) {
                if (_t == null) return true;
                _age += dt;
                float k = Mathf.Clamp01(_age / _time);
                float o = 1f - (1f - k) * (1f - k);
                if (!_ground && Camera.main != null) _t.rotation = Camera.main.transform.rotation;
                _t.localScale = Vector3.one * (_size * Mathf.Lerp(0.25f, 1f, o));
                _mat.SetFloat(IntensityId, (_ground ? 1.6f : 3f) * (1f - k) * (1f - k));
                if (k < 1f) return false;
                Dispose();
                return true;
            }

            public void Dispose() {
                if (_t != null) Destroy(_t.gameObject);
            }
        }
    }

    /// what all traps share: the archer they hurt and the textures / shader of their glows
    public static class ArcherTrapTarget {
        public static ArcherController Archer;
        public static Shader Additive;
        public static Texture2D GlowTex, TrailTex, RingTex;
    }
}
