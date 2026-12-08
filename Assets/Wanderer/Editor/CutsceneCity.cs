using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The opening film's Earth sets (owner's notes and concept pictures, Dec 2026), built from the Blender kits
    /// (Blender/city.py, Blender/people.py):
    ///  - the night city: a wide central promenade between two maglev roads, towers with curved balconies, neon and
    ///    greenery, glowing sky bridges, double street lamps, people in their own styles with wrist IDs, robocops;
    ///  - the food store "NEO-HARVEST PROVISIONS": empty shelves, scattered cans, a broken robot dog, two people
    ///    fighting over the last packet.
    /// </summary>
    public static partial class CutsceneBuilder
    {
        public static readonly Vector3 CityAt = new Vector3(20000f, 0f, 0f), StoreAt = new Vector3(-20000f, 0f, 0f), StoreFullAt = new Vector3(-20000f, 0f, 2000f);
        const string CityKit = Root + "/Models/City", PeopleKit = Root + "/Models/People";
        static Dictionary<string, Material> kitMats;

        /// <summary>A URP Lit copy of an imported FBX material, keeping its colour and glow; shiny where the name says so.</summary>
        static Material Looked(Material src)
        {
            string n = src != null ? src.name.Replace(" (Instance)", "") : "Default";
            if (kitMats.TryGetValue(n, out var m)) return m;
            Color c = Color.grey, e = Color.black;
            if (src != null)
            {
                if (src.HasProperty("_BaseColor")) c = src.GetColor("_BaseColor"); else if (src.HasProperty("_Color")) c = src.GetColor("_Color");
                if (src.HasProperty("_EmissionColor")) e = src.GetColor("_EmissionColor");
            }
            string l = n.ToLowerInvariant();
            bool glow = l.Contains("neon") || l.Contains("glow") || l.Contains("sole") || l.Contains("screen") || l.Contains("headlight") || l.Contains("tail")
                        || l.Contains("roboeye") || l.Contains("warmwindow") || l.Contains("signtext") || l.Contains("lamp");
            if (glow && e.maxColorComponent < 0.05f) e = c;
            float boost = l.Contains("signtext") ? 1.2f : l.Contains("warm") ? 2.5f : l.Contains("roboeye") ? 9f : l.Contains("city_neon") ? 3f : 5f;
            bool shiny = l.Contains("paint") || l.Contains("glass") || l.Contains("lens") || l.Contains("chrome") || l.Contains("steel") || l.Contains("metal")
                         || l.Contains("armor") || l.Contains("tin") || l.Contains("trim") || l.Contains("alloy");
            float smooth = l.Contains("glass") || l.Contains("lens") ? 0.95f : shiny ? 0.78f : l.Contains("top") ? 0.35f : l.Contains("skin") ? 0.42f : 0.3f;
            float metal = l.Contains("paint") ? 0.55f : (l.Contains("chrome") || l.Contains("steel") || l.Contains("metal") || l.Contains("tin")) ? 1f : l.Contains("armor") ? 0.7f : l.Contains("alloy") ? 0.6f : 0f;
            if (l.Contains("towerglass"))                               // tower glass: a facade of floors and windows, many of them lit
            {
                var ft = FacadeTex();
                m = Lit("Kit_" + n, new Color(0.6f, 0.66f, 0.75f), 0.93f, ft, 0.125f, new Color(1.35f, 1.3f, 1.25f), 0.6f, ft);
                kitMats[n] = m; return m;
            }
            m = Lit("Kit_" + n, new Color(c.r, c.g, c.b, 1f), smooth, null, 1f, glow ? (Color?)(e * boost) : null, metal);
            kitMats[n] = m; return m;
        }

        /// <summary>Tower facade, 8 x 8 bays (one bay = one floor, 3.6 m): dark blue glass with mullions and slab lines,
        /// lit windows in warm and cold white, some with blinds half down. Alpha-less; used as base and emission map.</summary>
        static Texture2D FacadeTex()
        {
            var have = AssetDatabase.LoadAssetAtPath<Texture2D>(Gen + "/Facade.asset");
            if (have != null && savedThisRun.Contains(Gen + "/Facade.asset")) return have;
            const int S = 512, C = S / 8;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "Facade", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            var r = new System.Random(41); var px = new Color[S * S];
            for (int cy = 0; cy < 8; cy++)
                for (int cx = 0; cx < 8; cx++)
                {
                    double roll = r.NextDouble();
                    bool lit = roll < 0.3; float blind = r.NextDouble() < 0.3 ? (float)r.NextDouble() * 0.6f : 0f;
                    Color lc = r.NextDouble() < 0.6 ? new Color(1f, 0.78f, 0.5f) : new Color(0.75f, 0.88f, 1f);
                    lc *= 0.55f + 0.45f * (float)r.NextDouble();
                    for (int y = 0; y < C; y++)
                        for (int x = 0; x < C; x++)
                        {
                            float u = x / (float)C, v = y / (float)C;
                            Color c;
                            if (v < 0.12f) c = new Color(0.06f, 0.065f, 0.075f);                                        // slab edge
                            else if (u < 0.04f || u > 0.96f || Mathf.Abs(u - 0.5f) < 0.012f) c = new Color(0.1f, 0.11f, 0.13f);   // mullions
                            else if (lit && v < 1f - blind) c = lc * (0.85f + 0.15f * Mathf.Sin(u * 9f + cx));          // a lit room
                            else c = new Color(0.012f, 0.02f, 0.035f) + new Color(0.02f, 0.03f, 0.05f) * v;               // dark glass
                            px[(cy * C + y) * S + cx * C + x] = c;
                        }
                }
            t.SetPixels(px); t.Apply(true);
            return Save(t, Gen + "/Facade.asset");
        }

        /// <summary>Abstract hologram advert art (colour fields, rings, bars - no words, no logos), one of four looks.</summary>
        static Texture2D AdTex(int k)
        {
            var t = new Texture2D(256, 512, TextureFormat.RGBA32, true) { name = "Ad" + k, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[256 * 512]; var r = new System.Random(100 + k);
            Color a = Color.HSVToRGB((float)r.NextDouble(), 0.8f, 1f), b = Color.HSVToRGB((float)r.NextDouble(), 0.9f, 1f);
            for (int y = 0; y < 512; y++)
                for (int x = 0; x < 256; x++)
                {
                    float u = x / 255f, v = y / 511f;
                    Color c = Color.Lerp(a, b, v) * 0.35f;
                    float d = Vector2.Distance(new Vector2(u, v * 2f), new Vector2(0.5f, 1.25f));
                    if (k % 2 == 0 && Mathf.Abs(d - 0.32f) < 0.025f) c = Color.white * 0.9f;                       // a ring
                    if (k % 2 == 1 && v > 0.55f && v < 0.85f && u > 0.15f && u < 0.85f) c = Color.Lerp(b, Color.white, 0.4f) * 0.8f;   // a panel
                    if (v < 0.35f && Mathf.Repeat(v * 22f, 1f) < 0.45f && u > 0.12f && u < 0.12f + 0.76f * Mathf.PerlinNoise(v * 9f, k)) c = Color.white * 0.75f;   // bars
                    if (u < 0.02f || u > 0.98f || v < 0.01f || v > 0.99f) c = a;                                     // frame
                    c.a = 1f; px[y * 256 + x] = c;
                }
            t.SetPixels(px); t.Apply(true);
            return Save(t, Gen + "/Ad" + k + ".asset");
        }

        /// <summary>Light trails behind a maglev car (two red streaks), headlight streaks in front, and a soft pool of light on the road.</summary>
        static void CarLights(GameObject car, Vector3 dir, Material trailRed, Material trailWhite, Material pool, bool flying)
        {
            var b = RendererBounds(car);
            float len = Vector3.Dot(b.extents, new Vector3(Mathf.Abs(dir.x), Mathf.Abs(dir.y), Mathf.Abs(dir.z)));
            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
            foreach (float sx in new[] { -0.75f, 0.75f })
            {
                foreach (var (front, m) in new[] { (false, trailRed), (true, trailWhite) })
                {
                    var go = new GameObject(front ? "Head trail" : "Tail trail"); go.transform.SetParent(car.transform, true);
                    go.transform.position = b.center + dir * (front ? len : -len) + side * sx + Vector3.up * (front ? -0.05f : 0.1f);
                    var tr = go.AddComponent<TrailRenderer>(); tr.sharedMaterial = m; tr.time = front ? 0.06f : 0.14f; tr.minVertexDistance = 0.5f;
                    tr.widthCurve = AnimationCurve.Linear(0f, front ? 0.22f : 0.18f, 1f, 0f); tr.shadowCastingMode = ShadowCastingMode.Off; tr.receiveShadows = false;
                    tr.alignment = LineAlignment.View; tr.numCapVertices = 2;
                }
            }
            if (!flying)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Under glow"; Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(car.transform, true); q.transform.position = new Vector3(b.center.x, b.min.y + 0.03f - 0.35f, b.center.z);
                q.transform.rotation = Quaternion.LookRotation(Vector3.down, dir); q.transform.localScale = Vector3.one; q.transform.localScale = new Vector3(3.2f, 7f, 1f);
                var mr = q.GetComponent<MeshRenderer>(); mr.sharedMaterial = pool; mr.shadowCastingMode = ShadowCastingMode.Off;
                // keep the quad's world size even though the car model is scaled
                var ls = q.transform.lossyScale; var want = new Vector3(3.2f, 7f, 1f);
                q.transform.localScale = new Vector3(q.transform.localScale.x * want.x / ls.x, q.transform.localScale.y * want.y / ls.y, 1f);
            }
        }

        static GameObject Kit(string path, Transform parent, Vector3 pos, Quaternion rot, Vector3? scale = null)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null) { Debug.LogWarning("[Wanderer] missing kit piece " + path); return new GameObject("missing " + path); }
            var g = (GameObject)PrefabUtility.InstantiatePrefab(model);
            g.transform.SetParent(parent, false); g.transform.position = pos;
            g.transform.rotation = rot * model.transform.localRotation;                 // keep the importer's Z-up -> Y-up turn
            g.transform.localScale = Vector3.Scale(model.transform.localScale, scale ?? Vector3.one);
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                var ms = r.sharedMaterials;
                for (int k = 0; k < ms.Length; k++) ms[k] = Looked(ms[k]);
                r.sharedMaterials = ms;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            return g;
        }

        /// <summary>Swap a kit piece's cyan neon for another colour (null keeps it).</summary>
        static void Recolour(GameObject g, Material neon)
        {
            if (neon == null) return;
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                var ms = r.sharedMaterials;
                for (int k = 0; k < ms.Length; k++) if (ms[k] != null && ms[k].name.Contains("NeonCyan")) ms[k] = neon;
                r.sharedMaterials = ms;
            }
        }

        static readonly string[] CitizenNames = { "Citizen_Drape", "Citizen_Leather", "Citizen_Coat", "Citizen_Sleek", "Citizen_Hood", "Citizen_Runner" };

        static SuitWalker Person(string name, Transform parent, Vector3 pos, Vector3 heading, float speed, float phase)
        {
            var g = Kit(PeopleKit + "/" + name + ".fbx", parent, pos, Quaternion.LookRotation(heading));
            g.name = name;
            var w = g.AddComponent<SuitWalker>(); w.speed = speed; w.phase = phase; w.armDrop = 74f;
            return w;
        }

        static GameObject towerPrefab;
        /// <summary>One of the owner's 2303 towers (150 m at hk = 1), standing on the ground at 'pos'.</summary>
        static GameObject UserTower(Transform parent, Vector3 pos, float yaw, float hk, float wk)
        {
            // the owner's arcology, lit for the night; stretched up to the old towers' height (hk 1 = 150 m)
            if (towerPrefab == null) towerPrefab = EarthAssets.Arcology("Night");
            var g = (GameObject)PrefabUtility.InstantiatePrefab(towerPrefab);
            g.name = "Arcology"; g.transform.SetParent(parent, true);
            g.transform.position = pos - Vector3.up * 0.6f; g.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            g.transform.localScale = new Vector3(wk * 1.3f, hk * 2.4f, wk * 1.3f);
            return g;
        }

        static Material Glow(string name, Color c, float k) => Lit(name, Color.black, 0.5f, null, 1f, c * k);

        // ================================================================== the night city
        /// <summary>Builds the city set; returns its root. 'walkStart' is where the first-person walk begins.</summary>
        static Transform BuildCity(out FilmHolo holo, out Transform holoOwner)
        {
            kitMats ??= new Dictionary<string, Material>();
            var root = new GameObject("City set").transform; root.position = CityAt;
            var rr = new System.Random(2303);
            float R01() => (float)rr.NextDouble();
            const float Len = 640f, half = Len / 2f;

            // ground: a wide promenade down the middle, a maglev road either side, outer pavements
            var asphalt = Lit("CityRoad", new Color(0.035f, 0.038f, 0.045f), 0.86f);                 // wet: mirrors the neon
            var paving = Lit("CityPaving", new Color(0.22f, 0.23f, 0.25f), 0.62f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/ground_stone.jpg"), 40f);
            var curb = Lit("CityCurb", new Color(0.4f, 0.41f, 0.43f), 0.4f);
            var lane = Glow("CityLaneGlow", new Color(0.15f, 0.55f, 1f), 3.2f);
            var cyanGlow = Glow("CityFloorLight", new Color(0.2f, 0.8f, 1f), 4f);
            Box(root, "Road L", new Vector3(-17f, 0.02f, 0f), new Vector3(18f, 0.04f, Len), asphalt);
            Box(root, "Road R", new Vector3(17f, 0.02f, 0f), new Vector3(18f, 0.04f, Len), asphalt);
            Box(root, "Promenade", new Vector3(0f, 0.1f, 0f), new Vector3(16f, 0.2f, Len), paving);
            Box(root, "Pavement L", new Vector3(-31f, 0.1f, 0f), new Vector3(10f, 0.2f, Len), paving);
            Box(root, "Pavement R", new Vector3(31f, 0.1f, 0f), new Vector3(10f, 0.2f, Len), paving);
            foreach (float x in new[] { -8.1f, 8.1f, -26f, 26f }) Box(root, "Curb", new Vector3(x, 0.12f, 0f), new Vector3(0.3f, 0.24f, Len), curb);
            foreach (float x in new[] { -20f, -14f, 14f, 20f }) Box(root, "Lane line", new Vector3(x, 0.045f, 0f), new Vector3(0.16f, 0.01f, Len), lane);
            foreach (float x in new[] { -8.6f, 8.6f, -25.5f, 25.5f }) Box(root, "Edge glow", new Vector3(x, 0.045f, 0f), new Vector3(0.1f, 0.01f, Len), lane);
            for (float z = -half; z < half; z += 8f)                                                   // round floor lights
                foreach (float x in new[] { -6.5f, 6.5f })
                {
                    var d = GameObject.CreatePrimitive(PrimitiveType.Cylinder); d.name = "Floor light"; Object.DestroyImmediate(d.GetComponent<Collider>());
                    d.transform.SetParent(root, false); d.transform.localPosition = new Vector3(x, 0.2f, z); d.transform.localScale = new Vector3(0.45f, 0.01f, 0.45f);
                    d.GetComponent<MeshRenderer>().sharedMaterial = cyanGlow; d.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                }

            // double street lamps down the middle; real lights under some of them
            for (float z = -half + 10f; z < half; z += 30f)
            {
                Kit(CityKit + "/StreetLamp.fbx", root, CityAt + new Vector3(0f, 0.2f, z), Quaternion.identity);
                if (Mathf.Abs(z) < 200f)
                    foreach (float x in new[] { -2.3f, 2.3f })
                    {
                        var lg = new GameObject("Lamp light"); lg.transform.SetParent(root, false); lg.transform.localPosition = new Vector3(x, 8.4f, z);
                        var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 26f; l.intensity = 22f; l.color = new Color(0.55f, 0.8f, 1f); l.shadows = LightShadows.None;
                    }
            }
            for (float z = -half + 25f; z < half; z += 30f)
                foreach (float x in new[] { -5.5f, 5.5f })
                    if (rr.NextDouble() < 0.6)
                        Kit(CityKit + "/Tree.fbx", root, CityAt + new Vector3(x, 0.2f, z + (float)(rr.NextDouble() * 6 - 3)), Quaternion.Euler(0f, R01() * 360f, 0f), Vector3.one * Mathf.Lerp(0.9f, 1.3f, R01()));

            // the owner's 2303 city (round 9) all round: one of its avenues is this one (its roads run at x = 50 mod 100,
            // so the city sits 50 m to the side); at night, no crowds, no colliders
            var night = OwnerCity(root, "City 2303", new Vector3(-50f, -0.28f, 0f), false, false, false);   // its road slabs (0.3 m) sit just under the film road
            night.forceNight = 1f;
            // round 10 (owner): no floating cars and no sky bridges any more - real cars on four wheels, three lanes each
            // way on the road, wheels turning; tail lights leave a short red streak, headlights a white one
            string[] cars = { "Car_Bulwark", "Car_Bulwark_G", "Car_Arc", "Car_Arc_S", "Car_Dart", "Car_Hatch" };
            var trailRed = Particle("TrailRed", new Color(1f, 0.08f, 0.12f, 0.9f), true, SoftDot());
            var trailWhite = Particle("TrailWhite", new Color(0.8f, 0.92f, 1f, 0.8f), true, SoftDot());
            var lanes = new List<(float x, float dir, int n)> { (-23f, 1f, 6), (-17f, 1f, 7), (-11.5f, 1f, 6), (11.5f, -1f, 6), (17f, -1f, 7), (23f, -1f, 6) };
            foreach (var (x, dir, n) in lanes)
                for (int i = 0; i < n; i++)
                {
                    float z = -half + (i + (float)rr.NextDouble() * 0.6f) * (Len / n);
                    var car = Kit(CityKit + "/" + cars[rr.Next(cars.Length)] + ".fbx", root, CityAt + new Vector3(x, 0.04f, z), Quaternion.LookRotation(Vector3.forward * dir));
                    var mv = car.AddComponent<FilmMover>(); mv.speed = Mathf.Lerp(14f, 24f, R01()); mv.axisOrigin = CityAt; mv.axis = Vector3.forward; mv.wrapLength = Len; mv.hover = 0f;
                    CarLights(car, Vector3.forward * dir, trailRed, trailWhite, null, true);
                }

            // hologram billboards hanging in the air in front of the towers, facing the avenue (abstract art, no words)
            var ads = new Material[4];
            for (int k = 0; k < 4; k++) ads[k] = Particle("Ad" + k, new Color(1f, 1f, 1f, 0.85f), true, AdTex(k));
            for (int side = -1; side <= 1; side += 2)
                for (float z = -half + 60f; z < half - 40f; z += 78f)
                {
                    float h = Mathf.Lerp(14f, 34f, R01()), sz = Mathf.Lerp(9f, 16f, R01());
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Hologram ad"; Object.DestroyImmediate(q.GetComponent<Collider>());
                    q.transform.SetParent(root, false); q.transform.localPosition = new Vector3(side * 13.5f, h + sz, z + (R01() - 0.5f) * 20f);
                    q.transform.localRotation = Quaternion.LookRotation(new Vector3(side, 0f, 0f)); q.transform.localScale = new Vector3(sz, sz * 2f, 1f);
                    var mr = q.GetComponent<MeshRenderer>(); mr.sharedMaterial = ads[rr.Next(4)]; mr.shadowCastingMode = ShadowCastingMode.Off;
                    var lg = new GameObject("Ad light"); lg.transform.SetParent(q.transform, false); lg.transform.localPosition = new Vector3(0f, 0f, -0.3f);
                    var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 30f; l.intensity = 14f; l.color = Color.HSVToRGB(R01(), 0.6f, 1f); l.shadows = LightShadows.None;
                }

            holo = null; holoOwner = null;                 // no people or robocops in the city (owner, round 3): cars and towers carry it

            // reflections on the wet road and the glass
            var probe = new GameObject("City reflections").AddComponent<ReflectionProbe>(); probe.transform.SetParent(root, false);
            probe.transform.localPosition = new Vector3(0f, 6f, -40f); probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.EveryFrame; probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.size = new Vector3(400f, 300f, 700f); probe.resolution = 128; probe.farClipPlane = 900f; probe.importance = 2;
            return root;
        }

        // ================================================================== the empty food store
        static Texture2D StoreFloorTex()
        {
            var t = new Texture2D(512, 512, TextureFormat.RGBA32, true) { name = "StoreFloor", wrapMode = TextureWrapMode.Repeat };
            var r = new System.Random(5);
            Color[] tiles = { new Color(0.32f, 0.42f, 0.42f), new Color(0.45f, 0.3f, 0.22f), new Color(0.58f, 0.54f, 0.46f), new Color(0.3f, 0.33f, 0.36f), new Color(0.5f, 0.38f, 0.22f), new Color(0.24f, 0.36f, 0.3f) };
            var cell = new Color[8, 8];
            for (int i = 0; i < 8; i++) for (int j = 0; j < 8; j++) cell[i, j] = tiles[r.Next(tiles.Length)] * (0.85f + 0.15f * (float)r.NextDouble());
            for (int y = 0; y < 512; y++)
                for (int x = 0; x < 512; x++)
                {
                    int cx = x / 64, cy = y / 64; int gx = x % 64, gy = y % 64;
                    var c = cell[cx, cy];
                    if (gx < 2 || gy < 2) c = new Color(0.12f, 0.12f, 0.12f);                   // grout
                    float grime = Mathf.PerlinNoise(x * 0.02f, y * 0.02f) * 0.35f + Mathf.PerlinNoise(x * 0.11f, y * 0.11f) * 0.12f;
                    c *= 1f - grime;
                    c.a = 1f; t.SetPixel(x, y, c);
                }
            t.Apply(true);
            return Save(t, Gen + "/StoreFloor.asset");
        }

        /// <summary>A shelf full of goods: rows of tins, boxes and bottles in bright labels (tiled along the shelf).</summary>
        static Material ProductsMat()
        {
            var t = new Texture2D(512, 128, TextureFormat.RGBA32, true) { name = "Products", wrapMode = TextureWrapMode.Repeat };
            var r = new System.Random(19);
            Color[] labels = { new Color(0.85f, 0.15f, 0.12f), new Color(0.95f, 0.75f, 0.1f), new Color(0.15f, 0.55f, 0.25f), new Color(0.12f, 0.35f, 0.75f), new Color(0.95f, 0.95f, 0.92f),
                               new Color(0.9f, 0.45f, 0.1f), new Color(0.55f, 0.2f, 0.6f), new Color(0.2f, 0.7f, 0.75f), new Color(0.35f, 0.22f, 0.12f) };
            var px = new Color[512 * 128];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0.05f, 0.05f, 0.06f);                       // shadow at the back of the shelf
            for (int band = 0; band < 4; band++)                                                                  // four different shelf looks (offset v by 0.25)
            {
                int x = 0;
                while (x < 512)
                {
                    int w = r.Next(9, 26), h = r.Next(14, 31); var c = labels[r.Next(labels.Length)]; var c2 = labels[r.Next(labels.Length)];
                    int kind = r.Next(3); int run = r.Next(2, 6);                                                     // several facings of the same product
                    for (int k = 0; k < run && x + w < 512; k++, x += w + 1)
                        for (int yy = 0; yy < h; yy++)
                            for (int xx = 0; xx < w; xx++)
                            {
                                float u = xx / (float)w, v = yy / (float)h;
                                if (kind == 2 && v > 0.7f && Mathf.Abs(u - 0.5f) > 0.18f + (v - 0.7f)) continue;     // bottle neck
                                Color col = (v > 0.3f && v < 0.65f) ? c2 : c;                                     // a label band
                                if (kind == 0) col *= 0.75f + 0.5f * Mathf.Sin(u * Mathf.PI);                       // round tins catch the light
                                if (v > 0.9f && kind == 0) col = new Color(0.75f, 0.75f, 0.78f);
                                px[(band * 32 + yy) * 512 + Mathf.Min(511, x + xx)] = col;
                            }
                    x += r.Next(0, 4);
                }
            }
            t.SetPixels(px); t.Apply(true);
            Save(t, Gen + "/Products.asset");
            return Lit("StoreProducts", Color.white, 0.35f, t);
        }

        static Transform BuildStore(Vector3 at, bool full, out FilmTussle fight)
        {
            kitMats ??= new Dictionary<string, Material>();
            var root = new GameObject(full ? "Store set (before)" : "Store set").transform; root.position = at;
            var rr = new System.Random(77);
            float R01() => (float)rr.NextDouble();
            var floor = Lit("StoreFloor", Color.white, 0.55f, StoreFloorTex(), 5f);
            var wall = Lit("StoreWall", new Color(0.12f, 0.14f, 0.15f), 0.4f);
            var bronze = Lit("StoreBronze", new Color(0.36f, 0.24f, 0.15f), 0.55f, metal: 0.7f);
            var cream = Lit("StoreCream", new Color(0.55f, 0.53f, 0.48f), 0.45f);
            var teal = full ? Glow("StoreNeon", new Color(0.2f, 0.95f, 0.9f), 3.5f) : Glow("StoreNeonDead", new Color(0.2f, 0.95f, 0.9f), 0.25f);   // the empty store: power cut, neon almost dead
            var white = full ? Glow("StoreOval", new Color(0.85f, 0.95f, 1f), 3f) : Glow("StoreOvalDead", new Color(0.85f, 0.95f, 1f), 0.15f);
            var glass = Lit("StoreGlass", new Color(0.35f, 0.4f, 0.42f), 0.95f);
            var outside = full ? Lit("StoreOutsideDay", new Color(0.55f, 0.7f, 0.85f), 0.2f, null, 1f, new Color(0.9f, 1.05f, 1.2f))
                               : Lit("StoreOutside", new Color(0.2f, 0.21f, 0.23f), 0.2f, null, 1f, new Color(0.14f, 0.15f, 0.17f));
            var ruin = full ? Lit("StoreTowerDay", new Color(0.62f, 0.66f, 0.7f), 0.7f, null, 1f, new Color(0.25f, 0.3f, 0.36f), 0.3f)
                            : Lit("StoreRuin", new Color(0.09f, 0.1f, 0.11f), 0.2f);

            Box(root, "Floor", new Vector3(0f, -0.05f, 0f), new Vector3(44f, 0.1f, 30f), floor);
            Box(root, "Ceiling", new Vector3(0f, 10.2f, 0f), new Vector3(44f, 0.3f, 30f), wall);
            Box(root, "Back wall", new Vector3(0f, 5f, 15f), new Vector3(44f, 10.4f, 0.4f), wall);
            // window walls left and right: mullions, glass, the grey ruined city outside
            for (int side = -1; side <= 1; side += 2)
            {
                for (float z = -14f; z <= 14f; z += 4f) Box(root, "Mullion", new Vector3(side * 22f, 5f, z), new Vector3(0.3f, 10.4f, 0.3f), wall);
                Box(root, "Transom", new Vector3(side * 22f, 4.6f, 0f), new Vector3(0.3f, 0.3f, 30f), wall);
                var g = Box(root, "Window glass", new Vector3(side * 22f, 5f, 0f), new Vector3(0.05f, 10.4f, 30f), glass); g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                Box(root, "Outside sky", new Vector3(side * 140f, 40f, 0f), new Vector3(1f, 160f, 400f), outside);
                for (int i = 0; i < 18; i++)
                {
                    float h = Mathf.Lerp(15f, 70f, R01()), w = Mathf.Lerp(8f, 22f, R01());
                    Box(root, "Ruin", new Vector3(side * Mathf.Lerp(50f, 120f, R01()), h * 0.5f - 2f, Mathf.Lerp(-150f, 150f, R01())), new Vector3(w, h, w), ruin, new Vector3(0f, R01() * 40f, R01() * 6f - 3f));
                }
            }
            // the curved mezzanine along the back, bronze bands, teal neon under its edge, oval lights
            Box(root, "Mezzanine", new Vector3(0f, 4.6f, 10f), new Vector3(34f, 0.5f, 9.6f), cream);
            for (int i = 0; i < 2; i++)
            {
                var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder); cap.name = "Mezz curve"; Object.DestroyImmediate(cap.GetComponent<Collider>());
                cap.transform.SetParent(root, false); cap.transform.localPosition = new Vector3(i == 0 ? -17f : 17f, 4.6f, 10f); cap.transform.localScale = new Vector3(9.6f, 0.25f, 9.6f);
                cap.GetComponent<MeshRenderer>().sharedMaterial = cream;
            }
            Box(root, "Bronze band", new Vector3(0f, 5.1f, 5.15f), new Vector3(34f, 0.35f, 0.15f), bronze);
            Box(root, "Bronze band 2", new Vector3(0f, 4.3f, 5.15f), new Vector3(34f, 0.2f, 0.15f), bronze);
            Box(root, "Rail", new Vector3(0f, 5.85f, 5.3f), new Vector3(34f, 0.08f, 0.08f), bronze);
            Box(root, "Mezz neon", new Vector3(0f, 4.32f, 5.25f), new Vector3(33.5f, 0.06f, 0.06f), teal);
            for (int i = 0; i < 3; i++) Box(root, "Oval light", new Vector3(-6f + i * 6f, 4.33f, 8.5f), new Vector3(3.2f, 0.04f, 1.2f), white);
            foreach (var (x, z, w, d) in new[] { (-9f, -4f, 7f, 0.15f), (9f, -4f, 7f, 0.15f), (0f, -8f, 12f, 0.15f), (-14f, 2f, 0.15f, 8f), (14f, 2f, 0.15f, 8f) })
                Box(root, "Ceiling neon", new Vector3(x, 10.0f, z), new Vector3(w, 0.06f, d), teal);
            // (no shop sign: owner's notes, round 2)

            // shelving: full = every shelf stocked, bright and tidy; empty = bare shelves, one knocked over, cans and packets on the floor
            var stock = full ? ProductsMat() : null;
            for (int row = 0; row < 3; row++)
                for (int k = -2; k <= 2; k++)
                {
                    Vector3 p = new Vector3(k * 6.5f + (row % 2) * 2f, 0f, -6f + row * 5.5f);
                    Kit(CityKit + "/Shelf.fbx", root, at + p, Quaternion.Euler(0f, 0f, 0f));
                    if (full)
                        foreach (float lv in new[] { 0.14f, 0.62f, 1.1f, 1.58f, 2.06f })
                        {
                            float h = lv > 2f ? 0.3f : 0.4f;
                            var g = Box(root, "Stock", p + new Vector3(0f, lv + h * 0.5f, 0f), new Vector3(3.86f, h, 0.92f), stock);
                            var mpb = new MaterialPropertyBlock(); mpb.SetVector("_BaseMap_ST", new Vector4(4f, 0.25f, R01(), rr.Next(4) * 0.25f)); g.GetComponent<MeshRenderer>().SetPropertyBlock(mpb);
                        }
                }
            if (!full)
            {
                Kit(CityKit + "/Shelf.fbx", root, at + new Vector3(-12f, 0.5f, 3.5f), Quaternion.Euler(0f, 20f, 82f));
                for (int i = 0; i < 70; i++)
                {
                    bool pk = rr.NextDouble() < 0.4;
                    Vector3 p = new Vector3(Mathf.Lerp(-16f, 16f, R01()), pk ? 0.03f : 0.05f, Mathf.Lerp(-12f, 8f, R01()));
                    var rot = pk ? Quaternion.Euler(90f, R01() * 360f, 0f) : (rr.NextDouble() < 0.6 ? Quaternion.Euler(90f, R01() * 360f, 0f) : Quaternion.Euler(0f, R01() * 360f, 0f));
                    Kit(CityKit + (pk ? "/Packet.fbx" : "/Can.fbx"), root, at + p, rot);
                }
                for (int i = 0; i < 10; i++) Kit(CityKit + "/Can.fbx", root, at + new Vector3(-13f + R01() * 26f, 1.11f, -6f + 5.5f * rr.Next(3) + 0.1f), Quaternion.identity);
                Kit(CityKit + "/RobotDog.fbx", root, at + new Vector3(3.5f, 0f, 0.5f), Quaternion.Euler(0f, 130f, 0f), Vector3.one * 1.4f);
            }

            fight = null;                                   // no people in the store (owner, round 3)
            if (full)
            {
                foreach (var (p, c, i) in new[] { (new Vector3(0f, 8.5f, -6f), new Color(1f, 0.95f, 0.85f), 70f), (new Vector3(-12f, 8.5f, 0f), new Color(1f, 0.93f, 0.82f), 55f), (new Vector3(12f, 8.5f, 0f), new Color(1f, 0.93f, 0.82f), 55f), (new Vector3(0f, 3.8f, 8f), new Color(1f, 0.97f, 0.9f), 30f), (new Vector3(0f, 6f, -12f), new Color(0.9f, 0.95f, 1f), 40f) })
                {
                    var lg = new GameObject("Store light"); lg.transform.SetParent(root, false); lg.transform.localPosition = p;
                    var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 28f; l.intensity = i; l.color = c; l.shadows = p.y > 5f ? LightShadows.Soft : LightShadows.None;
                }
                return root;
            }
            // light: cold daylight through the windows, teal fill under the neon
            foreach (var (p, c, i) in new[] { (new Vector3(0f, 8f, -6f), new Color(0.45f, 0.6f, 0.75f), 9f), (new Vector3(-20f, 6f, 2f), new Color(0.55f, 0.62f, 0.72f), 14f), (new Vector3(20f, 6f, 2f), new Color(0.55f, 0.62f, 0.72f), 14f), (new Vector3(0f, 3.8f, 8f), new Color(0.3f, 0.75f, 0.75f), 3f) })
            {
                var lg = new GameObject("Store light"); lg.transform.SetParent(root, false); lg.transform.localPosition = p;
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 24f; l.intensity = i; l.color = c; l.shadows = p.y > 5f ? LightShadows.Soft : LightShadows.None;
            }
            return root;
        }
    }
}
