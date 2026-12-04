using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Archero-style top-down follow camera: fixed pitch, smooth follow of the hero.</summary>
    public class ArcherTopDownCamera : MonoBehaviour
    {
        public Transform target;
        public Vector3 offset = new Vector3(0, 7.6f, -4.8f);
        [Tooltip("Look this far ahead (world +Z) of the hero so more of the arena in front is visible.")]
        public float lookAhead = 2.2f;
        public float smooth = 6f;

        void LateUpdate()
        {
            if (!target && ArcherHeroController.Active) target = ArcherHeroController.Active.transform;
            if (!target) return;
            Vector3 focus = target.position + Vector3.forward * lookAhead;
            Vector3 goal = focus + offset;
            transform.position = Vector3.Lerp(transform.position, goal, 1 - Mathf.Exp(-smooth * Time.deltaTime));
            transform.rotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);
        }
    }
}
