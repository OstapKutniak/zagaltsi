using System.Collections;
using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Gel: hops toward the hero, winds up (clearly telegraphed squash, lean back and tremble) and lunges.</summary>
    public class ArcherGelEnemy : ArcherEnemy
    {
        public float attackRange = 1.5f;
        public float windup = 0.67f;     // Attack clip frames 0-20
        public float dashTime = 0.2f;    // frames 20-26
        public float dashDistance = 1.8f;
        public float recover = 0.5f;
        public float cooldown = 0.9f;
        public int damage = 1;
        public GameObject chargeVfx;

        float nextAttack;
        GameObject charge;

        protected override void TickChase()
        {
            Vector3 to = Flat(target.transform.position - transform.position);
            if (to.magnitude <= attackRange && Time.time >= nextAttack) { StartCoroutine(Lunge()); return; }
            if (to.magnitude > 0.6f) { Steer(to.normalized, moveSpeed); visual.Play("Move", 0.1f); }
            else { Face(to); visual.Play("Idle", 0.15f); }
        }

        IEnumerator Lunge()
        {
            Current = State.Attack;
            Report("GEL_WINDUP");
            visual.BlinkEnabled = false;
            visual.Play("Attack", 0.05f, true);
            if (chargeVfx) charge = Instantiate(chargeVfx, transform.position, transform.rotation, transform);
            float t = 0;
            while (t < windup)
            {
                if (target) Face(Flat(target.transform.position - transform.position));
                t += Time.deltaTime; yield return null;
            }
            if (charge) Destroy(charge);
            Vector3 dir = transform.forward;
            Report("GEL_LUNGE");
            bool hit = false; t = 0;
            while (t < dashTime)
            {
                float k = Time.deltaTime / dashTime;
                Move(dir * dashDistance * k * 1.15f);
                if (!hit && target && !target.Dead && Flat(target.transform.position - transform.position).magnitude < cc.radius + 0.42f)
                {
                    hit = true; target.TakeHit(damage, dir);
                }
                t += Time.deltaTime; yield return null;
            }
            yield return new WaitForSeconds(recover);
            nextAttack = Time.time + cooldown;
            visual.BlinkEnabled = true;
            Current = target ? State.Chase : State.Idle;
        }

        protected override void InterruptAttack() { if (charge) Destroy(charge); }

        protected override IEnumerator Vanish()
        {
            yield return new WaitForSeconds(0.7f);
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { visual.SetFade(1 - t / 1.2f); yield return null; }
            Destroy(gameObject);
        }
    }
}
