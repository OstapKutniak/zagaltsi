using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Art.RiguliteArcher {
    /// The dust of the beetle's roll. It watches the animator (not the enemy script), so a guest's puppet - whose
    /// script is switched off - raises the same dust: brown puffs left behind the ball, clods flicked up, and a burst
    /// when the ball curls up to go and when it stops.
    public class ArcherBeetleDust : MonoBehaviour {
        private static readonly int RollHash = Animator.StringToHash("Roll");

        public Animator animator;
        public Color dust = new(0.78f, 0.68f, 0.52f, 1f);   // sandy: reads on the green floor
        public Color spark = new(1f, 0.62f, 0.2f, 1f);

        private ParticleSystem _puffs, _clods;
        private readonly List<Material> _mats = new();
        private bool _was;
        private Vector3 _last;

        private void Start() {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            Shader alpha = Shader.Find("RiguliteArcher/Alpha Sprite");
            Texture2D glow = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            if (alpha == null || glow == null) { enabled = false; return; }

            _puffs = ArcherStaff.Motes("RollDust", transform, Mat(alpha, glow, new Color(dust.r, dust.g, dust.b, 0.95f)));
            var main = _puffs.main;
            main.maxParticles = 220;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            var shape = _puffs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.25f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var size = _puffs.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 1.6f)));
            var rise = _puffs.velocityOverLifetime;
            rise.enabled = true;
            rise.space = ParticleSystemSimulationSpace.World;
            rise.x = 0f;
            rise.y = 0.35f;
            rise.z = 0f;
            var emission = _puffs.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            _puffs.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            _puffs.Play();

            _clods = ArcherStaff.Motes("RollClods", transform, Mat(alpha, glow, Color.Lerp(dust, Color.black, 0.35f)));
            var cm = _clods.main;
            cm.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.55f);
            cm.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            cm.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.15f);
            cm.gravityModifier = 1.4f;
            var cs = _clods.shape;
            cs.enabled = true;
            cs.shapeType = ParticleSystemShapeType.Cone;
            cs.angle = 30f;
            cs.radius = 0.15f;
            var ce = _clods.emission;
            ce.rateOverTime = 0f;
            _clods.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            _clods.Play();
            _last = transform.position;
        }

        private Material Mat(Shader shader, Texture tex, Color color) {
            var m = new Material(shader) { name = "BeetleDust" };
            m.SetTexture("_MainTex", tex);
            m.SetColor("_Color", color);
            _mats.Add(m);
            return m;
        }

        private void LateUpdate() {
            if (animator == null || _puffs == null) return;
            AnimatorStateInfo st = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            bool rolling = st.shortNameHash == RollHash && animator.isActiveAndEnabled;
            Vector3 p = transform.position;
            Vector3 moved = p - _last;
            moved.y = 0f;
            _last = p;
            if (rolling != _was) {
                ArcherDirtBurst.Spawn(p, dust, spark, rolling ? 8 : 12);   // off it goes / it stops
                _was = rolling;
            }
            if (!rolling || moved.sqrMagnitude < 1e-6f) return;
            // puffs left on the ground behind the ball, a few clods flicked back and up
            float dist = moved.magnitude;
            Vector3 back = -moved / dist;
            _clods.transform.rotation = Quaternion.LookRotation(Vector3.Slerp(back, Vector3.up, 0.55f));
            int puffs = Mathf.Max(1, Mathf.RoundToInt(dist * 14f));
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = true };
            for (int i = 0; i < puffs; i++) {
                ep.position = p - moved * (i / (float)puffs) + back * 0.25f + Vector3.up * 0.08f;
                _puffs.Emit(ep, 1);
            }
            if (Random.value < dist * 5f) _clods.Emit(1);
        }

        private void OnDestroy() {
            foreach (Material m in _mats) Destroy(m);
        }
    }
}
