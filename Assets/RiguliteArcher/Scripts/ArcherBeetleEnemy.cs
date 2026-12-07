using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackHero = RSG.Archer.Characters.ArcherHeroController;

namespace Art.RiguliteArcher {
    /// The beetle tank: the big slow one. It plods after the archer on six legs; next to him it rears up and slams
    /// both claws down in front of itself (Beetle_Attack, "hit" on frame 19) - 2 damage. Its only fast way to move is
    /// to curl into a ball and roll (Beetle_RollIn -> Beetle_Roll -> Beetle_RollOut): it aims, sets off and rolls in a
    /// straight line, raising dust. Rolling into an archer hurts him (1 damage) and stops the ball; a wall stops it too.
    /// Both blows are heavy: they break a skill being cast (ArcherCombat.HeavyHitFrame). An archer who rolls through
    /// the ball dodges it, and the ball goes on.
    ///
    /// The prefab (ArcherBeetleSetup builds it): the model on the child "Visual"; the dust of the roll is
    /// ArcherBeetleDust, which watches the animator, so a guest's puppet raises the same dust.
    public class ArcherBeetleEnemy : PackEnemy {
        [Header("Model")]
        public Transform body;
        public Transform shadow;

        [Header("Claw slam (Beetle_Attack: raised by frame 16, down on 19, back by 33)")]
        public float slamRange = 1.25f;
        public float slamWindup = 19f / 30f;
        [Tooltip("It stops turning after the archer this long before the claws come down: a step aside dodges it")]
        public float slamAimLock = 7f / 30f;
        public float slamRecover = 14f / 30f;
        [Tooltip("Where the claws land, m in front of the beetle, and how far around that point they reach")]
        public float slamAhead = 0.75f;
        public float slamReach = 0.75f;
        public float slamCooldown = 1.4f;
        public int slamDamage = 2;

        [Header("Roll (the only fast way it moves)")]
        [Tooltip("It rolls at the archer when he is farther than this and closer than rollMax, m")]
        public float rollMin = 2.6f;
        public float rollMax = 11f;
        public float rollSpeed = 7f;
        [Tooltip("The longest roll, m; it rolls a little past where the archer stood")]
        public float rollDistance = 10f;
        public float rollPast = 2.5f;
        [Tooltip("Beetle_RollIn: it curls up; it keeps turning after the archer until rollAimLock before it sets off")]
        public float curlTime = 20f / 30f;
        public float rollAimLock = 0.2f;
        public float uncurlTime = 23f / 30f;
        public float rollCooldown = 3.2f;
        [Tooltip("A roll hits an archer whose middle comes this close to the ball's middle, m")]
        public float rollHitRadius = 0.9f;
        public int rollDamage = 1;
        [Tooltip("The radius the Roll clip turns about (the Roll state's speed is set from it so the ball doesn't slide)")]
        public float ballRadius = 0.33f;

        [Header("Look")]
        public Color dust = new(0.56f, 0.45f, 0.33f, 1f);
        public Color spark = new(1f, 0.62f, 0.2f, 1f);
        public float corpseHold = 1.6f;

        /// rolling right now (the ball's dust, the camera)
        public bool Rolling { get; private set; }

        private float _nextSlam, _nextRoll, _phase = -1f;
        private readonly List<PackHero> _heroes = new();
        private ArcherAudio.Voice _rollVoice;
        private readonly List<(Collider a, Collider b)> _ignored = new();
        private static readonly int MoveHash = Animator.StringToHash("Move");

        protected override void Awake() {
            base.Awake();
            if (body == null) body = transform.Find("Visual");
            if (shadow == null) shadow = transform.Find("Shadow");
        }

        protected override void OnAggro() {
            ArcherAudio.Play("beetle_hit", AimPoint, 0.35f, 0.7f);
            _nextRoll = Time.time + Random.Range(1.2f, 2.4f);   // it doesn't set off the moment it sees him
        }

        protected override void Update() {
            base.Update();
            if (Dead) return;
            Steps();
        }

        /// a heavy chitin step on the ground: three per Walk cycle (the six legs go two by two, near enough)
        private void Steps() {
            Animator a = visual != null ? visual.animator : null;
            if (a == null || a.IsInTransition(0)) { _phase = -1f; return; }
            AnimatorStateInfo st = a.GetCurrentAnimatorStateInfo(0);
            if (st.shortNameHash != MoveHash) { _phase = -1f; return; }
            float phase = Mathf.Repeat(st.normalizedTime * 3f, 1f);
            if (_phase >= 0f && phase < _phase)
                ArcherAudio.Play("beetle_step", transform.position, 0.32f, 1f, 0f, 0.1f);
            _phase = phase;
        }

        protected override void TickChase() {
            Vector3 to = Flat(target.transform.position - transform.position);
            float dist = to.magnitude;
            if (dist <= slamRange && Time.time >= _nextSlam) {
                StartCoroutine(Slam());
                return;
            }
            if (dist >= rollMin && dist <= rollMax && Time.time >= _nextRoll && ClearRun(to)) {
                StartCoroutine(Roll());
                return;
            }
            if (dist <= slamRange * 0.8f) {
                // right next to him, waiting for the claws: only turn
                Face(to);
                visual.Play("Idle", 0.2f);
                return;
            }
            visual.Play("Move", 0.2f);
            Steer(to / Mathf.Max(dist, 0.01f), moveSpeed);
        }

        /// nothing solid (a wall, a pillar) between the beetle and the archer: the ball would only hit it
        private bool ClearRun(Vector3 to) {
            Vector3 origin = transform.position + Vector3.up * Mathf.Max(0.2f, cc.center.y);
            float len = to.magnitude - 0.5f;
            if (len <= 0f) return true;
            foreach (RaycastHit h in Physics.SphereCastAll(origin, cc.radius * 0.7f, to.normalized, len, ~0, QueryTriggerInteraction.Ignore)) {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<PackHero>() || h.collider.GetComponentInParent<ArcherController>()) continue;
                if (h.collider.GetComponentInParent<PackEnemy>()) continue;
                return false;
            }
            return true;
        }

        private void FindHeroes() {
            _heroes.Clear();
            foreach (PackHero h in FindObjectsByType<PackHero>(FindObjectsSortMode.None))
                if (h != null && !h.Dead) _heroes.Add(h);
        }

        /// the archer standing on the ground behind this hero (his own roll dodges)
        private static bool Dodging(PackHero h) {
            var ctrl = h.GetComponent<ArcherController>();
            return ctrl != null && ctrl.IsDodging;
        }

        // ------------------------------------------------------------------ the claw slam
        private IEnumerator Slam() {
            Current = State.Attack;
            Report("BEETLE_SLAM");
            visual.BlinkEnabled = false;
            visual.Play("Attack", 0.1f, true);
            ArcherAudio.Play("beetle_windup", AimPoint, 0.7f);
            Vector3 dir = transform.forward;
            for (float t = 0f; t < slamWindup; t += Time.deltaTime) {
                if (target && t < slamWindup - slamAimLock) {
                    Vector3 to = Flat(target.transform.position - transform.position);
                    if (to.sqrMagnitude > 1e-4f) dir = to.normalized;
                }
                Face(dir);
                visual.SetCharge(Mathf.Clamp01(t / slamWindup) * 0.6f);
                yield return null;
            }
            visual.SetCharge(0f);
            Vector3 at = transform.position + transform.forward * slamAhead;
            ArcherAudio.Play("beetle_slam", at);
            ArcherDirtBurst.Spawn(at, dust, spark, 14);
            FindHeroes();
            foreach (PackHero h in _heroes) {
                if (Flat(h.transform.position - at).magnitude > slamReach || Dodging(h)) continue;
                ArcherCombat.HeavyHitFrame = Time.frameCount;
                h.TakeHit(slamDamage, transform.forward);
            }
            yield return new WaitForSeconds(slamRecover);
            _nextSlam = Time.time + slamCooldown;
            visual.BlinkEnabled = true;
            Current = target ? State.Chase : State.Idle;
        }

        // ------------------------------------------------------------------ the roll
        private IEnumerator Roll() {
            Current = State.Attack;
            Report("BEETLE_CURL");
            visual.BlinkEnabled = false;
            visual.Play("RollIn", 0.08f, true);
            ArcherAudio.Play("beetle_curl", AimPoint, 0.8f);
            Vector3 dir = transform.forward;
            float run = rollDistance;
            for (float t = 0f; t < curlTime; t += Time.deltaTime) {
                if (target && t < curlTime - rollAimLock) {
                    Vector3 to = Flat(target.transform.position - transform.position);
                    if (to.sqrMagnitude > 1e-4f) {
                        dir = to.normalized;
                        run = Mathf.Min(rollDistance, to.magnitude + rollPast);
                    }
                }
                Face(dir);
                yield return null;
            }
            transform.rotation = Quaternion.LookRotation(dir);

            Report("BEETLE_ROLL");
            visual.Play("Roll", 0.04f, true);
            Rolling = true;
            _rollVoice = ArcherAudio.Loop("beetle_roll", 0.5f);
            FindHeroes();
            var passed = new HashSet<PackHero>();   // dodged it: the ball goes on past him
            bool bumped = false, walled = false;
            float done = 0f;
            while (done < run) {
                float step = Mathf.Min(rollSpeed * Time.deltaTime, run - done);
                Vector3 before = transform.position;
                Move(dir * step);
                float moved = Flat(transform.position - before).magnitude;
                done += step;
                foreach (PackHero h in _heroes) {
                    if (h == null || h.Dead || passed.Contains(h)) continue;
                    if (Flat(h.transform.position - transform.position).magnitude > rollHitRadius) continue;
                    if (Dodging(h)) {
                        // he rolls through it: the ball doesn't stop at him either
                        passed.Add(h);
                        foreach (Collider c in h.GetComponentsInChildren<Collider>())
                            if (!c.isTrigger) { Physics.IgnoreCollision(cc, c, true); _ignored.Add((cc, c)); }
                        continue;
                    }
                    ArcherCombat.HeavyHitFrame = Time.frameCount;
                    h.TakeHit(rollDamage, dir);
                    bumped = true;
                }
                if (bumped) break;
                if (moved < step * 0.35f && step > 1e-4f) { walled = true; break; }
                yield return null;
            }
            Rolling = false;
            ArcherAudio.Stop(_rollVoice, 0.12f);
            _rollVoice = default;
            foreach (var pair in _ignored) if (pair.a != null && pair.b != null) Physics.IgnoreCollision(pair.a, pair.b, false);
            _ignored.Clear();

            if (bumped || walled) {
                Report(bumped ? "BEETLE_BUMP" : "BEETLE_WALL");
                ArcherAudio.Play("beetle_bonk", AimPoint, bumped ? 1f : 0.8f);
                ArcherDirtBurst.Spawn(transform.position + dir * 0.35f, dust, spark, 10);
                knock = -dir * 4.5f;   // bounces back off him (~0.7 m)
            }
            visual.Play("RollOut", 0.06f, true);
            ArcherAudio.Play("beetle_uncurl", AimPoint, 0.6f, 1f, 0.1f);
            yield return new WaitForSeconds(uncurlTime);
            _nextRoll = Time.time + rollCooldown * Random.Range(0.85f, 1.25f);
            _nextSlam = Mathf.Max(_nextSlam, Time.time + 0.3f);
            visual.BlinkEnabled = true;
            Current = target ? State.Chase : State.Idle;
        }

        protected override void InterruptAttack() {
            Rolling = false;
            ArcherAudio.Stop(_rollVoice, 0.08f);
            _rollVoice = default;
            foreach (var pair in _ignored) if (pair.a != null && pair.b != null) Physics.IgnoreCollision(pair.a, pair.b, false);
            _ignored.Clear();
            if (visual != null) visual.SetCharge(0f);
        }

        public override void TakeHit(int amount, Vector3 direction) {
            if (Dead) return;
            base.TakeHit(amount, direction);
            if (!Dead) ArcherAudio.Play("beetle_hit", AimPoint, Current == State.Attack ? 0.6f : 0.8f);
        }

        /// Runs after the pack's Die(): it flips onto its back (Beetle_Death), the legs twitch and give in; then it
        /// sinks into a puff of dust.
        protected override IEnumerator Vanish() {
            ArcherAudio.Play("beetle_die", AimPoint);
            yield return new WaitForSeconds(46f / 30f + corpseHold);
            ArcherDirtBurst.Spawn(transform.position, dust, spark, 12);
            Vector3 from = body != null ? body.localPosition : Vector3.zero;
            Vector3 shadowScale = shadow != null ? shadow.localScale : Vector3.one;
            const float sink = 0.5f;
            for (float t = 0f; t < sink; t += Time.deltaTime) {
                float k = t / sink;
                if (body != null) body.localPosition = from + Vector3.down * (0.7f * k * k);
                if (shadow != null) shadow.localScale = shadowScale * (1f - k);
                yield return null;
            }
            Destroy(gameObject);
        }

        protected override void OnDisable() {
            base.OnDisable();
            ArcherAudio.Stop(_rollVoice, 0.05f);
            _rollVoice = default;
        }
    }
}
