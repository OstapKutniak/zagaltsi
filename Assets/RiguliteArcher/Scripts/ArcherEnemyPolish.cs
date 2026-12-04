using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackWisp = RSG.Archer.Characters.ArcherWispEnemy;
using PackVisual = RSG.Archer.Characters.ArcherCharacterVisual;

namespace Art.RiguliteArcher {
    /// Wisp: visible effort while it charges a shot. Layered on top of the pack's Attack clip, nothing in the pack changes.
    ///  - the eye narrows more and more, the lid trembles;
    ///  - a few hard blinks, closer together as the charge builds;
    ///  - squeezed shut for a moment right before the shot, then it snaps wide open as the bolt leaves;
    ///  - the whole body shakes and swells with the strain.
    /// The eyelid is the pack's own Blink pose: the blink layer is held on its closed frame and the layer weight
    /// says how far the eye is closed.
    [DefaultExecutionOrder(100)]   // after ArcherCharacterVisual, which switches its own blinking off for the attack
    public class ArcherWispStrain : MonoBehaviour {
        [Tooltip("How far the eye is narrowed at the end of the windup (0 = open, 1 = shut)")]
        [SerializeField, Range(0f, 1f)] private float _squint = 0.55f;
        [SerializeField] private int _hardBlinks = 3;
        [SerializeField] private float _blinkLength = 0.13f;
        [Tooltip("Body shake at full strain, metres")]
        [SerializeField] private float _tremble = 0.016f;
        [Tooltip("Body swelling at full strain")]
        [SerializeField] private float _swell = 0.07f;
        [Tooltip("Eye size the moment the bolt leaves")]
        [SerializeField] private float _popScale = 1.35f;

        private static readonly int BlinkHash = Animator.StringToHash("Blink");

        private PackWisp _wisp;
        private PackVisual _visual;
        private Animator _animator;
        private Transform _model, _eye;
        private Vector3 _modelPos, _modelScale;
        private bool _hasBlink, _attacking, _owning;
        private float _time, _strain, _pop, _seed;

        private void Start() {
            _wisp = GetComponent<PackWisp>();
            _visual = GetComponent<PackVisual>();
            _animator = _visual != null ? _visual.animator : GetComponentInChildren<Animator>();
            if (_wisp == null || _animator == null) {
                enabled = false;
                return;
            }
            _model = _animator.transform;
            _modelPos = _model.localPosition;
            _modelScale = _model.localScale;
            _eye = _wisp.eye;
            int layer = _visual != null ? _visual.blinkLayer : -1;
            _hasBlink = layer >= 0 && layer < _animator.layerCount && _animator.HasState(layer, BlinkHash);
            _seed = Random.value * 100f;
        }

        private void Update() {
            bool attacking = !_wisp.Dead && _wisp.Current == PackEnemy.State.Attack;
            _time = attacking ? (_attacking ? _time + Time.deltaTime : 0f) : 0f;
            _attacking = attacking;

            float closed = 0f;
            _strain = 0f;
            _pop = 0f;
            if (attacking) {
                float windup = Mathf.Max(0.2f, _wisp.windup);
                if (_time < windup) {
                    _strain = Mathf.SmoothStep(0f, 1f, _time / windup);
                    closed = _squint * _strain + 0.1f * _strain * Mathf.Sin(_time * 55f);
                    for (int i = 0; i < _hardBlinks; i++) {
                        // moments of the blinks: the gaps shrink toward the shot
                        float at = windup * 0.78f * (1f - Mathf.Pow(1f - (i + 0.6f) / _hardBlinks, 1.6f));
                        float b = 1f - Mathf.Abs(_time - at) / (_blinkLength * 0.5f);
                        if (b > 0f) closed = Mathf.Max(closed, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(b * 1.7f)));
                    }
                    // the last moment: screwed shut
                    closed = Mathf.Max(closed, Mathf.InverseLerp(windup - 0.14f, windup - 0.06f, _time));
                } else {
                    _pop = Mathf.Clamp01(1f - (_time - windup) / 0.24f);
                }
            }

            if (!_hasBlink)
                return;
            int layer = _visual.blinkLayer;
            if (attacking) {
                _owning = true;
                _animator.Play(BlinkHash, layer, 0.5f);   // the closed frame of the Blink clip
                _animator.SetLayerWeight(layer, Mathf.Clamp01(closed));
            } else if (_owning) {
                _owning = false;                           // hand the layer back to the pack's random blinking
                _animator.SetLayerWeight(layer, 0f);
            }
        }

        private void LateUpdate() {
            if (_model == null)
                return;
            if (_strain <= 0f && _pop <= 0f) {
                _model.localPosition = _modelPos;
                _model.localScale = _modelScale;
                return;
            }
            float t = Time.time;
            float a = _tremble * _strain * _strain;
            var shake = new Vector3(Mathf.PerlinNoise(t * 42f, _seed) - 0.5f, (Mathf.PerlinNoise(t * 37f, _seed + 7f) - 0.5f) * 0.5f,
                Mathf.PerlinNoise(t * 45f, _seed + 13f) - 0.5f) * (2f * a);
            _model.localPosition = _modelPos + shake;
            // swelling with a quick pulse, like holding breath
            float swell = 1f + _swell * _strain + 0.02f * _strain * Mathf.Sin(t * 34f);
            _model.localScale = _modelScale * swell;
            if (_eye != null && _pop > 0f)
                _eye.localScale *= 1f + (_popScale - 1f) * Mathf.SmoothStep(0f, 1f, _pop);   // the animator rewrites it every frame
        }

        private void OnDisable() {
            if (_model != null) {
                _model.localPosition = _modelPos;
                _model.localScale = _modelScale;
            }
        }
    }

    /// Gel: instead of fading out as a see-through puddle, the body bursts into jelly drops.
    /// The pack's Defeat clip squashes the gel into a puddle; at that moment the puddle is thrown apart
    /// (ArcherGelBurst) and what is left of the body shrinks into the ground before the pack's alpha fade starts.
    public class ArcherGelSplat : MonoBehaviour {
        [Tooltip("Seconds into the Defeat clip: the body is flat by then")]
        [SerializeField] private float _burstDelay = 0.6f;
        [SerializeField] private float _shrinkTime = 0.14f;
        [SerializeField] private int _drops = 14;

        private PackEnemy _enemy;
        private PackVisual _visual;

        private void Start() {
            _enemy = GetComponent<PackEnemy>();
            _visual = GetComponent<PackVisual>();
            if (_enemy != null) _enemy.Defeated += OnDefeated;
        }

        private void OnDestroy() {
            if (_enemy != null) _enemy.Defeated -= OnDefeated;
        }

        private void OnDefeated(PackEnemy enemy) {
            if (isActiveAndEnabled) StartCoroutine(Splat());
        }

        private IEnumerator Splat() {
            yield return new WaitForSeconds(_burstDelay);
            Transform model = _visual != null && _visual.animator != null ? _visual.animator.transform : null;
            Renderer[] renderers = _visual != null ? _visual.renderers : GetComponentsInChildren<Renderer>();

            Material jelly = null;
            foreach (Renderer r in renderers) {
                if (r == null) continue;
                foreach (Material m in r.sharedMaterials)
                    if (m != null && m.shader != null && m.shader.name.Contains("Jelly")) { jelly = m; break; }
                if (jelly != null) break;
            }
            ArcherGelBurst.Spawn(transform.position, jelly, _drops);
            ArcherAudio.Play("gel_burst", transform.position);

            if (model != null) {
                Vector3 from = model.localScale;
                for (float t = 0f; t < _shrinkTime; t += Time.deltaTime) {
                    float k = t / _shrinkTime;
                    model.localScale = from * (1f - k * k);
                    yield return null;
                }
                model.localScale = Vector3.zero;
            }
            foreach (Renderer r in renderers)
                if (r != null) r.enabled = false;
        }
    }

    /// Jelly drops thrown out of a dying gel: they fly in arcs, splat on the floor or a wall, wobble and shrink away.
    /// Small spheres with the gel's own jelly material (no core, no bubbles), so they read as pieces of it.
    public class ArcherGelBurst : MonoBehaviour {
        private const float Gravity = 13f;

        private class Drop {
            public Transform T;
            public Vector3 Velocity;
            public float Radius, Landed = -1f, Hold, Spread;
            public Quaternion Rest;
        }

        private static readonly Dictionary<Material, Material> DropMaterials = new();
        private static Mesh _sphere;

        private readonly List<Drop> _drops = new();
        private float _groundY;

        public static void Spawn(Vector3 centre, Material jelly, int count) {
            if (_sphere == null) _sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            if (jelly == null || _sphere == null)
                return;
            if (!DropMaterials.TryGetValue(jelly, out Material mat) || mat == null) {
                mat = new Material(jelly) { name = jelly.name + " (drops)" };
                // the core, bubbles and wobble are tuned to the gel's body size: off for small drops
                if (mat.HasProperty("_CoreStrength")) mat.SetFloat("_CoreStrength", 0f);
                if (mat.HasProperty("_BubbleStrength")) mat.SetFloat("_BubbleStrength", 0f);
                if (mat.HasProperty("_WobbleAmp")) mat.SetFloat("_WobbleAmp", 0f);
                if (mat.HasProperty("_Fade")) mat.SetFloat("_Fade", 1f);
                if (mat.HasProperty("_HitFlash")) mat.SetFloat("_HitFlash", 0f);
                DropMaterials[jelly] = mat;
            }
            var root = new GameObject("GelBurst");
            root.transform.position = centre;
            var burst = root.AddComponent<ArcherGelBurst>();
            burst._groundY = centre.y;
            for (int i = 0; i < count; i++) {
                // a few big lumps, the rest small
                float radius = i < 3 ? Random.Range(0.075f, 0.1f) : Random.Range(0.03f, 0.06f);
                float angle = (i + Random.value) / count * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var go = new GameObject("Drop");
                go.transform.SetParent(root.transform, false);
                go.transform.position = centre + dir * Random.Range(0.08f, 0.3f) + Vector3.up * (radius + 0.03f);
                go.transform.localScale = Vector3.one * (radius * 2f);
                go.AddComponent<MeshFilter>().sharedMesh = _sphere;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.lightProbeUsage = LightProbeUsage.Off;
                float speed = i < 3 ? Random.Range(0.9f, 1.8f) : Random.Range(1.4f, 3.4f);
                burst._drops.Add(new Drop {
                    T = go.transform,
                    Velocity = dir * speed + Vector3.up * Random.Range(2.2f, 4.4f),
                    Radius = radius,
                    Hold = Random.Range(0.25f, 0.7f),
                    Spread = Random.Range(1.5f, 2.1f),
                });
            }
        }

        private void Update() {
            float dt = Time.deltaTime;
            bool any = false;
            foreach (Drop d in _drops) {
                if (d.T == null) continue;
                any = true;
                if (d.Landed < 0f) Fly(d, dt);
                else Rest(d, dt);
            }
            if (!any) Destroy(gameObject);
        }

        private void Fly(Drop d, float dt) {
            d.Velocity += Vector3.down * (Gravity * dt);
            Vector3 step = d.Velocity * dt;
            Vector3 pos = d.T.position;
            float dist = step.magnitude;
            if (dist > 1e-5f && Physics.Raycast(pos, step / dist, out RaycastHit hit, dist + d.Radius * 0.5f, ~0, QueryTriggerInteraction.Ignore)
                && !(hit.collider is CharacterController) && hit.collider.attachedRigidbody == null) {
                Land(d, hit.point, hit.normal);
                return;
            }
            pos += step;
            if (pos.y <= _groundY + d.Radius * 0.3f && d.Velocity.y < 0f) {   // fell past the floor it started on
                Land(d, new Vector3(pos.x, _groundY, pos.z), Vector3.up);
                return;
            }
            d.T.position = pos;
            // a flying drop stretches along its path
            float stretch = 1f + Mathf.Min(0.6f, d.Velocity.magnitude * 0.09f);
            d.T.rotation = Quaternion.LookRotation(d.Velocity.normalized, Vector3.up);
            d.T.localScale = new Vector3(1f / Mathf.Sqrt(stretch), 1f / Mathf.Sqrt(stretch), stretch) * (d.Radius * 2f);
        }

        private void Land(Drop d, Vector3 point, Vector3 normal) {
            d.Landed = 0f;
            ArcherAudio.Play("gel_plip", point, 0.7f, 1f, 0f, 0.2f);
            d.Rest = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            d.T.SetPositionAndRotation(point + normal * (d.Radius * 0.22f), d.Rest);
        }

        private void Rest(Drop d, float dt) {
            d.Landed += dt;
            const float shrink = 0.4f;
            float life = d.Landed - d.Hold;
            if (life > shrink) {
                Destroy(d.T.gameObject);
                d.T = null;
                return;
            }
            // splat: spreads out fast with a jelly wobble, then shrinks into nothing (never fades)
            float k = Mathf.Clamp01(d.Landed / 0.12f);
            float wobble = Mathf.Exp(-d.Landed * 9f) * Mathf.Cos(d.Landed * 32f);
            float flat = Mathf.Lerp(1f, 0.3f, k) + 0.18f * wobble;
            float wide = Mathf.Lerp(1f, d.Spread, k) - 0.12f * wobble;
            float size = life > 0f ? 1f - Mathf.SmoothStep(0f, 1f, life / shrink) : 1f;
            d.T.localScale = new Vector3(wide, Mathf.Max(0.05f, flat), wide) * (d.Radius * 2f * size);
        }
    }
}
