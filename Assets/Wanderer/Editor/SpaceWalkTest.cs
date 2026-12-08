using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Round 10 check (batch): in the Space scene, get up from the seat, look about from your eyes
    /// (Logs/spacewalk_*.png), drift a while, sit back down; logs whether space stayed where it should.</summary>
    public static class SpaceWalkTest
    {
        static object Call(object o, string m, params object[] a) => o.GetType().GetMethod(m, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).Invoke(o, a);

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/Space.unity");
            var flight = Object.FindFirstObjectByType<SpaceFlight>();
            var helm = Object.FindFirstObjectByType<ShipController>(FindObjectsInactive.Include);
            void Set(object o, string f, object v) => o.GetType().GetField(f, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, v);
            Set(flight, "helm", helm); Set(flight, "planets", Object.FindObjectsByType<SpacePlanet>(FindObjectsSortMode.None)); Set(flight, "aim", flight.transform.rotation);
            Call(helm, "Start");
            flight.Velocity = flight.transform.forward * 300f;
            // the crew, as Crew.cs puts them aboard
            for (int i = 0; i < 3; i++)
            {
                var pf = Resources.Load<GameObject>("Crew/Crew" + i); if (pf == null) continue;
                var go = Object.Instantiate(pf); go.name = "Crew" + i; go.GetComponent<CrewMember>().Init(helm, i);
            }
            var planet = Object.FindFirstObjectByType<SpacePlanet>();
            Vector3 rel0 = planet.Centre - flight.transform.position, true0 = flight.TruePosition;
            Debug.Log("[WALK] before: ship " + flight.transform.position + " hull up " + helm.transform.up + " planet rel " + rel0);
            Call(flight, "StandUp");
            Vector3 rel1 = SpaceFrame.DirToTrue(planet.Centre - flight.transform.position);
            Debug.Log("[WALK] standing: ship " + flight.transform.position + " hull up " + helm.transform.up.ToString("F3") + " planet rel (true) " + rel1 + " err " + (rel1 - rel0).magnitude + " walking " + flight.Walking + " pilot " + helm.pilot.transform.position.ToString("F2") + " active " + helm.pilot.gameObject.activeSelf);
            foreach (var m in Object.FindObjectsByType<CrewMember>(FindObjectsSortMode.None)) Debug.Log("[WALK] crew " + m.name + " at " + m.transform.position.ToString("F2") + " active " + m.gameObject.activeInHierarchy);

            var cam = helm.pilot.GetComponentInChildren<Camera>(true);
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
            var outRt = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            void Shoot(string n, float yaw, float pitch)
            {
                cam.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                Graphics.Blit(rt, outRt); RenderTexture.active = outRt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes("Logs/spacewalk_" + n + ".png", tex.EncodeToPNG());
            }
            float y0 = helm.transform.eulerAngles.y;
            Shoot("warm", y0, 0f);
            for (int k = 0; k < 4; k++) Shoot("look" + k, y0 + k * 90f, 5f);
            Shoot("down", y0, 60f);

            for (int i = 0; i < 50; i++) Call(flight, "Drift", 0.1f);
            Vector3 trueNow = flight.TruePosition;
            Debug.Log("[WALK] after 5 s drift: ship stays at " + flight.transform.position + ", true moved " + (trueNow - true0).magnitude.ToString("F1") + " m (expect ~1500)");
            try { helm.BackToSeat(); } catch (System.Exception e) { Debug.Log("[WALK] (HUD needs play mode) " + e.GetType().Name); if (flight.Walking) flight.Resume(); }
            Debug.Log("[WALK] seated: walking " + flight.Walking + " frame active " + SpaceFrame.Active + " ship " + flight.transform.position + " true " + trueNow + " hull up " + helm.transform.up.ToString("F3") + " pilot active " + helm.pilot.gameObject.activeSelf
                      + " planet rel " + (planet.Centre - flight.transform.position) + " vs " + (rel0 - (trueNow - true0)));
        }
    }
}
