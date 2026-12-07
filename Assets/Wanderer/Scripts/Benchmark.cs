using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Wanderer
{
    /// <summary>
    /// Automatic performance test, started with <c>Wanderer.exe -benchmark</c> (optionally <c>-bench-world Earth</c>).
    /// Loads a world, flies a camera along the same stretch of ground again and again, and each time switches one
    /// feature off (grass, trees, shadows, ...). The difference to the full run is what that feature costs.
    /// Results go to benchmark.txt next to the exe, then the game quits. Does nothing in a normal start.
    /// </summary>
    public class Benchmark : MonoBehaviour
    {
        const float Warmup = 20f, PassTime = 10f, PathRadius = 150f, PathArc = 70f, EyeHeight = 1.8f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-benchmark") < 0) return;
            string world = "Earth";
            int wi = Array.IndexOf(args, "-bench-world");
            if (wi >= 0 && wi + 1 < args.Length) world = args[wi + 1];
            var go = new GameObject("Benchmark");
            DontDestroyOnLoad(go);
            go.AddComponent<Benchmark>().world = world;
        }

        string world;
        Camera cam;
        Vector3 center;
        float pathT;
        Terrain terrain;
        readonly List<float> frames = new List<float>(4096);
        readonly StringBuilder report = new StringBuilder();

        ProfilerRecorder mainThread, batches, setPass, triangles;

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Admin.Invincible = true;
            GameState.arriving = false;
            SceneManager.LoadScene(world);
            yield return null;
            yield return null;

            mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");

            SetUpCamera();
            terrain = Terrain.activeTerrain;
            report.AppendLine("Wanderer benchmark  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "  world " + world);
            report.AppendLine(SystemInfo.graphicsDeviceName + "  |  " + SystemInfo.processorType + "  |  " + Screen.width + "x" + Screen.height + "  quality " + Settings.Quality);
            report.AppendLine();
            report.AppendLine(string.Format("{0,-22}{1,9}{2,10}{3,10}{4,10}{5,10}{6,12}", "pass", "avg fps", "avg ms", "1% ms", "main ms", "batches", "triangles"));

            // fly the path once without measuring, so shaders compile and grass / pebble chunks get built
            yield return Fly(Warmup, false);

            yield return Pass("everything on", null, null);
            float baseMs = lastAvgMs;

            float detail = terrain ? terrain.detailObjectDistance : 0f, trees = terrain ? terrain.treeDistance : 0f;
            yield return Pass("no grass", () => terrain.detailObjectDistance = 0f, () => terrain.detailObjectDistance = detail);
            var treeFields = FindObjectsByType<TreeField>(FindObjectsSortMode.None);
            yield return Pass("no trees",
                () => { Enable(treeFields, false); terrain.treeDistance = 0f; },
                () => { terrain.treeDistance = trees; Enable(treeFields, true); });
            yield return Pass("no terrain surface", () => terrain.drawHeightmap = false, () => terrain.drawHeightmap = true);

            var sun = FindSun();
            var sunShadows = sun ? sun.shadows : LightShadows.None;
            yield return Pass("no sun shadows", () => { if (sun) sun.shadows = LightShadows.None; }, () => { if (sun) sun.shadows = sunShadows; });

            var ssao = FindFeature("ScreenSpaceAmbientOcclusion");
            yield return Pass("no SSAO", () => { if (ssao) ssao.SetActive(false); }, () => { if (ssao) ssao.SetActive(true); });

            var camData = cam.GetUniversalAdditionalCameraData();
            yield return Pass("no post-processing", () => camData.renderPostProcessing = false, () => camData.renderPostProcessing = true);

            var rocks = new List<GameObject>();
            foreach (var g in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
                if (g.name == "Rock") rocks.Add(g.gameObject);
            yield return Pass("no rocks", () => SetAll(rocks, false), () => SetAll(rocks, true));

            var pebbles = FindObjectsByType<PebbleField>(FindObjectsSortMode.None);
            yield return Pass("no pebbles", () => Enable(pebbles, false), () => Enable(pebbles, true));

            var particles = FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None);
            yield return Pass("no particles", () => Enable(particles, false), () => Enable(particles, true));

            var animals = new List<GameObject>();
            foreach (var c in FindObjectsByType<Creature>(FindObjectsSortMode.None)) animals.Add(c.gameObject);
            yield return Pass("no animals", () => SetAll(animals, false), () => SetAll(animals, true));

            string quality = Settings.Quality;
            yield return Pass("quality low", () => SetQuality("low"), () => SetQuality(quality));
            yield return Pass("quality high", () => SetQuality("high"), () => SetQuality(quality));

            // run the full pass again: if it is much slower than the first, the laptop got hot and throttled
            yield return Pass("everything on (again)", null, null);
            report.AppendLine();
            report.AppendLine(string.Format("throttling check: first {0:0.0} ms, last {1:0.0} ms", baseMs, lastAvgMs));

            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "benchmark.txt");
            File.WriteAllText(path, report.ToString());
            mainThread.Dispose(); batches.Dispose(); setPass.Dispose(); triangles.Dispose();
            Application.Quit();
        }

        /// <summary>A fresh camera (copied from the scene's) that only this script moves.</summary>
        void SetUpCamera()
        {
            var original = Camera.main;
            var player = FindFirstObjectByType<AstronautController>();
            center = player ? player.transform.position : original ? original.transform.position : Vector3.zero;
            var go = new GameObject("Benchmark camera");
            cam = go.AddComponent<Camera>();
            if (original)
            {
                cam.CopyFrom(original);
                var from = original.GetUniversalAdditionalCameraData();
                var to = cam.GetUniversalAdditionalCameraData();
                to.renderPostProcessing = from.renderPostProcessing;
                to.antialiasing = from.antialiasing;
                to.antialiasingQuality = from.antialiasingQuality;
                to.renderShadows = from.renderShadows;
                original.enabled = false;
                original.tag = "Untagged";
                var listener = original.GetComponent<AudioListener>();
                if (listener) listener.enabled = false;
            }
            go.tag = "MainCamera";
            go.AddComponent<AudioListener>();
            DontDestroyOnLoad(go);
        }

        IEnumerator Fly(float seconds, bool measure)
        {
            frames.Clear();
            pathT = 0f;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                GameMenu.Paused = false;
                pathT = t / seconds;
                yield return null;
                if (measure) frames.Add(Time.unscaledDeltaTime * 1000f);
            }
        }

        void LateUpdate()
        {
            if (cam == null) return;
            // the same arc every pass, so every pass sees the same things
            float a = (pathT * PathArc) * Mathf.Deg2Rad;
            Vector3 p = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * PathRadius;
            Vector3 ahead = center + new Vector3(Mathf.Cos(a + 0.15f), 0f, Mathf.Sin(a + 0.15f)) * PathRadius;
            p.y = GroundAt(p) + EyeHeight;
            ahead.y = GroundAt(ahead) + EyeHeight;
            cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(ahead - p, Vector3.up));
        }

        float GroundAt(Vector3 p)
        {
            float y = terrain ? terrain.SampleHeight(p) + terrain.transform.position.y : center.y;
            var w = WorldInfo.I;
            if (w != null && w.HasSea) y = Mathf.Max(y, w.seaLevel);
            return y;
        }

        float lastAvgMs;

        IEnumerator Pass(string name, Action off, Action on)
        {
            off?.Invoke();
            yield return Fly(1.5f, false);                 // let the change settle (chunks, LODs)
            yield return Fly(PassTime, true);
            on?.Invoke();

            frames.Sort();
            float sum = 0f;
            foreach (var f in frames) sum += f;
            float avg = frames.Count > 0 ? sum / frames.Count : 0f;
            float worst = frames.Count > 0 ? frames[Mathf.Clamp(Mathf.CeilToInt(frames.Count * 0.99f) - 1, 0, frames.Count - 1)] : 0f;
            lastAvgMs = avg;
            report.AppendLine(string.Format("{0,-22}{1,9:0.0}{2,10:0.0}{3,10:0.0}{4,10}{5,10}{6,12}",
                name, avg > 0f ? 1000f / avg : 0f, avg, worst,
                mainThread.Valid ? (Average(mainThread) * 1e-6).ToString("0.0") : "n/a",
                batches.Valid ? batches.LastValue.ToString() : "n/a",
                triangles.Valid ? triangles.LastValue.ToString() : "n/a"));
        }

        static double Average(ProfilerRecorder r)
        {
            int n = r.Count;
            if (n == 0) return 0;
            double s = 0;
            for (int i = 0; i < n; i++) s += r.GetSample(i).Value;
            return s / n;
        }

        static Light FindSun()
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && l.shadows != LightShadows.None) return l;
            return null;
        }

        /// <summary>A renderer feature (SSAO, ...) of the active URP renderer, found by its type name.</summary>
        static ScriptableRendererFeature FindFeature(string typeName)
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) return null;
            var field = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field?.GetValue(asset) is not ScriptableRendererData[] list) return null;
            foreach (var data in list)
                if (data != null)
                    foreach (var f in data.rendererFeatures)
                        if (f != null && f.GetType().Name == typeName) return f;
            return null;
        }

        static void SetQuality(string q) { Settings.Quality = q; Settings.Apply(); }
        static void SetAll(List<GameObject> list, bool on) { foreach (var g in list) if (g) g.SetActive(on); }
        static void Enable<T>(T[] list, bool on) where T : Behaviour { foreach (var b in list) if (b) b.enabled = on; }
        static void Enable(ParticleSystemRenderer[] list, bool on) { foreach (var r in list) if (r) r.enabled = on; }
    }
}
