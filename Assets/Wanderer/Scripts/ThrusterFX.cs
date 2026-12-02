using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// One engine's exhaust: a faint, short plume of hot gas. The controllers scale the exhaust holder's Y with
    /// thrust; this reads that and sets how much gas flows. Smoothly ramped, no flicker.
    /// </summary>
    public class ThrusterFX : MonoBehaviour
    {
        public float rate = 240f;
        ParticleSystem ps;
        float k;

        void Awake() { ps = GetComponent<ParticleSystem>(); }

        void LateUpdate()
        {
            if (ps == null || transform.parent == null) return;
            float want = Mathf.Clamp01(Mathf.InverseLerp(1.5f, 7f, transform.parent.localScale.y) * 0.85f + 0.15f);
            k = Mathf.MoveTowards(k, want, Time.deltaTime * 3f);
            var em = ps.emission; em.rateOverTime = rate * k;
            var main = ps.main; main.startSpeedMultiplier = Mathf.Lerp(0.6f, 1.15f, k);
        }
    }
}
