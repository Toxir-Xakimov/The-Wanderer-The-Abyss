using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// Everything in space besides flying (main.py build_space / build_encounters / black hole):
    ///  - the star system: home, or one of the uncharted systems the black holes lead to (planets of the same
    ///    five kinds on new orbits, tinted, with a different sun; Earth only exists at home),
    ///  - two derelict stations per system (E to dock: air, food, repairs; the first visit also fuel + 8 salvage),
    ///  - an asteroid belt in the widest gap between two orbits (rocks knock you back and damage the hull),
    ///  - the sun: gravity, and heat that cooks the hull up close,
    ///  - the black hole: far out, pulls harder the closer you get, tears the hull if you fight it, and swallows
    ///    the ship - you come out in the next star system (the fourth leads back home).
    /// </summary>
    public class SpaceSystem : MonoBehaviour
    {
        public const int Systems = 4;
        public const float SunR = 20800f, SunHeat = 7200f, BhR = 3120f;
        public static Vector3 BlackHole;
        public static readonly Vector3 HomeBlackHole = new Vector3(-26000f, 3000f, 30000f) * 12f;

        SpaceFlight ship;
        public static bool StationNear;       // a station is close enough to dock (E docks then, it doesn't get you up)
        readonly List<(Vector3 pos, float r)> rocks = new List<(Vector3, float)>();
        float beltR, beltSpread;
        readonly List<(Vector3 pos, string id)> stations = new List<(Vector3, string)>();
        Transform bh, disk;
        float swallow = -1f, sunWarnT;
        Material rockMat;

        // ------------------------------------------------------------------ layout
        // the home system as it was built, so it can be restored when the black holes lead back home
        readonly Dictionary<SpacePlanet, (Vector3 pos, Vector3 scale, float radius, Vector3 site, bool active)> home =
            new Dictionary<SpacePlanet, (Vector3, Vector3, float, Vector3, bool)>();
        readonly Dictionary<SpacePlanet, float> homeAtmo = new Dictionary<SpacePlanet, float>();

        void Awake()
        {
            foreach (var p in FindObjectsByType<SpacePlanet>())
            {
                home[p] = (p.transform.position, p.transform.localScale, p.radius, p.siteDir, p.gameObject.activeSelf);
                homeAtmo[p] = p.atmosphere;
            }
            Layout(GameState.system);
        }

        void Start()
        {
            ship = FindFirstObjectByType<SpaceFlight>();
        }

        static readonly string[] Styles = { "KeplerAsh", "Verdis", "Cinder", "Glacia", "Umbra" };
        static readonly string[] Syll = { "ka", "ro", "vi", "tha", "nex", "or", "lu", "zen", "mor", "ae", "quil", "dra" };

        public static string SystemName(int idx)
        {
            if (idx == 0) return "Home System";
            var r = new System.Random(1000 + idx * 77);
            string[] n = { "Kharon", "Vesper", "Nyx", "Altair", "Theta", "Oriel", "Cygna", "Erebus" };
            return n[r.Next(n.Length)] + "-" + r.Next(10, 99);
        }

        /// <summary>Arrange the planets, sun, stations, belt and black hole for star system idx.</summary>
        void Layout(int idx)
        {
            foreach (Transform c in transform) Destroy(c.gameObject);
            rocks.Clear(); stations.Clear();

            var all = Resources.FindObjectsOfTypeAll<SpacePlanet>();
            var planets = new List<SpacePlanet>();
            foreach (var p in all) if (p.gameObject.scene.IsValid()) planets.Add(p);
            var rng = new System.Random(1000 + idx * 77);
            rng.Next(8); rng.Next(10, 99);                                         // the name draws come first (see SystemName)
            Color sunCol = idx == 0 ? Hsv(48, 0.3f, 1f) : new[] { Hsv(8, 0.75f, 1f), Hsv(205, 0.45f, 1f), Hsv(32, 0.6f, 1f), Hsv(280, 0.35f, 1f) }[rng.Next(4)];

            if (idx != 0)
            {
                // a new arrangement of the same five kinds of world
                var styles = new List<string>(Styles);
                for (int i = styles.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = styles[i]; styles[i] = styles[j]; styles[j] = t; }
                int count = rng.Next(4, 6);
                float R = 2200f;
                foreach (var p in planets)
                {
                    int slot = styles.IndexOf(p.sceneName);
                    bool used = slot >= 0 && slot < count;
                    if (p.sceneName == "Earth" || !used) { p.gameObject.SetActive(false); continue; }
                    p.gameObject.SetActive(true);
                }
                for (int i = 0; i < count; i++)
                {
                    R += (float)(1100 + rng.NextDouble() * 600);
                    float dh = (float)(rng.NextDouble() * 140 - 70);
                    float rad = (float)(380 + rng.NextDouble() * 180) * 18f;
                    float a = (float)(rng.NextDouble() * 6.28), inc = (float)(rng.NextDouble() * 12 - 6) * Mathf.Deg2Rad;
                    var p = planets.Find(q => q.sceneName == styles[i]);
                    if (p == null) continue;
                    float OR = R * 12f * 1.25f;
                    var pos = new Vector3(OR * Mathf.Cos(a), OR * Mathf.Sin(a) * Mathf.Sin(inc), OR * Mathf.Sin(a) * Mathf.Cos(inc));
                    var h0 = home[p];
                    float k = rad / h0.radius;
                    p.transform.position = pos;
                    p.transform.localScale = h0.scale * k;
                    p.radius = rad;
                    p.atmosphere = homeAtmo[p] * k;
                    p.siteDir = (-pos.normalized + Vector3.up * 0.25f).normalized;
                    Tint(p.gameObject, Color.Lerp(Color.white, Hsv(Mathf.Repeat(dh * 4f, 360f), 0.6f, 1f), 0.35f));
                }
                float ba = (float)(rng.NextDouble() * 6.28);
                BlackHole = new Vector3(Mathf.Cos(ba) * 34000f, (float)(rng.NextDouble() * 8000 - 4000), Mathf.Sin(ba) * 34000f) * 12f;
            }
            else
            {
                BlackHole = HomeBlackHole;
                foreach (var kv in home)
                {
                    var p = kv.Key; var h = kv.Value;
                    p.gameObject.SetActive(h.active);
                    p.transform.position = h.pos; p.transform.localScale = h.scale;
                    p.radius = h.radius; p.siteDir = h.site; p.atmosphere = homeAtmo[p];
                    var s = p.transform.Find("Surface");
                    if (s != null) s.GetComponent<Renderer>().SetPropertyBlock(null);
                }
            }

            // the sun's colour
            var sunDisc = GameObject.Find("Sun");
            if (sunDisc != null)
            {
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_EmissionColor", sunCol * 2.6f);
                sunDisc.GetComponent<Renderer>().SetPropertyBlock(mpb);
            }
            var corona = GameObject.Find("Corona");
            if (corona != null) { var mpb = new MaterialPropertyBlock(); mpb.SetColor("_Color", Color.Lerp(sunCol, new Color(1f, 0.7f, 0.35f), 0.5f)); corona.GetComponent<Renderer>().SetPropertyBlock(mpb); }
            var light = GameObject.Find("Sunlight");
            if (light != null) light.GetComponent<Light>().color = Color.Lerp(Color.white, sunCol, 0.5f);

            // stations just outside the 2nd and 4th orbits; the belt in the widest gap
            var orbits = new List<(float R, float r)>();
            foreach (var p in planets) if (p.gameObject.activeSelf && p.sceneName != "Earth") orbits.Add((new Vector2(p.transform.position.x, p.transform.position.z).magnitude, p.radius));
            orbits.Sort((x, y) => x.R.CompareTo(y.R));
            var srng = new System.Random(500 + idx * 13);
            for (int i = 0; i < 2 && orbits.Count > 0; i++)
            {
                var o = orbits[Mathf.Min(orbits.Count - 1, 1 + i * 2)];
                float R = o.R + o.r + (float)(450 + srng.NextDouble() * 250) * 12f;
                float a = (float)(srng.NextDouble() * 6.28);
                var pos = new Vector3(Mathf.Cos(a) * R, (float)(srng.NextDouble() * 4800 - 2400), Mathf.Sin(a) * R);
                string id = "sys" + idx + ":station:" + i;
                stations.Add((pos, id));
                Station(pos, Quaternion.Euler((float)(srng.NextDouble() * 40 - 20), (float)(srng.NextDouble() * 360), (float)(srng.NextDouble() * 40 - 20)));
            }
            float best = -1f;
            for (int i = 0; i + 1 < orbits.Count; i++)
            {
                float free = (orbits[i + 1].R - orbits[i + 1].r) - (orbits[i].R + orbits[i].r);
                if (free > best) { best = free; beltR = (orbits[i].R + orbits[i].r + orbits[i + 1].R - orbits[i + 1].r) * 0.5f; }
            }
            beltSpread = Mathf.Max(2000f, best * 0.5f - 6000f);
            Belt(srng);
            BuildBlackHole();
        }

        static Color Hsv(float h, float s, float v) => Color.HSVToRGB(Mathf.Repeat(h, 360f) / 360f, s, v);

        static void Tint(GameObject planet, Color c)
        {
            var surface = planet.transform.Find("Surface");
            if (surface == null) return;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", c); mpb.SetColor("_Tint", c);   // URP Lit or Wanderer/Planet
            surface.GetComponent<Renderer>().SetPropertyBlock(mpb);
        }

        // ------------------------------------------------------------------ meshes
        static Material Mat(Color c, float smooth, Color? emit = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth);
            if (emit.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit.Value); }
            m.enableInstancing = true;
            return m;
        }

        static Material Additive(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f);
            m.SetFloat("_SrcBlend", 1f); m.SetFloat("_DstBlend", 1f); m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_BLENDMODE_ADD");
            m.SetColor("_BaseColor", c);
            m.renderQueue = 3000;
            return m;
        }

        GameObject Piece(Transform parent, PrimitiveType type, Vector3 pos, Vector3 rot, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localEulerAngles = rot; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>A derelict station: hub, a broken ring on spokes, solar wings, blinking lights.</summary>
        void Station(Vector3 pos, Quaternion rot)
        {
            var root = new GameObject("Derelict station").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(pos, rot);
            var hull = Mat(new Color(0.55f, 0.56f, 0.6f), 0.4f);
            var dark = Mat(new Color(0.12f, 0.12f, 0.14f), 0.3f);
            var panel = Mat(new Color(0.08f, 0.14f, 0.32f), 0.85f, new Color(0.02f, 0.05f, 0.12f));
            var lamp = Mat(Color.black, 0.5f, new Color(3f, 0.6f, 0.2f));
            Piece(root, PrimitiveType.Cylinder, Vector3.zero, Vector3.zero, new Vector3(26, 60, 26), hull);
            Piece(root, PrimitiveType.Sphere, new Vector3(0, 62, 0), Vector3.zero, new Vector3(30, 30, 30), hull);
            Piece(root, PrimitiveType.Cylinder, new Vector3(0, -66, 0), Vector3.zero, new Vector3(16, 10, 16), dark);
            for (int i = 0; i < 18; i++)                                  // the ring, with a few segments missing
            {
                if (i == 4 || i == 5 || i == 13) continue;
                float a = i / 18f * Mathf.PI * 2f;
                Piece(root, PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * 110, 0, Mathf.Sin(a) * 110), new Vector3(0, -a * Mathf.Rad2Deg, 0), new Vector3(14, 14, 40), i % 3 == 0 ? dark : hull);
            }
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + 45f;
                Piece(root, PrimitiveType.Cube, Quaternion.Euler(0, a, 0) * new Vector3(55, 0, 0), new Vector3(0, a, 0), new Vector3(96, 5, 5), dark);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                Piece(root, PrimitiveType.Cube, new Vector3(0, 30, s * 80), Vector3.zero, new Vector3(4, 4, 110), dark);
                Piece(root, PrimitiveType.Cube, new Vector3(0, 30, s * 150), new Vector3(0, 0, 8 * s), new Vector3(70, 1.5f, 90), panel);
            }
            for (int i = 0; i < 6; i++)
            {
                var l = Piece(root, PrimitiveType.Sphere, new Vector3(Mathf.Cos(i) * 112, 9, Mathf.Sin(i) * 112), Vector3.zero, Vector3.one * 3.5f, lamp);
                l.AddComponent<Blink>().phase = i * 0.7f;
            }
            var glow = new GameObject("Station light").AddComponent<Light>();
            glow.transform.SetParent(root, false);
            glow.type = LightType.Point; glow.range = 420f; glow.intensity = 6f; glow.color = new Color(1f, 0.75f, 0.5f);
        }

        void Belt(System.Random r)
        {
            rockMat = Mat(new Color(0.42f, 0.39f, 0.36f), 0.15f);
            var meshes = new Mesh[6];
            for (int i = 0; i < meshes.Length; i++) meshes[i] = RockMesh(r.Next());
            var parent = new GameObject("Asteroid belt").transform;
            parent.SetParent(transform, false);
            for (int k = 0; k < 700; k++)
            {
                float a = (float)(r.NextDouble() * Mathf.PI * 2);
                float rr = beltR + (float)(r.NextDouble() * 2 - 1) * beltSpread;
                float size = Mathf.Lerp(40f, 190f, Mathf.Pow((float)r.NextDouble(), 2.2f));
                var pos = new Vector3(Mathf.Cos(a) * rr, (float)(r.NextDouble() * 3100 - 1550), Mathf.Sin(a) * rr);
                var go = new GameObject("Asteroid");
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(pos, Random.rotationUniform);
                go.transform.localScale = new Vector3(size, size * Mathf.Lerp(0.6f, 1f, (float)r.NextDouble()), size * Mathf.Lerp(0.7f, 1.1f, (float)r.NextDouble()));
                go.AddComponent<MeshFilter>().sharedMesh = meshes[k % meshes.Length];
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = rockMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rocks.Add((pos, size));
            }
        }

        static Mesh RockMesh(int seed)
        {
            var src = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var v = src.vertices;
            var r = new System.Random(seed);
            float ox = (float)r.NextDouble() * 50f, oz = (float)r.NextDouble() * 50f;
            for (int i = 0; i < v.Length; i++)
            {
                var d = v[i].normalized;
                float k = 0.75f + 0.45f * Mathf.PerlinNoise(d.x * 1.6f + ox, d.y * 1.6f + d.z * 1.3f + oz) + 0.12f * Mathf.PerlinNoise(d.x * 5f + oz, d.z * 5f + ox);
                v[i] = d * 0.5f * k;
            }
            var m = new Mesh { name = "Asteroid" };
            m.vertices = v; m.triangles = src.triangles; m.uv = src.uv;
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        void BuildBlackHole()
        {
            bh = new GameObject("Black hole").transform;
            bh.SetParent(transform, false);
            bh.position = BlackHole;
            var core = Piece(bh, PrimitiveType.Sphere, Vector3.zero, Vector3.zero, Vector3.one * BhR * 2f, Mat(Color.black, 0f));
            core.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // the accretion disk: rings of glowing gas, hot white inside to purple at the edge
            disk = new GameObject("Accretion disk").transform;
            disk.SetParent(bh, false);
            disk.localRotation = Quaternion.Euler(14f, 0f, 9f);
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            const int seg = 160, rings = 14;
            for (int j = 0; j <= rings; j++)
            {
                float f = j / (float)rings, R = Mathf.Lerp(BhR * 1.5f, BhR * 6f, f);
                Color col = Color.Lerp(new Color(1f, 0.85f, 0.6f), new Color(0.5f, 0.15f, 0.8f), Mathf.Pow(f, 0.7f)) * (1f - f) * 1.6f;
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    float n = 0.75f + 0.25f * Mathf.PerlinNoise(a * 3f, f * 8f);
                    v.Add(new Vector3(Mathf.Cos(a) * R, 0f, Mathf.Sin(a) * R)); c.Add(col * n);
                }
            }
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < seg; i++)
                {
                    int q = j * (seg + 1) + i;
                    t.AddRange(new[] { q, q + seg + 1, q + 1, q + 1, q + seg + 1, q + seg + 2 });
                }
            var m = new Mesh { name = "Disk" };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            disk.gameObject.AddComponent<MeshFilter>().sharedMesh = m;
            disk.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Additive(Color.white);
            // a purple haze around it
            for (int i = 0; i < 3; i++)
            {
                var h = Piece(bh, PrimitiveType.Sphere, Vector3.zero, Vector3.zero, Vector3.one * BhR * (3f + i * 2.2f), Additive(new Color(0.18f, 0.05f, 0.3f) * (0.5f - i * 0.12f)));
                h.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var l = new GameObject("Disk light").AddComponent<Light>();
            l.transform.SetParent(bh, false);
            l.type = LightType.Point; l.range = BhR * 12f; l.intensity = 40f; l.color = new Color(1f, 0.6f, 0.9f);
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            if (disk != null) disk.Rotate(0f, 12f * Time.deltaTime, 0f, Space.Self);
            if (ship == null || GameMenu.Paused) return;
            float dt = Time.deltaTime;
            Vector3 p = ship.TruePosition;           // true coordinates (the sun at the origin) even while you walk about inside
            Vector3 v = ship.TrueVelocity;
            EntryFX.ExtraShake = 0f;

            if (swallow >= 0f) { Swallow(dt); return; }

            // the sun: gravity and heat
            float dsun = p.magnitude;
            if (dsun < SunR * 1.8f) v += -p / dsun * 60f * Mathf.Pow(SunR / Mathf.Max(dsun, SunR), 2f) * dt;   // a gentle pull, only close in
            if (dsun < SunR + SunHeat)
            {
                float hk = Mathf.Clamp01(1f - (dsun - SunR) / SunHeat);
                Survival.Damage(dt * (18f + 160f * hk * hk), "The ship burned up in the sun.");
                EntryFX.ExtraShake = 0.4f + 0.8f * hk;
                EntryFX.Plasma = Mathf.Max(EntryFX.Plasma, hk);
                if (dsun < SunR + 400f) { ship.SetTruePosition(p / dsun * (SunR + 400f)); v -= p / dsun * Mathf.Max(0f, Vector3.Dot(v, -p / dsun)); }
            }

            // the black hole
            Vector3 tbh = BlackHole - p;
            float dbh = tbh.magnitude;
            if (dbh < 7500f * 12f)
            {
                float pull = Mathf.Min(4200f, 2600f * Mathf.Pow(900f * 12f / Mathf.Max(dbh, BhR), 2f)) * 12f * 0.08f;
                v += tbh / dbh * pull * dt;
                if (dbh < 3800f * 12f)
                {
                    float k = 1f - dbh / (3800f * 12f);
                    EntryFX.ExtraShake = Mathf.Max(EntryFX.ExtraShake, 0.12f + 0.5f * k);
                    var kb = Keyboard.current;
                    bool fighting = kb != null && !ship.Walking && (kb.wKey.isPressed || kb.sKey.isPressed) && Vector3.Dot(ship.TrueRotation * Vector3.forward, tbh) < 0f;
                    if (fighting) Survival.Damage(dt * 6f * Mathf.Pow(3800f * 12f / Mathf.Max(dbh, 300f * 12f), 0.6f), "Tidal forces tore the ship apart.");
                }
                if (dbh < BhR * 1.15f) { ship.ForceSeat(); swallow = 0f; EntryFX.HazeColor = new Color(0.55f, 0.3f, 0.85f); }
            }

            // asteroids
            if (Mathf.Abs(new Vector2(p.x, p.z).magnitude - beltR) < beltSpread + 600f)
                foreach (var (pos, r) in rocks)
                {
                    Vector3 d = p - pos;
                    float rr = r * 0.5f + 12f;
                    if (d.sqrMagnitude > rr * rr) continue;
                    float dist = d.magnitude;
                    Vector3 n = d / Mathf.Max(dist, 0.01f);
                    ship.SetTruePosition(pos + n * rr);
                    float vn = Vector3.Dot(v, n);
                    if (vn < 0f)
                    {
                        v = (v - n * vn * 1.6f) * 0.6f;
                        Survival.Damage(Mathf.Min(25f, 4f + Mathf.Abs(vn) * 0.08f), "The ship broke up on an asteroid.");
                        EntryFX.ExtraShake = 1.2f;
                    }
                }
            ship.TrueVelocity = v;

            // stations: E to dock
            StationNear = false;
            if (!ship.Walking) foreach (var st in stations)
            {
                if ((st.pos - p).sqrMagnitude > 420f * 420f) continue;
                StationNear = true;
                bool done = GameState.taken.Contains(st.id);
                Hud.Prompt(done ? "E   Dock with the station (air, food and repairs)" : "E   Dock with the derelict station");
                var kb = Keyboard.current;
                if (kb != null && kb.eKey.wasPressedThisFrame) Dock(st.id);
                break;
            }
        }

        void Dock(string id)
        {
            ship.Velocity = Vector3.zero;
            GameState.o2 = 100f;
            GameState.food = Mathf.Min(100f, GameState.food + 30f);
            GameState.hp = Mathf.Min(100f, GameState.hp + 25f);
            if (!GameState.taken.Contains(id))
            {
                GameState.taken.Add(id);
                GameState.fuel = Mathf.Min(100f, GameState.fuel + 35f);
                GameState.salvage += 8;
            }
            var clip = Resources.Load<AudioClip>("pickup");
            if (clip != null) AudioSource.PlayClipAtPoint(clip, ship.transform.position, 0.7f);
            SaveSystem.Save();
        }

        /// <summary>Pulled into the black hole: spinning, a white-out, and out the other side into the next system.</summary>
        void Swallow(float dt)
        {
            swallow += dt;
            float k = Mathf.Clamp01(swallow / 4.5f);
            ship.Velocity = Vector3.zero;
            ship.transform.position = Vector3.Lerp(ship.transform.position, BlackHole, Mathf.Min(1f, dt * 1.5f));
            ship.transform.Rotate(0f, 0f, (80f + 900f * k * k) * dt, Space.Self);
            EntryFX.ExtraShake = 0.6f + k;
            EntryFX.Haze = Mathf.Clamp01(k * 1.15f);
            if (swallow < 4.5f) return;

            swallow = -1f;
            GameState.system = (GameState.system + 1) % Systems;
            Layout(GameState.system);
            float a = Random.value * Mathf.PI * 2f;
            Vector3 pos = new Vector3(Mathf.Cos(a) * 10200f, Random.Range(-500f, 500f), Mathf.Sin(a) * 10200f) * 12f * 1.25f;
            ship.transform.position = pos;
            ship.transform.rotation = Quaternion.LookRotation(-pos.normalized, Vector3.up);
            ship.Velocity = -pos.normalized * 500f;
            ship.RefreshPlanets();
            GameState.hp = Mathf.Max(5f, GameState.hp);
            EntryFX.Haze = 0f;
            Story.ThroughBlackHole();
            SaveSystem.Save();
        }
    }

    /// <summary>Station warning lights.</summary>
    public class Blink : MonoBehaviour
    {
        public float phase;
        Renderer r;
        void Awake() { r = GetComponent<Renderer>(); }
        void Update() { r.enabled = Mathf.Repeat(Time.time * 0.8f + phase, 1f) < 0.5f; }
    }
}
