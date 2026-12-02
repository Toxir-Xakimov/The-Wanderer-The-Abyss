using UnityEngine;

namespace Wanderer
{
    /// <summary>Erupts every so often: a tall column of steam (or ash) with a hiss, then quiet again.</summary>
    public class Geyser : MonoBehaviour
    {
        public float minGap = 9f, maxGap = 18f, burst = 4.5f;
        ParticleSystem ps; AudioSource au; float next, until;
        void Start() { ps = GetComponentInChildren<ParticleSystem>(); au = GetComponent<AudioSource>(); next = Time.time + Random.Range(2f, maxGap); }
        void Update()
        {
            if (ps == null) return;
            if (Time.time > next) { until = Time.time + burst; next = until + Random.Range(minGap, maxGap); ps.Play(); if (au != null) au.Play(); }
            if (until > 0f && Time.time > until) { ps.Stop(); until = 0f; }
            if (au != null && au.isPlaying) au.volume = until > 0f ? Mathf.MoveTowards(au.volume, 0.7f, Time.deltaTime) : Mathf.MoveTowards(au.volume, 0f, Time.deltaTime * 0.6f);
        }
    }
}
