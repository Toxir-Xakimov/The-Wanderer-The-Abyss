using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// The rover (from the ship's garage). W/S drive and reverse, A/D steer, SHIFT boost, mouse looks around,
    /// V = driver-seat view, E = get out / back in. Drive it back to the ship and press E to park it in the garage.
    /// It follows the ground on its six wheels, stops at rocks, trees and deep water.
    /// </summary>
    public class RoverController : MonoBehaviour
    {
        public static bool PlayerNear;            // the astronaut is close enough to climb in (the ship's E yields to this)

        public AstronautController pilot;
        public ShipController ship;
        public Camera cam;
        public Transform[] wheels;
        public Transform body;                    // the part that pitches and rolls
        public AudioSource motor;
        public Light[] headlights;

        public float maxSpeed = 14f, boostSpeed = 22f, reverseSpeed = 5f, accel = 6f, steer = 55f;

        bool driving, driverView;
        float speed, heading, camYaw, camPitch = 14f, lookYaw, lookPitch;
        Vector3 smoothUp = Vector3.up;
        Terrain terrain;
        Collider[] own;

        void Awake()
        {
            terrain = Terrain.activeTerrain;
            own = GetComponentsInChildren<Collider>(true);
            if (cam) cam.gameObject.SetActive(false);
            gameObject.SetActive(false);          // starts parked in the garage
        }

        float Ground(Vector3 p) => terrain == null ? 0f : terrain.SampleHeight(p) + terrain.transform.position.y;

        bool Water(Vector3 p)
        {
            var w = WorldInfo.I;
            return w != null && w.HasSea && Ground(p) < w.seaLevel - 0.8f;
        }

        /// <summary>Drive out of the garage: the rover rolls down beside the ship and you are at the wheel.</summary>
        public void Deploy()
        {
            Vector3 s = ship.transform.position;
            Vector3 best = s + new Vector3(10f, 0f, 0f);
            for (int i = 0; i < 12; i++)                                   // find flat, dry ground around the ship
            {
                float a = i * 30f * Mathf.Deg2Rad;
                Vector3 p = s + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 10f;
                if (Water(p)) continue;
                float slope = Mathf.Abs(Ground(p + Vector3.right * 2f) - Ground(p - Vector3.right * 2f)) + Mathf.Abs(Ground(p + Vector3.forward * 2f) - Ground(p - Vector3.forward * 2f));
                if (slope < 1.6f) { best = p; break; }
            }
            best.y = Ground(best);
            transform.position = best;
            Vector3 away = best - s; away.y = 0f;
            heading = Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, heading, 0f);
            speed = 0f;
            gameObject.SetActive(true);
            Enter();
        }

        void Enter()
        {
            driving = true;
            pilot.gameObject.SetActive(false);
            camYaw = heading; camPitch = 14f; lookYaw = 0f; lookPitch = 0f;
            if (cam) cam.gameObject.SetActive(true);
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }

        void Exit()
        {
            driving = false;
            if (cam) cam.gameObject.SetActive(false);
            Vector3 side = transform.right * -2.6f;
            Vector3 p = transform.position + side;
            p.y = Ground(p) + 0.2f;
            var cc = pilot.GetComponent<CharacterController>();
            pilot.gameObject.SetActive(true);
            cc.enabled = false; pilot.transform.position = p; cc.enabled = true;
            pilot.Face(heading);
        }

        void Park()
        {
            driving = false;
            if (cam) cam.gameObject.SetActive(false);
            gameObject.SetActive(false);
            if (InteriorController.I != null) InteriorController.I.EnterGarage();
        }

        void Update()
        {
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb == null || GameMenu.Blocked) return;

            if (!driving)
            {
                PlayerNear = false;
                if (pilot == null || !pilot.isActiveAndEnabled || InteriorController.Inside) return;
                float d = Vector3.Distance(pilot.transform.position, transform.position);
                if (d < 4.2f)
                {
                    PlayerNear = true;
                    Hud.Prompt("E   Drive the rover");
                    if (kb.eKey.wasPressedThisFrame) Enter();
                }
                motorSound(0f);
                return;
            }
            PlayerNear = false;
            if (Hud.Fading) return;

            // getting out / parking
            float toShip = ship != null ? Vector3.Distance(new Vector3(transform.position.x, 0, transform.position.z), new Vector3(ship.transform.position.x, 0, ship.transform.position.z)) : 999f;
            bool canPark = toShip < 16f && Mathf.Abs(speed) < 3f && InteriorController.I != null;
            if (Mathf.Abs(speed) < 3f) Hud.Prompt(canPark ? "E   Park the rover in the garage" : "E   Get out");
            if (kb.eKey.wasPressedThisFrame && Mathf.Abs(speed) < 3f)
            {
                if (canPark) Park(); else Exit();
                return;
            }
            if (kb.vKey.wasPressedThisFrame) driverView = !driverView;

            float dt = Time.deltaTime;
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (mouse != null && locked)
            {
                Vector2 m = mouse.delta.ReadValue() * 0.12f * Settings.Sens;
                if (driverView) { lookYaw = Mathf.Clamp(lookYaw + m.x, -110f, 110f); lookPitch = Mathf.Clamp(lookPitch - m.y, -50f, 40f); }
                else { camYaw += m.x; camPitch = Mathf.Clamp(camPitch - m.y, -5f, 70f); }
            }

            // throttle and steering
            float throttle = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            float turn = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float top = kb.leftShiftKey.isPressed ? boostSpeed : maxSpeed;
            float target = throttle > 0 ? top * throttle : throttle < 0 ? -reverseSpeed : 0f;
            float rate = throttle == 0 ? 4f : Mathf.Sign(target - speed) != Mathf.Sign(speed) && Mathf.Abs(speed) > 0.5f ? 12f : accel;
            speed = Mathf.MoveTowards(speed, target, rate * dt);
            float grip = Mathf.Clamp01(Mathf.Abs(speed) / 3f);
            heading += turn * steer * dt * grip * Mathf.Sign(speed == 0 ? 1 : speed) * Mathf.Lerp(1f, 0.55f, Mathf.Abs(speed) / boostSpeed);

            // move, unless a rock, a tree, the ship or deep water is in the way
            Vector3 fwd = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            Vector3 step = fwd * speed * dt;
            Vector3 next = transform.position + step;
            if (Blocked(fwd * Mathf.Sign(speed), Mathf.Abs(speed) * dt + 0.4f) || Water(next + fwd * Mathf.Sign(speed) * 2.2f))
            {
                speed = -speed * 0.15f;                       // bump
                next = transform.position;
            }
            if (terrain != null)
            {
                float half = terrain.terrainData.size.x * 0.5f - 160f;
                next.x = Mathf.Clamp(next.x, -half, half);
                next.z = Mathf.Clamp(next.z, -half, half);
            }

            // sit on the ground: height from the wheels, tilt from the slope
            Quaternion yawQ = Quaternion.Euler(0f, heading, 0f);
            Vector3 r = yawQ * Vector3.right * 1.15f, f = yawQ * Vector3.forward * 1.6f;
            float hFL = Ground(next + f - r), hFR = Ground(next + f + r), hBL = Ground(next - f - r), hBR = Ground(next - f + r);
            next.y = Mathf.Lerp(transform.position.y, (hFL + hFR + hBL + hBR) * 0.25f, 1f - Mathf.Exp(-dt * 12f));
            Vector3 across = (r * 2f) + Vector3.up * ((hFR + hBR) - (hFL + hBL)) * 0.5f;
            Vector3 along = (f * 2f) + Vector3.up * ((hFL + hFR) - (hBL + hBR)) * 0.5f;
            Vector3 up = Vector3.Cross(along, across).normalized;
            if (up.y < 0f) up = -up;
            smoothUp = Vector3.Slerp(smoothUp, up, 1f - Mathf.Exp(-dt * 8f));
            transform.position = next;
            transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, smoothUp), smoothUp);

            if (wheels != null) foreach (var w in wheels) if (w) w.Rotate(speed * dt / 0.55f * Mathf.Rad2Deg, 0f, 0f, Space.Self);
            motorSound(Mathf.Abs(speed) / boostSpeed);
        }

        bool Blocked(Vector3 dir, float dist)
        {
            Vector3 o = transform.position + Vector3.up * 1.3f;
            foreach (var h in Physics.SphereCastAll(o, 1.05f, dir, dist + 1.6f, ~0, QueryTriggerInteraction.Ignore))
            {
                bool mine = false;
                foreach (var c in own) if (h.collider == c) { mine = true; break; }
                if (mine || h.normal.y > 0.62f) continue;                    // ground you can drive over
                if (h.collider is TerrainCollider && h.point.y < transform.position.y + 1f) continue;
                return true;
            }
            return false;
        }

        void motorSound(float k)
        {
            if (motor == null) return;
            if (!motor.isPlaying && driving) motor.Play();
            motor.volume = Mathf.MoveTowards(motor.volume, driving ? 0.12f + 0.3f * k : 0f, Time.deltaTime);
            motor.pitch = 0.45f + 0.5f * k;
            if (!driving && motor.volume <= 0.01f) motor.Stop();
        }

        void LateUpdate()
        {
            if (!driving || cam == null) return;
            var ct = cam.transform;
            if (driverView)
            {
                ct.position = transform.TransformPoint(new Vector3(-0.45f, 2.05f, 0.55f));
                ct.rotation = transform.rotation * Quaternion.Euler(lookPitch, lookYaw, 0f);
                cam.nearClipPlane = 0.05f;
            }
            else
            {
                camYaw = Mathf.LerpAngle(camYaw, heading, Mathf.Abs(speed) > 2f ? Time.deltaTime * 1.5f : 0f);
                Vector3 centre = transform.position + Vector3.up * 1.6f;
                Vector3 want = centre + Quaternion.Euler(camPitch, camYaw, 0f) * new Vector3(0f, 0f, -9.5f);
                float g = Ground(want) + 1.2f;
                if (want.y < g) want.y = g;
                ct.position = Vector3.Lerp(ct.position, want, 1f - Mathf.Exp(-Time.deltaTime * 10f));
                ct.rotation = Quaternion.LookRotation(centre - ct.position);
                cam.nearClipPlane = 0.2f;
            }
        }
    }
}
