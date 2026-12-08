using System.Collections.Generic;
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
        public bool startAtControls;       // the launch pad: the game opens with the player in the pilot seat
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
        public float leanRate = 14f;                // degrees per second the ship can tip over (gimbals + attitude jets)
        Vector3 thrustAxis = Vector3.up;
        float pushNow;
        public float maxTilt = 82f;        // degrees from upright at full speed
        public float fullTiltSpeed = 90f;
        public float centreHeight = 8f;    // where the camera looks (above the ship's base)
        public float ceiling = 1900f;

        bool flying;
        public bool Flying => flying;
        // round 10 (owner): you can leave the controls in flight and walk about inside; nobody flies it then, the crew
        // panic and yell for you, and if you don't come back one of them runs to the seat, takes over and lands.
        bool adrift;                         // in the air with the player out of the seat
        public bool InAir => flying ? !landed : adrift;
        public bool Adrift => adrift;
        public CrewMember crewPilot;         // who has the controls when you don't (null: nobody)
        bool crewSeated;
        float nobodyT, panicT, crewT;
        bool levelling;                      // E pressed in flight: the autopilot brings her upright first, then you get up
        // space (round 10): the same ship in the Space scene, flown by SpaceFlight; this part only does the walking
        // about inside, the crew and the seat. It sits on the model, whose frame is the planet ship's frame.
        public bool spaceMode;
        SpaceFlight space;
        public float Thrust => thrust01;
        public Vector3 Velocity => vel;
        public float Altitude => terrain != null ? transform.position.y - Ground(transform.position) : transform.position.y;
        public float hullHeight = 25.6f;          // feet to nose: the whole hull can hit things, not only the feet
        float impactT;
        LegRig rig;
        Collider[] ownCols;
        bool cockpitView;                    // V: cockpit or chase camera
        Transform eye;                       // the pilot's eyes in the cabin (empty "PilotEye" in the model)
        Renderer[] cabinR, outsideR;         // the cabin shows only in the cockpit view; the outer hull then only casts shadows
        Light[] cabinL;
        bool viewShown, viewInit;
        float chaseNear = -1f;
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

        static Transform Deep(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t) { var f = Deep(c, n); if (f != null) return f; }
            return null;
        }

        /// <summary>Cockpit view: the cabin and its lamps on, the outer hull hidden (it still casts its shadow); chase view the other way round.</summary>
        void ShowView(bool cockpit) => ShowView(cockpit, cockpit);
        bool hullShown = true;
        void ShowView(bool cockpit, bool hideHull)
        {
            if (shipCamera != null && flying)
            {
                if (chaseNear < 0f) chaseNear = shipCamera.nearClipPlane;
                shipCamera.nearClipPlane = cockpitView ? 0.04f : chaseNear;
            }
            if (viewInit && viewShown == cockpit && hullShown == !hideHull) return;
            viewInit = true; viewShown = cockpit; hullShown = !hideHull;
            if (cabinR == null)
            {
                eye = Deep(transform, "PilotEye");
                var cab = new List<Renderer>(); var outs = new List<Renderer>(); var lamps = new List<Light>();
                var model = Deep(transform, "Wanderer (model)");
                if (model != null)
                {
                    foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.name.StartsWith("Cabin")) cab.Add(r);
                        else if (!r.name.StartsWith("Hatch")) outs.Add(r);          // the door stays: you see it swing from inside
                    }
                    foreach (var l in model.GetComponentsInChildren<Light>(true)) if (l.name.StartsWith("CabinLamp")) lamps.Add(l);
                }
                cabinR = cab.ToArray(); outsideR = outs.ToArray(); cabinL = lamps.ToArray();
            }
            if (eye == null) cockpit = false;
            foreach (var r in cabinR) r.enabled = cockpit;
            foreach (var l in cabinL) l.enabled = cockpit;
            foreach (var r in outsideR) r.shadowCastingMode = hideHull ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }

        void Start()
        {
            if (spaceMode) { landed = false; flying = true; if (shipCamera != null) shipCamera.gameObject.SetActive(false); return; }
            terrain = Terrain.activeTerrain;
            heading = transform.eulerAngles.y;
            if (shipCamera != null) shipCamera.gameObject.SetActive(false);
            SetEngine(0f);
            EntryFX.HazeColor = hazeColor;
            if (groundDust != null) gameObject.AddComponent<AscentFX>().Init(this, groundDust.GetComponent<ParticleSystemRenderer>().sharedMaterial, spaceAltitude);
            uprightRot = transform.rotation; uprightPos = transform.position;
            wrecked = false;                                                          // no crash any more (owner's notes)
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
                if (startAtControls && pilot != null && GameState.freshStart) { GameState.freshStart = false; TakeControls(); }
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
            if (spaceMode) { SpaceUpdate(); return; }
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
                // the holders stay down through lift-off and come in once it's high enough; they come out again for landing
                float fold = !air ? 0f : alt > 55f ? 1f : alt < 40f ? 0f : (rig.fold > 0.5f ? 1f : 0f);
                // landed, the engines hide in their bay; they come out while the engines spool up for lift-off
                rig.Want(fold, air || spool > 0f ? 1f : 0f);
            }
            var kb = Keyboard.current;
            if (kb == null || leaving || GameMenu.Blocked) return;

            if (!flying && adrift)
            {
                Aboard();
                Unmanned(kb);
                SeatPrompt(kb);
                return;
            }
            if (!flying)
            {
                EntryFX.Plasma = 0f;
                Aboard();
                // nobody gets beamed aboard: you climb the ladder, open the hatch, walk up to the cockpit and sit down
                if (seatUse == null) seatUse = Deep(transform, "SeatUse");
                if (pilot != null && pilot.isActiveAndEnabled && !Hud.Fading && pilot.ClimbingOn == null && !pilot.Mantling && seatUse != null &&
                    Vector3.Distance(pilot.transform.position + Vector3.up * 0.9f, seatUse.position) < 1.1f)
                {
                    Hud.Prompt("E   Sit down");
                    if (kb.eKey.wasPressedThisFrame) { LoadCargo(); TakeControls(); }
                }
                return;
            }

            if (landed && !Hud.Fading)
            {
                Hud.Prompt("E   Stand up");
                if (kb.eKey.wasPressedThisFrame) { StandUp(); return; }
            }
            else if (!landed && !entryGlide && !Hud.Fading && !levelling && kb.eKey.wasPressedThisFrame)
            {
                levelling = true;
                Hud.Flash("Levelling her off - then you can get up", 2f);
            }
            if (levelling)
            {
                // the autopilot stands her upright and holds the height; once she's level you get up
                FlyCore(Time.deltaTime, 0f, 0f, 0f, transform.forward, false, 3);
                if (landed || leaving) levelling = false;
                else if (tilt < 2.5f) { levelling = false; LeaveControls(); }
                return;
            }
            Fly(kb, Mouse.current);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        Transform seatUse, seatStand;
        HatchDoor hatch;
        /// <summary>Where you stand up next to the pilot seat (also where a save puts you if you were sitting).</summary>
        public Vector3 StandSpot { get { if (seatStand == null) seatStand = Deep(transform, "SeatStand"); return seatStand != null ? seatStand.position + Vector3.up * 0.05f : RestPosition + transform.right * -5f; } }

        /// <summary>Get up from the pilot seat (landed): you stand beside it in the cockpit.</summary>
        void StandUp()
        {
            flying = false;
            SetEngine(0f);
            if (shipCamera != null) shipCamera.gameObject.SetActive(false);
            var cc = pilot.GetComponent<CharacterController>();
            pilot.gameObject.SetActive(true);
            cc.enabled = false; pilot.transform.position = StandSpot; cc.enabled = true;
            pilot.Face(heading + 180f);
            Aboard();
        }

        /// <summary>What shows: the cabin (aboard, or close enough to look in through the hatch) and the outer hull
        /// (hidden while you are inside, so you see out of the windows; it still casts its shadow).</summary>
        void Aboard()
        {
            bool cabin, inside;
            if (flying) cabin = inside = cockpitView;
            else if (pilot != null && pilot.isActiveAndEnabled)
            {
                Vector3 lp = transform.InverseTransformPoint(pilot.transform.position);
                inside = new Vector2(lp.x, lp.z).magnitude < 2.8f && lp.y > 12.4f && lp.y < 23.5f;
                cabin = (pilot.transform.position - transform.position).sqrMagnitude < 80f * 80f;
                AstronautController.indoors = inside;
            }
            else cabin = inside = false;
            ShowView(cabin, inside);
        }

        /// <summary>Sit down at the controls (from the cockpit seat).</summary>
        public void TakeControls()
        {
            if (spaceMode) { SpaceTakeControls(); return; }
            levelling = false;
            bool inAir = adrift && !landed;
            flying = true;
            if (!inAir) { landed = true; vel = Vector3.zero; }
            if (adrift)
            {
                adrift = false;
                if (crewPilot != null) { int who = crewPilot.id; crewPilot.ReleaseHelm(); crewPilot = null; crewSeated = false; if (inAir) Crew.Say(who, "GiveHelm"); }
                else if (inAir) Crew.SayAny("Relief");
                if (pilot != null && pilot.transform.parent == transform) pilot.transform.SetParent(null, true);
            }
            cockpitView = true;
            camYaw = heading; camPitch = 18f;
            pilot.gameObject.SetActive(false);
            if (shipCamera != null) shipCamera.gameObject.SetActive(true);
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            Hud.Flash(inAir ? "You have the controls" : "V   outside view      E   (in flight) leave the controls", 3f);
        }

        void LeaveSeat()
        {
            flying = false;
            ShowView(false);
            SetEngine(0f);
            if (shipCamera != null) shipCamera.gameObject.SetActive(false);
        }

        /// <summary>Out through the airlock: the astronaut steps onto the ground beside the ship.</summary>
        public void PlacePilotOutside()
        {
            flying = false;
            ShowView(false);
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
            ShowView(false);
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
            if (kb.vKey.wasPressedThisFrame)
            {
                cockpitView = !cockpitView;
                if (cockpitView) { camYaw = heading; camPitch = 18f; }          // look out of the front windows
                Hud.Flash(cockpitView ? "COCKPIT VIEW" : "OUTSIDE VIEW");
            }

            bool engines0 = mainThrusters && GameState.fuel > 0f;
            float up0 = kb.spaceKey.isPressed && engines0 ? 1f : 0f;
            float down0 = (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) ? 1f : 0f;
            // hold W to fly where the camera looks (the mouse steers); no A / S / D
            float w0 = kb.wKey.isPressed && engines0 ? 1f : 0f;
            Vector3 aim0 = Quaternion.Euler(Mathf.Clamp(camPitch - 14f, -70f, 70f), camYaw, 0f) * Vector3.forward;
            FlyCore(dt, up0, down0, w0, aim0, kb.leftShiftKey.isPressed && w0 > 0f, 0);
        }

        /// <summary>The flight itself. mode 0: the player's hands on the controls; 1: nobody at the controls (the
        /// engines lose the throttle hold, the ship sinks and keeps whatever lean it had); 2: a crew member flying
        /// (holds it steady, then sets it down).</summary>
        void FlyCore(float dt, float up, float down, float w, Vector3 aim, bool boost, int mode)
        {
            bool engines = mainThrusters && GameState.fuel > 0f;
            Vector2 move = new Vector2(0f, w);
            float pw = powerThrusters ? 1.45f : 1f;

            float ground = Mathf.Max(Ground(transform.position), Ground(transform.position + transform.up * 14f));
            float alt = transform.position.y - ground;

            // still sitting on the pad: only lift-off wakes it up
            if (landed)
            {
                if (up <= 0f && !(w > 0f && aim.y > 0.1f)) { spool = 0f; SetEngine(0f); return; }   // Space, or W with the camera aimed up
                if (hatch == null) hatch = GetComponent<HatchDoor>();
                if (hatch != null && !hatch.Sealed) { Hud.Prompt("Close and lock the hatch first"); spool = 0f; SetEngine(0f); return; }
                spool += dt;
                float wait = rig != null ? 1.6f : 0f;                           // the bay doors open and the engines come down first
                if (spool < wait || (rig != null && rig.bays < 0.98f)) { SetEngine(0f); return; }
                float k = Mathf.Clamp01((spool - wait) / 1.1f);
                SetEngine(0.25f + 0.75f * k);
                EntryFX.ExtraShake = 0.15f + 0.35f * k;
                if (groundDust != null) { var em0 = groundDust.emission; em0.rateOverTime = 140f * k; }
                if (spool < wait + 1.1f) return;
                spool = 0f;
                landed = false;
            }

            bool anyInput = up > 0f || down > 0f || move.sqrMagnitude > 0.01f;
            if (entryGlide && anyInput) entryGlide = false;            // the pilot takes over
            if (entryGlide) { Glide(dt, alt); return; }

            // a real rocket (owner, round 9): the engines push only along the ship's long axis. To move sideways the
            // flight computer leans the whole ship over on its gimbals and attitude jets (that takes time) and the
            // engine's push, tipped, carries it; on its own the side jets give a hundredth of that.
            // what the pilot asks for: a vertical and a horizontal acceleration
            float ay;
            if (up > 0f) ay = liftAccel * (powerThrusters ? 1.35f : 1f) - gravity;
            else if (down > 0f) ay = -gravity * 0.6f;
            else if (w > 0f) ay = aim.y * (boost ? boostAccel : moveAccel) * (powerThrusters ? 1.45f : 1f) - vel.y * 0.25f;   // climbs or dives with the camera
            else ay = -vel.y * 1.2f;                                  // hold height
            if (mode == 1) ay = -gravity * 0.35f;                     // nobody on the throttle: she sinks, faster and faster
            if (mode == 2) ay = crewT < 5f ? -vel.y * 1.2f : (-Mathf.Clamp(alt * 0.08f, 2.5f, 12f) - vel.y) * 1.2f;   // steady her, then down
            if (mode == 3) ay = -vel.y * 1.2f;                        // levelling off: hold the height
            Vector3 hv = new Vector3(vel.x, 0f, vel.z);
            float accel = (boost ? boostAccel : moveAccel) * pw;
            Vector3 wishH = new Vector3(aim.x, 0f, aim.z);
            wishH = wishH.sqrMagnitude > 1e-4f ? wishH.normalized * w * accel : Vector3.zero;
            if (move.sqrMagnitude < 0.01f) wishH = Vector3.ClampMagnitude(-hv * 0.5f, moveAccel * 0.7f);   // no input: lean back and stop

            // soft landing assist: close to the ground and slow, it slows its descent and stands up
            if (mode == 3) wishH = Vector3.zero;                      // levelling off: no lean at all
            bool settling = alt < 14f && hv.magnitude < 10f && up <= 0f && mode != 1;
            if (settling)
            {
                float settle = (-Mathf.Lerp(1.5f, 6f, alt / 14f) - vel.y) * 3f;
                ay = down > 0f ? Mathf.Max(ay, settle) : settle;            // eases down and touches softly
                wishH = Vector3.ClampMagnitude(-hv * 0.8f, 3f);
            }

            // the attitude that gives that push, leaned no further than is safe, reached at a real turning rate
            float lowLimit = Mathf.Lerp(12f, maxTilt, Mathf.Clamp01((alt - 12f) / 40f));
            if (cockpitView) lowLimit = Mathf.Min(lowLimit, 18f);
            if (mode == 2) lowLimit = Mathf.Min(lowLimit, 6f);        // a crew member flies gently: you're walking about inside
            Vector3 want = new Vector3(wishH.x, Mathf.Max(0.5f, ay + gravity), wishH.z);
            Vector3 wantUp = Vector3.RotateTowards(Vector3.up, want.normalized, lowLimit * Mathf.Deg2Rad, 0f);
            if (settling && hv.magnitude < 2f) wantUp = Vector3.RotateTowards(Vector3.up, wantUp, 4f * Mathf.Deg2Rad, 0f);
            if (mode == 1) wantUp = transform.up;                     // nobody trims the attitude: the lean stays
            if (mode == 3) wantUp = Vector3.up;
            Vector3 axis = Vector3.RotateTowards(transform.up, wantUp, (mode == 3 ? 40f : leanRate) * Mathf.Deg2Rad * dt, 0f);
            // throttle: whatever holds the asked-for climb along the tipped axis
            float maxPush = Mathf.Max(liftAccel * 1.35f, boostAccel * 1.45f) * 1.1f;
            float push = engines ? Mathf.Clamp((ay + gravity) / Mathf.Max(0.35f, axis.y), 0f, maxPush) : 0f;
            Vector3 acc = axis * push + Vector3.down * gravity;
            // the side jets: a hundredth of the engines, for the last bit of trimming
            Vector3 missing = wishH - new Vector3(acc.x, 0f, acc.z);
            if (engines) acc += Vector3.ClampMagnitude(missing, accel * 0.01f);
            vel += acc * dt;
            vel -= vel * 0.04f * dt;                                  // air drag (light: a heavy ship)
            hv = new Vector3(vel.x, 0f, vel.z);
            thrustAxis = axis;
            pushNow = push / maxPush;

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

            // attitude: the long axis is where the engines point (above); the ship turns slowly to face its way
            float speed = hv.magnitude;
            if (speed > 4f) heading = Mathf.MoveTowardsAngle(heading, Mathf.Atan2(vel.x, vel.z) * Mathf.Rad2Deg, dt * 12f);
            if (landed) thrustAxis = Vector3.up;
            tilt = Vector3.Angle(Vector3.up, thrustAxis);
            transform.rotation = Quaternion.FromToRotation(Vector3.up, thrustAxis) * Quaternion.Euler(0f, heading, 0f);

            thrust01 = landed ? 0f : Mathf.Clamp01(0.2f + 0.8f * pushNow);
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

        // ------------------------------------------------------------------ nobody (or the crew) at the controls
        /// <summary>E in flight: you let go of the controls and get up; the ship flies on with nobody at the helm.</summary>
        void LeaveControls()
        {
            flying = false; adrift = true;
            nobodyT = 0f; panicT = 0.8f; crewT = 0f; crewPilot = null; crewSeated = false;
            if (shipCamera != null) shipCamera.gameObject.SetActive(false);
            cockpitView = true;
            var cc = pilot.GetComponent<CharacterController>();
            pilot.gameObject.SetActive(true);
            cc.enabled = false; pilot.transform.position = StandSpot; cc.enabled = true;
            pilot.transform.SetParent(transform, true);                 // you ride with the ship
            pilot.Face(heading + 180f);
            Aboard();
        }

        /// <summary>The ship in the air with the player out of the seat.</summary>
        void Unmanned(Keyboard kb)
        {
            float dt = Time.deltaTime;
            if (pilot != null && pilot.isActiveAndEnabled && pilot.transform.parent != transform && pilot.ClimbingOn == null) pilot.transform.SetParent(transform, true);
            if (landed)
            {
                // down (the crew set her down, or she came down on her own): over
                adrift = false; SetEngine(0f);
                if (crewPilot != null) { Crew.Say(crewPilot.id, "Landed"); crewPilot.ReleaseHelm(); crewPilot = null; }
                if (pilot != null && pilot.transform.parent == transform) pilot.transform.SetParent(null, true);
                return;
            }
            float alt = transform.position.y - Ground(transform.position);
            if (crewPilot == null || !crewSeated)
            {
                nobodyT += dt;
                panicT -= dt;
                if (panicT <= 0f) { panicT = Random.Range(2.2f, 3.2f); Crew.SayAny(nobodyT < 5f ? "Panic" : alt < 120f ? "PanicLow" : "Panic2"); }
                // someone runs for the seat: soon, sooner when the ground is close
                if (crewPilot == null && (nobodyT > 6f || alt < 140f)) CallCrewToHelm();
                FlyCore(dt, 0f, 0f, 0f, transform.forward, false, 1);
            }
            else
            {
                crewT += dt;
                if (crewT > 5f && crewT - dt <= 5f) Crew.Say(crewPilot.id, "SetDown");
                FlyCore(dt, 0f, 0f, 0f, transform.forward, false, 2);
            }
        }

        /// <summary>The nearest crew member runs to the pilot seat and takes over.</summary>
        void CallCrewToHelm()
        {
            crewPilot = Crew.Nearest(StandSpot);
            if (crewPilot == null) return;
            var who = crewPilot;
            if (seatUse == null) seatUse = Deep(transform, "SeatUse");
            Crew.Say(who.id, "RunHelm");
            who.TakeHelm(() => seatUse != null ? seatUse.position - Vector3.up * 0.9f : StandSpot, () => { crewSeated = true; crewT = 0f; Crew.Say(who.id, "TakeHelm"); });
        }

        // ------------------------------------------------------------------ space mode
        void SpaceUpdate()
        {
            var kb = Keyboard.current;
            if (kb == null || GameMenu.Blocked) return;
            if (!adrift)
            {
                // you're at the controls: the crew sit at their posts, out of sight inside the hull
                foreach (var m in GetComponentsInChildren<CrewMember>()) m.gameObject.SetActive(false);
                return;
            }
            Aboard();
            float dt = Time.deltaTime;
            if (crewPilot == null || !crewSeated)
            {
                nobodyT += dt;
                panicT -= dt;
                if (panicT <= 0f) { panicT = Random.Range(2.2f, 3.2f); Crew.SayAny(nobodyT < 5f ? "Panic" : "Panic2"); }
                if (crewPilot == null && nobodyT > 6f) CallCrewToHelm();
            }
            else crewT += dt;
            SeatPrompt(kb);
        }

        /// <summary>Space, E at the controls: SpaceFlight has stood the ship upright; you get up beside the seat and the
        /// crew come out to their posts.</summary>
        public void LeaveControlsSpace(SpaceFlight sf)
        {
            space = sf;
            flying = false; adrift = true; landed = false;
            nobodyT = 0f; panicT = 0.8f; crewT = 0f; crewPilot = null; crewSeated = false;
            cockpitView = true;
            pilot.transform.SetParent(transform, true);
            var cc = pilot.GetComponent<CharacterController>();
            pilot.gameObject.SetActive(true);
            cc.enabled = false; pilot.transform.position = StandSpot; cc.enabled = true;
            pilot.Face(transform.eulerAngles.y + 180f);
            foreach (var m in GetComponentsInChildren<CrewMember>(true)) { m.gameObject.SetActive(true); m.Init(this, m.id); }
            Aboard();
        }

        /// <summary>Back in the seat (or pulled back by something that needs you there).</summary>
        public void BackToSeat() { if (adrift) TakeControls(); }

        void SpaceTakeControls()
        {
            if (crewPilot != null) { int who = crewPilot.id; crewPilot.ReleaseHelm(); crewPilot = null; crewSeated = false; Crew.Say(who, "GiveHelm"); }
            else if (adrift) Crew.SayAny("Relief");
            adrift = false; flying = true;
            ShowView(false, false);
            AstronautController.indoors = false;
            pilot.gameObject.SetActive(false);
            foreach (var m in GetComponentsInChildren<CrewMember>(true)) m.gameObject.SetActive(false);
            if (space != null) space.Resume();
            Hud.Flash("You have the controls", 2f);
        }

        /// <summary>Back at the pilot seat in flight: take the controls (from the crew member flying, if any).</summary>
        void SeatPrompt(Keyboard kb)
        {
            if (seatUse == null) seatUse = Deep(transform, "SeatUse");
            if (pilot == null || !pilot.isActiveAndEnabled || Hud.Fading || pilot.ClimbingOn != null || pilot.Mantling || seatUse == null) return;
            if (Vector3.Distance(pilot.transform.position + Vector3.up * 0.9f, seatUse.position) > 1.6f) return;
            Hud.Prompt(crewPilot != null && crewSeated ? "E   Take the controls from " + crewPilot.FirstName : "E   Take the controls");
            if (kb.eKey.wasPressedThisFrame) TakeControls();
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
                // as the air thins the exhaust plume spreads out wider and longer
                float thin = Mathf.Clamp01(transform.position.y / spaceAltitude);
                float wide = 1f + 0.2f * k + 1.6f * thin * thin * k;
                flame.localScale = new Vector3(wide, Mathf.Lerp(1.5f, 7f, k) * (1f + 0.6f * thin) * flicker, wide);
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
            Aboard();
            Vector3 centre = transform.position + transform.up * centreHeight;
            Vector3 want = centre + Quaternion.Euler(camPitch, camYaw, 0f) * new Vector3(0f, 0f, -camDist);
            float g = Ground(want) + 1.5f;
            if (want.y < g) want.y = g;
            var ct = shipCamera.transform;
            if (cockpitView)
            {
                // the pilot's seat in the cabin: the head turns with the mouse (up to 125 degrees either way) and the
                // cabin moves with the ship; you still fly where you look
                float rel = Mathf.Clamp(Mathf.DeltaAngle(heading, camYaw), -125f, 125f);
                camYaw = heading + rel;
                Vector3 shake = EntryFX.ShakeOffset() * 0.25f;
                if (eye != null)
                {
                    ct.position = eye.position + shake;
                    ct.rotation = transform.rotation * Quaternion.Euler(Mathf.Clamp(camPitch - 14f, -60f, 65f), rel, 0f);
                }
                else
                {
                    ct.position = transform.position + transform.up * (centreHeight + 1.5f) + Quaternion.Euler(0f, camYaw, 0f) * Vector3.forward * 2.6f + shake;
                    ct.rotation = Quaternion.Euler(camPitch - 14f, camYaw, 0f);
                }
                return;
            }
            ct.position = Vector3.Lerp(ct.position, want, 1f - Mathf.Exp(-Time.deltaTime * 10f)) + EntryFX.ShakeOffset();
            ct.rotation = Quaternion.LookRotation(centre - ct.position);
        }
    }
}
