using System.Collections.Generic;
using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// Describes one cave tunnel (its centre line and radius). Used to tell how deep inside a cave
    /// a point is, so the day/night lighting can fade to real darkness underground.
    /// </summary>
    public class CaveZone : MonoBehaviour
    {
        public Vector3[] path;      // world-space centre line, from the mouth inwards
        public float[] radius;
        public float darkAfter = 28f;   // metres from the mouth until it is fully dark

        static readonly List<CaveZone> all = new List<CaveZone>();
        float[] arc;

        void OnEnable()
        {
            all.Add(this);
            arc = new float[path.Length];
            for (int i = 1; i < path.Length; i++) arc[i] = arc[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        }

        void OnDisable() { all.Remove(this); }

        /// <summary>0 = outside, 1 = deep inside a cave.</summary>
        public static float Darkness(Vector3 p)
        {
            float best = 0f;
            foreach (var z in all) best = Mathf.Max(best, z.Inside(p));
            return best;
        }

        float Inside(Vector3 p)
        {
            if (path == null || path.Length < 2) return 0f;
            float result = 0f;
            for (int i = 0; i < path.Length - 1; i++)
            {
                Vector3 a = path[i], b = path[i + 1], ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
                float d = Vector3.Distance(p, a + ab * t);
                float r = Mathf.Lerp(radius[i], radius[i + 1], t);
                if (d > r + 1.5f) continue;
                float s = Mathf.Lerp(arc[i], arc[i + 1], t);
                float k = Mathf.Clamp01((s - 3f) / (darkAfter - 3f));
                result = Mathf.Max(result, k * k * (3f - 2f * k));
            }
            return result;
        }
    }
}
