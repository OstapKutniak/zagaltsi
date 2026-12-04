using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Base enemy: idle wander, aggro through a trigger radius, chase, attack (subclass), hit reaction and defeat.</summary>
    [RequireComponent(typeof(CharacterController))]
    public abstract class ArcherEnemy : MonoBehaviour
    {
        public enum State { Idle, Chase, Attack, Hit, Dead }

        public int maxHealth = 3;
        public float moveSpeed = 1.6f;
        public float turnSpeed = 420f;
        public float aggroRadius = 6f;
        public float wanderRadius = 1.2f;
        public float hitStun = 0.35f;
        public float knockback = 3f;
        public float aimHeight = 0.25f;
        public float corpseTime = 2.2f;
        public SphereCollider aggroTrigger;
        public ArcherCharacterVisual visual;
        public GameObject hitVfx;
        public GameObject defeatVfx;

        static readonly List<ArcherEnemy> all = new List<ArcherEnemy>();
        public static IReadOnlyList<ArcherEnemy> All => all;

        public State Current { get; protected set; }
        public int Health { get; protected set; }
        public bool Dead => Current == State.Dead;
        public bool Aggroed => target != null;
        public Vector3 AimPoint => transform.position + Vector3.up * aimHeight;
        public System.Action<ArcherEnemy> Defeated;
        /// <summary>Optional event log (automated test bot / debugging).</summary>
        public static System.Action<string> Log;
        protected void Report(string e) { Log?.Invoke(e + " " + name + " state=" + Current + " hp=" + Health + " pos=" + transform.position.ToString("F2")); }

        protected ArcherHeroController target;
        protected CharacterController cc;
        protected Vector3 home, wanderGoal, knock;
        protected float stateUntil, nextWander;

        protected virtual void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (!visual) visual = GetComponent<ArcherCharacterVisual>();
            Health = maxHealth;
            if (aggroTrigger) aggroTrigger.radius = aggroRadius;
        }

        protected virtual void OnEnable() { all.Add(this); }
        protected virtual void OnDisable() { all.Remove(this); }

        protected virtual void Start()
        {
            home = transform.position; wanderGoal = home;
            visual.Play("Idle", 0f, true);
        }

        public static ArcherEnemy FindNearest(Vector3 from, float range, bool requireAlive, bool requireAggro = false)
        {
            ArcherEnemy best = null; float bestD = range * range;
            foreach (var e in all)
            {
                if (!e || (requireAlive && e.Dead) || (requireAggro && !e.Aggroed)) continue;
                float d = (e.transform.position - from).sqrMagnitude;
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        public void OnHeroEnteredAggro(ArcherHeroController hero)
        {
            if (Dead || hero.Dead) return;
            if (target != hero) { Report("AGGRO"); OnAggro(); }
            target = hero;
            if (Current == State.Idle) Current = State.Chase;
        }

        /// <summary>Called once when the hero is first noticed (reaction delay hooks).</summary>
        protected virtual void OnAggro() { }

        public void OnHeroLeftAggro(ArcherHeroController hero) { /* keep chasing; leash handled by distance */ }

        protected virtual void Update()
        {
            if (Dead) return;
            if (target && (target.Dead || Flat(target.transform.position - transform.position).magnitude > aggroRadius * 2.2f))
            {
                target = null;
                if (Current == State.Chase) Current = State.Idle;
            }
            switch (Current)
            {
                case State.Idle: TickIdle(); break;
                case State.Chase: if (target) TickChase(); else Current = State.Idle; break;
                case State.Hit: if (Time.time >= stateUntil) { Current = target ? State.Chase : State.Idle; visual.BlinkEnabled = true; } break;
            }
            knock = Vector3.MoveTowards(knock, Vector3.zero, 14f * Time.deltaTime);
            if (knock.sqrMagnitude > 0.0001f) Move(knock * Time.deltaTime);
        }

        protected virtual void TickIdle()
        {
            if (Time.time >= nextWander)
            {
                var r = Random.insideUnitCircle * wanderRadius;
                wanderGoal = home + new Vector3(r.x, 0, r.y);
                nextWander = Time.time + Random.Range(2.5f, 5f);
            }
            Vector3 to = Flat(wanderGoal - transform.position);
            if (to.magnitude > 0.15f)
            {
                Steer(to.normalized, moveSpeed * 0.4f);
                visual.Play("Move", 0.15f);
            }
            else visual.Play("Idle", 0.2f);
        }

        protected abstract void TickChase();

        protected void Steer(Vector3 dir, float speed)
        {
            dir = Avoid(dir);
            Face(dir);
            Move(dir * speed * Time.deltaTime);
        }

        protected void Face(Vector3 dir)
        {
            dir.y = 0;
            if (dir.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
        }

        protected void Move(Vector3 delta)
        {
            if (!cc.enabled) return;
            delta.y = 0;
            cc.Move(delta);
            var p = transform.position; p.y = home.y; transform.position = p;
        }

        // Simple feeler steering around walls and cover (no navmesh needed for the test slice).
        protected Vector3 Avoid(Vector3 dir)
        {
            Vector3 origin = transform.position + Vector3.up * Mathf.Max(0.15f, cc.center.y);
            float probe = 0.9f;
            if (!Physics.SphereCast(origin, cc.radius * 0.8f, dir, out var hit, probe, ~0, QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<ArcherHeroController>())
                return dir;
            foreach (float a in new[] { 40f, -40f, 75f, -75f, 110f, -110f })
            {
                Vector3 d = Quaternion.Euler(0, a, 0) * dir;
                if (!Physics.SphereCast(origin, cc.radius * 0.8f, d, out hit, probe, ~0, QueryTriggerInteraction.Ignore)) return d;
            }
            return dir;
        }

        protected static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        protected bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            foreach (var h in Physics.RaycastAll(from, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<ArcherHeroController>()) continue;
                if (h.collider.GetComponentInParent<ArcherEnemy>()) continue;
                return false;
            }
            return true;
        }

        public virtual void TakeHit(int damage, Vector3 direction)
        {
            if (Dead) return;
            Health -= damage;
            visual.Flash();
            if (hitVfx) Instantiate(hitVfx, AimPoint, Quaternion.LookRotation(-Flat(direction).normalized + Vector3.up * 0.01f));
            if (!target && ArcherHeroController.Active) target = ArcherHeroController.Active;
            Report("ENEMY_HIT");
            if (Health <= 0) { Die(); return; }
            if (Current == State.Attack) return;   // committed attacks are not interrupted: flash only (Archero-style)
            InterruptAttack();
            StopAllCoroutines();
            Current = State.Hit;
            visual.BlinkEnabled = false;   // blink layer must not override the hit squint
            stateUntil = Time.time + hitStun;
            knock = Flat(direction).normalized * knockback;
            visual.Play("Hit", 0.03f, true);
        }

        protected virtual void InterruptAttack() { }

        protected virtual void Die()
        {
            InterruptAttack();
            StopAllCoroutines();
            Current = State.Dead;
            Report("DEFEAT");
            visual.BlinkEnabled = false;
            visual.Play("Defeat", 0.04f, true);
            cc.enabled = false;
            if (aggroTrigger) aggroTrigger.enabled = false;
            if (defeatVfx) Instantiate(defeatVfx, transform.position, transform.rotation);
            Defeated?.Invoke(this);
            StartCoroutine(Vanish());
        }

        protected virtual IEnumerator Vanish()
        {
            yield return new WaitForSeconds(corpseTime);
            Destroy(gameObject);
        }
    }
}
