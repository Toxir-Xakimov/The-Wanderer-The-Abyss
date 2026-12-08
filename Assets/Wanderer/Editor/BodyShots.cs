using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Batch tool: stills of the first-person body (standing, walking, on the hull ladder) to Logs/body_*.png.</summary>
    public static class BodyShots
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/LaunchPad.unity");
            var ship = Object.FindFirstObjectByType<ShipController>();
            var a = Object.FindFirstObjectByType<AstronautController>(FindObjectsInactive.Include);
            var body = a.GetComponentInChildren<FirstPersonBody>(true);
            Debug.Log("[BODY] body " + (body != null));
            if (body == null) return;
            foreach (var r in ship.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("Cabin")) r.enabled = true;
            a.gameObject.SetActive(true);
            body.Setup(); body.assumeGrounded = true;
            var cam = new GameObject("shot").AddComponent<Camera>(); cam.nearClipPlane = 0.05f; cam.farClipPlane = 4000f;
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
            var outRt = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            void Shoot(string name, Vector3 p, Quaternion q, float fov)
            {
                cam.transform.SetPositionAndRotation(p, q); cam.fieldOfView = fov;
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                Graphics.Blit(rt, outRt);
                RenderTexture.active = outRt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes("Logs/body_" + name + ".png", tex.EncodeToPNG());
            }
            Vector3 Eye() => a.transform.position + Vector3.up * 1.65f;
            var vel = typeof(AstronautController).GetField("velocity", BindingFlags.NonPublic | BindingFlags.Instance);
            void PoseN() { for (int i = 0; i < 3; i++) body.Pose(1f); }
            void Dump(string tag)
            {
                string o = "[BODY] " + tag + " feet " + a.transform.position.ToString("F2");
                foreach (var n in new[] { "Hips", "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftArm", "LeftForeArm", "LeftHand", "Spine1", "Head" })
                    foreach (var t in body.GetComponentsInChildren<Transform>(true)) if (t.name == n) { o += " | " + n + " " + (t.position - a.transform.position).ToString("F2") + " s" + t.lossyScale.x.ToString("F2"); break; }
                Debug.Log(o);
            }
            Dump("rest");

            // standing on the pad, looking down
            a.transform.position = ship.transform.position + new Vector3(-6f, 0.06f, -5f);
            a.transform.rotation = Quaternion.Euler(0f, 40f, 0f);
            Physics.SyncTransforms(); PoseN();
            Dump("stand");
            Shoot("warmup", Eye(), a.transform.rotation * Quaternion.Euler(60f, 0f, 0f), 70f);
            Shoot("stand_down", Eye(), a.transform.rotation * Quaternion.Euler(62f, 0f, 0f), 70f);
            Shoot("stand_side", a.transform.position + a.transform.rotation * new Vector3(2.4f, 1.2f, 0.6f), Quaternion.LookRotation(a.transform.position + Vector3.up * 0.9f - (a.transform.position + a.transform.rotation * new Vector3(2.4f, 1.2f, 0.6f))), 45f);
            // walking: mid-stride
            vel.SetValue(a, a.transform.forward * 4.2f);
            foreach (float ph in new[] { 0.5f, 1.0f, 1.5f })
            {
                a.StepPhase = ph; PoseN(); Dump("walk" + ph);
                Vector3 side = a.transform.position + a.transform.rotation * new Vector3(2.6f, 1.1f, 0.3f);
                Shoot("walk_side_" + (int)(ph * 10), side, Quaternion.LookRotation(a.transform.position + Vector3.up * 0.9f - side), 45f);
            }
            a.StepPhase = 0.5f; PoseN();
            Shoot("walk_down", Eye(), a.transform.rotation * Quaternion.Euler(55f, 0f, 0f), 70f);
            vel.SetValue(a, Vector3.zero);

            // on the hull ladder, halfway up, then at the top in front of the hatch
            Ladder lo = null;
            foreach (var l in ship.GetComponentsInChildren<Ladder>(true)) if (l.name.Contains("LadOut")) lo = l;
            foreach (float k in new[] { 0.45f, 0.5f, 1f })
            {
                Vector3 hang = lo.Bottom + (lo.Top - lo.Bottom) * k + lo.Out * Ladder.HangOut - Vector3.up * 0.9f;
                a.transform.position = hang;
                a.transform.rotation = Quaternion.LookRotation(-new Vector3(lo.Out.x, 0f, lo.Out.z));
                a.StartClimbing(lo);
                PoseN();
                string tag = "climb" + (int)(k * 100);
                Shoot(tag + "_up", Eye(), a.transform.rotation * Quaternion.Euler(-25f, 0f, 0f), 70f);
                Shoot(tag + "_down", Eye(), a.transform.rotation * Quaternion.Euler(55f, 0f, 0f), 70f);
                Vector3 side = a.transform.position + a.transform.rotation * new Vector3(2.6f, 1.2f, -2.2f);
                Shoot(tag + "_side", side, Quaternion.LookRotation(a.transform.position + Vector3.up * 0.9f - side), 50f);
                a.StopClimbing(false);
            }
            Debug.Log("[BODY] done");
        }
    }
}
