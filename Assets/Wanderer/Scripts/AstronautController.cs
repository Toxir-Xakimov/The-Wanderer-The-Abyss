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
        public AudioClip[] footsteps;
        public AudioClip clickSound;
        public float stepLength = 1.7f;

        [Header("Feel")]
        public float bobAmount = 0.035f;
        public float bobSpeed = 9f;

        public static AstronautController Current;
        public static bool indoors;        // inside the ship's cabin (no swimming, no weather)

        CharacterController cc;
        Vector3 velocity;
        float pitch, yaw, bobT;
        Vector3 pivotRest;
        AudioSource sfx;
        float stepDist;
        bool wasGrounded = true;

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

        void OnEnable() { LockCursor(true); }

        static void LockCursor(bool on)
        {
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        public bool Grounded => cc != null && cc.isGrounded;

        // ---- ladders
        public Ladder ClimbingOn { get; private set; }
        public void StartClimbing(Ladder l) { ClimbingOn = l; velocity = Vector3.zero; }
        public void StopClimbing(bool jump)
        {
            var l = ClimbingOn; ClimbingOn = null;
            if (jump && l != null) velocity = l.Out * 3.5f + Vector3.up * 3f;
        }

        /// <summary>On a ladder: W / S climb, SPACE jumps off, stepping off at the bottom lets go.</summary>
        void Climb(Keyboard kb)
        {
            var l = ClimbingOn;
            float dir = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            Vector3 c = l.Closest(transform.position + Vector3.up * 0.9f, out float t);
            Vector3 hang = c + l.Out * 0.55f - Vector3.up * 0.9f;                  // feet on the rungs, body off the hull
            Vector3 along = (l.Top - l.Bottom).normalized;
            Vector3 want = hang + along * dir * 2.4f * Time.deltaTime;
            if (t >= 1f && dir > 0f) want = hang;                                  // the top: wait for the hatch
            cc.Move(want - transform.position);
            velocity = Vector3.zero;
            if (kb.spaceKey.wasPressedThisFrame || (t <= 0.01f && dir < 0f)) StopClimbing(kb.spaceKey.wasPressedThisFrame);
            if (dir != 0f) { stepDist += 2.4f * Time.deltaTime; if (stepDist > 0.6f) { stepDist = 0f; Step(0.5f); } }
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

        void Step(float volume)
        {
            if (sfx == null || footsteps == null || footsteps.Length == 0) return;
            sfx.pitch = Random.Range(0.88f, 1.12f);
            sfx.PlayOneShot(footsteps[Random.Range(0, footsteps.Length)], volume);
        }

        /// <summary>Turn to face a direction (used when climbing out of the ship).</summary>
        public void Face(float newYaw) { yaw = newYaw; pitch = 0f; velocity = Vector3.zero; }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null || GameMenu.Blocked) return;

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

            if (ClimbingOn != null)
            {
                if (!ClimbingOn.isActiveAndEnabled) ClimbingOn = null;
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
                if (cameraPivot) cameraPivot.localPosition = pivotRest + new Vector3(0f, Mathf.Sin(Time.time * 1.7f) * 0.06f, 0f);
                return;
            }

            if (cc.isGrounded)
            {
                if (!wasGrounded && velocity.y < -4f) Step(0.8f);                 // landing after a jump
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

            // footsteps
            float flatSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            if (cc.isGrounded)
            {
                stepDist += flatSpeed * Time.deltaTime;
                float len = sprint ? stepLength * 1.3f : stepLength;
                if (stepDist > len) { stepDist = 0f; Step(sprint ? 0.55f : 0.4f); }
            }
            wasGrounded = cc.isGrounded;

            // head bob while walking
            if (cameraPivot)
            {
                float flat = new Vector2(velocity.x, velocity.z).magnitude;
                if (cc.isGrounded && flat > 0.5f) bobT += Time.deltaTime * bobSpeed * (flat / walkSpeed);
                float b = Mathf.Sin(bobT) * bobAmount * Mathf.Clamp01(flat / walkSpeed);
                cameraPivot.localPosition = pivotRest + new Vector3(Mathf.Cos(bobT * 0.5f) * b * 0.6f, b, 0f);
            }
        }
    }
}
