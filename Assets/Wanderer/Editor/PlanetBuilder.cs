using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Wanderer > Build Kepler-Ash : builds a complete walkable planet scene from code.
    /// Run it again any time to rebuild (assets in Assets/Wanderer/Generated are replaced).
    /// </summary>
    public static partial class PlanetBuilder
    {
        const string Root = "Assets/Wanderer";
        static string Gen => Root + "/Generated/" + P.id;
        const string Tex = Root + "/Textures";
        static string ScenePath => Root + "/Scenes/" + P.scene + ".unity";

        static float Size => P.half * 2f;  // terrain width / length (m): 7.2 km, Earth 10.8 km
        const float MaxH = 900f;         // terrain height range (m)
        const float BaseOff = 120f;      // how far below 0 the terrain can go (oceans, sinkholes)
        const int Res = 2049;            // heightmap resolution
        const int SplatRes = 2048;

        static System.Random rng;
        static string LogFile => Application.dataPath + "/../Logs/wanderer_build.txt";
        static void Mark(string m) { File.AppendAllText(LogFile, System.DateTime.Now.ToString("HH:mm:ss ") + m + "\n"); }

        [MenuItem("Wanderer/Worlds/Kepler-Ash")] public static void Build() { BuildPlanet(KeplerAsh); }
        [MenuItem("Wanderer/Worlds/Verdis")] public static void BuildVerdis() { BuildPlanet(Verdis); }
        [MenuItem("Wanderer/Worlds/Cinder")] public static void BuildCinder() { BuildPlanet(Cinder); }
        [MenuItem("Wanderer/Worlds/Glacia")] public static void BuildGlacia() { BuildPlanet(Glacia); }
        [MenuItem("Wanderer/Worlds/Umbra")] public static void BuildUmbra() { BuildPlanet(Umbra); }
        [MenuItem("Wanderer/Worlds/Earth")] public static void BuildEarth() { BuildPlanet(Earth); }
        [MenuItem("Wanderer/Worlds/Launch Pad")] public static void BuildLaunchPad() { BuildPlanet(LaunchPad); }

        [MenuItem("Wanderer/Build Everything")]
        public static void BuildAll()
        {
            foreach (var w in AllWorlds) if (w != KeplerAsh) BuildPlanet(w);
            BuildPlanet(LaunchPad);
            BuildSpace();
            BuildMenu();
            BuildPlanet(KeplerAsh);      // last, so the game opens on the home planet
        }

        static void BuildPlanet(PlanetDef def)
        {
            P = def;
            rng = new System.Random(P.seed);
            File.WriteAllText(LogFile, "");
            Mark("start");
            EnsureFolders();
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            EditorUtility.DisplayProgressBar("Wanderer", "Rendering settings", 0.05f);
            SetupRendering(); Mark("done SetupRendering");
            EditorUtility.DisplayProgressBar("Wanderer", "Sun, sky and fog", 0.1f);
            var sun = SetupSkyAndSun(); Mark("done SetupSkyAndSun");
            EditorUtility.DisplayProgressBar("Wanderer", "Terrain heights", 0.2f);
            var terrain = BuildTerrain(); Mark("done BuildTerrain");
            EditorUtility.DisplayProgressBar("Wanderer", "Caves", 0.72f);
            if (!P.pad)
            {
                if (P.id != "Earth") { BuildCaves(terrain); Mark("done BuildCaves"); }   // Earth: no caves (the owner's call)
                else caves.Clear();
                EditorUtility.DisplayProgressBar("Wanderer", "Forests", 0.76f);
                PlantForests(terrain); Mark("done PlantForests");
                PlantGrass(terrain); Mark("done PlantGrass");
                if (P.id == "Earth") { CutsceneBuilder.BuildEarthCity(terrain, Object.FindFirstObjectByType<FoliageField>()); Mark("done EarthCity"); }
                EditorUtility.DisplayProgressBar("Wanderer", "Rocks", 0.8f);
                ScatterRocks(terrain); Mark("done ScatterRocks");
            }
            EditorUtility.DisplayProgressBar("Wanderer", "Ship", 0.85f);
var ship = BuildShip(terrain, P.pad ? Vector3.zero : P.id == "Earth" ? new Vector3(2f, 0f, -3f) : new Vector3(26f, 0f, 20f)); Mark("done BuildShip");   // Earth: on the city's landing pad
            EditorUtility.DisplayProgressBar("Wanderer", "Astronaut", 0.9f);
var astronaut = BuildPlayer(terrain); Mark("done BuildPlayer");
            ship.pilot = astronaut;
            // no walk-in cabin and no Vanguard any more (owner's notes, Dec 2026): "Go aboard" takes the controls directly
            if (P.id == "KeplerAsh") ship.smoke = WreckSmoke(ship.transform);
            if (P.pad)
            {
                // the game starts here, at the controls on the pad; flying off goes to space beside Earth
                ship.startAtControls = true; ship.planetId = "Earth";
                var site = new GameObject("Launch site").transform; site.position = new Vector3(0f, GroundY(terrain, 0f, 0f) - 1.35f, 0f);
                site.rotation = Quaternion.Euler(0f, 145f, 0f);
                CutsceneBuilder.PadKit(site, Gen);
            }
            else
            {
                PlacePickups(terrain);
                EditorUtility.DisplayProgressBar("Wanderer", "Landmarks", 0.93f);
                Landmarks(terrain);
                EditorUtility.DisplayProgressBar("Wanderer", "Animals", 0.94f);
                PlaceFauna(terrain);
            }
            BuildAudio(); Mark("done BuildAudio");
            EditorUtility.DisplayProgressBar("Wanderer", "Post-processing", 0.95f);
BuildFarGround(); Mark("done BuildFarGround");
            BuildWorldInfo(); Mark("done BuildWorldInfo");
            new GameObject("Missions").AddComponent<Missions>();
            BuildVolume(); Mark("done BuildVolume");
            BuildDayNight(sun); Mark("done BuildDayNight");

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuild(ScenePath);
            EditorUtility.ClearProgressBar();
            Debug.Log("[Wanderer] " + P.id + " built: " + ScenePath);
        }

        // ------------------------------------------------------------------ setup
        static void EnsureFolders()
        {
            foreach (var p in new[] { Root, Root + "/Generated", Gen, Root + "/Scenes", Tex })
                if (!AssetDatabase.IsValidFolder(p))
                {
                    var parent = Path.GetDirectoryName(p).Replace('\\', '/');
                    AssetDatabase.CreateFolder(parent, Path.GetFileName(p));
                }
        }

        static T Save<T>(T obj, string path) where T : Object
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(obj, path);
            return obj;
        }

        static void SetupRendering()
        {
            foreach (var rp in new[] { GraphicsSettings.defaultRenderPipeline, QualitySettings.renderPipeline })
            {
                var urp = rp as UniversalRenderPipelineAsset;
                if (urp == null) continue;
                urp.shadowDistance = 320f;
                urp.shadowCascadeCount = 4;
                urp.msaaSampleCount = 4;
                urp.supportsHDR = true;
                EditorUtility.SetDirty(urp);
            }
            // no light baking: everything is real-time
            var ls = new LightingSettings { bakedGI = false, realtimeGI = false };
            Save(ls, Gen + "/KeplerAshLighting.lighting");
            Lightmapping.lightingSettings = ls;
        }

        static Light SetupSkyAndSun()
        {
            var gradient = Shader.Find("Wanderer/GradientSky");
            var sky = new Material(gradient != null ? gradient : Shader.Find("Skybox/Procedural"));
            sky.SetColor("_Zenith", P.skyZenith);
            sky.SetColor("_Horizon", P.skyHorizon);
            sky.SetColor("_Ground", P.skyBelow);
            sky.SetColor("_SunColor", P.sunColor);
            sky.SetColor("_Sunset", P.sunLow);
            sky.SetFloat("_Exposure", 1f);
            Save(sky, Gen + "/Sky.mat");
            RenderSettings.skybox = sky;

            var go = new GameObject("Sun");
            var sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = P.sunColor;
            sun.intensity = P.sunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.92f;
            go.transform.rotation = Quaternion.Euler(28f, -38f, 0f);
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1.1f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = P.fogDensity;
            RenderSettings.fogColor = Color.Lerp(P.skyHorizon, P.fogDay, 0.35f);
            DynamicGI.UpdateEnvironment();
            return sun;
        }

        // ------------------------------------------------------------------ noise
        static float N(float x, float z) => Mathf.PerlinNoise(x + 1000.37f + P.noise, z + 1000.91f - P.noise * 0.7f) * 2f - 1f;

        static float Fbm(float x, float z, int oct)
        {
            float s = 0, a = 1, f = 1, norm = 0;
            for (int i = 0; i < oct; i++) { s += a * N(x * f + i * 17.3f, z * f - i * 9.1f); norm += a; a *= 0.5f; f *= 2.03f; }
            return s / norm;
        }

        static float Ridged(float x, float z, int oct, float sharp)
        {
            float s = 0, a = 1, f = 1, w = 1, norm = 0;
            for (int i = 0; i < oct; i++)
            {
                float r = 1f - Mathf.Abs(N(x * f + i * 31.7f, z * f + i * 11.3f));
                r = Mathf.Pow(r, sharp) * w;
                w = Mathf.Clamp01(r * 1.6f);
                s += a * r; norm += a; a *= 0.5f; f *= 2.05f;
            }
            return s / norm;
        }

        static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        static float Terrace(float h, float step, float sharp)
        {
            float k = h / step, f = Mathf.Floor(k), t = k - f;
            return (f + Smooth(sharp, 1f, t)) * step;
        }

        /// <summary>Kepler-Ash landscape height (m) at world x, z (terrain centred on 0,0).</summary>
        // ------------------------------------------------------------------ terrain
        static TerrainLayer Layer(string name, string texFile, float tile, Color tint, float smooth)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + texFile);
            var l = new TerrainLayer
            {
                diffuseTexture = tex,
                tileSize = new Vector2(tile, tile),
                diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f),
                smoothness = smooth,
                metallic = 0f
            };
            return Save(l, Gen + "/Layer_" + name + ".terrainlayer");
        }

        static Terrain BuildTerrain()
        {
            PlanLandforms(); PlanForests(); Mark("landforms planned: " + peaks.Count + " peaks " + craters.Count + " craters " + pits.Count + " pits");
            var td = new TerrainData { heightmapResolution = Res, alphamapResolution = SplatRes };
            td.size = new Vector3(Size, MaxH, Size);
            var hm = new float[Res, Res];
            for (int iz = 0; iz < Res; iz++)
            {
                if (iz % 64 == 0) EditorUtility.DisplayProgressBar("Wanderer", "Terrain heights", 0.2f + 0.35f * iz / Res);
                float z = (iz / (float)(Res - 1) - 0.5f) * Size;
                for (int ix = 0; ix < Res; ix++)
                {
                    float x = (ix / (float)(Res - 1) - 0.5f) * Size;
                    hm[iz, ix] = Mathf.Clamp01((Height(x, z) + BaseOff) / MaxH);
                }
            }
            td.SetHeights(0, 0, hm);
            Save(td, Gen + "/Terrain.asset");   // must be an asset before layers/alphamaps

            var names = new[] { "Ground", "Patches", "Cliffs", "Gravel" };
            var layers = new TerrainLayer[4];
            for (int i = 0; i < 4; i++) layers[i] = Layer(names[i], P.layerTex[i], P.layerTile[i], P.layerTint[i], P.layerSmooth[i]);
            td.terrainLayers = layers;

            var a = new float[SplatRes, SplatRes, layers.Length];
            for (int iz = 0; iz < SplatRes; iz++)
            {
                if (iz % 64 == 0) EditorUtility.DisplayProgressBar("Wanderer", "Painting the ground", 0.55f + 0.2f * iz / SplatRes);
                float v = iz / (float)(SplatRes - 1);
                float z = (v - 0.5f) * Size;
                for (int ix = 0; ix < SplatRes; ix++)
                {
                    float u = ix / (float)(SplatRes - 1);
                    float x = (u - 0.5f) * Size;
                    float steep = td.GetSteepness(u, v);
                    float hgt = td.GetInterpolatedHeight(u, v) - BaseOff;
                    var w = Paint(x, z, hgt, steep);
                    a[iz, ix, 0] = w.x;
                    a[iz, ix, 1] = w.y;
                    a[iz, ix, 2] = w.z;
                    a[iz, ix, 3] = w.w;
                }
            }
            td.SetAlphamaps(0, 0, a);
            foreach (var at in td.alphamapTextures)            // keep the painted weights inside the asset
                if (at != null && !AssetDatabase.Contains(at)) AssetDatabase.AddObjectToAsset(at, td);
            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.transform.position = new Vector3(-Size * 0.5f, -BaseOff, -Size * 0.5f);
            var t = go.GetComponent<Terrain>();
            var cliffShader = Shader.Find("Wanderer/TerrainCliffs");
            var mat = new Material(cliffShader != null ? cliffShader : Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            mat.SetTexture("_CliffTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + P.cliffTex));
            mat.SetTexture("_MacroTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/tex_macro.png"));
            mat.EnableKeyword("_ALPHATEST_ON");   // cave entrances are holes in the terrain
            mat.SetFloat("_EmitL3", P.extraMode == "lava" ? 3.5f : 0f);   // Cinder's lava glows
            Save(mat, Gen + "/TerrainLit.mat");
            t.materialTemplate = mat;
            t.heightmapPixelError = 3f;
            t.basemapDistance = P.extraMode == "lava" ? 2400f : 1200f;
            t.drawInstanced = true;
            t.shadowCastingMode = ShadowCastingMode.On;
            return t;
        }

        static float GroundY(Terrain t, float x, float z) => t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y;

        // ------------------------------------------------------------------ rocks
        static Mesh RockMesh(int seed, int n = 10)
        {
            var r = new System.Random(seed);
            float ox = (float)r.NextDouble() * 100f, oz = (float)r.NextDouble() * 100f;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var dirs = new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            foreach (var nrm in dirs)
            {
                Vector3 a = new Vector3(nrm.y, nrm.z, nrm.x), b = Vector3.Cross(nrm, a);
                int start = verts.Count;
                for (int i = 0; i <= n; i++)
                    for (int j = 0; j <= n; j++)
                    {
                        Vector3 p = (nrm + (i / (float)n * 2f - 1f) * a + (j / (float)n * 2f - 1f) * b).normalized;
                        float k = 1f + 0.28f * Mathf.PerlinNoise(p.x * 1.7f + ox, p.z * 1.7f + p.y * 1.3f + oz)
                                    + 0.1f * Mathf.PerlinNoise(p.x * 5f + oz, p.y * 5f + ox);
                        p *= k;
                        p.y *= 0.7f;
                        if (p.y < -0.25f) p.y = -0.25f;           // a flat underside sits on the ground
                        verts.Add(p);
                    }
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        int q = start + i * (n + 1) + j;
                        tris.AddRange(new[] { q, q + n + 1, q + 1, q + 1, q + n + 1, q + n + 2 });   // outward-facing
                    }
            }
            var mesh = new Mesh { name = "Rock" + seed };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            var uv = new List<Vector2>();
            foreach (var v in verts) uv.Add(new Vector2(v.x + v.z * 0.5f, v.y * 1.2f));
            mesh.SetUVs(0, uv);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Material Lit(string name, Color c, float smooth, Texture tex = null, Vector2? tiling = null, Color? emission = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            if (tex != null)
            {
                m.SetTexture("_BaseMap", tex);
                m.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            }
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return Save(m, Gen + "/" + name + ".mat");
        }

        static Mesh[] rockMeshes, rockLods, rockHulls;
        static Material rockMat;

        // Rock level of detail: the full mesh up close, a 192-triangle copy of the same shape further out,
        // and nothing once a rock covers only a few pixels (it is lost in the fog by then anyway).
        const float RockLod1Screen = 0.08f, RockCullScreen = 0.003f;
        // small rocks barely show a shadow, so they don't pay for one
        const float RockShadowMinSize = 1.5f;

        static void EnsureRocks()
        {
            if (rockMeshes != null && rockMeshes[0] != null && rockLods != null && rockLods[0] != null &&
                rockMat != null && AssetDatabase.GetAssetPath(rockMat).StartsWith(Gen)) return;
            rockMeshes = new Mesh[6];
            rockLods = new Mesh[6];
            rockHulls = new Mesh[6];
            for (int i = 0; i < rockMeshes.Length; i++)
            {
                rockMeshes[i] = Save(RockMesh(i * 13 + 5), Gen + "/Rock" + i + ".asset");
                rockLods[i] = Save(RockMesh(i * 13 + 5, 4), Gen + "/RockLod" + i + ".asset");     // same shape, far fewer triangles
                rockHulls[i] = Save(RockMesh(i * 13 + 5, 3), Gen + "/RockHull" + i + ".asset");   // low-poly collision shape
            }
            rockMat = Lit("Rock", P.rockColor, 0.12f,
                          AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + P.rockTex), new Vector2(1.5f, 1.5f));
        }

        static GameObject PlaceRock(Transform parent, Vector3 pos, float s, bool collide)
        {
            EnsureRocks();
            var go = new GameObject("Rock");
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler((float)rng.NextDouble() * 12f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 12f);
            go.transform.localScale = new Vector3(s * Mathf.Lerp(0.8f, 1.4f, (float)rng.NextDouble()), s, s * Mathf.Lerp(0.8f, 1.3f, (float)rng.NextDouble()));
            int mi = rng.Next(rockMeshes.Length);
            var shadows = s < RockShadowMinSize ? ShadowCastingMode.Off : ShadowCastingMode.On;
            go.AddComponent<MeshFilter>().sharedMesh = rockMeshes[mi];
            var near = go.AddComponent<MeshRenderer>();
            near.sharedMaterial = rockMat;
            near.shadowCastingMode = shadows;
            if (collide) { var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = rockHulls[mi]; mc.convex = true; }
            go.isStatic = true;
            AddRockLod(go, near, mi, shadows);
            return go;
        }

        /// <summary>Gives a placed rock a low-poly far version and a LODGroup that swaps between them.</summary>
        static void AddRockLod(GameObject rock, MeshRenderer near, int mesh, ShadowCastingMode shadows)
        {
            var far = new GameObject("LOD1");
            far.transform.SetParent(rock.transform, false);
            far.AddComponent<MeshFilter>().sharedMesh = rockLods[mesh];
            var farRenderer = far.AddComponent<MeshRenderer>();
            farRenderer.sharedMaterial = rockMat;
            farRenderer.shadowCastingMode = shadows;
            far.isStatic = true;

            var group = rock.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.CrossFade;
            group.animateCrossFading = true;
            group.SetLODs(new[]
            {
                new LOD(RockLod1Screen, new Renderer[] { near }),
                new LOD(RockCullScreen, new Renderer[] { farRenderer }),
            });
            group.RecalculateBounds();
        }

        static bool NearCaveMouth(float x, float z, float pad)
        {
            foreach (var c in caves)
                for (int i = 0; i < Mathf.Min(16, c.path.Count); i++)
                {
                    var p = c.path[i];
                    float dx = p.x - x, dz = p.z - z;
                    if (dx * dx + dz * dz < (c.radius[i] + pad) * (c.radius[i] + pad)) return true;
                }
            return false;
        }

        /// <summary>
        /// Rocks everywhere: lone stones and boulders all over the map, boulder fields piled on slopes and below
        /// cliffs, and big weathered outcrops (stacks of huge, tilted, half-buried blocks) to climb on.
        /// </summary>
        static void ScatterRocks(Terrain t)
        {
            EnsureRocks();
            var parent = new GameObject("Rocks").transform;
            Mark("rocks start");
            float R() => (float)rng.NextDouble();
            float span = Size * 0.9f;
            bool Ok(float x, float z, float clear)
            {
                if (x * x + z * z < clear * clear || NearCaveMouth(x, z, 8f)) return false;
                if (P.id == "Earth" && Mathf.Abs(x - CutsceneBuilder.EarthCityCx) < CutsceneBuilder.EarthCityHalf + 60f && Mathf.Abs(z) < CutsceneBuilder.EarthCityHalf + 60f) return false;      // the city
                if (P.ocean && GroundY(t, x, z) < P.seaLevel + 0.5f) return false;
                return true;
            }
            float Steep(float x, float z) => t.terrainData.GetSteepness(x / Size + 0.5f, z / Size + 0.5f);
            GameObject Put(float x, float z, float s, float sink, float tilt)
            {
                var go = PlaceRock(parent, new Vector3(x, GroundY(t, x, z) - s * sink, z), s, s > 0.9f);
                go.transform.rotation = Quaternion.Euler(R() * tilt - tilt * 0.5f, R() * 360f, R() * tilt - tilt * 0.5f);
                return go;
            }

            // lone stones and boulders
            int lone = Mathf.RoundToInt(1500 * (Size / 7200f) * (P.id == "Earth" ? 0.35f : 1f));
            for (int i = 0, n = 0; i < lone * 3 && n < lone; i++)
            {
                float x = (R() - 0.5f) * span, z = (R() - 0.5f) * span;
                if (!Ok(x, z, 40f)) continue;
                float k = R();
                float s = k < 0.6f ? Mathf.Lerp(0.5f, 2f, R()) : k < 0.9f ? Mathf.Lerp(2f, 5f, R()) : Mathf.Lerp(5f, 12f, R());
                Put(x, z, s, 0.2f, 20f); n++;
            }
            // boulder fields: on slopes and below cliffs
            int fields = Mathf.RoundToInt(70 * (Size / 7200f));
            for (int f = 0, n = 0; f < fields * 6 && n < fields; f++)
            {
                float cx = (R() - 0.5f) * span, cz = (R() - 0.5f) * span;
                if (!Ok(cx, cz, 120f)) continue;
                if (Steep(cx, cz) < 8f && R() < 0.7f) continue;          // mostly where the ground tilts
                int count = 10 + rng.Next(14);
                for (int k = 0; k < count; k++)
                {
                    float a = R() * Mathf.PI * 2f, d = Mathf.Sqrt(R()) * 28f;
                    float x = cx + Mathf.Cos(a) * d, z = cz + Mathf.Sin(a) * d;
                    if (!Ok(x, z, 60f)) continue;
                    Put(x, z, Mathf.Lerp(1.2f, 7f, R() * R()), 0.25f, 35f);
                }
                n++;
            }
            // outcrops: stacks of huge tilted blocks
            int crops = Mathf.RoundToInt(45 * (Size / 7200f));
            for (int c = 0, n = 0; c < crops * 6 && n < crops; c++)
            {
                float cx = (R() - 0.5f) * span, cz = (R() - 0.5f) * span;
                if (!Ok(cx, cz, 180f)) continue;
                float big = Mathf.Lerp(7f, 16f, R());
                int blocks = 3 + rng.Next(4);
                for (int k = 0; k < blocks; k++)
                {
                    float a = R() * Mathf.PI * 2f, d = R() * big * 0.7f;
                    float x = cx + Mathf.Cos(a) * d, z = cz + Mathf.Sin(a) * d;
                    var go = Put(x, z, big * Mathf.Lerp(0.55f, 1f, R()), 0.3f, 50f);
                    go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(1f, Mathf.Lerp(0.9f, 1.8f, R()), 1f));
                }
                for (int k = 0; k < 8; k++)                                   // rubble round its foot
                {
                    float a = R() * Mathf.PI * 2f, d = big * Mathf.Lerp(0.8f, 1.6f, R());
                    Put(cx + Mathf.Cos(a) * d, cz + Mathf.Sin(a) * d, Mathf.Lerp(0.6f, 2.5f, R()), 0.2f, 30f);
                }
                n++;
            }
        }

        // ------------------------------------------------------------------ ship
        static Mesh Lathe(string name, Vector2[] profile, int seg)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i < profile.Length; i++)
                for (int j = 0; j <= seg; j++)
                {
                    float a = j / (float)seg * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * profile[i].x, profile[i].y, Mathf.Sin(a) * profile[i].x));
                }
            int W = seg + 1;
            for (int i = 0; i < profile.Length - 1; i++)
                for (int j = 0; j < seg; j++)
                {
                    int q = i * W + j;
                    tris.AddRange(new[] { q, q + W, q + 1, q + 1, q + W, q + W + 1 });
                }
            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        static GameObject Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Vector3 rot, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static ShipController BuildShip(Terrain t, Vector3 at)
        {
            var ship = new GameObject("Ship (landed)");
            float y = GroundY(t, at.x, at.z);
            ship.transform.position = new Vector3(at.x, y, at.z);
            ship.transform.rotation = Quaternion.Euler(0f, -35f, 0f);
            var tr = ship.transform;
            Transform flame; Light fl;
            ShipModel(tr, out flame, out fl);

            // the hull's colliders come from the model (ColHull, ColInterior): you can walk in through the hatch

            ParticleSystem dust = null;
            var baseDust = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat");
            if (baseDust != null)
            {
                var dm = new Material(baseDust);
                dm.SetColor("_BaseColor", new Color(P.farColor.r * 0.95f, P.farColor.g * 0.95f, P.farColor.b * 0.95f, 0.35f));
                Save(dm, Gen + "/EngineDust.mat");
                var dgo = new GameObject("Engine dust");
                dgo.transform.SetParent(tr, false);
                dust = dgo.AddComponent<ParticleSystem>();
                var main = dust.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 14f);
                main.startSize = new ParticleSystem.MinMaxCurve(1.5f, 4f);
                main.startColor = new Color(P.farColor.r * 1.2f, P.farColor.g * 1.2f, P.farColor.b * 1.2f, 0.4f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 800;
                main.gravityModifier = -0.02f;
                var em = dust.emission; em.rateOverTime = 0f;
                var sh = dust.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 2.5f; sh.rotation = new Vector3(-90f, 0f, 0f);
                var sz = dust.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));
                var cl = dust.colorOverLifetime; cl.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0f, 1f) });
                cl.color = g;
                var pr = dgo.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = dm; pr.shadowCastingMode = ShadowCastingMode.Off;
            }

            var engine = ship.AddComponent<AudioSource>();
            engine.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/engine.wav");
            engine.loop = true; engine.playOnAwake = false; engine.volume = 0f; engine.spatialBlend = 0.5f; engine.minDistance = 20f;

            // chase camera used while flying
            var camGo = new GameObject("Ship camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 12000f; cam.fieldOfView = 65f;
            camGo.AddComponent<AudioListener>();
            var cd = cam.GetUniversalAdditionalCameraData();
            cd.renderPostProcessing = true;
            cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.transform.position = ship.transform.position + new Vector3(0f, 12f, -30f);
            camGo.SetActive(false);

            var ctl = ship.AddComponent<ShipController>();
            ctl.shipCamera = cam;
            ctl.flame = flame;
            ctl.flameLight = fl;
            ctl.groundDust = dust;
            ctl.engineAudio = engine;
            ctl.planetId = P.scene;
            ctl.landingZone = P.half - 500f;
            ctl.hazeColor = P.haze;
            ctl.centreHeight = 11f;
            return ctl;
        }

        /// <summary>
        /// The land beyond the map: a ring that starts exactly at the terrain's edge (same heights), rolls on into
        /// low hills and falls away with the planet's curvature, so from the air you see a horizon, not a square.
        /// </summary>
        static void BuildFarGround()
        {
            var t = Object.FindFirstObjectByType<Terrain>();
            const int A = 320, Rn = 72;
            const float reach = 46000f, Rp = 30000f;
            float half = Size * 0.5f;
            var v = new List<Vector3>(A * Rn); var uv = new List<Vector2>(A * Rn); var tri = new List<int>();
            var raw = new List<float>(A * Rn);
            float avg = 0f;
            var edge = new float[A];
            for (int j = 0; j < A; j++)
            {
                float a = j / (float)A * Mathf.PI * 2f, c = Mathf.Cos(a), s = Mathf.Sin(a);
                float rE = half / Mathf.Max(Mathf.Abs(c), Mathf.Abs(s));
                float x = c * (rE - 3f), z = s * (rE - 3f);
                edge[j] = t != null ? GroundY(t, x, z) : 4f;
                avg += edge[j] / A;
            }
            float baseLevel = P.ocean ? Mathf.Max(P.seaLevel + 6f, avg * 0.5f) : avg * 0.7f;
            float amp = P.ocean ? 90f : 240f;
            for (int j = 0; j < A; j++)
            {
                float a = j / (float)A * Mathf.PI * 2f, c = Mathf.Cos(a), s = Mathf.Sin(a);
                float rE = half / Mathf.Max(Mathf.Abs(c), Mathf.Abs(s));
                for (int i = 0; i < Rn; i++)
                {
                    float f = i / (float)(Rn - 1);
                    float d = reach * Mathf.Pow(f, 2.3f);
                    float r = rE + d, x = c * r, z = s * r;
                    float w = Smooth(0f, 1800f, d);
                    float hills = baseLevel + amp * (Fbm(x * 0.00042f + 3.1f, z * 0.00042f - 7.7f, 5) + 0.35f * Ridged(x * 0.0011f, z * 0.0011f, 3, 2f));
                    if (P.id == "Earth")                       // jagged snowy ranges beyond the valley
                        hills = baseLevel + 120f + 950f * Mathf.Pow(Ridged(x * 0.00055f + 2f, z * 0.00055f, 6, 2.2f), 1.6f) * Smooth(0f, 3000f, d) + 80f * Fbm(x * 0.002f, z * 0.002f, 3);
                    float hy = Mathf.Lerp(edge[j], hills, w);
                    raw.Add(hy - baseLevel);
                    float y = hy - d * d / (2f * Rp);
                    v.Add(new Vector3(x, y, z));
                    uv.Add(new Vector2(x / 60f, z / 60f));
                }
            }
            for (int j = 0; j < A; j++)
            {
                int j2 = (j + 1) % A;
                for (int i = 0; i < Rn - 1; i++)
                {
                    int q = j * Rn + i, q2 = j2 * Rn + i;
                    tri.AddRange(new[] { q, q2, q + 1, q + 1, q2, q2 + 1 });
                }
            }
            var m = new Mesh { name = "FarGround", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals();
            if (m.normals[Rn / 2].y < 0f) { tri.Reverse(); m.SetTriangles(tri, 0); m.RecalculateNormals(); }
            // high ground gets its own material: snow on Earth and Glacia, bare rock elsewhere
            float snowLine = P.id == "Earth" ? 420f : 260f;
            var low = new List<int>(); var high = new List<int>();
            for (int i = 0; i < tri.Count; i += 3)
            {
                float hh = (raw[tri[i]] + raw[tri[i + 1]] + raw[tri[i + 2]]) / 3f + 40f * Mathf.PerlinNoise(v[tri[i]].x * 0.003f, v[tri[i]].z * 0.003f);
                (hh > snowLine ? high : low).AddRange(new[] { tri[i], tri[i + 1], tri[i + 2] });
            }
            m.subMeshCount = 2; m.SetTriangles(low, 0); m.SetTriangles(high, 1);
            m.RecalculateBounds();
            var mat = Lit("FarGround", P.farColor, 0.05f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + P.farTex), Vector2.one);
            bool snowy = P.id == "Earth" || P.id == "Glacia";
            var hiMat = Lit("FarGroundHigh", snowy ? new Color(0.93f, 0.95f, 1f) : P.rockColor * 0.8f, snowy ? 0.35f : 0.1f,
                            AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + (snowy ? "tex_snow.png" : P.rockTex)), Vector2.one);
            var go = new GameObject("Far ground");
            go.AddComponent<MeshFilter>().sharedMesh = Save(m, Gen + "/FarGround.asset");
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { mat, hiMat };
            mr.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = true;
        }

        /// <summary>The scene's world facts (sea level, gravity) that the runtime scripts read, plus the sea itself.</summary>
        static void BuildWorldInfo()
        {
            var go = new GameObject("World");
            var wi = go.AddComponent<WorldInfo>();
            wi.planetName = P.name;
            wi.seaLevel = P.ocean ? P.seaLevel : float.NegativeInfinity;
            wi.gravity = P.gravity;
            wi.breathable = P.earth || P.id == "Verdis";
            wi.lava = P.extraMode == "lava";
            wi.o2Mult = P.id == "Glacia" ? 1.5f : 1f;
            if (!P.ocean) return;

            var plane = new Mesh { name = "Sea" };
            float r = P.half + 400f;
            plane.SetVertices(new List<Vector3> { new Vector3(-r, 0, -r), new Vector3(-r, 0, r), new Vector3(r, 0, r), new Vector3(r, 0, -r) });
            plane.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(0, r / 20f), new Vector2(r / 20f, r / 20f), new Vector2(r / 20f, 0) });
            plane.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            plane.RecalculateNormals(); plane.RecalculateBounds();
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", P.waterColor);
            m.SetFloat("_Smoothness", 0.93f);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            Save(m, Gen + "/Sea.mat");
            var sea = new GameObject("Sea");
            sea.transform.position = new Vector3(0f, P.seaLevel, 0f);
            sea.AddComponent<MeshFilter>().sharedMesh = Save(plane, Gen + "/Sea.asset");
            var mr = sea.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void BuildAudio()
        {
            var go = new GameObject("Ambient sound");
            var a = go.AddComponent<AmbientAudio>();
            a.wind = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/wind.wav");
            a.cave = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/cave.wav");
        }


        // ------------------------------------------------------------------ caves
        class Cave { public List<Vector3> path = new List<Vector3>(); public List<float> radius = new List<float>(); }
        static List<Cave> caves = new List<Cave>();

        static Vector3 FindCaveSite(Terrain t, float x, float z)
        {
            var td = t.terrainData;
            for (int k = 0; k < 400; k++)
            {
                float jx = x + (float)(rng.NextDouble() - 0.5) * k * 1.5f;
                float jz = z + (float)(rng.NextDouble() - 0.5) * k * 1.5f;
                float u = jx / Size + 0.5f, v = jz / Size + 0.5f;
                float steep = td.GetSteepness(u, v);
                float gy = GroundY(t, jx, jz);
                bool clearOfPad = jx * jx + jz * jz > 200f * 200f;                    // never next to the ship
                bool dry = WorldSea() < gy - 3f;
                if (clearOfPad && dry && steep < 9f && gy > -2f && gy < 14f) return new Vector3(jx, gy, jz);
            }
            float fx = x * 2.2f, fz = z * 2.2f;                                         // nothing suitable: push it further out
            return new Vector3(fx, GroundY(t, fx, fz), fz);
        }

        static float WorldSea() => P.ocean ? P.seaLevel : -9999f;

        static Cave CavePath(Terrain t, Vector3 mouth, float yaw, int seed)
        {
            var c = new Cave();
            float baseR = 4.4f;
            Vector3 p = mouth + Vector3.up * baseR * 0.5f;      // floor of the tunnel starts at ground level
            const float step = 2.5f;
            int descend = 24, cruise = 46, chamber = 12, close = 6;
            int total = descend + cruise + chamber + close;
            float chamberR = Mathf.Lerp(11f, 14f, (float)new System.Random(seed).NextDouble());
            for (int i = 0; i < total; i++)
            {
                float r = baseR * (1f + 0.22f * N(i * 0.13f + seed, seed * 0.7f));
                int ci = i - descend - cruise;
                if (ci >= 0 && ci < chamber) r = Mathf.Lerp(r, chamberR, Smooth(0f, 5f, ci));
                if (ci >= chamber) r = Mathf.Lerp(chamberR, 1.2f, (ci - chamber + 1) / (float)close);
                c.path.Add(p);
                c.radius.Add(r);

                yaw += 9f * N(i * 0.11f + seed * 3.1f, 4.2f);
                float pitch = i < descend ? -Smooth(0f, 3f, i) * 24f : 3f * N(i * 0.2f, seed);
                if (ci >= 0) pitch = 0f;
                float ry = yaw * Mathf.Deg2Rad, rp = pitch * Mathf.Deg2Rad;
                p += new Vector3(Mathf.Sin(ry) * Mathf.Cos(rp), Mathf.Sin(rp), Mathf.Cos(ry) * Mathf.Cos(rp)) * step;
            }
            // keep the tunnel roof well under the ground once it is in, then smooth the floor
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = descend; i < c.path.Count; i++)
                {
                    var q = c.path[i];
                    float roof = q.y + (c.radius[i] - baseR) * 0.5f + c.radius[i] * 1.15f;
                    float limit = GroundY(t, q.x, q.z) - 4f;
                    if (roof > limit) { q.y -= roof - limit; c.path[i] = q; }
                }
                for (int it = 0; it < 6; it++)
                    for (int i = descend - 2; i < c.path.Count - 1; i++)
                    {
                        var q = c.path[i];
                        q.y = Mathf.Min(q.y, (c.path[i - 1].y + q.y + c.path[i + 1].y) / 3f);
                        c.path[i] = q;
                    }
            }
            return c;
        }

        static Mesh TubeMesh(Cave c, int seed, out Vector3[] centres)
        {
            const int seg = 34;
            float baseR = c.radius[0];
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            int n = c.path.Count;
            centres = new Vector3[n];
            float arc = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 tan = (c.path[Mathf.Min(i + 1, n - 1)] - c.path[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, tan).normalized;
                Vector3 up = Vector3.Cross(tan, side);
                float R = c.radius[i];
                // big rooms are raised so their floor lines up with the tunnel floor
                Vector3 ctr = c.path[i] + Vector3.up * Mathf.Max(0f, R - baseR) * 0.5f;
                centres[i] = ctr;
                if (i > 0) arc += Vector3.Distance(c.path[i], c.path[i - 1]);
                for (int j = 0; j <= seg; j++)
                {
                    float a = j / (float)seg * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    float k = 1f + 0.2f * N(ca * 1.4f + i * 0.23f + seed, sa * 1.4f + i * 0.19f)
                                 + 0.08f * N(ca * 4f + i * 0.7f, sa * 4f + seed);
                    float lx = ca * R * 1.12f * k;
                    float ly = sa * R * k;
                    float floor = -0.5f * R;
                    if (ly < floor) ly = floor + 0.04f * R * N(ca * 6f + i * 0.9f, seed);   // walkable floor
                    if (j == 0 || j == seg) { lx = R * 1.12f; ly = 0f; }                      // close the seam
                    verts.Add(ctr + side * lx + up * ly);
                    uvs.Add(new Vector2(j / (float)seg * 2f * Mathf.PI * R / 5f, arc / 5f));
                }
            }
            int W = seg + 1;
            for (int i = 0; i < n - 1; i++)
                for (int j = 0; j < seg; j++)
                {
                    int q = i * W + j;
                    tris.AddRange(new[] { q, q + W, q + 1, q + 1, q + W, q + W + 1 });   // normals face inward
                }

            // outer skin: gives the tunnel a thick rock wall, so the entrance is a solid outcrop with a lip
            int outer = verts.Count;
            var thick = new float[seg + 1];
            for (int i = 0; i < n; i++)
            {
                Vector3 tan = (c.path[Mathf.Min(i + 1, n - 1)] - c.path[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, tan).normalized;
                Vector3 up = Vector3.Cross(tan, side);
                float R = c.radius[i];
                for (int j = 0; j <= seg; j++)
                {
                    float a = j / (float)seg * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    float k = 1f + 0.2f * N(ca * 1.4f + i * 0.23f + seed, sa * 1.4f + i * 0.19f);
                    float th = 1.8f + 1.4f * (0.5f + 0.5f * N(ca * 2.2f + i * 0.31f + seed * 2f, sa * 2.2f + i * 0.27f));
                    if (j == seg) th = thick[0];
                    thick[j] = th;
                    float lx = ca * (R * 1.12f * k + th);
                    float ly = sa * (R * k + th);
                    float floor = -0.5f * R - th;
                    if (ly < floor) ly = floor;
                    if (j == 0 || j == seg) { lx = R * 1.12f + th; ly = 0f; }
                    verts.Add(centres[i] + side * lx + up * ly);
                    uvs.Add(new Vector2(j / (float)seg * 2f * Mathf.PI * (R + th) / 5f, i * 0.5f));
                }
            }
            for (int i = 0; i < n - 1; i++)
                for (int j = 0; j < seg; j++)
                {
                    int q = outer + i * W + j;
                    tris.AddRange(new[] { q, q + 1, q + W, q + 1, q + W + 1, q + W });   // normals face outward
                }
            // the lip joining inner and outer wall at the mouth (own vertices so normals stay crisp)
            int rim = verts.Count;
            for (int j = 0; j <= seg; j++)
            {
                verts.Add(verts[j]); uvs.Add(new Vector2(j / (float)seg * 6f, 0f));
                verts.Add(verts[outer + j]); uvs.Add(new Vector2(j / (float)seg * 6f, 0.6f));
            }
            for (int j = 0; j < seg; j++)
            {
                int a0 = rim + j * 2, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                tris.AddRange(new[] { a0, a1, b0, a1, b1, b0 });
            }
            var m = new Mesh { name = "CaveTube", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        static bool InTube(Vector3 p, Vector3[] ctr, List<float> radius, int upto, float shrink)
        {
            for (int i = 0; i < Mathf.Min(upto, ctr.Length - 1); i++)
            {
                Vector3 a = ctr[i], b = ctr[i + 1], ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
                Vector3 q = a + ab * t;
                float R = Mathf.Lerp(radius[i], radius[i + 1], t) * shrink;
                Vector3 d = p - q;
                if (d.y < -0.42f * R) continue;              // below the floor stays solid
                if (new Vector2(d.x, d.z).magnitude < R * 1.05f && Mathf.Abs(d.y) < R) return true;
            }
            return false;
        }

        static void BuildCaves(Terrain t)
        {
            caves.Clear();
            var td = t.terrainData;
            var caveMat = Lit("CaveRock", P.caveColor, P.ice ? 0.6f : 0.18f,
                              AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + P.caveTex), new Vector2(1.6f, 1.6f));
            caveMat.SetFloat("_Cull", 0f);                                  // visible from both sides (the entrance arch)
            caveMat.doubleSidedGI = true;
            var crystalMat = Lit("Crystal", P.crystalColor, 0.95f, null, null, P.crystalGlow);
            var crystalMesh = Save(Lathe("Crystal", new[] { new Vector2(0f, -0.2f), new Vector2(0.5f, -0.2f), new Vector2(0.5f, 0.72f), new Vector2(0f, 1f) }, 6), Gen + "/CrystalMesh.asset");

            var sites = new[] { new Vector4(-70f, 150f, 15f, 0f), new Vector4(430f, -320f, 200f, 0f), new Vector4(-520f, 400f, 300f, 0f) };
            int res = td.holesResolution;
            var holes = td.GetHoles(0, 0, res, res);
            var parent = new GameObject("Caves").transform;
            var rimParent = new GameObject("Cave entrance rocks").transform;
            rimParent.SetParent(parent);

            for (int ci = 0; ci < sites.Length; ci++)
            {
                var mouth = FindCaveSite(t, sites[ci].x, sites[ci].y);
                Mark("cave " + ci + " site " + mouth);
                var cave = CavePath(t, mouth, sites[ci].z, 100 + ci * 37);
                Mark("cave " + ci + " path " + cave.path.Count);
                caves.Add(cave);
                Vector3[] ctr;
                var mesh = Save(TubeMesh(cave, ci * 11 + 3, out ctr), Gen + "/Cave" + ci + ".asset");

                Mark("cave " + ci + " mesh " + mesh.vertexCount);
                var go = new GameObject("Cave " + (ci + 1));
                go.transform.SetParent(parent);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = caveMat;
                mr.shadowCastingMode = ShadowCastingMode.TwoSided;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                go.isStatic = true;
                Mark("cave " + ci + " collider ok");
                var zone = go.AddComponent<CaveZone>();
                zone.path = ctr;
                zone.radius = cave.radius.ToArray();

                // cut the entrance out of the terrain where the ground passes through the tunnel
                float cell = Size / res;
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                for (int i = 0; i < 18; i++)
                {
                    minX = Mathf.Min(minX, ctr[i].x - 16f); maxX = Mathf.Max(maxX, ctr[i].x + 16f);
                    minZ = Mathf.Min(minZ, ctr[i].z - 16f); maxZ = Mathf.Max(maxZ, ctr[i].z + 16f);
                }
                int x0 = Mathf.Max(0, (int)((minX + Size * 0.5f) / cell)), x1 = Mathf.Min(res - 1, (int)((maxX + Size * 0.5f) / cell));
                int z0 = Mathf.Max(0, (int)((minZ + Size * 0.5f) / cell)), z1 = Mathf.Min(res - 1, (int)((maxZ + Size * 0.5f) / cell));
                var cut = new List<Vector2Int>();
                for (int iz = z0; iz <= z1; iz++)
                    for (int ix = x0; ix <= x1; ix++)
                    {
                        float wx = (ix + 0.5f) * cell - Size * 0.5f, wz = (iz + 0.5f) * cell - Size * 0.5f;
                        var gp = new Vector3(wx, GroundY(t, wx, wz), wz);
                        if (InTube(gp, ctr, cave.radius, 18, 0.92f)) { holes[iz, ix] = false; cut.Add(new Vector2Int(ix, iz)); }
                    }
                Mark("cave " + ci + " holes " + cut.Count);
                // boulders around the rim hide the jagged edge of the cut
                foreach (var c in cut)
                {
                    if (rng.NextDouble() > 0.55) continue;
                    bool edge = false;
                    for (int dz = -1; dz <= 1 && !edge; dz++)
                        for (int dx = -1; dx <= 1 && !edge; dx++)
                        {
                            int ex = c.x + dx, ez = c.y + dz;
                            if (ex >= 0 && ez >= 0 && ex < res && ez < res && holes[ez, ex] && !cut.Contains(new Vector2Int(ex, ez))) edge = true;
                        }
                    if (!edge) continue;
                    float wx = (c.x + 0.5f) * cell - Size * 0.5f, wz = (c.y + 0.5f) * cell - Size * 0.5f;
                    var gp = new Vector3(wx, GroundY(t, wx, wz), wz);
                    if (InTube(gp + Vector3.up * 0.5f, ctr, cave.radius, 3, 0.8f)) continue;   // keep the doorway clear
                    PlaceRock(rimParent, gp, Mathf.Lerp(1.3f, 2.8f, (float)rng.NextDouble()), true);
                }

                // a heap of boulders over the entrance so it reads as a rocky outcrop, not a pipe
                for (int i = 0; i < 6; i += 2)
                {
                    Vector3 tan = (ctr[i + 1] - ctr[i]).normalized;
                    Vector3 side = Vector3.Cross(Vector3.up, tan).normalized;
                    float R = cave.radius[i];
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        float sc = Mathf.Lerp(1.8f, 3.2f, (float)rng.NextDouble());
                        Vector3 sp = ctr[i] + side * sgn * (R * 1.12f + 3f + sc * 0.5f);
                        sp.y = GroundY(t, sp.x, sp.z) - sc * 0.25f;                 // half buried in the sand
                        PlaceRock(rimParent, sp, sc, false);
                    }
                }

                // a faint glow of minerals growing out of the walls of the far chamber
                int mid = cave.path.Count - 9;
                Vector3 room = ctr[mid];
                float roomR = cave.radius[mid];
                Physics.SyncTransforms();
                int grown = 0;
                for (int k = 0; k < 120 && grown < 16; k++)
                {
                    Vector3 dir = new Vector3((float)rng.NextDouble() * 2f - 1f, Mathf.Lerp(-1f, 0.55f, (float)rng.NextDouble()), (float)rng.NextDouble() * 2f - 1f).normalized;
                    RaycastHit hit;
                    if (!Physics.Raycast(room, dir, out hit, roomR * 2.5f) || hit.collider.gameObject != go) continue;
                    Vector3 nrm = Vector3.Dot(hit.normal, room - hit.point) < 0f ? -hit.normal : hit.normal;   // face into the room
                    int n = 2 + rng.Next(4);
                    for (int q = 0; q < n; q++)
                    {
                        var cr = new GameObject("Crystal");
                        cr.transform.SetParent(go.transform);
                        cr.transform.position = hit.point - nrm * 0.12f + Random.insideUnitSphere * 0.35f;
                        cr.transform.rotation = Quaternion.FromToRotation(Vector3.up, nrm) * Quaternion.Euler(Mathf.Lerp(-28f, 28f, (float)rng.NextDouble()), (float)rng.NextDouble() * 360f, Mathf.Lerp(-28f, 28f, (float)rng.NextDouble()));
                        float h = Mathf.Lerp(0.35f, 1.3f, Mathf.Pow((float)rng.NextDouble(), 1.6f));
                        cr.transform.localScale = new Vector3(h * 0.28f, h, h * 0.28f);
                        cr.AddComponent<MeshFilter>().sharedMesh = crystalMesh;
                        var cmr = cr.AddComponent<MeshRenderer>();
                        cmr.sharedMaterial = crystalMat;
                        cmr.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    grown++;
                }
                var glow = new GameObject("Mineral glow");
                glow.transform.SetParent(go.transform);
                glow.transform.position = room;
                var gl = glow.AddComponent<Light>();
                gl.type = LightType.Point; gl.color = new Color(0.35f, 0.85f, 1f); gl.range = roomR * 1.7f; gl.intensity = 1.6f;
                gl.shadows = LightShadows.None;
            }
            Mark("setting holes");
            td.SetHoles(0, 0, holes);
            Mark("holes set");
            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ day / night
        static Mesh StarMesh()
        {
            var r = new System.Random(4242);
            var verts = new List<Vector3>(); var cols = new List<Color>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            Vector3 bandN = new Vector3(0.35f, 0.6f, 0.72f).normalized;      // the galaxy's plane
            for (int i = 0; i < 4200; i++)
            {
                Vector3 d;
                do { d = new Vector3((float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f); } while (d.sqrMagnitude > 1f || d.sqrMagnitude < 0.01f);
                d.Normalize();
                if (i < 1800) d = (d - bandN * Vector3.Dot(d, bandN) * (0.85f + 0.15f * (float)r.NextDouble())).normalized;   // crowd along the band
                float m = Mathf.Pow((float)r.NextDouble(), 6f);
                float size = Mathf.Lerp(0.0016f, 0.0055f, m);
                float b = Mathf.Lerp(0.25f, 1.4f, m) * (i < 1800 ? 0.6f : 1f);
                float temp = (float)r.NextDouble();
                Color c = temp < 0.2f ? new Color(0.7f, 0.8f, 1f) : temp > 0.85f ? new Color(1f, 0.82f, 0.6f) : new Color(1f, 0.97f, 0.92f);
                Vector3 a = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized * size;
                Vector3 bb = Vector3.Cross(d, a).normalized * size;
                int s0 = verts.Count;
                verts.Add(d - a - bb); verts.Add(d - a + bb); verts.Add(d + a + bb); verts.Add(d + a - bb);
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0));
                for (int k = 0; k < 4; k++) cols.Add(c * b);
                tris.AddRange(new[] { s0, s0 + 1, s0 + 2, s0, s0 + 2, s0 + 3 });
            }
            var mesh = new Mesh { name = "Stars" };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
            return mesh;
        }

        static void BuildDayNight(Light sun)
        {
            var moonGo = new GameObject("Moonlight");
            var moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.62f, 0.72f, 1f);
            moon.intensity = 0f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.8f;

            var starShader = Shader.Find("Wanderer/Stars");
            Material starMat = null;
            Transform dome = null;
            if (starShader != null)
            {
                starMat = Save(new Material(starShader), Gen + "/Stars.mat");
                starMat.SetFloat("_Fade", 0f);
                var sg = new GameObject("Star dome");
                sg.transform.localScale = Vector3.one * 3000f;
                sg.AddComponent<MeshFilter>().sharedMesh = Save(StarMesh(), Gen + "/StarMesh.asset");
                var smr = sg.AddComponent<MeshRenderer>();
                smr.sharedMaterial = starMat;
                smr.shadowCastingMode = ShadowCastingMode.Off;
                smr.receiveShadows = false;
                dome = sg.transform;
            }

            var cyc = new GameObject("Day-night cycle").AddComponent<DayNightCycle>();
            cyc.sun = sun;
            cyc.moon = moon;
            cyc.sky = RenderSettings.skybox;
            cyc.stars = starMat;
            cyc.starDome = dome;
            cyc.timeOfDay = P.pad ? 0.72f : 0.33f;
            cyc.skyDay = Color.Lerp(P.skyZenith, P.skyHorizon, 0.5f); cyc.horizonDay = P.skyHorizon; cyc.groundDay = P.skyBelow * 0.7f;
            cyc.zenithDay = P.skyZenith; cyc.belowDay = P.skyBelow;
            cyc.fogDay = Color.Lerp(P.skyHorizon, P.fogDay, 0.35f); cyc.fogSunset = P.fogSunset; cyc.sunNoon = P.sunNoon; cyc.sunLow = P.sunLow;
            cyc.sunIntensity = P.sunIntensity; cyc.fogDensity = P.fogDensity;
            cyc.starsAlways = P.nightWorld;
            cyc.skyNight = Color.Lerp(cyc.skyNight, P.skyDay, 0.3f);
        }

        // ------------------------------------------------------------------ player
        /// <summary>The suit's materials, as the intro film made them (Generated/Intro/Suit_*.mat).</summary>
        static Material PlayerSuitMat(string fbxName)
        {
            string[] keys = { "NeonCyan", "NeonViolet", "Fabric", "Shell", "Metal", "Rubber", "Dark", "Visor", "Lamp", "Led", "Screen" };
            string file = "Suit_Other";
            foreach (var k in keys) if (fbxName.Contains(k)) { file = "Suit_" + k; break; }
            if (fbxName.Contains("Stripe")) file = "Suit_Stripe0";
            var m = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Generated/Intro/" + file + ".mat");
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.SetColor("_BaseColor", new Color(0.7f, 0.72f, 0.75f)); m.SetFloat("_Smoothness", 0.3f);
            }
            return m;
        }

        static AstronautController BuildPlayer(Terrain t)
        {
            var player = new GameObject("Astronaut");
            player.transform.position = new Vector3(0f, t != null ? GroundY(t, 0f, 0f) + 0.1f : 0f, -4f);     // no terrain: the space ship
            player.transform.rotation = Quaternion.Euler(0f, 40f, 0f);   // facing the ship
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0f, 0.9f, 0f); cc.slopeLimit = 50f; cc.stepOffset = 0.45f;

            var head = new GameObject("Head");
            head.transform.SetParent(player.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            var cam = head.AddComponent<Camera>();
            head.tag = "MainCamera";
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 12000f;
            cam.fieldOfView = 70f;
            head.AddComponent<AudioListener>();
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.renderShadows = true;

            // the helmet lamp: a spot light just above the visor (no torch floating in front of you)
            var torch = new GameObject("Helmet lamp");
            torch.transform.SetParent(head.transform, false);
            torch.transform.localPosition = new Vector3(0f, 0.12f, 0.12f);
            var beamGo = new GameObject("Beam");
            beamGo.transform.SetParent(head.transform, false);
            beamGo.transform.localPosition = new Vector3(0f, 0.12f, 0.15f);
            beamGo.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
            var beam = beamGo.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.range = 110f;
            beam.spotAngle = 68f;
            beam.innerSpotAngle = 26f;
            beam.intensity = 130f;
            beam.color = new Color(1f, 0.96f, 0.9f);
            beam.shadows = LightShadows.Soft;
            beam.shadowNearPlane = 0.3f;


            // fine dust drifting on the wind
            var dustMat = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat");
            if (dustMat != null)
            {
                var dm = new Material(dustMat);
                // each world's own weather: ash flakes, pollen, rising embers, snow, glowing spores
                string wx = P.weather;
                Color baseCol = wx == "ember" ? new Color(4f, 1.6f, 0.35f, 1f) : wx == "spore" ? new Color(0.5f, 3f, 2.4f, 1f)
                              : new Color(P.dustColor.r, P.dustColor.g, P.dustColor.b, wx == "snow" ? 0.9f : 0.55f);
                dm.SetColor("_BaseColor", baseCol);
                Save(dm, Gen + "/Dust.mat");
                var dgo = new GameObject("Dust");
                dgo.transform.SetParent(player.transform, false);
                dgo.transform.localPosition = new Vector3(0f, wx == "snow" ? 6f : wx == "ember" ? -1f : 2f, 0f);
                var ps = dgo.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
                main.startSpeed = 0f;
                main.startSize = wx == "snow" ? new ParticleSystem.MinMaxCurve(0.03f, 0.09f)
                               : wx == "ash" ? new ParticleSystem.MinMaxCurve(0.02f, 0.07f)
                               : new ParticleSystem.MinMaxCurve(0.015f, 0.05f);
                main.startColor = wx == "ember" || wx == "spore" ? Color.white : P.dustColor;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 1500;
                var em = ps.emission; em.rateOverTime = wx == "snow" ? 340f : wx == "ember" ? 110f : wx == "spore" ? 90f : wx == "pollen" ? 70f : 160f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(40f, 5f, 40f);
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(1.8f, 3.4f); vel.z = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(main.startSize.constantMin * 1.6f, main.startSize.constantMax * 1.6f);
                vel.y = wx == "snow" ? new ParticleSystem.MinMaxCurve(-2.2f, -1.1f)
                      : wx == "ash" ? new ParticleSystem.MinMaxCurve(-0.7f, -0.2f)
                      : wx == "ember" ? new ParticleSystem.MinMaxCurve(0.6f, 1.8f)
                      : wx == "spore" ? new ParticleSystem.MinMaxCurve(0.05f, 0.35f)
                      : new ParticleSystem.MinMaxCurve(-0.15f, 0.25f);
                var noise = ps.noise; noise.enabled = true; noise.strength = 0.6f; noise.frequency = 0.35f;
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var pr = dgo.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = dm;
                pr.shadowCastingMode = ShadowCastingMode.Off;

                // the wind: gusts, ground drift, leaves / snow / embers / spores, rolling dust clouds, dust devils
                var sm = new Material(dustMat);
                sm.SetColor("_BaseColor", Color.white);
                Save(sm, Gen + "/WindSoft.mat");
                var wgo = new GameObject("Wind");
                var wfx = wgo.AddComponent<WindFX>();
                wfx.weather = wx; wfx.soft = sm;
                wfx.groundTint = new Color(P.farColor.r, P.farColor.g, P.farColor.b, 1f);
                wfx.baseWind = wx == "snow" ? 9f : wx == "spore" ? 4f : wx == "pollen" ? 5f : 7.5f;
            }

            var ctl = player.AddComponent<AstronautController>();
            ctl.gravity = P.gravity;
            ctl.acceleration = 10f * Mathf.Lerp(0.3f, 1f, P.grip);   // Glacia's ice is slippery
            ctl.cameraPivot = head.transform;
            ctl.flashlight = beam;
            ctl.flashlightModel = torch.transform;
            var steps = new List<AudioClip>();
            for (int i = 0; i < 6; i++)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/step_sand_" + i + ".wav");
                if (c != null) steps.Add(c);
            }
            ctl.footsteps = steps.ToArray();
            // a sound set for every kind of ground (made by Tools/step_sounds.py), picked by what is under the boots
            var sets = new List<AstronautController.StepSet>();
            foreach (var kind in new[] { "metal", "rung", "rock", "concrete", "gravel", "grass", "soil", "snow", "ice", "ash", "sand" })
            {
                var clips = new List<AudioClip>();
                for (int i = 0; i < 6; i++) { var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/step_" + kind + "_" + i + ".wav"); if (c != null) clips.Add(c); }
                if (clips.Count > 0) sets.Add(new AstronautController.StepSet { kind = kind, clips = clips.ToArray() });
            }
            ctl.stepSets = sets.ToArray();
            // your own body: the suit from the crew film, seen from inside the helmet (legs, arms, gloves on the rungs)
            var suit = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Crew/Astronaut_Player.fbx");
            if (suit != null)
            {
                var bodyGo = new GameObject("Body"); bodyGo.transform.SetParent(player.transform, false);
                var sm = (GameObject)Object.Instantiate(suit); sm.name = "Suit"; sm.transform.SetParent(bodyGo.transform, false);
                sm.transform.localPosition = new Vector3(0f, 0f, -0.22f); sm.transform.localRotation = Quaternion.identity;
                foreach (var r in sm.GetComponentsInChildren<Renderer>(true))
                {
                    var ms = r.sharedMaterials;
                    for (int k = 0; k < ms.Length; k++) ms[k] = PlayerSuitMat(ms[k] != null ? ms[k].name : "");
                    r.sharedMaterials = ms;
                }
                var fb = bodyGo.AddComponent<FirstPersonBody>(); fb.owner = ctl; fb.model = sm.transform;
            }
            else Debug.LogWarning("[Wanderer] no player suit model: no first-person body");
            ctl.clickSound = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/click.wav");
            ctl.SetFlashlight(false);
            return ctl;
        }

        // ------------------------------------------------------------------ post-processing
        static void BuildVolume()
        {
            var profile = Save(ScriptableObject.CreateInstance<VolumeProfile>(), Gen + "/KeplerAshVolume.asset");
            var tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.55f);
            bloom.threshold.Override(1.0f);
            bloom.scatter.Override(0.65f); bloom.clamp.Override(5f);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.35f);
            ca.contrast.Override(14f);
            ca.saturation.Override(10f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.22f);
            vig.smoothness.Override(0.45f);
            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(6f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("Post-processing");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
        }

        static void AddToBuild(string path)
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == path)) list.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
