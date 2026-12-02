using UnityEngine;

namespace Wanderer
{
    /// <summary>A place a mission sends you to (an arch, a crystal field, a summit...). Reached within 'radius'.</summary>
    public class MissionSite : MonoBehaviour
    {
        public string id;
        public float radius = 15f;
    }
}
