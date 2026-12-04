using System.Collections.Generic;
using UnityEngine;

namespace Art.RiguliteArcher {
    /// See-through for the top-down camera, instead of hiding objects:
    ///  - objects between the camera and the character get a soft dithered hole around the character on screen
    ///    (the rest of the wall / column stays visible, with its shadow);
    ///  - objects near the camera dissolve per pixel by distance to the lens (smooth gradient, never a hard near-plane cut).
    /// Works by temporarily swapping URP Lit materials to "RiguliteArcher/Lit Occluder Cutout" (same properties)
    /// and restoring the originals once the fade is back to zero.
    [DefaultExecutionOrder(10)]   // after ArcherCamera has moved this frame
    public class ArcherOccluderFader : MonoBehaviour {
        private const string LitShader = "Universal Render Pipeline/Lit";
        private const string CutoutShaderName = "RiguliteArcher/Lit Occluder Cutout";

        [SerializeField] private Transform _target;
        [SerializeField] private Shader _cutoutShader;
        [SerializeField] private float _targetHeight = 0.55f;
        [Tooltip("Radius of the sphere swept from the camera to the character")]
        [SerializeField] private float _radius = 0.35f;
        [Tooltip("Hole size relative to the character's height on screen")]
        [SerializeField] private float _holeScale = 1.35f;
        [SerializeField, Range(0f, 1f)] private float _holeSoftness = 0.45f;
        [Tooltip("How much of the object is still drawn in the middle of the hole")]
        [SerializeField, Range(0f, 1f)] private float _keepInside = 0.1f;
        [Tooltip("Objects within this distance of the camera get the near dissolve (must cover start + length below)")]
        [SerializeField] private float _cameraClearance = 2.0f;
        [Tooltip("Closer to the camera than this, the object's pixels are fully dissolved")]
        [SerializeField] private float _nearFadeStart = 0.3f;
        [Tooltip("Over this distance beyond the start, pixels fade back in to solid")]
        [SerializeField] private float _nearFadeLength = 1.4f;
        [Tooltip("Ignore objects whose top is below the character's feet + this (floor tiles, rugs, low decor)")]
        [SerializeField] private float _floorIgnoreHeight = 0.35f;
        [SerializeField] private float _fadeSpeed = 5f;

        private class Entry {
            public Renderer Renderer;
            public Material[] Original;
            public Material[] Instances;
            public float Fade, Full, NearDistance;
            public bool WantFade, WantFull;
            public bool HasCutout;
        }

        private static readonly int FadeId = Shader.PropertyToID("_OccluderFade");
        private static readonly int FullId = Shader.PropertyToID("_OccluderFull");
        private static readonly int CutoutWsId = Shader.PropertyToID("_ArcherCutoutWS");
        private static readonly int CutoutParamsId = Shader.PropertyToID("_ArcherCutoutParams");

        private readonly Dictionary<Renderer, Entry> _entries = new();
        private readonly List<Renderer> _remove = new();
        private readonly RaycastHit[] _hits = new RaycastHit[64];
        private readonly Collider[] _near = new Collider[64];
        private Camera _cam;

        public Transform Target { get => _target; set => _target = value; }

        private void Awake() {
            _cam = GetComponent<Camera>();
            if (_cutoutShader == null)
                _cutoutShader = Shader.Find(CutoutShaderName);
        }

        private void OnDisable() {
            foreach (Entry e in _entries.Values) Restore(e);
            _entries.Clear();
        }

        private void LateUpdate() {
            if (_target == null || _cam == null)
                return;
            float dt = Time.deltaTime;
            foreach (Entry e in _entries.Values) { e.WantFade = e.WantFull = false; e.NearDistance = float.MaxValue; }

            Vector3 focus = _target.position + Vector3.up * _targetHeight;
            Vector3 from = transform.position;
            Vector3 d = focus - from;
            float len = Mathf.Max(0f, d.magnitude - 0.35f);
            int n = Physics.SphereCastNonAlloc(from, _radius, d.normalized, _hits, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                Mark(_hits[i].collider, false, float.MaxValue);

            int m = Physics.OverlapSphereNonAlloc(from, _cameraClearance, _near, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < m; i++)
                Mark(_near[i], true, Vector3.Distance(from, _near[i].bounds.ClosestPoint(from)));

            // hole size follows the zoom: measure the character's height on screen
            Vector3 top = _cam.WorldToViewportPoint(focus + Vector3.up * 0.5f);
            Vector3 bottom = _cam.WorldToViewportPoint(focus - Vector3.up * 0.55f);
            float radius = Mathf.Clamp(Mathf.Abs(top.y - bottom.y) * 0.5f * _holeScale, 0.06f, 0.45f);
            Shader.SetGlobalVector(CutoutWsId, new Vector4(focus.x, focus.y, focus.z, radius));
            Shader.SetGlobalVector(CutoutParamsId, new Vector4(_holeSoftness, _keepInside, _nearFadeStart, _nearFadeLength));

            _remove.Clear();
            foreach (Entry e in _entries.Values) {
                e.Fade = Mathf.MoveTowards(e.Fade, e.WantFade ? 1f : 0f, _fadeSpeed * dt);
                e.Full = Mathf.MoveTowards(e.Full, e.WantFull ? 1f : 0f, _fadeSpeed * 1.5f * dt);
                if (e.Renderer == null) { Restore(e); _remove.Add(e.Renderer); continue; }
                if (e.Fade <= 0f && e.Full <= 0f) { Restore(e); _remove.Add(e.Renderer); continue; }
                Apply(e);
            }
            foreach (Renderer r in _remove) _entries.Remove(r);
        }

        private void Mark(Collider c, bool full, float distance) {
            if (c == null || c.transform.IsChildOf(_target))
                return;
            if (c is CharacterController)
                return;   // enemies are not walls: never swap or hide their materials
            if (c.bounds.max.y < _target.position.y + _floorIgnoreHeight)
                return;   // floor-level: never cut the ground the character stands on
            foreach (Renderer r in c.GetComponentsInChildren<Renderer>())
                MarkRenderer(r, full, distance);
            if (c.transform.parent != null)
                foreach (Renderer r in c.transform.parent.GetComponents<Renderer>())
                    MarkRenderer(r, full, distance);
        }

        private void MarkRenderer(Renderer r, bool full, float distance) {
            if (r == null || r is ParticleSystemRenderer || r.transform.IsChildOf(_target))
                return;
            if (r.bounds.max.y < _target.position.y + _floorIgnoreHeight)
                return;   // a floor renderer under a tall collider
            if (!_entries.TryGetValue(r, out Entry e)) {
                e = new Entry { Renderer = r };
                _entries.Add(r, e);
            }
            if (full) { e.WantFull = true; e.NearDistance = Mathf.Min(e.NearDistance, distance); }
            else e.WantFade = true;
        }

        private void Apply(Entry e) {
            if (e.Original == null) {
                e.Original = e.Renderer.sharedMaterials;
                e.Instances = new Material[e.Original.Length];
                for (int i = 0; i < e.Original.Length; i++) {
                    Material src = e.Original[i];
                    if (_cutoutShader != null && src != null && src.shader != null && src.shader.name == LitShader) {
                        var inst = new Material(src) { name = src.name + " (see-through)" };
                        inst.shader = _cutoutShader;
                        e.Instances[i] = inst;
                        e.HasCutout = true;
                    } else {
                        e.Instances[i] = src;
                    }
                }
                e.Renderer.sharedMaterials = e.Instances;
            }
            if (e.HasCutout) {
                foreach (Material mat in e.Instances) {
                    if (mat == null || mat.shader != _cutoutShader) continue;
                    mat.SetFloat(FadeId, e.Fade);
                    mat.SetFloat(FullId, e.Full);
                }
            } else {
                // not a Lit material: can't dither it, only hide it when the camera is practically inside it
                e.Renderer.forceRenderingOff = e.Full > 0.5f && e.NearDistance < _nearFadeStart + 0.2f;
            }
        }

        private void Restore(Entry e) {
            if (e.Renderer != null) {
                e.Renderer.forceRenderingOff = false;
                if (e.Original != null) e.Renderer.sharedMaterials = e.Original;
            }
            if (e.Instances != null)   // destroy the see-through copies even if the renderer is gone
                foreach (Material mat in e.Instances)
                    if (mat != null && mat.shader == _cutoutShader) Destroy(mat);
            e.Original = e.Instances = null;
            e.HasCutout = false;
        }
    }
}
