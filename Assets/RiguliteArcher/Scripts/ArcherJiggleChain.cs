using System.Collections.Generic;
using UnityEngine;

namespace Art.RiguliteArcher {
    /// Secondary motion for the cape and scarf tails: a damped spring chain simulated in small fixed substeps
    /// (stable at any frame rate). On top of the spring back to the animated pose it adds air resistance from the
    /// character's own motion (cloth streams back while running), lift at speed, and a travelling flutter wave.
    /// Runs after the Animator (LateUpdate); the bones are not keyed in the clips.
    ///
    /// Collisions are solved as a rotation of each bone around its root (stay on the bone-length sphere AND
    /// outside the plane), so a push out of the body / cape is never undone by the length projection:
    ///  - body: no bone tip goes further in toward the chest than in the animated pose (per-bone inward direction);
    ///  - scarf vs cape: scarf tips stay at least as far outside the cape sheet as in the animated pose;
    ///  - the two cape chains (one skinned sheet) are coupled so the middle of the cape never sinks into the back.
    [DefaultExecutionOrder(100)]
    public class ArcherJiggleChain : MonoBehaviour {
        public enum Preset { Auto, Cape, Scarf, Custom }

        [SerializeField] private Transform[] _bones;
        [SerializeField] private Transform[] _colliders;
        [SerializeField] private float[] _colliderRadii;
        [Tooltip("Auto picks Scarf or Cape settings from the bone names; Custom uses the values below")]
        [SerializeField] private Preset _preset = Preset.Auto;

        [Header("Spring (Custom)")]
        [Tooltip("Pull back to the animated pose at the root bone and at the tip, 1/s²")]
        [SerializeField] private float _rootStiffness = 140f;
        [SerializeField] private float _tipStiffness = 45f;
        [Tooltip("Damping of the cloth's own wobble, 1/s")]
        [SerializeField] private float _damping = 5f;
        [SerializeField] private float _gravity = 2f;
        [SerializeField] private float _maxAngle = 85f;

        [Header("Running (Custom)")]
        [Tooltip("Air resistance: how strongly the cloth streams back from the character's motion")]
        [SerializeField] private float _airDrag = 3.2f;
        [Tooltip("Upward lift at full run speed")]
        [SerializeField] private float _lift = 4f;
        [Tooltip("Flutter strength at full run speed, travelling from root to tip")]
        [SerializeField] private float _flutter = 9f;
        [SerializeField] private float _flutterFreq = 13f;
        [SerializeField] private float _flutterPhasePerBone = 1.2f;
        [SerializeField] private float _fullSpeed = 2.6f;

        [Header("Collision")]
        [Tooltip("How far a bone tip may move in toward the body past its animated pose, metres")]
        [SerializeField] private float _bodyMargin = 0.01f;
        [Tooltip("Scarf tails keep at least this distance outside the cape sheet")]
        [SerializeField] private float _capeClearance = 0.06f;
        [Tooltip("How strongly the two cape halves are pulled to the same deflection (keeps the sheet's middle off the back)")]
        [SerializeField, Range(0f, 1f)] private float _capeCoupling = 0.7f;
        [Tooltip("A root turn bigger than this in one frame (dash / roll snap) carries the cloth along instead of dragging it through the body")]
        [SerializeField] private float _snapTurnAngle = 30f;

        private const float Step = 1f / 120f;

        // captured once from the bind pose (never re-captured: the bones keep last frame's bent rotation)
        [System.NonSerialized] private Quaternion[] _restLocal;
        [System.NonSerialized] private Vector3[] _tipLocal;
        [System.NonSerialized] private Vector3[] _inLocal;      // per bone: inward (toward the body) direction, in chest space
        [System.NonSerialized] private float[] _len;
        [System.NonSerialized] private bool _captured;

        [System.NonSerialized] private Vector3[] _pos, _prev;
        [System.NonSerialized] private Vector3 _lastRoot, _charVel;
        [System.NonSerialized] private Quaternion _lastRootRot;
        [System.NonSerialized] private float _phase, _seed;
        [System.NonSerialized] private bool _init, _isCape;

        // per-frame
        [System.NonSerialized] private Vector3[] _restHeads, _restTips, _curRest;
        [System.NonSerialized] private Vector3 _moveDir, _side;
        [System.NonSerialized] private float _speed01, _h;
        [System.NonSerialized] private int _steps;

        // leader (first enabled chain on the character) runs all chains: capes coupled, then scarves
        [System.NonSerialized] private readonly List<ArcherJiggleChain> _all = new();
        [System.NonSerialized] private List<ArcherJiggleChain> _capes, _scarves;
        [System.NonSerialized] private GameObject _capeMesh;
        [System.NonSerialized] private ArcherJiggleChain[] _capesForCollision;   // set on scarf chains by the leader
        [System.NonSerialized] private float _capeSign;                          // scarf: fixed outward sign of the cape normal

        public void Setup(Transform[] bones, Transform[] colliders, float[] radii) {
            _bones = bones;
            _colliders = colliders;
            _colliderRadii = radii;
        }

        private bool Valid => _bones != null && _bones.Length >= 2 && System.Array.TrueForAll(_bones, b => b != null);
        private Transform Chest => _bones[0].parent != null ? _bones[0].parent : transform;

        private void ApplyPreset() {
            Preset p = _preset;
            _isCape = !_bones[0].name.StartsWith("Scarf");
            if (p == Preset.Custom) return;
            if (p == Preset.Auto)
                p = _isCape ? Preset.Cape : Preset.Scarf;
            if (p == Preset.Scarf) {
                // light tails: stream out clearly behind the runner and wave, but stay on top of the cape
                _isCape = false;
                _rootStiffness = 110f; _tipStiffness = 34f; _damping = 6f; _gravity = 1.4f; _maxAngle = 95f;
                _airDrag = 2.8f; _lift = 4f; _flutter = 9f; _flutterFreq = 14f; _flutterPhasePerBone = 1.3f;
            } else {
                _isCape = true;
                _rootStiffness = 200f; _tipStiffness = 80f; _damping = 9f; _gravity = 2f; _maxAngle = 60f;
                _airDrag = 1.4f; _lift = 1.5f; _flutter = 3f; _flutterFreq = 11f; _flutterPhasePerBone = 1.0f;
            }
        }

        /// Bind pose, captured once. The last bone's tip is measured from the skinned mesh (the end of the tail /
        /// hem), not guessed, so the very end of the cloth is collided too.
        private void CaptureRest() {
            int n = _bones.Length;
            _restLocal = new Quaternion[n];
            _tipLocal = new Vector3[n];
            _inLocal = new Vector3[n];
            _len = new float[n];
            for (int i = 0; i < n; i++) _restLocal[i] = _bones[i].localRotation;
            Transform chest = Chest;
            for (int i = 0; i < n; i++) {
                Vector3 head = _bones[i].position;
                Vector3 tipWorld = i + 1 < n ? _bones[i + 1].position : MeasureLastTip();
                _tipLocal[i] = _bones[i].InverseTransformPoint(tipWorld);
                _len[i] = (tipWorld - head).magnitude;
                Vector3 seg = (tipWorld - head).normalized;
                Vector3 inward = Vector3.ProjectOnPlane(chest.position + Vector3.up * 0.05f - tipWorld, seg);
                if (inward.sqrMagnitude < 1e-8f) inward = transform.forward;
                _inLocal[i] = chest.InverseTransformDirection(inward.normalized);
            }
            _captured = true;
        }

        private Vector3 MeasureLastTip() {
            int n = _bones.Length;
            Transform last = _bones[n - 1];
            Vector3 head = last.position;
            Vector3 guess = head + (head - _bones[n - 2].position);
            Vector3 dir = (guess - head).normalized;
            float best = (guess - head).magnitude;
            Transform root = transform;
            foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
                Transform[] bones = smr.bones;
                int bi = System.Array.IndexOf(bones, last);
                if (bi < 0 || smr.sharedMesh == null || !smr.sharedMesh.isReadable) continue;
                var baked = new Mesh();
                smr.BakeMesh(baked);
                Vector3[] v = baked.vertices;
                BoneWeight[] w = smr.sharedMesh.boneWeights;
                for (int k = 0; k < v.Length && k < w.Length; k++) {
                    float wt = (w[k].boneIndex0 == bi ? w[k].weight0 : 0f) + (w[k].boneIndex1 == bi ? w[k].weight1 : 0f)
                               + (w[k].boneIndex2 == bi ? w[k].weight2 : 0f) + (w[k].boneIndex3 == bi ? w[k].weight3 : 0f);
                    if (wt < 0.5f) continue;
                    float d = Vector3.Dot(smr.transform.TransformPoint(v[k]) - head, dir);
                    if (d > best) best = d;
                }
                Destroy(baked);
            }
            return head + dir * best;
        }

        private void RestoreRest() {
            if (!_captured || _bones == null) return;
            for (int i = 0; i < _bones.Length && i < _restLocal.Length; i++)
                if (_bones[i] != null) _bones[i].localRotation = _restLocal[i];
        }

        private void ResetParticles() {
            int n = _bones.Length;
            RestoreRest();
            _pos = new Vector3[n];
            _prev = new Vector3[n];
            _restHeads = new Vector3[n];
            _restTips = new Vector3[n];
            _curRest = new Vector3[n];
            for (int i = 0; i < n; i++) _pos[i] = _bones[i].TransformPoint(_tipLocal[i]);
            _lastRoot = transform.position;
            _lastRootRot = transform.rotation;
            _charVel = Vector3.zero;
            // same phase for every chain of this character, so the cape halves and scarf tails stay coherent
            _seed = (transform.GetInstanceID() & 0xff) * 0.0245f;
            _phase = 0f;
            _init = true;
        }

        private void Init() {
            ApplyPreset();
            if (!_captured) CaptureRest();
            ResetParticles();
            if (_isCape) AddArmColliders();
        }

        /// the cape covers the back: keep it off the forearms / hands when the arms swing back (dash, jump)
        private void AddArmColliders() {
            var cols = new List<Transform>(_colliders ?? new Transform[0]);
            var radii = new List<float>(_colliderRadii ?? new float[0]);
            while (radii.Count < cols.Count) radii.Add(0.05f);
            foreach (Transform t in transform.GetComponentsInChildren<Transform>(true)) {
                float r = t.name is "LeftHand" or "RightHand" ? 0.06f : t.name is "LeftLowerArm" or "RightLowerArm" ? 0.05f : 0f;
                if (r > 0f && !cols.Contains(t)) { cols.Add(t); radii.Add(r); }
            }
            _colliders = cols.ToArray();
            _colliderRadii = radii.ToArray();
        }

        private void OnEnable() => _init = false;

        private void OnDisable() => RestoreRest();

        // ------------------------------------------------------------------ leader
        private void LateUpdate() {
            GetComponents(_all);
            ArcherJiggleChain leader = null;
            foreach (var c in _all) if (c.isActiveAndEnabled && c.Valid) { leader = c; break; }
            if (leader != this)
                return;
            _capes ??= new List<ArcherJiggleChain>();
            _scarves ??= new List<ArcherJiggleChain>();
            _capes.Clear();
            _scarves.Clear();
            foreach (var c in _all) {
                if (!c.isActiveAndEnabled || !c.Valid) continue;
                if (!c._init) c.Init();
                (c._isCape ? _capes : _scarves).Add(c);
            }
            if (_capeMesh == null)
                foreach (Transform t in GetComponentsInChildren<Transform>(true))
                    if (t.name == "Archer_Cape") { _capeMesh = t.gameObject; break; }

            float rawDt = Time.deltaTime;
            float dt = Mathf.Min(rawDt, 1f / 20f);
            if (dt <= 0f) return;

            // capes: both halves bone by bone, coupled
            int capeBones = int.MaxValue;
            foreach (var c in _capes) { c.BeginFrame(dt, rawDt); c._capesForCollision = null; capeBones = Mathf.Min(capeBones, c._bones.Length); }
            if (_capes.Count > 0) {
                for (int i = 0; i < capeBones; i++) {
                    foreach (var c in _capes) c.IntegrateBone(i);
                    if (_capes.Count == 2) CoupleCape(_capes[0], _capes[1], i);
                    foreach (var c in _capes) c.ApplyBone(i);
                }
            }

            bool capeOn = _capeMesh != null && _capeMesh.activeInHierarchy && _capes.Count >= 2;
            foreach (var s in _scarves) {
                s._capesForCollision = capeOn ? _capes.ToArray() : null;
                s.BeginFrame(dt, rawDt);
                for (int i = 0; i < s._bones.Length; i++) { s.IntegrateBone(i); s.ApplyBone(i); }
            }
        }

        private void CoupleCape(ArcherJiggleChain a, ArcherJiggleChain b, int i) {
            Vector3 da = a._pos[i] - a._curRest[i], db = b._pos[i] - b._curRest[i];
            Vector3 avg = (da + db) * 0.5f;
            float k = _capeCoupling;
            a._pos[i] = a.Constrain(a._curRest[i] + Vector3.Lerp(da, avg, k), a._bones[i].position, a._curRest[i], a._len[i], i, out _);
            b._pos[i] = b.Constrain(b._curRest[i] + Vector3.Lerp(db, avg, k), b._bones[i].position, b._curRest[i], b._len[i], i, out _);
            Vector3 va = a._prev[i], vb = b._prev[i], vavg = (va + vb) * 0.5f;
            a._prev[i] = Vector3.Lerp(va, vavg, k);
            b._prev[i] = Vector3.Lerp(vb, vavg, k);
        }

        // ------------------------------------------------------------------ per chain
        private void BeginFrame(float dt, float rawDt) {
            int n = _bones.Length;
            Vector3 root = transform.position;
            if ((root - _lastRoot).sqrMagnitude > 4f) ResetParticles();   // teleport

            // a snap turn (dash / roll faces the new direction instantly): carry the cloth around with the body
            Quaternion dRot = transform.rotation * Quaternion.Inverse(_lastRootRot);
            dRot.ToAngleAxis(out float turn, out _);
            if (turn > 180f) turn = 360f - turn;
            if (turn > _snapTurnAngle) {
                Vector3 pivot = root;
                for (int i = 0; i < n; i++) {
                    _pos[i] = pivot + dRot * (_pos[i] - pivot);
                    _prev[i] = dRot * _prev[i];
                }
            }
            _lastRootRot = transform.rotation;

            // character velocity (real frame time, so a hitch doesn't inflate it), smoothed
            Vector3 v = (root - _lastRoot) / Mathf.Max(rawDt, 1e-4f);
            _lastRoot = root;
            _charVel = Vector3.Lerp(_charVel, v, 1f - Mathf.Exp(-14f * dt));
            Vector3 flat = new Vector3(_charVel.x, 0f, _charVel.z);
            _speed01 = Mathf.Clamp01(flat.magnitude / Mathf.Max(_fullSpeed, 0.01f));
            _moveDir = flat.sqrMagnitude > 1e-4f ? flat.normalized : transform.forward;
            _side = Vector3.Cross(Vector3.up, _moveDir);
            _phase += dt * _flutterFreq * Mathf.Lerp(0.35f, 1f, _speed01);
            _steps = Mathf.Clamp(Mathf.CeilToInt(dt / Step), 1, 8);
            _h = dt / _steps;

            // the animated pose of the whole chain (bones are not keyed, so this is the bind pose under the chest)
            for (int i = 0; i < n; i++) _bones[i].localRotation = _restLocal[i];
            for (int i = 0; i < n; i++) { _restHeads[i] = _bones[i].position; _restTips[i] = _bones[i].TransformPoint(_tipLocal[i]); }
            if (_capesForCollision != null && _capeSign == 0f) ComputeCapeSign();
        }

        private void IntegrateBone(int i) {
            int n = _bones.Length;
            Transform b = _bones[i];
            b.localRotation = _restLocal[i];
            Vector3 boneRoot = b.position;
            Vector3 rest = b.TransformPoint(_tipLocal[i]);
            _curRest[i] = rest;
            float len = _len[i];
            float along = n > 1 ? i / (float)(n - 1) : 1f;
            float k = Mathf.Lerp(_rootStiffness, _tipStiffness, along);
            float wave = Mathf.Sin(_phase - i * _flutterPhasePerBone + _seed);
            float wave2 = Mathf.Cos(_phase * 0.63f - i * _flutterPhasePerBone * 0.8f + _seed * 1.7f);
            // cape: a ripple travelling down the sheet (up/back), barely sideways; scarf tails may wave sideways
            Vector3 flutterDir = _isCape
                ? (Vector3.up * wave - _moveDir * (0.5f * wave)) + _side * (0.12f * wave2)
                : _side * wave + Vector3.up * (0.4f * wave2);
            Vector3 flutter = flutterDir * (_flutter * _speed01 * (0.3f + 0.7f * along));
            Vector3 lift = Vector3.up * (_lift * _speed01 * along);

            // the bone root is fixed for this frame: keep the particle valid before simulating
            _pos[i] = Constrain(_pos[i], boneRoot, rest, len, i, out _);
            for (int s = 0; s < _steps; s++) {
                Vector3 p = _pos[i];
                Vector3 vel = _prev[i];   // _prev holds the particle velocity
                Vector3 acc = k * (rest - p)
                              - _damping * (vel - _charVel)       // own wobble damping (does not fight following)
                              - _airDrag * vel                    // air resistance: cloth streams back when moving
                              + Vector3.down * _gravity + lift + flutter;
                vel += acc * _h;
                Vector3 next = Constrain(p + vel * _h, boneRoot, rest, len, i, out Vector3 contactN);
                Vector3 nv = (next - p) / _h;
                if (contactN != Vector3.zero) {
                    // a contact stops motion into the obstacle but doesn't fling the cloth back out (no buzz)
                    float vnWant = Mathf.Max(Vector3.Dot(vel, contactN), 0f);
                    nv += contactN * (vnWant - Vector3.Dot(nv, contactN));
                }
                _prev[i] = Vector3.ClampMagnitude(nv, 12f);
                _pos[i] = next;
            }
        }

        private void ApplyBone(int i) {
            Transform b = _bones[i];
            b.localRotation = _restLocal[i];
            Vector3 boneRoot = b.position;
            float len = Mathf.Max(_len[i], 1e-5f);
            Vector3 dir = (_pos[i] - boneRoot) / len;
            Vector3 restDir = (_curRest[i] - boneRoot) / len;
            b.rotation = Quaternion.FromToRotation(restDir, dir) * b.rotation;
        }

        // ------------------------------------------------------------------ constraints
        /// Rotate p around boneRoot (staying on the length sphere) so that it is at least minDist on the
        /// positive side of the plane (planePoint, n). Returns true if it moved.
        private static bool KeepOutside(ref Vector3 p, Vector3 boneRoot, float len, Vector3 planePoint, Vector3 n, float minDist) {
            Vector3 v = p - boneRoot;
            float want = minDist - Vector3.Dot(boneRoot - planePoint, n);   // normal component v must reach
            float vn = Vector3.Dot(v, n);
            if (vn >= want) return false;
            if (want >= len) { p = boneRoot + n * len; return true; }
            if (want <= -len) return false;
            Vector3 vt = v - n * vn;
            if (vt.sqrMagnitude < 1e-10f) vt = Vector3.ProjectOnPlane(Vector3.down, n);
            if (vt.sqrMagnitude < 1e-10f) vt = Vector3.ProjectOnPlane(Vector3.forward, n);
            p = boneRoot + n * want + vt.normalized * Mathf.Sqrt(len * len - want * want);
            return true;
        }

        private Vector3 Constrain(Vector3 p, Vector3 boneRoot, Vector3 rest, float len, int i, out Vector3 contactN) {
            contactN = Vector3.zero;
            if (_colliders != null)
                for (int c = 0; c < _colliders.Length; c++) {
                    if (_colliders[c] == null || _colliderRadii == null || c >= _colliderRadii.Length) continue;
                    Vector3 d = p - _colliders[c].position;
                    float r = _colliderRadii[c];
                    if (d.sqrMagnitude < r * r && d.sqrMagnitude > 1e-10f) {
                        p = _colliders[c].position + d.normalized * r;
                        contactN = d.normalized;
                    }
                }

            // length + angle limit, measured against the true animated pose of this bone
            Vector3 restDir = (_restTips[i] - _restHeads[i]).normalized;
            Vector3 dir = p - boneRoot;
            dir = dir.sqrMagnitude > 1e-10f ? dir.normalized : restDir;
            float ang = Vector3.Angle(restDir, dir);
            if (ang > _maxAngle)
                dir = Vector3.Slerp(restDir, dir, _maxAngle / ang);
            p = boneRoot + dir * len;

            // body: never further in toward the chest than the animated pose (+ margin), solved on the sphere
            Vector3 inward = Chest.TransformDirection(_inLocal[i]);
            if (KeepOutside(ref p, boneRoot, len, _restTips[i], -inward, -_bodyMargin))
                contactN = -inward;

            // scarf over the cape, last so nothing undoes it
            if (_capesForCollision != null && PushOutOfCape(ref p, boneRoot, len, i, out Vector3 cn))
                contactN = cn;
            return p;
        }

        /// The cape sheet near a point: closest spot on the mid-line between the L and R cape chains, and its normal
        /// (sign fixed per character: the cross product keeps a consistent side while the sheet isn't folded over).
        private static bool CapeFrame(ArcherJiggleChain l, ArcherJiggleChain r, Vector3 point, bool rest, float sign,
            out float signed, out Vector3 normal, out Vector3 onSheet, out float offSheet) {
            signed = 0f; normal = Vector3.zero; offSheet = float.MaxValue; onSheet = point;
            int n = Mathf.Min(l._bones.Length, r._bones.Length);
            float bestHalf = 0f;
            for (int j = 0; j < n; j++) {
                Vector3 l0 = rest ? l._restHeads[j] : l._bones[j].position, r0 = rest ? r._restHeads[j] : r._bones[j].position;
                Vector3 l1 = rest ? l._restTips[j] : l._pos[j], r1 = rest ? r._restTips[j] : r._pos[j];
                Vector3 m0 = (l0 + r0) * 0.5f, m1 = (l1 + r1) * 0.5f;
                Vector3 seg = m1 - m0;
                float t = Mathf.Clamp01(Vector3.Dot(point - m0, seg) / Mathf.Max(seg.sqrMagnitude, 1e-6f));
                Vector3 c = m0 + seg * t;
                Vector3 across = Vector3.Lerp(l0 - r0, l1 - r1, t);
                Vector3 nrm = Vector3.Cross(seg, across);
                if (nrm.sqrMagnitude < 1e-10f) continue;
                nrm = nrm.normalized * sign;
                float d = Vector3.ProjectOnPlane(point - c, nrm).magnitude;
                if (d < offSheet) { offSheet = d; onSheet = c; normal = nrm; bestHalf = across.magnitude * 0.5f; }
            }
            if (normal == Vector3.zero) return false;
            signed = Vector3.Dot(point - onSheet, normal);
            offSheet -= bestHalf;   // > 0: beyond the sheet's side edges
            return true;
        }

        private void ComputeCapeSign() {
            ArcherJiggleChain l = _capesForCollision[0], r = _capesForCollision[1];
            Vector3 body = l.Chest.position;
            Vector3 m0 = (l._restHeads[0] + r._restHeads[0]) * 0.5f, m1 = (l._restTips[0] + r._restTips[0]) * 0.5f;
            Vector3 nrm = Vector3.Cross(m1 - m0, l._restHeads[0] - r._restHeads[0]);
            _capeSign = Vector3.Dot(nrm, (m0 + m1) * 0.5f - body) >= 0f ? 1f : -1f;
        }

        /// Keep a scarf particle at least as far outside the cape as it is in the animated pose. The cape is curved
        /// around the back, so the line between its chains lies inside the cloth: measuring against the rest layering
        /// accounts for that bulge automatically. Fades out past the sheet's side edges instead of switching off.
        private bool PushOutOfCape(ref Vector3 p, Vector3 boneRoot, float len, int i, out Vector3 n) {
            n = Vector3.zero;
            if (_isCape || _capesForCollision == null || _capesForCollision.Length < 2 || _capeSign == 0f)
                return false;
            ArcherJiggleChain l = _capesForCollision[0], r = _capesForCollision[1];
            if (l._pos == null || r._pos == null || l._restTips == null || r._restTips == null)
                return false;
            if (!CapeFrame(l, r, _restTips[i], true, _capeSign, out float restSigned, out _, out _, out _))
                return false;
            float need = Mathf.Max(restSigned - 0.005f, _capeClearance);
            if (!CapeFrame(l, r, p, false, _capeSign, out float signed, out Vector3 nrm, out Vector3 onSheet, out float offSheet))
                return false;
            float edge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(offSheet / 0.06f));
            if (edge <= 0f || signed < -0.3f) return false;
            if (!KeepOutside(ref p, boneRoot, len, onSheet, nrm, need * edge)) return false;
            n = nrm;
            return true;
        }
    }
}
