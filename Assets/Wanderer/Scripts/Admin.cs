using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Wanderer
{
    /// <summary>
    /// The original's admin panel (F1): switches that stay on (invincible, infinite fuel) and quick buttons
    /// (8 scrap, Warp Coil, fill everything, day / night, go to any planet).
    /// </summary>
    public class Admin : MonoBehaviour
    {
        public static bool Invincible, InfiniteFuel;
        static Admin inst;
        bool open;
        CursorLockMode prevLock;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            var go = new GameObject("Admin");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<Admin>();
            Invincible = PlayerPrefs.GetInt("adm_invincible", 0) == 1;
            InfiniteFuel = PlayerPrefs.GetInt("adm_fuel", 0) == 1;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || !kb.f1Key.wasPressedThisFrame) return;
            open = !open;
            if (open) { prevLock = Cursor.lockState; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            else { Cursor.lockState = prevLock; Cursor.visible = prevLock != CursorLockMode.Locked; }
        }

        static readonly string[] Worlds = { "KeplerAsh", "Verdis", "Cinder", "Glacia", "Umbra", "Earth" };

        void OnGUI()
        {
            if (InfiniteFuel) GameState.fuel = 100f;
            string on = (Invincible ? "INVINCIBLE  " : "") + (InfiniteFuel ? "INFINITE FUEL" : "");
            if (on.Length > 0)
            {
                var st = new GUIStyle(GUI.skin.label) { fontSize = 13 };
                st.normal.textColor = new Color(1f, 0.85f, 0.4f, 0.8f);
                GUI.Label(new Rect(12, Screen.height - 26, 400, 22), "ADMIN: " + on, st);
            }
            if (!open) return;
            float s = Screen.height / 1080f * 1.2f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
            GUILayout.BeginArea(new Rect(30, 30, 330, 640), "ADMIN PANEL  (F1)", GUI.skin.window);
            bool g = GUILayout.Toggle(Invincible, " Invincible (no damage, health, oxygen and food always full)");
            bool f = GUILayout.Toggle(InfiniteFuel, " Infinite fuel");
            if (g != Invincible) { Invincible = g; PlayerPrefs.SetInt("adm_invincible", g ? 1 : 0); }
            if (f != InfiniteFuel) { InfiniteFuel = f; PlayerPrefs.SetInt("adm_fuel", f ? 1 : 0); }
            GUILayout.Space(8);
            if (GUILayout.Button("8 scrap (repair the ship)")) GameState.scrap = Mathf.Max(GameState.scrap, GameState.ScrapNeeded);
            if (GUILayout.Button("Warp Coil")) GameState.coil = true;
            if (GUILayout.Button("+3 fuel crystals")) GameState.fuelCrystals += 3;
            if (GUILayout.Button("Fill everything")) { GameState.hp = GameState.o2 = GameState.food = GameState.fuel = 100f; }
            GUILayout.BeginHorizontal();
            var cyc = FindFirstObjectByType<DayNightCycle>();
            if (GUILayout.Button("Day") && cyc != null) cyc.timeOfDay = 0.4f;
            if (GUILayout.Button("Night") && cyc != null) cyc.timeOfDay = 0.95f;
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
            GUILayout.Label("Go to planet (lands at the ship):");
            foreach (var w in Worlds)
                if (GUILayout.Button(w))
                {
                    GameState.arriving = false;
                    if (w == "KeplerAsh") GameState.repaired = true;
                    open = false; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
                    SceneManager.LoadScene(w);
                }
            if (GUILayout.Button("Space (above Kepler-Ash)")) { open = false; SceneManager.LoadScene(GameState.SpaceScene); }
            GUILayout.EndArea();
        }
    }
}
