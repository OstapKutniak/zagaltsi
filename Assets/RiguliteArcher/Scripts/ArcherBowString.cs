using UnityEngine;

namespace Art.RiguliteArcher {
    /// Bends the static Bow_String mesh into a V: the middle of the string follows the nock point (drawing hand)
    /// while drawn, and snaps back with a short damped vibration on release. The string ends stay on the bow tips.
    [DefaultExecutionOrder(150)]   // after ArcherController.LateUpdate positioned the hand / nocked arrow
    [RequireComponent(typeof(MeshFilter))]
    public class ArcherBowString : MonoBehaviour {
        [SerializeField] private float _maxPull = 0.42f;
        [SerializeField] private float _followSharpness = 35f;
        [Tooltip("Release vibration: spring 1/s² and damping 1/s")]
        [SerializeField] private float _snapStiffness = 1400f;
        [SerializeField] private float _snapDamping = 14f;

        private Mesh _mesh;
        private Vector3[] _rest, _work;
        private float[] _weight;
        private Vector3 _restMid;
        private Vector3 _offset, _vel;   // local space
        private bool _pulling;
        private Vector3 _targetWorld;
        private bool _dirty;

        private void Awake() {
            var mf = GetComponent<MeshFilter>();
            _mesh = Instantiate(mf.sharedMesh);
            _mesh.name = mf.sharedMesh.name + " (drawn)";
            _mesh.MarkDynamic();
            mf.sharedMesh = _mesh;
            _rest = _mesh.vertices;
            _work = (Vector3[])_rest.Clone();
            Bounds b = _mesh.bounds;
            int axis = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
            float min = b.min[axis], max = b.max[axis];
            _weight = new float[_rest.Length];
            for (int i = 0; i < _rest.Length; i++) {
                float t = Mathf.InverseLerp(min, max, _rest[i][axis]);
                _weight[i] = 1f - Mathf.Abs(2f * t - 1f);   // 0 at the tips, 1 in the middle
            }
            _restMid = b.center;
        }

        /// Hold the string at this world point this frame (call every frame while drawing).
        public void Pull(Vector3 worldPoint) {
            _pulling = true;
            _targetWorld = worldPoint;
        }

        public void Release() => _pulling = false;

        private void LateUpdate() {
            float dt = Mathf.Min(Time.deltaTime, 1f / 20f);
            if (_pulling) {
                Vector3 want = transform.InverseTransformPoint(_targetWorld) - _restMid;
                // clamp the draw length in world units
                Vector3 wantWorld = transform.TransformVector(want);
                if (wantWorld.magnitude > _maxPull)
                    want = transform.InverseTransformVector(wantWorld.normalized * _maxPull);
                Vector3 before = _offset;
                _offset = Vector3.Lerp(_offset, want, 1f - Mathf.Exp(-_followSharpness * dt));
                _vel = dt > 0f ? (_offset - before) / dt : Vector3.zero;
                _pulling = false;   // must be renewed next frame
                _dirty = true;
            } else if (_dirty) {
                // twang: semi-implicit spring back to rest, a few substeps for stability
                int steps = Mathf.Max(1, Mathf.CeilToInt(dt / (1f / 240f)));
                float h = dt / steps;
                for (int s = 0; s < steps; s++) {
                    _vel += (-_snapStiffness * _offset - _snapDamping * _vel) * h;
                    _offset += _vel * h;
                }
                if (_offset.sqrMagnitude < 1e-8f && _vel.sqrMagnitude < 1e-6f) {
                    _offset = _vel = Vector3.zero;
                    _dirty = false;
                }
            } else {
                return;
            }
            for (int i = 0; i < _rest.Length; i++)
                _work[i] = _rest[i] + _offset * _weight[i];
            _mesh.vertices = _work;
            _mesh.RecalculateBounds();
        }

        private void OnDestroy() {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
