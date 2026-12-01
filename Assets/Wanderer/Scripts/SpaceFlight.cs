using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// Flying in space. W = thrust, Shift = boost, S = brake, mouse = steer, A/D = roll, scroll = camera distance.
    /// Planets pull gently. Diving into an atmosphere makes the ship burn up through it: plasma, shaking, roar,
    /// drag. Deep enough in, the surface takes over without a pause and you keep flying down to it.
    /// </summary>
    public class SpaceFlight : MonoBehaviour
    {
        public Camera cam;
        public Transform flame;
        public Light flameLight;
        public AudioSource engineAudio;

        public float thrust = 35f;
        public float boost = 650f;
        public float brake = 90f;
        public float maxSpeed = 7000f;
        public float turn = 0.09f;
        public float rollRate = 75f;
        public float assist = 0.8f;
        public Vector3 Velocity { get => vel; set => vel = value; }
        public void RefreshPlanets() { planets = FindObjectsByType<SpacePlanet>(); }
        public const float AbyssRadius = 132000f;      // main.py ABYSS_R (11000 x 12)          // how quickly the flight computer swings velocity onto the nose

        Vector3 vel;
        float camDist = 32f, thrust01, cooldown = 2.5f;
        Vector3 camOffset;
        SpacePlanet[] planets;
        bool transferring;

        void Start()
        {
            planets = FindObjectsByType<SpacePlanet>();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            var fx = EntryFX.I;    // make sure the overlay exists
            EntryFX.Haze = 0f;

            if (GameState.leaving)
            {
                GameState.leaving = false;
                foreach (var p in planets)
                {
                    if (p.sceneName != GameState.leavePlanet) continue;
                    Vector3 u = p.SurfaceDir(GameState.leaveMapPos);
                    Vector3 east, north; p.FrameAt(u, out east, out north);
                    transform.position = p.Centre + u * (p.radius + p.atmosphere * 0.72f);
                    Vector3 lv = GameState.leaveVelocity;
                    vel = east * lv.x + u * Mathf.Max(lv.y, 60f) + north * lv.z;
                    Vector3 nose = vel.sqrMagnitude > 1f ? vel.normalized : u;
                    transform.rotation = Quaternion.LookRotation(nose, Mathf.Abs(Vector3.Dot(nose, u)) > 0.95f ? north : u);
                    EntryFX.HazeColor = p.hazeColor;
                }
            }
            if (cam != null)
            {
                camOffset = -transform.forward * camDist + transform.up * 7f;
                cam.transform.position = transform.position + camOffset;
                cam.transform.rotation = Quaternion.LookRotation(transform.forward, transform.up);
            }
        }

        void Update()
        {
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb == null || transferring || GameMenu.Blocked) return;
            float dt = Time.deltaTime;
            cooldown -= dt;

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }

            // steering
            float roll = (kb.aKey.isPressed ? 1f : 0f) - (kb.dKey.isPressed ? 1f : 0f);
            if (mouse != null && locked)
            {
                Vector2 d = mouse.delta.ReadValue() * turn * Settings.Sens;
                transform.Rotate(-d.y, d.x, 0f, Space.Self);
                float sc = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(sc) > 0.01f) camDist = Mathf.Clamp(camDist * (sc > 0 ? 0.9f : 1.1f), 16f, 120f);
            }
            transform.Rotate(0f, 0f, roll * rollRate * dt, Space.Self);

            // thrust
            bool fuel = GameState.fuel > 0f;
            bool fwd = kb.wKey.isPressed && fuel, boosting = fwd && kb.leftShiftKey.isPressed, braking = kb.sKey.isPressed && fuel;
            float a = boosting ? boost : fwd ? thrust : 0f;
            vel += transform.forward * a * dt;
            if (braking) vel = Vector3.MoveTowards(vel, Vector3.zero, brake * dt);
            float speed = vel.magnitude;
            if (speed > 1f) vel = Vector3.RotateTowards(vel, transform.forward * speed, assist * (fwd ? 1f : 0.35f) * dt, 0f);
            if (speed > maxSpeed) vel = vel.normalized * maxSpeed;

            // the Abyss: past this distance from the sun the normal drive cannot push on without the Warp Coil
            float fromSun = transform.position.magnitude;
            if (fromSun > AbyssRadius && !GameState.coilInstalled && GameState.system == 0)
            {
                Vector3 outward = transform.position / fromSun;
                float vOut = Vector3.Dot(vel, outward);
                if (vOut > 0f) vel -= outward * vOut * Mathf.Min(1f, 1.5f * dt) + outward * 40f * dt;
            }
            GameState.fuel = Mathf.Max(0f, GameState.fuel - (boosting ? 0.6f : fwd || braking ? 0.18f : 0f) * (GameState.upgrades.Contains("tank") ? 0.65f : 1f) * dt);

            // planets: gravity, air and entry
            float plasma = 0f, haze = 0f;
            foreach (var p in planets)
            {
                Vector3 r = transform.position - p.Centre;
                float dist = r.magnitude, alt = dist - p.radius;
                Vector3 up = r / dist;
                vel -= up * p.gravity * (p.radius / dist) * (p.radius / dist) * dt;
                if (alt > p.atmosphere) continue;

                float depth = Mathf.Clamp01(1f - alt / p.atmosphere);
                vel -= vel * depth * 0.9f * dt;                                   // air drag
                float burn = Mathf.Clamp01((vel.magnitude - 120f) / 500f);
                plasma = Mathf.Max(plasma, Mathf.Clamp01(depth * 1.6f) * burn);
                haze = Mathf.Max(haze, Mathf.Pow(depth, 1.4f) * 0.9f);
                EntryFX.HazeColor = p.hazeColor;

                if (alt < 30f) { transform.position = p.Centre + up * (p.radius + 30f); vel -= up * Mathf.Min(0f, Vector3.Dot(vel, up)); }

                float radial = Vector3.Dot(vel, up);
                if (cooldown <= 0f && depth > 0.55f && radial < 0f) { Arrive(p, up); return; }
            }
            EntryFX.Plasma = plasma;
            EntryFX.Haze = haze;

            transform.position += vel * dt;

            thrust01 = boosting ? 1f : fwd ? 0.45f : braking ? 0.3f : 0f;
            Engine(thrust01);
        }

        void Arrive(SpacePlanet p, Vector3 u)
        {
            transferring = true;
            Vector3 east, north; p.FrameAt(u, out east, out north);
            GameState.arriving = true;
            GameState.arrivePlanet = p.sceneName;
            GameState.arriveMapPos = p.MapPosition(transform.position);
            Vector3 local = new Vector3(Vector3.Dot(vel, east), Vector3.Dot(vel, u), Vector3.Dot(vel, north));
            GameState.arriveVelocity = local;
            Vector3 nose = transform.forward;
            Vector3 flat = new Vector3(Vector3.Dot(nose, east), 0f, Vector3.Dot(nose, north));
            GameState.arriveHeading = flat.sqrMagnitude > 1e-4f ? Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg : 0f;
            GameState.arriveTilt = Vector3.Angle(nose, u);
            EntryFX.HazeColor = p.hazeColor;
            EntryFX.Haze = 1f;
            EntryFX.I.Transfer(p.sceneName);
        }

        void Engine(float k)
        {
            float flicker = 1f + 0.12f * Mathf.Sin(Time.time * 37f) + 0.08f * Mathf.Sin(Time.time * 61f);
            if (flame != null)
            {
                flame.gameObject.SetActive(k > 0.01f);
                flame.localScale = new Vector3(1f + 0.25f * k, Mathf.Lerp(1.5f, 9f, k) * flicker, 1f + 0.25f * k);
            }
            if (flameLight != null) { flameLight.enabled = k > 0.01f; flameLight.intensity = 40f * k * flicker; }
            if (engineAudio != null)
            {
                if (k > 0.01f && !engineAudio.isPlaying) engineAudio.Play();
                engineAudio.volume = Mathf.MoveTowards(engineAudio.volume, 0.7f * k, Time.deltaTime * 2f);
                engineAudio.pitch = 0.8f + 0.45f * k;
                if (k <= 0.01f && engineAudio.volume <= 0.01f) engineAudio.Stop();
            }
        }

        void LateUpdate()
        {
            if (cam == null) return;
            Vector3 wantOffset = -transform.forward * camDist + transform.up * (camDist * 0.22f);
            float k = 1f - Mathf.Exp(-Time.deltaTime * 6f);
            camOffset = Vector3.Lerp(camOffset, wantOffset, k);                 // smooth around the ship, never left behind
            cam.transform.position = transform.position + camOffset + EntryFX.ShakeOffset();
            var look = Quaternion.LookRotation(transform.position + transform.forward * 25f - cam.transform.position, transform.up);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, look, k * 1.5f);
        }
    }
}
