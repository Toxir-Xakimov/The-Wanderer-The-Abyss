using UnityEngine;

namespace Wanderer
{
    /// <summary>Something in the cabin you can use with E: the seat, the airlock, a bunk, the lockers, a switch, the rover.</summary>
    public class Interactable : MonoBehaviour
    {
        public string kind;          // seat, airlock, bunk, locker, main, power, rover
        public string label;         // shown after "E  "
        public float reach = 1.7f;
    }
}
