using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackWisp = RSG.Archer.Characters.ArcherWispEnemy;
using PackVisual = RSG.Archer.Characters.ArcherCharacterVisual;

namespace Art.RiguliteArcher {
    /// The Wisp as a piece of fire. The author's idea: it is a small flame, its tail is a tongue of fire that
    /// wriggles, and the effects around it support that; it must not shine like the Gel.
    /// Nothing in the pack changes: the pack's glossy body is hidden (its eye, skeleton and animation stay) and
    /// a flame is built on the Body bone instead:
    ///  - one mesh, shared by every Wisp: a round body and five tongues (a long tail and smaller licks), drawn
    ///    by RiguliteArcher/Wisp Fire: matte, four flat tones, hot in the middle and dark at the outline;
    ///    the tongues wriggle in the shader and lean against the motion (a spring here, so they overshoot);
    ///  - flamelets: small bent tongues of the same fire that break off the tail and the licks, wriggle,
    ///    rise, draw out thin and are gone (mesh particles in the same shader; not drops flying up), sparks,
    ///    a soft glow around the body and a pool of light on the ground (instead of a shadow).
    /// The pack's hit flash, charge and defeat reach the flame through the same material properties
    /// (ArcherCharacterVisual): charging draws the flame up, on defeat it shrinks into the body and goes out.
    [DefaultExecutionOrder(110)]   // after ArcherCharacterVisual and ArcherWispStrain
    public class ArcherWispFlame : MonoBehaviour {
        [Tooltip("How far the flame trails behind, metres per m/s of speed")]
        [SerializeField] private float _lean = 0.1f;
        [SerializeField] private float _maxLean = 0.3f;
        [SerializeField] private float _spring = 70f, _damping = 8.5f;
        [Tooltip("Small tongues that break off the tail: per second and per metre flown")]
        [SerializeField] private float _flamelets = 3.2f, _flameletsPerMetre = 3f;
        [Tooltip("Seconds between the ones that break off the smaller licks")]
        [SerializeField] private Vector2 _lickEvery = new(0.3f, 0.75f);
        [SerializeField] private float _sparks = 5f;
        [SerializeField] private float _glowSize = 1.25f, _groundSize = 1.7f;

        private const float BodyRadius = 0.2f;
        private static readonly Vector2 LickSize = new(0.17f, 0.3f);       // a flamelet's length, metres
        private static readonly Vector3 TailTip = new(0f, 0.8f, -0.32f);   // the long tongue's tip at rest, from the body's middle
        private static readonly int BendId = Shader.PropertyToID("_WispBend");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int ChargeId = Shader.PropertyToID("_Charge");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        private static Mesh _flameMesh, _lickMesh;
        private static readonly List<Vector3> Tips = new();   // the tongues' tips at rest, the tail first
        private static Material _fireMat, _hiddenMat, _flameletMat, _glowMat, _groundMat, _sparkMat;

        private PackWisp _wisp;
        private Transform _flame, _glow, _ground, _emitter;
        private MeshRenderer _renderer;
        private ParticleSystem _lets, _embers;
        private MaterialPropertyBlock _block;
        private Vector3 _last, _velocity, _bend, _bendVelocity;
        private float _seed, _out, _nextLick;
        private bool _dead;
        private Camera _cam;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() {
            _flameMesh = _lickMesh = null;
            Tips.Clear();
            _fireMat = _hiddenMat = _flameletMat = _glowMat = _groundMat = _sparkMat = null;
        }

        private void Awake() {
            _wisp = GetComponent<PackWisp>();
            var visual = GetComponent<PackVisual>();
            var skin = GetComponentInChildren<SkinnedMeshRenderer>();
            Transform body = Find(transform, "Body");
            if (_wisp == null || skin == null || body == null || !Shared()) {
                enabled = false;
                return;
            }
            // the pack's glossy body goes; the eye (the other material of the same mesh) stays
            Material[] mats = skin.sharedMaterials;
            bool hidden = false;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && mats[i].shader != null && mats[i].shader.name.EndsWith("Wisp Flame")) { mats[i] = _hiddenMat; hidden = true; }
            if (!hidden) {
                enabled = false;
                return;
            }
            skin.sharedMaterials = mats;
            skin.shadowCastingMode = ShadowCastingMode.Off;   // fire lights the ground, it does not shade it
            if (_wisp.aura != null) _wisp.aura.gameObject.SetActive(false);   // the pack's petals around the body

            // the flame rides the Body bone, turned and sized as the Wisp itself (whatever the bone's own axes are)
            var go = new GameObject("WispFlame");
            _flame = go.transform;
            _flame.SetParent(body, false);
            _flame.localRotation = Quaternion.Inverse(Quaternion.Inverse(transform.rotation) * body.rotation);
            float scale = 1f;
            for (Transform t = body; t != null && t != transform; t = t.parent) scale *= t.localScale.x;
            _flame.localScale = Vector3.one / Mathf.Max(1e-4f, Mathf.Abs(scale));
            go.AddComponent<MeshFilter>().sharedMesh = _flameMesh;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _fireMat;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            if (visual != null) {
                var list = new List<Renderer>(visual.renderers ?? new Renderer[0]) { _renderer };
                visual.renderers = list.ToArray();   // the pack's hit flash, charge and dissolve reach the flame too
            }
            _block = new MaterialPropertyBlock();
            _seed = Random.value * 100f;

            _glow = ArcherStaff.Quad("WispGlow", transform, _glowMat, _glowSize);
            _ground = ArcherStaff.Quad("WispGroundLight", transform, _groundMat, _groundSize);
            _ground.localPosition = new Vector3(0f, 0.04f, 0f);
            _ground.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var em = new GameObject("WispFlamelets");
            _emitter = em.transform;
            _emitter.SetParent(transform, false);
            _lets = Flamelets(em);
            _embers = Sparks(transform);
            _lets.Play();
            _embers.Play();

            _last = transform.position;
            _wisp.Defeated += OnDefeated;
        }

        private void OnDestroy() {
            if (_wisp != null) _wisp.Defeated -= OnDefeated;
        }

        private void OnDefeated(PackEnemy enemy) {
            _dead = true;
            if (_lets != null) {
                // the last breath: a puff of flamelets and sparks, then nothing more
                var e = _lets.emission; e.enabled = false;
                _lets.Emit(9);
                e = _embers.emission; e.enabled = false;
                _embers.Emit(18);
            }
        }

        private void LateUpdate() {
            if (_flame == null)
                return;
            float dt = Time.deltaTime;
            if (dt > 1e-5f) {
                // the flame trails behind and swings back past the middle when the Wisp stops (a spring)
                Vector3 v = (transform.position - _last) / dt;
                _last = transform.position;
                if (v.sqrMagnitude > 400f) v = Vector3.zero;   // a teleport, not a move
                _velocity = Vector3.Lerp(_velocity, v, 1f - Mathf.Exp(-12f * dt));
                Vector3 target = Vector3.ClampMagnitude(-_velocity * _lean, _maxLean);
                float step = Mathf.Min(dt, 0.033f);
                _bendVelocity += ((target - _bend) * _spring - _bendVelocity * _damping) * step;
                _bend += _bendVelocity * step;
            }
            _renderer.GetPropertyBlock(_block);
            float dissolve = _block.GetFloat(DissolveId), charge = _block.GetFloat(ChargeId);
            _block.SetVector(BendId, _bend);
            _renderer.SetPropertyBlock(_block);

            // going out: the light fades with the flame
            _out = _dead ? Mathf.MoveTowards(_out, 1f, dt * 1.6f) : 0f;
            float alive = 1f - Mathf.Max(_out, Mathf.Clamp01(dissolve * 1.5f));
            float t = Time.time;
            float flicker = 0.9f + 0.1f * Mathf.PerlinNoise(t * 5.5f, _seed) + 0.06f * Mathf.Sin(t * 23f + _seed);
            float size = alive * flicker * (1f + 0.4f * charge);
            if (_cam == null) _cam = Camera.main;
            _glow.position = _flame.position + Vector3.up * 0.12f + _bend * 0.3f;
            if (_cam != null) _glow.rotation = _cam.transform.rotation;
            _glow.localScale = Vector3.one * (_glowSize * size);
            _ground.localScale = Vector3.one * (_groundSize * size);

            // flamelets leave the tail near its tip, wherever it has swung to
            _emitter.position = _flame.TransformPoint(TailTip * 0.82f) + _bend * 1.1f;
            if (!_dead) {
                var e = _lets.emission;
                e.rateOverTime = _flamelets * (1f + 2.2f * charge);
                e = _embers.emission;
                e.rateOverTime = _sparks * (1f + 3f * charge);
                // and now and then one breaks off a smaller lick, so they do not all file out of one point
                _nextLick -= dt * (1f + 2f * charge);
                if (_nextLick <= 0f && Tips.Count > 1 && dissolve < 0.05f) {
                    _nextLick = Random.Range(_lickEvery.x, _lickEvery.y);
                    Vector3 tip = Tips[Random.Range(1, Tips.Count)];
                    // the size and the turn are given here: left out, Emit makes the particle a metre wide
                    var at = new ParticleSystem.EmitParams {
                        position = _flame.TransformPoint(tip * 0.86f) + _bend * 0.6f,
                        startSize = Random.Range(LickSize.x, LickSize.y) * 0.85f,
                        rotation3D = new Vector3(Random.Range(-26f, 26f), Random.Range(0f, 360f), Random.Range(-26f, 26f))
                    };
                    _lets.Emit(at, 1);
                }
            }
        }

        private void OnDisable() {
            if (_glow != null) _glow.gameObject.SetActive(false);
            if (_ground != null) _ground.gameObject.SetActive(false);
        }

        private void OnEnable() {
            if (_glow != null) _glow.gameObject.SetActive(true);
            if (_ground != null) _ground.gameObject.SetActive(true);
        }

        private static Transform Find(Transform root, string name) {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        // ------------------------------------------------------------------ particles
        /// small tongues of the same fire that break off the tail and the licks. Each is a bent little tongue
        /// (LickMesh) that wriggles as the big ones do - the shader gets what the big mesh keeps in its UVs from
        /// the particle instead (the vertex streams below) - leans its own way, drifts as it rises, draws out
        /// thin and is gone. Not drops flying straight up.
        private ParticleSystem Flamelets(GameObject go) {
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.78f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(LickSize.x, LickSize.y);
            main.startRotation3D = true;                                      // each leans and faces its own way
            main.startRotationX = new ParticleSystem.MinMaxCurve(-0.45f, 0.45f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 6.2832f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(-0.45f, 0.45f);
            main.startColor = Color.white;
            main.maxParticles = 36;
            var emission = ps.emission;
            emission.rateOverTime = _flamelets;
            emission.rateOverDistance = _flameletsPerMetre;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.08f;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.22f, 0.22f);
            vel.y = new ParticleSystem.MinMaxCurve(0.42f, 0.9f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.22f, 0.22f);
            var noise = ps.noise;   // they drift sideways as they rise
            noise.enabled = true;
            noise.strength = 0.3f;
            noise.frequency = 1.3f;
            noise.scrollSpeed = 0.5f;
            var spin = ps.rotationOverLifetime;   // and turn a little about their own length
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = 0f;
            spin.y = new ParticleSystem.MinMaxCurve(-1.6f, 1.6f);
            spin.z = 0f;
            // a tongue goes out by getting thin, not by shrinking like a ball: the width goes first, the length last
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = true;
            var thin = new AnimationCurve(new Keyframe(0f, 0.75f), new Keyframe(0.16f, 1f), new Keyframe(0.62f, 0.55f), new Keyframe(1f, 0f));
            var tall = new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.22f, 1.08f), new Keyframe(0.7f, 0.9f), new Keyframe(1f, 0.25f));
            size.x = new ParticleSystem.MinMaxCurve(1f, thin);
            size.y = new ParticleSystem.MinMaxCurve(1f, tall);
            size.z = new ParticleSystem.MinMaxCurve(1f, thin);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();   // alpha is the heat (see the shader): hot when it leaves, the plain flame colour at the end
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.45f), new GradientAlphaKey(0.35f, 1f) });
            col.color = g;
            // what the shader reads from the big mesh's UVs, per particle: the wave's reach (it dies down with the
            // tongue) and "this is a tongue" in uv0.zw, and the tongue's direction in uv2
            var data = ps.customData;
            data.enabled = true;
            data.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
            data.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 2);
            data.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(0.2f, 0.26f), new Keyframe(0.7f, 0.17f), new Keyframe(1f, 0.03f))));
            data.SetVector(ParticleSystemCustomData.Custom1, 1, 1f);
            data.SetMode(ParticleSystemCustomData.Custom2, ParticleSystemCustomDataMode.Vector);
            data.SetVectorComponentCount(ParticleSystemCustomData.Custom2, 3);
            data.SetVector(ParticleSystemCustomData.Custom2, 0, 0f);
            data.SetVector(ParticleSystemCustomData.Custom2, 1, 1f);
            data.SetVector(ParticleSystemCustomData.Custom2, 2, 0f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = _lickMesh;
            r.alignment = ParticleSystemRenderSpace.World;
            r.enableGPUInstancing = false;
            // the same slots as the big mesh: uv0 = (along, 0, reach, 1), uv1 = (the particle's foot, its own phase), uv2 = direction
            r.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV, ParticleSystemVertexStream.Custom1XY,
                ParticleSystemVertexStream.Center, ParticleSystemVertexStream.StableRandomX,
                ParticleSystemVertexStream.Custom2XYZ });
            r.sharedMaterial = _flameletMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        /// bright sparks that drift up around the body
        private ParticleSystem Sparks(Transform parent) {
            ParticleSystem ps = ArcherStaff.Motes("WispSparks", parent, _sparkMat);
            ps.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.maxParticles = 40;
            var emission = ps.emission;
            emission.rateOverTime = _sparks;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.26f;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            vel.y = new ParticleSystem.MinMaxCurve(0.45f, 1.1f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 1.6f;
            noise.scrollSpeed = 0.6f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.6f, 0.8f), new Keyframe(1f, 0f)));
            return ps;
        }

        // ------------------------------------------------------------------ what every Wisp shares
        private static bool Shared() {
            if (_fireMat != null && _flameMesh != null && _glowMat != null)
                return true;
            Shader fire = Shader.Find("RiguliteArcher/Wisp Fire");
            Shader additive = Shader.Find("RiguliteArcher/Additive Glow");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            if (fire == null || additive == null || glow == null)
                return false;
            _fireMat = new Material(fire) { name = "M_WispFire" };
            _hiddenMat = new Material(fire) { name = "M_WispHidden" };
            _hiddenMat.SetFloat("_Hide", 1f);
            _flameletMat = new Material(fire) { name = "M_WispFlamelet" };
            _flameletMat.SetFloat("_HeatAlong", 0.45f);
            _flameletMat.SetFloat("_Wave", 0.22f);
            _flameletMat.SetFloat("_WaveSpeed", 6.5f);
            _flameletMat.SetFloat("_Flicker", 0.2f);
            _flameletMat.SetFloat("_Breathe", 0.01f);
            _glowMat = Additive(additive, glow, new Color(0.56f, 0.2f, 1f), 0.42f, "M_WispGlow");
            _groundMat = Additive(additive, glow, new Color(0.6f, 0.26f, 1f), 0.42f, "M_WispGroundLight");
            _sparkMat = Additive(additive, glow, new Color(1f, 0.62f, 1f), 2.2f, "M_WispSpark");
            _flameMesh = FlameMesh();
            _lickMesh = LickMesh();
            return true;
        }

        private static Material Additive(Shader shader, Texture tex, Color color, float intensity, string name) {
            var m = new Material(shader) { name = name, mainTexture = tex };
            m.SetColor(ColorId, color);
            m.SetFloat(IntensityId, intensity);
            return m;
        }

        // ------------------------------------------------------------------ the meshes
        private class Builder {
            public readonly List<Vector3> Pos = new(), Normal = new(), Axis = new();
            public readonly List<Vector4> Uv = new(), Root = new();   // Root.w: an extra phase, 0 here (a flamelet has its own)
            public readonly List<int> Tris = new();

            public int Add(Vector3 p, Vector3 n, Vector4 uv, Vector3 root, Vector3 axis) {
                Pos.Add(p); Normal.Add(n.normalized); Uv.Add(uv); Root.Add(new Vector4(root.x, root.y, root.z, 0f)); Axis.Add(axis);
                return Pos.Count - 1;
            }

            public Mesh Make(string name) {
                var m = new Mesh { name = name };
                m.SetVertices(Pos);
                m.SetNormals(Normal);
                m.SetUVs(0, Uv);
                m.SetUVs(1, Root);
                m.SetUVs(2, Axis);
                m.SetTriangles(Tris, 0);
                m.RecalculateBounds();
                Bounds b = m.bounds;
                b.Expand(0.9f);   // the tongues wave and lean beyond the mesh at rest
                m.bounds = b;
                return m;
            }
        }

        /// the body and the tongues; the Wisp looks along +Z, the origin is the middle of the body
        private static Mesh FlameMesh() {
            var b = new Builder();
            Tips.Clear();
            // the round body (the pack's eye sits on a sphere of this size)
            const int rings = 10, sides = 16;
            int first = b.Pos.Count;
            for (int r = 0; r <= rings; r++) {
                float a = Mathf.PI * r / rings;
                for (int s = 0; s < sides; s++) {
                    float f = 2f * Mathf.PI * s / sides;
                    var n = new Vector3(Mathf.Sin(a) * Mathf.Cos(f), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(f));
                    b.Add(n * BodyRadius, n, Vector4.zero, Vector3.zero, Vector3.up);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < sides; s++) {
                    int i0 = first + r * sides + s, i1 = first + r * sides + (s + 1) % sides;
                    int j0 = i0 + sides, j1 = i1 + sides;
                    b.Tris.Add(i0); b.Tris.Add(i1); b.Tris.Add(j0);
                    b.Tris.Add(i1); b.Tris.Add(j1); b.Tris.Add(j0);
                }
            // the tail: a long tongue up and back; then two at the sides, a tuft over the eye, a low one at the back
            Tongue(b, new Vector3(0f, 0.05f, -0.05f), new Vector3(0f, 0.82f, -0.57f), 0.75f, 0.88f, 0.158f, 16, 12, 0f);
            Tongue(b, new Vector3(-0.08f, 0.03f, -0.05f), new Vector3(-0.58f, 0.66f, -0.47f), 0.95f, 0.42f, 0.108f, 9, 8, 0.37f);
            Tongue(b, new Vector3(0.08f, 0.03f, -0.05f), new Vector3(0.58f, 0.66f, -0.47f), 0.95f, 0.36f, 0.102f, 9, 8, 0.71f);
            Tongue(b, new Vector3(0f, 0.11f, 0.04f), new Vector3(0f, 0.93f, -0.1f), 0.3f, 0.27f, 0.092f, 7, 8, 0.19f);
            Tongue(b, new Vector3(0f, -0.05f, -0.1f), new Vector3(0f, 0.05f, -1f), 1.15f, 0.36f, 0.104f, 9, 8, 0.53f);
            return b.Make("WispFlame");
        }

        /// one tongue: starts along dir and curls upward (curl: how much), thick at the root, a point at the tip
        private static void Tongue(Builder b, Vector3 root, Vector3 dir, float curl, float length, float radius, int rings, int sides, float phase) {
            dir.Normalize();
            Vector3 centre = root;
            int first = b.Pos.Count;
            for (int r = 0; r <= rings; r++) {
                float s = r / (float)rings;
                Vector3 axis = Vector3.Slerp(dir, Vector3.up, Mathf.Clamp01(curl * s)).normalized;
                if (r > 0) centre += axis * (length / rings);
                var uv = new Vector4(s, phase, length, 1f);
                if (r == rings) {
                    b.Add(centre, axis, uv, root, axis);
                    Tips.Add(centre);
                    break;
                }
                // a flame's outline: full near the root, then drawn out into a point
                float rad = radius * Mathf.Pow(1f - s, 0.85f) * (1f + 0.22f * Mathf.Sin(s * Mathf.PI));
                Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.x) > 0.9f ? Vector3.forward : Vector3.right).normalized;
                Vector3 up = Vector3.Cross(side, axis);
                for (int k = 0; k < sides; k++) {
                    float f = 2f * Mathf.PI * k / sides;
                    Vector3 radial = side * Mathf.Cos(f) + up * Mathf.Sin(f);
                    b.Add(centre + radial * rad, radial + axis * 0.22f, uv, root, axis);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int k = 0; k < sides; k++) {
                    int i0 = first + r * sides + k, i1 = first + r * sides + (k + 1) % sides;
                    if (r == rings - 1) {
                        b.Tris.Add(i0); b.Tris.Add(first + rings * sides); b.Tris.Add(i1);
                    } else {
                        int j0 = i0 + sides, j1 = i1 + sides;
                        b.Tris.Add(i0); b.Tris.Add(j0); b.Tris.Add(i1);
                        b.Tris.Add(i1); b.Tris.Add(j0); b.Tris.Add(j1);
                    }
                }
        }

        /// a flamelet: a small bent tongue one unit long that stands on the origin. A point at both ends (it has
        /// broken off), fullest a third of the way up, leaning one way at the foot and hooking over the other way
        /// at the tip; flatter than it is wide, so from the side it is a sliver.
        private static Mesh LickMesh() {
            var b = new Builder();
            const int rings = 9, sides = 6;
            Vector3 centre = Vector3.zero;
            for (int r = 0; r <= rings; r++) {
                float u = r / (float)rings;
                float lean = Mathf.Lerp(-0.4f, 1.05f, u * u);   // radians from straight up, toward +X
                var axis = new Vector3(Mathf.Sin(lean), Mathf.Cos(lean), 0f);
                if (r > 0) centre += axis / rings;
                float rad = 0.23f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.55f))), 0.85f);   // sin(pi) is a hair below zero
                var side = new Vector3(axis.y, -axis.x, 0f);
                for (int k = 0; k < sides; k++) {
                    float f = 2f * Mathf.PI * k / sides;
                    Vector3 radial = side * Mathf.Cos(f) + Vector3.forward * (Mathf.Sin(f) * 0.6f);
                    Vector3 normal = side * Mathf.Cos(f) + Vector3.forward * (Mathf.Sin(f) / 0.6f);
                    b.Add(centre + radial * rad, normal.normalized + axis * (u < 0.28f ? -0.45f : 0.25f), new Vector4(u, 0f, 0f, 0f), Vector3.zero, Vector3.up);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int k = 0; k < sides; k++) {
                    int i0 = r * sides + k, i1 = r * sides + (k + 1) % sides;
                    int j0 = i0 + sides, j1 = i1 + sides;
                    b.Tris.Add(i0); b.Tris.Add(j0); b.Tris.Add(i1);
                    b.Tris.Add(i1); b.Tris.Add(j0); b.Tris.Add(j1);
                }
            return b.Make("WispFlamelet");
        }
    }
}
