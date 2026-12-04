using System.Collections;
using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Test hero: WASD / arrows to run (camera relative), Space or left mouse to shoot at the nearest
    /// enemy (auto-fires while standing still, Archero style). Takes damage, flashes, dies, R restarts (director).</summary>
    [RequireComponent(typeof(CharacterController))]
    public class ArcherHeroController : MonoBehaviour
    {
        public float moveSpeed = 3.4f;
        public float turnSpeed = 900f;
        public int maxHealth = 8;
        public float shootCooldown = 0.62f;
        public float shootDelay = 0.34f;   // Shoot clip releases on frame 10-11
        public float shootRange = 11f;
        public bool autoFireWhenStill = true;
        public ArcherArrow arrowPrefab;
        public Transform muzzle;
        public GameObject hitVfx;
        public ArcherCharacterVisual visual;

        public static ArcherHeroController Active { get; private set; }
        /// <summary>Optional external input (automated test bot). Null = keyboard/mouse.</summary>
        public static System.Func<Vector3> ExternalMove;
        public static System.Func<bool> ExternalShoot;
        public int Health { get; private set; }
        public bool Dead => Health <= 0;
        public Vector3 AimPoint => transform.position + Vector3.up * 0.45f;

        CharacterController cc;
        float nextShot, invulnerableUntil, verticalSpeed, actionLock;
        Vector3 knock;

        void OnEnable() { Active = this; }
        void OnDisable() { if (Active == this) Active = null; }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (!visual) visual = GetComponent<ArcherCharacterVisual>();
            Health = maxHealth;
        }

        void Start() { visual.Play("Idle", 0f, true); }

        void Update()
        {
            if (Dead) return;
            Vector3 input = Vector3.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) input.z += 1;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) input.z -= 1;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) input.x += 1;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) input.x -= 1;
            var cam = Camera.main;
            if (ExternalMove != null) { input = ExternalMove(); cam = null; }
            if (cam)
            {
                Vector3 f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                Vector3 r = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
                input = f * input.z + r * input.x;
            }
            if (input.sqrMagnitude > 1) input.Normalize();
            bool moving = input.sqrMagnitude > 0.01f && Time.time >= actionLock;

            verticalSpeed = cc.isGrounded ? -1f : verticalSpeed - 20f * Time.deltaTime;
            Vector3 velocity = (moving ? input * moveSpeed : Vector3.zero) + knock + Vector3.up * verticalSpeed;
            knock = Vector3.MoveTowards(knock, Vector3.zero, 18f * Time.deltaTime);
            cc.Move(velocity * Time.deltaTime);

            if (moving)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(input), turnSpeed * Time.deltaTime);
                if (Time.time >= actionLock) visual.Play("Run", 0.1f);
            }
            else if (Time.time >= actionLock) visual.Play("Idle", 0.15f);

            bool wantShot = ExternalShoot != null ? ExternalShoot() : (Input.GetKey(KeyCode.Space) || Input.GetMouseButton(0));
            var target = ArcherEnemy.FindNearest(transform.position, shootRange, true, true) ?? ArcherEnemy.FindNearest(transform.position, shootRange, true);
            if (!wantShot && autoFireWhenStill && !moving && target && target.Aggroed) wantShot = true;
            if (wantShot && Time.time >= nextShot) StartCoroutine(Shoot(target));
        }

        IEnumerator Shoot(ArcherEnemy target)
        {
            nextShot = Time.time + shootCooldown;
            actionLock = Time.time + shootDelay + 0.22f;
            Vector3 dir = target ? target.AimPoint - AimPoint : transform.forward;
            dir.y = 0;
            if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(dir);
            visual.Play("Shoot", 0.05f, true);
            yield return new WaitForSeconds(shootDelay);
            if (Dead || !arrowPrefab) yield break;
            Vector3 from = muzzle ? muzzle.position : AimPoint + transform.forward * 0.35f;
            Vector3 aim = target && !target.Dead ? target.AimPoint : from + transform.forward * 10f;
            var arrow = Instantiate(arrowPrefab, from, Quaternion.LookRotation((aim - from).normalized));
            arrow.Launch(gameObject);
        }

        public void Revive(Vector3 position, Quaternion rotation)
        {
            StopAllCoroutines();
            cc.enabled = false; transform.SetPositionAndRotation(position, rotation); cc.enabled = true;
            Health = maxHealth; knock = Vector3.zero; actionLock = 0; invulnerableUntil = Time.time + 1f;
            visual.Play("Idle", 0f, true);
        }

        public void TakeHit(int damage, Vector3 direction)
        {
            if (Dead || Time.time < invulnerableUntil) return;
            Health = Mathf.Max(0, Health - damage);
            ArcherEnemy.Log?.Invoke("HERO_HIT hp=" + Health + " by=" + (direction.sqrMagnitude > 0 ? "dir" : "?"));
            invulnerableUntil = Time.time + 0.6f;
            direction.y = 0;
            knock = direction.normalized * 4f;
            visual.Flash();
            if (hitVfx) Instantiate(hitVfx, AimPoint, Quaternion.identity);
            if (Dead)
            {
                StopAllCoroutines();
                visual.Play("Defeat", 0.05f, true);
            }
            else
            {
                actionLock = Time.time + 0.25f;
                visual.Play("Hit", 0.03f, true);
            }
        }
    }
}
