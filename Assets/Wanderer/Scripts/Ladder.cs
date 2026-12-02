using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// A ladder you can climb: walk up to it and hold W, then W / S to climb, SPACE to jump off.
    /// The ladder on the ship's hull leads to the hatch: at the top, E opens it and you go aboard.
    /// </summary>
    public class Ladder : MonoBehaviour
    {
        public Vector3 bottom, top;          // local points on the ladder's centre line
        public Vector3 outward = Vector3.forward;   // local direction away from the hull (where you hang)
        public bool hatchAtTop = true;
        public float reach = 1.1f;

        public Vector3 Bottom => transform.TransformPoint(bottom);
        public Vector3 Top => transform.TransformPoint(top);
        public Vector3 Out => transform.TransformDirection(outward).normalized;

        /// <summary>Closest point on the ladder to p, and how far along it (0 bottom .. 1 top).</summary>
        public Vector3 Closest(Vector3 p, out float t)
        {
            Vector3 a = Bottom, b = Top, ab = b - a;
            t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return a + ab * t;
        }

        void Update()
        {
            var a = AstronautController.Current;
            if (a == null || !a.isActiveAndEnabled || InteriorController.Inside || GameMenu.Blocked) return;
            if (a.ClimbingOn == this)
            {
                Closest(a.transform.position + Vector3.up * 0.9f, out float t);
                if (hatchAtTop && t > 0.97f)
                {
                    var ship = GetComponentInParent<ShipController>();
                    bool wrecked = ship != null && ship.wrecked;
                    Hud.Prompt(wrecked ? "The hatch is jammed - repair the engines first" : "E   Open the hatch");
                    var kb = Keyboard.current;
                    if (!wrecked && kb != null && kb.eKey.wasPressedThisFrame && InteriorController.I != null)
                    {
                        a.StopClimbing(false);
                        InteriorController.I.EnterFromAirlock();
                    }
                }
                return;
            }
            if (a.ClimbingOn != null) return;
            Vector3 feet = a.transform.position;
            Vector3 c = Closest(feet + Vector3.up * 0.9f, out float tt);
            Vector3 d = c - (feet + Vector3.up * 0.9f); d.y = 0f;
            if (d.magnitude < reach && feet.y < Top.y - 0.5f)
            {
                Hud.Prompt("W   Climb the ladder");
                var kb = Keyboard.current;
                Vector3 f = a.transform.forward; f.y = 0f;
                if (kb != null && kb.wKey.isPressed && Vector3.Dot(f.normalized, -Out) > 0.3f) a.StartClimbing(this);
            }
        }
    }
}
