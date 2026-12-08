using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wanderer
{
    /// <summary>
    /// Journeys saved as JSON files (Documents-style save slots like the original's saves/journey_N.json).
    /// A save remembers the world, where you and the ship are, the gauges, what you collected and your upgrades.
    /// </summary>
    public static class SaveSystem
    {
        [Serializable]
        public class SaveData
        {
            public int slot;
            public string scene;
            public string savedAt;
            public float playTime;
            public float px, py, pz, pyaw;            // the astronaut
            public float sx, sy, sz, syaw;            // the ship on a planet
            public float qx, qy, qz, qw, vx, vy, vz;  // the ship in space (rotation + velocity)
            public bool inSpace;
            public int system;
            public float hp, o2, food, fuel, jet, timeOfDay;
            public int scrap, fuelCrystals, salvage;
            public bool coil, coilInstalled, repaired;
            public List<string> taken = new List<string>();
            public List<string> upgrades = new List<string>();
            public List<string> missions = new List<string>();
            public List<string> counts = new List<string>();      // "World:kind=n"
            public int[] locker;
            public double earthYear;
            public int crops, metal, water, ending;
            public bool[] crewAlive;
        }

        public static string Dir
        {
            get
            {
                string d = Path.Combine(Application.persistentDataPath, "saves");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        static string PathFor(int slot) => Path.Combine(Dir, "journey_" + slot + ".json");

        public static List<SaveData> All()
        {
            var list = new List<SaveData>();
            foreach (var f in Directory.GetFiles(Dir, "journey_*.json"))
            {
                try { list.Add(JsonUtility.FromJson<SaveData>(File.ReadAllText(f))); }
                catch (Exception e) { Debug.LogWarning("Unreadable save " + f + ": " + e.Message); }
            }
            list.Sort((a, b) => string.CompareOrdinal(b.savedAt, a.savedAt));     // newest first
            return list;
        }

        public static SaveData Latest() { var l = All(); return l.Count > 0 ? l[0] : null; }

        public static int FreeSlot()
        {
            int n = 1;
            while (File.Exists(PathFor(n))) n++;
            return n;
        }

        public static void Delete(int slot)
        {
            var p = PathFor(slot);
            if (File.Exists(p)) File.Delete(p);
        }

        public static bool CanSave()
        {
            string s = SceneManager.GetActiveScene().name;
            return s != "Menu" && !EntryFX.I.Busy && !Hud.Fading && !Benchmark.Running;   // a benchmark run is not a journey
        }

        /// <summary>Write the current game to its slot (a new slot for a new journey).</summary>
        public static void Save()
        {
            if (!CanSave()) return;
            if (GameState.slot <= 0) GameState.slot = FreeSlot();
            var d = new SaveData
            {
                slot = GameState.slot,
                system = GameState.system,
                scene = SceneManager.GetActiveScene().name,
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                playTime = GameState.playTime,
                hp = GameState.hp, o2 = GameState.o2, food = GameState.food, fuel = GameState.fuel, jet = GameState.jet,
                timeOfDay = GameState.timeOfDay,
                scrap = GameState.scrap, fuelCrystals = GameState.fuelCrystals, salvage = GameState.salvage,
                coil = GameState.coil, coilInstalled = GameState.coilInstalled, repaired = GameState.repaired,
                taken = new List<string>(GameState.taken), upgrades = new List<string>(GameState.upgrades),
                missions = new List<string>(GameState.missions),
                locker = (int[])GameState.locker.Clone(),
                earthYear = GameState.earthYear, crops = GameState.crops, metal = GameState.metal, water = GameState.water,
                ending = GameState.ending, crewAlive = (bool[])GameState.crewAlive.Clone(),
            };
            foreach (var kv in GameState.counts) d.counts.Add(kv.Key + "=" + kv.Value);
            var space = UnityEngine.Object.FindFirstObjectByType<SpaceFlight>();
            if (space != null)
            {
                d.inSpace = true;
                Vector3 tp = space.TruePosition; Quaternion tq = space.TrueRotation;     // true coordinates, even while you walk about inside
                d.sx = tp.x; d.sy = tp.y; d.sz = tp.z;
                d.qx = tq.x; d.qy = tq.y; d.qz = tq.z; d.qw = tq.w;
                var v = space.TrueVelocity; d.vx = v.x; d.vy = v.y; d.vz = v.z;
            }
            else
            {
                var ship = UnityEngine.Object.FindFirstObjectByType<ShipController>();
                if (ship != null) { var p = ship.RestPosition; d.sx = p.x; d.sy = p.y; d.sz = p.z; d.syaw = ship.transform.eulerAngles.y; }
                var a = AstronautController.Current;
                if (a != null && a.isActiveAndEnabled && !InteriorController.Inside)
                { d.px = a.transform.position.x; d.py = a.transform.position.y; d.pz = a.transform.position.z; d.pyaw = a.transform.eulerAngles.y; }
                else if (ship != null) { var p = ship.StandSpot; d.px = p.x; d.py = p.y + 0.1f; d.pz = p.z; d.pyaw = d.syaw + 180f; }   // sitting: you stand up in the cockpit
            }
            File.WriteAllText(PathFor(d.slot), JsonUtility.ToJson(d, true));
            Debug.Log("[Wanderer] saved journey " + d.slot + " (" + d.scene + ")");
        }

        // ------------------------------------------------------------------ loading
        static SaveData pending;

        public static void Load(SaveData d)
        {
            GameState.ResetAll();
            GameState.slot = d.slot;
            GameState.system = d.system;
            GameState.playTime = d.playTime;
            GameState.hp = d.hp; GameState.o2 = d.o2; GameState.food = d.food; GameState.fuel = d.fuel; GameState.jet = d.jet;
            GameState.timeOfDay = d.timeOfDay;
            GameState.scrap = d.scrap; GameState.fuelCrystals = d.fuelCrystals; GameState.salvage = d.salvage;
            GameState.coil = d.coil; GameState.coilInstalled = d.coilInstalled; GameState.repaired = d.repaired;
            GameState.taken = new HashSet<string>(d.taken);
            GameState.upgrades = new HashSet<string>(d.upgrades);
            if (d.missions != null) GameState.missions = new HashSet<string>(d.missions);
            if (d.counts != null)
                foreach (var c in d.counts)
                {
                    int eq = c.LastIndexOf('=');
                    if (eq > 0 && int.TryParse(c.Substring(eq + 1), out int n)) GameState.counts[c.Substring(0, eq)] = n;
                }
            if (d.locker != null && d.locker.Length == 4) GameState.locker = d.locker;
            if (d.earthYear > 2000f) GameState.earthYear = d.earthYear;        // older saves start the clock now
            GameState.crops = d.crops; GameState.metal = d.metal; GameState.water = d.water; GameState.ending = d.ending;
            if (d.crewAlive != null && d.crewAlive.Length >= 3) GameState.crewAlive = new[] { d.crewAlive[0], d.crewAlive[1], d.crewAlive[2] };   // old saves had four
            pending = d;
            SceneManager.sceneLoaded -= Place;
            SceneManager.sceneLoaded += Place;
            Hud.FadeThen(() => SceneManager.LoadScene(d.scene), 0.3f);
        }

        /// <summary>Right after the saved world loads (before its scripts start): put the ship and the astronaut back.</summary>
        static void Place(Scene s, LoadSceneMode m)
        {
            SceneManager.sceneLoaded -= Place;
            var d = pending; pending = null;
            if (d == null || s.name != d.scene) return;
            if (d.inSpace)
            {
                var space = UnityEngine.Object.FindFirstObjectByType<SpaceFlight>();
                if (space == null) return;
                space.transform.SetPositionAndRotation(new Vector3(d.sx, d.sy, d.sz), new Quaternion(d.qx, d.qy, d.qz, d.qw));
                space.Velocity = new Vector3(d.vx, d.vy, d.vz);
                return;
            }
            var ship = UnityEngine.Object.FindFirstObjectByType<ShipController>();
            if (ship != null) ship.transform.SetPositionAndRotation(new Vector3(d.sx, d.sy, d.sz), Quaternion.Euler(0f, d.syaw, 0f));
            var a = UnityEngine.Object.FindFirstObjectByType<AstronautController>();
            if (a != null)
            {
                var cc = a.GetComponent<CharacterController>();
                if (cc) cc.enabled = false;
                a.transform.SetPositionAndRotation(new Vector3(d.px, d.py + 0.3f, d.pz), Quaternion.Euler(0f, d.pyaw, 0f));
                if (cc) cc.enabled = true;
            }
        }

        public static void NewJourney()
        {
            GameState.ResetAll();
            GameState.slot = FreeSlot();
            GameState.introPending = true;
            Hud.FadeThen(() => SceneManager.LoadScene(Application.CanStreamedLevelBeLoaded("Intro") ? "Intro" : "LaunchPad"), 0.3f);
        }
    }
}
