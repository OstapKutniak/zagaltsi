using System.Collections;
using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Wisp: keeps a ranged distance, strafes, winds up (pull back, tense, tremble) and shoots a purple
    /// fire bolt from its eye at the hero.</summary>
    public class ArcherWispEnemy : ArcherEnemy
    {
        public float preferredMin = 3.2f, preferredMax = 5.5f, fireRange = 8f;
        public float windup = 0.9f;       // Attack clip release at frame 27
        public float recover = 0.6f;
        public float cooldown = 2.0f;
        public Transform eye;
        public ArcherArrow projectilePrefab;
        public GameObject chargeVfx;
        public ParticleSystem aura;

        float nextAttack, strafeSign = 1, nextStrafeFlip;
        GameObject charge;

        protected override void Start() { base.Start(); nextAttack = Time.time + Random.Range(0.6f, 1.4f); }

        protected override void OnAggro() { nextAttack = Mathf.Max(nextAttack, Time.time + 0.8f); }   // readable reaction before the first shot

        Vector3 EyePos => eye ? eye.position : transform.position + Vector3.up * 0.6f + transform.forward * 0.2f;

        protected override void TickChase()
        {
            Vector3 to = Flat(target.transform.position - transform.position);
            float d = to.magnitude;
            Face(to);
            if (d <= fireRange && Time.time >= nextAttack && HasLineOfSight(EyePos, target.AimPoint)) { StartCoroutine(Cast()); return; }
            if (Time.time >= nextStrafeFlip) { strafeSign = -strafeSign; nextStrafeFlip = Time.time + Random.Range(1.2f, 2.4f); }
            Vector3 move;
            if (d > preferredMax) move = to.normalized;
            else if (d < preferredMin) move = -to.normalized;
            else move = Vector3.Cross(Vector3.up, to.normalized) * strafeSign * 0.6f;
            var avoided = Avoid(move.normalized);
            Move(avoided * moveSpeed * move.magnitude * Time.deltaTime);
            visual.Play("Move", 0.15f);
        }

        IEnumerator Cast()
        {
            Current = State.Attack;
            Report("WISP_WINDUP");
            visual.BlinkEnabled = false;
            visual.Play("Attack", 0.05f, true);
            float t = 0;
            bool charged = false;
            while (t < windup)
            {
                if (target) Face(Flat(target.transform.position - transform.position));
                if (!charged && t > 0.2f && chargeVfx) { charge = Instantiate(chargeVfx, EyePos + transform.forward * 0.16f, transform.rotation, eye ? eye : transform); charged = true; }
                visual.SetCharge(Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.15f, windup, t)));
                t += Time.deltaTime; yield return null;
            }
            visual.SetCharge(0);
            if (charge) Destroy(charge);
            if (target && projectilePrefab)
            {
                Vector3 from = EyePos + transform.forward * 0.12f;
                Vector3 aim = target.AimPoint;
                var p = Instantiate(projectilePrefab, from, Quaternion.LookRotation((aim - from).normalized));
                p.Launch(gameObject);
                Report("WISP_FIRE");
            }
            yield return new WaitForSeconds(recover);
            nextAttack = Time.time + cooldown;
            visual.BlinkEnabled = true;
            Current = target ? State.Chase : State.Idle;
        }

        protected override void InterruptAttack() { visual.SetCharge(0); if (charge) Destroy(charge); }

        protected override void Die()
        {
            if (aura) aura.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            base.Die();
        }

        protected override IEnumerator Vanish()
        {
            yield return new WaitForSeconds(0.25f);
            for (float t = 0; t < 1.0f; t += Time.deltaTime) { visual.SetDissolve(t / 1.0f); yield return null; }
            visual.SetDissolve(1);
            yield return new WaitForSeconds(0.4f);
            Destroy(gameObject);
        }
    }
}
