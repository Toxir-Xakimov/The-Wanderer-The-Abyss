using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>
    /// Finding your way, as in the original:
    ///  - on a world: a compass strip at the top (heading, and a cyan tick toward your ship),
    ///  - M: the big map (terrain, you in yellow, your ship in cyan),
    ///  - in space: small markers on the planets, Earth, the stations and the black hole, with distances,
    ///  - a cockpit alarm that beeps when health or fuel runs low,
    ///  - U: the upgrades screen.
    /// </summary>
    public class Navigator : MonoBehaviour
    {
        static Navigator inst;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            var go = new GameObject("Navigator");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<Navigator>();
        }

        Canvas canvas;
        RectTransform compass, compassShip;
        readonly List<Text> compassLetters = new List<Text>();
        GameObject mapRoot;
        RawImage mapImage;
        RectTransform mapYou, mapShip;
        Texture2D mapTex;
        string mapScene;
        readonly List<(RectTransform rt, Text label)> markers = new List<(RectTransform, Text)>();
        AudioSource beeper;
        float beepT;

        static readonly Color Cyan = new Color(0.35f, 0.95f, 1f), Yellow = new Color(1f, 0.85f, 0.25f), Purple = new Color(0.8f, 0.45f, 1f);

        void Awake()
        {
            var cgo = new GameObject("Nav canvas");
            cgo.transform.SetParent(transform, false);
            canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80;
            var sc = cgo.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);

            // compass strip
            compass = Box(cgo.transform, "Compass", new Vector2(0.5f, 1f), new Vector2(0, -34), new Vector2(560, 30), new Color(0, 0, 0, 0.28f));
            var mask = compass.gameObject.AddComponent<RectMask2D>();
            string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            for (int i = 0; i < 8; i++)
            {
                var t = MakeText(compass, names[i], i % 2 == 0 ? 20 : 15, i == 0 ? new Color(1f, 0.55f, 0.45f) : new Color(1, 1, 1, 0.85f));
                compassLetters.Add(t);
            }
            compassShip = Box(compass, "Ship tick", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4, 26), Cyan);
            Box(compass, "Centre", new Vector2(0.5f, 0f), new Vector2(0, 3), new Vector2(2, 8), Color.white);

            // the big map
            mapRoot = new GameObject("Map");
            mapRoot.transform.SetParent(cgo.transform, false);
            var mrt = mapRoot.AddComponent<RectTransform>();
            mrt.anchorMin = Vector2.zero; mrt.anchorMax = Vector2.one; mrt.offsetMin = mrt.offsetMax = Vector2.zero;
            mapRoot.AddComponent<Image>().color = new Color(0, 0, 0, 0.6f);
            var frame = Box(mapRoot.transform, "Frame", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 860), new Color(0.6f, 0.8f, 1f, 0.5f));
            var igo = new GameObject("Terrain");
            igo.transform.SetParent(frame, false);
            var irt = igo.AddComponent<RectTransform>();
            irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one; irt.offsetMin = new Vector2(3, 3); irt.offsetMax = new Vector2(-3, -3);
            mapImage = igo.AddComponent<RawImage>();
            mapShip = Dot(irt, Cyan, 18);
            mapYou = Dot(irt, Yellow, 14);
            mapRoot.SetActive(false);

            beeper = gameObject.AddComponent<AudioSource>();
            beeper.playOnAwake = false;
            beeper.clip = Beep();
            beeper.volume = 0.35f;
        }

        // ------------------------------------------------------------------ UI helpers
        static RectTransform Box(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.AddComponent<Image>(); img.color = c; img.raycastTarget = false;
            return rt;
        }

        static RectTransform Dot(RectTransform parent, Color c, float size)
        {
            var rt = Box(parent, "Dot", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size), c);
            rt.GetComponent<Image>().sprite = UIKit.Disc();
            return rt;
        }

        static Text MakeText(Transform parent, string s, int size, Color c)
        {
            var go = new GameObject(s);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(220, 30);
            var t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size; t.color = c; t.text = s;
            t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false;
            var sh = go.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.8f);
            return t;
        }

        static AudioClip Beep()
        {
            const int rate = 44100; int n = rate / 6;
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Min(1f, i / 300f) * Mathf.Clamp01((n - i) / 600f);
                d[i] = Mathf.Sin(t * 2f * Mathf.PI * 1320f) * 0.6f * env;
            }
            var c = AudioClip.Create("alarm", n, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        // ------------------------------------------------------------------ every frame
        void LateUpdate()
        {
            string scene = SceneManager.GetActiveScene().name;
            bool menu = GameMenu.InMenu || GameMenu.Paused;
            bool space = scene == "Space";
            var terrain = Terrain.activeTerrain;
            bool world = !space && !menu && terrain != null && !AstronautController.indoors && !InteriorController.Inside;
            var cam = Camera.main;
            var kb = Keyboard.current;

            // U: upgrades, M: map
            if (kb != null && !GameMenu.InMenu && kb.uKey.wasPressedThisFrame) GameMenu.OpenUpgradesNow();
            if (kb != null && world && kb.mKey.wasPressedThisFrame) mapRoot.SetActive(!mapRoot.activeSelf);
            if (!world && mapRoot.activeSelf) mapRoot.SetActive(false);

            compass.gameObject.SetActive(world && cam != null && !mapRoot.activeSelf);
            var ship = world ? FindShip() : null;
            if (compass.gameObject.activeSelf && compassLetters.Count == 8) UpdateCompass(cam, ship);
            if (mapRoot.activeSelf) UpdateMap(terrain, scene, cam, ship);

            UpdateMarkers(space && !menu ? cam : null);
            Alarm(menu);
        }

        Transform shipCache; string shipScene;
        Transform FindShip()
        {
            string s = SceneManager.GetActiveScene().name;
            if (shipCache == null || shipScene != s)
            {
                var sc = FindFirstObjectByType<ShipController>();
                shipCache = sc != null ? sc.transform : null;
                shipScene = s;
            }
            return shipCache;
        }

        void UpdateCompass(Camera cam, Transform ship)
        {
            float yaw = cam.transform.eulerAngles.y;
            const float pxPerDeg = 3.2f;
            for (int i = 0; i < 8; i++)
            {
                float d = Mathf.DeltaAngle(yaw, i * 45f);
                var rt = compassLetters[i].rectTransform;
                rt.anchoredPosition = new Vector2(d * pxPerDeg, 0f);
                compassLetters[i].enabled = Mathf.Abs(d) < 95f;
            }
            bool showShip = ship != null;
            compassShip.gameObject.SetActive(showShip);
            if (showShip)
            {
                Vector3 to = ship.position - cam.transform.position;
                float d = Mathf.DeltaAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                compassShip.anchoredPosition = new Vector2(Mathf.Clamp(d, -85f, 85f) * pxPerDeg, 0f);
            }
        }

        void UpdateMap(Terrain terrain, string scene, Camera cam, Transform ship)
        {
            if (mapTex == null || mapScene != scene) { mapTex = BuildMap(terrain); mapScene = scene; mapImage.texture = mapTex; }
            var size = terrain.terrainData.size;
            Vector3 origin = terrain.transform.position;
            var r = mapImage.rectTransform.rect;
            Vector2 ToMap(Vector3 w) => new Vector2(((w.x - origin.x) / size.x - 0.5f) * r.width, ((w.z - origin.z) / size.z - 0.5f) * r.height);
            mapYou.anchoredPosition = ToMap(cam.transform.position);
            mapShip.gameObject.SetActive(ship != null);
            if (ship != null) mapShip.anchoredPosition = ToMap(ship.position);
        }

        /// <summary>A shaded relief of the terrain, coloured like the ground (water blue where it is below the sea).</summary>
        static Texture2D BuildMap(Terrain terrain)
        {
            var td = terrain.terrainData;
            const int N = 512;
            var tex = new Texture2D(N, N, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
            Color tint = Color.Lerp(Color.white, RenderSettings.fogColor, 0.55f);
            Color low = new Color(0.32f, 0.3f, 0.28f) * tint, high = new Color(0.82f, 0.78f, 0.72f) * tint;
            var px = new Color[N * N];
            float sea = float.NegativeInfinity;
            var water = GameObject.Find("Water") ?? GameObject.Find("Ocean");
            if (water != null) sea = water.transform.position.y;
            float min = float.MaxValue, max = float.MinValue;
            var h = new float[N, N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float v = td.GetInterpolatedHeight((x + 0.5f) / N, (y + 0.5f) / N) + terrain.transform.position.y;
                    h[x, y] = v; if (v < min) min = v; if (v > max) max = v;
                }
            Vector3 light = new Vector3(-1f, 1.4f, 1f).normalized;
            float cell = td.size.x / N;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float v = h[x, y];
                    float dx = h[Mathf.Min(N - 1, x + 1), y] - h[Mathf.Max(0, x - 1), y];
                    float dz = h[x, Mathf.Min(N - 1, y + 1)] - h[x, Mathf.Max(0, y - 1)];
                    Vector3 n = new Vector3(-dx, 2f * cell, -dz).normalized;
                    float shade = Mathf.Clamp01(0.45f + 0.75f * Vector3.Dot(n, light));
                    Color c = Color.Lerp(low, high, Mathf.InverseLerp(min, max, v)) * shade;
                    if (v < sea) c = Color.Lerp(new Color(0.08f, 0.22f, 0.4f), new Color(0.15f, 0.4f, 0.6f), Mathf.InverseLerp(min, sea, v));
                    c.a = 1f;
                    px[y * N + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        void UpdateMarkers(Camera cam)
        {
            int used = 0;
            if (cam != null)
            {
                foreach (var p in FindObjectsByType<SpacePlanet>(FindObjectsSortMode.None))
                {
                    if (!p.gameObject.activeInHierarchy) continue;
                    bool earth = p.sceneName == "Earth";
                    float d = Vector3.Distance(cam.transform.position, p.Centre) - p.radius;
                    Marker(ref used, cam, p.Centre, (earth ? "HOME - EARTH" : p.name.ToUpper()) + "   " + Km(d), earth ? new Color(0.5f, 1f, 0.6f) : Cyan);
                }
                foreach (Transform t in FindStations())
                    Marker(ref used, cam, t.position, "STATION   " + Km(Vector3.Distance(cam.transform.position, t.position)), new Color(1f, 0.75f, 0.45f));
                Marker(ref used, cam, SpaceSystem.BlackHole, "BLACK HOLE   " + Km(Vector3.Distance(cam.transform.position, SpaceSystem.BlackHole)), Purple);
            }
            for (int i = used; i < markers.Count; i++) { markers[i].rt.gameObject.SetActive(false); markers[i].label.gameObject.SetActive(false); }
        }

        readonly List<Transform> stations = new List<Transform>();
        float stationScan = -1f;
        List<Transform> FindStations()
        {
            if (Time.unscaledTime > stationScan)
            {
                stationScan = Time.unscaledTime + 2f;
                stations.Clear();
                var root = GameObject.Find("Star system");
                if (root != null) foreach (Transform c in root.transform) if (c.name == "Derelict station") stations.Add(c);
            }
            stations.RemoveAll(s => s == null);
            return stations;
        }

        static string Km(float m) => m >= 1000f ? (m / 1000f).ToString(m >= 100000f ? "0" : "0.0") + " km" : Mathf.Max(0f, m).ToString("0") + " m";

        void Marker(ref int used, Camera cam, Vector3 world, string text, Color col)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) return;                       // behind the camera
            if (used >= markers.Count)
            {
                var rt = Box(canvas.transform, "Marker", Vector2.zero, Vector2.zero, new Vector2(10, 10), Color.white);
                rt.localRotation = Quaternion.Euler(0, 0, 45f);
                var label = MakeText(canvas.transform, "", 15, Color.white);
                label.alignment = TextAnchor.UpperCenter;
                markers.Add((rt, label));
            }
            var m = markers[used++];
            var cs = (RectTransform)canvas.transform;
            float k = cs.rect.width / Screen.width;
            Vector2 pos = new Vector2(sp.x * k, sp.y * k);
            float edge = 40f;
            pos.x = Mathf.Clamp(pos.x, edge, cs.rect.width - edge);
            pos.y = Mathf.Clamp(pos.y, edge, cs.rect.height - edge);
            m.rt.gameObject.SetActive(true);
            m.rt.anchoredPosition = pos;
            m.rt.GetComponent<Image>().color = col;
            m.label.rectTransform.anchorMin = m.label.rectTransform.anchorMax = Vector2.zero;
            m.label.rectTransform.anchoredPosition = pos + new Vector2(0, -22);
            m.label.text = text; m.label.color = new Color(col.r, col.g, col.b, 0.85f);
            m.label.gameObject.SetActive(true);
        }

        void Alarm(bool menu)
        {
            bool piloting = FindFirstObjectByType<SpaceFlight>() != null || IsFlyingShip();
            bool low = !menu && GameState.hp > 0f && (GameState.hp < 25f || (piloting && GameState.fuel < 12f && !Admin.InfiniteFuel));
            if (!low) { beepT = 0f; return; }
            beepT -= Time.unscaledDeltaTime;
            if (beepT <= 0f) { beeper.Play(); beepT = 1.1f; }
        }

        bool IsFlyingShip()
        {
            var s = FindShip();
            if (s == null) return false;
            var sc = s.GetComponent<ShipController>();
            return sc != null && sc.Flying;
        }

    }
}
