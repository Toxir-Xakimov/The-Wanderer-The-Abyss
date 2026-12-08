using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// Film helper: moves an object along its own forward at 'speed' (maglev cars racing down the avenue) and wraps it
    /// back to the start of the street when it passes the end, so the traffic never runs out. 'hover' bobs it gently on
    /// its magnets. Walkers (SuitWalker moves them) only use the wrap.
    /// </summary>
    public class FilmMover : MonoBehaviour
    {
        public float speed;
        public Vector3 axisOrigin;          // a point on the street's centre line (world)
        public Vector3 axis = Vector3.forward;
        public float wrapLength = 600f;     // street length; objects live in [-wrapLength/2, +wrapLength/2] along the axis
        public float hover;                 // bob amplitude (m)
        float seed, baseY;
        Transform[] wheels;                 // a road car's Wheel_FL/FR/RL/RR turn as it drives (radius ~0.35 m)

        void Start()
        {
            seed = Random.value * 10f; baseY = transform.position.y;
            var w = new System.Collections.Generic.List<Transform>();
            foreach (var t in GetComponentsInChildren<Transform>()) if (t.name.StartsWith("Wheel_")) w.Add(t);
            wheels = w.ToArray();
        }

        void Update()
        {
            if (speed != 0f) transform.position += transform.forward * speed * Time.deltaTime;
            if (speed != 0f && wheels.Length > 0)
            {
                float deg = speed * Time.deltaTime / 0.35f * Mathf.Rad2Deg;
                foreach (var w in wheels) w.RotateAround(w.position, transform.right, deg);
            }
            float along = Vector3.Dot(transform.position - axisOrigin, axis);
            float half = wrapLength * 0.5f;
            bool wrapped = false;
            if (along > half) { transform.position -= axis * wrapLength; wrapped = true; }
            else if (along < -half) { transform.position += axis * wrapLength; wrapped = true; }
            if (wrapped) foreach (var t in GetComponentsInChildren<TrailRenderer>()) t.Clear();     // no streak across the whole street
            if (hover > 0f)
            {
                var p = transform.position; p.y = baseY + Mathf.Sin(Time.time * 1.7f + seed) * hover; transform.position = p;
            }
        }
    }
}
