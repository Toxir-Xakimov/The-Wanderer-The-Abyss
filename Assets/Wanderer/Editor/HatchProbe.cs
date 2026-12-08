using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Batch probe: what blocks the way between the crew deck and the hull ladder (Logs/hatch_probe.txt).</summary>
    public static class HatchProbe
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/LaunchPad.unity");
            var sb = new System.Text.StringBuilder();
            Ladder lad = null;
            foreach (var l in Object.FindObjectsByType<Ladder>(FindObjectsSortMode.None)) if (l.name.Contains("LadOut")) lad = l;
            var door = Object.FindFirstObjectByType<HatchDoor>();
            if (lad == null || door == null) { Debug.Log("[PROBE] missing ladder/door"); return; }
            void Dump(string tag)
            {
                Physics.SyncTransforms();
                sb.AppendLine("== " + tag);
                sb.AppendLine("ladder bottom " + lad.Bottom + " top " + lad.Top + " out " + lad.Out + " exit " + lad.Exit + " topHang " + lad.TopHang);
                foreach (var bc in door.GetComponentsInChildren<BoxCollider>(true)) sb.AppendLine("door collider " + bc.name + " " + bc.bounds);
                sb.AppendLine("hatch use " + door.transform.TransformPoint(door.use));
                // standing capsule at the exit point
                Vector3 feet = lad.Exit;
                foreach (var c in Physics.OverlapCapsule(feet + Vector3.up * 0.35f, feet + Vector3.up * 1.45f, 0.35f))
                    sb.AppendLine("  at exit overlaps: " + c.name + " (" + c.GetType().Name + ") " + c.bounds);
                // walk from the exit out to the ladder's top: what is hit
                Vector3 to = lad.TopHang - feet; to.y = 0f;
                foreach (var h in Physics.CapsuleCastAll(feet + Vector3.up * 0.4f, feet + Vector3.up * 1.4f, 0.34f, to.normalized, to.magnitude + 0.5f))
                    sb.AppendLine("  walking out hits: " + h.collider.name + " at " + h.point + " dist " + h.distance.ToString("F2") + " normal " + h.normal);
                // floor under the exit
                if (Physics.Raycast(feet + Vector3.up * 1f, Vector3.down, out var fh, 3f)) sb.AppendLine("  floor under exit: " + fh.collider.name + " y " + fh.point.y.ToString("F2"));
                else sb.AppendLine("  NO FLOOR under exit");
                // how deep the standing capsule sits in each collider there
                var tmp = new GameObject("probe capsule"); var cap = tmp.AddComponent<CapsuleCollider>(); cap.radius = 0.35f; cap.height = 1.8f; cap.center = new Vector3(0f, 0.9f, 0f);
                foreach (var pt in new[] { feet, Vector3.Lerp(feet, new Vector3(lad.TopHang.x, feet.y, lad.TopHang.z), 0.5f) })
                {
                    tmp.transform.position = pt; Physics.SyncTransforms();
                    foreach (var c in Physics.OverlapCapsule(pt + Vector3.up * 0.35f, pt + Vector3.up * 1.45f, 0.35f))
                        if (Physics.ComputePenetration(cap, pt, Quaternion.identity, c, c.transform.position, c.transform.rotation, out Vector3 dir, out float dist))
                            sb.AppendLine("  capsule at " + pt + " in " + c.name + " by " + dist.ToString("F3") + " push " + dir);
                }
                Object.DestroyImmediate(tmp);
                // straight lines out at knee, chest and head height
                foreach (float hy in new[] { 0.2f, 0.5f, 1.0f, 1.7f })
                {
                    Vector3 o = feet + Vector3.up * hy; Vector3 dd = new Vector3(lad.TopHang.x, feet.y + hy, lad.TopHang.z) - o;
                    sb.AppendLine("  ray at +" + hy + ": " + (Physics.Raycast(o, dd.normalized, out var rh, dd.magnitude) ? rh.collider.name + " at " + rh.point + " d " + rh.distance.ToString("F2") : "clear"));
                    foreach (float side in new[] { -0.35f, 0.35f })
                    {
                        Vector3 sd = Vector3.Cross(Vector3.up, dd.normalized) * side;
                        sb.AppendLine("     side " + side + ": " + (Physics.Raycast(o + sd, dd.normalized, out var sh2, dd.magnitude) ? sh2.collider.name + " d " + sh2.distance.ToString("F2") : "clear"));
                    }
                }
                for (float k = 0f; k <= 1.01f; k += 0.125f)
                {
                    Vector3 p = Vector3.Lerp(feet, new Vector3(lad.TopHang.x, feet.y, lad.TopHang.z), k);
                    sb.AppendLine("  floor at k " + k + ": " + (Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out var gh, 2f) ? gh.collider.name + " y " + gh.point.y.ToString("F2") : "none"));
                }
                // head room along the way
                for (float k = 0f; k <= 1.01f; k += 0.25f)
                {
                    Vector3 p = Vector3.Lerp(feet, new Vector3(lad.TopHang.x, feet.y, lad.TopHang.z), k);
                    bool up = Physics.Raycast(p + Vector3.up * 0.5f, Vector3.up, out var uh, 3f);
                    sb.AppendLine("  k " + k + " p " + p + " ceiling " + (up ? uh.collider.name + " y " + uh.point.y.ToString("F2") : "none"));
                }
            }
            Physics.SyncTransforms();
            foreach (var l in Object.FindObjectsByType<Ladder>(FindObjectsSortMode.None)) sb.AppendLine("SAFE " + l.name + " exit " + l.Exit + " -> " + l.SafeExit() + " moved " + (l.SafeExit() - l.Exit).magnitude.ToString("F2"));
            Dump("door closed");
            door.hinge.localRotation = door.openRot;
            Dump("door open");
            System.IO.File.WriteAllText("Logs/hatch_probe.txt", sb.ToString());
            Debug.Log("[PROBE] done");
        }
    }
}
