using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// The ship's moving outside parts: the four landing legs fold up against the hull once it's high enough and
    /// swing back down for landing; the thruster bay doors open while the engines run.
    /// </summary>
    public class LegRig : MonoBehaviour
    {
        public Transform[] legs;
        public Quaternion[] folded;
        public Transform[] bayDoors;
        public Quaternion[] bayOpen;
        public bool startFolded;               // in space and on the menu the legs are stowed
        [Range(0f, 1f)] public float fold, bays;
        float foldWant, baysWant;

        void Awake()
        {
            if (startFolded) { fold = foldWant = 1f; bays = baysWant = 0f; }
            Apply();
        }

        /// <summary>Legs: 0 = down, 1 = stowed. Bays: 0 = closed, 1 = open.</summary>
        public void Want(float legsFolded, float baysOpen) { foldWant = legsFolded; baysWant = baysOpen; }
        public bool Down => fold < 0.02f;

        void Update()
        {
            float f = Mathf.MoveTowards(fold, foldWant, Time.deltaTime / 2.8f);   // about 3 s to fold or unfold
            float b = Mathf.MoveTowards(bays, baysWant, Time.deltaTime / 0.9f);
            if (f != fold || b != bays) { fold = f; bays = b; Apply(); }
        }

        void Apply()
        {
            float k = Mathf.SmoothStep(0f, 1f, fold), kb = Mathf.SmoothStep(0f, 1f, bays);
            if (legs != null) for (int i = 0; i < legs.Length; i++) if (legs[i]) legs[i].localRotation = Quaternion.Slerp(Quaternion.identity, folded[i], k);
            if (bayDoors != null) for (int i = 0; i < bayDoors.Length; i++) if (bayDoors[i]) bayDoors[i].localRotation = Quaternion.Slerp(Quaternion.identity, bayOpen[i], kb);
        }
    }
}
