using UnityEngine;

namespace Art.RiguliteArcher {
    /// The beetle's legs keep step with the ground: the Walk clip's planted claws sweep back at strideSpeed (m/s at
    /// x1, measured in Blender: front and back claws 0.0077 m a frame at 30 fps), so the Move state plays at the speed
    /// the beetle really goes over the floor divided by that. Slower when it pushes into something, quicker when it
    /// hurries. It watches the transform, not the enemy script, so a guest's puppet steps the same.
    public class ArcherBeetleGait : MonoBehaviour {
        public static readonly int RateHash = Animator.StringToHash("WalkRate");

        public Animator animator;
        [Tooltip("ground speed of a planted claw in the Walk clip at x1, m/s")]
        public float strideSpeed = 0.23f;
        [Tooltip("the legs never stop dead while the Move state plays (turning on the spot), nor go mad")]
        public Vector2 rateRange = new(0.35f, 4f);

        private Vector3 _last;
        private float _speed;

        private void Start() {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            _last = transform.position;
        }

        private void LateUpdate() {
            if (animator == null) return;
            Vector3 p = transform.position;
            Vector3 d = p - _last;
            d.y = 0f;
            _last = p;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            // smoothed: the controller's steps are uneven frame to frame, and a teleport must not spin the legs
            float v = Mathf.Min(d.magnitude / dt, 3f);
            _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-12f * dt));
            animator.SetFloat(RateHash, Mathf.Clamp(_speed / Mathf.Max(0.01f, strideSpeed), rateRange.x, rateRange.y));
        }
    }
}
