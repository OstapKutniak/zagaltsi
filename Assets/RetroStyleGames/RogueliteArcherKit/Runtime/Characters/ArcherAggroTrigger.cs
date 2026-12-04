using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Trigger sphere (kinematic rigidbody) that tells its enemy when the hero enters or leaves the radius.</summary>
    [RequireComponent(typeof(SphereCollider))]
    public class ArcherAggroTrigger : MonoBehaviour
    {
        public ArcherEnemy enemy;

        void OnTriggerEnter(Collider other)
        {
            var hero = other.GetComponentInParent<ArcherHeroController>();
            if (hero && enemy) enemy.OnHeroEnteredAggro(hero);
        }

        void OnTriggerExit(Collider other)
        {
            var hero = other.GetComponentInParent<ArcherHeroController>();
            if (hero && enemy) enemy.OnHeroLeftAggro(hero);
        }
    }
}
