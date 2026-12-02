using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// The Vanguard, Explorer-01's little shuttle (launched from the hangar). It flies anywhere over the planet but
    /// can't leave it. Hold W to fly where the camera looks (the mouse steers, no A / S / D), SHIFT boost,
    /// SPACE climbs, CTRL / C sinks, V = cockpit view. Land and press E to climb out, or fly back to Explorer-01 and press E
    /// to dock it in the hangar.
    /// </summary>
    public class RoverController : MonoBehaviour
    {
        public static bool PlayerNear;            // the astronaut is close enough to climb in (the ship's E yields to this)

        public AstronautController pilot;
        public ShipController ship;
        public Camera cam;
        public AudioSource motor;
        public Light[] headlights;
        public Transform exhaust;                 // scaled with thrust (ThrusterFX reads it)
        public Light exhaustLight;

        public float cruise = 42f, boost = 80f, reverse = 8f, climb = 14f, sink = 12f, turnRate = 70f, maxAgl = 900f;

        bool driving, cockpitView, landed = true;
        float speed, vy, heading, pitchVis, bankVis, camYaw, camPitch = 12f, camDist = 14f, lookYaw, lookPitch, thrust;
        Terrain terrain;
        Collider[] own;

        void Awake()
        {
            terrain = Terrain.activeTerrain;
            own = GetComponentsInChildren<Collider>(true);
            if (cam) cam.gameObject.SetActive(false);
            gameObject.SetActive(false);          // starts docked in the hangar
        }

        float Ground(Vector3 p) => terrain == null ? 0f : terrain.SampleHeight(p) + terrain.transform.position.y;

        float Floor(Vector3 p)
        {
            float g = Ground(p);
            var w = WorldInfo.I;
            return w != null && w.HasSea ? Mathf.Max(g, w.seaLevel + 0.4f) : g;
        }

        bool Water(Vector3 p)
        {
            var w = WorldInfo.I;
            return w != null && w.HasSea && Ground(p) < w.seaLevel - 0.3f;
        }

        /// <summary>Out of the hangar: the Vanguard is set down beside Explorer-01 and you are at the controls.</summary>
        public void Deploy()
        {
            Vector3 s = ship.transform.position;
            Vector3 best = s + new Vector3(20f, 0f, 0f);
            for (int i = 0; i < 16; i++)                                   // flat, dry ground clear of the landing legs
            {
                float a = (i * 22.5f + 20f) * Mathf.Deg2Rad;
                Vector3 p = s + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 20f;
                if (Water(p)) continue;
                float slope = Mathf.Abs(Ground(p + Vector3.right * 3f) - Ground(p - Vector3.right * 3f)) + Mathf.Abs(Ground(p + Vector3.forward * 3f) - Ground(p - Vector3.forward * 3f));
                if (slope < 2f) { best = p; break; }
            }
            best.y = Ground(best);
            transform.position = best;
            Vector3 away = best - s; away.y = 0f;
            heading = Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, heading, 0f);
            speed = 0f; vy = 0f; landed = true;
            gameObject.SetActive(true);
            Enter();
        }

        void Enter()
        {
            driving = true;
            pilot.gameObject.SetActive(false);
            camYaw = heading; camPitch = 12f; lookYaw = 0f; lookPitch = 0f;
            if (cam) cam.gameObject.SetActive(true);
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }

        void Exit()
        {
            driving = false;
            SetThrust(0f, true);
            if (cam) cam.gameObject.SetActive(false);
            Vector3 p = transform.position - transform.right * 2.4f + transform.forward * 0.5f;
            p.y = Ground(p) + 0.2f;
            var cc = pilot.GetComponent<CharacterController>();
            pilot.gameObject.SetActive(true);
            cc.enabled = false; pilot.transform.position = p; cc.enabled = true;
            pilot.Face(heading);
        }

        void Park()
        {
            driving = false;
            SetThrust(0f, true);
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
                SetThrust(0f);
                if (pilot == null || !pilot.isActiveAndEnabled || InteriorController.Inside) return;
                if (Vector3.Distance(pilot.transform.position, transform.position) < 5f)
                {
                    PlayerNear = true;
                    Hud.Prompt("E   Fly the sub ship");
                    if (kb.eKey.wasPressedThisFrame) Enter();
                }
                return;
            }
            PlayerNear = false;
            if (Hud.Fading) return;

            float dt = Time.deltaTime;
            Vector3 pos = transform.position;
            float floor = Floor(pos), alt = pos.y - floor;

            // docking at Explorer-01, or climbing out
            Vector3 toShip = ship != null ? ship.transform.position - pos : Vector3.one * 999f; toShip.y = 0f;
            bool canDock = ship != null && toShip.magnitude < 45f && Mathf.Abs(speed) < 8f && InteriorController.I != null && !ship.Flying;
            bool canExit = landed && Mathf.Abs(speed) < 3f && !Water(pos);
            if (canDock) Hud.Prompt("E   Dock the sub ship in the ship");
            else if (canExit) Hud.Prompt("E   Climb out");
            if (kb.eKey.wasPressedThisFrame && (canDock || canExit))
            {
                if (canDock) Park(); else Exit();
                return;
            }
            if (kb.vKey.wasPressedThisFrame) cockpitView = !cockpitView;

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (mouse != null && locked)
            {
                Vector2 m = mouse.delta.ReadValue() * 0.12f * Settings.Sens;
                if (cockpitView) { lookYaw = Mathf.Clamp(lookYaw + m.x, -120f, 120f); lookPitch = Mathf.Clamp(lookPitch - m.y, -60f, 50f); }
                else { camYaw += m.x; camPitch = Mathf.Clamp(camPitch - m.y, -55f, 75f); }
                float sc = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(sc) > 0.01f) camDist = Mathf.Clamp(camDist * (sc > 0 ? 0.9f : 1.1f), 8f, 40f);
            }

            float up = kb.spaceKey.isPressed ? 1f : 0f;
            float down = (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) ? 1f : 0f;
            float throttle = kb.wKey.isPressed ? 1f : 0f;
            bool boosting = kb.leftShiftKey.isPressed && throttle > 0f;
            float aimYaw = cockpitView ? heading + lookYaw : camYaw;
            float aimPitch = cockpitView ? lookPitch : camPitch - 12f;
            Vector3 aim = Quaternion.Euler(Mathf.Clamp(aimPitch, -70f, 70f), aimYaw, 0f) * Vector3.forward;
            float turn = throttle > 0f ? Mathf.Clamp(Mathf.DeltaAngle(heading, aimYaw) / 25f, -1f, 1f) : 0f;   // for the bank

            // on the ground it only wakes up to climb (it can still turn on the spot)
            if (landed)
            {
                speed = 0f;
                if (up > 0f || throttle > 0f && aim.y > 0.05f) { landed = false; vy = 3f; }
                else
                {
                    transform.SetPositionAndRotation(new Vector3(pos.x, floor, pos.z), Quaternion.Euler(0f, heading, 0f));
                    SetThrust(0f);
                    return;
                }
            }

            // speed, turning, climbing
            float target = throttle > 0f ? (boosting ? boost : cruise) : 0f;
            float rate = throttle == 0f ? 10f : boosting ? 22f : 14f;
            speed = Mathf.MoveTowards(speed, target, rate * dt);
            if (throttle > 0f)
            {
                float before = heading;
                heading = Mathf.MoveTowardsAngle(heading, aimYaw, turnRate * dt);          // the nose follows the camera
                if (cockpitView) lookYaw -= Mathf.DeltaAngle(before, heading);              // the view stays put while the nose swings
            }
            float flat = new Vector2(aim.x, aim.z).magnitude;
            float vyWant = up * climb - down * sink + (throttle > 0f ? speed * aim.y / Mathf.Max(0.3f, flat) * 0.8f : 0f);
            vyWant = Mathf.Clamp(vyWant, -40f, 40f);
            if (alt > maxAgl && vyWant > 0f) vyWant = 0f;
            vy = Mathf.MoveTowards(vy, vyWant, 22f * dt);

            Vector3 fwd = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            if (Mathf.Abs(speed) > 0.5f && Blocked(fwd * Mathf.Sign(speed), Mathf.Abs(speed) * dt + 0.5f))
            {
                if (Mathf.Abs(speed) > 12f) Crash(Mathf.Abs(speed));
                speed = -speed * 0.2f;
            }
            Vector3 next = pos + fwd * speed * dt + Vector3.up * vy * dt;
            if (terrain != null)
            {
                float half = terrain.terrainData.size.x * 0.5f - 160f;
                next.x = Mathf.Clamp(next.x, -half, half);
                next.z = Mathf.Clamp(next.z, -half, half);
            }
            if (ship != null) next.y = Mathf.Min(next.y, ship.spaceAltitude - 300f);   // the Vanguard can't leave the planet
            float g = Floor(next);
            if (next.y <= g)
            {
                next.y = g;
                if (vy < -10f || Mathf.Abs(speed) > 45f && vy < -3f) Crash(Mathf.Max(-vy, Mathf.Abs(speed) * 0.4f));   // slammed into the ground
                if (vy < 0f) vy = 0f;
                if (Mathf.Abs(speed) < 6f && up <= 0f && !Water(next)) { landed = true; speed = 0f; }
                else speed *= 1f - 2.5f * dt;                     // skimming the ground
            }
            transform.position = next;

            // attitude: nose up when climbing, bank into turns
            pitchVis = Mathf.Lerp(pitchVis, Mathf.Clamp(-vy * 1.4f, -18f, 18f), 1f - Mathf.Exp(-dt * 4f));
            bankVis = Mathf.Lerp(bankVis, -turn * Mathf.Lerp(8f, 35f, Mathf.Abs(speed) / boost), 1f - Mathf.Exp(-dt * 3f));
            transform.rotation = Quaternion.Euler(0f, heading, 0f) * Quaternion.Euler(pitchVis, 0f, bankVis);

            SetThrust(Mathf.Clamp01(0.3f + Mathf.Abs(speed) / boost * 0.7f + up * 0.25f));
        }

        float crashT;

        /// <summary>Hitting something hard hurts: about 12 m/s is a bump, 50 m/s and you're done.</summary>
        void Crash(float impact)
        {
            if (Time.time < crashT) return;
            crashT = Time.time + 0.6f;
            if (impact <= 10f) return;
            Survival.Damage((impact - 10f) * 2.5f, "The sub ship crashed.");
            EntryFX.ExtraShake = Mathf.Min(1.5f, 0.4f + impact * 0.02f);
            Hud.Flash("IMPACT", 1f);
        }

        bool Blocked(Vector3 dir, float dist)
        {
            Vector3 o = transform.position + Vector3.up * 1.1f;
            foreach (var h in Physics.SphereCastAll(o, 1.1f, dir, dist + 3.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                bool mine = false;
                foreach (var c in own) if (h.collider == c) { mine = true; break; }
                if (mine || h.collider is TerrainCollider) continue;
                return true;
            }
            return false;
        }

        void SetThrust(float k, bool now = false)
        {
            thrust = now ? k : Mathf.MoveTowards(thrust, k, Time.deltaTime * 2.5f);
            if (exhaust != null)
            {
                exhaust.gameObject.SetActive(thrust > 0.02f);
                exhaust.localScale = new Vector3(1f, Mathf.Lerp(1.5f, 7f, thrust), 1f);
            }
            if (exhaustLight != null) exhaustLight.intensity = 3f * thrust;
            if (motor == null) return;
            if (!motor.isPlaying && driving) motor.Play();
            motor.volume = Mathf.MoveTowards(motor.volume, driving ? 0.12f + 0.3f * thrust : 0f, Time.deltaTime);
            motor.pitch = 0.7f + 0.6f * thrust;
            if (!driving && motor.volume <= 0.01f) motor.Stop();
        }

        void LateUpdate()
        {
            if (!driving || cam == null) return;
            var ct = cam.transform;
            if (cockpitView)
            {
                ct.position = transform.TransformPoint(new Vector3(0f, 1.82f, 1.25f));
                ct.rotation = transform.rotation * Quaternion.Euler(lookPitch, lookYaw, 0f);
                cam.nearClipPlane = 0.05f;
            }
            else
            {
                Vector3 centre = transform.position + Vector3.up * 1.4f;
                Vector3 want = centre + Quaternion.Euler(camPitch, camYaw, 0f) * new Vector3(0f, 0f, -camDist);
                float g = Ground(want) + 1.2f;
                if (want.y < g) want.y = g;
                ct.position = Vector3.Lerp(ct.position, want, 1f - Mathf.Exp(-Time.deltaTime * 10f));
                ct.rotation = Quaternion.LookRotation(centre - ct.position);
                cam.nearClipPlane = 0.2f;
            }
        }
    }
}
