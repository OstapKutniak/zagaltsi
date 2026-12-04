using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Destroys a one-shot VFX instance after its longest particle system has finished.</summary>
    public class ArcherVfxAutoDestroy : MonoBehaviour
    {
        void Start()
        {
            float t = 0.1f;
            foreach (var ps in GetComponentsInChildren<ParticleSystem>())
                t = Mathf.Max(t, ps.main.duration + ps.main.startLifetime.constantMax);
            Destroy(gameObject, t + 0.1f);
        }
    }
}
