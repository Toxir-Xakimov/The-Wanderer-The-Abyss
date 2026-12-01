using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// A planet seen from space. Knows its walkable scene and how points on the globe map onto that scene's map
    /// (the map is a patch of the surface centred on 'siteDir').
    /// </summary>
    public class SpacePlanet : MonoBehaviour
    {
        public string sceneName;
        public float radius = 3000f;
        public float atmosphere = 1200f;           // thickness of the air above the globe
        public Vector3 siteDir = Vector3.up;       // centre of the walkable map, as a direction from the planet centre
        public Color hazeColor = new Color(0.85f, 0.7f, 0.55f);
        public float gravity = 6f;                  // at the surface
        public float mapHalf = 800f;               // arrival points are kept inside this square

        public Vector3 Centre => transform.position;

        /// <summary>Local frame (east, up, north) at a surface direction, consistent with the map's axes.</summary>
        public void FrameAt(Vector3 u, out Vector3 east, out Vector3 north)
        {
            Vector3 up0 = siteDir.normalized;
            Vector3 east0 = Vector3.Cross(Vector3.up, up0);
            if (east0.sqrMagnitude < 1e-4f) east0 = Vector3.right;
            east0.Normalize();
            east = (east0 - u * Vector3.Dot(east0, u)).normalized;
            north = Vector3.Cross(east, u);
        }

        public Vector2 MapPosition(Vector3 worldPos)
        {
            Vector3 u = (worldPos - Centre).normalized;
            Vector3 up0 = siteDir.normalized;
            Vector3 east0, north0;
            FrameAt(up0, out east0, out north0);
            float d = Mathf.Max(0.25f, Vector3.Dot(u, up0));
            Vector2 m = new Vector2(Vector3.Dot(u, east0), Vector3.Dot(u, north0)) / d * radius;
            m.x = Mathf.Clamp(m.x, -mapHalf, mapHalf);
            m.y = Mathf.Clamp(m.y, -mapHalf, mapHalf);
            return m;
        }

        public Vector3 SurfaceDir(Vector2 map)
        {
            Vector3 up0 = siteDir.normalized, east0, north0;
            FrameAt(up0, out east0, out north0);
            return (up0 + east0 * (map.x / radius) + north0 * (map.y / radius)).normalized;
        }
    }
}
