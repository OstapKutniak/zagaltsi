using UnityEngine;

namespace Art.RiguliteArcher {
    /// The archer's second weapon: the crossbow in the right hand ("Archer_Crossbow" inside SK_RiguliteArcher.fbx, with one
    /// child per grade: Crossbow_L1 / L2 / L3). Shows the bow or the crossbow, keeps the crossbow grade in step with the
    /// outfit grade, and runs the shot: the loaded bolt leaves as a projectile, the string snaps straight, then a new bolt
    /// appears on the rail and the string is cocked again (the crossbow is always loaded).
    [DefaultExecutionOrder(120)]
    public class ArcherCrossbow : MonoBehaviour {
        private const string AtlasPath = "ArcherCrossbow/T_RiguliteArcher_Crossbow";
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        [Tooltip("After the shot: how long the rail stays empty, then how long the new bolt and the string take")]
        [SerializeField] private float _reloadDelay = 0.26f;
        [SerializeField] private float _reloadTime = 0.2f;
        [Tooltip("The weapon pops in when switched (R)")]
        [SerializeField] private float _swapPopTime = 0.16f;
        [Tooltip("Projectile origin ahead of the bolt's tail, so the tip sits where ArcherArrow expects it")]
        [SerializeField] private float _originAhead = 0.12f;

        private class Part {
            public GameObject Root;
            public ArcherCrossbowString String;
            public Transform Shaft, Tip, Holder;   // Holder: runtime parent of the loaded bolt, at its tail
            public Renderer TipRenderer;
            public Vector3 Axis;                   // bolt direction in Holder space
        }

        [System.NonSerialized] private bool _ready;
        [System.NonSerialized] private Part[] _parts;
        private Transform _root, _bowRoot;
        private Vector3 _rootScale = Vector3.one, _bowScale = Vector3.one;
        private ArcherGrades _grades;
        private Material _material;
        private bool _equipped, _bowHidden, _stowed;
        private int _shownGrade = -1;
        private bool _shownEquipped;
        private float _reloadAt = -1f, _reloadK = 1f, _pop = 1f;

        public bool Equipped => _equipped;
        public Transform Root => _root;
        /// the model with the crossbow has been imported (SK_RiguliteArcher.fbx re-exported with Archer_Crossbow)
        public bool Available {
            get {
                Setup();
                return _root != null;
            }
        }
        /// the crystal of the loaded grade-3 bolt while it lies on the rail (the rune glow sits on it)
        public Renderer Crystal {
            get {
                if (!_equipped || _parts == null || _grades == null || _grades.Grade < 3) return null;
                Part p = _parts[2];
                return p != null && p.Holder != null && p.Holder.gameObject.activeInHierarchy ? p.TipRenderer : null;
            }
        }

        /// the crystal tip of the grade-3 bolt, loaded or not: the rune glow puts its emissive overlay on it
        public Renderer CrystalRenderer {
            get {
                Setup();
                return _parts != null && _parts.Length > 2 && _parts[2] != null ? _parts[2].TipRenderer : null;
            }
        }

        private Part Current {
            get {
                if (_parts == null) return null;
                int g = Mathf.Clamp(_grades != null ? _grades.Grade : 3, 1, 3);
                return _parts[g - 1];
            }
        }

        private Transform Find(Transform under, string n) {
            foreach (Transform t in under.GetComponentsInChildren<Transform>(true))
                if (t.name == n) return t;
            return null;
        }

        private void Setup() {
            if (_ready)
                return;
            _ready = true;
            _grades = GetComponent<ArcherGrades>();
            if (_root == null) _root = Find(transform, "Archer_Crossbow");
            if (_bowRoot == null) _bowRoot = Find(transform, "Archer_Bow");
            _parts = new Part[3];
            if (_root == null)
                return;
            _rootScale = _root.localScale;
            if (_bowRoot != null) _bowScale = _bowRoot.localScale;
            for (int i = 0; i < 3; i++) {
                string prefix = "Crossbow_L" + (i + 1);
                Transform g = Find(_root, prefix);
                if (g == null) continue;
                var p = new Part { Root = g.gameObject };
                Transform str = Find(g, prefix + "_String");
                if (str != null && str.GetComponent<MeshFilter>() != null) {
                    p.String = str.GetComponent<ArcherCrossbowString>();
                    if (p.String == null) p.String = str.gameObject.AddComponent<ArcherCrossbowString>();
                }
                p.Shaft = Find(g, prefix + "_Bolt_Shaft");
                p.Tip = Find(g, prefix + "_Bolt_Tip");
                if (p.Tip != null) p.TipRenderer = p.Tip.GetComponent<Renderer>();
                BuildHolder(p, g, prefix);
                _parts[i] = p;
            }
            ApplyMaterial();
            _shownGrade = -1;
        }

        /// A parent for the loaded bolt with its pivot on the bolt's tail, so the bolt can grow out of the latch on reload.
        private static void BuildHolder(Part p, Transform grade, string prefix) {
            if (p.Shaft == null)
                return;
            string holderName = prefix + "_LoadedBolt";
            Transform holder = grade.Find(holderName);
            MeshFilter mf = p.Shaft.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
                return;
            // the shaft's box in the grade root's space; its long side is the bolt
            Bounds mb = mf.sharedMesh.bounds;
            var box = new Bounds();
            for (int i = 0; i < 8; i++) {
                var c = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
                Vector3 q = grade.InverseTransformPoint(p.Shaft.TransformPoint(c));
                if (i == 0) box = new Bounds(q, Vector3.zero);
                else box.Encapsulate(q);
            }
            int axis = box.size.x >= box.size.y && box.size.x >= box.size.z ? 0 : box.size.y >= box.size.z ? 1 : 2;
            Vector3 dir = Vector3.zero;
            dir[axis] = 1f;
            if (p.TipRenderer != null) {
                Vector3 tipLocal = grade.InverseTransformPoint(p.TipRenderer.bounds.center);
                if (tipLocal[axis] < box.center[axis]) dir = -dir;
            }
            p.Axis = dir;
            if (holder == null) {
                holder = new GameObject(holderName).transform;
                holder.SetParent(grade, false);
                holder.localPosition = box.center - dir * (box.size[axis] * 0.5f);
                holder.localRotation = Quaternion.identity;
                p.Shaft.SetParent(holder, true);
                if (p.Tip != null) p.Tip.SetParent(holder, true);
            }
            p.Holder = holder;
        }

        /// The crossbow has its own atlas. If the importer didn't give its renderers a material with that atlas
        /// (the editor setup does), make one from the archer's material here.
        private void ApplyMaterial() {
            var atlas = Resources.Load<Texture2D>(AtlasPath);
            if (atlas == null)
                return;
            Material source = null;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) {
                if (r.transform.IsChildOf(_root) || r.sharedMaterial == null || !r.sharedMaterial.HasProperty(BaseMapId)) continue;
                if (r.name.StartsWith("Archer_")) { source = r.sharedMaterial; break; }
            }
            foreach (Renderer r in _root.GetComponentsInChildren<Renderer>(true)) {
                Material m = r.sharedMaterial;
                if (m != null && m.HasProperty(BaseMapId) && m.GetTexture(BaseMapId) == atlas) continue;
                if (_material == null) {
                    if (source == null) return;
                    _material = new Material(source) { name = "M_RiguliteArcher_Crossbow (runtime)" };
                    _material.SetTexture(BaseMapId, atlas);
                    if (_material.HasProperty(MainTexId)) _material.SetTexture(MainTexId, atlas);
                }
                r.sharedMaterial = _material;
            }
        }

        public void Equip(bool crossbow) {
            Setup();
            if (_root == null)
                crossbow = false;
            if (_equipped == crossbow)
                return;
            _equipped = crossbow;
            _pop = 0f;
            Refresh();
        }

        /// A third weapon is in hand (the staff): neither the bow nor the crossbow shows.
        public void HideBow(bool hidden) {
            Setup();
            if (_bowHidden == hidden)
                return;
            _bowHidden = hidden;
            if (!hidden && !_equipped) _pop = 0f;   // the bow pops back in
            Refresh();
        }

        /// Put away for an emote: neither the bow nor the crossbow shows until it is taken out again (with a pop).
        public void Stow(bool stowed) {
            Setup();
            if (_stowed == stowed)
                return;
            _stowed = stowed;
            if (!stowed) _pop = 0f;
            Refresh();
        }

        private void Refresh() {
            int grade = Mathf.Clamp(_grades != null ? _grades.Grade : 3, 1, 3);
            _shownGrade = grade;
            _shownEquipped = _equipped;
            bool bow = !_equipped && !_bowHidden && !_stowed;
            if (_bowRoot != null && _bowRoot.gameObject.activeSelf != bow) _bowRoot.gameObject.SetActive(bow);
            if (_root == null)
                return;
            bool shown = _equipped && !_stowed;
            if (_root.gameObject.activeSelf != shown) _root.gameObject.SetActive(shown);
            for (int i = 0; i < 3; i++)
                if (_parts[i] != null && _parts[i].Root.activeSelf != (i + 1 == grade)) _parts[i].Root.SetActive(i + 1 == grade);
            // the grade that just came into view is loaded
            if (_equipped && _reloadAt < 0f && _reloadK >= 1f) Loaded(Current);
        }

        private static void Loaded(Part p) {
            if (p == null) return;
            if (p.Holder != null) {
                p.Holder.gameObject.SetActive(true);
                p.Holder.localScale = Vector3.one;
            }
            if (p.String != null) p.String.SnapLoaded();
        }

        /// The next bolt is in place this long after a shot (ArcherController: how long the crossbow reloads).
        public void ReloadWithin(float seconds) {
            _reloadDelay = seconds * 0.45f;
            _reloadTime = seconds * 0.5f;
        }

        /// Shoot: turns the loaded bolt into a projectile (same meshes, same place). Null when there is nothing to shoot.
        public ArcherArrow Fire(ArcherArrow arrowPrefab, out Vector3 origin) {
            Setup();
            origin = transform.position;
            Part p = Current;
            if (!_equipped || p == null || p.Holder == null || p.Shaft == null)
                return null;
            // a shot during the reload: finish it first
            _reloadAt = -1f;
            _reloadK = 1f;
            Loaded(p);

            Vector3 axis = p.Holder.TransformDirection(p.Axis).normalized;
            Vector3 up = _root.up;
            if (Mathf.Abs(Vector3.Dot(up, axis)) > 0.95f) up = Vector3.up;
            var go = new GameObject("ArcherBolt");
            go.transform.SetPositionAndRotation(p.Holder.position + axis * _originAhead, Quaternion.LookRotation(axis, up));
            Clone(p.Shaft, go.transform);
            if (p.Tip != null) Clone(p.Tip, go.transform);
            if (arrowPrefab != null) {
                TrailRenderer trail = arrowPrefab.GetComponentInChildren<TrailRenderer>(true);
                if (trail != null) {
                    GameObject t = Instantiate(trail.gameObject, go.transform, false);
                    t.name = "Trail";
                    t.transform.localPosition = new Vector3(0f, 0f, -_originAhead);
                }
            }
            var arrow = go.AddComponent<ArcherArrow>();

            p.Holder.gameObject.SetActive(false);
            if (p.String != null) p.String.Release();
            _reloadAt = Time.time + _reloadDelay;
            _reloadK = 0f;
            ArcherAudio.Play("crossbow_reload", transform.position, 0.85f, 1f, _reloadDelay);
            origin = go.transform.position;
            return arrow;
        }

        private static void Clone(Transform part, Transform parent) {
            GameObject c = Instantiate(part.gameObject, part.position, part.rotation);
            c.name = part.name;
            c.transform.localScale = part.lossyScale;
            c.transform.SetParent(parent, true);
            c.SetActive(true);
        }

        private void LateUpdate() {
            Setup();
            if (_root == null)
                return;
            int grade = Mathf.Clamp(_grades != null ? _grades.Grade : 3, 1, 3);
            if (grade != _shownGrade || _shownEquipped != _equipped)
                Refresh();

            // weapon switch: a quick pop with a little overshoot
            if (_pop < 1f) {
                _pop = Mathf.MoveTowards(_pop, 1f, Time.deltaTime / Mathf.Max(_swapPopTime, 1e-3f));
                float k = _pop - 1f;
                float s = 1f + 2.6f * k * k * k + 1.6f * k * k;
                Transform shown = _equipped ? _root : _bowRoot;
                if (shown != null) shown.localScale = (_equipped ? _rootScale : _bowScale) * Mathf.Max(0.3f, s);
            }

            // reload: the new bolt grows out of the latch while the string is pulled back
            Part p = Current;
            if (_reloadAt >= 0f && Time.time >= _reloadAt) {
                _reloadAt = -1f;
                _reloadK = 0f;
                if (p != null) {
                    if (p.Holder != null) {
                        p.Holder.gameObject.SetActive(true);
                        p.Holder.localScale = Vector3.one * 0.05f;
                    }
                    if (p.String != null) p.String.Cock(_reloadTime);
                }
            } else if (_reloadAt < 0f && _reloadK < 1f) {
                _reloadK = Mathf.MoveTowards(_reloadK, 1f, Time.deltaTime / Mathf.Max(_reloadTime, 1e-3f));
                if (p != null && p.Holder != null) {
                    float k = _reloadK - 1f;
                    p.Holder.localScale = Vector3.one * Mathf.Max(0.05f, 1f + 2.2f * k * k * k + 1.2f * k * k);
                }
                if (_reloadK >= 1f) Loaded(p);
            }
        }
    }

    /// The crossbow string. The mesh is modelled drawn (a V hooked on the latch). On the shot it springs straight between
    /// the limb tips and rings for a moment; on reload it is pulled back into the V.
    [RequireComponent(typeof(MeshFilter))]
    public class ArcherCrossbowString : MonoBehaviour {
        [Tooltip("Shot: spring 1/s² and damping 1/s (low damping = longer ringing)")]
        [SerializeField] private float _stiffness = 2600f;
        [SerializeField] private float _damping = 20f;

        private Mesh _mesh;
        private Vector3[] _rest, _work;
        private float[] _weight;
        private Vector3 _toStraight;      // what brings the middle of the V onto the line between the ends
        private float _s, _v;             // 0 = drawn, 1 = straight
        private bool _free;               // released: the spring runs
        private float _cockFrom, _cockTime = -1f, _cockLength;
        private float _applied = float.NaN;

        private bool Init() {
            if (_mesh != null)
                return true;
            var mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
                return false;
            _mesh = Instantiate(mf.sharedMesh);
            _mesh.name = mf.sharedMesh.name + " (live)";
            _mesh.MarkDynamic();
            mf.sharedMesh = _mesh;
            _rest = _mesh.vertices;
            _work = (Vector3[])_rest.Clone();
            Bounds b = _mesh.bounds;
            int axis = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
            float min = b.min[axis], max = b.max[axis];
            _weight = new float[_rest.Length];
            Vector3 mid = Vector3.zero, ends = Vector3.zero;
            int nMid = 0, nEnds = 0;
            for (int i = 0; i < _rest.Length; i++) {
                float t = Mathf.InverseLerp(min, max, _rest[i][axis]);
                float w = 1f - Mathf.Abs(2f * t - 1f);   // 0 at the limb tips, 1 at the latch
                _weight[i] = w;
                if (w > 0.9f) { mid += _rest[i]; nMid++; }
                else if (w < 0.1f) { ends += _rest[i]; nEnds++; }
            }
            if (nMid > 0 && nEnds > 0) {
                _toStraight = ends / nEnds - mid / nMid;
                _toStraight[axis] = 0f;
            }
            return true;
        }

        private void Awake() => Init();

        public void Release() {
            _free = true;
            _cockTime = -1f;
        }

        public void Cock(float duration) {
            _free = false;
            _cockFrom = _s;
            _cockLength = Mathf.Max(duration, 1e-3f);
            _cockTime = 0f;
            _v = 0f;
        }

        public void SnapLoaded() {
            _free = false;
            _cockTime = -1f;
            _s = _v = 0f;
            Apply();
        }

        private void LateUpdate() {
            float dt = Mathf.Min(Time.deltaTime, 1f / 20f);
            if (_free) {
                int steps = Mathf.Max(1, Mathf.CeilToInt(dt / (1f / 300f)));
                float h = dt / steps;
                for (int i = 0; i < steps; i++) {
                    _v += (-_stiffness * (_s - 1f) - _damping * _v) * h;
                    _s += _v * h;
                }
                if (Mathf.Abs(_s - 1f) < 1e-4f && Mathf.Abs(_v) < 1e-3f) { _s = 1f; _v = 0f; }
            } else if (_cockTime >= 0f) {
                _cockTime += dt;
                float k = Mathf.Clamp01(_cockTime / _cockLength);
                _s = Mathf.Lerp(_cockFrom, 0f, k * k * (3f - 2f * k));
                if (k >= 1f) _cockTime = -1f;
            }
            Apply();
        }

        private void Apply() {
            if (Mathf.Approximately(_s, _applied) || !Init())
                return;
            _applied = _s;
            for (int i = 0; i < _rest.Length; i++)
                _work[i] = _rest[i] + _toStraight * (_weight[i] * _s);
            _mesh.vertices = _work;
            _mesh.RecalculateBounds();
        }

        private void OnDestroy() {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
