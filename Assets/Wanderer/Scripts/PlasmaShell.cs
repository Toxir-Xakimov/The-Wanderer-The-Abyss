using UnityEngine;

namespace Wanderer
{
    /// <summary>Shows the glowing bow shock around the ship's nose while it burns through an atmosphere.</summary>
    public class PlasmaShell : MonoBehaviour
    {
        Renderer r;
        Vector3 baseScale;
        void Awake() { r = GetComponent<Renderer>(); baseScale = transform.localScale; }
        void LateUpdate()
        {
            float p = EntryFX.Plasma;
            r.enabled = p > 0.02f;
            if (!r.enabled) return;
            float flick = 1f + 0.08f * Mathf.Sin(Time.time * 41f) + 0.05f * Mathf.Sin(Time.time * 67f);
            transform.localScale = new Vector3(baseScale.x * (0.8f + 0.3f * p), baseScale.y * Mathf.Lerp(0.15f, 1f, p) * flick, baseScale.z * (0.8f + 0.3f * p));
            r.material.SetFloat("_Intensity", 0.45f * p);
        }
    }
}
