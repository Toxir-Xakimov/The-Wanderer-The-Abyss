using UnityEngine;

namespace Wanderer
{
    /// <summary>What has to survive a scene change: where the ship is going and how it is moving.</summary>
    public static class GameState
    {
        public const string SpaceScene = "Space";

        // arriving on a planet from space
        public static bool arriving;
        public static string arrivePlanet;
        public static Vector2 arriveMapPos;      // x, z on the planet map
        public static Vector3 arriveVelocity;    // planet-local: x east, y up, z north
        public static float arriveHeading;       // degrees, 0 = north
        public static float arriveTilt;          // degrees from upright

        // leaving a planet for space
        public static bool leaving;
        public static string leavePlanet;
        public static Vector2 leaveMapPos;
        public static Vector3 leaveVelocity;     // planet-local
        public static float leaveHeading;

        public static float timeOfDay = -1f;     // carried across scenes so the sun doesn't jump

        // ---- survival (main.py G)
        public static float hp = 100f, o2 = 100f, food = 80f, fuel = 60f;
        public static int scrap, fuelCrystals, salvage;
        public static bool coil, coilInstalled, repaired;
        public static System.Collections.Generic.HashSet<string> taken = new System.Collections.Generic.HashSet<string>();
        public static string deathCause;
        // the luggage in the crew deck: ration, medkit, oxygen canister, fuel cell
        public static int[] locker = { 3, 2, 2, 2 };
        public static readonly int[] lockerMax = { 3, 2, 2, 2 };
        public static float lockerRestock;
        public const int ScrapNeeded = 8;
        public static float jet = 100f, playTime;
        public static int slot;
        public static int system;                // 0 = home; the black holes lead to systems 1, 2, 3 and back
        public static System.Collections.Generic.HashSet<string> upgrades = new System.Collections.Generic.HashSet<string>();
        public static System.Collections.Generic.HashSet<string> missions = new System.Collections.Generic.HashSet<string>();     // "World:index" done
        public static System.Collections.Generic.Dictionary<string, int> counts = new System.Collections.Generic.Dictionary<string, int>();   // "World:kind" collected
        // ---- the storyline (Story.cs)
        public static double earthYear = 2303.0;     // double: a frame adds millionths of a year
        public static int crops, metal, water;           // resources in the hold, for Earth
        public static bool[] crewAlive = { true, true, true };
        public static int ending;                         // 0 still going, 1 too late (humanity gone), 2 humanity saved
        public static bool introPending;
        public static bool freshStart;          // a new game: the launch pad puts the player straight in the pilot seat
        /// <summary>A world in a given star system: missions and finds are separate in every system.</summary>
        public static string WorldTag(string world) => system == 0 ? world : world + "#" + system;

        /// <summary>A fresh journey: in the ship on the Earth launch pad, 2303.</summary>
        public static void ResetAll()
        {
            hp = 100f; o2 = 100f; food = 80f; fuel = 60f; jet = 100f; playTime = 0f;
            scrap = fuelCrystals = salvage = 0;
            coil = coilInstalled = false; repaired = true; freshStart = true;      // the ship starts whole on the pad (no crash)
            taken = new System.Collections.Generic.HashSet<string>();
            upgrades = new System.Collections.Generic.HashSet<string>();
            missions = new System.Collections.Generic.HashSet<string>();
            counts = new System.Collections.Generic.Dictionary<string, int>();
            locker = new[] { 3, 2, 2, 2 };
            lockerRestock = 0f; timeOfDay = -1f; slot = 0;
            arriving = leaving = false; deathCause = null; system = 0;
            earthYear = 2303f; crops = metal = water = 0; crewAlive = new[] { true, true, true }; ending = 0; introPending = false;
        }
    }
}
