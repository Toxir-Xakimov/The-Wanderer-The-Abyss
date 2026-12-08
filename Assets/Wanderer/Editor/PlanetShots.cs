using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Rebuilds the Space scene and photographs every planet from space (half lit, so the terminator, night lights
    /// and air glow show), plus a low pass over Earth's limb. Saves Assets/Screenshots/planet_*.png.
    /// Batch:  Unity.exe -batchmode -projectPath . -executeMethod Wanderer.EditorTools.PlanetShots.Run -logFile Logs/planetshots.log
    /// </summary>
    public static class PlanetShots
    {
        [MenuItem("Wanderer/Tests/Planet photos")]
        public static void Run()
        {
            var log = new List<string>();
            try
            {
                if (!Application.isBatchMode || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nobuild") < 0) PlanetBuilder.BuildSpace();
                EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/Space.unity");
                var sun = Object.FindFirstObjectByType<Light>();
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) sun = l;
                var camGo = new GameObject("Photo camera"); var cam = camGo.AddComponent<Camera>();
                cam.nearClipPlane = 1f; cam.farClipPlane = 2000000f; cam.fieldOfView = 40f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
                var cd = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam); cd.renderPostProcessing = true;
                foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c != cam) c.enabled = false;
                foreach (var p in Object.FindObjectsByType<SpacePlanet>(FindObjectsSortMode.None))
                {
                    Vector3 pos = p.transform.position; float R = p.radius;
                    Vector3 toPlanet = pos.normalized;                                  // the sun sits at the origin
                    sun.transform.rotation = Quaternion.LookRotation(toPlanet);
                    // stand on the sunward side, swung 62 degrees round so the night side shows on the right
                    Vector3 side = Quaternion.AngleAxis(62f, Vector3.up) * -toPlanet;
                    cam.transform.position = pos + (side + Vector3.up * 0.25f).normalized * R * 3.3f;
                    cam.transform.LookAt(pos);
                    Shot(cam, "planet_" + p.name.Replace("-", "").ToLowerInvariant(), log);
                    if (p.name == "Earth" || p.name == "Kepler-Ash")
                    {
                        // low over the limb at dusk: air glow, clouds, the city lights coming on
                        Vector3 up = (toPlanet * 0.8f + side * 0.6f + Vector3.up * 0.2f).normalized;   // over the night side, near dusk
                        cam.transform.position = pos + up * R * 1.9f;
                        cam.transform.LookAt(pos);
                        cam.fieldOfView = 50f;
                        Shot(cam, "planet_" + p.name.Replace("-", "").ToLowerInvariant() + "_limb", log);
                        cam.fieldOfView = 40f;
                    }
                }
            }
            catch (System.Exception e) { log.Add("ERR " + e); }
            File.WriteAllLines("Logs/planetshots_result.txt", log);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static void Shot(Camera cam, string name, List<string> log)
        {
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory("Assets/Screenshots");
            File.WriteAllBytes("Assets/Screenshots/" + name + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release();
            log.Add("shot " + name);
        }
    }
}
