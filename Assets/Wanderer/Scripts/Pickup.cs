using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// Something to collect by walking into it: fruit (food), oxygen crystals, scrap, fuel crystals, the Warp Coil.
    /// Scrap, fuel and the coil have a tall light beam so you can spot them from far away.
    /// </summary>
    public class Pickup : MonoBehaviour
    {
        public string kind;      // food, o2, scrap, fuel, coil
        public string id;        // unique per world, so a collected one stays collected
        public Transform core;
        float baseY, phase;

        void Start()
        {
            if (!string.IsNullOrEmpty(id) && GameState.system != 0) id = "sys" + GameState.system + ":" + id;   // every star system has its own finds
            if (!string.IsNullOrEmpty(id) && GameState.taken.Contains(id)) { gameObject.SetActive(false); return; }
            baseY = core != null ? core.localPosition.y : 0f;
            phase = Random.value * 6f;
        }

        void Update()
        {
            if (core != null)
            {
                core.localRotation = Quaternion.Euler(0f, Time.time * 50f + phase * 30f, 0f);
                core.localPosition = new Vector3(0f, baseY + Mathf.Sin(Time.time * 1.8f + phase) * 0.15f, 0f);
            }
            var a = AstronautController.Current;
            if (a == null || !a.isActiveAndEnabled || GameMenu.Blocked) return;
            Vector3 d = a.transform.position - transform.position;
            if (new Vector2(d.x, d.z).sqrMagnitude < 3f * 3f && Mathf.Abs(d.y) < 3.5f)
            {
                Hud.Prompt("E   " + Label());
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null && kb.eKey.wasPressedThisFrame) Collect();
            }
        }

        public bool Takeable => isActiveAndEnabled && kind != "coil";

        string Label()
        {
            switch (kind)
            {
                case "scrap": return "Salvage the scrap metal";
                case "fuel": return "Break off the fuel crystals";
                case "o2": return "Take the oxygen canisters";
                case "food": return "Take the rations";
                case "cache": return "Open the old lander's supply case";
                case "coil": return "Take the Warp Coil";
                default: return "Pick up";
            }
        }

        /// <summary>Taken: by the player, or by a crew member who carried it back (owner: the crew help bring resources).</summary>
        public void Collect()
        {
            switch (kind)
            {
                case "food": GameState.food = Mathf.Min(100f, GameState.food + 18f); break;
                case "o2": GameState.o2 = Mathf.Min(100f, GameState.o2 + 22f); break;
                case "scrap":
                    GameState.scrap++;
                    if (GameState.repaired) GameState.salvage += 2;
                    break;
                case "fuel": GameState.fuelCrystals++; break;
                case "coil": GameState.coil = true; break;
                case "cache": GameState.salvage += 5; GameState.food = Mathf.Min(100f, GameState.food + 10f); break;
            }
            if (!string.IsNullOrEmpty(id)) GameState.taken.Add(id);
            Missions.Count(kind);
            var src = AstronautController.Current != null ? AstronautController.Current.GetComponent<AudioSource>() : null;
            var clip = Resources.Load<AudioClip>("pickup");
            if (src != null && clip != null) src.PlayOneShot(clip, 0.7f);
            gameObject.SetActive(false);
        }
    }
}
