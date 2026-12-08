using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Batch tool: the take-off exhaust trail simulated and rendered from the chase camera (Logs/trail_*.png).</summary>
    public static class TrailShot
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/LaunchPad.unity");
            var ship = Object.FindFirstObjectByType<ShipController>();
            var fx = ship.gameObject.AddComponent<AscentFX>();
            fx.Init(ship, ship.groundDust.GetComponent<ParticleSystemRenderer>().sharedMaterial, ship.spaceAltitude);
            var trail = (ParticleSystem)typeof(AscentFX).GetField("trail", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(fx);
            var em = trail.emission; em.rateOverTime = 100f;
            var m = trail.main; m.startSize = new ParticleSystem.MinMaxCurve(8f, 14f);
            trail.Clear();
            Vector3 basePos = ship.transform.position;
            for (int i = 0; i < 200; i++)        // the ship climbs 60 m/s, the trail is left behind
            {
                trail.transform.position = basePos + Vector3.up * (2f + i * 0.05f * 60f);
                trail.Simulate(0.05f, true, false, false);
            }
            Debug.Log("[TRAIL] particles " + trail.particleCount + " mat " + trail.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader.name);
            var cam = new GameObject("shot").AddComponent<Camera>(); cam.farClipPlane = 6000f;
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
            var outRt = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            void Shoot(string name, Vector3 p, Vector3 look)
            {
                cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(look - p)); cam.fieldOfView = 60f;
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                Graphics.Blit(rt, outRt);
                RenderTexture.active = outRt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes("Logs/trail_" + name + ".png", tex.EncodeToPNG());
            }
            Vector3 top = basePos + Vector3.up * 600f;
            Shoot("warm", top + new Vector3(-40f, 20f, -40f), top - Vector3.up * 30f);
            Shoot("chase", top + new Vector3(-40f, 20f, -40f), top - Vector3.up * 30f);
            Shoot("ground", basePos + new Vector3(-500f, 10f, -500f), basePos + Vector3.up * 300f);
        }
    }
}
