using UnityEngine;

namespace Wanderer
{
    /// <summary>Keeps an object (the star dome) centred on the active camera.</summary>
    public class FollowCamera : MonoBehaviour
    {
        void LateUpdate()
        {
            var c = Camera.main;
            if (c != null) transform.position = c.transform.position;
        }
    }
}
