using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// Flying in space, the way a real ship flies (owner, round 9): nothing pulls the velocity onto the nose. The main
    /// engine pushes only along the nose (W, Shift = full power); S fires the small retro jets in the nose. The mouse
    /// moves where you look and the ship swings round to it on its attitude jets - slowly, with weight. Sideways and
    /// up/down there are only the little jets: A / D and Space / C, a hundredth of the main engine. X holds the
    /// flight computer's drift killer (the same little jets, against the sideways drift). Scroll = camera distance.
    /// Planets pull gently. Diving into an atmosphere makes the ship burn up through it: plasma, shaking, roar,
    /// drag. Deep enough in, the surface takes over without a pause and you keep flying down to it.
    /// </summary>
    public class SpaceFlight : MonoBehaviour
    {
        public Camera cam;
        public Transform flame;
        public Light flameLight;
        public AudioSource engineAudio;

        public float thrust = 60f;             // about 6 g: a real main engine at full throttle
        public float boost = 650f;
        public float brake = 90f;
        public float maxSpeed = 7000f;
        public float turn = 0.09f;
        public float maxTurnRate = 15f;        // degrees per second the attitude jets can swing the ship
        public float turnAccel = 10f;          // degrees per second per second
        public float retro = 18f;              // the nose jets (S)
        public const float RcsShare = 0.01f;   // side jets: a hundredth of the main engine at full power
        public float rollRate = 75f;
        public float assist = 0.8f;
        public Vector3 Velocity { get => vel; set => vel = value; }
        public void RefreshPlanets() { planets = FindObjectsByType<SpacePlanet>(); }
        public const float AbyssRadius = 132000f;      // main.py ABYSS_R (11000 x 12)          // how quickly the flight computer swings velocity onto the nose

        Vector3 vel, angVel;
        Quaternion aim;
        ParticleSystem[] rcs;                  // nose and tail jets: +X, -X, +Y, -Y (gas goes that way)
        float hintT = 7f;
        float camDist = 32f, thrust01, cooldown = 2.5f;
        Vector3 camOffset;
        SpacePlanet[] planets;
        bool transferring;
        // round 10: E lets go of the controls and you walk about inside (SpaceFrame stands the ship upright meanwhile)
        ShipController helm;                   // the walkable ship (on the model), in its space mode
        ParticleSystem dust;
        bool walking;
        public bool Walking => walking;
        public Vector3 TruePosition => SpaceFrame.ToTrue(transform.position);
        public Vector3 TrueVelocity { get => SpaceFrame.DirToTrue(vel); set => vel = SpaceFrame.DirFromTrue(value); }
        public Quaternion TrueRotation => SpaceFrame.RotToTrue(transform.rotation);
        /// <summary>Put the ship somewhere in true coordinates (while you walk, space is moved instead of the ship).</summary>
        public void SetTruePosition(Vector3 tp) { transform.position = SpaceFrame.FromTrue(tp); if (walking) SpaceFrame.Shift(-transform.position); }

        void OnDestroy() { SpaceFrame.Forget(); }

        void Start()
        {
            SpaceFrame.Forget();
            helm = GetComponentInChildren<ShipController>(true);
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
            aim = transform.rotation;
            MakeJets();
            MakeDust();
            Hud.Flash("W  engine     S  retro     A D / Space C  side jets (weak)     X  stop drifting" + (helm != null ? "     E  leave the controls" : ""), 7f);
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
            if (walking) { Drift(dt); return; }

            // E: let go of the controls and get up (not while the ship is in a planet's air)
            if (helm != null && kb.eKey.wasPressedThisFrame && !SpaceSystem.StationNear && !Hud.Fading)
            {
                bool inAir = false;
                foreach (var p in planets) if ((transform.position - p.Centre).magnitude - p.radius < p.atmosphere) inAir = true;
                if (inAir) Hud.Flash("Not in the air - keep your hands on the controls", 2f);
                else { StandUp(); return; }
            }

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }

            // steering: the mouse moves where you want to point; the attitude jets swing the ship there
            if (mouse != null && locked)
            {
                Vector2 d = mouse.delta.ReadValue() * turn * Settings.Sens;
                aim = aim * Quaternion.Euler(-d.y, d.x, 0f);
                float sc = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(sc) > 0.01f) camDist = Mathf.Clamp(camDist * (sc > 0 ? 0.9f : 1.1f), 16f, 120f);
            }
            Quaternion err = Quaternion.Inverse(transform.rotation) * aim;
            err.ToAngleAxis(out float errAng, out Vector3 errAxis);
            if (errAng > 180f) errAng -= 360f;
            if (float.IsNaN(errAxis.x) || float.IsInfinity(errAxis.x)) errAxis = Vector3.up;
            Vector3 wantRate = Mathf.Abs(errAng) < 0.05f ? Vector3.zero : errAxis.normalized * Mathf.Sign(errAng) * Mathf.Min(maxTurnRate, Mathf.Sqrt(2f * turnAccel * Mathf.Abs(errAng)) * 0.9f);
            Vector3 before = angVel;
            angVel = Vector3.MoveTowards(angVel, wantRate, turnAccel * dt);
            Vector3 angAcc = (angVel - before) / Mathf.Max(dt, 1e-4f);
            if (angVel.sqrMagnitude > 1e-6f) transform.rotation = transform.rotation * Quaternion.AngleAxis(angVel.magnitude * dt, angVel.normalized);

            // thrust: the main engine only along the nose
            bool fuel = GameState.fuel > 0f;
            bool fwd = kb.wKey.isPressed && fuel, boosting = fwd && kb.leftShiftKey.isPressed, braking = kb.sKey.isPressed && fuel;
            float a = boosting ? boost : fwd ? thrust : 0f;
            vel += transform.forward * a * dt;
            if (braking) vel -= transform.forward * retro * dt;
            // the side jets: weak, slow, honest
            float rcsA = boost * RcsShare;
            Vector3 side = Vector3.zero;
            if (fuel)
            {
                if (kb.dKey.isPressed) side.x += 1f;
                if (kb.aKey.isPressed) side.x -= 1f;
                if (kb.spaceKey.isPressed) side.y += 1f;
                if (kb.cKey.isPressed || kb.leftCtrlKey.isPressed) side.y -= 1f;
                if (kb.xKey.isPressed)
                {
                    // the flight computer fires the same jets against the drift across the nose
                    Vector3 drift = vel - transform.forward * Vector3.Dot(vel, transform.forward);
                    Vector3 dl = transform.InverseTransformDirection(drift);
                    side.x -= Mathf.Clamp(dl.x / Mathf.Max(rcsA * 0.5f, 0.01f), -1f, 1f);
                    side.y -= Mathf.Clamp(dl.y / Mathf.Max(rcsA * 0.5f, 0.01f), -1f, 1f);
                }
                side = Vector3.ClampMagnitude(side, 1f);
                vel += transform.TransformDirection(side) * rcsA * dt;
            }
            float speed = vel.magnitude;
            if (speed > maxSpeed) vel = vel.normalized * maxSpeed;
            Jets(side, angAcc, braking);

            // the Abyss: past this distance from the sun the normal drive cannot push on without the Warp Coil
            float fromSun = transform.position.magnitude;
            if (fromSun > AbyssRadius && !GameState.coilInstalled && GameState.system == 0)
            {
                Vector3 outward = transform.position / fromSun;
                float vOut = Vector3.Dot(vel, outward);
                if (vOut > 0f) vel -= outward * vOut * Mathf.Min(1f, 1.5f * dt) + outward * 40f * dt;
            }
            GameState.fuel = Mathf.Max(0f, GameState.fuel - ((boosting ? 0.6f : fwd ? 0.18f : 0f) + (braking ? 0.05f : 0f) + side.magnitude * 0.02f) * (GameState.upgrades.Contains("tank") ? 0.65f : 1f) * dt);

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
                vel -= vel * depth * depth * depth * 1.4f * dt;                  // air drag (thin up high: the air thickens fast lower down)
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

            thrust01 = boosting ? 1f : fwd ? 0.45f : 0f;
            Engine(thrust01);
            // how fast, and which way (towards or away from what's ahead)
            hudT -= dt;
            if (hudT <= 0f)
            {
                hudT = 0.1f;
                float fwdSpeed = Vector3.Dot(vel, transform.forward);
                Hud.Prompt((speed >= 1000f ? (speed / 1000f).ToString("0.00") + " km/s" : speed.ToString("0") + " m/s") + (fwdSpeed < -1f ? "   (drifting backwards)" : ""));
            }
        }
        float hudT;

        /// <summary>Faint specks of dust and ice that hang still in space: they stream past the windows as you move,
        /// so speed shows even far from any planet.</summary>
        void MakeDust()
        {
            if (cam == null) return;
            Material mat = null;
            if (flame != null) { var pr0 = flame.GetComponentInChildren<ParticleSystemRenderer>(true); if (pr0 != null) mat = pr0.sharedMaterial; }
            if (mat == null) return;
            var go = new GameObject("Space dust"); go.transform.SetParent(cam.transform, false);
            var ps = go.AddComponent<ParticleSystem>(); dust = ps;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main; m.loop = true; m.startLifetime = 5f; m.startSpeed = 0f; m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            m.startColor = new Color(0.75f, 0.8f, 0.9f, 0.35f); m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 2500;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(260f, 260f, 260f);
            var em = ps.emission; em.rateOverTime = 450f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var pr = go.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = mat; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.renderMode = ParticleSystemRenderMode.Stretch; pr.cameraVelocityScale = 0.015f; pr.lengthScale = 1f;
            ps.Play();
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

        /// <summary>Little gas jets round the nose and tail, made here (the exhaust material is the engines').</summary>
        void MakeJets()
        {
            Material mat = null;
            if (flame != null) { var pr = flame.GetComponentInChildren<ParticleSystemRenderer>(true); if (pr != null) mat = pr.sharedMaterial; }
            if (mat == null) return;
            var b = new Bounds(transform.position, Vector3.zero); bool any = false;
            foreach (var r in GetComponentsInChildren<MeshRenderer>()) { if (r.bounds.size.magnitude > 200f) continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            Vector3 c = transform.InverseTransformPoint(b.center);
            float len = Mathf.Max(10f, Vector3.Scale(transform.InverseTransformVector(b.size), Vector3.forward).magnitude);
            float rad = 2.35f;
            rcs = new ParticleSystem[16];
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down };
            for (int end = 0; end < 2; end++)
                for (int k = 0; k < 4; k++)
                {
                    var go = new GameObject("RCS jet");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = c + Vector3.forward * (end == 0 ? len * 0.36f : -len * 0.38f) + dirs[k] * rad;
                    go.transform.localRotation = Quaternion.LookRotation(dirs[k]);
                    var ps = go.AddComponent<ParticleSystem>();
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    var m = ps.main; m.loop = true; m.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.22f);
                    m.startSpeed = new ParticleSystem.MinMaxCurve(14f, 22f); m.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
                    m.startColor = new Color(0.9f, 0.93f, 1f, 0.55f); m.simulationSpace = ParticleSystemSimulationSpace.Local; m.maxParticles = 120;
                    var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 9f; sh.radius = 0.06f;
                    var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 3.2f));
                    var col = ps.colorOverLifetime; col.enabled = true;
                    var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.85f, 0.95f), 1f) }, new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) });
                    col.color = g;
                    var em = ps.emission; em.rateOverTime = 0f;
                    var pr = go.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = mat; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    ps.Play();
                    rcs[end * 4 + k] = ps;
                }
        }

        /// <summary>Which little jets are firing: for a push one way the gas goes the other; for a turn the nose and tail push opposite ways.</summary>
        void Jets(Vector3 side, Vector3 angAcc, bool retroOn)
        {
            if (rcs == null) return;
            var lv = new float[16];
            void Fire(int end, int k, float v) { if (v > 0f) lv[end * 4 + k] += v; }
            // translation: gas opposite to the push, at both ends
            for (int end = 0; end < 2; end++)
            {
                Fire(end, 1, side.x); Fire(end, 0, -side.x);
                Fire(end, 3, side.y); Fire(end, 2, -side.y);
            }
            // turning: pitch (+X turns the nose down: gas up at the nose, down at the tail), yaw (+Y turns the nose right)
            float px = Mathf.Clamp(angAcc.x / turnAccel, -1f, 1f), py = Mathf.Clamp(angAcc.y / turnAccel, -1f, 1f);
            Fire(0, 2, px); Fire(1, 3, px); Fire(0, 3, -px); Fire(1, 2, -px);
            Fire(0, 1, py); Fire(1, 0, py); Fire(0, 0, -py); Fire(1, 1, -py);
            if (retroOn) for (int k = 0; k < 4; k++) lv[k] += 0.5f;         // the nose jets angle forward a little for the retro burn
            for (int i = 0; i < 16; i++) { var em = rcs[i].emission; em.rateOverTime = lv[i] > 0.08f ? 260f * Mathf.Clamp01(lv[i]) : 0f; }
        }

        void Engine(float k)
        {
            float flicker = 1f;                       // steady: no flicker
            if (flame != null)
            {
                flame.gameObject.SetActive(k > 0.01f);
                flame.localScale = new Vector3(1f + 0.25f * k, Mathf.Lerp(1.5f, 9f, k) * flicker, 1f + 0.25f * k);
            }
            if (flameLight != null) { flameLight.enabled = k > 0.01f; flameLight.intensity = 10f * k; }
            if (engineAudio != null)
            {
                if (k > 0.01f && !engineAudio.isPlaying) engineAudio.Play();
                engineAudio.volume = Mathf.MoveTowards(engineAudio.volume, 0.7f * k, Time.deltaTime * 2f);
                engineAudio.pitch = 0.8f + 0.45f * k;
                if (k <= 0.01f && engineAudio.volume <= 0.01f) engineAudio.Stop();
            }
        }

        // ------------------------------------------------------------------ out of the seat (round 10)
        void StandUp()
        {
            walking = true;
            angVel = Vector3.zero;
            Engine(0f); Jets(Vector3.zero, Vector3.zero, false);
            // stand the ship upright at the origin: everything turns and shifts with it, so nothing you see changes
            Quaternion r = Quaternion.FromToRotation(helm.transform.up, Vector3.up);
            SpaceFrame.Apply(r, -(r * transform.position));
            vel = r * vel; aim = r * aim; camOffset = r * camOffset;
            if (dust != null) dust.Clear();
            if (cam != null) cam.gameObject.SetActive(false);
            EntryFX.Plasma = 0f;
            helm.LeaveControlsSpace(this);
        }

        /// <summary>Back in the seat (ShipController calls this): space goes back where it really is.</summary>
        public void Resume()
        {
            if (!walking) return;
            walking = false;
            Quaternion back = Quaternion.Inverse(SpaceFrame.R);
            vel = back * vel; camOffset = back * camOffset;
            SpaceFrame.Reset();
            aim = transform.rotation;
            if (dust != null) dust.Clear();
            if (cam != null)
            {
                cam.gameObject.SetActive(true);
                cam.transform.position = transform.position + camOffset;
                cam.transform.rotation = Quaternion.LookRotation(transform.forward, transform.up);
            }
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }

        /// <summary>Something that needs you at the controls (the black hole): straight back to the seat.</summary>
        public void ForceSeat() { if (walking && helm != null) helm.BackToSeat(); }

        /// <summary>Nobody at the controls (or a crew member holding her steady): no engine and no turning; gravity
        /// and air still act. The ship stays at the origin and space slides past it.</summary>
        void Drift(float dt)
        {
            Engine(0f); Jets(Vector3.zero, Vector3.zero, false);
            Vector3 here = transform.position;
            float plasma = 0f, haze = 0f;
            foreach (var p in planets)
            {
                Vector3 r = here - p.Centre;
                float dist = r.magnitude, alt = dist - p.radius;
                Vector3 up = r / dist;
                vel -= up * p.gravity * (p.radius / dist) * (p.radius / dist) * dt;
                if (alt > p.atmosphere) continue;
                float depth = Mathf.Clamp01(1f - alt / p.atmosphere);
                vel -= vel * depth * depth * depth * 1.4f * dt;
                float burn = Mathf.Clamp01((vel.magnitude - 120f) / 500f);
                plasma = Mathf.Max(plasma, Mathf.Clamp01(depth * 1.6f) * burn);
                haze = Mathf.Max(haze, Mathf.Pow(depth, 1.4f) * 0.9f);
                EntryFX.HazeColor = p.hazeColor;
                if (cooldown <= 0f && depth > 0.55f && Vector3.Dot(vel, up) < 0f)
                {
                    // falling into the air: you are back in the seat for the way down
                    helm.BackToSeat();
                    Vector3 u = (transform.position - p.Centre).normalized;
                    Arrive(p, u);
                    return;
                }
            }
            EntryFX.Plasma = plasma;
            EntryFX.Haze = haze;
            Vector3 fromSun = here - SpaceFrame.Sun;
            float d = fromSun.magnitude;
            if (d > AbyssRadius && !GameState.coilInstalled && GameState.system == 0)
            {
                Vector3 outward = fromSun / d;
                float vOut = Vector3.Dot(vel, outward);
                if (vOut > 0f) vel -= outward * vOut * Mathf.Min(1f, 1.5f * dt) + outward * 40f * dt;
            }
            if (vel.magnitude > maxSpeed) vel = vel.normalized * maxSpeed;
            transform.position += vel * dt;                 // the ship moves on...
            SpaceFrame.Shift(-transform.position);          // ...and space shifts so that it is at the origin again
        }

        void LateUpdate()
        {
            if (cam == null || walking) return;
            Vector3 wantOffset = aim * new Vector3(0f, camDist * 0.22f, -camDist);
            float k = 1f - Mathf.Exp(-Time.deltaTime * 6f);
            camOffset = Vector3.Lerp(camOffset, wantOffset, k);                 // smooth around the ship, never left behind
            cam.transform.position = transform.position + camOffset + EntryFX.ShakeOffset();
            var look = Quaternion.LookRotation(transform.position + aim * Vector3.forward * 25f - cam.transform.position, aim * Vector3.up);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, look, k * 1.5f);
        }
    }
}
