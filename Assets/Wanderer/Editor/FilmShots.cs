using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Batch tool: opens the Intro scene and renders a still from each shot to Logs/film_*.png, to check the sets.</summary>
    public static class FilmShots
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/Intro.unity");
            var dir = Object.FindFirstObjectByType<IntroCutscene>();
            var cam = dir.cam;
            var mode = typeof(IntroCutscene).GetMethod("SetMode", BindingFlags.NonPublic | BindingFlags.Instance);
            var lookType = typeof(IntroCutscene).GetNestedType("Look", BindingFlags.NonPublic);
            void Mode(string m) => mode.Invoke(dir, new[] { System.Enum.Parse(lookType, m) });
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
            var outRt = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            void Shoot(string name, Vector3 p, Vector3 look, float fov)
            {
                cam.transform.position = p; cam.transform.rotation = Quaternion.LookRotation(look - p, Vector3.up); cam.fieldOfView = fov;
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                Graphics.Blit(rt, outRt);
                RenderTexture.active = outRt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes("Logs/film_" + name + ".png", tex.EncodeToPNG());
                Debug.Log("[Wanderer] film still " + name);
            }
            float er = dir.earth.localScale.x; Vector3 E = dir.earth.position;
            Mode("Space");
            if (dir.earthGreen) dir.earthGreen.gameObject.SetActive(false);
            dir.earth.gameObject.SetActive(true);
            Vector3 L = dir.sun.transform.forward;
            Vector3 nightDir = (L * 0.85f + Vector3.up * 0.35f + Vector3.Cross(Vector3.up, L).normalized * 0.4f).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, nightDir).normalized;
            foreach (float e in new[] { 0f, 1f })
            {
                Vector3 d = (nightDir + side * Mathf.Lerp(-0.42f, -0.1f, e) + Vector3.up * Mathf.Lerp(0.15f, 0.05f, e)).normalized;
                Shoot("1_night" + (int)(e * 100), E + d * er * Mathf.Lerp(3.3f, 2.5f, e), E + side * er * Mathf.Lerp(0.18f, 0.05f, e), Mathf.Lerp(36f, 32f, e));
            }
            Vector3 d0 = (nightDir + side * -0.1f + Vector3.up * 0.05f).normalized;
            Shoot("3_fall", E + d0 * er * 1.75f, Vector3.Lerp(E + side * er * 0.05f, E + d0 * er, 0.85f), 39f);
            Mode("City");
            Vector3 C = dir.citySet.position;
            Shoot("4_aerial", C + new Vector3(-15f, 120f, -255f), C + new Vector3(0f, 9f, 50f), 49f);
            Shoot("4b_aerial_low", C + new Vector3(10f, 34f, -150f), C + new Vector3(0f, 18f, 60f), 46f);
            Vector3 eye = C + new Vector3(1.4f, 1.72f, -64f);
            Shoot("5_left", eye, eye + Quaternion.Euler(-28f, -60f, 0f) * Vector3.forward * 10f, 62f);
            Shoot("6_right", eye, eye + Quaternion.Euler(6f, 70f, 0f) * Vector3.forward * 10f, 62f);
            if (dir.holo)
            {
                dir.holo.on = 1f;
                Vector3 eye2 = dir.holoOwner.position + new Vector3(-1.3f, 1.72f, -4f);
                cam.transform.position = eye2;
                typeof(FilmHolo).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(dir.holo, null);
                cam.transform.rotation = Quaternion.LookRotation(dir.holoOwner.position + Vector3.up * 1.5f - eye2);
                typeof(FilmHolo).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(dir.holo, null);
                Shoot("7_holo", eye2, dir.holoOwner.position + Vector3.up * 1.5f, 62f);
            }
            Mode("StoreFull");
            Vector3 Sf = dir.storeFull.position;
            Shoot("8a_store_full", Sf + new Vector3(-6f, 2.4f, -9f), Sf + new Vector3(0f, 1.3f, 0.3f), 42f);
            Shoot("8a_store_full_close", Sf + new Vector3(-3.4f, 1.75f, -5.2f), Sf + new Vector3(0f, 1.3f, 0.3f), 38f);
            Mode("Store");
            Vector3 St = dir.storeSet.position;
            Shoot("8_store", St + new Vector3(-6f, 2.4f, -9f), St + new Vector3(0f, 1.3f, 0.3f), 42f);
            Shoot("8b_store_close", St + new Vector3(-3.4f, 1.75f, -5.2f), St + new Vector3(0f, 1.3f, 0.3f), 38f);
            Mode("Dusk");
            Vector3 P = dir.pad.position;
            Shoot("9_pad", P + new Vector3(-50f, 14f, -55f), P + new Vector3(0f, 14f, 0f), 38f);
            Mode("Space");
            var s = dir.shipSpace;
            Shoot("10_space", s.position + s.right * 40f + s.up * 10f + s.forward * 60f, s.position, 40f);
        }
            /// <summary>Batch tool: the launch pad from the pilot's seat (cockpit view) to Logs/cockpit_*.png.</summary>
        public static void Cockpit()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/LaunchPad.unity");
            var ship = Object.FindFirstObjectByType<ShipController>();
            var m = ship.transform.Find("Wanderer (model)") ?? ship.GetComponentInChildren<LegRig>().transform.Find("Wanderer (model)");
            Transform eye = null;
            foreach (var t in ship.GetComponentsInChildren<Transform>(true)) if (t.name == "PilotEye") eye = t;
            foreach (var r in ship.GetComponentsInChildren<Renderer>(true))
            {
                bool cab = r.name.StartsWith("Cabin");
                if (cab) r.enabled = true;
                else if (r.GetComponentInParent<LegRig>() != null && !r.name.Contains("flame")) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
            foreach (var l in ship.GetComponentsInChildren<Light>(true)) if (l.name.StartsWith("CabinLamp")) l.enabled = true;
            var cam = new GameObject("shot").AddComponent<Camera>(); cam.nearClipPlane = 0.04f; cam.farClipPlane = 4000f;
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
            var outRt = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            void Shoot(string name, Vector3 p, Quaternion q, float fov)
            {
                cam.transform.SetPositionAndRotation(p, q); cam.fieldOfView = fov;
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                Graphics.Blit(rt, outRt);
                RenderTexture.active = outRt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes("Logs/cockpit_" + name + ".png", tex.EncodeToPNG());
                Debug.Log("[Wanderer] cockpit still " + name);
            }
            Quaternion R = ship.transform.rotation;
            Shoot("warmup", eye.position, R * Quaternion.Euler(4f, 0f, 0f), 70f);
            Shoot("front", eye.position, R * Quaternion.Euler(4f, 0f, 0f), 70f);
            Shoot("left", eye.position, R * Quaternion.Euler(8f, -70f, 0f), 70f);
            Shoot("right", eye.position, R * Quaternion.Euler(10f, 60f, 0f), 70f);
            Shoot("back", eye.position, R * Quaternion.Euler(22f, 160f, 0f), 75f);
            Shoot("down", eye.position, R * Quaternion.Euler(40f, 10f, 0f), 70f);
            Transform Find(string n) { foreach (var t in ship.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }
            Vector3 crew = Find("LadA_X").position + Vector3.up * 1.62f, lab = Find("LadA_B").position + Vector3.up * 0.72f + R * Vector3.forward * 0.75f;
            Vector3 stand = Find("SeatStand").position + Vector3.up * 1.62f;
            Shoot("stand_front", stand, R * Quaternion.Euler(8f, 0f, 0f), 75f);
            Shoot("stand_back", stand, R * Quaternion.Euler(20f, 180f, 0f), 75f);
            Shoot("crew_door", crew, R * Quaternion.Euler(10f, 0f, 0f), 75f);
            Shoot("crew_back", crew + R * Vector3.forward * 1.2f, R * Quaternion.Euler(10f, 180f, 0f), 75f);
            Shoot("crew_left", crew, R * Quaternion.Euler(12f, -90f, 0f), 75f);
            Shoot("lab_front", lab, R * Quaternion.Euler(12f, 0f, 0f), 75f);
            Shoot("lab_side", lab, R * Quaternion.Euler(14f, 70f, 0f), 75f);
            Vector3 lo = Find("LadOut_B").position;
            Shoot("outside_hatch", lo + R * Vector3.forward * 9f + Vector3.up * 17f, Quaternion.LookRotation(lo + Vector3.up * 16.5f - (lo + R * Vector3.forward * 9f + Vector3.up * 17f)), 50f);
        }
            /// <summary>Batch tool: the launch-pad ship with its legs at several fold stages, to Logs/legs_*.png.</summary>
        public static void Legs()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/LaunchPad.unity");
            var rig = Object.FindFirstObjectByType<LegRig>();
            var apply = typeof(LegRig).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance);
            var cam = new GameObject("shot").AddComponent<Camera>(); cam.farClipPlane = 4000f;
            var rt = new RenderTexture(1200, 900, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
            var outRt = new RenderTexture(1200, 900, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1200, 900, TextureFormat.RGB24, false);
            Vector3 c = rig.transform.position + Vector3.up * 8f;
            Vector3 eye = c + rig.transform.right * 26f + rig.transform.forward * 10f + Vector3.up * -2f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c - eye)); cam.fieldOfView = 45f;
            foreach (float f in new[] { 0f, 0f, 0.25f, 0.45f, 0.65f, 0.85f, 1f })
            {
                rig.fold = f; rig.bays = 1f; apply.Invoke(rig, null);
                Debug.Log("[LEGS] f=" + f + " rot=" + rig.legs[0].localRotation.eulerAngles + " pos=" + rig.legs[0].localPosition + " folded=" + rig.folded[0].eulerAngles + " rest=" + (rig.legRest != null && rig.legRest.Length > 0 ? rig.legRest[0].ToString() : "none") + " parentScale=" + rig.legs[0].parent.lossyScale + " n=" + rig.legs.Length);
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                Graphics.Blit(rt, outRt);
                RenderTexture.active = outRt; tex.ReadPixels(new Rect(0, 0, 1200, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes("Logs/legs_" + (int)(f * 100) + ".png", tex.EncodeToPNG());
            }
        }
    }
}
