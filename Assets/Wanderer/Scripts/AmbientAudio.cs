using UnityEngine;

namespace Wanderer
{
    /// <summary>Wind outside, a dripping drone inside caves; crossfades by how deep in a cave the camera is.</summary>
    public class AmbientAudio : MonoBehaviour
    {
        public AudioClip wind;
        public AudioClip cave;
        public float windVolume = 0.45f;
        public float caveVolume = 0.6f;

        AudioSource windSrc, caveSrc;
        float dark;

        AudioSource Loop(AudioClip clip)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.playOnAwake = false;
            if (clip != null) s.Play();
            return s;
        }

        void Start()
        {
            windSrc = Loop(wind);
            caveSrc = Loop(cave);
        }

        void Update()
        {
            var cam = Camera.main;
            float target = cam != null ? CaveZone.Darkness(cam.transform.position) : 0f;
            dark = Mathf.MoveTowards(dark, target, Time.deltaTime * 0.7f);
            windSrc.volume = windVolume * (0.55f + 0.7f * WindFX.Gust) * (1f - dark) * (InteriorController.Inside ? 0.12f : 1f);   // muffled inside the hull
            caveSrc.volume = caveVolume * dark;
        }
    }
}
