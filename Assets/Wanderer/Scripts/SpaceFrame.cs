using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wanderer
{
    /// <summary>
    /// Walking about inside the ship in space (owner, round 10). The ship's decks are stacked along its length, and in
    /// space it flies lying on its side. So while you are up and walking, the whole scene - sun, planets, stars, the
    /// ship - is turned and shifted round the ship in one go (you see nothing change): the ship then stands upright like
    /// on a planet, at the origin, and stays there while the rest of space slides past it. Sitting back down puts
    /// everything back. "True" coordinates are the scene's own (the sun at the origin).
    /// </summary>
    public static class SpaceFrame
    {
        public static Quaternion R = Quaternion.identity;
        public static Vector3 T;
        public static bool Active;

        public static Vector3 ToTrue(Vector3 p) => Quaternion.Inverse(R) * (p - T);
        public static Vector3 FromTrue(Vector3 p) => R * p + T;
        public static Vector3 DirToTrue(Vector3 d) => Quaternion.Inverse(R) * d;
        public static Vector3 DirFromTrue(Vector3 d) => R * d;
        public static Quaternion RotToTrue(Quaternion q) => Quaternion.Inverse(R) * q;
        /// <summary>Where the sun is now.</summary>
        public static Vector3 Sun => T;

        /// <summary>A new scene: forget any old frame (nothing is moved).</summary>
        public static void Forget() { R = Quaternion.identity; T = Vector3.zero; Active = false; }

        /// <summary>Turn everything in the scene by r (about the origin), then shift it by t.</summary>
        public static void Apply(Quaternion r, Vector3 t)
        {
            foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (go.GetComponent<Canvas>() != null) continue;
                var tr = go.transform;
                tr.SetPositionAndRotation(r * tr.position + t, r * tr.rotation);
            }
            R = r * R; T = r * T + t;
            Active = Quaternion.Angle(R, Quaternion.identity) > 0.001f || T.sqrMagnitude > 1e-6f;
            Physics.SyncTransforms();
        }

        public static void Shift(Vector3 t) { if (t.sqrMagnitude > 0f) Apply(Quaternion.identity, t); }

        /// <summary>Everything back where it really is.</summary>
        public static void Reset()
        {
            if (Active) { var ri = Quaternion.Inverse(R); Apply(ri, -(ri * T)); }
            Forget();
        }
    }
}
