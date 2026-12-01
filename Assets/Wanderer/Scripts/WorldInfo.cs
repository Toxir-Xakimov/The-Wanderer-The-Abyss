using UnityEngine;

namespace Wanderer
{
    /// <summary>Facts about the world in this scene that the player, ship and camera need.</summary>
    public class WorldInfo : MonoBehaviour
    {
        public static WorldInfo I;
        public string planetName;
        public float seaLevel = float.NegativeInfinity;   // no sea on this world
        public float gravity = 13f;
        public bool breathable;                    // Earth and Verdis: you can breathe the air
        public bool lava;                          // Cinder: the glowing ground burns
        public float o2Mult = 1f;                  // Glacia's cold eats oxygen faster

        public bool HasSea => !float.IsNegativeInfinity(seaLevel);

        void Awake() { I = this; }
        void OnDestroy() { if (I == this) I = null; }
    }
}
