using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// Film helper: two people fighting over a food packet. Runs after SuitWalker (which resets the bones each frame)
    /// and pulls both figures' arms forward onto the packet, shoving back and forth, the packet tugged between them.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class FilmTussle : MonoBehaviour
    {
        public Transform a, b, packet;
        Transform[] armsA, armsB;
        Vector3 aHome, bHome;

        static Transform Find(Transform root, string n)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n || t.name.EndsWith(":" + n)) return t;
            return null;
        }
        static Transform[] Arms(Transform r) => new[] { Find(r, "LeftArm"), Find(r, "RightArm"), Find(r, "LeftForeArm"), Find(r, "RightForeArm"), Find(r, "Spine") };

        void Start()
        {
            if (a) { armsA = Arms(a); aHome = a.position; }
            if (b) { armsB = Arms(b); bHome = b.position; }
        }

        void Pose(Transform who, Transform[] arms, float tug, float t)
        {
            if (who == null || arms == null) return;
            Vector3 right = who.right, up = who.up;
            void Swing(Transform bone, float deg, Vector3 axis) { if (bone) bone.rotation = Quaternion.AngleAxis(deg, axis) * bone.rotation; }
            // upper arms up and forward to the packet, forearms bent, the body leaning into it
            Swing(arms[0], -62f - tug * 12f, right); Swing(arms[1], -66f + tug * 10f, right);
            Swing(arms[0], 18f, up); Swing(arms[1], -18f, up);
            Swing(arms[2], -28f + Mathf.Sin(t * 9f) * 6f, right); Swing(arms[3], -24f, right);
            Swing(arms[4], 10f + tug * 8f, right);
        }

        void LateUpdate()
        {
            float t = Time.time;
            float tug = Mathf.Sin(t * 2.3f) * 0.7f + Mathf.Sin(t * 5.1f) * 0.3f;         // who's winning, second to second
            Vector3 ab = b && a ? (b.position - a.position).normalized : Vector3.forward;
            if (a) { a.position = aHome + ab * (-tug * 0.25f); Pose(a, armsA, tug, t); }
            if (b) { b.position = bHome + ab * (-tug * 0.25f); Pose(b, armsB, -tug, t + 1f); }
            if (packet && a && b)
            {
                Vector3 mid = (a.position + b.position) * 0.5f + Vector3.up * 1.35f;
                packet.position = mid + ab * (-tug * 0.12f);
                packet.rotation = Quaternion.LookRotation(ab) * Quaternion.Euler(Mathf.Sin(t * 7f) * 15f, 0f, Mathf.Sin(t * 4f) * 25f);
            }
        }
    }
}
