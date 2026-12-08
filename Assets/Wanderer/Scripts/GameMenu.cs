using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>
    /// The game's shell, like the original: the title screen (Continue, New Journey, Load, Settings, Exit),
    /// the ESC pause menu (Resume, Save, Upgrades, Settings, Main menu, Exit), the saves list, the settings
    /// and the upgrade shop. Also plays the music and keeps the camera's field of view in line with the settings.
    /// </summary>
    public class GameMenu : MonoBehaviour
    {
        public static bool Paused;
        /// <summary>Paused, or the admin panel is open: controls ignore input.</summary>
        public static bool Blocked => Paused || Admin.Open || Story.Showing;
        public static bool InMenu => SceneManager.GetActiveScene().name == "Menu";
        /// <summary>The opening film: no HUD, no pause menu, no admin panel.</summary>
        public static bool InCutscene => SceneManager.GetActiveScene().name == "Intro";
        static GameMenu inst;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            Settings.Load();
            var go = new GameObject("Game menu");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<GameMenu>();
        }

        Canvas canvas;
        GameObject dim, title, pause, settings, saves, upgrades;
        Button contButton, loadButton;
        Transform savesList, upgradesList;
        Text savesNote, salvageText;
        AudioSource music;
        AudioClip musicGround, musicSpace;
        float fpsT, fpsShown; int fpsFrames;
        float autosaveT;

        void Awake()
        {
            UIKit.EnsureEventSystem();
            canvas = UIKit.MakeCanvas(transform, "Menus", 120);
            dim = UIKit.Fill(canvas.transform, "Dim").gameObject;
            dim.AddComponent<Image>().color = new Color(0.01f, 0.02f, 0.05f, 0.62f);
            BuildTitle(); BuildPause(); BuildSettings(); BuildSaves(); BuildUpgrades();

            music = gameObject.AddComponent<AudioSource>();
            music.loop = true; music.spatialBlend = 0f; music.ignoreListenerPause = true;
            musicGround = Resources.Load<AudioClip>("music_ground");
            musicSpace = Resources.Load<AudioClip>("music_space");
            SceneManager.sceneLoaded += (s, m) => OnScene();
            OnScene();
        }

        void OnScene()
        {
            Paused = false; Time.timeScale = 1f; AudioListener.pause = false;
            Settings.ApplyToScene();
            ShowOnly(InMenu ? title : null);
            if (InMenu) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; RefreshTitle(); }
            var clip = InMenu || InCutscene || SceneManager.GetActiveScene().name == GameState.SpaceScene ? musicSpace : musicGround;
            if (music.clip != clip) { music.clip = clip; if (clip != null) music.Play(); }
            autosaveT = 0f;
        }

        void ShowOnly(GameObject panel)
        {
            foreach (var p in new[] { title, pause, settings, saves, upgrades }) p.SetActive(p == panel);
            dim.SetActive(panel != null && panel != title);
        }

        GameObject Panel(string name, float w, float h, string heading)
        {
            var rt = UIKit.Rect(canvas.transform, name, Vector2.zero, new Vector2(w, h));
            rt.gameObject.AddComponent<Image>().color = UIKit.Glass;
            if (heading != null)
            {
                UIKit.Label(rt, heading, new Vector2(0, h * 0.5f - 52), new Vector2(w, 60), 40, UIKit.Acc);
                UIKit.Box(rt, new Vector2(0, h * 0.5f - 92), new Vector2(w * 0.5f, 2), new Color(UIKit.Acc.r, UIKit.Acc.g, UIKit.Acc.b, 0.35f));
            }
            return rt.gameObject;
        }

        // ------------------------------------------------------------------ title screen
        void BuildTitle()
        {
            title = UIKit.Rect(canvas.transform, "Title", Vector2.zero, new Vector2(1920, 1080)).gameObject;
            var col = UIKit.Rect(title.transform, "Column", new Vector2(480, -20), new Vector2(620, 860));
            col.gameObject.AddComponent<Image>().color = new Color(0.03f, 0.05f, 0.09f, 0.72f);
            UIKit.Label(col, "WANDERER", new Vector2(0, 300), new Vector2(620, 110), 92, UIKit.Acc);
            UIKit.Label(col, "T H E     A B Y S S", new Vector2(0, 220), new Vector2(620, 40), 30, UIKit.Gold);
            UIKit.Box(col, new Vector2(0, 175), new Vector2(430, 2), new Color(UIKit.Acc.r, UIKit.Acc.g, UIKit.Acc.b, 0.4f));
            contButton = UIKit.Button(col, "CONTINUE", new Vector2(0, 100), new Vector2(430, 62), () => { var l = SaveSystem.Latest(); if (l != null) SaveSystem.Load(l); });
            UIKit.Button(col, "NEW JOURNEY", new Vector2(0, 25), new Vector2(430, 62), SaveSystem.NewJourney);
            loadButton = UIKit.Button(col, "LOAD / MANAGE SAVES", new Vector2(0, -50), new Vector2(430, 62), OpenSaves);
            UIKit.Button(col, "SETTINGS", new Vector2(0, -125), new Vector2(430, 62), () => ShowOnly(settings));
            UIKit.Button(col, "EXIT TO DESKTOP", new Vector2(0, -200), new Vector2(430, 62), Quit);
            UIKit.Label(col, "ENTER  new journey      C  continue", new Vector2(0, -350), new Vector2(620, 30), 17, UIKit.Dim);
        }

        void RefreshTitle()
        {
            bool any = SaveSystem.Latest() != null;
            contButton.interactable = any; loadButton.interactable = any;
        }

        // ------------------------------------------------------------------ pause
        void BuildPause()
        {
            pause = Panel("Pause", 560, 760, "PAUSED");
            var t = pause.transform;
            UIKit.Button(t, "RESUME", new Vector2(0, 200), new Vector2(420, 58), Resume);
            UIKit.Button(t, "SAVE GAME", new Vector2(0, 130), new Vector2(420, 58), () => { SaveSystem.Save(); Resume(); });
            UIKit.Button(t, "UPGRADES", new Vector2(0, 60), new Vector2(420, 58), OpenUpgrades);
            UIKit.Button(t, "SETTINGS", new Vector2(0, -10), new Vector2(420, 58), () => ShowOnly(settings));
            UIKit.Button(t, "MAIN MENU", new Vector2(0, -80), new Vector2(420, 58), () => { Resume(); SceneManager.LoadScene("Menu"); });
            UIKit.Button(t, "ADMIN PANEL  (F1)", new Vector2(0, -150), new Vector2(420, 58), () => { Resume(); Admin.Show(); });
            UIKit.Button(t, "EXIT TO DESKTOP", new Vector2(0, -220), new Vector2(420, 58), Quit);
            UIKit.Label(t, "Main menu and exit do not save - use SAVE GAME first.\nThe game also saves itself every few minutes and after landing.",
                        new Vector2(0, -305), new Vector2(500, 70), 16, UIKit.Dim);
        }

        /// <summary>U: straight to the upgrades screen (pausing the game).</summary>
        public static void OpenUpgradesNow()
        {
            if (inst == null || InMenu) return;
            if (!Paused) inst.DoPause();
            inst.OpenUpgrades();
        }

        public static void TogglePause()
        {
            if (inst == null || InMenu) return;
            if (Paused) inst.Resume(); else inst.DoPause();
        }

        void DoPause()
        {
            Paused = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            ShowOnly(pause);
        }

        void Resume()
        {
            Paused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            ShowOnly(InMenu ? title : null);
            if (!InMenu) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        }

        void Back() { ShowOnly(InMenu ? title : pause); if (InMenu) RefreshTitle(); }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ settings
        void BuildSettings()
        {
            settings = Panel("Settings", 980, 900, "SETTINGS");
            var t = settings.transform;
            float y = 300;
            UIKit.Label(t, "AUDIO", new Vector2(-380, y), new Vector2(200, 30), 18, UIKit.Gold, TextAnchor.MiddleLeft); y -= 46;
            UIKit.Slider(t, "Master volume", new Vector2(0, y), 0f, 1f, Settings.Master, v => Mathf.RoundToInt(v * 100) + "%", v => { Settings.Master = v; Settings.Save(); }); y -= 50;
            UIKit.Slider(t, "Music", new Vector2(0, y), 0f, 1f, Settings.Music, v => Mathf.RoundToInt(v * 100) + "%", v => { Settings.Music = v; Settings.Save(); }); y -= 70;
            UIKit.Label(t, "CONTROLS", new Vector2(-380, y), new Vector2(200, 30), 18, UIKit.Gold, TextAnchor.MiddleLeft); y -= 46;
            UIKit.Slider(t, "Mouse sensitivity", new Vector2(0, y), 0.3f, 2.5f, Settings.Sens, v => v.ToString("0.00"), v => { Settings.Sens = v; Settings.Save(); }); y -= 50;
            UIKit.Slider(t, "Field of view", new Vector2(0, y), 60f, 100f, Settings.Fov, v => Mathf.RoundToInt(v).ToString(), v => { Settings.Fov = Mathf.Round(v); Settings.Save(); }); y -= 70;
            UIKit.Label(t, "GRAPHICS", new Vector2(-380, y), new Vector2(200, 30), 18, UIKit.Gold, TextAnchor.MiddleLeft); y -= 46;
            UIKit.OptionRow(t, "Quality", new Vector2(0, y), new[] { ("low", "Low"), ("medium", "Medium"), ("high", "High") },
                            () => Settings.Quality, v => { Settings.Quality = v; Settings.Save(); }, 130); y -= 50;
            UIKit.OptionRow(t, "FPS limit", new Vector2(0, y), new[] { (30, "30"), (60, "60"), (120, "120"), (144, "144"), (0, "Max") },
                            () => Settings.FpsLimit, v => { Settings.FpsLimit = v; Settings.Save(); }, 80); y -= 50;
            var onoff = new[] { (false, "Off"), (true, "On") };
            UIKit.OptionRow(t, "Fullscreen", new Vector2(0, y), onoff, () => Settings.Fullscreen, v => { Settings.Fullscreen = v; Settings.Save(); }, 90); y -= 50;
            UIKit.OptionRow(t, "VSync", new Vector2(0, y), onoff, () => Settings.VSync, v => { Settings.VSync = v; Settings.Save(); }, 90); y -= 50;
            UIKit.OptionRow(t, "FPS counter", new Vector2(0, y), onoff, () => Settings.ShowFps, v => { Settings.ShowFps = v; Settings.Save(); }, 90); y -= 50;
            UIKit.OptionRow(t, "Glow", new Vector2(0, y), onoff, () => Settings.Glow, v => { Settings.Glow = v; Settings.Save(); }, 90);
            UIKit.Button(t, "DONE", new Vector2(360, -400), new Vector2(180, 52), Back);
            UIKit.Label(t, "Changes are saved automatically.", new Vector2(-200, -400), new Vector2(500, 40), 16, UIKit.Dim, TextAnchor.MiddleLeft);
        }

        // ------------------------------------------------------------------ saves
        void BuildSaves()
        {
            saves = Panel("Saves", 980, 820, "SAVED JOURNEYS");
            savesList = UIKit.Rect(saves.transform, "List", new Vector2(0, 20), new Vector2(900, 560));
            savesNote = UIKit.Label(saves.transform, "", new Vector2(-150, -360), new Vector2(560, 40), 16, UIKit.Dim, TextAnchor.MiddleLeft);
            UIKit.Button(saves.transform, "BACK", new Vector2(360, -360), new Vector2(180, 52), Back);
        }

        static string PlanetName(string scene)
        {
            switch (scene) { case "KeplerAsh": return "Kepler-Ash"; case "LaunchPad": return "Earth launch pad"; case "Space": return "in space"; default: return scene; }
        }

        void OpenSaves()
        {
            foreach (Transform c in savesList) Destroy(c.gameObject);
            var all = SaveSystem.All();
            float y = 240;
            foreach (var d in all)
            {
                if (y < -260) break;
                var row = UIKit.Rect(savesList, "Save " + d.slot, new Vector2(0, y), new Vector2(900, 64));
                row.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.04f);
                int mins = Mathf.FloorToInt(d.playTime / 60f);
                UIKit.Label(row, "JOURNEY " + d.slot, new Vector2(-330, 10), new Vector2(220, 30), 22, UIKit.Txt, TextAnchor.MiddleLeft);
                UIKit.Label(row, PlanetName(d.scene) + "   -   " + d.savedAt + "   -   " + mins + " min", new Vector2(-170, -16), new Vector2(540, 26), 15, UIKit.Dim, TextAnchor.MiddleLeft);
                var save = d;
                UIKit.Button(row, "LOAD", new Vector2(250, 0), new Vector2(130, 46), () => { ShowOnly(null); SaveSystem.Load(save); }, 18);
                Button del = null;
                del = UIKit.Button(row, "DELETE", new Vector2(390, 0), new Vector2(130, 46), () =>
                {
                    if (UIKit.SetConfirm(del)) { SaveSystem.Delete(save.slot); OpenSaves(); }
                }, 18);
                y -= 76;
            }
            savesNote.text = all.Count == 0 ? "No saved journeys yet." : "DELETE asks again before removing a save for good.";
            ShowOnly(saves);
        }

        // ------------------------------------------------------------------ upgrades
        public static readonly (string key, string name, string desc, int cost)[] Upgrades =
        {
            ("tank", "Extended Fuel Tanks", "The ship uses 35% less fuel", 12),
            ("jetpack", "Jetpack", "Jump, then hold SPACE in the air to fly", 15),
            ("armor", "Suit Armour", "Take 35% less damage", 14),
            ("o2tank", "Oxygen Recycler", "Oxygen lasts twice as long", 10),
        };

        void BuildUpgrades()
        {
            upgrades = Panel("Upgrades", 980, 760, "UPGRADES");
            salvageText = UIKit.Label(upgrades.transform, "", new Vector2(0, 250), new Vector2(900, 30), 20, UIKit.Gold);
            upgradesList = UIKit.Rect(upgrades.transform, "List", new Vector2(0, -20), new Vector2(900, 460));
            UIKit.Label(upgrades.transform, "Salvage comes from scrap you find after the ship is repaired.", new Vector2(-150, -320), new Vector2(560, 40), 16, UIKit.Dim, TextAnchor.MiddleLeft);
            UIKit.Button(upgrades.transform, "BACK", new Vector2(360, -320), new Vector2(180, 52), Back);
        }

        void OpenUpgrades()
        {
            foreach (Transform c in upgradesList) Destroy(c.gameObject);
            salvageText.text = "SALVAGE  " + GameState.salvage;
            float y = 170;
            foreach (var u in Upgrades)
            {
                var row = UIKit.Rect(upgradesList, u.key, new Vector2(0, y), new Vector2(900, 84));
                row.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.04f);
                UIKit.Label(row, u.name, new Vector2(-250, 14), new Vector2(380, 30), 23, UIKit.Txt, TextAnchor.MiddleLeft);
                UIKit.Label(row, u.desc, new Vector2(-170, -18), new Vector2(540, 26), 16, UIKit.Dim, TextAnchor.MiddleLeft);
                bool owned = GameState.upgrades.Contains(u.key);
                var key = u.key; int cost = u.cost;
                var b = UIKit.Button(row, owned ? "INSTALLED" : "BUY  " + cost, new Vector2(340, 0), new Vector2(180, 52), () =>
                {
                    if (GameState.upgrades.Contains(key) || GameState.salvage < cost) return;
                    GameState.salvage -= cost;
                    GameState.upgrades.Add(key);
                    OpenUpgrades();
                }, 19);
                b.interactable = !owned && GameState.salvage >= cost;
                y -= 100;
            }
            ShowOnly(upgrades);
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && !Story.Showing && !InCutscene)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    if (InMenu) { if (!title.activeSelf) Back(); }
                    else if (pause.activeSelf || !Paused) TogglePause();
                    else Back();
                }
                if (InMenu && title.activeSelf)
                {
                    if (kb.enterKey.wasPressedThisFrame) SaveSystem.NewJourney();
                    if (kb.cKey.wasPressedThisFrame && contButton.interactable) { var l = SaveSystem.Latest(); if (l != null) SaveSystem.Load(l); }
                }
            }
            if (!Paused && !InMenu) GameState.playTime += Time.unscaledDeltaTime;

            // autosave every 3 minutes while on foot on a planet
            if (!Paused && !InMenu && !InCutscene && SceneManager.GetActiveScene().name != GameState.SpaceScene)
            {
                autosaveT += Time.unscaledDeltaTime;
                var a = AstronautController.Current;
                if (autosaveT > 180f && a != null && a.isActiveAndEnabled && a.Grounded && SaveSystem.CanSave()) { autosaveT = 0f; SaveSystem.Save(); }
            }

            if (music != null) music.volume = Settings.Music * 0.45f;

            // field of view from the settings (first-person view a little wider than the chase cameras)
            var cam = Camera.main;
            if (cam != null && cam.targetTexture == null) cam.fieldOfView = cam.name == "Head" ? Settings.Fov : Settings.Fov - 8f;

            fpsFrames++; fpsT += Time.unscaledDeltaTime;
            if (fpsT >= 0.5f) { fpsShown = fpsFrames / fpsT; fpsFrames = 0; fpsT = 0f; }
        }

        /// <summary>Called after a landing: a save point.</summary>
        public static void Autosave() { if (inst != null) inst.autosaveT = 175f; }

        void OnGUI()
        {
            if (!Settings.ShowFps) return;
            var st = new GUIStyle(GUI.skin.label) { fontSize = 14 };
            st.normal.textColor = new Color(0.8f, 1f, 0.8f, 0.8f);
            GUI.Label(new Rect(10, 8, 120, 24), Mathf.RoundToInt(fpsShown) + " FPS", st);
        }
    }
}
