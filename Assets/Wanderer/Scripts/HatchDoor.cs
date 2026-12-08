using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// The ship's airtight hatch (owner, round 9: "it opens very easily like a door - everything must be realistic").
    /// It is a heavy plug door that seals on a rubber gasket. Opening it is a sequence, like a real airlock hatch:
    ///   1. hold E to turn the locking wheel (one and a half turns, the latch dogs draw back; let go and it stops),
    ///   2. the pressure equalises through the valve (a hiss), the seal breaks with a clunk,
    ///   3. the door is pushed straight out of the frame on its hinge arms,
    ///   4. and swings slowly aside on them - it is heavy.
    /// Closing runs the other way and ends with the wheel locking it shut (hold E again). The ship will not lift off
    /// unless it is sealed. The crew open it the same way (their hands on the wheel, no holding needed).
    /// </summary>
    public class HatchDoor : MonoBehaviour
    {
        public Transform hinge;              // the door hangs from this
        public Quaternion openRot = Quaternion.identity;
        public Vector3 pushOut;              // how far the hinge arms carry the door out of the frame (hinge's parent space)
        public Transform[] wheels;           // locking wheels, outside and in (children of the door)
        public Vector3 wheelAxis = Vector3.forward;   // the door's outward normal, in the door's own space
        public Vector3 use;                  // local point at the doorway (for the reach check)
        public float reach = 2.0f;
        public bool startOpen;

        // the sequence: 0 sealed .. 1 wide open
        const float PWheel = 0.24f, PHiss = 0.34f, PPush = 0.5f;
        const float TWheel = 1.8f, THiss = 0.9f, TPush = 1.2f, TSwing = 3.4f;
        float p, target;
        bool auto;                           // the crew: no need to hold the key
        int heldFrame = -10;
        Vector3 hingeRest;
        Quaternion[] wheelRest;
        AudioSource sfx;
        AudioClip clickClip, hissClip, clunkClip, creakClip;
        float lastClickAngle;

        public bool Open => p >= 0.999f;
        public bool Sealed => p <= 0.001f;
        public bool Moving => !Mathf.Approximately(p, target);
        public float Progress => p;

        void Start()
        {
            if (hinge != null) hingeRest = hinge.localPosition;
            if (wheels != null) { wheelRest = new Quaternion[wheels.Length]; for (int i = 0; i < wheels.Length; i++) if (wheels[i]) wheelRest[i] = wheels[i].localRotation; }
            p = target = startOpen ? 1f : 0f;
            lastClickAngle = Mathf.Clamp01(p / PWheel) * 540f;
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.spatialBlend = 1f; sfx.minDistance = 2f; sfx.maxDistance = 40f; sfx.playOnAwake = false;
            if (hinge != null) sfx.transform.position = hinge.position;
            MakeSounds();
            Apply();
        }

        /// <summary>The crew open and close it (they work the wheel themselves).</summary>
        public void Set(bool open) { target = open ? 1f : 0f; auto = true; }

        /// <summary>The player at the door (from inside, or hanging at the top of the hull ladder).</summary>
        public void Interact(Keyboard kb)
        {
            if (kb == null) return;
            var sc = GetComponent<ShipController>();
            if (sc != null && sc.InAir && Sealed) { Hud.Prompt("In flight - the hatch stays locked"); return; }
            bool still = Mathf.Approximately(p, target);
            string what = Open ? "Hold E   close the hatch"
                        : Sealed ? "Hold E   turn the locking wheel"
                        : target > p ? (p < PWheel ? "Hold E   turn the locking wheel" : "the hatch is opening")
                        : target < p ? (p <= PWheel ? "Hold E   lock the wheel" : "the hatch is closing")
                        : "Hold E   " + (p < 0.5f ? "open the hatch" : "close the hatch");
            Hud.Prompt(what);
            if (kb.eKey.wasPressedThisFrame)
            {
                if (Open) target = 0f;
                else if (Sealed) target = 1f;
                else if (still) target = p < PWheel ? 1f : (p < 0.5f ? 1f : 0f);
                auto = false;
            }
            if (kb.eKey.isPressed) heldFrame = Time.frameCount;
        }

        void Apply()
        {
            if (hinge == null) return;
            float push = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PHiss, PPush, p));
            float swing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PPush, 1f, p));
            hinge.localPosition = hingeRest + pushOut * push;
            hinge.localRotation = Quaternion.Slerp(Quaternion.identity, openRot, swing);
            if (wheels != null)
            {
                float ang = Mathf.Clamp01(p / PWheel) * 540f;                    // one and a half turns
                for (int i = 0; i < wheels.Length; i++)
                    if (wheels[i]) wheels[i].localRotation = Quaternion.AngleAxis(i == 0 ? ang : -ang, wheelAxis) * wheelRest[i];
                if (Mathf.Abs(ang - lastClickAngle) >= 30f) { lastClickAngle = Mathf.Round(ang / 30f) * 30f; Play(clickClip, 0.5f, Random.Range(0.92f, 1.08f)); }
            }
        }

        void Update()
        {
            var a = AstronautController.Current;
            var kb = Keyboard.current;
            // the player's hands at the door from inside (on the ladder, the ladder hands over to Interact)
            if (a != null && a.isActiveAndEnabled && kb != null && !GameMenu.Blocked && !a.Mantling && a.ClimbingOn == null)
            {
                Vector3 head = a.transform.position + Vector3.up * 1.4f;
                if (Vector3.Distance(head, transform.TransformPoint(use)) <= reach) Interact(kb);
            }
            bool held = Time.frameCount - heldFrame <= 1;

            if (Mathf.Approximately(p, target)) return;
            float dt = Time.deltaTime, dir = Mathf.Sign(target - p);
            float rate;
            if (p < PWheel || (dir < 0f && p <= PWheel)) { rate = PWheel / TWheel; if (!auto && !held) return; }     // the wheel needs a hand on it
            else if (p < PHiss || (dir < 0f && p <= PHiss)) rate = (PHiss - PWheel) / THiss;
            else if (p < PPush || (dir < 0f && p <= PPush)) rate = (PPush - PHiss) / TPush;
            else rate = (1f - PPush) / TSwing;
            float before = p;
            p = Mathf.Clamp01(p + dir * rate * dt);
            if (dir > 0f ? p > target : p < target) p = target;
            if (dir > 0f && before < PWheel && p >= PWheel) { Play(clunkClip, 0.9f, 1f); Play(hissClip, 0.7f, 1f); }   // unlocked: the seal breaks, air hisses
            if (dir > 0f && before < PPush && p >= PPush) Play(creakClip, 0.5f, 1f);                                   // the heavy swing
            if (dir < 0f && before > PPush && p <= PPush) Play(creakClip, 0.4f, 0.9f);
            if (dir < 0f && before > PHiss && p <= PHiss) { Play(clunkClip, 0.8f, 0.85f); Play(hissClip, 0.4f, 1.25f); }  // back in the frame, the seal takes
            if (dir < 0f && before > 0f && p <= 0f) Play(clunkClip, 1f, 0.7f);                                         // dogs home: locked
            Apply();
        }

        void Play(AudioClip c, float vol, float pitch) { if (c == null || sfx == null) return; sfx.pitch = pitch; sfx.PlayOneShot(c, vol); }

        // ------------------------------------------------------------------ the sounds, made here (no files)
        void MakeSounds()
        {
            const int SR = 44100;
            var rnd = new System.Random(17);
            float N() => (float)rnd.NextDouble() * 2f - 1f;
            // ratchet click: a tiny metal tick with a short ring
            int n = SR / 12; var d = new float[n];
            for (int i = 0; i < n; i++) { float t = i / (float)SR; d[i] = N() * Mathf.Exp(-t / 0.002f) * 0.8f + Mathf.Sin(t * 3100f * 6.283f) * Mathf.Exp(-t / 0.018f) * 0.4f; }
            clickClip = Clip("hatch_click", d, SR);
            // hiss: air through the equalising valve, swelling then dying
            n = (int)(SR * 1.3f); d = new float[n]; float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR; float env = Mathf.Clamp01(t / 0.12f) * Mathf.Exp(-Mathf.Max(0f, t - 0.25f) / 0.35f);
                float x = N(); lp += (x - lp) * 0.35f;
                d[i] = ((x - lp) * 0.7f + lp * 0.3f) * env * 0.7f;
            }
            hissClip = Clip("hatch_hiss", d, SR);
            // clunk: the seal breaking / the dogs going home - a heavy low knock with a metal ring
            n = (int)(SR * 0.6f); d = new float[n]; lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR; float x = N(); lp += (x - lp) * 0.05f;
                d[i] = Mathf.Sin(t * 70f * 6.283f * (1f + 0.5f * Mathf.Exp(-t / 0.02f))) * Mathf.Exp(-t / 0.09f) * 0.9f
                     + lp * Mathf.Exp(-t / 0.03f) * 2f + Mathf.Sin(t * 620f * 6.283f) * Mathf.Exp(-t / 0.14f) * 0.18f + Mathf.Sin(t * 1410f * 6.283f) * Mathf.Exp(-t / 0.09f) * 0.08f;
            }
            clunkClip = Clip("hatch_clunk", d, SR);
            // creak: the hinge arms taking the weight
            n = (int)(SR * 1.6f); d = new float[n]; float ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR; float f = 95f + 30f * Mathf.Sin(t * 2.1f) + 8f * N();
                ph += f / SR * 6.283f;
                float stick = Mathf.PerlinNoise(t * 22f, 0.3f) > 0.55f ? 1f : 0.25f;
                d[i] = (Mathf.Sin(ph) + 0.4f * Mathf.Sin(ph * 2.7f)) * stick * 0.18f * Mathf.Clamp01(t / 0.2f) * Mathf.Clamp01((1.6f - t) / 0.4f);
            }
            creakClip = Clip("hatch_creak", d, SR);
        }

        static AudioClip Clip(string name, float[] d, int sr)
        {
            float m = 1e-4f; foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v));
            for (int i = 0; i < d.Length; i++) d[i] = d[i] / m * 0.9f;
            var c = AudioClip.Create(name, d.Length, 1, sr, false); c.SetData(d, 0); return c;
        }
    }
}
