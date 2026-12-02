using UnityEngine;

namespace Wanderer
{
    /// <summary>A rock that hangs in the air, bobbing and turning slowly (Umbra's low, strange gravity).</summary>
    public class Floater : MonoBehaviour
    {
        public float amp = 0.8f, speed = 0.4f, spin = 4f;
        Vector3 home; float ph;
        void Start() { home = transform.position; ph = Random.value * 10f; }
        void Update()
        {
            transform.position = home + Vector3.up * Mathf.Sin(Time.time * speed + ph) * amp;
            transform.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);
        }
    }
}
