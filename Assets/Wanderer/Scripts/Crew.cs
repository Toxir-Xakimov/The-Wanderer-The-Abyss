using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>
    /// The crew (owner's round-8 notes): Tony Holfield, the pragmatic strategist; Sade Nalton, the charismatic catalyst;
    /// Luke Winston, the quiet craftsman. This puts their bodies aboard the ship on every world, gives them their
    /// voices (radio subtitles in their own colour), lets you talk to them (T near one), keeps track of how they get on
    /// with each other (it grows when one saves another, and shows in their banter), sends one running when you're in
    /// trouble, and lets them save each other in an emergency (Story.cs asks who gets there first).
    /// </summary>
    public class Crew : MonoBehaviour
    {
        static Crew inst;
        static readonly Color[] Tint = { new Color(0.55f, 0.78f, 1f), new Color(1f, 0.56f, 0.46f), new Color(1f, 0.78f, 0.38f) };
        // how much each likes the other (0..1); grows with saves and good talks
        static readonly float[,] bond = { { 1f, 0.45f, 0.6f }, { 0.55f, 1f, 0.5f }, { 0.65f, 0.6f, 1f } };

        readonly CrewMember[] bodies = new CrewMember[Story.CrewCount];
        ShipController ship;
        Text sub, menu;
        AudioSource voice;
        AudioClip blip;
        readonly Queue<(int who, string text)> lines = new Queue<(int, string)>();
        float lineT, banterT = 120f, helpCool, nightCheck, talkCool;
        bool wasNight;
        int talking = -1;
        readonly Dictionary<string, float> said = new Dictionary<string, float>();
        readonly HashSet<Pickup> claimed = new HashSet<Pickup>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            var go = new GameObject("Crew");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<Crew>();
            inst.Build();
            SceneManager.sceneLoaded += (s, m) => inst.OnScene(s);
            inst.OnScene(SceneManager.GetActiveScene());
        }

        void Build()
        {
            var canvas = UIKit.MakeCanvas(transform, "CrewCanvas", 94);
            sub = UIKit.Label(canvas.transform, "", new Vector2(0f, 150f), new Vector2(1300f, 120f), 23, UIKit.Txt, TextAnchor.LowerCenter);
            var r = sub.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0f); r.anchoredPosition = new Vector2(0f, 150f);
            sub.supportRichText = true;
            menu = UIKit.Label(canvas.transform, "", new Vector2(0f, 0f), new Vector2(760f, 300f), 21, UIKit.Txt, TextAnchor.MiddleLeft);
            r = menu.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0.5f); r.anchoredPosition = new Vector2(70f, -40f);
            menu.supportRichText = true;
            foreach (var t in new[] { sub, menu }) { t.raycastTarget = false; var s = t.gameObject.AddComponent<Shadow>(); s.effectColor = new Color(0, 0, 0, 0.85f); s.effectDistance = new Vector2(1.5f, -1.5f); }
            voice = gameObject.AddComponent<AudioSource>(); voice.spatialBlend = 0f; voice.volume = 0.35f;
            // a short radio chirp before each line
            int n = 4410; var d = new float[n];
            for (int i = 0; i < n; i++) { float t = i / 44100f; float f = t < 0.05f ? 1650f : 1250f; d[i] = Mathf.Sin(t * f * 6.2832f) * 0.5f * Mathf.Clamp01((0.1f - t) * 40f) + (Random.value - 0.5f) * 0.05f; }
            blip = AudioClip.Create("radio", n, 1, 44100, false); blip.SetData(d, 0);
        }

        void OnScene(Scene s)
        {
            lines.Clear(); sub.text = ""; talking = -1; menu.text = ""; claimed.Clear();
            for (int i = 0; i < bodies.Length; i++) bodies[i] = null;
            ship = null;
            if (s.name == "Menu" || s.name == "Intro") return;
            // a walkable ship (one with a hull ladder) gets its crew
            foreach (var sc in FindObjectsByType<ShipController>(FindObjectsSortMode.None))
            {
                foreach (var l in sc.GetComponentsInChildren<Ladder>(true)) if (l.door != null) { ship = sc; break; }
                if (ship != null) break;
            }
            if (ship == null) return;
            for (int i = 0; i < Story.CrewCount; i++)
            {
                if (!Story.Alive(i)) continue;
                var pf = Resources.Load<GameObject>("Crew/Crew" + i);
                if (pf == null) continue;
                var go = Instantiate(pf);
                go.name = Story.Names[i];
                var m = go.GetComponent<CrewMember>();
                if (m == null) { Destroy(go); continue; }
                m.Init(ship, i);
                bodies[i] = m;
            }
            banterT = Random.Range(60f, 120f);
            wasNight = IsNight();
            if (s.name != "LaunchPad" && s.name != GameState.SpaceScene && GameState.ending == 0) Invoke(nameof(Landed), 6f);
        }

        void Landed()
        {
            string w = SceneManager.GetActiveScene().name;
            int a = Speaker(-1);
            if (a < 0) return;
            if (w == "Earth") { Say(a, "EarthLand"); return; }
            Say(a, "Land");
            int b = Speaker(a);
            if (b >= 0 && Random.value < 0.7f) Say(b, "LandReply");
        }

        // ------------------------------------------------------------------ what Story.cs asks
        public static int PickRescuer(int victim)
        {
            int best = -1; float bv = -1f;
            for (int i = 0; i < Story.CrewCount; i++)
            {
                if (i == victim || !Story.Alive(i) || !Aboard(i)) continue;
                float v = bond[i, victim] + (i == 1 ? 0.25f : 0f) + Random.value * 0.3f;    // Nalton is the medic
                if (v > bv) { bv = v; best = i; }
            }
            return best;
        }

        public static bool Aboard(int i)
        {
            if (inst == null || inst.bodies[i] == null) return true;          // in space, everyone is aboard
            return inst.bodies[i].Aboard;
        }

        public static float RescueChance(int r, int victim) => Mathf.Clamp01(0.35f + 0.45f * bond[r, victim] + (r == 1 ? 0.15f : 0f));

        public static void CrisisStarted(int victim, string what)
        {
            if (inst == null) return;
            Say(victim, "Hurt");
        }

        public static void Rescued(int r, int victim)
        {
            if (inst == null) return;
            if (r >= 0)
            {
                bond[victim, r] = Mathf.Min(1f, bond[victim, r] + 0.15f);
                bond[r, victim] = Mathf.Min(1f, bond[r, victim] + 0.05f);
                Say(r, "SavedOther", victim);
                Say(victim, "ThanksMate", r);
            }
            else Say(victim, "ThanksYou");
        }

        public static void RescueFailed(int r, int victim) { if (inst != null && Story.Alive(r)) Say(r, "CantHelp", victim); }

        public static void Died(int victim)
        {
            if (inst == null) return;
            if (inst.bodies[victim] != null) { Destroy(inst.bodies[victim].gameObject); inst.bodies[victim] = null; }
            for (int i = 0; i < Story.CrewCount; i++)
                if (i != victim && Story.Alive(i)) { Say(i, "Grief", victim); break; }
        }

        public static Pickup ClaimPickup(CrewMember m, Vector3 from, float range)
        {
            if (inst == null) return null;
            Pickup best = null; float bd = range * range;
            foreach (var p in FindObjectsByType<Pickup>(FindObjectsSortMode.None))
            {
                if (!p.Takeable || inst.claimed.Contains(p)) continue;
                float d = (p.transform.position - from).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            if (best != null) inst.claimed.Add(best);
            return best;
        }

        /// <summary>Someone (alive, aboard) says it - whoever is free to shout.</summary>
        public static void SayAny(string topic)
        {
            if (inst == null) return;
            var pool = new List<int>();
            for (int i = 0; i < inst.bodies.Length; i++) if (inst.bodies[i] != null && Story.Alive(i) && !inst.bodies[i].AtHelm) pool.Add(i);
            if (pool.Count == 0) return;
            Say(pool[Random.Range(0, pool.Count)], topic);
        }

        /// <summary>The crew member aboard nearest a point (the commander first if he is close enough).</summary>
        public static CrewMember Nearest(Vector3 p)
        {
            if (inst == null) return null;
            CrewMember best = null; float bd = float.MaxValue;
            for (int i = 0; i < inst.bodies.Length; i++)
            {
                var m = inst.bodies[i];
                if (m == null || !Story.Alive(i) || !m.Aboard) continue;
                float d = (m.transform.position - p).magnitude - (i == 0 ? 4f : 0f);
                if (d < bd) { bd = d; best = m; }
            }
            return best;
        }

        public static void Fetched(int who, string kind) { if (inst != null) Say(who, "Fetched", -1, kind); }

        // ------------------------------------------------------------------ talking
        public static void Say(int who, string topic, int other = -1, string extra = null)
        {
            if (inst == null || who < 0 || who >= Story.CrewCount || !Story.Alive(who)) return;
            string key = who + topic;
            if (inst.said.TryGetValue(key, out float last) && Time.unscaledTime - last < 6f) return;   // no repeats in a row
            inst.said[key] = Time.unscaledTime;
            var pool = Lines(who, topic);
            if (pool == null || pool.Length == 0) return;
            string t = pool[Random.Range(0, pool.Length)];
            if (other >= 0) t = t.Replace("{o}", Story.Names[other].Split(' ')[0]).Replace("{O}", Story.Names[other].Split(' ')[1]);
            t = t.Replace("{x}", extra == null ? "something" : Find(extra));
            if (inst.lines.Count < 6) inst.lines.Enqueue((who, t));
        }

        static string Find(string kind) => kind == "food" ? "a ration pack" : kind == "o2" ? "an oxygen canister" : kind == "scrap" ? "some scrap" : kind == "fuel" ? "a fuel crystal" : "something useful";

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            // subtitles
            if (lineT > 0f) { lineT -= dt; if (lineT <= 0f) sub.text = ""; }
            if (lineT <= 0f && lines.Count > 0 && !Story.Showing)
            {
                var (who, text) = lines.Dequeue();
                sub.text = "<color=#" + ColorUtility.ToHtmlStringRGB(Tint[who]) + ">" + Story.Names[who].ToUpper() + "</color>\n" + text;
                lineT = 2.2f + text.Length * 0.055f;
                if (blip != null) voice.PlayOneShot(blip);
            }
            if (ship == null || GameMenu.Blocked) { if (talking >= 0 && GameMenu.Blocked) CloseTalk(); return; }
            var player = AstronautController.Current;
            bool onFoot = player != null && player.isActiveAndEnabled && !ship.Flying;
            Talk(player, onFoot);
            if (!onFoot) return;
            Watch(player, Time.deltaTime);
            Banter(Time.deltaTime);
        }

        void Talk(AstronautController player, bool onFoot)
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            talkCool -= Time.unscaledDeltaTime;
            if (talking >= 0)
            {
                var m = bodies[talking];
                if (!onFoot || m == null || (m.transform.position - player.transform.position).magnitude > 5f || kb.escapeKey.wasPressedThisFrame || kb.tKey.wasPressedThisFrame) { CloseTalk(); return; }
                int pick = kb.digit1Key.wasPressedThisFrame ? 1 : kb.digit2Key.wasPressedThisFrame ? 2 : kb.digit3Key.wasPressedThisFrame ? 3 : kb.digit4Key.wasPressedThisFrame ? 4 : kb.digit5Key.wasPressedThisFrame ? 5 : 0;
                if (pick == 0) return;
                int i = talking;
                CloseTalk();
                switch (pick)
                {
                    case 1: Say(i, Mood(i)); break;
                    case 2: m.Give(CrewMember.Order.Follow); Say(i, "Follow"); break;
                    case 3:
                        if (m.Aboard || m.order == CrewMember.Order.Stay) { m.Give(CrewMember.Order.Station); Say(i, "ToShip"); }
                        else { m.Give(CrewMember.Order.Stay); Say(i, "Stay"); }
                        break;
                    case 4: m.Give(CrewMember.Order.Gather); Say(i, "Gather"); break;
                    case 5: { int o = Other(i); if (o >= 0) Say(i, Opinion(i, o), o); else Say(i, "Alone"); } break;
                }
                return;
            }
            if (!onFoot || talkCool > 0f) return;
            int near = -1; float nd = 3f;
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] == null) continue;
                float d = (bodies[i].transform.position - player.transform.position).magnitude;
                if (d < nd) { nd = d; near = i; }
            }
            if (near < 0) return;
            Hud.Prompt("T   talk to " + Story.Names[near]);
            if (kb.tKey.wasPressedThisFrame) OpenTalk(near);
        }

        void OpenTalk(int i)
        {
            talking = i;
            var m = bodies[i];
            string c = ColorUtility.ToHtmlStringRGB(Tint[i]);
            string third = m.Aboard || m.order == CrewMember.Order.Stay ? "Back to your post" : "Wait here";
            menu.text = "<color=#" + c + "><b>" + Story.Names[i] + "</b></color>  <size=17>(" + Story.Roles[i] + ")</size>\n\n" +
                        "1   How are you holding up?\n2   Come with me\n3   " + third + "\n4   Go find supplies\n5   What do you make of the others?\n\n<size=16>T / Esc   close</size>";
            Say(i, "Greet");
        }

        void CloseTalk() { talking = -1; menu.text = ""; talkCool = 0.3f; }

        int Other(int i)
        {
            var c = new List<int>();
            for (int k = 0; k < Story.CrewCount; k++) if (k != i && Story.Alive(k)) c.Add(k);
            return c.Count == 0 ? -1 : c[Random.Range(0, c.Count)];
        }

        static string Opinion(int i, int o) => bond[i, o] > 0.72f ? "Fond" : bond[i, o] > 0.5f ? "Fair" : "Cool";

        static string Mood(int i)
        {
            if (Story.CrewLeft < 3) return "MoodLoss";
            if (GameState.food < 25f) return "MoodHungry";
            if (Story.NearBlackHole) return "MoodTime";
            return "Mood";
        }

        int Speaker(int not)
        {
            var c = new List<int>();
            for (int k = 0; k < Story.CrewCount; k++) if (k != not && bodies[k] != null) c.Add(k);
            return c.Count == 0 ? -1 : c[Random.Range(0, c.Count)];
        }

        // ------------------------------------------------------------------ looking out for you
        void Watch(AstronautController player, float dt)
        {
            helpCool -= dt;
            bool danger = GameState.hp < 30f || GameState.o2 < 18f;
            if (danger && helpCool <= 0f && !AstronautController.indoors)
            {
                // the closest free crew mate comes running with a medkit or spare air
                CrewMember best = null; float bd = 400f;
                foreach (var m in bodies)
                {
                    if (m == null || m.order == CrewMember.Order.Stay) continue;
                    float d = (m.transform.position - player.transform.position).magnitude;
                    if (d < bd) { bd = d; best = m; }
                }
                if (best != null)
                {
                    helpCool = 75f;
                    bool air = GameState.o2 < 18f;
                    var who = best;
                    Say(who.id, air ? "RunAir" : "RunHurt");
                    who.RunTo(() => AstronautController.Current != null ? AstronautController.Current.transform.position : who.transform.position, () =>
                    {
                        if (air) GameState.o2 = Mathf.Min(100f, GameState.o2 + 35f); else GameState.hp = Mathf.Min(100f, GameState.hp + 35f);
                        Hud.Flash(Story.Names[who.id] + (air ? " shared air with you  (+35 oxygen)" : " patched you up  (+35 health)"), 4f);
                        Say(who.id, air ? "GaveAir" : "Patched");
                        who.Give(CrewMember.Order.Follow);
                    });
                }
            }
            nightCheck -= dt;
            if (nightCheck <= 0f)
            {
                nightCheck = 3f;
                bool night = IsNight();
                if (night && !wasNight) { int a = OutsideSpeaker(); if (a >= 0) Say(a, "Night"); }
                wasNight = night;
            }
        }

        int OutsideSpeaker()
        {
            for (int k = 0; k < bodies.Length; k++) if (bodies[k] != null && !bodies[k].Aboard) return k;
            return Speaker(-1);
        }

        static bool IsNight() { var s = RenderSettings.sun; return s != null && s.transform.forward.y > -0.05f; }

        // ------------------------------------------------------------------ the chemistry: pairs talking to each other
        void Banter(float dt)
        {
            banterT -= dt;
            if (banterT > 0f || lines.Count > 0 || talking >= 0) return;
            banterT = Random.Range(150f, 260f);
            int a = Speaker(-1); if (a < 0) return;
            int b = Speaker(a); if (b < 0) { Say(a, "Musing"); return; }
            int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
            var pair = Pairs(lo, hi);
            var conv = pair[Random.Range(0, pair.Length)];
            for (int k = 0; k < conv.Length; k++)
            {
                int who = conv[k].Item1 == 0 ? lo : hi;
                if (lines.Count < 6) lines.Enqueue((who, conv[k].Item2));
            }
            bond[lo, hi] = Mathf.Min(1f, bond[lo, hi] + 0.01f); bond[hi, lo] = Mathf.Min(1f, bond[hi, lo] + 0.01f);
        }

        static (int, string)[][] Pairs(int lo, int hi)
        {
            if (lo == 0 && hi == 1) return new[]   // Holfield & Nalton: the planner and the spark
            {
                new[] { (1, "Tony, you've checked that gauge four times. It's still green. I promise."), (0, "Green is a reading, Sade. Not a promise."), (1, "See, that's why nobody invites you to parties.") },
                new[] { (1, "When we get home, I'm cooking for all of Earth. Day one. Big pot."), (0, "Day one, you're filling out the cargo manifest."), (1, "Day two, then. You're on onions.") },
                new[] { (0, "You took a risk back there."), (1, "It worked, didn't it?"), (0, "It did. Don't make me say it twice.") },
            };
            if (lo == 0 && hi == 2) return new[]   // Holfield & Winston: two quiet ones who trust each other's work
            {
                new[] { (0, "Luke. Hull status."), (2, "Holding. I re-seated the port panel. It hums less now."), (0, "Good work.") },
                new[] { (2, "You don't sleep much."), (0, "Someone has to watch the clock."), (2, "I'll take the next watch. You're no use to us tired.") },
                new[] { (0, "If this goes wrong, I need you on the engine, not on me."), (2, "...Understood. I'd still come.") },
            };
            return new[]                              // Nalton & Winston: Nalton talks, Winston listens
            {
                new[] { (1, "Luke, say something. Anything. The silence is eating me."), (2, "...The stars are different here."), (1, "There he is! A poet.") },
                new[] { (2, "You promised Tony you'd sleep."), (1, "I promised a lot of things."), (2, "I made you tea. It's on your bunk.") },
                new[] { (1, "What do you miss most? Back home?"), (2, "Rain on a tin roof."), (1, "...Okay, that's beautiful. I hate it.") },
            };
        }

        /// <summary>Round 10: you let go of the controls in flight.</summary>
        static string[] HelmLines(int who, string topic)
        {
            switch (topic)
            {
                case "Panic":
                    return who == 0 ? new[] { "What are you doing? Get back in that seat!", "Who's flying this ship? Seat. Now!", "Hands on the controls - that's an order!" }
                         : who == 1 ? new[] { "Hey! HEY! Nobody's flying!", "Are you kidding me?! Get back up there!", "Oh no no no - who's got the stick?!" }
                         : new[] { "...Nobody's at the controls.", "Back to the seat. Please.", "She's drifting." };
                case "Panic2":
                    return who == 0 ? new[] { "We're losing height! MOVE!", "This is not a drill - get to the controls!" }
                         : who == 1 ? new[] { "We're going down! Do something!", "I didn't come home to die in a field! SEAT!" }
                         : new[] { "We're sinking. Fast.", "Engines are idling - we're falling." };
                case "PanicLow":
                    return who == 0 ? new[] { "GROUND! PULL UP!", "Brace! Brace!" }
                         : who == 1 ? new[] { "Ground's coming up! GROUND!", "We're gonna hit!" }
                         : new[] { "Too low! Too low!", "Hold on to something!" };
                case "RunHelm":
                    return who == 0 ? new[] { "Forget it - I've got her!", "Out of my way, I'm taking the seat!" }
                         : who == 1 ? new[] { "Fine! I'll do it myself!", "Move! I'm flying!" }
                         : new[] { "I'll take it.", "Going up to the seat." };
                case "TakeHelm":
                    return who == 0 ? new[] { "I have the controls. Holding her steady.", "Got her. Nobody touch anything." }
                         : who == 1 ? new[] { "Okay, okay, I've got it! I think I've got it!", "Got the stick! Nobody breathe!" }
                         : new[] { "I have her. Level now.", "Steady. I have the controls." };
                case "SetDown":
                    return who == 0 ? new[] { "Setting her down. Strap in.", "Taking us down. We talk about this later." }
                         : who == 1 ? new[] { "Going down nice and slow. Nice... and... slow.", "Landing! Hold on to something!" }
                         : new[] { "Bringing her down.", "Landing now." };
                case "Landed":
                    return who == 0 ? new[] { "We're down. Don't ever do that again.", "Down. Next time you leave that seat, you tell me first." }
                         : who == 1 ? new[] { "We're alive! I could kiss the ground. I might.", "Down! I'm shaking. Are you shaking? I'm shaking." }
                         : new[] { "Down. Engines safe.", "...We're down." };
                case "GiveHelm":
                    return who == 0 ? new[] { "Your ship. Don't make me do that again.", "Controls are yours. Stay in the seat this time." }
                         : who == 1 ? new[] { "Take it, take it! My hands are sweating!", "All yours. Never again, okay?" }
                         : new[] { "Your controls.", "She's yours." };
                case "Relief":
                    return who == 0 ? new[] { "About time.", "Good. Now fly." }
                         : who == 1 ? new[] { "Oh, thank goodness.", "Never do that to me again!" }
                         : new[] { "...Thank you.", "Better." };
            }
            return null;
        }

        static string[] Lines(int who, string topic)
        {
            var helm = HelmLines(who, topic);
            if (helm != null) return helm;
            switch (who)
            {
                case 0: // Tony Holfield - the pragmatic strategist: cool, direct, a bit hard
                    switch (topic)
                    {
                        case "Greet": return new[] { "Talk to me.", "Go ahead.", "What do you need?" };
                        case "Mood": return new[] { "Fuel's adequate, food's adequate. I'll be fine when the hold is full.", "Fine. Focus on the mission, not on me." };
                        case "MoodHungry": return new[] { "We're short on food. That's the only thing I'm thinking about." };
                        case "MoodTime": return new[] { "Every minute here is a year at home. Let's not waste them talking." };
                        case "MoodLoss": return new[] { "We lost people. We grieve when we're home. Not before." };
                        case "Follow": return new[] { "On you.", "Lead. I'll watch our backs." };
                        case "Stay": return new[] { "Holding here.", "I'll keep this spot." };
                        case "ToShip": return new[] { "Heading back to the cockpit.", "Back to my post." };
                        case "Gather": return new[] { "I'll find what's worth taking.", "Right. Supplies first." };
                        case "NothingFound": return new[] { "Nothing worth the walk out here." };
                        case "Fetched": return new[] { "Got {x}. Stowed.", "{x}. That'll keep us going a little longer." };
                        case "Fond": return new[] { "{o}? I'd trust {o} with my life. Don't tell {o} I said that." };
                        case "Fair": return new[] { "{o} does the job. That's what I care about." };
                        case "Cool": return new[] { "{o} talks more than {o} works. We'll see." };
                        case "Alone": return new[] { "There are no others. Just us now." };
                        case "Land": return new[] { "Down safe. Clock's running - let's be quick.", "Landed. Check your air before you go out." };
                        case "LandReply": return new[] { "Agreed. In and out." };
                        case "EarthLand": return new[] { "Home. Whatever we find down here... stay sharp." };
                        case "Night": return new[] { "Dark's coming. Lights on, stay close.", "Night. Don't wander off alone." };
                        case "Hurt": return new[] { "I'm hit - I can't stop it on my own!", "Need help here. Now." };
                        case "SavedOther": return new[] { "Hold still, {o}. Done. You're fine.", "Got it sealed. Breathe, {o}." };
                        case "ThanksMate": return new[] { "...Thanks, {o}. I owe you.", "Good call, {o}." };
                        case "ThanksYou": return new[] { "Thank you. I won't forget it." };
                        case "CantHelp": return new[] { "I can't get to {o} - you have to!" };
                        case "Grief": return new[] { "{o} is gone. ...We keep going. That's what {o} would want." };
                        case "RunHurt": return new[] { "You're hurt - stay where you are, I'm coming!" };
                        case "RunAir": return new[] { "Your air's critical. Don't move, I'm on my way." };
                        case "Patched": return new[] { "There. Be more careful.", "Patched. Next time, call earlier." };
                        case "GaveAir": return new[] { "Take some of mine. Breathe slow." };
                        case "MadeIt": return new[] { "Aboard. Strapped in." };
                        case "Musing": return new[] { "Sixty loads. We can do sixty loads." };
                    }
                    break;
                case 1: // Sade Nalton - the charismatic catalyst: warm, fast, funny
                    switch (topic)
                    {
                        case "Greet": return new[] { "Hey you! Finally, someone to talk to.", "What's up, captain?", "Oh good, company." };
                        case "Mood": return new[] { "Honestly? Bored out of my mind. Take me somewhere exciting!", "Great! Ask me again in an hour." };
                        case "MoodHungry": return new[] { "I'm so hungry I'd eat Tony's cooking. That's how bad it is." };
                        case "MoodTime": return new[] { "Every minute a year back home... my sister has grandkids by now. Wild." };
                        case "MoodLoss": return new[] { "I keep laughing so I don't cry. You know?" };
                        case "Follow": return new[] { "Ooh, an adventure. Lead the way!", "Right behind you!" };
                        case "Stay": return new[] { "Fine, I'll stand here and look pretty.", "Waiting. Don't forget me!" };
                        case "ToShip": return new[] { "Back to the ship! I'll put the kettle on.", "Heading in." };
                        case "Gather": return new[] { "Treasure hunt! I'm on it.", "Leave it to me - I'll find the good stuff." };
                        case "NothingFound": return new[] { "Nothing out here. Not even a pretty rock." };
                        case "Fetched": return new[] { "Look what I found - {x}!", "Ta-da! {x}." };
                        case "Fond": return new[] { "{o}? I adore {o}. Even the grumpy bits." };
                        case "Fair": return new[] { "{o} is alright. Bit quiet. I'm working on it." };
                        case "Cool": return new[] { "{o} and I... we're still figuring each other out." };
                        case "Alone": return new[] { "It's just you and me now. Better make it count." };
                        case "Land": return new[] { "We're down! Who wants to go look around?", "New world! I love this part." };
                        case "LandReply": return new[] { "Spoilsport. But fine." };
                        case "EarthLand": return new[] { "Earth... I didn't think I'd be scared to come home." };
                        case "Night": return new[] { "Ooh, it's getting dark. Lights on, everybody!", "Night time. Stick together, yeah?" };
                        case "Hurt": return new[] { "Help - help me, please!", "Something's wrong - I need help!" };
                        case "SavedOther": return new[] { "I've got you, {o}. Look at me. You're okay.", "Done! Told you I was good at this." };
                        case "ThanksMate": return new[] { "{o}, you beautiful idiot. Thank you.", "Thanks, {o}. Hugs later." };
                        case "ThanksYou": return new[] { "You saved me. I mean it - thank you." };
                        case "CantHelp": return new[] { "I can't reach {o} in time - go, go!" };
                        case "Grief": return new[] { "No... not {o}. Not {o}." };
                        case "RunHurt": return new[] { "Hang on, I'm the medic - I'm coming!" };
                        case "RunAir": return new[] { "Your air! Stay put, I'm coming!" };
                        case "Patched": return new[] { "There you go. Medic of the year.", "All fixed. Try not to do that again." };
                        case "GaveAir": return new[] { "Here - share mine. Slow breaths, with me." };
                        case "MadeIt": return new[] { "Made it! Did you miss me?" };
                        case "Musing": return new[] { "Anybody want to hear a song? No? Your loss." };
                    }
                    break;
                default: // Luke Winston - the quiet craftsman: few words, careful, kind
                    switch (topic)
                    {
                        case "Greet": return new[] { "Hm?", "Yes?", "...Hello." };
                        case "Mood": return new[] { "Alright. The ship's sound. That helps.", "Fine. Thinking, mostly." };
                        case "MoodHungry": return new[] { "We should ration more carefully. I'll eat less." };
                        case "MoodTime": return new[] { "I try not to count the years back home. I count bolts instead." };
                        case "MoodLoss": return new[] { "...I don't want to talk about it. Not yet." };
                        case "Follow": return new[] { "Alright.", "Coming." };
                        case "Stay": return new[] { "I'll wait.", "Here. Okay." };
                        case "ToShip": return new[] { "Back to the bay. There's work to do." };
                        case "Gather": return new[] { "I'll look. Carefully.", "I'll see what I can find." };
                        case "NothingFound": return new[] { "Nothing here. I looked twice." };
                        case "Fetched": return new[] { "Found {x}.", "{x}. It's in good shape." };
                        case "Fond": return new[] { "{o} is a good person. I'd follow {o} anywhere." };
                        case "Fair": return new[] { "{o}... means well." };
                        case "Cool": return new[] { "{o} and I don't talk much. That's alright." };
                        case "Alone": return new[] { "...It's quiet now." };
                        case "Land": return new[] { "We're down. I'll check the landing struts." };
                        case "LandReply": return new[] { "...Careful out there." };
                        case "EarthLand": return new[] { "...Home." };
                        case "Night": return new[] { "It's getting dark.", "Night. I'll keep my light on you." };
                        case "Hurt": return new[] { "I... I need help.", "Help me. Please." };
                        case "SavedOther": return new[] { "Easy, {o}. I fixed it.", "It's alright, {o}. I've got it." };
                        case "ThanksMate": return new[] { "...Thank you, {o}." };
                        case "ThanksYou": return new[] { "Thank you. Truly." };
                        case "CantHelp": return new[] { "I can't reach {o}... please hurry." };
                        case "Grief": return new[] { "...{o}." };
                        case "RunHurt": return new[] { "Don't move. I'm coming." };
                        case "RunAir": return new[] { "Your air's low. I'm coming." };
                        case "Patched": return new[] { "There. Steady now." };
                        case "GaveAir": return new[] { "Take mine. I have enough." };
                        case "MadeIt": return new[] { "I'm aboard." };
                        case "Musing": return new[] { "...The hull sings a little, in the wind." };
                    }
                    break;
            }
            return null;
        }
    }
}
