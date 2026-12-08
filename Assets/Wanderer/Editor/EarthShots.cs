using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Batch tool: build Earth, then stills of the grass, plants and oaks (Logs/earth_*.png) and the launch pad skyline.</summary>
    public static class EarthShots
    {
        public static void Run()
        {
            PlanetBuilder.BuildEarth();
            Shots("Assets/Wanderer/Scenes/Earth.unity", "earth", true);
        }

        public static void Bounds() { EarthAssets.Imports(); foreach (var n in new[] { "Tower_LOD0", "Tower_LOD2" }) { var m = EarthAssets.MeshOf("Tower2303", n); Debug.Log("[SHOT] " + n + " " + m.bounds); } var o = EarthAssets.MeshOf("Oak", "Oak_LOD0"); Debug.Log("[SHOT] oak " + o.bounds); var g = EarthAssets.MeshOf("Grass", "Grass_LOD0"); Debug.Log("[SHOT] grass " + g.bounds); }
        public static void Mats() { EarthAssets.Tower(); EarthAssets.Oak(); AssetDatabase.SaveAssets(); }
        public static void Look() { Shots("Assets/Wanderer/Scenes/Earth.unity", "earth", true); }
        /// <summary>Round 10: night stills of the film's neon street (cars on the road), Logs/film_*.png.</summary>
        public static void Film()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/Intro.unity");
            var set = GameObject.Find("City set");
            if (set == null) { Debug.LogError("[SHOT] no City set"); return; }
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.gameObject.tag = "Untagged";
            var cam = new GameObject("shot").AddComponent<Camera>(); cam.tag = "MainCamera"; cam.nearClipPlane = 0.1f; cam.farClipPlane = 3000f; cam.allowHDR = true;
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
            var outRt = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            foreach (var cy in Object.FindObjectsByType<City2303>(FindObjectsInactive.Include, FindObjectsSortMode.None)) cy.Build();
            Shader.SetGlobalFloat("_CityNight", 1f);
            Vector3 o = set.transform.position;
            void Shoot(string name, Vector3 p, Quaternion q, float fov)
            {
                cam.transform.SetPositionAndRotation(o + p, q); cam.fieldOfView = fov;
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                Graphics.Blit(rt, outRt);
                RenderTexture.active = outRt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes("Logs/film_" + name + ".png", tex.EncodeToPNG());
            }
            Shoot("warmup", new Vector3(4f, 1.7f, -60f), Quaternion.Euler(2f, 0f, 0f), 60f);
            Shoot("street", new Vector3(4f, 1.7f, -60f), Quaternion.Euler(2f, 0f, 0f), 60f);
            Shoot("cars", new Vector3(7.5f, 1.2f, -20f), Quaternion.Euler(4f, 160f, 0f), 50f);
            Shoot("up", new Vector3(0f, 1.7f, 0f), Quaternion.Euler(-28f, 10f, 0f), 70f);
            Shoot("high", new Vector3(0f, 40f, -200f), Quaternion.Euler(12f, 0f, 0f), 60f);
            int k = 0;
            foreach (var mv in Object.FindObjectsByType<FilmMover>(FindObjectsSortMode.None))
            {
                if (!mv.name.StartsWith("Car_") || k >= 3) continue;
                Vector3 c = mv.transform.position, side = mv.transform.right * (k == 1 ? -1f : 1f);
                Vector3 p = c + side * 5.5f + mv.transform.forward * (k == 2 ? -4f : 3.5f) + Vector3.up * 1.1f;
                Shoot("car" + k++, p - o, Quaternion.LookRotation(c + Vector3.up * 0.6f - p), 45f);
            }
        }

        public static void Pad() { Shots("Assets/Wanderer/Scenes/LaunchPad.unity", "pad", false); }

        static void Shots(string scene, string tag, bool ground)
        {
            EditorSceneManager.OpenScene(scene);
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.gameObject.tag = "Untagged";
            var cam = new GameObject("shot").AddComponent<Camera>(); cam.tag = "MainCamera"; cam.nearClipPlane = 0.1f; cam.farClipPlane = 6000f;
            var src = Object.FindFirstObjectByType<AstronautController>(FindObjectsInactive.Include);
            var data = src != null ? src.GetComponentInChildren<Camera>(true) : null;
            if (data != null) { cam.CopyFrom(data); cam.tag = "MainCamera"; cam.targetTexture = null; }
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
            var outRt = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            var ff = Object.FindFirstObjectByType<FoliageField>();
            var start = typeof(FoliageField).GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance);
            var upd = typeof(FoliageField).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
            if (ff != null) start.Invoke(ff, null);
            foreach (var cy in Object.FindObjectsByType<City2303>(FindObjectsInactive.Include, FindObjectsSortMode.None)) cy.Build();
            Shader.SetGlobalFloat("_CityNight", 0f);
            Debug.Log("[SHOT] foliage " + (ff != null));
            var t = Terrain.activeTerrain;
            void Shoot(string name, Vector3 p, Quaternion q, float fov)
            {
                cam.transform.SetPositionAndRotation(p, q); cam.fieldOfView = fov;
                if (ff != null) for (int i = 0; i < 40; i++) upd.Invoke(ff, null);        // make the chunks round the camera
                if (ff != null) upd.Invoke(ff, null);
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                Graphics.Blit(rt, outRt);
                RenderTexture.active = outRt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes("Logs/" + tag + "_" + name + ".png", tex.EncodeToPNG());
            }
            Vector3 On(float x, float z, float h) => new Vector3(x, t != null ? t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y + h : h, z);
            if (ground)
            {
                // find grassy spots near the landing site
                Vector3 a = On(60f, 40f, 1.7f), b = On(-140f, 120f, 1.7f), c = On(220f, -180f, 1.7f);
                Shoot("warmup", a, Quaternion.Euler(8f, 30f, 0f), 70f);
                Shoot("grass_eye", a, Quaternion.Euler(8f, 30f, 0f), 70f);
                Shoot("grass_down", a, Quaternion.Euler(45f, 200f, 0f), 70f);
                Shoot("meadow", b, Quaternion.Euler(4f, 120f, 0f), 70f);
                Shoot("far", c + Vector3.up * 14f, Quaternion.Euler(10f, 300f, 0f), 70f);
                // the hills round the city, like the owner's photo: from a rise, and from the air
                for (int i = 0; i < 4; i++)
                {
                    float ang = i * 90f + 20f; Vector3 dir = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
                    Shoot("hills" + i, On(dir.x * 380f, dir.z * 380f, 30f), Quaternion.Euler(4f, ang, 0f), 65f);
                }
                Shoot("hills_air", On(0f, -200f, 0f) + Vector3.up * 260f, Quaternion.Euler(14f, 10f, 0f), 65f);
                // the city: living, then a century later
                var era = Object.FindFirstObjectByType<EarthEra>();
                if (era != null)
                {
                    var apply = typeof(EarthEra).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance);
                    var shownF = typeof(EarthEra).GetField("shown", BindingFlags.NonPublic | BindingFlags.Instance);
                    for (int pass = 0; pass < 2; pass++)
                    {
                        GameState.earthYear = pass == 0 ? 2310.0 : 2420.0; shownF.SetValue(era, -1); apply.Invoke(era, null);
                        string tg = pass == 0 ? "city" : "ruin";
                        Vector3 gy = new Vector3(0f, era.transform.position.y, 0f);
                        Shoot(tg + "_avenue", gy + new Vector3(46f, 1.7f, -170f), Quaternion.Euler(-6f, 0f, 0f), 70f);
                        Shoot(tg + "_plaza", gy + new Vector3(-20f, 1.7f, -24f), Quaternion.Euler(-10f, 40f, 0f), 70f);
                        Shoot(tg + "_street", gy + new Vector3(150f, 1.7f, 80f), Quaternion.Euler(-8f, 90f, 0f), 70f);
                        Shoot(tg + "_air", gy + new Vector3(-420f, 220f, -560f), Quaternion.Euler(20f, 40f, 0f), 60f);
                        Shoot(tg + "_far", gy + new Vector3(100f, 40f, -1150f), Quaternion.Euler(2f, 0f, 0f), 60f);
                    }
                    GameState.earthYear = 2303.0;
                }
                // look for an oak
                if (t != null && t.terrainData.treeInstanceCount > 0)
                {
                    var td = t.terrainData;
                    foreach (var ti in td.treeInstances)
                    {
                        if (ti.prototypeIndex != 0) continue;
                        Vector3 tp = Vector3.Scale(ti.position, td.size) + t.transform.position;
                        Vector3 eye = On(tp.x + 18f, tp.z - 14f, 1.7f);
                        Shoot("oak", eye, Quaternion.LookRotation(tp + Vector3.up * 6f - eye), 70f);
                        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.bounds.SqrDistance(eye) < 900f && !(r is ParticleSystemRenderer)) Debug.Log("[SHOT] near oak eye: " + r.name + " parent " + (r.transform.parent ? r.transform.parent.name : "-") + " " + r.bounds);
                        Vector3 eye2 = On(tp.x + 30f, tp.z + 25f, 2f);
                        Shoot("oak2", eye2, Quaternion.LookRotation(tp + Vector3.up * 6f - eye2), 70f);
                        break;
                    }
                    Debug.Log("[SHOT] trees " + td.treeInstanceCount + " protos " + td.treePrototypes.Length);
                }
            }
            else
            {
                var ship = Object.FindFirstObjectByType<ShipController>();
                Vector3 p = ship.transform.position + new Vector3(-30f, 6f, -40f);
                Shoot("warmup", p, Quaternion.Euler(-2f, 20f, 0f), 60f);
                for (int i = 0; i < 4; i++) Shoot("sky" + i, p, Quaternion.Euler(-3f, i * 90f, 0f), 60f);
            }
            Debug.Log("[SHOT] done");
        }
    }
}
