using UnityEngine;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;

namespace Art.RiguliteArcher {
    /// Simple ballistic arrow: flies, damages the pack's enemies, sticks into whatever it hits, then cleans itself up.
    public class ArcherArrow : MonoBehaviour {
        [SerializeField] private float _gravity = 2.5f;
        [SerializeField] private float _lifetime = 3f;
        [SerializeField] private float _stuckLifetime = 4f;
        [SerializeField] private float _tipOffset = 0.24f;
        [Tooltip("Enemies are hit with a small sphere instead of a thin ray, so a near miss on a small gel still counts")]
        [SerializeField] private float _enemyHitRadius = 0.12f;

        private Vector3 _velocity;
        private Collider _ignore;
        private bool _stuck;
        private float _age, _travelled;

        public int Damage { get; set; } = 1;
        /// It flies no farther than this, m, and goes out in the air (0 = as far as it lives). The staff's orb.
        public float MaxRange { get; set; }
        /// it makes no sound of its own when it hits (the staff's orb has its own)
        public bool Silent { get; set; }
        /// a crossbow bolt: it lands lower and louder
        public bool Heavy { get; set; }
        public float Gravity => _gravity;
        /// hits are tested from this far ahead of the transform (the arrow's head)
        public float TipOffset => _tipOffset;

        /// hit point and surface normal, when the arrow sticks into something
        public event System.Action<Vector3, Vector3> Stuck;
        /// where its head was when it ran out of reach (MaxRange)
        public event System.Action<Vector3> Expired;

        public void Launch(Vector3 velocity, Collider ignore) {
            _velocity = velocity;
            _ignore = ignore;
        }

        private void Update() {
            float dt = Time.deltaTime;
            _age += dt;
            if (_stuck) {
                if (_age > _stuckLifetime) Destroy(gameObject);
                return;
            }
            if (_age > _lifetime) {
                Destroy(gameObject);
                return;
            }
            _velocity += Vector3.down * (_gravity * dt);
            Vector3 step = _velocity * dt;
            float distance = step.magnitude;
            if (distance < 1e-6f)
                return;
            Vector3 dir = step / distance;
            bool last = MaxRange > 0f && _travelled + distance >= MaxRange;
            if (last) {
                distance = Mathf.Max(MaxRange - _travelled, 1e-4f);
                step = dir * distance;
            }
            Vector3 tip = transform.position + transform.forward * _tipOffset;

            // nearest thing along this frame's step (RaycastAll comes back unordered)
            bool any = false;
            float best = float.MaxValue;
            Vector3 point = default, normal = default;
            Collider hitCollider = null;
            PackEnemy enemy = null;
            foreach (RaycastHit hit in Physics.RaycastAll(tip, dir, distance, ~0, QueryTriggerInteraction.Ignore)) {
                if (hit.collider == _ignore || hit.distance >= best)
                    continue;
                if (hit.collider.gameObject.layer == ArcherDungeon.InvisibleLayer)
                    continue;   // a room's invisible wall: only for those who walk
                PackEnemy e = hit.collider.GetComponentInParent<PackEnemy>();
                if (e != null && e.Dead)
                    continue;
                any = true;
                best = hit.distance;
                point = hit.point;
                normal = hit.normal;
                hitCollider = hit.collider;
                enemy = e;
            }
            foreach (RaycastHit hit in Physics.SphereCastAll(tip, _enemyHitRadius, dir, distance, ~0, QueryTriggerInteraction.Ignore)) {
                if (hit.collider == _ignore || hit.distance >= best)
                    continue;
                PackEnemy e = hit.collider.GetComponentInParent<PackEnemy>();
                if (e == null || e.Dead)
                    continue;
                // a sphere that already overlaps the collider reports distance 0 and a zero point
                bool inside = hit.distance <= 0f && hit.point == Vector3.zero;
                any = true;
                best = hit.distance;
                point = inside ? tip : hit.point;
                normal = inside ? -dir : hit.normal;
                hitCollider = hit.collider;
                enemy = e;
            }

            if (any) {
                transform.position = point - transform.forward * (_tipOffset - 0.06f);
                transform.SetParent(hitCollider.transform, true);
                _stuck = true;
                _age = 0f;
                TrailRenderer trail = GetComponentInChildren<TrailRenderer>();
                if (trail != null) trail.emitting = false;
                if (enemy != null) {
                    if (!ArcherNet.Cosmetic) enemy.TakeHit(Damage, _velocity);   // a guest's arrows only show; the host's game hits
                    if (enemy.Dead) _stuckLifetime = Mathf.Min(_stuckLifetime, 0.6f);   // don't outlive the fading body
                }
                if (!Silent)
                    ArcherAudio.Play(enemy != null ? "arrow_hit" : "arrow_wall", point, Heavy ? 1f : 0.85f, Heavy ? 0.82f : 1f);
                Stuck?.Invoke(point, normal);
                return;
            }
            transform.position += step;
            if (_velocity.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(_velocity, Vector3.up);
            _travelled += distance;
            if (last) {
                // out of reach: it goes out where it is
                _stuck = true;
                _age = 0f;
                _stuckLifetime = Mathf.Min(_stuckLifetime, 0.5f);
                TrailRenderer tail = GetComponentInChildren<TrailRenderer>();
                if (tail != null) tail.emitting = false;
                Expired?.Invoke(transform.position + transform.forward * _tipOffset);
            }
        }
    }
}
