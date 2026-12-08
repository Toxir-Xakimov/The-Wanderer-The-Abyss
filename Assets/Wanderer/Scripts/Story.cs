using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>
    /// The storyline (StoryLine Wanderer.txt): the year 2303, Earth starving, a crew of three plus you on the Wanderer.
    ///  - Earth's clock: one minute at home is a few days on Earth; near a black hole (any system past the first black
    ///    hole) time runs 100x slower for the crew - one minute there is a year on Earth. Each black hole costs fuel.
    ///  - Resources: only some worlds have them (Verdis crops, Cinder metal, Glacia water); worlds near a black hole
    ///    give three times as much. Every mission done on such a world sends a load into the hold.
    ///  - The crew lives on the ship and shares the food. Emergencies happen in space and aboard; you have seconds to
    ///    help (H) with the right supplies, or that crew member dies.
    ///  - The endings: call Earth from orbit (H). Too late (Earth year 2353 or later) - humanity is gone. Enough
    ///    resources in time - humanity is saved; who of the crew came home decides how it ends.
    /// </summary>
    public class Story : MonoBehaviour
    {
        public const float StartYear = 2303f, Deadline = 2353f;
        public const int Goal = 60;
        const double HomeRate = 0.01 / 60.0, SlowRate = 1.0 / 60.0;   // Earth years per second of play
        public const float HolePassYears = 2f;

        // the crew (owner's round-8 notes): Holfield the pragmatic strategist, Nalton the charismatic catalyst,
        // Winston the quiet craftsman. Their bodies, talk and chemistry live in Crew.cs / CrewMember.cs.
        public static readonly string[] Names = { "Tony Holfield", "Sade Nalton", "Luke Winston" };
        public static readonly string[] Roles = { "commander", "medic", "engineer" };
        public static readonly string[] Perks =
        {
            "while alive, a black hole costs 8 fuel instead of 15",
            "while alive, you get 40 seconds instead of 25 to save someone",
            "while alive, black holes don't damage the hull, and crop missions bring 2 more crops",
        };
        public const int CrewCount = 3;
        public static bool Alive(int i) => i >= 0 && i < GameState.crewAlive.Length && GameState.crewAlive[i];
        public static int CrewLeft { get { int n = 0; for (int i = 0; i < CrewCount; i++) if (Alive(i)) n++; return n; } }
        public static int Resources => GameState.crops + GameState.metal + GameState.water;
        public static bool NearBlackHole => GameState.system != 0;

        // ------------------------------------------------------------------ emergencies
        struct Crisis
        {
            public string what; public int item; public string itemName; public string alt; public Func<bool> canAlt; public Action doAlt;
        }

        static readonly Crisis[] Crises =
        {
            new Crisis { what = "oxygen leak in the crew deck", item = 2, itemName = "an oxygen canister",
                         alt = "share your air (-40 oxygen)", canAlt = () => GameState.o2 > 45f, doAlt = () => GameState.o2 -= 40f },
            new Crisis { what = "badly hurt in a fall in the hold", item = 1, itemName = "a medkit",
                         alt = "use the auto-doc (3 salvage)", canAlt = () => GameState.salvage >= 3, doAlt = () => GameState.salvage -= 3 },
            new Crisis { what = "hull breach next to the bunks", item = -1, itemName = "2 scrap",
                         alt = "seal it with spare parts (4 salvage)", canAlt = () => GameState.salvage >= 4, doAlt = () => GameState.salvage -= 4 },
            new Crisis { what = "fever from an alien spore", item = 1, itemName = "a medkit",
                         alt = "use the auto-doc (3 salvage)", canAlt = () => GameState.salvage >= 3, doAlt = () => GameState.salvage -= 3 },
            new Crisis { what = "starving - the food is gone", item = 0, itemName = "a ration",
                         alt = "give your share (-30 food)", canAlt = () => GameState.food > 32f, doAlt = () => GameState.food -= 30f },
            new Crisis { what = "harness snapped in the black hole - badly hurt", item = 1, itemName = "a medkit",
                         alt = "use the auto-doc (3 salvage)", canAlt = () => GameState.salvage >= 3, doAlt = () => GameState.salvage -= 3 },
        };

        int crisis = -1, victim = -1, rescuer = -1;
        float crisisT, nextCrisis = 300f, starveCool, rescueAt;

        static Story inst;
        public static Story I => inst;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            var go = new GameObject("Story");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<Story>();
            inst.Build();
            SceneManager.sceneLoaded += (s, m) => inst.OnScene(s);
            inst.OnScene(SceneManager.GetActiveScene());
        }

        // ------------------------------------------------------------------ UI
        Text info, alert, page, hint;
        Image screen;
        string[] pages;
        int pageIdx;
        Action after;
        string lastHint;
        float screenOpen;
        public static bool Showing => inst != null && inst.pages != null;

        void Build()
        {
            var canvas = UIKit.MakeCanvas(transform, "StoryCanvas", 95);
            info = UIKit.Label(canvas.transform, "", new Vector2(28f, -60f), new Vector2(1400f, 60f), 17, new Color(0.8f, 0.88f, 0.96f, 0.85f), TextAnchor.UpperLeft);
            Anchor(info.rectTransform, new Vector2(0f, 1f));
            alert = UIKit.Label(canvas.transform, "", new Vector2(0f, -300f), new Vector2(1500f, 90f), 25, new Color(1f, 0.55f, 0.4f), TextAnchor.MiddleCenter);
            Anchor(alert.rectTransform, new Vector2(0.5f, 1f));
            foreach (var t in new[] { info, alert }) { var s = t.gameObject.AddComponent<Shadow>(); s.effectColor = new Color(0, 0, 0, 0.75f); s.effectDistance = new Vector2(1.5f, -1.5f); }

            var full = UIKit.Fill(canvas.transform, "Screen");
            screen = full.gameObject.AddComponent<Image>();
            screen.color = new Color(0.01f, 0.015f, 0.03f, 0.96f);
            screen.raycastTarget = false;
            page = UIKit.Label(full, "", new Vector2(0f, 30f), new Vector2(1100f, 600f), 30, UIKit.Txt, TextAnchor.MiddleCenter);
            page.lineSpacing = 1.25f;
            hint = UIKit.Label(full, "", new Vector2(0f, -400f), new Vector2(900f, 40f), 18, UIKit.Dim, TextAnchor.MiddleCenter);
            full.gameObject.SetActive(false);
        }

        static void Anchor(RectTransform r, Vector2 a) { var p = r.anchoredPosition; r.anchorMin = r.anchorMax = r.pivot = a; r.anchoredPosition = p; }

        /// <summary>Full-screen story pages; any key or click goes on. The game waits underneath.</summary>
        public static void Show(string[] pages, Action after = null, string lastHint = "any key  -  continue")
        {
            if (inst == null) { after?.Invoke(); return; }
            inst.lastHint = lastHint;
            inst.pages = pages; inst.pageIdx = 0; inst.after = after; inst.screenOpen = 0f;
            inst.screen.gameObject.SetActive(true);
            Time.timeScale = 0f;
            inst.ShowPage();
        }

        void ShowPage()
        {
            page.text = pages[pageIdx];
            hint.text = pageIdx < pages.Length - 1 ? "any key  -  continue" : lastHint;
        }

        void PageInput()
        {
            Time.timeScale = 0f;
            screenOpen += Time.unscaledDeltaTime;
            float a = Mathf.Clamp01(screenOpen * 2.5f);
            page.color = new Color(UIKit.Txt.r, UIKit.Txt.g, UIKit.Txt.b, a);
            if (screenOpen < 0.6f) return;
            var kb = Keyboard.current; var ms = Mouse.current;
            bool next = (kb != null && kb.anyKey.wasPressedThisFrame) || (ms != null && ms.leftButton.wasPressedThisFrame);
            if (!next) return;
            pageIdx++; screenOpen = 0f;
            if (pageIdx < pages.Length) { ShowPage(); return; }
            pages = null;
            screen.gameObject.SetActive(false);
            if (!GameMenu.Paused) Time.timeScale = 1f;
            var a2 = after; after = null;
            a2?.Invoke();
        }

        // ------------------------------------------------------------------ scenes
        void OnScene(Scene s)
        {
            crisis = -1;
            if (s.name == "Menu" || s.name == "Intro") return;
            GameState.introPending = false;          // no story pages at the start any more (owner's notes): the film says it
            if (s.name == "Earth" && GameState.system == 0 && GameState.ending == 0 && GameState.earthYear >= Deadline)
                Invoke(nameof(BadEnding), 1.5f);
        }

        static string CrewList()
        {
            var s = "";
            for (int i = 0; i < CrewCount; i++) s += "<size=22><color=#9fd8ff>" + Names[i] + "</color>, " + Roles[i] + " - " + Perks[i] + "</size>\n";
            return s.TrimEnd('\n');
        }

        // ------------------------------------------------------------------ resources
        /// <summary>A mission was done on this world: load what the world has (most have nothing).</summary>
        public static string MissionReward(string world)
        {
            int mult = NearBlackHole ? 3 : 1, n;
            switch (world)
            {
                case "Verdis": n = 3 * mult + (Alive(2) ? 2 : 0); GameState.crops += n; return "   +" + n + " crops";
                case "Cinder": n = 2 * mult; GameState.metal += n; return "   +" + n + " metal";
                case "Glacia": n = 2 * mult; GameState.water += n; return "   +" + n + " water";
            }
            return "";
        }

        /// <summary>What a world has, for the status line.</summary>
        static string WorldHas(string world)
        {
            switch (world)
            {
                case "Verdis": return "crops";
                case "Cinder": return "metal";
                case "Glacia": return "water";
                case "Space": case "Menu": return null;
            }
            return "nothing";
        }

        // ------------------------------------------------------------------ black holes
        /// <summary>The ship came out the other side of a black hole: years lost, fuel burned, the crew shaken.</summary>
        public static void ThroughBlackHole()
        {
            GameState.earthYear += HolePassYears;
            float cost = Alive(0) ? 8f : 15f;
            if (Admin.InfiniteFuel) cost = 0f;
            if (GameState.fuel >= cost) GameState.fuel -= cost;
            else { GameState.fuel = 0f; Survival.Damage(30f, "The black hole tore the ship apart."); }
            if (!Alive(2) && !Admin.Invincible) GameState.hp = Mathf.Max(5f, GameState.hp - 20f);
            Hud.Flash("THROUGH THE BLACK HOLE  -  " + HolePassYears.ToString("0") + " years passed on Earth   -" + cost.ToString("0") + " fuel", 6f);
            if (inst != null) inst.StartCrisis(5);
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            if (pages != null) { PageInput(); return; }
            string scene = SceneManager.GetActiveScene().name;
            bool menu = scene == "Menu" || scene == "Intro";
            info.enabled = !menu;
            if (menu) { alert.text = ""; return; }
            if (GameMenu.Paused) return;
            float dt = Time.deltaTime;

            if (GameState.ending != 2)
            {
                GameState.earthYear += dt * (NearBlackHole ? SlowRate : HomeRate);
                int alive = CrewLeft;
                if (alive > 0 && !Admin.Invincible) GameState.food = Mathf.Max(0f, GameState.food - 0.0035f * alive * dt);   // the crew eats too
            }

            bool inSpace = scene == GameState.SpaceScene;
            bool aboard = inSpace || InteriorController.Inside;

            // emergencies
            if (crisis >= 0) RunCrisis(dt);
            else if (CrewLeft > 0 && GameState.ending == 0)
            {
                starveCool -= dt;
                if (GameState.food < 8f && starveCool <= 0f) { starveCool = 120f; StartCrisis(4); }
                else if (aboard && (nextCrisis -= dt) <= 0f) StartCrisis(UnityEngine.Random.Range(0, 4));
            }

            // calling Earth from orbit
            if (inSpace && crisis < 0 && GameState.system == 0 && GameState.ending == 0 && NearEarth())
            {
                Hud.Prompt("H   Call Earth");
                var kb = Keyboard.current;
                if (kb != null && kb.hKey.wasPressedThisFrame) CallEarth();
            }

            // the status line
            string year = "EARTH YEAR " + GameState.earthYear.ToString("0.0");
            if (GameState.ending == 0 && GameState.earthYear >= Deadline - 10f) year = "<color=#ff8866>" + year + "</color>";
            string crew = "";
            for (int i = 0; i < CrewCount; i++) crew += (Alive(i) ? Names[i].Split(' ')[1] : "<color=#77777799>" + Names[i].Split(' ')[1] + " (dead)</color>") + (i < CrewCount - 1 ? "  " : "");
            string has = WorldHas(scene);
            string line = year + "      RESOURCES " + Resources + " / " + Goal + "  (crops " + GameState.crops + "  metal " + GameState.metal + "  water " + GameState.water + ")      CREW  " + crew;
            if (has != null) line += "\n" + (has == "nothing" ? "This world has no usable resources." : "This world has " + has + ": every mission here sends a load to the hold.");
            if (NearBlackHole) line += "\n<color=#c9a0ff>NEAR A BLACK HOLE  -  time runs 100x slower here: every minute costs a year on Earth</color>";
            info.text = "";                          // no explaining text on screen (owner's notes); the year/crew/resources are in the pause menu
        }

        static bool NearEarth()
        {
            foreach (var p in FindObjectsByType<SpacePlanet>(FindObjectsSortMode.None))
                if (p.sceneName == "Earth" && p.gameObject.activeInHierarchy)
                {
                    var cam = Camera.main;
                    if (cam == null) return false;
                    return (cam.transform.position - p.Centre).magnitude < p.radius * 3f + p.atmosphere;
                }
            return false;
        }

        void StartCrisis(int kind)
        {
            if (crisis >= 0 || CrewLeft == 0 || GameState.ending != 0) return;
            int pick = UnityEngine.Random.Range(0, CrewCount), tries = 0;
            while (!Alive(pick) && tries++ < 8) pick = (pick + 1) % CrewCount;
            if (!Alive(pick)) return;
            victim = pick; crisis = kind;
            crisisT = Alive(1) && victim != 1 ? 40f : 25f;
            // a crew mate may get there first (owner: the crew save each other)
            rescuer = Crew.PickRescuer(victim);
            rescueAt = crisisT - UnityEngine.Random.Range(8f, 15f);
            Crew.CrisisStarted(victim, Crises[kind].what);
            nextCrisis = UnityEngine.Random.Range(300f, 540f);
            var clip = UnityEngine.Resources.Load<AudioClip>("alarm");
            if (clip != null && Camera.main != null) AudioSource.PlayClipAtPoint(clip, Camera.main.transform.position, 0.6f);
        }

        void RunCrisis(float dt)
        {
            var c = Crises[crisis];
            bool hasItem = c.item >= 0 ? GameState.locker[c.item] > 0 : GameState.scrap >= 2;
            bool hasAlt = c.canAlt();
            string how = hasItem ? "H   use " + c.itemName : hasAlt ? "H   " + c.alt : "You have nothing to help with (needs " + c.itemName + " or: " + c.alt + ")";
            crisisT -= dt;
            if (rescuer >= 0 && crisisT <= rescueAt)
            {
                int r = rescuer; rescuer = -1;
                if (Alive(r) && Crew.Aboard(r) && (hasItem || hasAlt) && UnityEngine.Random.value < Crew.RescueChance(r, victim))
                {
                    if (hasItem) { if (c.item >= 0) GameState.locker[c.item]--; else GameState.scrap -= 2; }
                    else c.doAlt();
                    Crew.Rescued(r, victim);
                    Hud.Flash(Names[r] + " saved " + Names[victim].Split(' ')[0] + ".", 4f);
                    crisis = -1; alert.text = "";
                    return;
                }
                Crew.RescueFailed(r, victim);
            }
            alert.text = "CREW EMERGENCY  -  " + Names[victim] + ": " + c.what + "\n<size=21>" + how + "      " + Mathf.CeilToInt(Mathf.Max(0f, crisisT)) + " s</size>";
            var kb = Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame && (hasItem || hasAlt))
            {
                if (hasItem) { if (c.item >= 0) GameState.locker[c.item]--; else GameState.scrap -= 2; }
                else c.doAlt();
                Hud.Flash(Names[victim] + " is safe.", 4f);
                Crew.Rescued(-1, victim);
                crisis = -1; alert.text = "";
                return;
            }
            if (crisisT > 0f) return;
            GameState.crewAlive[victim] = false;
            Crew.Died(victim);
            Hud.Flash(Names[victim] + " died  (" + c.what + ")." + (CrewLeft == 0 ? "   You are the only survivor." : ""), 7f);
            crisis = -1; alert.text = "";
            SaveSystem.Save();
        }

        // ------------------------------------------------------------------ endings
        void CallEarth()
        {
            if (GameState.earthYear >= Deadline) { BadEnding(); return; }
            if (Resources >= Goal) { GoodEnding(); return; }
            Hud.Flash("EARTH:  \"We need " + Goal + " loads - you carry " + Resources + ". We can hold out until " + (int)Deadline + ". Hurry.\"", 8f);
        }

        void BadEnding()
        {
            if (GameState.ending != 0) return;
            GameState.ending = 1;
            int lost = (int)System.Math.Round(GameState.earthYear - StartYear);
            Show(new[]
            {
                "EARTH YEAR " + (int)System.Math.Floor(GameState.earthYear) + "\n\nNo answer on any channel.\nNo lights on the night side. No ships. No voices.",
                "For you, the journey took weeks.\nFor Earth, " + lost + " years went by.\n\nThe food never came. Humanity died out waiting for it.",
                CrewLeft > 0 ? "What is left is a wild, quiet planet - and the " + (CrewLeft + 1) + " of you.\n\nLive. Explore. Survive." : "What is left is a wild, quiet planet - and you, the last human.\n\nLive. Explore. Survive.",
            }, () => SaveSystem.Save());
        }

        void GoodEnding()
        {
            GameState.ending = 2;
            int home = CrewLeft;
            string crewLine = home == CrewCount ? "Everyone came home: " + string.Join(", ", Names) + "."
                : home == 0 ? "You came home alone. The crew gave everything to get you here."
                : "Not everyone came home. " + Lost() + " did not live to see it.";
            Show(new[]
            {
                "EARTH YEAR " + (int)System.Math.Floor(GameState.earthYear) + "\n\nEarth answers. The landing fields are full of people.\n\n" + GameState.crops + " loads of crops, " + GameState.metal + " of metal, " + GameState.water + " of water.",
                "The seeds go into the ground. The metal rebuilds the farms.\nThe harvests come back.\n\nHumanity is saved.",
                crewLine + "\n\nTHE END\n\n<size=22>Wanderer: The Abyss</size>",
            }, lastHint: "any key  -  main menu", after: () => { SaveSystem.Save(); Hud.FadeThen(() => SceneManager.LoadScene("Menu"), 0.4f); });
        }

        static string Lost()
        {
            var l = new System.Collections.Generic.List<string>();
            for (int i = 0; i < CrewCount; i++) if (!Alive(i)) l.Add(Names[i]);
            return string.Join(", ", l);
        }

        // ------------------------------------------------------------------ admin
        public static void AdminResources() { GameState.crops += 10; GameState.metal += 5; GameState.water += 5; }
        public static void AdminYears() { GameState.earthYear += 10f; }
        public static void AdminCrisis() { if (inst != null) { inst.crisis = -1; inst.StartCrisis(UnityEngine.Random.Range(0, 4)); } }
    }
}
