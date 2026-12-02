using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wanderer.EditorTools
{
    /// <summary>Wanderer > Build Space : the space between the planets.</summary>
    public static partial class PlanetBuilder
    {
        static readonly PlanetDef SpaceDef = new PlanetDef { id = "Space", scene = "Space" };

        [MenuItem("Wanderer/Build Space")]
        public static void BuildSpace()
        {
            P = SpaceDef;
            rng = new System.Random(99);
            EnsureFolders();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // a black sky, almost no ambient light; the sunlight always shines from the sun towards the ship
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.03f, 0.032f, 0.04f);
            var sunGo = new GameObject("Sunlight");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.intensity = 2.4f;
            sun.shadows = LightShadows.Soft;
            sunGo.AddComponent<SunLight>();
            RenderSettings.sun = sun;

            // the star at the centre of the system (main.py SUN_R)
            // a visible surface, not just a light: granulation and sunspots in the emission, limb darkening, a crisp edge
            var gran = new Texture2D(1024, 512, TextureFormat.RGBA32, true) { name = "SunSurface", wrapMode = TextureWrapMode.Repeat };
            var gpx = new Color[1024 * 512];
            for (int y = 0; y < 512; y++)
                for (int x = 0; x < 1024; x++)
                {
                    float u = x / 1024f, v = y / 512f;
                    float cells = Mathf.PerlinNoise(u * 180f, v * 90f) * 0.55f + Mathf.PerlinNoise(u * 60f + 7f, v * 30f) * 0.3f + Mathf.PerlinNoise(u * 14f, v * 7f + 3f) * 0.25f;
                    float spot = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.74f, 0.82f, Mathf.PerlinNoise(u * 9f + 40f, v * 5f + 11f)));
                    float k = Mathf.Lerp(0.62f, 1.05f, cells) * (1f - 0.75f * spot);
                    gpx[y * 1024 + x] = new Color(k, k * 0.93f, k * 0.82f, 1f);
                }
            gran.SetPixels(gpx); gran.Apply(true);
            gran = Save(gran, Gen + "/SunSurface.asset");
            var sunMat = Lit("SunDisc", Color.black, 0f, null, null, new Color(2.6f, 2.15f, 1.6f));
            sunMat.SetTexture("_EmissionMap", gran);
            sunMat.EnableKeyword("_EMISSION");
            var sunDisc = Part(null, "Sun", Resources.GetBuiltinResource<Mesh>("Sphere.fbx"), sunMat, Vector3.zero, Vector3.zero, Vector3.one * 20800f * 2f);
            sunDisc.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Object.DestroyImmediate(sunDisc.GetComponent<Collider>());
            var glowShader = Shader.Find("Wanderer/Atmosphere");
            if (glowShader != null)
            {
                var gm = new Material(glowShader);
                gm.SetColor("_Color", new Color(1f, 0.72f, 0.4f)); gm.SetFloat("_Intensity", 0.9f); gm.SetFloat("_Power", 5f);     // a thin bright rim, not a blinding halo
                Save(gm, Gen + "/SunCorona.mat");
                Part(null, "Corona", globeMesh(), gm, Vector3.zero, Vector3.zero, Vector3.one * 20800f * 1.07f).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            // the planets on their orbits (positions of main.py orbit_pos at t = 0; 12x space, 18x planet radius)
            SpacePlanet home = null;
            foreach (var w in AllWorlds)
            {
                Vector3 pos;
                if (w.earth) pos = new Vector3(31000f, -2500f, -26000f) * 12f;
                else
                {
                    float R = w.orbitR * 12f * 1.25f, a = w.orbitPh, inc = w.orbitInc * Mathf.Deg2Rad;
                    pos = new Vector3(R * Mathf.Cos(a), R * Mathf.Sin(a) * Mathf.Sin(inc), R * Mathf.Sin(a) * Mathf.Cos(inc));
                }
                var sp = Globe(w, pos);
                if (w == KeplerAsh) home = sp;
            }

            // the ship, nose forward (+Z)
            var ship = new GameObject("Ship");
            var model = new GameObject("Model").transform;
            model.SetParent(ship.transform, false);
            model.localRotation = Quaternion.Euler(90f, 0f, 0f);             // Explorer-01 stands nose-up: lay it nose forward
            model.localPosition = new Vector3(0f, 0f, -ExplorerHeight * 0.5f);
            Transform flame; Light fl;
            ShipModel(model, out flame, out fl);
            model.GetComponent<LegRig>().startFolded = true;                    // legs stowed away from the ground
            var engine = ship.AddComponent<AudioSource>();
            engine.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/engine.wav");
            engine.loop = true; engine.playOnAwake = false; engine.volume = 0f; engine.spatialBlend = 0f;
            var music = ship.AddComponent<AudioSource>();
            music.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/music_space.wav");
            music.loop = true; music.playOnAwake = true; music.volume = 0.35f; music.spatialBlend = 0f;
            // default start: just above Kepler-Ash's air, looking along the horizon
            Vector3 up = home.siteDir.normalized;
            ship.transform.position = home.transform.position + up * (home.radius + home.atmosphere + 600f);
            ship.transform.rotation = Quaternion.LookRotation(Vector3.Cross(up, Vector3.right).normalized, up);

            var camGo = new GameObject("Ship camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.5f; cam.farClipPlane = 900000f; cam.fieldOfView = 65f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            camGo.AddComponent<AudioListener>();
            var cd = cam.GetUniversalAdditionalCameraData();
            cd.renderPostProcessing = true;
            cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var flight = ship.AddComponent<SpaceFlight>();
            flight.cam = cam;
            flight.flame = flame;
            flight.flameLight = fl;
            flight.engineAudio = engine;

            // stars: same dome as the planets' night sky, but far enough out to sit behind everything
            var starShader = Shader.Find("Wanderer/Stars");
            if (starShader != null)
            {
                var starMat = Save(new Material(starShader), Gen + "/Stars.mat");
                starMat.SetFloat("_Fade", 1f);
                starMat.SetFloat("_Brightness", 4f);
                var sg = new GameObject("Star dome");
                sg.transform.localScale = Vector3.one * 850000f;
                sg.AddComponent<MeshFilter>().sharedMesh = Save(StarMesh(), Gen + "/StarMesh.asset");
                var smr = sg.AddComponent<MeshRenderer>();
                smr.sharedMaterial = starMat; smr.shadowCastingMode = ShadowCastingMode.Off; smr.receiveShadows = false;
                sg.AddComponent<FollowCamera>();
            }

            new GameObject("Star system").AddComponent<SpaceSystem>();      // stations, asteroid belt, the black hole, other systems

            BuildVolume();
            string path = Root + "/Scenes/Space.unity";
            EditorSceneManager.SaveScene(scene, path);
            AddToBuild(path);
            Debug.Log("[Wanderer] Space built: " + path);
        }

        static Mesh sphereMesh;
        static Mesh globeMesh() { if (sphereMesh == null) sphereMesh = Save(UVSphere(160, 80), Gen + "/Globe.asset"); return sphereMesh; }

        static SpacePlanet Globe(PlanetDef w, Vector3 pos)
        {
            float radius = w.rOrig * 18f, air = 1500f;
            var go = new GameObject(w.name);
            go.transform.position = pos;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + w.globeTex);
            var surface = Lit("Globe_" + w.id, Color.white, w.earth ? 0.35f : 0.15f, tex, Vector2.one);
            var body = Part(go.transform, "Surface", globeMesh(), surface, Vector3.zero, Vector3.zero, Vector3.one * radius);
            body.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            if (w.earth)
            {
                var cm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                cm.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/earth_clouds.png"));
                cm.SetColor("_BaseColor", Color.white);
                cm.SetFloat("_Smoothness", 0.1f);
                cm.SetFloat("_Surface", 1f); cm.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); cm.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                cm.SetFloat("_ZWrite", 0f); cm.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); cm.SetOverrideTag("RenderType", "Transparent");
                cm.renderQueue = (int)RenderQueue.Transparent - 10;
                Save(cm, Gen + "/EarthClouds.mat");
                Part(go.transform, "Clouds", globeMesh(), cm, Vector3.zero, new Vector3(0f, 40f, 0f), Vector3.one * radius * 1.012f)
                    .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            var airShader = Shader.Find("Wanderer/Atmosphere");
            if (airShader != null)
            {
                var am = new Material(airShader);
                am.SetColor("_Color", w.airColor);
                Save(am, Gen + "/Air_" + w.id + ".mat");
                var shell = Part(go.transform, "Atmosphere", globeMesh(), am, Vector3.zero, Vector3.zero, Vector3.one * (radius + air * 0.45f));
                shell.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            if (w.rings != null) Rings(w, go.transform, radius);
            for (int i = 0; i < w.moons; i++)
            {
                float a = 1.7f + i * 2.4f;
                var mm = Lit("Moon_" + w.id + i, new Color(0.62f, 0.6f, 0.58f), 0.1f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/planet2_ash_1_28_14.png"), Vector2.one);
                Part(go.transform, "Moon", globeMesh(), mm, new Vector3(Mathf.Cos(a), 0.15f * (i + 1), Mathf.Sin(a)) * radius * (2.8f + i * 0.9f),
                     Vector3.zero, Vector3.one * radius * (0.16f + 0.06f * i));
            }
            var sp = go.AddComponent<SpacePlanet>();
            sp.sceneName = w.scene;
            sp.radius = radius;
            sp.atmosphere = air;
            sp.siteDir = (-pos.normalized + Vector3.up * 0.25f).normalized;     // the walkable map faces the sun: you land in daylight
            sp.hazeColor = w.haze;
            sp.mapHalf = w.half - 500f;
            return sp;
        }

        static void Rings(PlanetDef w, Transform parent, float radius)
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
            const int seg = 160;
            for (int r = 0; r < w.rings.Length; r++)
            {
                float r0 = w.rings[r].x * radius, r1 = w.rings[r].y * radius;
                Color col = w.ringColors[r]; col.a = 0.55f;
                int start = v.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    v.Add(d * r0); v.Add(d * r1);
                    c.Add(col); c.Add(col * new Color(1f, 1f, 1f, 0.6f));
                }
                for (int i = 0; i < seg; i++)
                {
                    int q = start + i * 2;
                    tri.AddRange(new[] { q, q + 1, q + 2, q + 1, q + 3, q + 2 });
                }
            }
            var m = new Mesh { name = "Rings" };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0); m.RecalculateBounds();
            var mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f); mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetColor("_BaseColor", Color.white);
            mat.renderQueue = (int)RenderQueue.Transparent;
            Save(mat, Gen + "/Rings_" + w.id + ".mat");
            var go = Part(parent, "Rings", Save(m, Gen + "/Rings_" + w.id + ".asset"), mat, Vector3.zero, new Vector3(w.ringTilt.x, 0f, w.ringTilt.y), Vector3.one);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Unit sphere (radius 1) with equirectangular UVs.</summary>
        static Mesh UVSphere(int lon, int lat)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int j = 0; j <= lat; j++)
            {
                float th = Mathf.PI * j / lat;                  // 0 at the north pole
                for (int i = 0; i <= lon; i++)
                {
                    float ph = 2f * Mathf.PI * i / lon;
                    v.Add(new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)));
                    uv.Add(new Vector2(1f - i / (float)lon, 1f - j / (float)lat));
                }
            }
            int W = lon + 1;
            for (int j = 0; j < lat; j++)
                for (int i = 0; i < lon; i++)
                {
                    int q = j * W + i;
                    tri.AddRange(new[] { q, q + 1, q + W, q + 1, q + W + 1, q + W });
                }
            var m = new Mesh { name = "Globe", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            if (Vector3.Dot(m.normals[W + 1], v[W + 1]) < 0f) { tri.Reverse(); m.SetTriangles(tri, 0); m.RecalculateNormals(); }
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }
    }
}
