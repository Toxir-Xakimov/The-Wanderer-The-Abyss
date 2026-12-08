using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// First-person astronaut: WASD walk, Shift sprint, Space jump, mouse look,
    /// F (or left mouse) toggles the flashlight. Esc frees the mouse, click to grab it again.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class AstronautController : MonoBehaviour
    {
        [Header("Movement")]
        public float walkSpeed = 4.2f;
        public float sprintSpeed = 7.5f;
        public float jumpHeight = 1.6f;
        public float gravity = 14f;            // a little lighter than Earth
        public float acceleration = 10f;

        [Header("Look")]
        public Transform cameraPivot;
        public float mouseSensitivity = 0.12f;
        public float maxPitch = 85f;

        [Header("Flashlight")]
        public Light flashlight;
        public Transform flashlightModel;
        public bool flashlightOn = false;

        [Header("Sound")]
        public AudioClip[] footsteps;          // fallback (sand)
        public StepSet[] stepSets;             // one set per kind of ground (see Surface)
        public AudioClip clickSound;
        public float stepLength = 0.95f;       // metres per footstep walking (sprinting: longer strides)

        [Header("Feel")]
        public float bobAmount = 0.035f;
        public float bobSpeed = 9f;

        [System.Serializable] public class StepSet { public string kind; public AudioClip[] clips; }

        public static AstronautController Current;
        public static bool indoors;        // inside the ship's cabin (no swimming, no weather)

        CharacterController cc;
        Vector3 velocity;
        float pitch, yaw;
        Vector3 pivotRest;
        AudioSource sfx;
        float stepDist;
        bool wasGrounded = true;
        Vector3 bobOffset;
        // camera feel: springs kicked by steps, landings and rungs (pitch / roll in degrees, drop in metres)
        float feelPitch, feelPitchV, feelRoll, feelRollV, feelDrop, feelDropV;
        Vector3 lastNormal = Vector3.up;
        float climbT = -1f;                     // where on the ladder the climb is (0 bottom .. 1 top), -1 = not climbing
        float climbS, climbFeel;                // metres climbed (drives the hand-over-hand sway), how much it shows

        /// <summary>Walking: footsteps taken so far (fractional); the body's legs follow it. Even = left foot down.</summary>
        public float StepPhase { get; set; }
        public Vector3 Velocity => velocity;
        /// <summary>Climbing: metres climbed, for the hands and feet on the rungs.</summary>
        public float ClimbDistance => climbS;
        public Vector3 MantleTo => mantleTo;
        public Vector3 MantleFrom => mantleFrom;
        public float MantleProgress => mantleT;
        /// <summary>The kind of ground under the feet at the last step.</summary>
        public string Ground { get; private set; } = Surface.Sand;

        void Awake()
        {
            Current = this;
            cc = GetComponent<CharacterController>();
            if (cameraPivot == null && Camera.main != null) cameraPivot = Camera.main.transform;
            pivotRest = cameraPivot != null ? cameraPivot.localPosition : Vector3.up * 1.7f;
            yaw = transform.eulerAngles.y;
            sfx = GetComponent<AudioSource>();
            if (sfx == null) sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            sfx.spatialBlend = 0f;
            SetFlashlight(flashlightOn);
        }

        void OnEnable() { LockCursor(true); mantleT = -1f; mantleLadder = null; ClimbingOn = null; if (cc != null) cc.enabled = true; feelPitch = feelRoll = feelDrop = 0f; }

        static void LockCursor(bool on)
        {
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        public bool Grounded => cc != null && cc.isGrounded;

        // ---- ladders
        public Ladder ClimbingOn { get; private set; }
        public float ClimbStartT { get; private set; }
        public void StartClimbing(Ladder l)
        {
            ClimbingOn = l; climbT = -1f; velocity = Vector3.zero; l.Closest(transform.position + Vector3.up * 0.9f, out float t); ClimbStartT = t;
            if (cc != null) cc.enabled = false;            // on a ladder the body follows the rungs (no snagging on the hull)
            climbS = transform.position.y - l.FloorY;
            PlaySet(Surface.Rung, 0.5f); Kick(1.5f, 0f, 0.01f);
        }

        // ---- stepping over the top of a ladder (or onto it from above): a short eased move, then normal control again
        public bool Mantling => mantleT >= 0f;
        float mantleT = -1f; Vector3 mantleFrom, mantleTo; Ladder mantleLadder;
        public void Mantle(Vector3 to, Vector3 face, Ladder thenClimb = null)
        {
            mantleFrom = transform.position; mantleTo = to; mantleT = 0f; mantleLadder = thenClimb; velocity = Vector3.zero;
            Debug.Log("[climb] mantle from " + mantleFrom.ToString("F2") + " to " + to.ToString("F2") + (thenClimb ? " then climb" : ""));
            PlaySet(Surface.Rung, 0.45f);
            if (face.sqrMagnitude > 0.01f) { yaw = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg; }
            if (cc != null) cc.enabled = false;
        }
        void MantleStep()
        {
            mantleT = Mathf.Min(1f, mantleT + Time.deltaTime / 0.55f);
            float k = Mathf.SmoothStep(0f, 1f, mantleT);
            // up first, then across (going up); across first, then down (going down)
            bool up = mantleTo.y >= mantleFrom.y;
            float ky = up ? Mathf.Clamp01(k * 1.6f) : Mathf.Clamp01(k * 1.6f - 0.6f);
            float kh = up ? Mathf.Clamp01(k * 1.6f - 0.6f) : Mathf.Clamp01(k * 1.6f);
            Vector3 p = new Vector3(Mathf.Lerp(mantleFrom.x, mantleTo.x, kh), Mathf.Lerp(mantleFrom.y, mantleTo.y, ky), Mathf.Lerp(mantleFrom.z, mantleTo.z, kh));
            transform.position = p;
            if (mantleT >= 1f)
            {
                mantleT = -1f;
                if (cc != null) cc.enabled = true;
                Debug.Log("[climb] mantle done at " + transform.position.ToString("F2"));
                if (mantleLadder != null) { StartClimbing(mantleLadder); mantleLadder = null; }
                else { Step(0.6f); Kick(3f, 0f, 0.03f); }
                stepDist = 0f;
            }
        }
        public void StopClimbing(bool jump)
        {
            climbT = -1f;
            var l = ClimbingOn; ClimbingOn = null;
            if (cc != null) cc.enabled = true;
            if (jump && l != null) velocity = l.Out * 3.5f + Vector3.up * 3f;
        }

        /// <summary>On a ladder: W / S climb hand over hand, SPACE jumps off, stepping off at the bottom lets go.</summary>
        void Climb(Keyboard kb)
        {
            var l = ClimbingOn;
            float dir = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            l.Closest(transform.position + Vector3.up * 0.9f, out float t);
            ClimbStartT = Mathf.Min(ClimbStartT, t);           // went down a bit: the top can be stepped over again
            float len = Mathf.Max(0.1f, (l.Top - l.Bottom).magnitude);
            // a brisk climb: about 2.4 m/s (sprint: 3.2), a little slower at the start of each pull
            float pull = 0.88f + 0.12f * Mathf.Sin(climbS / (2f * Ladder.RungStep) * Mathf.PI * 2f);
            float speed = kb.leftShiftKey.isPressed ? 3.2f : 2.4f;
            // the climb keeps its own place on the ladder (following the body only smoothed it to a crawl at high frame rates)
            if (climbT < 0f) climbT = t;
            climbT = Mathf.Clamp01(climbT + dir * speed * pull * Time.deltaTime / len);
            float nt = climbT;
            Vector3 hang = l.Bottom + (l.Top - l.Bottom) * nt + l.Out * Ladder.HangOut - Vector3.up * 0.9f;
            Vector3 before = transform.position;
            transform.position = Vector3.Lerp(before, hang, 1f - Mathf.Exp(-20f * Time.deltaTime));
            float moved = transform.position.y - before.y;
            velocity = Vector3.zero;
            // a rung every 0.3 m: a clank of boots / gloves on the chrome and a small jolt of the view
            float rungsBefore = Mathf.Floor(climbS / Ladder.RungStep);
            climbS = transform.position.y - l.FloorY;
            if (Mathf.Floor(climbS / Ladder.RungStep) != rungsBefore && Mathf.Abs(moved) > 0.0005f)
            {
                PlaySet(Surface.Rung, 0.35f);
                Kick(dir > 0f ? 0.9f : -0.6f, Random.Range(-0.6f, 0.6f), 0.006f);
            }
            if (kb.spaceKey.wasPressedThisFrame || (t <= 0.01f && dir < 0f))
            {
                bool jump = kb.spaceKey.wasPressedThisFrame;
                StopClimbing(jump);
                if (!jump) { Step(0.5f); Kick(1.5f, 0f, 0.02f); }
            }
        }
        public static bool Jetting;

        void Start() { yaw = transform.eulerAngles.y; }      // a loaded save may have turned us

        public void SetFlashlight(bool on)
        {
            flashlightOn = on;
            if (flashlight) flashlight.enabled = on;
            if (flashlightModel) flashlightModel.gameObject.SetActive(on);
            if (Application.isPlaying && sfx != null && clickSound != null) sfx.PlayOneShot(clickSound, 0.5f);
        }

        /// <summary>A footstep: the sound of whatever is under the boots; returns how rough that ground is.</summary>
        float Step(float volume)
        {
            Ground = Surface.Under(transform.position, out Vector3 n);
            float rough = Surface.Roughness(Ground);
            rough += Mathf.Min(0.6f, Vector3.Angle(n, lastNormal) / 25f);      // uneven: the ground tilts from step to step
            lastNormal = n;
            PlaySet(Ground, volume);
            return rough;
        }

        void PlaySet(string kind, float volume)
        {
            if (sfx == null) return;
            AudioClip[] clips = footsteps;
            if (stepSets != null) foreach (var st in stepSets) if (st != null && st.kind == kind && st.clips != null && st.clips.Length > 0) { clips = st.clips; break; }
            if (clips == null || clips.Length == 0) return;
            sfx.pitch = Random.Range(0.9f, 1.1f);
            sfx.PlayOneShot(clips[Random.Range(0, clips.Length)], volume);
        }

        /// <summary>Jolt the view (degrees of pitch down, degrees of roll, metres of drop); springs bring it back.</summary>
        public void Kick(float pitchDeg, float rollDeg, float drop)
        {
            feelPitchV += pitchDeg * 13f; feelRollV += rollDeg * 13f; feelDropV -= drop * 13f;
        }

        static void Spring(ref float x, ref float v, float dt, float k = 110f, float damp = 15f)
        {
            v += (-k * x - damp * v) * dt; x += v * dt;
        }

        void LateUpdate()
        {
            if (!cameraPivot) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Spring(ref feelPitch, ref feelPitchV, dt); Spring(ref feelRoll, ref feelRollV, dt); Spring(ref feelDrop, ref feelDropV, dt, 140f, 18f);
            // hand over hand: the body swings a little from side to side with each pull
            climbFeel = Mathf.MoveTowards(climbFeel, ClimbingOn != null ? 1f : 0f, dt * 3f);
            float cph = climbS / (2f * Ladder.RungStep) * Mathf.PI;
            Vector3 sway = new Vector3(Mathf.Sin(cph) * 0.028f, -Mathf.Abs(Mathf.Cos(cph)) * 0.018f, 0f) * climbFeel;
            float swayRoll = Mathf.Sin(cph) * 2.2f * climbFeel;
            // stepping over the top of a ladder: you look down at your hands, then up as you come over
            float mantleLook = Mantling ? Mathf.Sin(Mathf.Clamp01(mantleT) * Mathf.PI) * 9f : 0f;
            cameraPivot.localPosition = pivotRest + bobOffset + sway + new Vector3(0f, feelDrop, 0f);
            cameraPivot.localRotation = Quaternion.Euler(Mathf.Clamp(pitch + feelPitch + mantleLook, -89f, 89f), 0f, feelRoll + swayRoll);
        }

        /// <summary>Turn to face a direction (used when climbing out of the ship).</summary>
        public void Face(float newYaw) { yaw = newYaw; pitch = 0f; velocity = Vector3.zero; }

        // debug (F9): what the body touched last, written to Player.log
        string lastHit = "-"; float lastHitT;
        void OnControllerColliderHit(ControllerColliderHit h)
        {
            if (Vector3.Dot(h.normal, Vector3.up) > 0.7f) return;            // the floor
            lastHit = h.collider.name + " (" + (h.collider.transform.parent ? h.collider.transform.parent.name : "-") + ") at " + h.point.ToString("F2") + " n " + h.normal.ToString("F2"); lastHitT = Time.time;
        }
        void DebugDump()
        {
            var sb = new System.Text.StringBuilder("[F9] pos " + transform.position.ToString("F2") + " yaw " + yaw.ToString("F0") + " grounded " + (cc != null && cc.isGrounded) + " cc " + (cc != null && cc.enabled) + " climbing " + (ClimbingOn != null) + " mantling " + Mantling + " vel " + velocity.ToString("F2") + " indoors " + indoors);
            sb.Append(" | last side hit " + lastHit + " " + (Time.time - lastHitT).ToString("F1") + " s ago");
            Vector3 p = transform.position;
            foreach (var c in Physics.OverlapCapsule(p + Vector3.up * 0.3f, p + Vector3.up * 1.5f, 0.45f))
                if (c != cc) sb.Append(" | near: " + c.name + " (" + c.GetType().Name + ", parent " + (c.transform.parent ? c.transform.parent.name : "-") + ", trigger " + c.isTrigger + ") " + c.bounds);
            foreach (var m in CrewMember.All) sb.Append(" | crew " + m.DebugLine());
            Debug.Log(sb.ToString());
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null || GameMenu.Blocked) return;
            if (kb.f9Key.wasPressedThisFrame) DebugDump();
            if (kb.f10Key.wasPressedThisFrame)
            {
                // test: onto the bottom of the hull ladder
                foreach (var l in FindObjectsByType<Ladder>(FindObjectsSortMode.None))
                    if (l.door != null) { mantleT = -1f; ClimbingOn = null; transform.position = l.Bottom + l.Out * Ladder.HangOut - Vector3.up * 0.9f + Vector3.up * 0.05f; Face(Mathf.Atan2(-l.Out.x, -l.Out.z) * Mathf.Rad2Deg); StartClimbing(l); Debug.Log("[climb] F10 onto hull ladder"); break; }
            }

            // cursor (ESC opens the pause menu; a click grabs the mouse again)
            if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) { LockCursor(true); return; }
            bool locked = Cursor.lockState == CursorLockMode.Locked;

            // flashlight
            if (kb.fKey.wasPressedThisFrame || (locked && mouse.leftButton.wasPressedThisFrame))
                SetFlashlight(!flashlightOn);

            // look
            if (locked)
            {
                Vector2 d = mouse.delta.ReadValue() * mouseSensitivity * Settings.Sens;
                yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, -maxPitch, maxPitch);
            }
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (cameraPivot) cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            if (Mantling) { MantleStep(); wasGrounded = true; return; }

            if (ClimbingOn != null)
            {
                if (!ClimbingOn.isActiveAndEnabled) StopClimbing(false);
                else { Climb(kb); wasGrounded = false; return; }
            }

            // move
            Vector2 input = Vector2.zero;
            if (kb.wKey.isPressed) input.y += 1;
            if (kb.sKey.isPressed) input.y -= 1;
            if (kb.dKey.isPressed) input.x += 1;
            if (kb.aKey.isPressed) input.x -= 1;
            input = Vector2.ClampMagnitude(input, 1f);
            bool sprint = kb.leftShiftKey.isPressed && input.y > 0.1f;
            float speed = sprint ? sprintSpeed : walkSpeed;

            Vector3 wish = (transform.right * input.x + transform.forward * input.y) * speed;
            float control = cc.isGrounded ? 1f : 0.35f;
            velocity.x = Mathf.Lerp(velocity.x, wish.x, acceleration * control * Time.deltaTime);
            velocity.z = Mathf.Lerp(velocity.z, wish.z, acceleration * control * Time.deltaTime);

            // deep water: swim with the head above the surface
            var world = WorldInfo.I;
            bool swimming = !indoors && world != null && world.HasSea && transform.position.y < world.seaLevel - 1.35f;
            if (swimming)
            {
                velocity.x *= 0.55f; velocity.z *= 0.55f;                        // slow strokes
                float target = world.seaLevel - 1.35f;
                velocity.y = Mathf.Lerp(velocity.y, (target - transform.position.y) * 3f, 4f * Time.deltaTime);
                cc.Move(velocity * Time.deltaTime);
                wasGrounded = false;
                bobOffset = new Vector3(0f, Mathf.Sin(Time.time * 1.7f) * 0.06f, 0f);
                return;
            }

            if (cc.isGrounded)
            {
                if (!wasGrounded && velocity.y < -4f)                              // landing after a jump: thud, knees give
                {
                    float r = Step(0.8f);
                    Kick(Mathf.Min(9f, -velocity.y * 0.7f), Random.Range(-1f, 1f) * r, Mathf.Min(0.12f, -velocity.y * 0.012f));
                }
                // falls hurt: about 4 m is safe, 10 m hurts a lot, 18 m or more is usually fatal
                if (!wasGrounded && !indoors && velocity.y < -11f)
                {
                    float impact = -velocity.y - 11f;
                    Survival.Damage(impact * impact * 0.9f, "Fell from too high.");
                    EntryFX.ExtraShake = Mathf.Min(1.2f, impact * 0.12f);
                    Step(1f);
                }
                if (velocity.y < 0f) velocity.y = -2f;
                if (kb.spaceKey.wasPressedThisFrame) velocity.y = Mathf.Sqrt(2f * gravity * jumpHeight);
            }
            velocity.y -= gravity * Time.deltaTime;

            // jetpack (upgrade): hold SPACE in the air to fly; it refills on the ground
            bool jetting = false;
            if (GameState.upgrades.Contains("jetpack"))
            {
                if (!cc.isGrounded && kb.spaceKey.isPressed && GameState.jet > 0f && velocity.y < 9f)
                {
                    velocity.y += (gravity + 12f) * Time.deltaTime;
                    if (!Admin.Invincible) GameState.jet = Mathf.Max(0f, GameState.jet - 24f * Time.deltaTime);
                    jetting = true;
                }
                else if (cc.isGrounded) GameState.jet = Mathf.Min(100f, GameState.jet + 35f * Time.deltaTime);
            }
            Jetting = jetting;
            cc.Move(velocity * Time.deltaTime);

            // footsteps: one every stride; rough ground (loose stones, rock, a changing slope) jolts the view
            float flatSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            if (cc.isGrounded && flatSpeed > 0.3f)
            {
                float len = sprint ? stepLength * 1.35f : stepLength;
                float before = StepPhase;
                StepPhase += flatSpeed * Time.deltaTime / len;
                if (Mathf.Floor(StepPhase) != Mathf.Floor(before))
                {
                    float rough = Step(sprint ? 0.55f : 0.4f);
                    float k = sprint ? 1.5f : 1f;
                    Kick((0.35f + rough * Random.Range(0.6f, 1.5f)) * k, (Mathf.Floor(StepPhase) % 2f == 0f ? 1f : -1f) * (0.25f + rough * Random.Range(0.2f, 1.1f)) * k, 0.006f + 0.012f * rough * k);
                }
            }
            else if (cc.isGrounded) StepPhase = Mathf.MoveTowards(StepPhase, Mathf.Round(StepPhase), Time.deltaTime * 2f);   // settle onto both feet
            wasGrounded = cc.isGrounded;

            // head bob: lowest as each foot lands, a small sway towards the standing leg
            float gait = Mathf.Clamp01(flatSpeed / walkSpeed);
            float ph = StepPhase * Mathf.PI;
            bobOffset = new Vector3(Mathf.Sin(ph) * bobAmount * 0.5f, (Mathf.Abs(Mathf.Sin(ph)) - 0.5f) * bobAmount, 0f) * (cc.isGrounded ? gait : 0f);
        }
    }
}
