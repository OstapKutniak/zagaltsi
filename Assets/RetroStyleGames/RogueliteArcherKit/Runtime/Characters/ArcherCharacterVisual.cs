using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Shared visual helpers: animator state cross-fades, random blinking on a masked layer,
    /// hit flash and defeat fade through MaterialPropertyBlocks (materials are never instanced).</summary>
    [DisallowMultipleComponent]
    public class ArcherCharacterVisual : MonoBehaviour
    {
        public Animator animator;
        public Renderer[] renderers;
        [Tooltip("Animator layer that holds the Blink state (masked to the eye bones). -1 disables blinking.")]
        public int blinkLayer = 1;
        public Vector2 blinkInterval = new Vector2(1.8f, 4.5f);
        public float hitFlashTime = 0.14f;

        static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        static readonly int FadeId = Shader.PropertyToID("_Fade");
        static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        static readonly int ChargeId = Shader.PropertyToID("_Charge");

        MaterialPropertyBlock block;
        float flashUntil, nextBlink, blinkEnd = -1, fade = 1, dissolve, charge;
        string current;
        public bool BlinkEnabled { get; set; } = true;

        void Awake()
        {
            if (!animator) animator = GetComponentInChildren<Animator>();
            if (renderers == null || renderers.Length == 0) renderers = GetComponentsInChildren<Renderer>();
            block = new MaterialPropertyBlock();
            nextBlink = Time.time + Random.Range(blinkInterval.x, blinkInterval.y);
        }

        public void Play(string state, float fadeTime = 0.08f, bool restart = false)
        {
            if (!animator) return;
            if (!restart && current == state) return;
            current = state;
            animator.CrossFadeInFixedTime(state, fadeTime, 0, 0f);
        }

        public string Current => current;

        public void Flash() { flashUntil = Time.time + hitFlashTime; }
        public void SetFade(float value) { fade = Mathf.Clamp01(value); }
        public void SetDissolve(float value) { dissolve = Mathf.Clamp01(value); }
        public void SetCharge(float value) { charge = Mathf.Clamp01(value); }

        void Update()
        {
            if (animator && blinkLayer >= 0 && BlinkEnabled && Time.time >= nextBlink)
            {
                animator.SetLayerWeight(blinkLayer, 1f);
                animator.Play("Blink", blinkLayer, 0f);
                ArcherEnemy.Log?.Invoke("BLINK " + name);
                blinkEnd = Time.time + 0.3f;
                // occasional double blink reads as more alive
                nextBlink = Time.time + (Random.value < 0.2f ? 0.32f : Random.Range(blinkInterval.x, blinkInterval.y));
            }
            if (animator && blinkLayer >= 0 && blinkEnd > 0 && (Time.time >= blinkEnd || !BlinkEnabled)) { animator.SetLayerWeight(blinkLayer, 0f); blinkEnd = -1; }
            if (!BlinkEnabled && nextBlink < Time.time + 0.6f) nextBlink = Time.time + 0.6f;
            float flash = Mathf.Clamp01((flashUntil - Time.time) / hitFlashTime);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (!r) continue;
                r.GetPropertyBlock(block);
                block.SetFloat(HitFlashId, flash);
                block.SetFloat(FadeId, fade);
                block.SetFloat(DissolveId, dissolve);
                block.SetFloat(ChargeId, charge);
                r.SetPropertyBlock(block);
            }
        }
    }
}
