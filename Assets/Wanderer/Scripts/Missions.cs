using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wanderer
{
    /// <summary>
    /// Five missions on every world, one at a time, shown at the top left with how far away the goal is and which
    /// way to go. Kinds: reach a place, collect things, read scratched stones, repair the ship, find the Warp Coil.
    /// Each one pays out salvage (for upgrades) and a little fuel.
    /// </summary>
    public class Missions : MonoBehaviour
    {
        struct M
        {
            public string kind, arg, text; public int n, reward;
            public M(string kind, string arg, int n, string text, int reward) { this.kind = kind; this.arg = arg; this.n = n; this.text = text; this.reward = reward; }
        }

        static List<M> For(string world)
        {
            switch (world)
            {
                case "KeplerAsh": return new List<M> {
                    new M("repair", "", 1, "Salvage 8 scrap and repair the ship", 4),
                    new M("visit", "arch", 1, "Walk to the natural stone arch", 4),
                    new M("visit", "meteor", 1, "Find the meteorite still glowing in its crater", 5),
                    new M("notes", "", 3, "Find and read 3 scratched stones", 5),
                    new M("collect", "cache", 2, "Open 2 supply cases from old crashed landers", 6) };
                case "Verdis": return new List<M> {
                    new M("collect", "fuel", 2, "Break off 2 fuel crystals", 4),
                    new M("visit", "stones", 1, "Find the ring of standing stones", 4),
                    new M("visit", "crystals", 1, "Reach a glowing crystal field", 5),
                    new M("visit", "summit", 1, "Climb to the top of a great peak", 6),
                    new M("visit", "probe", 1, "Find a crashed probe", 5) };
                case "Cinder": return new List<M> {
                    new M("collect", "o2", 4, "Collect 4 oxygen canisters", 4),
                    new M("visit", "geyser", 1, "Find the ash geysers", 4),
                    new M("visit", "meteor", 1, "Find the glowing meteorite", 5),
                    new M("visit", "cave", 1, "Explore deep inside a cave", 6),
                    new M("notes", "", 3, "Find and read 3 scratched stones", 6) };
                case "Glacia": return new List<M> {
                    new M("visit", "geyser", 1, "Find the steam geysers", 4),
                    new M("collect", "o2", 5, "Collect 5 oxygen canisters", 4),
                    new M("visit", "crystals", 1, "Reach a blue crystal field", 5),
                    new M("visit", "summit", 1, "Climb to the top of a great peak", 6),
                    new M("collect", "cache", 2, "Open 2 supply cases from old crashed landers", 6) };
                case "Umbra": return new List<M> {
                    new M("visit", "floating", 1, "Find the rocks floating in the air", 5),
                    new M("visit", "crystals", 1, "Reach a violet crystal field", 4),
                    new M("visit", "cave", 1, "Explore deep inside a cave", 6),
                    new M("coil", "", 1, "Recover the Warp Coil", 8),
                    new M("notes", "", 4, "Find and read 4 scratched stones", 6) };
                case "Earth": return new List<M> {
                    new M("visit", "stones", 1, "Find the ring of standing stones", 4),
                    new M("collect", "food", 6, "Gather 6 ration crates", 4),
                    new M("visit", "arch", 1, "Walk to a natural stone arch", 5),
                    new M("visit", "summit", 1, "Climb to the top of a great peak", 7),
                    new M("visit", "probe", 1, "Find a crashed probe", 5) };
            }
            return new List<M>();
        }

        static Missions inst;
        List<M> list;
        string world;
        readonly Dictionary<string, MissionSite> sites = new Dictionary<string, MissionSite>();
        float check;

        static string World => SceneManager.GetActiveScene().name;

        /// <summary>Count something collected on this world (called by pickups).</summary>
        public static void Count(string kind)
        {
            string k = World + ":" + kind;
            GameState.counts.TryGetValue(k, out int c);
            GameState.counts[k] = c + 1;
        }

        static int Got(string kind) { GameState.counts.TryGetValue(World + ":" + kind, out int c); return c; }

        static int NotesRead()
        {
            string pre = "note:" + World + ":"; int n = 0;
            foreach (var t in GameState.taken) if (t.StartsWith(pre)) n++;
            return n;
        }

        void Start()
        {
            inst = this;
            world = World;
            list = For(world);
            foreach (var s in FindObjectsByType<MissionSite>(FindObjectsSortMode.None)) if (!sites.ContainsKey(s.id)) sites[s.id] = s;
        }

        void OnDestroy() { if (inst == this) inst = null; Hud.Mission(null); }

        string Key(int i) => world + ":" + i;

        /// <summary>A mission whose place doesn't exist on this map is quietly marked done.</summary>
        bool Possible(M m) => m.kind != "visit" || sites.ContainsKey(m.arg);

        int Current()
        {
            for (int i = 0; i < list.Count; i++) if (!GameState.missions.Contains(Key(i)) && Possible(list[i])) return i;
            return -1;
        }

        Vector3 Me()
        {
            var a = AstronautController.Current;
            if (a != null && a.isActiveAndEnabled) return a.transform.position;
            var cam = Camera.main;
            return cam != null ? cam.transform.position : Vector3.zero;
        }

        const float TextInterval = 0.2f;
        int shownMission = int.MinValue;
        float nextText;

        void Update()
        {
            if (list == null || list.Count == 0) { Hud.Mission(null); return; }
            int i = Current();
            // the mission line is rebuilt a few times a second (and at once when the mission changes),
            // not every frame: the text is the same to the eye and no new strings pile up for the garbage collector
            bool refresh = i != shownMission || Time.unscaledTime >= nextText;
            if (refresh) { shownMission = i; nextText = Time.unscaledTime + TextInterval; }
            if (i < 0)
            {
                if (refresh) Hud.Mission("ALL MISSIONS ON " + (WorldInfo.I != null ? WorldInfo.I.planetName : world).ToUpper() + " DONE");
                return;
            }
            var m = list[i];
            string progress = "";
            bool done = false;
            switch (m.kind)
            {
                case "repair": done = GameState.repaired; if (refresh && !done) progress = "   scrap " + Mathf.Min(GameState.scrap, GameState.ScrapNeeded) + " / " + GameState.ScrapNeeded; break;
                case "coil": done = GameState.coil || GameState.coilInstalled; break;
                case "notes": { int n = NotesRead(); done = n >= m.n; if (refresh) progress = "   " + Mathf.Min(n, m.n) + " / " + m.n; break; }
                case "collect": { int n = Got(m.arg); done = n >= m.n; if (refresh) progress = "   " + Mathf.Min(n, m.n) + " / " + m.n; break; }
                case "visit":
                {
                    var s = sites[m.arg];
                    Vector3 me = Me(), d = s.transform.position - me;
                    float flat = new Vector2(d.x, d.z).magnitude;
                    bool inside = InteriorController.Inside;
                    done = !inside && flat < s.radius && Mathf.Abs(d.y) < s.radius + 6f;
                    if (refresh) progress = "   " + (flat > 950f ? (flat / 1000f).ToString("0.0") + " km" : Mathf.RoundToInt(flat) + " m") + " " + Way(d);
                    break;
                }
            }
            if (refresh) Hud.Mission("MISSION " + (i + 1) + " / " + list.Count + "   " + m.text + progress);
            if (done)
            {
                GameState.missions.Add(Key(i));
                GameState.salvage += m.reward;
                GameState.fuel = Mathf.Min(100f, GameState.fuel + 8f);
                Hud.Flash("MISSION COMPLETE  -  " + m.text + "   +" + m.reward + " salvage, +8 fuel", 5f);
                GameMenu.Autosave();
            }
        }

        /// <summary>Which way the goal lies from where the camera looks: ahead, behind, left, right...</summary>
        static string Way(Vector3 d)
        {
            var cam = Camera.main;
            if (cam == null) return "";
            Vector3 f = cam.transform.forward; f.y = 0f;
            float a = Vector3.SignedAngle(f, new Vector3(d.x, 0f, d.z), Vector3.up);
            if (Mathf.Abs(a) < 22f) return "ahead";
            if (Mathf.Abs(a) > 150f) return "behind you";
            if (a > 0f) return a < 70f ? "ahead, right" : "to your right";
            return a > -70f ? "ahead, left" : "to your left";
        }
    }
}
