using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>
    /// The original's admin panel (F1): switches that stay on (invincible, infinite fuel, infinite jetpack) and
    /// quick buttons (scrap, Warp Coil, salvage, upgrades, fill everything, day / night, go to any planet).
    /// Built with the same UI as the menus so it can be clicked while the game runs.
    /// </summary>
    public class Admin : MonoBehaviour
    {
        public static bool Invincible, InfiniteFuel, InfiniteJet;
        static Admin inst;
        bool open;
        CursorLockMode prevLock;
        /// <summary>The panel is up: the game ignores the mouse and keys so its buttons can be clicked.</summary>
        public static bool Open => inst != null && inst.open;
        /// <summary>Open the panel (the pause menu's ADMIN PANEL button).</summary>
        public static void Show() { if (inst != null && !inst.open) inst.SetOpen(true); }

        Canvas canvas;
        GameObject panel;
        Text status;
        Button bInv, bFuel, bJet;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            Invincible = PlayerPrefs.GetInt("adm_invincible", 0) == 1;
            InfiniteFuel = PlayerPrefs.GetInt("adm_fuel", 0) == 1;
            InfiniteJet = PlayerPrefs.GetInt("adm_jet", 0) == 1;
            var go = new GameObject("Admin");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<Admin>();
        }

        static readonly (string scene, string label)[] Worlds =
            { ("KeplerAsh", "Kepler-Ash"), ("Verdis", "Verdis"), ("Cinder", "Cinder"), ("Glacia", "Glacia"), ("Umbra", "Umbra"), ("Earth", "Earth") };

        void Awake()
        {
            UIKit.EnsureEventSystem();
            canvas = UIKit.MakeCanvas(transform, "Admin canvas", 95);
            status = UIKit.Label(canvas.transform, "", new Vector2(420, 18), new Vector2(800, 26), 15, new Color(1f, 0.85f, 0.4f, 0.85f), TextAnchor.MiddleLeft, new Vector2(0f, 0f));

            var rt = UIKit.Rect(canvas.transform, "Admin panel", new Vector2(250, -470), new Vector2(440, 880), new Vector2(0f, 1f));
            rt.gameObject.AddComponent<Image>().color = UIKit.Glass;
            panel = rt.gameObject;
            float y = 405;
            UIKit.Label(rt, "ADMIN PANEL  (F1)", new Vector2(0, y), new Vector2(420, 40), 24, UIKit.Acc); y -= 52;
            bInv = UIKit.Button(rt, "", new Vector2(0, y), new Vector2(400, 40), () => { Invincible = !Invincible; PlayerPrefs.SetInt("adm_invincible", Invincible ? 1 : 0); Refresh(); }, 17); y -= 46;
            bFuel = UIKit.Button(rt, "", new Vector2(0, y), new Vector2(400, 40), () => { InfiniteFuel = !InfiniteFuel; PlayerPrefs.SetInt("adm_fuel", InfiniteFuel ? 1 : 0); Refresh(); }, 17); y -= 46;
            bJet = UIKit.Button(rt, "", new Vector2(0, y), new Vector2(400, 40), () => { InfiniteJet = !InfiniteJet; PlayerPrefs.SetInt("adm_jet", InfiniteJet ? 1 : 0); Refresh(); }, 17); y -= 58;

            UIKit.Button(rt, "8 scrap", new Vector2(-102, y), new Vector2(196, 40), () => GameState.scrap = Mathf.Max(GameState.scrap, GameState.ScrapNeeded), 17);
            UIKit.Button(rt, "Warp Coil", new Vector2(102, y), new Vector2(196, 40), () => GameState.coil = true, 17); y -= 46;
            UIKit.Button(rt, "+100 salvage", new Vector2(-102, y), new Vector2(196, 40), () => GameState.salvage += 100, 17);
            UIKit.Button(rt, "All upgrades", new Vector2(102, y), new Vector2(196, 40), () =>
            {
                foreach (var u in GameMenu.Upgrades) if (!GameState.upgrades.Contains(u.key)) GameState.upgrades.Add(u.key);
            }, 17); y -= 46;
            UIKit.Button(rt, "+3 fuel crystals", new Vector2(-102, y), new Vector2(196, 40), () => GameState.fuelCrystals += 3, 17);
            UIKit.Button(rt, "Fill everything", new Vector2(102, y), new Vector2(196, 40), () => { GameState.hp = GameState.o2 = GameState.food = GameState.fuel = GameState.jet = 100f; }, 17); y -= 46;
            UIKit.Button(rt, "+20 resources", new Vector2(-102, y), new Vector2(196, 40), Story.AdminResources, 17);
            UIKit.Button(rt, "+10 Earth years", new Vector2(102, y), new Vector2(196, 40), Story.AdminYears, 17); y -= 46;
            UIKit.Button(rt, "Crew emergency", new Vector2(-102, y), new Vector2(196, 40), Story.AdminCrisis, 17);
            UIKit.Button(rt, "Revive crew", new Vector2(102, y), new Vector2(196, 40), () => GameState.crewAlive = new[] { true, true, true }, 17); y -= 46;
            UIKit.Button(rt, "Day", new Vector2(-102, y), new Vector2(196, 40), () => { var c = FindFirstObjectByType<DayNightCycle>(); if (c != null) c.timeOfDay = 0.4f; }, 17);
            UIKit.Button(rt, "Night", new Vector2(102, y), new Vector2(196, 40), () => { var c = FindFirstObjectByType<DayNightCycle>(); if (c != null) c.timeOfDay = 0.95f; }, 17); y -= 58;

            UIKit.Label(rt, "Go to planet (lands at the ship)", new Vector2(0, y), new Vector2(420, 30), 17, UIKit.Dim); y -= 40;
            for (int i = 0; i < Worlds.Length; i++)
            {
                var w = Worlds[i];
                UIKit.Button(rt, w.label, new Vector2(i % 2 == 0 ? -102 : 102, y), new Vector2(196, 40), () => Go(w.scene), 17);
                if (i % 2 == 1) y -= 46;
            }
            UIKit.Button(rt, "Space (above Kepler-Ash)", new Vector2(0, y), new Vector2(400, 40), () => Go(GameState.SpaceScene), 17);
            panel.SetActive(false);
            Refresh();
        }

        void Refresh()
        {
            UIKit.SetText(bInv, "Invincible:  " + (Invincible ? "ON" : "off"));
            UIKit.SetText(bFuel, "Infinite fuel:  " + (InfiniteFuel ? "ON" : "off"));
            UIKit.SetText(bJet, "Infinite jetpack:  " + (InfiniteJet ? "ON" : "off"));
        }

        void Go(string scene)
        {
            GameState.arriving = false;
            if (scene == "KeplerAsh") GameState.repaired = true;
            open = false; panel.SetActive(false);
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            SceneManager.LoadScene(scene);
        }

        void SetOpen(bool v)
        {
            open = v;
            panel.SetActive(v);
            if (v) { prevLock = Cursor.lockState; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            else { Cursor.lockState = prevLock; Cursor.visible = prevLock != CursorLockMode.Locked; }
        }

        int statusFlags = -1;

        void Update()
        {
            if (InfiniteFuel) GameState.fuel = 100f;
            if (InfiniteJet) GameState.jet = 100f;
            // the status line only changes when a cheat or the menu toggles, so it is rebuilt only then
            int flags = (Invincible ? 1 : 0) | (InfiniteFuel ? 2 : 0) | (InfiniteJet ? 4 : 0) | (GameMenu.InMenu ? 8 : 0);
            if (flags != statusFlags)
            {
                statusFlags = flags;
                string on = (Invincible ? "INVINCIBLE   " : "") + (InfiniteFuel ? "INFINITE FUEL   " : "") + (InfiniteJet ? "INFINITE JETPACK" : "");
                status.text = on.Length > 0 && !GameMenu.InMenu ? "ADMIN:  " + on : "";
            }

            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame && !GameMenu.InMenu && !GameMenu.InCutscene) SetOpen(!open);
            if (open && GameMenu.InMenu) SetOpen(false);
            if (open && Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            // keyboard shortcuts while the panel is open (also used by the automated play-tests)
            if (open && kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) Go("Earth");
                if (kb.digit2Key.wasPressedThisFrame) { var c = FindFirstObjectByType<DayNightCycle>(); if (c != null) c.timeOfDay = 0.4f; }
                if (kb.digit3Key.wasPressedThisFrame) { var c = FindFirstObjectByType<DayNightCycle>(); if (c != null) c.timeOfDay = 0.95f; }
                if (kb.digit4Key.wasPressedThisFrame) Story.AdminYears();
            }
        }
    }
}
