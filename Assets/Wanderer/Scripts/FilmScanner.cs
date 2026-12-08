using UnityEngine;

namespace Wanderer
{
    /// <summary>Film helper: a robocop's scanning eye - the light pulses and the beam sweeps side to side.</summary>
    public class FilmScanner : MonoBehaviour
    {
        public Light eye;
        public Transform beam;
        void Update()
        {
            float t = Time.time;
            if (eye) eye.intensity = 6f + 4f * Mathf.Sin(t * 6f);
            if (beam) beam.localRotation = Quaternion.Euler(8f, Mathf.Sin(t * 1.3f) * 35f, 0f);
        }
    }
}
