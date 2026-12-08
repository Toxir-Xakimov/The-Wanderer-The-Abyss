using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Batch tool: checks the ship's floors with physics rays (why would you fall through?).</summary>
    public static class ShipProbe
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/LaunchPad.unity");
            var ship = Object.FindFirstObjectByType<ShipController>();
            Physics.SyncTransforms();
            Transform F(string n) { foreach (var t in ship.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }
            foreach (var mc in ship.GetComponentsInChildren<MeshCollider>(true))
                Debug.Log($"[PROBE] collider {mc.name} enabled={mc.enabled} active={mc.gameObject.activeInHierarchy} tris={(mc.sharedMesh ? mc.sharedMesh.triangles.Length / 3 : -1)} readable={(mc.sharedMesh ? mc.sharedMesh.isReadable : false)} layer={mc.gameObject.layer} bounds={mc.bounds}");
            foreach (var c in ship.GetComponentsInChildren<Collider>(true)) if (!(c is MeshCollider)) Debug.Log($"[PROBE] other {c.GetType().Name} {c.name} {c.bounds}");
            var rb = ship.GetComponent<Rigidbody>(); Debug.Log("[PROBE] rb " + (rb ? rb.isKinematic.ToString() : "none"));
            var st = F("SeatStand"); Debug.Log("[PROBE] SeatStand " + (st ? st.position.ToString("F3") : "null") + " ship " + ship.transform.position.ToString("F3"));
            foreach (var n in new[] { "SeatStand", "LadB_X", "LadA_X", "LadB_B", "LadA_B", "PilotEye" })
            {
                var t = F(n); if (!t) { Debug.Log("[PROBE] no " + n); continue; }
                Vector3 o = t.position + Vector3.up * 1.0f;
                var hits = Physics.RaycastAll(o, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                string s = ""; foreach (var h in hits) s += $" {h.collider.name}@{h.point.y:F2}";
                Debug.Log($"[PROBE] down from {n} {o.ToString("F2")}:{s}");
            }
            var pl = Object.FindFirstObjectByType<AstronautController>(FindObjectsInactive.Include);
            if (pl) { var cc = pl.GetComponent<CharacterController>(); Debug.Log($"[PROBE] cc h={cc.height} r={cc.radius} c={cc.center} step={cc.stepOffset} skin={cc.skinWidth} pos={pl.transform.position}"); }
        }
    }
}
