using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// The lander. Walk up to it and press E to climb in.
    /// Hold W to fly where the camera looks (mouse steers), Space = straight up, Ctrl = descend, Shift = boost,
    /// scroll = camera distance. It takes off standing on its tail and tips over into nose-first flight as it
    /// picks up speed; near the ground at low speed it stands back up and settles softly on its legs.
    /// Press E again once it has landed to climb out.
    /// </summary>
    public class ShipController : MonoBehaviour
    {
        [Header("Links")]
        public AstronautController pilot;
        public Camera shipCamera;
        public Transform flame;            // engine flame mesh (scaled by thrust)
        public Light flameLight;
        public ParticleSystem groundDust;
        public AudioSource engineAudio;

        [Header("Planet")]
        public string planetId;            // this scene's name, used when flying off to space
        public float spaceAltitude = 1760f;
        public Color hazeColor = new Color(0.85f, 0.72f, 0.58f);

        [Header("Flight")]
        public float boardDistance = 12.5f;
        public bool mainThrusters = true;     // engine-room switch: off = cannot lift off or thrust
        public bool powerThrusters;           // engine-room switch: faster lift-off, +45% speed
        public bool wrecked;                  // Kepler-Ash at the start: crashed, needs 8 scrap
        public ParticleSystem smoke;
        float repairT = -1f;
        Quaternion wreckRot, uprightRot;
        Vector3 wreckPos, uprightPos;
        public float gravity = 6f;
        public float liftAccel = 15f;
        public float moveAccel = 14f;
        public float boostAccel = 30f;
        public float maxTilt = 82f;        // degrees from upright at full speed
        public float fullTiltSpeed = 90f;
        public float centreHeight = 8f;    // where the camera looks (above the ship's base)
        public float ceiling = 1900f;

        bool flying;
        public bool Flying => flying;
        public float hullHeight = 25.6f;          // feet to nose: the whole hull can hit things, not only the feet
        float impactT;
        LegRig rig;
        Collider[] ownCols;
        bool cockpitView;                    // V: cockpit or chase camera
        float spool;                         // holding SPACE on the pad: the engines spool up before lift-off
        bool landed = true;
        Vector3 vel;
        float heading, tilt, thrust01;
        float camYaw, camPitch = 14f, camDist = 30f;
        Terrain terrain;

        bool leaving;
        /// <summary>Where the ship stands (its upright spot even while it lies wrecked).</summary>
        public Vector3 RestPosition => wrecked || repairT >= 0f ? uprightPos : transform.position;
        bool entryGlide;     // just arrived from space: falling freely, the computer will make the landing burn
        public float landingZone = 850f;   // automatic landings come down inside this square

        void Start()
        {
            terrain = Terrain.activeTerrain;
            heading = transform.eulerAngles.y;
            if (shipCamera != null) shipCamera.gameObject.SetActive(false);
            SetEngine(0f);
            EntryFX.HazeColor = hazeColor;
            uprightRot = transform.rotation; uprightPos = transform.position;
            wrecked = planetId == "KeplerAsh" && !GameState.repaired && !GameState.arriving;
            if (wrecked)
            {
                wreckRot = uprightRot * Quaternion.Euler(9f, 0f, 21f);            // nose dug into the sand, rolled onto one wing
                wreckPos = uprightPos + Vector3.down * 0.9f;
                transform.SetPositionAndRotation(wreckPos, wreckRot);
                if (smoke != null) smoke.Play();
            }
            else if (smoke != null) smoke.Stop();

            if (GameState.arriving && GameState.arrivePlanet == planetId)
            {
                // coming down from space: carry on exactly as we were moving when the air took over
                GameState.arriving = false;
                Vector2 m = GameState.arriveMapPos;
                Vector3 p = new Vector3(m.x, 1640f, m.y);
                p.y = Mathf.Max(p.y, Ground(p) + 300f);
                transform.position = p;
                Vector3 v = GameState.arriveVelocity;
                if (v.magnitude > 450f) v = v.normalized * 450f;
                vel = v;
                heading = GameState.arriveHeading;
                tilt = Mathf.Min(GameState.arriveTilt, maxTilt);
                transform.rotation = Quaternion.Euler(0f, heading, 0f) * Quaternion.Euler(tilt, 0f, 0f);
                flying = true;
                landed = false;
                entryGlide = true;
                camYaw = heading;
                camPitch = 12f;
                if (pilot != null) pilot.gameObject.SetActive(false);
                if (shipCamera != null)
                {
                    shipCamera.gameObject.SetActive(true);
                    shipCamera.transform.position = transform.position + transform.up * centreHeight - Quaternion.Euler(camPitch, camYaw, 0f) * Vector3.forward * camDist;
                }
                Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
                EntryFX.Haze = 0f;          // the haze that hid the switch now clears as we fall out of it
            }
            else
            {
                EntryFX.Plasma = 0f;
                EntryFX.Haze = 0f;
            }
        }

        float Ground(Vector3 p)
        {
            float g = terrain == null ? 0f : terrain.SampleHeight(p) + terrain.transform.position.y;
            var w = WorldInfo.I;
            return w != null && w.HasSea ? Mathf.Max(g, w.seaLevel) : g;     // the ship floats on water
        }

        /// <summary>Boarding: fuel crystals go into the tanks, a Warp Coil in the cargo gets installed.</summary>
        public static void LoadCargo()
        {
            while (GameState.fuelCrystals > 0 && GameState.fuel <= 75f) { GameState.fuel += 25f; GameState.fuelCrystals--; }
            if (GameState.coil && !GameState.coilInstalled) GameState.coilInstalled = true;
        }

        void Update()
        {
            if (repairT >= 0f)                                    // the ship rights itself
            {
                repairT += Time.deltaTime / 1.6f;
                float k = Mathf.SmoothStep(0f, 1f, repairT);
                transform.SetPositionAndRotation(Vector3.Lerp(wreckPos, uprightPos, k), Quaternion.Slerp(wreckRot, uprightRot, k));
                if (repairT >= 1f) { repairT = -1f; wrecked = false; if (smoke != null) smoke.Stop(); }
            }
            // landing legs stow once it's high enough and come down for landing; the thruster bays open in flight
            if (rig == null) rig = GetComponentInChildren<LegRig>();
            if (rig != null)
            {
                bool air = flying && !landed;
                float alt = transform.position.y - Ground(transform.position);
                float fold = !air ? 0f : alt > 55f ? 1f : alt < 40f ? 0f : (rig.fold > 0.5f ? 1f : 0f);
                rig.Want(fold, air ? 1f : 0f);
            }
            var kb = Keyboard.current;
            if (kb == null || leaving || GameMenu.Blocked) return;

            if (!flying)
            {
                EntryFX.Plasma = 0f;
                if (pilot != null && pilot.isActiveAndEnabled && !InteriorController.Inside && !RoverController.PlayerNear && !Hud.Fading && pilot.ClimbingOn == null &&
                    Vector3.Distance(Flat(pilot.transform.position), Flat(transform.position)) < boardDistance)
                {
                    if (repairT >= 0f) return;
                    if (wrecked)
                    {
                        bool can = GameState.scrap >= GameState.ScrapNeeded;
                        Hud.Prompt(can ? "E   Repair the engines (8 scrap)" : "The engines are wrecked - scrap " + GameState.scrap + " / " + GameState.ScrapNeeded);
                        if (can && kb.eKey.wasPressedThisFrame) { GameState.scrap -= GameState.ScrapNeeded; GameState.repaired = true; GameState.fuel = Mathf.Max(GameState.fuel, 20f); repairT = 0f; }
                        return;
                    }
                    Hud.Prompt("E   Go aboard");
                    if (kb.eKey.wasPressedThisFrame)
                    {
                        if (InteriorController.I != null) InteriorController.I.EnterFromAirlock();
                        else { LoadCargo(); TakeControls(); }
                    }
                }
                return;
            }

            if (landed && !Hud.Fading)
            {
                Hud.Prompt(InteriorController.I != null ? "E   Leave the controls" : "E   Climb out");
                if (kb.eKey.wasPressedThisFrame)
                {
                    if (InteriorController.I != null) { LeaveSeat(); InteriorController.I.EnterAtSeat(); }
                    else Disembark();
                    return;
                }
            }
            Fly(kb, Mouse.current);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>Sit down at the controls (from the cockpit seat).</summary>
        public void TakeControls()
        {
            flying = true;
            landed = true;
            vel = Vector3.zero;
            camYaw = pilot.transform.eulerAngles.y;
            pilot.gameObject.SetActive(false);
            if (shipCamera != null) shipCamera.gameObject.SetActive(true);
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }

        void LeaveSeat()
        {
            flying = false;
            SetEngine(0f);
            if (shipCamera != null) shipCamera.gameObject.SetActive(false);
        }

        /// <summary>Out through the airlock: the astronaut steps onto the ground beside the ship.</summary>
        public void PlacePilotOutside()
        {
            flying = false;
            Vector3 side = Quaternion.Euler(0f, camYaw - 90f, 0f) * Vector3.forward;
            Vector3 p = transform.position + side * 11.5f;
            p.y = Ground(p) + 0.2f;
            var cc = pilot.GetComponent<CharacterController>();
            pilot.gameObject.SetActive(true);
            cc.enabled = false; pilot.transform.position = p; cc.enabled = true;
            if (shipCamera != null) shipCamera.gameObject.SetActive(false);
            pilot.Face(Mathf.Atan2(side.x, side.z) * Mathf.Rad2Deg);
        }

        void Disembark()
        {
            flying = false;
            SetEngine(0f);
            Vector3 side = Quaternion.Euler(0f, camYaw, 0f) * Vector3.right;
            Vector3 p = transform.position + side * 11.5f;
            p.y = Ground(p) + 0.2f;
            pilot.transform.position = p;
            if (shipCamera != null) shipCamera.gameObject.SetActive(false);
            pilot.gameObject.SetActive(true);
            Vector3 toShip = transform.position - p;
            pilot.Face(Mathf.Atan2(toShip.x, toShip.z) * Mathf.Rad2Deg);
        }

        void Fly(Keyboard kb, Mouse mouse)
        {
            float dt = Time.deltaTime;
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }

            // camera orbit
            if (mouse != null && locked)
            {
                Vector2 d = mouse.delta.ReadValue() * 0.12f * Settings.Sens;
                camYaw += d.x;
                camPitch = Mathf.Clamp(camPitch - d.y, -50f, 80f);
                float sc = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(sc) > 0.01f) camDist = Mathf.Clamp(camDist * (sc > 0 ? 0.9f : 1.1f), 14f, 90f);
            }

            // engine-room switches from the pilot seat, and the camera
            if (kb.tKey.wasPressedThisFrame) { mainThrusters = !mainThrusters; Hud.Flash(mainThrusters ? "MAIN THRUSTERS ON" : "MAIN THRUSTERS OFF"); }
            if (kb.bKey.wasPressedThisFrame) { powerThrusters = !powerThrusters; Hud.Flash(powerThrusters ? "POWER THRUSTERS ON" : "POWER THRUSTERS OFF"); }
            if (kb.vKey.wasPressedThisFrame) cockpitView = !cockpitView;

            bool engines = mainThrusters && GameState.fuel > 0f;
            float up = kb.spaceKey.isPressed && engines ? 1f : 0f;
            float down = (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) ? 1f : 0f;
            // hold W to fly where the camera looks (the mouse steers); no A / S / D
            float w = kb.wKey.isPressed && engines ? 1f : 0f;
            Vector3 aim = Quaternion.Euler(Mathf.Clamp(camPitch - 14f, -70f, 70f), camYaw, 0f) * Vector3.forward;
            Vector2 move = new Vector2(0f, w);
            bool boost = kb.leftShiftKey.isPressed && w > 0f;
            float pw = powerThrusters ? 1.45f : 1f;

            float ground = Mathf.Max(Ground(transform.position), Ground(transform.position + transform.up * 14f));
            float alt = transform.position.y - ground;

            // still sitting on the pad: only lift-off wakes it up
            if (landed)
            {
                if (up <= 0f && !(w > 0f && aim.y > 0.1f)) { spool = 0f; SetEngine(0f); return; }   // Space, or W with the camera aimed up
                spool += dt;
                float k = Mathf.Clamp01(spool / 1.1f);
                SetEngine(0.25f + 0.75f * k);
                EntryFX.ExtraShake = 0.15f + 0.35f * k;
                if (groundDust != null) { var em0 = groundDust.emission; em0.rateOverTime = 140f * k; }
                if (spool < 1.1f) return;
                spool = 0f;
                landed = false;
            }

            bool anyInput = up > 0f || down > 0f || move.sqrMagnitude > 0.01f;
            if (entryGlide && anyInput) entryGlide = false;            // the pilot takes over
            if (entryGlide) { Glide(dt, alt); return; }

            // vertical: thrust against gravity, otherwise hold altitude
            float ay;
            if (up > 0f) ay = liftAccel * (powerThrusters ? 1.35f : 1f) - gravity;
            else if (down > 0f) ay = -gravity * 1.2f;
            else if (!engines) ay = -gravity;                         // engines off or no fuel: it falls
            else if (w > 0f) ay = aim.y * (boost ? boostAccel : moveAccel) * (powerThrusters ? 1.45f : 1f) - vel.y * 0.25f;   // climbs or dives with the camera
            else ay = -vel.y * 2.2f;                                  // hover

            // horizontal: along where the camera looks
            Vector3 wish = new Vector3(aim.x, 0f, aim.z) * w;
            float accel = (boost ? boostAccel : moveAccel) * pw;
            Vector3 hv = new Vector3(vel.x, 0f, vel.z);
            hv += wish * accel * dt;
            hv -= hv * (boost ? 0.25f : 0.55f) * dt;                  // thin-air drag
            if (move.sqrMagnitude < 0.01f) hv -= hv * 0.8f * dt;      // air brakes when no input

            // soft landing assist: close to the ground and slow, it slows its descent and stands up
            bool settling = alt < 14f && hv.magnitude < 10f && up <= 0f;
            if (settling)
            {
                float settle = (-Mathf.Lerp(1.5f, 6f, alt / 14f) - vel.y) * 3f;
                ay = down > 0f ? Mathf.Max(ay, settle) : settle;            // eases down and touches softly
            }

            vel = new Vector3(hv.x, vel.y + ay * dt, hv.z);

            // still carrying speed from space: thick air bleeds it off, and the ship burns while it does
            float spd = vel.magnitude;
            if (spd > 110f) vel -= vel * Mathf.Min(0.9f, 0.7f * (spd - 110f) / spd) * dt;
            EntryFX.Plasma = Mathf.Clamp01((spd - 110f) / 260f);
            // high up the air thins into a bright haze layer; above it is space
            float high = Mathf.Clamp01((transform.position.y - (spaceAltitude - 280f)) / 280f);
            EntryFX.Haze = high * high * 0.95f;
            EntryFX.HazeColor = hazeColor;
            if (transform.position.y >= spaceAltitude && vel.y > 0f && !string.IsNullOrEmpty(planetId)) { LeaveForSpace(); return; }

            Vector3 pos = transform.position + vel * dt;

            // keep inside the world and above the ground
            float half = terrain != null ? terrain.terrainData.size.x * 0.5f - 60f : 1400f;
            pos.x = Mathf.Clamp(pos.x, -half, half);
            pos.z = Mathf.Clamp(pos.z, -half, half);
            pos.y = Mathf.Min(pos.y, ceiling);
            float g = Ground(pos);
            if (pos.y <= g)
            {
                pos.y = g;
                // hard landings hurt: sink rate over 9 or ground speed over 20
                float sink = -vel.y, glide = hv.magnitude;
                if (sink > 9f || glide > 20f)
                {
                    Survival.Damage(Mathf.Max(0f, sink - 9f) * 3.5f + Mathf.Max(0f, glide - 20f) * 1.2f, "The ship crashed.");
                    EntryFX.ExtraShake = 1.2f;
                }
                if (vel.y < 0f) vel.y = 0f;
                if (hv.magnitude < 6f && tilt < 15f) { landed = true; vel = Vector3.zero; GameMenu.Autosave(); }
                else vel = new Vector3(vel.x * 0.5f, 0f, vel.z * 0.5f);   // scraping the ground
            }
            // the rest of the hull: the nose and middle can hit hills, rocks and landmarks too
            impactT -= dt;
            if (impactT <= 0f)
            {
                if (ownCols == null) ownCols = GetComponentsInChildren<Collider>(true);
                float dig = 0f;
                for (int i = 1; i <= 4; i++)
                {
                    Vector3 q = pos + transform.up * (hullHeight * i / 4f);
                    float gq = Ground(q);
                    if (q.y < gq + 1f) dig = Mathf.Max(dig, gq + 1f - q.y);
                }
                Vector3 hitN = Vector3.up;
                bool hitThing = false;
                float spdNow = vel.magnitude;
                if (spdNow > 3f)
                    foreach (var h in Physics.SphereCastAll(transform.position + transform.up * (hullHeight * 0.45f), 3.2f, vel / spdNow, spdNow * dt + 1.5f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        bool mine = h.collider is TerrainCollider;
                        foreach (var c in ownCols) if (h.collider == c) { mine = true; break; }
                        if (mine || h.collider.GetComponentInParent<Creature>() != null) continue;
                        hitThing = true; hitN = h.normal; break;
                    }
                if (dig > 0f || hitThing)
                {
                    float into = hitThing ? Mathf.Max(0f, -Vector3.Dot(vel, hitN)) : spdNow;
                    if (into > 12f)
                    {
                        Survival.Damage((into - 12f) * 2.4f, "The ship crashed.");
                        EntryFX.ExtraShake = Mathf.Min(1.6f, 0.4f + into * 0.02f);
                        Hud.Flash("HULL IMPACT", 1.2f);
                    }
                    vel = hitThing ? Vector3.Reflect(vel, hitN) * 0.25f : new Vector3(vel.x * 0.3f, Mathf.Max(vel.y, 2f), vel.z * 0.3f);
                    pos += Vector3.up * dig;
                    impactT = 0.6f;
                }
            }
            transform.position = pos;

            // attitude: point along the direction of travel, tip forward with speed
            float speed = new Vector3(vel.x, 0f, vel.z).magnitude;
            if (speed > 2f) heading = Mathf.LerpAngle(heading, Mathf.Atan2(vel.x, vel.z) * Mathf.Rad2Deg, dt * 2f);
            float lowLimit = Mathf.Lerp(18f, maxTilt, Mathf.Clamp01((alt - 12f) / 40f));
            float targetTilt = Mathf.Min(maxTilt * Mathf.Clamp01(speed / fullTiltSpeed), lowLimit);
            if (settling || landed) targetTilt = 0f;
            tilt = Mathf.Lerp(tilt, targetTilt, dt * 1.6f);
            transform.rotation = Quaternion.Euler(0f, heading, 0f) * Quaternion.Euler(tilt, 0f, 0f);

            thrust01 = landed ? 0f : Mathf.Clamp01(0.35f + up * 0.65f + (boost && move.sqrMagnitude > 0.01f ? 0.6f : move.magnitude * 0.25f));
            if (!landed) GameState.fuel = Mathf.Max(0f, GameState.fuel - 0.6f * 0.45f * thrust01 * (powerThrusters ? 1.3f : 1f) * (GameState.upgrades.Contains("tank") ? 0.65f : 1f) * dt);
            SetEngine(thrust01);

            if (groundDust != null)
            {
                var em = groundDust.emission;
                em.rateOverTime = alt < 25f && !landed ? Mathf.Lerp(120f, 0f, alt / 25f) * thrust01 : 0f;
                Vector3 gp = transform.position; gp.y = Ground(gp) + 0.3f;
                groundDust.transform.position = gp;
            }
        }

        /// <summary>
        /// Arriving from space with nobody touching the controls: the ship falls through the air carrying its speed,
        /// burning as it goes; low down it swings upright and fires a landing burn, then settles on its legs.
        /// </summary>
        bool OverWater(Vector3 p)
        {
            var world = WorldInfo.I;
            return world != null && world.HasSea && terrain != null &&
                   terrain.SampleHeight(p) + terrain.transform.position.y < world.seaLevel + 2f;
        }

        void Glide(float dt, float alt)
        {
            float spd = vel.magnitude;
            float burnAlt = 700f;
            bool burning = alt < burnAlt;
            Vector3 here = transform.position;
            bool water = OverWater(here);

            // air drag, stronger the faster we go
            float k = 0.12f + 0.55f * Mathf.Clamp01((spd - 100f) / 400f);
            vel -= vel * k * dt;
            float ay = -gravity;
            if (burning)
            {
                float target = Mathf.Lerp(3f, 45f, Mathf.Clamp01(alt / burnAlt));    // slower and slower towards the ground
                if (water && alt < 160f) target = (alt - 120f) * 0.5f;              // over the sea: hold a hover until we reach land
                ay = Mathf.Clamp((-target - vel.y) * 1.6f, -gravity, 40f);
            }

            // the flight computer flies to open ground: inside the map, away from the edge, never into the sea
            Vector3 h = new Vector3(vel.x, 0f, vel.z);
            Vector3 site = new Vector3(Mathf.Clamp(here.x, -landingZone, landingZone), 0f, Mathf.Clamp(here.z, -landingZone, landingZone));
            Vector3 toSite = new Vector3(site.x - here.x, 0f, site.z - here.z);
            if (water) toSite = new Vector3(-here.x, 0f, -here.z).normalized * 600f;    // the map centre is always land
            if (burning || water)
            {
                if (toSite.sqrMagnitude > 1f)
                {
                    Vector3 want = Vector3.ClampMagnitude(toSite * 0.12f, water ? 70f : 45f);
                    h = Vector3.MoveTowards(h, want, (water ? 22f : 10f) * dt);
                }
                else h *= Mathf.Exp(-0.7f * dt * Mathf.Lerp(1f, 3f, 1f - alt / burnAlt));   // the burn kills sideways speed
            }
            vel = new Vector3(h.x, vel.y, h.z);
            vel.y += ay * dt;
            Vector3 pos = transform.position + vel * dt;

            float half = terrain != null ? terrain.terrainData.size.x * 0.5f - 60f : 1400f;
            pos.x = Mathf.Clamp(pos.x, -half, half);
            pos.z = Mathf.Clamp(pos.z, -half, half);
            float g = Ground(pos);
            if (pos.y <= g)
            {
                pos.y = g; vel = Vector3.zero; landed = true; entryGlide = false; GameMenu.Autosave();
            }
            transform.position = pos;

            // attitude: nose along the flight path while falling, upright for the burn
            float hs = new Vector3(vel.x, 0f, vel.z).magnitude;
            if (hs > 2f) heading = Mathf.LerpAngle(heading, Mathf.Atan2(vel.x, vel.z) * Mathf.Rad2Deg, dt * 1.5f);
            float pathTilt = spd > 1f ? Mathf.Clamp(Vector3.Angle(vel, Vector3.up), 0f, maxTilt) : 0f;
            float targetTilt = burning ? Mathf.Lerp(0f, Mathf.Min(pathTilt, 25f), Mathf.Clamp01((alt - burnAlt * 0.6f) / (burnAlt * 0.4f))) : pathTilt;
            tilt = Mathf.Lerp(tilt, targetTilt, dt * 1.2f);
            transform.rotation = Quaternion.Euler(0f, heading, 0f) * Quaternion.Euler(tilt, 0f, 0f);

            EntryFX.Plasma = Mathf.Clamp01((spd - 110f) / 260f);
            float high = Mathf.Clamp01((transform.position.y - (spaceAltitude - 280f)) / 280f);
            EntryFX.Haze = high * high * 0.95f;
            thrust01 = landed ? 0f : burning ? Mathf.Clamp01(0.5f + ay / 40f) : 0.1f;
            SetEngine(thrust01);
            if (groundDust != null)
            {
                var em = groundDust.emission;
                em.rateOverTime = alt < 25f && !landed ? Mathf.Lerp(120f, 0f, alt / 25f) * thrust01 : 0f;
                Vector3 gp = transform.position; gp.y = Ground(gp) + 0.3f;
                groundDust.transform.position = gp;
            }
        }

        void LeaveForSpace()
        {
            leaving = true;
            GameState.leaving = true;
            GameState.leavePlanet = planetId;
            GameState.leaveMapPos = new Vector2(transform.position.x, transform.position.z);
            GameState.leaveVelocity = vel;
            GameState.leaveHeading = heading;
            EntryFX.Haze = 1f;
            EntryFX.I.Transfer(GameState.SpaceScene);
        }

        void SetEngine(float k)
        {
            float flicker = 1f;                       // steady: no flicker
            if (flame != null)
            {
                flame.gameObject.SetActive(k > 0.01f);
                flame.localScale = new Vector3(1f + 0.2f * k, Mathf.Lerp(1.5f, 7f, k) * flicker, 1f + 0.2f * k);
            }
            if (flameLight != null) { flameLight.enabled = k > 0.01f; flameLight.intensity = 10f * k; }
            if (engineAudio != null)
            {
                if (k > 0.01f && !engineAudio.isPlaying) engineAudio.Play();
                engineAudio.volume = Mathf.MoveTowards(engineAudio.volume, 0.75f * k, Time.deltaTime * 2f);
                engineAudio.pitch = 0.8f + 0.45f * k;
                if (k <= 0.01f && engineAudio.volume <= 0.01f) engineAudio.Stop();
            }
        }

        void LateUpdate()
        {
            if (!flying || shipCamera == null) return;
            Vector3 centre = transform.position + transform.up * centreHeight;
            Vector3 want = centre + Quaternion.Euler(camPitch, camYaw, 0f) * new Vector3(0f, 0f, -camDist);
            float g = Ground(want) + 1.5f;
            if (want.y < g) want.y = g;
            var ct = shipCamera.transform;
            if (cockpitView)
            {
                // the pilot's seat: high in the nose, looking where the mouse points
                ct.position = transform.position + transform.up * (centreHeight + 1.5f) + Quaternion.Euler(0f, camYaw, 0f) * Vector3.forward * 2.6f + EntryFX.ShakeOffset();
                ct.rotation = Quaternion.Euler(camPitch - 14f, camYaw, 0f);
                return;
            }
            ct.position = Vector3.Lerp(ct.position, want, 1f - Mathf.Exp(-Time.deltaTime * 10f)) + EntryFX.ShakeOffset();
            ct.rotation = Quaternion.LookRotation(centre - ct.position);
        }
    }
}
