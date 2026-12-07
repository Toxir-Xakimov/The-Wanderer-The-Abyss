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

        /// <summary>True for the whole of a benchmark run (the game must not autosave it as a journey).</summary>
        public static bool Running { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-benchmark") < 0) return;
            string world = "Earth";
            int wi = Array.IndexOf(args, "-bench-world");
            if (wi >= 0 && wi + 1 < args.Length) world = args[wi + 1];
            Running = true;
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

        ProfilerRecorder triangles;

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Admin.Invincible = true;
            GameState.arriving = false;
            SceneManager.LoadScene(world);
            yield return null;
            yield return null;

            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-bench-shots") >= 0)
            {
                yield return Shots();
                Application.Quit();
                yield break;
            }

            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");

            SetUpCamera();
            terrain = Terrain.activeTerrain;
            report.AppendLine("Wanderer benchmark  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "  world " + world);
            report.AppendLine(SystemInfo.graphicsDeviceName + "  |  " + SystemInfo.processorType + "  |  " + Screen.width + "x" + Screen.height + "  quality " + Settings.Quality);
            report.AppendLine();
            report.AppendLine(string.Format("{0,-34}{1,9}{2,10}{3,10}{4,10}{5,10}{6,12}", "pass", "avg fps", "avg ms", "1% ms", "cpu ms", "gpu ms", "triangles"));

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
            float basemap = terrain ? terrain.basemapDistance : 1000f;
            yield return Pass("terrain basemap from 300 m", () => terrain.basemapDistance = 300f, () => terrain.basemapDistance = basemap);

            var sun = FindSun();
            var sunShadows = sun ? sun.shadows : LightShadows.None;
            yield return Pass("no sun shadows", () => { if (sun) sun.shadows = LightShadows.None; }, () => { if (sun) sun.shadows = sunShadows; });
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                float shadowDistance = urp.shadowDistance; int cascades = urp.shadowCascadeCount;
                yield return Pass("shadows to 180 m", () => urp.shadowDistance = 180f, () => urp.shadowDistance = shadowDistance);
                yield return Pass("2 shadow cascades", () => urp.shadowCascadeCount = 2, () => urp.shadowCascadeCount = cascades);
            }

            // grass: change the detail prototypes themselves (the terrain rebuilds its grass from them)
            var td = terrain ? terrain.terrainData : null;
            var grass = td != null ? td.detailPrototypes : new DetailPrototype[0];
            yield return Pass("grass cards 70% wide", () => td.detailPrototypes = ScaledGrass(grass, 0.7f, 1f), () => td.detailPrototypes = grass);

            var ssao = FindFeature("ScreenSpaceAmbientOcclusion");
            yield return Pass("no SSAO", () => { if (ssao) ssao.SetActive(false); }, () => { if (ssao) ssao.SetActive(true); });

            var camData = cam.GetUniversalAdditionalCameraData();
            var aa = camData.antialiasing;
            yield return Pass("no post-processing", () => camData.renderPostProcessing = false, () => camData.renderPostProcessing = true);
            yield return Pass("SMAA high", () => camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing, () => camData.antialiasing = aa);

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
            triangles.Dispose();
            Application.Quit();
        }

        /// <summary>
        /// <c>-benchmark -bench-shots</c>: pictures instead of timings, to check how a world looks after a change.
        /// Saves what the player sees at the start, the ship from outside, and a wide view, next to the exe.
        /// </summary>
        IEnumerator Shots()
        {
            string dir = Path.GetDirectoryName(Application.dataPath) ?? ".";
            yield return new WaitForSecondsRealtime(8f);                      // let the world settle (grass, LODs, sky)
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "shot_" + world + "_start.png"));
            yield return new WaitForSecondsRealtime(1f);

            var ship = FindFirstObjectByType<ShipController>();
            SetUpCamera();
            manual = true;
            terrain = Terrain.activeTerrain;
            if (ship != null)
            {
                Vector3 s = ship.transform.position;
                Vector3 eye = s + new Vector3(-18f, 0f, -18f);
                eye.y = Mathf.Max(GroundAt(eye) + 6f, s.y + 4f);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(s - eye));
                yield return new WaitForSecondsRealtime(3f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "shot_" + world + "_ship.png"));
                yield return new WaitForSecondsRealtime(1f);
            }
            Vector3 high = center + new Vector3(0f, 0f, -60f);
            high.y = GroundAt(high) + 40f;
            cam.transform.SetPositionAndRotation(high, Quaternion.LookRotation(center + Vector3.forward * 200f - high));
            yield return new WaitForSecondsRealtime(4f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "shot_" + world + "_wide.png"));
            yield return new WaitForSecondsRealtime(1f);
            var info = new System.Text.StringBuilder(world + " ship " + (ship != null ? "found at " + ship.transform.position : "NOT FOUND") + "\n");
            if (ship != null)
            {
                info.AppendLine("ship active " + ship.gameObject.activeInHierarchy + "  scale " + ship.transform.lossyScale + "  rot " + ship.transform.eulerAngles);
                var rs = ship.GetComponentsInChildren<Renderer>(true);
                int on = 0, vis = 0, noMesh = 0;
                Bounds b = new Bounds(ship.transform.position, Vector3.zero);
                foreach (var r in rs)
                {
                    if (r.enabled && r.gameObject.activeInHierarchy) { on++; b.Encapsulate(r.bounds); }
                    if (r.isVisible) vis++;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh == null) noMesh++;
                }
                info.AppendLine("renderers " + rs.Length + "  enabled " + on + "  visible " + vis + "  without mesh " + noMesh + "  bounds " + b.center + " size " + b.size);
                var hull = ship.transform.Find("Hull");
                info.AppendLine("Hull child " + (hull != null ? hull.gameObject.activeInHierarchy + " at " + hull.position : "missing"));
            }
            foreach (var c in Camera.allCameras)
                info.AppendLine("camera " + c.name + " depth " + c.depth + " at " + c.transform.position + " mask " + c.cullingMask + " near " + c.nearClipPlane + " far " + c.farClipPlane);
            File.WriteAllText(Path.Combine(dir, "shots.txt"), info.ToString());
        }

        bool manual;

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
            cpuSum = gpuSum = 0; timed = 0;
            pathT = 0f;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                GameMenu.Paused = false;
                pathT = t / seconds;
                yield return null;
                if (!measure) continue;
                frames.Add(Time.unscaledDeltaTime * 1000f);
                // how long the CPU main thread and the GPU each worked on a frame: shows which one holds the game back
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0 &&
                    timing[0].cpuMainThreadFrameTime < 1000 && timing[0].gpuFrameTime < 1000)      // skip the odd bogus sample
                {
                    cpuSum += timing[0].cpuMainThreadFrameTime; gpuSum += timing[0].gpuFrameTime; timed++;
                }
            }
        }

        void LateUpdate()
        {
            if (cam == null || manual) return;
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
        double cpuSum, gpuSum;
        int timed;
        readonly FrameTiming[] timing = new FrameTiming[1];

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
            report.AppendLine(string.Format("{0,-34}{1,9:0.0}{2,10:0.0}{3,10:0.0}{4,10}{5,10}{6,12}",
                name, avg > 0f ? 1000f / avg : 0f, avg, worst,
                timed > 0 ? (cpuSum / timed).ToString("0.0") : "n/a",
                timed > 0 ? (gpuSum / timed).ToString("0.0") : "n/a",
                triangles.Valid ? triangles.LastValue.ToString() : "n/a"));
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

        /// <summary>A pass with one setting of a renderer feature changed (e.g. SSAO sample count), then put back.</summary>
        IEnumerator SettingPass(ScriptableRendererFeature feature, string name, string field, string value)
        {
            var settings = feature ? feature.GetType().GetField("m_Settings", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(feature) : null;
            var fi = settings?.GetType().GetField(field, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (fi == null) { report.AppendLine(name + ": setting not found"); yield break; }
            object old = fi.GetValue(settings);
            object want = fi.FieldType.IsEnum ? Enum.Parse(fi.FieldType, value) : Convert.ChangeType(value, fi.FieldType);
            yield return Pass(name + " (was " + old + ")", () => fi.SetValue(settings, want), () => fi.SetValue(settings, old));
        }

        /// <summary>Copies of the detail prototypes with the grass cards narrower and / or fewer.</summary>
        static DetailPrototype[] ScaledGrass(DetailPrototype[] source, float width, float count)
        {
            var copy = new DetailPrototype[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                copy[i] = new DetailPrototype(source[i]);
                copy[i].minWidth *= width; copy[i].maxWidth *= width;
                copy[i].density *= count;
            }
            return copy;
        }

        static void SetQuality(string q) { Settings.Quality = q; Settings.Apply(); }
        static void SetAll(List<GameObject> list, bool on) { foreach (var g in list) if (g) g.SetActive(on); }
        static void Enable<T>(T[] list, bool on) where T : Behaviour { foreach (var b in list) if (b) b.enabled = on; }
        static void Enable(ParticleSystemRenderer[] list, bool on) { foreach (var r in list) if (r) r.enabled = on; }
    }
}
