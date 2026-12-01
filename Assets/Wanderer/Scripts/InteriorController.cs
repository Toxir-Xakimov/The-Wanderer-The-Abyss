using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// Inside the ship (the original's layout): COCKPIT at the front (take the controls), CREW DECK with the luggage
    /// lockers, bunks (sleep until morning) and the planet hologram, the AIRLOCK on the left (go outside),
    /// the ENGINE ROOM with the MAIN and POWER thruster switches, and the GARAGE at the back with the rover.
    /// </summary>
    public class InteriorController : MonoBehaviour
    {
        public static InteriorController I;
        public static bool Inside;

        public ShipController ship;
        public AstronautController pilot;
        public RoverController rover;
        public Transform airlockSpawn, seatSpawn, garageSpawn;
        public Transform[] lockerDoors;
        public Transform mainLever, powerLever;
        public Renderer mainLamp, powerLamp;
        public Material lampOn, lampOff;
        public Transform holo;
        public GameObject garageRover;
        public Camera noseCam;

        Interactable[] things;
        bool lockersOpen;
        float lockerAngle;

        void Awake() { I = this; Inside = false; }
        void OnDestroy() { if (I == this) { I = null; Inside = false; } }

        void Start()
        {
            things = GetComponentsInChildren<Interactable>(true);
            if (noseCam != null) noseCam.enabled = false;
            Refresh();
        }

        public bool RoverParked => garageRover != null && garageRover.activeSelf;

        // ------------------------------------------------------------------ getting in and out
        void Put(Transform spawn)
        {
            pilot.gameObject.SetActive(true);
            var cc = pilot.GetComponent<CharacterController>();
            cc.enabled = false;
            pilot.transform.position = spawn.position;
            cc.enabled = true;
            pilot.Face(spawn.eulerAngles.y);
            SetInside(true);
        }

        void SetInside(bool on)
        {
            Inside = on;
            AstronautController.indoors = on;
            if (noseCam != null) noseCam.enabled = on;
            var dust = pilot != null ? pilot.transform.Find("Dust") : null;
            if (dust != null) dust.gameObject.SetActive(!on);
            Refresh();
        }

        /// <summary>From outside, through the airlock.</summary>
        public void EnterFromAirlock() { ShipController.LoadCargo(); Hud.FadeThen(() => Put(airlockSpawn)); }

        /// <summary>Leaving the pilot seat.</summary>
        public void EnterAtSeat() { Hud.FadeThen(() => { Put(seatSpawn); }); }

        /// <summary>Parked the rover: you climb out in the garage.</summary>
        public void EnterGarage() { Hud.FadeThen(() => { if (garageRover) garageRover.SetActive(true); Put(garageSpawn); }); }

        void Use(Interactable it)
        {
            switch (it.kind)
            {
                case "seat":
                    Hud.FadeThen(() => { SetInside(false); ship.TakeControls(); });
                    break;
                case "airlock":
                    Hud.FadeThen(() => { SetInside(false); ship.PlacePilotOutside(); });
                    break;
                case "bunk":
                    Hud.FadeThen(() =>
                    {
                        var cyc = FindFirstObjectByType<DayNightCycle>();
                        if (cyc != null) { cyc.timeOfDay = 0.27f; GameState.timeOfDay = 0.27f; }   // morning
                        GameState.hp = 100f;
                        GameState.food = Mathf.Max(0f, GameState.food - 12f);
                    }, 1.2f);
                    break;
                case "locker":
                    lockersOpen = !lockersOpen;
                    break;
                case "main":
                    ship.mainThrusters = !ship.mainThrusters;
                    Refresh();
                    break;
                case "power":
                    ship.powerThrusters = !ship.powerThrusters;
                    Refresh();
                    break;
                case "rover":
                    if (!RoverParked || rover == null) break;
                    Hud.FadeThen(() => { SetInside(false); garageRover.SetActive(false); rover.Deploy(); });
                    break;
            }
        }

        string Label(Interactable it)
        {
            switch (it.kind)
            {
                case "main": return "Main thrusters: " + (ship.mainThrusters ? "ON" : "OFF");
                case "power": return "Power thrusters: " + (ship.powerThrusters ? "ON" : "OFF");
                case "locker":
                    if (!lockersOpen) return "Open the luggage";
                    var L = GameState.locker;
                    return "1 Ration +30 food (" + L[0] + ")    2 Medkit +40 health (" + L[1] + ")    3 Oxygen +50 (" + L[2] + ")    4 Fuel cell +15 (" + L[3] + ")      E  close";
                case "rover": return RoverParked ? it.label : null;
                default: return it.label;
            }
        }

        void Refresh()
        {
            if (ship == null) return;
            if (mainLever) mainLever.localRotation = Quaternion.Euler(0f, 0f, ship.mainThrusters ? -38f : 38f);
            if (powerLever) powerLever.localRotation = Quaternion.Euler(0f, 0f, ship.powerThrusters ? -38f : 38f);
            if (mainLamp) mainLamp.sharedMaterial = ship.mainThrusters ? lampOn : lampOff;
            if (powerLamp) powerLamp.sharedMaterial = ship.powerThrusters ? lampOn : lampOff;
        }

        void Update()
        {
            if (holo != null) holo.Rotate(0f, 25f * Time.deltaTime, 0f, Space.World);
            lockerAngle = Mathf.Lerp(lockerAngle, lockersOpen ? -105f : 0f, Time.deltaTime * 6f);
            if (lockerDoors != null) foreach (var d in lockerDoors) if (d) d.localRotation = Quaternion.Euler(0f, lockerAngle, 0f);

            if (!Inside || pilot == null || !pilot.isActiveAndEnabled || Hud.Fading || GameMenu.Blocked) return;

            // what can I use from here?
            var head = pilot.cameraPivot != null ? pilot.cameraPivot : pilot.transform;
            Interactable best = null; float bd = 99f;
            foreach (var it in things)
            {
                if (it == null || !it.gameObject.activeInHierarchy) continue;
                Vector3 to = it.transform.position - head.position;
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                float d = flat.magnitude;
                if (d > it.reach || Mathf.Abs(to.y) > 2.2f) continue;
                float facing = flat.sqrMagnitude > 0.01f ? Vector3.Dot(flat.normalized, Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized) : 1f;
                if (facing < 0.25f) continue;
                float score = d - facing;
                if (score < bd) { bd = score; best = it; }
            }
            if (best == null) return;
            string label = Label(best);
            if (string.IsNullOrEmpty(label)) return;
            Hud.Prompt("E   " + label);
            var kb = Keyboard.current;
            if (kb != null && kb.eKey.wasPressedThisFrame) Use(best);
            if (kb != null && best.kind == "locker" && lockersOpen)
            {
                int take = kb.digit1Key.wasPressedThisFrame ? 0 : kb.digit2Key.wasPressedThisFrame ? 1 : kb.digit3Key.wasPressedThisFrame ? 2 : kb.digit4Key.wasPressedThisFrame ? 3 : -1;
                if (take >= 0 && GameState.locker[take] > 0)
                {
                    GameState.locker[take]--;
                    if (take == 0) GameState.food = Mathf.Min(100f, GameState.food + 30f);
                    if (take == 1) GameState.hp = Mathf.Min(100f, GameState.hp + 40f);
                    if (take == 2) GameState.o2 = Mathf.Min(100f, GameState.o2 + 50f);
                    if (take == 3) GameState.fuel = Mathf.Min(100f, GameState.fuel + 15f);
                }
            }
        }
    }
}
