using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Automated check of the storyline (Story.cs): intro pages, status line, a crew emergency, a black hole, calling
    /// Earth for the good and the bad ending. Screenshots go to Assets/Screenshots/story_*.png.
    /// Batch:  Unity.exe -batchmode -projectPath . -executeMethod Wanderer.EditorTools.StoryPlaytest.Run -logFile Logs/storytest.log
    /// </summary>
    [InitializeOnLoad]
    public static class StoryPlaytest
    {
        const string Flag = "wanderer_storytest";
        static double t0;
        static int step;
        static readonly List<string> log = new List<string>();
        static HashSet<string> savesBefore;

        static StoryPlaytest()
        {
            if (!EditorPrefs.GetBool(Flag)) return;
            EditorApplication.update += Tick;
        }

        [MenuItem("Wanderer/Tests/Story playtest")]
        public static void Run()
        {
            EditorPrefs.SetBool(Flag, true);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/KeplerAsh.unity");
            EditorApplication.EnterPlaymode();
        }

        static void Say(string s) { log.Add(s); Debug.Log("[storytest] " + s); }

        static object Call(string method, params object[] args)
        {
            var m = typeof(Story).GetMethod(method, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return m.Invoke(m.IsStatic ? null : Story.I, args);
        }

        static void ClosePages()
        {
            typeof(Story).GetField("pages", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(Story.I, null);
            ((UnityEngine.UI.Image)typeof(Story).GetField("screen", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Story.I)).gameObject.SetActive(false);
            Time.timeScale = 1f;
        }

        static void Page(int i)
        {
            typeof(Story).GetField("pageIdx", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(Story.I, i);
            typeof(Story).GetField("screenOpen", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(Story.I, 5f);
            Call("ShowPage");
        }

        static Camera uiCam;
        static float gameT0; static double year0;

        static void Shot(string name)
        {
            var cam = Camera.main;
            if (cam == null) { Say("no camera for " + name); return; }
            var rt = new RenderTexture(1600, 900, 24);
            var old = cam.targetTexture;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = old;
            uiCam.targetTexture = rt; uiCam.Render(); uiCam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory("Assets/Screenshots");
            File.WriteAllBytes("Assets/Screenshots/story_" + name + ".png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); rt.Release();
            Say("shot " + name + " (" + SceneManager.GetActiveScene().name + ")");
        }

        /// <summary>Overlay canvases don't show in a camera render: draw them with a separate UI camera for the shots.</summary>
        static void CanvasesToCamera()
        {
            if (uiCam == null)
            {
                var go = new GameObject("Test UI camera");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.transform.position = new Vector3(0f, -9000f, 0f);
                uiCam = go.AddComponent<Camera>();
                uiCam.clearFlags = CameraClearFlags.Depth; uiCam.cullingMask = 1 << 31; uiCam.nearClipPlane = 0.1f; uiCam.farClipPlane = 10f;
                uiCam.enabled = false;
            }
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && (c.renderMode == RenderMode.ScreenSpaceOverlay || c.worldCamera != uiCam))
                {
                    c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = uiCam; c.planeDistance = 1f;
                    foreach (var t in c.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 31;
                }
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (t0 <= 0) { t0 = EditorApplication.timeSinceStartup; step = 0; }
            double t = EditorApplication.timeSinceStartup - t0;
            CanvasesToCamera();
            try
            {
                switch (step)
                {
                    case 0: if (t < 6) return; savesBefore = new HashSet<string>(Directory.GetFiles(SaveSystem.Dir)); Call("Show", (object)Call("Intro"), null, "any key  -  begin"); break;
                    case 1: if (t < 7.5) return; Shot("intro1"); Page(1); break;
                    case 2: if (t < 8.5) return; Shot("intro2_crew"); Page(2); break;
                    case 3: if (t < 9.5) return; Shot("intro3_time"); ClosePages(); break;
                    case 4: if (t < 11) return; Shot("hud_kepler"); Story.AdminCrisis(); break;
                    case 5: if (t < 13) return; Shot("crisis");
                        Say("crew before timeout: " + Story.CrewLeft + " crisis field=" + typeof(Story).GetField("crisis", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Story.I));
                        typeof(Story).GetField("crisisT", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(Story.I, 0.01f); break;
                    case 6: if (t < 14) return; Say("crew after timeout: " + Story.CrewLeft); Shot("crew_died");
                        GameState.crewAlive = new[] { true, true, true };
                        GameState.missions.Clear(); GameState.counts.Clear();
                        GameState.system = 0;
                        SceneManager.LoadScene("Verdis"); break;
                    case 7: if (t < 22) return; Shot("hud_verdis");
                        Say("mission reward Verdis home: " + Story.MissionReward("Verdis") + "  crops=" + GameState.crops);
                        GameState.system = 2;
                        Say("mission reward Verdis near black hole: " + Story.MissionReward("Verdis") + "  crops=" + GameState.crops + "  tag=" + GameState.WorldTag("Verdis"));
                        GameState.system = 0; GameState.crops = 0; GameState.earthYear = 2310f;
                        SceneManager.LoadScene(GameState.SpaceScene); break;
                    case 8: if (t < 30) return;
                    {
                        var ship = UnityEngine.Object.FindFirstObjectByType<SpaceFlight>();
                        SpacePlanet earth = null;
                        foreach (var p in UnityEngine.Object.FindObjectsByType<SpacePlanet>(FindObjectsSortMode.None)) if (p.sceneName == "Earth") earth = p;
                        Say("space: ship " + (ship != null) + " earth " + (earth != null));
                        if (ship != null && earth != null)
                        {
                            Vector3 dir = (Vector3.up * 0.3f + Vector3.right).normalized;
                            ship.transform.position = earth.Centre + dir * (earth.radius * 2.2f);
                            ship.transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
                            ship.Velocity = Vector3.zero;
                        }
                        break;
                    }
                    case 9: if (t < 33) return; Say("near Earth: " + Call("NearEarth")); Shot("near_earth"); Call("CallEarth"); break;
                    case 10: if (t < 34.5) return; Shot("call_earth_short"); Story.AdminResources(); Story.AdminResources(); Story.AdminResources(); GameState.water += 5; Say("resources " + Story.Resources);
                        Call("CallEarth"); break;
                    case 11: if (t < 36) return; Say("ending " + GameState.ending + " showing " + Story.Showing); Shot("good1"); Page(2); break;
                    case 12: if (t < 37) return; Shot("good3"); ClosePages(); GameState.ending = 0; GameState.earthYear = 2361f; Call("CallEarth"); break;
                    case 13: if (t < 38.5) return; Say("ending " + GameState.ending); Shot("bad1"); Page(1); break;
                    case 14: if (t < 39.5) return; Shot("bad2"); ClosePages(); GameState.ending = 0; GameState.earthYear = 2320f;
                        Story.ThroughBlackHole(); GameState.system = 1; Say("after black hole year " + GameState.earthYear.ToString("0.0") + " fuel " + GameState.fuel.ToString("0")); break;
                    case 15: if (t < 41.5) return; Shot("black_hole_crisis");
                        gameT0 = Time.time; year0 = GameState.earthYear; break;
                    case 16: if (t < 47.5) return; Say("near the black hole: " + (Time.time - gameT0).ToString("0.00") + " s of game time -> +" + (GameState.earthYear - year0).ToString("0.0000") + " Earth years (expect +" + ((Time.time - gameT0) / 60f).ToString("0.0000") + ")");
                        Finish(); break;
                    default: return;
                }
            }
            catch (Exception e) { Say("FAIL at step " + step + ": " + e); step = 99; Finish(); return; }
            step++;
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            EditorPrefs.DeleteKey(Flag);
            if (savesBefore != null)
                foreach (var f in Directory.GetFiles(SaveSystem.Dir)) if (!savesBefore.Contains(f)) { File.Delete(f); Say("removed test save " + Path.GetFileName(f)); }
            File.WriteAllLines("Logs/storytest_result.txt", log);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
