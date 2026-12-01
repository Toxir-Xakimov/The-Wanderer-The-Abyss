using UnityEngine;

namespace Wanderer
{
    /// <summary>In space the sun sits at the origin; aim the directional light from it towards the camera,
    /// so everything near the player is lit from the right side.</summary>
    public class SunLight : MonoBehaviour
    {
        void LateUpdate()
        {
            var c = Camera.main;
            if (c == null) return;
            Vector3 d = c.transform.position;
            if (d.sqrMagnitude > 1f) transform.rotation = Quaternion.LookRotation(d.normalized);
        }
    }
}
