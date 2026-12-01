using UnityEngine;

namespace Wanderer
{
    /// <summary>Slow turning, bobbing or swaying for the title-screen backdrop.</summary>
    public class Spin : MonoBehaviour
    {
        public Vector3 degreesPerSecond;
        public float bob;          // metres up and down
        public float sway;         // degrees of slow camera sway
        Vector3 basePos; Quaternion baseRot;

        void Start() { basePos = transform.position; baseRot = transform.rotation; }

        void Update()
        {
            float t = Time.unscaledTime;
            if (degreesPerSecond != Vector3.zero) transform.Rotate(degreesPerSecond * Time.unscaledDeltaTime, Space.Self);
            if (bob > 0f) transform.position = basePos + Vector3.up * Mathf.Sin(t * 0.4f) * bob;
            if (sway > 0f) transform.rotation = baseRot * Quaternion.Euler(Mathf.Sin(t * 0.07f) * sway, Mathf.Sin(t * 0.05f) * sway * 1.5f, 0f);
        }
    }
}
