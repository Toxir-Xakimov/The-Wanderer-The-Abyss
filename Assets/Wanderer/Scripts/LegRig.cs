using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// The ship's moving outside parts: the four landing legs (the big holders) are stowed inside the hull once it's high
    /// enough: two doors open beside each leg, the leg swings in until it hangs straight down, slides up into the hull and
    /// the doors close behind it (and the other way round for landing). Landed, the engines slide up into their bay and the four bay doors close
    /// over them; before lift-off the doors swing open and the engines come back down.
    /// </summary>
    public class LegRig : MonoBehaviour
    {
        public Transform[] legs;
        public Quaternion[] folded;            // the leg hanging straight down (first half of the fold)
        public Vector3[] legRest;              // each leg pivot's local position when down
        public Vector3 legSlide = new Vector3(0f, 4f, 0f);   // how far it slides up into the hull (second half)
        public Transform[] legDoors;           // two per leg, hinged on their outer edges
        public Quaternion[] legDoorOpen;
        public Transform[] bayDoors;
        public Quaternion[] bayOpen;
        public Transform engines;              // slides up by 'engineTravel' (local) when the bay is closed
        public float engineTravel = 2.2f;
        public bool startFolded;               // in space and on the menu the legs are stowed
        [Range(0f, 1f)] public float fold, bays;
        float foldWant, baysWant;

        void Awake()
        {
            if (startFolded) { fold = foldWant = 1f; bays = baysWant = 1f; }
            Apply();
        }

        /// <summary>Legs: 0 = down, 1 = stowed. Bays: 0 = closed, 1 = open.</summary>
        public void Want(float legsFolded, float baysOpen) { foldWant = legsFolded; baysWant = baysOpen; }
        public bool Down => fold < 0.02f;

        void Update()
        {
            float f = Mathf.MoveTowards(fold, foldWant, Time.deltaTime / 2.8f);   // about 3 s to fold or unfold
            float b = Mathf.MoveTowards(bays, baysWant, Time.deltaTime / 1.6f);   // doors, then engines
            if (f != fold || b != bays) { fold = f; bays = b; Apply(); }
        }

        void Apply()
        {
            float k = Mathf.SmoothStep(0f, 1f, fold), kb = Mathf.SmoothStep(0f, 1f, bays);
            // doors open while the leg is out or moving (they shut only once it is inside); the leg swings, then slides
            float swing = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fold / 0.45f)), slide = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((fold - 0.45f) / 0.4f));
            float lid = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((fold - 0.86f) / 0.14f));
            if (legs != null)
                for (int i = 0; i < legs.Length; i++)
                {
                    if (!legs[i]) continue;
                    legs[i].localRotation = Quaternion.Slerp(Quaternion.identity, folded[i], legRest != null && legRest.Length == legs.Length ? swing : k);
                    if (legRest != null && legRest.Length == legs.Length) legs[i].localPosition = legRest[i] + legSlide * slide;
                }
            if (legDoors != null) for (int i = 0; i < legDoors.Length; i++) if (legDoors[i]) legDoors[i].localRotation = Quaternion.Slerp(Quaternion.identity, legDoorOpen[i], lid);
            // engines first move out of the way of the doors: doors use the first half, engines the second when opening
            float door = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(bays * 2f)), eng = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(bays * 2f - 1f));
            if (bayDoors != null) for (int i = 0; i < bayDoors.Length; i++) if (bayDoors[i]) bayDoors[i].localRotation = Quaternion.Slerp(Quaternion.identity, bayOpen[i], door);
            if (engines) engines.localPosition = Vector3.up * engineTravel * (1f - eng);
        }
    }
}
