using UnityEngine;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackHero = RSG.Archer.Characters.ArcherHeroController;
using PackGel = RSG.Archer.Characters.ArcherGelEnemy;
using PackVisual = RSG.Archer.Characters.ArcherCharacterVisual;

namespace Art.RiguliteArcher {
    /// Health of the Rigulite Archer and the bridge to the pack's enemies (Gel, Wisp).
    ///
    /// The pack enemies only know the pack's own ArcherHeroController: they aggro on it, aim at it and call its TakeHit.
    /// Their scripts are not ours to change, so the archer carries a disabled ArcherHeroController as a "target proxy":
    /// disabled = it never reads input or moves anything, but enemies still find it and hit it.
    /// Every hit lowers the proxy's (huge) health; this component watches that number and turns the difference
    /// into real damage on the archer (hit reaction, knockback, death).
    [DefaultExecutionOrder(50)]
    public class ArcherCombat : MonoBehaviour {
        private const string ProxyVisualName = "EnemyTargetProxyVisual";
        private const int ProxyHealth = 1000000;

        [SerializeField] private int _maxHealth = 8;
        [Tooltip("No second hit for this long after a hit")]
        [SerializeField] private float _hitInvulnerability = 0.7f;
        [Tooltip("The dodge roll passes through attacks")]
        [SerializeField] private bool _rollDodges = true;

        [System.NonSerialized] private ArcherController _ctrl;
        [System.NonSerialized] private PackHero _proxy;
        [System.NonSerialized] private int _health;
        [System.NonSerialized] private int _lastProxyHealth;
        [System.NonSerialized] private float _invulnerableUntil;
        [System.NonSerialized] private bool _ready;

        public int Health => _ready ? _health : _maxHealth;
        public int MaxHealth => _maxHealth;
        public bool IsDead => _ready && _health <= 0;
        /// Time.unscaledTime of the last hit taken / of the last revive (for the HUD); very negative = never
        public float LastDamageTime { get; private set; } = -100f;
        public float LastHealTime { get; private set; } = -100f;
        public int Kills { get; private set; }
        public PackHero TargetProxy => _proxy;

        /// An enemy whose blow is heavy sets this to Time.frameCount right before it hits the archer. Heavy blows
        /// break a skill being cast; light ones (a wisp's bolt, a bat's bite) only hurt. A gel's jump is heavy too:
        /// its script is the pack's, so that one is recognised by a gel attacking right next to the archer.
        public static int HeavyHitFrame = -1;

        /// an enemy fell: one more on the counter and a point of experience (ArcherProgress)
        public void CountKill() {
            Kills++;
            var progress = GetComponent<ArcherProgress>();
            if (progress != null) progress.AddXp(1f);
        }

        private void Setup() {
            _ready = true;
            _ctrl = GetComponent<ArcherController>();
            _health = _maxHealth;

            // after a script reload in Play mode the old proxy has lost its private state: build a fresh one
            PackHero old = GetComponent<PackHero>();
            if (old != null) Destroy(old);
            Transform oldVisual = transform.Find(ProxyVisualName);
            if (oldVisual != null) Destroy(oldVisual.gameObject);

            // the hero script wants a "visual" for flashes and animation calls: an empty one (no animator, no renderers)
            var visualGo = new GameObject(ProxyVisualName);
            visualGo.transform.SetParent(transform, false);
            var visual = visualGo.AddComponent<PackVisual>();
            visual.blinkLayer = -1;

            _proxy = gameObject.AddComponent<PackHero>();
            _proxy.visual = visual;
            _proxy.autoFireWhenStill = false;
            _proxy.maxHealth = ProxyHealth;
            _proxy.Revive(transform.position, transform.rotation);   // health = maxHealth
            _proxy.enabled = false;                                   // never runs its own Update (input, movement, shooting)
            _lastProxyHealth = _proxy.Health;
        }

        private void LateUpdate() {
            if (!_ready) Setup();
            if (_ctrl == null || _proxy == null)
                return;

            bool dead = _ctrl.IsDead;
            if (dead && _health > 0) {
                _health = 0;   // killed with the K key
                LastDamageTime = Time.unscaledTime;
            } else if (!dead && _health <= 0) {
                // revived (K): full health, a second of grace
                _health = _maxHealth;
                LastHealTime = Time.unscaledTime;
                _invulnerableUntil = Time.time + 1f;
                _proxy.Revive(transform.position, transform.rotation);
                _lastProxyHealth = _proxy.Health;
            }

            int proxyHealth = _proxy.Health;
            if (!dead && proxyHealth < _lastProxyHealth)
                ApplyDamage(_lastProxyHealth - proxyHealth);
            _lastProxyHealth = proxyHealth;

            dead = _ctrl.IsDead;
            if (dead) {
                // enemies drop a dead target; the proxy ignores hits for a moment after each one, so keep trying
                if (!_proxy.Dead) {
                    _proxy.TakeHit(int.MaxValue, Vector3.zero);
                    _lastProxyHealth = _proxy.Health;
                }
                return;
            }

            // every enemy in reach hunts the archer (the proxy is disabled, so the pack's own "aggro when shot" can't find it)
            var all = PackEnemy.All;
            for (int i = 0; i < all.Count; i++) {
                PackEnemy e = all[i];
                if (e == null || e.Dead || e.Aggroed)
                    continue;
                Vector3 to = e.transform.position - transform.position;
                to.y = 0f;
                if (to.magnitude < e.aggroRadius * 2f)
                    e.OnHeroEnteredAggro(_proxy);
            }
        }

        /// A trap hurts the archer (ArcherTrap): spikes and the pit whatever he does, a turret bolt or the pendulum
        /// unless he rolls through. Shares the grace time after a hit with the enemies. True if it hurt.
        public bool TrapHit(int damage, Vector3 from, bool heavy, bool dodgeable) {
            if (!_ready || _ctrl == null || _ctrl.IsDead || Time.time < _invulnerableUntil || (dodgeable && _rollDodges && _ctrl.IsDodging))
                return false;
            _health = Mathf.Max(0, _health - damage);
            _invulnerableUntil = Time.time + _hitInvulnerability;
            LastDamageTime = Time.unscaledTime;
            if (_health <= 0) _ctrl.Kill();
            else _ctrl.TakeHit(transform.position - from, heavy);
            return true;
        }

        private void ApplyDamage(int damage) {
            if (Time.time < _invulnerableUntil || (_rollDodges && _ctrl.IsDodging))
                return;
            _health = Mathf.Max(0, _health - damage);
            _invulnerableUntil = Time.time + _hitInvulnerability;
            LastDamageTime = Time.unscaledTime;

            // the proxy doesn't tell where the hit came from: push away from the nearest enemy
            Vector3 dir = -transform.forward;
            PackEnemy nearest = PackEnemy.FindNearest(transform.position, 40f, true);
            if (nearest != null)
                dir = transform.position - nearest.transform.position;

            bool heavy = HeavyHitFrame == Time.frameCount;
            var all = PackEnemy.All;
            for (int i = 0; i < all.Count && !heavy; i++) {
                PackEnemy e = all[i];
                if (e is not PackGel || e.Dead || e.Current != PackEnemy.State.Attack)
                    continue;
                Vector3 to = e.transform.position - transform.position;
                to.y = 0f;
                heavy = to.magnitude < 1.7f;
            }

            if (_health <= 0) _ctrl.Kill();
            else _ctrl.TakeHit(dir, heavy);
        }
    }
}
