using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Wanderer > Worlds > Intro: builds the opening cutscene's sets in one scene.
    ///  - A launch pad on a dusty, starving Earth at dusk: concrete pad, a lattice gantry with two access arms, floodlight
    ///    masts, a distant city skyline with lit windows, the ship standing on its tail, the five astronauts (Blender models).
    ///  - Far away, a space set: the dried-out Earth of 2303 with clouds, city lights and air glow, Kepler-Ash, stars, the ship in flight.
    /// Environment notes (Covingsworth): block out first, layer materials, atmosphere (fog + haze), simple strong light.
    /// </summary>
    public static partial class CutsceneBuilder
    {
        const string Root = "Assets/Wanderer", Tex = Root + "/Textures";
        static string Gen = Root + "/Generated/Intro";      // where materials go (the playable launch pad uses its own folder)
        static readonly Vector3 SpaceAt = new Vector3(0f, 40000f, 160000f);

        static readonly HashSet<string> savedThisRun = new HashSet<string>();   // a second set asking for the same material reuses it
        static T Save<T>(T o, string path) where T : Object
        {
            if (savedThisRun.Contains(path)) { var have = AssetDatabase.LoadAssetAtPath<T>(path); if (have != null) return have; }
            savedThisRun.Add(path);
            var old = AssetDatabase.LoadAssetAtPath<T>(path);
            if (old != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(o, path); return o;
        }

        static Material Lit(string name, Color c, float smooth, Texture tex = null, float tile = 1f, Color? emit = null, float metal = 0f, Texture emitTex = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (tex != null) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", Vector2.one * tile); }
            if (emit.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit.Value);
                if (emitTex != null) { m.SetTexture("_EmissionMap", emitTex); m.SetTextureScale("_EmissionMap", Vector2.one * tile); }
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return Save(m, Gen + "/" + name + ".mat");
        }

        static Material Particle(string name, Color c, bool additive, Texture tex)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            return Save(m, Gen + "/" + name + ".mat");
        }

        static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m, Vector3? rot = null)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = size;
            g.transform.localEulerAngles = rot ?? Vector3.zero;
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
            return g;
        }

        static Texture2D SoftDot()
        {
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, true) { name = "SoftDot", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f;
                    float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                    float n = 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.15f, y * 0.15f);
                    t.SetPixel(x, y, new Color(1, 1, 1, a * n));
                }
            t.Apply(true);
            return Save(t, Gen + "/SoftDot.asset");
        }

        /// <summary>An exhaust plume: a soft cone 1 m long pointing down -Y from its origin, UV v = 0 at the nozzle.</summary>
        static Mesh PlumeMesh()
        {
            const int seg = 32, rings = 24;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;
                float r = Mathf.Lerp(1f, 1.9f, Mathf.Pow(t, 0.7f)) * (1f - 0.15f * Mathf.Sin(t * Mathf.PI * 4f) * (1f - t));   // shock diamonds near the nozzle
                for (int i = 0; i <= seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    v.Add(new Vector3(Mathf.Cos(a) * r, -t, Mathf.Sin(a) * r)); uv.Add(new Vector2(i / (float)seg, t));
                }
            }
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < seg; i++)
                {
                    int a = j * (seg + 1) + i, b = a + seg + 1;
                    tri.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            var m = new Mesh { name = "Plume" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return Save(m, Gen + "/Plume.asset");
        }

        static Texture2D PlumeTex()
        {
            var t = new Texture2D(64, 128, TextureFormat.RGBA32, true) { name = "PlumeTex", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 64; x++)
                {
                    float k = y / 127f;                                                  // 0 at the nozzle
                    var c = Color.Lerp(new Color(0.85f, 0.9f, 1f), new Color(1f, 0.62f, 0.25f), Mathf.Clamp01(k * 2.5f));
                    c = Color.Lerp(c, new Color(1f, 0.35f, 0.1f), Mathf.Clamp01((k - 0.4f) * 1.6f));
                    float flick = 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.25f, y * 0.18f);
                    c.a = Mathf.Pow(1f - k, 1.6f) * flick;
                    t.SetPixel(x, y, c);
                }
            t.Apply(true);
            return Save(t, Gen + "/PlumeTex.asset");
        }

        static Transform Plume(Transform parent, string name, Vector3 worldPos, Vector3 worldDir, float radius, float length, Material m, Mesh mesh)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, true);
            g.transform.position = worldPos; g.transform.rotation = Quaternion.FromToRotation(Vector3.down, worldDir);
            g.transform.localScale = Vector3.one;
            var inner = new GameObject("Shape"); inner.transform.SetParent(g.transform, false);
            inner.transform.localScale = new Vector3(radius, length, radius);
            inner.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = inner.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
            g.SetActive(false);
            return g.transform;
        }

        static Texture2D Windows()
        {
            var r = new System.Random(7);
            var t = new Texture2D(128, 256, TextureFormat.RGBA32, true) { name = "CityWindows", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var px = new Color[128 * 256];
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 128; x++)
                {
                    int wx = x % 8, wy = y % 10, cx = x / 8, cy = y / 10;
                    bool win = wx > 1 && wx < 7 && wy > 2 && wy < 9;
                    var rr = new System.Random(cx * 977 + cy * 131);
                    bool lit = win && rr.NextDouble() < 0.28;
                    float warm = (float)rr.NextDouble();
                    px[y * 128 + x] = lit ? Color.Lerp(new Color(1f, 0.72f, 0.4f), new Color(0.75f, 0.85f, 1f), warm * 0.4f) * (0.6f + 0.4f * (float)rr.NextDouble()) : Color.black;
                }
            t.SetPixels(px); t.Apply(true);
            return Save(t, Gen + "/CityWindows.asset");
        }

        static Bounds RendererBounds(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>();
            var b = new Bounds(g.transform.position, Vector3.zero); bool first = true;
            foreach (var r in rs) { if (r is ParticleSystemRenderer) continue; if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
            return b;
        }

        /// <summary>The ship, scaled to 'length' metres, its nose (local +Z) along 'nose'.</summary>
        static GameObject PlaceShip(GameObject prefab, Transform parent, Vector3 nose, float length, string name)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab); g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = Vector3.zero; g.transform.localRotation = Quaternion.identity; g.transform.localScale = Vector3.one;
            foreach (var c in g.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            foreach (var mb in g.GetComponentsInChildren<MonoBehaviour>()) Object.DestroyImmediate(mb);
            var b = RendererBounds(g);
            float l = Mathf.Max(b.size.x, b.size.y, b.size.z);
            g.transform.localScale = Vector3.one * (length / Mathf.Max(0.01f, l));
            var pivot = new GameObject(name + " pivot").transform; pivot.SetParent(parent, false);
            b = RendererBounds(g);
            g.transform.SetParent(pivot, true);
            g.transform.position -= b.center - pivot.position;               // centre the model on its pivot
            pivot.rotation = Quaternion.LookRotation(nose, Mathf.Abs(Vector3.Dot(nose, Vector3.up)) > 0.9f ? Vector3.back : Vector3.up);
            return pivot.gameObject;
        }

        static Dictionary<string, Material> shipMats;
        static Material ShipMat(string n)
        {
            if (shipMats.TryGetValue(n, out var m)) return m;
            m = PlanetBuilder.ShipMat(n);                  // shared with the in-game ship (Generated/Ship)
            shipMats[n] = m; return m;
        }

        /// <summary>The Blender ship (Models/Ship/WandererShip.fbx, ~36 m, built standing up), centred on a pivot whose +Z is its nose.</summary>
        static GameObject PlaceBlenderShip(Transform parent, Vector3 nose, string name, bool folded = false)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Ship/WandererShip.fbx");
            var g = (GameObject)PrefabUtility.InstantiatePrefab(model); g.name = name;
            g.transform.position = Vector3.zero;
            // landing legs: in flight each leg is swung in to hang straight down and slid 4 m up inside the hull, its two
            // slot doors shut; on the pad the legs are out and the slot doors stand open (as LegRig does in the game)
            foreach (var t in g.GetComponentsInChildren<Transform>())
            {
                if (folded && System.Text.RegularExpressions.Regex.IsMatch(t.name, "^Leg[0-3]$"))
                {
                    var lb = RendererBounds(t.gameObject);
                    Vector3 foot = PlanetBuilder.FootPoint(t) - t.position;
                    var q = Quaternion.FromToRotation(foot, Vector3.down);
                    q.ToAngleAxis(out float ang, out Vector3 ax);
                    t.RotateAround(t.position, ax, ang);
                    t.position += Vector3.up * 4f;
                }
                if (!folded && System.Text.RegularExpressions.Regex.IsMatch(t.name, "^LegDoor[0-3][ab]$"))
                {
                    var db = RendererBounds(t.gameObject);
                    Vector3 c = db.center - t.position; c.y = 0f;
                    Vector3 outw = t.position; outw.y = 0f; outw.Normalize();
                    float sgn = Vector3.Dot(Quaternion.AngleAxis(100f, Vector3.up) * c, outw) > Vector3.Dot(Quaternion.AngleAxis(-100f, Vector3.up) * c, outw) ? 1f : -1f;
                    t.RotateAround(t.position, Vector3.up, sgn * 100f);
                }
            }
            // engine bay: in flight the doors stand open and the engines hang out below; standing on the pad the engines
            // are drawn up inside the hull and the four doors are shut (as in the game, LegRig)
            foreach (var t in g.GetComponentsInChildren<Transform>())
            {
                if (t.name == "Engines" && !folded) t.position += Vector3.up * 2.2f;
                if (folded && System.Text.RegularExpressions.Regex.IsMatch(t.name, "^Door[0-3]$"))
                {
                    Vector3 d = t.position; d.y = 0f; d.Normalize();
                    Vector3 axis = new Vector3(-d.z, 0f, d.x);
                    float sgn = (Quaternion.AngleAxis(110f, axis) * -d).y < (Quaternion.AngleAxis(-110f, axis) * -d).y ? 1f : -1f;
                    t.RotateAround(t.position, axis, sgn * 110f);
                }
            }
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                var ms = r.sharedMaterials;
                for (int k = 0; k < ms.Length; k++) ms[k] = ShipMat(ms[k] != null ? ms[k].name : "");
                r.sharedMaterials = ms;
            }
            var b = RendererBounds(g);
            if (b.size.y < b.size.x || b.size.y < b.size.z) Debug.LogWarning("ship model is not standing up: " + b.size);
            var pivot = new GameObject(name + " pivot").transform; pivot.SetParent(parent, false);
            pivot.position = Vector3.zero; pivot.rotation = Quaternion.identity;
            g.transform.SetParent(pivot, true);
            g.transform.position -= b.center;                                   // centre on the pivot
            var holder = new GameObject(name + " axis").transform; holder.SetParent(pivot, false);
            g.transform.SetParent(holder, true);
            holder.localRotation = Quaternion.FromToRotation(Vector3.up, Vector3.forward);   // nose (up) -> pivot +Z
            pivot.rotation = Quaternion.LookRotation(nose, Mathf.Abs(Vector3.Dot(nose, Vector3.up)) > 0.9f ? Vector3.back : Vector3.up);
            return pivot.gameObject;
        }

        static Dictionary<string, Material> suitMats;
        static Material SuitMat(string fbxName, Color stripe, int crew)
        {
            string key = fbxName.Contains("Stripe") ? "Stripe" + crew : fbxName;
            if (suitMats.TryGetValue(key, out var m)) return m;
            if (fbxName.Contains("NeonCyan")) m = Lit("Suit_NeonCyan", new Color(0.3f, 0.9f, 1f), 0.5f, emit: new Color(0.6f, 2.6f, 3.4f));
            else if (fbxName.Contains("NeonViolet")) m = Lit("Suit_NeonViolet", new Color(0.6f, 0.3f, 1f), 0.5f, emit: new Color(1.9f, 0.8f, 3.6f));
            else if (fbxName.Contains("Fabric")) m = Lit("Suit_Fabric", new Color(0.6f, 0.62f, 0.66f), 0.14f);
            else if (fbxName.Contains("Shell")) m = Lit("Suit_Shell", new Color(0.92f, 0.92f, 0.9f), 0.62f);
            else if (fbxName.Contains("Metal")) m = Lit("Suit_Metal", new Color(0.62f, 0.64f, 0.67f), 0.72f, metal: 1f);
            else if (fbxName.Contains("Rubber")) m = Lit("Suit_Rubber", new Color(0.12f, 0.12f, 0.13f), 0.25f);
            else if (fbxName.Contains("Dark")) m = Lit("Suit_Dark", new Color(0.06f, 0.06f, 0.065f), 0.4f);
            else if (fbxName.Contains("Visor")) m = Lit("Suit_Visor", new Color(1f, 0.74f, 0.36f), 0.96f, metal: 1f);
            else if (fbxName.Contains("Lamp")) m = Lit("Suit_Lamp", Color.white, 0.5f, emit: new Color(3f, 3.2f, 3.6f));
            else if (fbxName.Contains("Led")) m = Lit("Suit_Led", Color.green, 0.5f, emit: new Color(0.3f, 3f, 1.2f));
            else if (fbxName.Contains("Screen")) m = Lit("Suit_Screen", new Color(0.02f, 0.05f, 0.06f), 0.9f, emit: new Color(0.3f, 1.1f, 1.4f));
            else if (fbxName.Contains("Stripe")) m = Lit("Suit_Stripe" + crew, stripe, 0.2f);
            else m = Lit("Suit_Other", new Color(0.8f, 0.8f, 0.8f), 0.3f);
            suitMats[key] = m;
            return m;
        }

        [MenuItem("Wanderer/Worlds/Intro")]
        public static void Build()
        {
            System.IO.Directory.CreateDirectory(Gen);
            AssetDatabase.Refresh();
            savedThisRun.Clear();
            suitMats = new Dictionary<string, Material>(); shipMats = new Dictionary<string, Material>();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---------------------------------------------------------------- light, sky, fog: dusk on a dusty Earth
            var sunGo = new GameObject("Sun"); var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.62f, 0.38f); sun.intensity = 2.2f; sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(9f, -122f, 0f);
            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunSize", 0.05f); sky.SetFloat("_SunSizeConvergence", 4f); sky.SetFloat("_AtmosphereThickness", 2.1f);
            sky.SetColor("_SkyTint", new Color(0.62f, 0.48f, 0.4f)); sky.SetColor("_GroundColor", new Color(0.22f, 0.17f, 0.13f)); sky.SetFloat("_Exposure", 1.05f);
            Save(sky, Gen + "/DuskSky.mat");
            RenderSettings.skybox = sky; RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;                 // nothing is baked: give the shadows explicit dusk light
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.5f, 0.46f); RenderSettings.ambientEquatorColor = new Color(0.5f, 0.38f, 0.3f); RenderSettings.ambientGroundColor = new Color(0.2f, 0.15f, 0.11f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.0021f;
            RenderSettings.fogColor = new Color(0.55f, 0.4f, 0.3f);

            var dot = SoftDot();
            var setRoot = new GameObject("Launch site").transform;

            // ground and pad
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.name = "Ground"; Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.SetParent(setRoot); ground.transform.localScale = Vector3.one * 600f;
            ground.GetComponent<MeshRenderer>().sharedMaterial = Lit("Ground", new Color(0.66f, 0.55f, 0.43f), 0.08f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/ground_gravel.jpg"), 900f);
            var arms = PadDressing(setRoot);

            // the ship on its tail
            var ship = PlaceBlenderShip(setRoot, Vector3.up, "Ship (launch)");
            ship.transform.position = new Vector3(0f, 20f, 0f);
            ship.transform.position += Vector3.up * (1.4f - RendererBounds(ship).min.y);   // feet on the pad
            // a realtime reflection probe so the steel hull mirrors the dusk sky and the floodlights
            var probe = new GameObject("Reflections").AddComponent<ReflectionProbe>(); probe.transform.SetParent(setRoot);
            probe.transform.position = new Vector3(0f, 12f, -30f); probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake; probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.size = new Vector3(4000f, 1000f, 4000f); probe.resolution = 256; probe.importance = 1; probe.farClipPlane = 3000f;

            // the crew: Holfield, Nalton, Winston and you walking out in a loose line
            var crew = new List<SuitWalker>();
            string[] names = { "Player", "Voss", "Sato", "Okafor" };
            Color[] stripes = { new Color(0.85f, 0.42f, 0.08f), new Color(0.08f, 0.28f, 0.8f), new Color(0.75f, 0.06f, 0.08f), new Color(0.95f, 0.72f, 0.05f) };
            Vector3 walkFrom = new Vector3(-36f, 0f, -40f), walkTo = new Vector3(-14f, 0f, -6f);
            Vector3 heading = (walkTo - walkFrom).normalized;
            for (int i = 0; i < 4; i++)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Crew/Astronaut_" + names[i] + ".fbx");
                if (model == null) { Debug.LogWarning("missing crew model " + names[i]); continue; }
                var g = (GameObject)PrefabUtility.InstantiatePrefab(model); g.name = "Crew " + names[i];
                g.transform.SetParent(setRoot, false);
                Vector3 side = Vector3.Cross(Vector3.up, heading);
                int order = new[] { 1, 0, 2, 3 }[i];                     // the player walks in the middle of the group
                g.transform.position = walkFrom - heading * (order * 2.6f) + side * (((order % 2) * 2 - 1) * 1.1f * (order == 0 ? 0 : 1));
                g.transform.rotation = Quaternion.LookRotation(heading);
                foreach (var r in g.GetComponentsInChildren<Renderer>())
                {
                    var ms = r.sharedMaterials;
                    for (int k = 0; k < ms.Length; k++) ms[k] = SuitMat(ms[k] != null ? ms[k].name : "", stripes[i], i);
                    r.sharedMaterials = ms;
                    if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
                }
                var w = g.AddComponent<SuitWalker>(); w.phase = i * 1.37f; w.lookYaw = (i - 2) * 4f;
                crew.Add(w);
            }

            // engine fire, dust, light (all under the ship's tail)
            var fireMat = Particle("EngineFire", new Color(1f, 0.62f, 0.3f, 1f), true, dot);
            var coreMat = Particle("EngineCore", new Color(0.75f, 0.85f, 1f, 1f), true, dot);
            var dustMat = Particle("EngineDust", new Color(0.62f, 0.52f, 0.42f, 0.55f), false, dot);
            var tail = new Vector3(0f, 1.6f, 0f);
            var fires = new List<ParticleSystem>
            {
                Fx(setRoot, "Engine core", tail + Vector3.up * 0.5f, Vector3.down, coreMat, 0.35f, 2.6f, 4.5f, 40f, 4f),
                Fx(setRoot, "Engine plume", tail, Vector3.down, fireMat, 0.6f, 6f, 9f, 30f, 7f),
            };
            var dusts = new List<ParticleSystem>();
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f;
                dusts.Add(Fx(setRoot, "Dust " + i, new Vector3(0f, 1.6f, 0f), Quaternion.Euler(0f, a, 0f) * new Vector3(1f, 0.15f, 0f), dustMat, 4.5f, 9f, 16f, 22f, 26f));
            }
            var elg = new GameObject("Engine light"); elg.transform.SetParent(setRoot); elg.transform.position = new Vector3(0f, 3f, 0f);
            var el = elg.AddComponent<Light>(); el.type = LightType.Point; el.range = 90f; el.color = new Color(1f, 0.6f, 0.3f); el.intensity = 0f;
            var plumeMat = Particle("Plume", new Color(1.6f, 1.3f, 1.1f, 1f), true, PlumeTex()); plumeMat.SetFloat("_Cull", 0f);
            var plumeMesh = PlumeMesh();
            float baseY = RendererBounds(ship).min.y + 0.5f;
            var plumes = new List<Transform>
            {
                Plume(ship.transform, "Plume", new Vector3(0f, baseY, 0f), Vector3.down, 2.3f, 30f, plumeMat, plumeMesh),
                Plume(ship.transform, "Plume core", new Vector3(0f, baseY, 0f), Vector3.down, 1.3f, 11f, plumeMat, plumeMesh),
            };
            // the fire rides with the ship
            foreach (var f in fires) f.transform.SetParent(ship.transform, true);
            elg.transform.SetParent(ship.transform, true);

            // ---------------------------------------------------------------- the space set (far away)
            var space = new GameObject("Space set").transform; space.position = SpaceAt;
            var globe = PlanetBuilder.PlanetSphere();
            const float ER = 6000f, KR = 3200f;
            // the Blender-painted planets (Blender/planets.py): root scale = radius, so the director reads the radius from it
            Transform Planet(string name, string id, Vector3 local, float radius)
            {
                var g = new GameObject(name).transform; g.SetParent(space, false); g.localPosition = local; g.localScale = Vector3.one * radius;
                PlanetBuilder.DressPlanet(g, id, 1f, globe);
                return g;
            }
            var earth = Planet("Earth", "earth", Vector3.zero, ER);
            var earthGreen = Planet("Earth (as it was)", "earthgreen", Vector3.zero, ER); earthGreen.gameObject.SetActive(false);
            var kepler = Planet("Kepler-Ash", "kepler", new Vector3(70000f, 6000f, 150000f), KR);
            var shipSpace = PlaceBlenderShip(space, Vector3.back, "Ship (space)", true);
            shipSpace.transform.position = SpaceAt + new Vector3(ER * 0.2f, ER * 0.42f, -ER * 2.05f);
            var sb = RendererBounds(shipSpace);
            Vector3 tailSpace = shipSpace.transform.position - shipSpace.transform.forward * (sb.extents.z - 0.5f);
            var plumesSpace = new List<Transform>
            {
                Plume(shipSpace.transform, "Plume", tailSpace, -shipSpace.transform.forward, 2.2f, 40f, plumeMat, plumeMesh),
                Plume(shipSpace.transform, "Plume core", tailSpace, -shipSpace.transform.forward, 1.2f, 12f, plumeMat, plumeMesh),
            };
            var entry = new List<ParticleSystem>
            {
                Fx(shipSpace.transform, "Entry fire", Vector3.forward * 13f, Vector3.back, fireMat, 2.5f, 14f, 20f, 30f, 10f),
                Fx(shipSpace.transform, "Entry core", Vector3.forward * 13.5f, Vector3.back, coreMat, 1.2f, 6f, 26f, 20f, 7f),
            };
            foreach (var e in entry) { var m = e.main; m.simulationSpace = ParticleSystemSimulationSpace.World; }
            var stars = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Generated/Stars.mat");
            GameObject dome = null;
            foreach (var gp in AssetDatabase.FindAssets("StarMesh t:Mesh"))
            {
                var sm = AssetDatabase.LoadAssetAtPath<Mesh>(AssetDatabase.GUIDToAssetPath(gp));
                if (sm == null || stars == null) break;
                dome = new GameObject("Star dome"); dome.transform.localScale = Vector3.one * 850000f;
                dome.AddComponent<MeshFilter>().sharedMesh = sm; var dr = dome.AddComponent<MeshRenderer>(); dr.sharedMaterial = stars; dr.shadowCastingMode = ShadowCastingMode.Off;
                dome.AddComponent<FollowCamera>();
                break;
            }

            // ---------------------------------------------------------------- the Earth of 2303 up close: the night city, the empty store
            kitMats = new Dictionary<string, Material>();
            var citySet = BuildCity(out var holo, out var holoOwner);
            var storeSet = BuildStore(StoreAt, false, out var fight);
            var storeFull = BuildStore(StoreFullAt, true, out _);

            // ---------------------------------------------------------------- camera, post-processing, director
            var camGo = new GameObject("Cutscene camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>(); cam.nearClipPlane = 0.2f; cam.farClipPlane = 1200000f; cam.allowHDR = true; cam.fieldOfView = 40f;
            camGo.AddComponent<AudioListener>();
            var cd = camGo.AddComponent<UniversalAdditionalCameraData>();
            cd.renderPostProcessing = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; cd.antialiasingQuality = AntialiasingQuality.High;
            var profile = Save(ScriptableObject.CreateInstance<VolumeProfile>(), Gen + "/IntroVolume.asset");
            var tm = profile.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var bl = profile.Add<Bloom>(true); bl.intensity.Override(0.9f); bl.threshold.Override(1.05f); bl.scatter.Override(0.7f); bl.clamp.Override(6f);
            var ca = profile.Add<ColorAdjustments>(true); ca.postExposure.Override(0.2f); ca.contrast.Override(18f); ca.saturation.Override(-6f);
            var vg = profile.Add<Vignette>(true); vg.intensity.Override(0.3f); vg.smoothness.Override(0.5f);
            var fg = profile.Add<FilmGrain>(true); fg.intensity.Override(0.12f);
            var lgg = profile.Add<LiftGammaGain>(true); lgg.gain.Override(new Vector4(1.02f, 0.99f, 0.95f, 0f));
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            var vol = new GameObject("Post-processing").AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = profile;

            var dir = new GameObject("Director").AddComponent<IntroCutscene>();
            dir.cam = cam; dir.ship = ship.transform; dir.shipSpace = shipSpace.transform; dir.earth = earth; dir.kepler = kepler;
            dir.pad = setRoot.Find("Pad"); dir.spaceOrigin = space; dir.crew = crew.ToArray(); dir.sun = sun;
            dir.engineFire = fires.ToArray(); dir.engineDust = dusts.ToArray(); dir.entryFire = entry.ToArray(); dir.engineLight = el;
            dir.gantryArm = arms.ToArray(); dir.plumes = plumes.ToArray(); dir.plumesSpace = plumesSpace.ToArray(); dir.starDome = dome; dir.duskSky = sky;
            dir.earthGreen = earthGreen; dir.citySet = citySet; dir.storeSet = storeSet; dir.storeFull = storeFull; dir.cop = citySet.Find("Robocop"); dir.holo = holo; dir.holoOwner = holoOwner;

            AssetDatabase.SaveAssets();
            string path = Root + "/Scenes/Intro.unity";
            EditorSceneManager.SaveScene(scene, path);
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == path)) list.Insert(Mathf.Min(1, list.Count), new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[Wanderer] Intro cutscene built: " + path + "  crew " + crew.Count);
        }

        /// <summary>The launch site around the pad: concrete pad with hazard marks, road, lattice gantry with two
        /// access arms, floodlight masts and the city skyline. Used by the film and by the playable LaunchPad scene.</summary>
        /// <summary>The pad set for the playable LaunchPad scene, with colliders and its materials in its own folder.</summary>
        public static void PadKit(Transform root, string folder)
        {
            string keep = Gen; Gen = folder; savedThisRun.Clear();
            try { PadDressing(root, true); } finally { Gen = keep; }
        }

        public static List<Transform> PadDressing(Transform setRoot, bool colliders = false)
        {
            var concrete = Lit("Concrete", new Color(0.55f, 0.54f, 0.52f), 0.18f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/ground_stone.jpg"), 6f);
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder); pad.name = "Pad"; Object.DestroyImmediate(pad.GetComponent<Collider>());
            pad.transform.SetParent(setRoot); pad.transform.localScale = new Vector3(46f, 0.7f, 46f); pad.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            pad.GetComponent<MeshRenderer>().sharedMaterial = concrete;
            var hazard = Lit("PadStripe", new Color(0.85f, 0.62f, 0.12f), 0.3f);
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                Box(setRoot, "PadMark", new Vector3(Mathf.Cos(a) * 21.5f, 1.42f, Mathf.Sin(a) * 21.5f), new Vector3(0.6f, 0.02f, 2.4f), hazard, new Vector3(0f, -a * Mathf.Rad2Deg, 0f));
            }
            // a road out to the pad
            Box(setRoot, "Road", new Vector3(-60f, 0.03f, -60f), new Vector3(9f, 0.06f, 150f), concrete, new Vector3(0f, 45f, 0f));

            // gantry: lattice tower, access arms (pivot at the tower)
            var steel = Lit("GantrySteel", new Color(0.36f, 0.16f, 0.12f), 0.35f, metal: 0.6f);
            var tower = new GameObject("Gantry").transform; tower.SetParent(setRoot); tower.localPosition = new Vector3(-13f, 1.4f, 0f);
            for (int i = 0; i < 4; i++) Box(tower, "Post", new Vector3(i % 2 == 0 ? -2.5f : 2.5f, 25f, i < 2 ? -2.5f : 2.5f), new Vector3(0.5f, 50f, 0.5f), steel);
            for (float y = 2f; y < 50f; y += 4f)
            {
                Box(tower, "Ring", new Vector3(0f, y, -2.5f), new Vector3(5.5f, 0.3f, 0.3f), steel); Box(tower, "Ring", new Vector3(0f, y, 2.5f), new Vector3(5.5f, 0.3f, 0.3f), steel);
                Box(tower, "Ring", new Vector3(-2.5f, y, 0f), new Vector3(0.3f, 0.3f, 5.5f), steel); Box(tower, "Ring", new Vector3(2.5f, y, 0f), new Vector3(0.3f, 0.3f, 5.5f), steel);
                Box(tower, "Brace", new Vector3(0f, y + 2f, -2.5f), new Vector3(0.18f, 5.6f, 0.18f), steel, new Vector3(0f, 0f, 51f));
                Box(tower, "Brace", new Vector3(0f, y + 2f, 2.5f), new Vector3(0.18f, 5.6f, 0.18f), steel, new Vector3(0f, 0f, -51f));
            }
            var arms = new List<Transform>();
            foreach (float y in new[] { 20f, 31f })
            {
                var piv = new GameObject("Arm pivot").transform; piv.SetParent(tower, false); piv.localPosition = new Vector3(2.5f, y, 0f);
                Box(piv, "Arm", new Vector3(4.2f, 0f, 0f), new Vector3(8.4f, 2.4f, 2.6f), steel);
                Box(piv, "ArmWalk", new Vector3(4.2f, -1.15f, 0f), new Vector3(8.4f, 0.15f, 2.2f), concrete);
                arms.Add(piv);
            }
            var lampMat = Lit("Floodlamp", Color.white, 0.5f, emit: new Color(14f, 13f, 11f));
            var red = Lit("BeaconRed", Color.red, 0.5f, emit: new Color(8f, 0.3f, 0.2f));
            Box(tower, "Beacon", new Vector3(0f, 50.6f, 0f), new Vector3(0.6f, 0.6f, 0.6f), red);

            // floodlight masts round the pad, aimed at the ship
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f) * Mathf.Deg2Rad;
                var basePos = new Vector3(Mathf.Cos(a) * 52f, 0f, Mathf.Sin(a) * 52f);
                Box(setRoot, "Mast", basePos + Vector3.up * 14f, new Vector3(0.6f, 28f, 0.6f), steel);
                var head = Box(setRoot, "Lamp", basePos + Vector3.up * 28.5f, new Vector3(3.2f, 1.6f, 0.6f), lampMat);
                head.transform.rotation = Quaternion.LookRotation((new Vector3(0f, 18f, 0f) - head.transform.position).normalized);
                var lg = new GameObject("Floodlight"); lg.transform.position = head.transform.position; lg.transform.rotation = head.transform.rotation;
                var l = lg.AddComponent<Light>(); l.type = LightType.Spot; l.range = 140f; l.spotAngle = 38f; l.intensity = 900f; l.color = new Color(1f, 0.95f, 0.85f);
                l.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
                lg.transform.SetParent(setRoot, true);
            }

            // the city on the horizon: the owner's 2303 towers (three levels of detail), turned and sized differently,
            // red aircraft lights on the tallest
            var city = new GameObject("City skyline").transform; city.SetParent(setRoot);
            // round 9: the owner's own 2303 city model, 1.5 km off to the north-east
            OwnerCity(city, "City 2303", new Vector3(960f - EarthCityCx, -2f, 1060f), false, false, false);

            if (colliders)
            {
                pad.AddComponent<MeshCollider>().convex = false;
                foreach (Transform p in tower) if (p.name == "Post") p.gameObject.AddComponent<BoxCollider>();
            }
            return arms;
        }

        static ParticleSystem Fx(Transform parent, string name, Vector3 localPos, Vector3 dir, Material m, float size, float speed0, float speed1, float rate, float life)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = localPos;
            g.transform.rotation = Quaternion.LookRotation(parent.TransformDirection(dir).normalized == Vector3.zero ? Vector3.down : parent.TransformDirection(dir).normalized);
            var ps = g.AddComponent<ParticleSystem>();
            var main = ps.main; main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.5f, life); main.startSpeed = new ParticleSystem.MinMaxCurve(speed0, speed1);
            main.startSize = new ParticleSystem.MinMaxCurve(size, size * 2.2f); main.maxParticles = 3000; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 1.2f;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.4f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.7f, 0.65f), 1f) },
                                                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = gr;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var pr = g.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = m; pr.sortMode = ParticleSystemSortMode.Distance;
            return ps;
        }
    }
}
