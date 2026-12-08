using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// A ladder you climb yourself: walk into it (W) to grab it, W / S to climb, SPACE to let go.
    /// At the top keep pressing W and you step off onto the floor above ('exit'); walking into the top of the ladder
    /// from that floor takes you back onto it. The ladder on the hull leads to the hatch: the door must be open
    /// (E opens it from the top of the ladder).
    /// </summary>
    public class Ladder : MonoBehaviour
    {
        public Vector3 bottom, top;          // local points on the ladder's centre line (at hand height: feet + 0.9)
        public Vector3 outward = Vector3.forward;   // local direction to the climber's side
        public Vector3 exit;                 // local point on the upper floor where you step off
        public bool hasExit;
        public HatchDoor door;               // if set, it must be open to step off at the top
        public float reach = 1.1f;

        /// <summary>How far the climber's feet hang off the ladder's centre line.</summary>
        public const float HangOut = 0.32f;
        /// <summary>Rung spacing; the first rung is one step over the lower floor (as built in Blender).</summary>
        public const float RungStep = 0.3f;

        public Vector3 Bottom => transform.TransformPoint(bottom);
        public Vector3 Top => transform.TransformPoint(top);
        public Vector3 Out => transform.TransformDirection(outward).normalized;
        public Vector3 Exit => transform.TransformPoint(exit);
        /// <summary>The lower floor's height.</summary>
        public float FloorY => Bottom.y - 0.9f;
        /// <summary>Where the climber's feet are when hanging at the very top.</summary>
        public Vector3 TopHang => Top + Out * HangOut - Vector3.up * 0.9f;

        /// <summary>Closest point on the ladder to p, and how far along it (0 bottom .. 1 top).</summary>
        public Vector3 Closest(Vector3 p, out float t)
        {
            Vector3 a = Bottom, b = Top, ab = b - a;
            t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return a + ab * t;
        }

        /// <summary>The point on the ladder's centre line at height y (may run past either end).</summary>
        public Vector3 AtHeight(float y)
        {
            Vector3 a = Bottom, b = Top;
            return a + (b - a) * ((y - a.y) / Mathf.Max(0.01f, b.y - a.y));
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>
        /// Where to stand after stepping off the top: the exit point, moved further onto the floor until the whole body
        /// fits (at the hatch the exit sat under the sloping lintel: the head stuck in the hull and you could not move).
        /// </summary>
        public Vector3 SafeExit()
        {
            Vector3 e = Exit, inward = Flat(-Out).normalized;
            for (int i = 0; i <= 20; i++)
            {
                Vector3 p = e + inward * (0.1f * i);
                if (!Blocked(p)) return i > 0 ? p + inward * 0.15f : p;
            }
            return e;
        }

        /// <summary>Does a standing body fit here (nothing solid in the way)?</summary>
        public static bool BodyFits(Vector3 feet) => !Blocked(feet);

        static bool Blocked(Vector3 feet)
        {
            foreach (var c in Physics.OverlapCapsule(feet + Vector3.up * 0.5f, feet + Vector3.up * 1.55f, 0.42f, ~0, QueryTriggerInteraction.Ignore))
                if (c.GetComponentInParent<AstronautController>() == null && c.GetComponentInParent<CrewMember>() == null) return true;
            return false;
        }

        void Update()
        {
            var a = AstronautController.Current;
            if (a == null || !a.isActiveAndEnabled || a.Mantling || GameMenu.Blocked) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            if (a.ClimbingOn == this)
            {
                Closest(a.transform.position + Vector3.up * 0.9f, out float t);
                if (hasExit && t > 0.92f)
                {
                    if (door != null && !door.Open)
                    {
                        // hanging at the top in front of the closed hatch: work its wheel from here (HatchDoor)
                        door.Interact(kb);
                        return;
                    }
                    if (a.ClimbStartT < 0.85f && kb.wKey.isPressed)
                    {
                        a.StopClimbing(false);
                        a.Mantle(SafeExit(), Flat(-Out));                       // over the top and onto the floor
                    }
                }
                return;
            }
            if (a.ClimbingOn != null) return;
            Vector3 feet = a.transform.position;
            Vector3 f = a.transform.forward; f.y = 0f; f.Normalize();
            // from below: walk into the ladder
            Vector3 c = Closest(feet + Vector3.up * 0.9f, out float tt);
            Vector3 d = Flat(c - (feet + Vector3.up * 0.9f));
            if (d.magnitude < reach && feet.y < Top.y - 1.3f)
            {
                if (kb.wKey.isPressed && Vector3.Dot(f, -Out) > 0.3f) a.StartClimbing(this);
                return;
            }
            // from the floor at the top: walk into the top of the ladder and you swing onto it
            if (hasExit && Mathf.Abs(feet.y - (Top.y - 0.9f)) < 0.6f)
            {
                Vector3 toTop = Flat(Top - feet);
                if (toTop.magnitude < (door != null ? 2.4f : 1.5f) && kb.wKey.isPressed && Vector3.Dot(f, toTop.normalized) > 0.5f)
                {
                    if (door != null && !door.Open) return;
                    a.Mantle(TopHang, Flat(-Out), this);
                }
            }
        }
    }
}
