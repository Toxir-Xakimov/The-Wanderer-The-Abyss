using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Builds the Intro sets, plays the film and saves frames from each shot to Assets/Screenshots/intro_*.png.
    /// Batch:  Unity.exe -batchmode -projectPath . -executeMethod Wanderer.EditorTools.CutsceneTest.Run -logFile Logs/introtest.log
    /// </summary>
    public static class CutsceneTest
    {
        static readonly float[] At = { 3.5f, 7.5f, 12f, 16.5f, 20.5f, 27.5f, 31.5f, 34f, 38.5f, 46f, 49f };
        static int next;
        static Camera uiCam;
        static readonly List<string> log = new List<string>();

        [MenuItem("Wanderer/Tests/Intro cutscene")]
        public static void Run()
        {
            CutsceneBuilder.Build();
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/Intro.unity");
            next = 0;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            Application.logMessageReceived += (m, st, type) => { if (type == LogType.Exception || type == LogType.Error) log.Add("ERR " + m); };
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Intro") { log.Add("left the Intro at " + Time.timeSinceLevelLoad); Done(); return; }
            CanvasesToCamera();
            if (next < At.Length && Time.timeSinceLevelLoad >= At[next])
            {
                Shot("intro_" + next.ToString("00"));
                next++;
                if (next >= At.Length) Done();
            }
        }

        static void Done()
        {
            EditorApplication.update -= Tick;
            File.WriteAllLines("Logs/introtest_result.txt", log);
            if (Application.isBatchMode) EditorApplication.Exit(0); else EditorApplication.ExitPlaymode();
        }

        static void CanvasesToCamera()
        {
            if (uiCam == null)
            {
                var go = new GameObject("Test UI camera"); Object.DontDestroyOnLoad(go);
                go.transform.position = new Vector3(0f, -90000f, 0f);
                uiCam = go.AddComponent<Camera>(); uiCam.clearFlags = CameraClearFlags.Depth; uiCam.cullingMask = 1 << 31; uiCam.nearClipPlane = 0.1f; uiCam.farClipPlane = 10f;
                uiCam.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
            }
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && (c.renderMode == RenderMode.ScreenSpaceOverlay || c.worldCamera != uiCam))
                {
                    c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = uiCam; c.planeDistance = 1f;
                    foreach (var t in c.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 31;
                }
        }

        static void Shot(string name)
        {
            var cam = Camera.main;
            if (cam == null) { log.Add("no camera " + name); return; }
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            var stack = cam.GetUniversalAdditionalCameraData().cameraStack;
            if (!stack.Contains(uiCam)) stack.Add(uiCam);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory("Assets/Screenshots");
            File.WriteAllBytes("Assets/Screenshots/" + name + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release();
            log.Add("shot " + name + " t=" + Time.timeSinceLevelLoad.ToString("0.0") + " cam " + cam.transform.position);
            foreach (var n in new[] { "Earth", "Kepler-Ash" })
            {
                var g = GameObject.Find(n); if (g == null) { log.Add("  " + n + " missing"); continue; }
                var r = g.GetComponent<Renderer>();
                log.Add("  " + n + " active=" + g.activeInHierarchy + " angle=" + Vector3.Angle(cam.transform.forward, g.transform.position - cam.transform.position).ToString("0") + " dist=" + (g.transform.position - cam.transform.position).magnitude.ToString("0") + " far=" + cam.farClipPlane + " fov=" + cam.fieldOfView.ToString("0"));
            }
        }
    }
}
