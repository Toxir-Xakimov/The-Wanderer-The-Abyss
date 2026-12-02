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

        /// <summary>A fresh journey: crashed on Kepler-Ash with nothing.</summary>
        public static void ResetAll()
        {
            hp = 100f; o2 = 100f; food = 80f; fuel = 60f; jet = 100f; playTime = 0f;
            scrap = fuelCrystals = salvage = 0;
            coil = coilInstalled = repaired = false;
            taken = new System.Collections.Generic.HashSet<string>();
            upgrades = new System.Collections.Generic.HashSet<string>();
            missions = new System.Collections.Generic.HashSet<string>();
            counts = new System.Collections.Generic.Dictionary<string, int>();
            locker = new[] { 3, 2, 2, 2 };
            lockerRestock = 0f; timeOfDay = -1f; slot = 0;
            arriving = leaving = false; deathCause = null; system = 0;
        }
    }
}
