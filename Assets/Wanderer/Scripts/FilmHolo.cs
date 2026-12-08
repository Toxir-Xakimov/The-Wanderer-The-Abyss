using UnityEngine;

namespace Wanderer
{
    /// <summary>Film helper: the holographic ID card over a citizen's wrist device; flickers on, hovers, glows.</summary>
    public class FilmHolo : MonoBehaviour
    {
        public float on;                    // 0..1, set by the director
        Vector3 baseScale;
        void Awake() { baseScale = transform.localScale; }
        void LateUpdate()
        {
            float k = on > 0.01f ? on * (0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 12f, 0.3f)) : 0f;
            transform.localScale = new Vector3(baseScale.x, baseScale.y * Mathf.Clamp01(on * 1.6f), baseScale.z);
            foreach (var g in GetComponentsInChildren<CanvasGroup>()) g.alpha = k;
            var cam = Camera.main;
            if (cam) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
        }
    }
}
