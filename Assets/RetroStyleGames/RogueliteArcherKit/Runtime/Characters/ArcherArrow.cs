using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Straight projectile for the hero and the Wisp. Sphere-casts each frame (no physics bodies),
    /// ignores trigger volumes and its owner, damages <see cref="ArcherEnemy"/> or <see cref="ArcherHeroController"/>.</summary>
    public class ArcherArrow : MonoBehaviour
    {
        public float speed = 16f;
        public float radius = 0.08f;
        public float lifetime = 2.5f;
        public int damage = 1;
        public bool hitsEnemies = true;
        public GameObject impactVfx;
        [Tooltip("Children detached on impact so trails/particles can finish.")]
        public ParticleSystem[] detachOnImpact;

        GameObject owner;
        float dieAt;

        public void Launch(GameObject from) { owner = from; dieAt = Time.time + lifetime; }

        void Start() { if (dieAt <= 0) dieAt = Time.time + lifetime; }

        void Update()
        {
            float step = speed * Time.deltaTime;
            var hits = Physics.SphereCastAll(transform.position, radius, transform.forward, step, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; RaycastHit hit = default; bool any = false;
            foreach (var h in hits)
            {
                if (owner && h.collider.transform.IsChildOf(owner.transform)) continue;
                if (hitsEnemies ? h.collider.GetComponentInParent<ArcherEnemy>() == null && h.collider.GetComponentInParent<ArcherHeroController>() != null
                                : h.collider.GetComponentInParent<ArcherEnemy>() != null) continue;
                if (h.distance < best) { best = h.distance; hit = h; any = true; }
            }
            if (any)
            {
                transform.position += transform.forward * hit.distance;
                if (hitsEnemies)
                {
                    var e = hit.collider.GetComponentInParent<ArcherEnemy>();
                    if (e) e.TakeHit(damage, transform.forward);
                }
                else
                {
                    var hero = hit.collider.GetComponentInParent<ArcherHeroController>();
                    if (hero) hero.TakeHit(damage, transform.forward);
                }
                Impact(hit.point, hit.normal);
                return;
            }
            transform.position += transform.forward * step;
            if (Time.time >= dieAt) Impact(transform.position, -transform.forward);
        }

        void Impact(Vector3 point, Vector3 normal)
        {
            if (impactVfx) Instantiate(impactVfx, point, Quaternion.LookRotation(normal.sqrMagnitude > 0 ? normal : Vector3.up));
            if (detachOnImpact != null)
                foreach (var ps in detachOnImpact)
                {
                    if (!ps) continue;
                    ps.transform.SetParent(null, true);
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    var main = ps.main; main.stopAction = ParticleSystemStopAction.Destroy;
                }
            Destroy(gameObject);
        }
    }
}
