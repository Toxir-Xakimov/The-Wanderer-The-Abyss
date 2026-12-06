using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>
    /// Health, oxygen, food and fuel (the original's rules) and the round gauges on the right edge of the screen.
    /// Oxygen drains on worlds without air (faster when sprinting, faster in Glacia's cold), refills in the ship,
    /// near the ship and on Earth / Verdis. Running out of oxygen hurts; health slowly comes back while you have air.
    /// Cinder's lava burns. At zero health you collapse; R respawns you at the ship.
    /// </summary>
    public class Survival : MonoBehaviour
    {
        static Survival inst;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            var go = new GameObject("Survival");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<Survival>();
        }

        Image[] fills = new Image[5];
        Image[] rings = new Image[5];
        GameObject[] gauges = new GameObject[5];
        Text counters, deathText;
        Image deathPanel;
        GameObject root;
        bool dead;
        float deadT, lavaCheck, onLava;

        static readonly Color[] Col =
        {
            new Color(1f, 0.32f, 0.3f),    // health
            new Color(0.35f, 0.8f, 1f),    // oxygen
            new Color(1f, 0.66f, 0.25f),   // food
            new Color(1f, 0.9f, 0.35f),    // fuel
            new Color(0.75f, 0.6f, 1f),    // jetpack
        };

        void Awake() { BuildUI(); }

        static Sprite ringSprite, discSprite;
        static Sprite Circle(bool ring)
        {
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x - N / 2f + 0.5f, dy = y - N / 2f + 0.5f, d = Mathf.Sqrt(dx * dx + dy * dy) / (N / 2f);
                    float a = ring ? Mathf.Clamp01((1f - d) * 40f) * Mathf.Clamp01((d - 0.74f) * 40f) : Mathf.Clamp01((1f - d) * 40f);
                    px[y * N + x] = new Color(1, 1, 1, a);
                }
            t.SetPixels(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f));
        }

        void BuildUI()
        {
            ringSprite = Circle(true); discSprite = Circle(false);
            root = new GameObject("Gauges");
            root.transform.SetParent(transform, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80;
            var sc = root.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            string[] tags = { "HP", "O2", "FOOD", "FUEL", "JET" };
            for (int i = 0; i < 5; i++)
            {
                var g = new GameObject(tags[i]);
                gauges[i] = g;
                g.transform.SetParent(root.transform, false);
                var rt = g.AddComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
                rt.sizeDelta = new Vector2(74, 74);
                rt.anchoredPosition = new Vector2(-62f, 140f - i * 92f);
                var back = g.AddComponent<Image>();
                back.sprite = discSprite; back.color = new Color(0f, 0f, 0f, 0.35f); back.raycastTarget = false;

                var r = new GameObject("Ring"); r.transform.SetParent(g.transform, false);
                var rrt = r.AddComponent<RectTransform>(); rrt.anchorMin = Vector2.zero; rrt.anchorMax = Vector2.one; rrt.offsetMin = rrt.offsetMax = Vector2.zero;
                rings[i] = r.AddComponent<Image>(); rings[i].sprite = ringSprite; rings[i].color = new Color(1, 1, 1, 0.12f); rings[i].raycastTarget = false;

                var f = new GameObject("Fill"); f.transform.SetParent(g.transform, false);
                var frt = f.AddComponent<RectTransform>(); frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.offsetMin = frt.offsetMax = Vector2.zero;
                fills[i] = f.AddComponent<Image>(); fills[i].sprite = ringSprite; fills[i].type = Image.Type.Filled;
                fills[i].fillMethod = Image.FillMethod.Radial360; fills[i].fillOrigin = (int)Image.Origin360.Top; fills[i].fillClockwise = true;
                fills[i].color = Col[i]; fills[i].raycastTarget = false;

                var l = new GameObject("Label"); l.transform.SetParent(g.transform, false);
                var lrt = l.AddComponent<RectTransform>(); lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
                var tx = l.AddComponent<Text>(); tx.font = font; tx.fontSize = 15; tx.alignment = TextAnchor.MiddleCenter; tx.text = tags[i];
                tx.color = new Color(1, 1, 1, 0.8f); tx.raycastTarget = false;
            }
            var c = new GameObject("Counters"); c.transform.SetParent(root.transform, false);
            var crt = c.AddComponent<RectTransform>(); crt.anchorMin = crt.anchorMax = new Vector2(1f, 0.5f);
            crt.sizeDelta = new Vector2(200, 80); crt.anchoredPosition = new Vector2(-62f, -340f); crt.pivot = new Vector2(0.5f, 1f);
            counters = c.AddComponent<Text>(); counters.font = font; counters.fontSize = 16; counters.alignment = TextAnchor.UpperCenter;
            counters.color = new Color(0.9f, 0.95f, 1f, 0.75f); counters.raycastTarget = false;

            var dp = new GameObject("Death"); dp.transform.SetParent(root.transform, false);
            var drt = dp.AddComponent<RectTransform>(); drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one; drt.offsetMin = drt.offsetMax = Vector2.zero;
            deathPanel = dp.AddComponent<Image>(); deathPanel.color = new Color(0.08f, 0f, 0f, 0f); deathPanel.raycastTarget = false;
            var dt = new GameObject("Text"); dt.transform.SetParent(dp.transform, false);
            var dtr = dt.AddComponent<RectTransform>(); dtr.anchorMin = Vector2.zero; dtr.anchorMax = Vector2.one; dtr.offsetMin = dtr.offsetMax = Vector2.zero;
            deathText = dt.AddComponent<Text>(); deathText.font = font; deathText.fontSize = 34; deathText.alignment = TextAnchor.MiddleCenter;
            deathText.color = new Color(1, 0.85f, 0.8f, 0f); deathText.raycastTarget = false;
        }

        public static void Damage(float amount, string cause)
        {
            if (inst == null || inst.dead || Admin.Invincible) return;
            if (GameState.upgrades.Contains("armor")) amount *= 0.65f;
            GameState.hp -= amount;
            if (GameState.hp <= 0f) { GameState.deathCause = cause; inst.Die(); }
        }

        void Die()
        {
            dead = true; deadT = 0f;
            GameState.hp = 0f;
            var a = AstronautController.Current;
            if (a != null) a.enabled = false;
        }

        void Respawn()
        {
            dead = false;
            GameState.hp = 100f; GameState.o2 = 100f; GameState.food = Mathf.Max(GameState.food, 50f);
            var a = AstronautController.Current;
            var ship = FindFirstObjectByType<ShipController>();
            if (a != null && ship != null)
            {
                a.enabled = true;
                ship.PlacePilotOutside();
            }
            else SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void Update()
        {
            if (GameMenu.InMenu) { root.SetActive(false); return; }
            if (GameMenu.Paused) return;
            float dt = Time.deltaTime;
            bool space = SceneManager.GetActiveScene().name == GameState.SpaceScene;
            var world = WorldInfo.I;
            var astro = AstronautController.Current;
            bool onFoot = !space && astro != null && astro.isActiveAndEnabled;
            bool inShip = space || InteriorController.Inside || (!onFoot && !space);   // cabin, cockpit or rover: the air is fine
            var ship = space ? null : FindFirstObjectByType<ShipController>();
            bool nearShip = onFoot && ship != null && Vector3.Distance(astro.transform.position, ship.transform.position) < 18f;

            // luggage restocks one of each every 2 minutes
            GameState.lockerRestock += dt;
            if (GameState.lockerRestock > 120f)
            {
                GameState.lockerRestock = 0f;
                for (int i = 0; i < 4; i++) GameState.locker[i] = Mathf.Min(GameState.lockerMax[i], GameState.locker[i] + 1);
            }

            if (!dead)
            {
                var kb = Keyboard.current;
                bool sprint = onFoot && kb != null && kb.leftShiftKey.isPressed && kb.wKey.isPressed;
                bool breathe = inShip || nearShip || (world != null && world.breathable) || Admin.Invincible;
                if (breathe) GameState.o2 = Mathf.Min(100f, GameState.o2 + (inShip || nearShip ? 14f : 10f) * dt);
                else GameState.o2 -= (0.10f + (sprint ? 0.03f : 0f)) * (world != null ? world.o2Mult : 1f) * (GameState.upgrades.Contains("o2tank") ? 0.5f : 1f) * dt * 2.5f;
                GameState.food -= (0.02f + (sprint ? 0.01f : 0f)) * dt;
                GameState.o2 = Mathf.Max(0f, GameState.o2); GameState.food = Mathf.Max(0f, GameState.food);
                if (Admin.Invincible) { GameState.hp = GameState.o2 = GameState.food = 100f; }
                if (GameState.o2 <= 0f) Damage(4f * dt, "The oxygen ran out.");
                if (GameState.food <= 0f) Damage(0.5f * dt, "Starved.");
                if (GameState.hp < 100f && GameState.o2 > 10f) GameState.hp = Mathf.Min(100f, GameState.hp + (GameState.food > 15f ? 1.6f : 0.8f) * dt);

                // Cinder: standing on the glowing lava burns
                if (onFoot && world != null && world.lava)
                {
                    lavaCheck -= dt;
                    if (lavaCheck <= 0f) { lavaCheck = 0.2f; onLava = LavaUnder(astro.transform.position); }
                    if (onLava > 0.45f && astro.Grounded) Damage(16f * dt, "Burned in the lava.");
                }
            }
            else
            {
                deadT += dt;
                var kb = Keyboard.current;
                if (deadT > 1.7f && kb != null && kb.rKey.wasPressedThisFrame) Respawn();
            }

            // gauges
            root.SetActive(!GameMenu.InMenu);
            gauges[4].SetActive(GameState.upgrades.Contains("jetpack"));
            gaugeValues[0] = GameState.hp; gaugeValues[1] = GameState.o2; gaugeValues[2] = GameState.food;
            gaugeValues[3] = GameState.fuel; gaugeValues[4] = GameState.jet;
            for (int i = 0; i < 5; i++)
            {
                fills[i].fillAmount = Mathf.Clamp01(gaugeValues[i] / 100f);
                bool low = gaugeValues[i] < 20f;
                float blink = low ? 0.55f + 0.45f * Mathf.Sin(Time.time * 8f) : 1f;
                fills[i].color = new Color(Col[i].r, Col[i].g, Col[i].b, blink);
            }
            UpdateCounters();
            float da = dead ? Mathf.Clamp01(deadT / 1.7f) : 0f;
            deathPanel.color = new Color(0.08f, 0f, 0f, da * 0.85f);
            deathText.color = new Color(1f, 0.85f, 0.8f, Mathf.Clamp01((deadT - 1.2f) * 2f) * (dead ? 1f : 0f));
            if (dead != deathShown)
            {
                deathShown = dead;
                deathText.text = dead ? "YOU DIED\n<size=22>" + GameState.deathCause + "</size>\n\n<size=20>R  respawn at the ship</size>" : "";
            }
        }

        readonly float[] gaugeValues = new float[5];
        bool deathShown;
        int countersKey = int.MinValue;

        /// <summary>Rebuilds the scrap / crystals / salvage text only when one of those numbers changes,
        /// instead of building new strings every frame.</summary>
        void UpdateCounters()
        {
            int key = System.HashCode.Combine(GameState.repaired, GameState.scrap, GameState.ScrapNeeded, GameState.fuelCrystals,
                                              GameState.coil, GameState.coilInstalled, GameState.salvage);
            if (key == countersKey) return;
            countersKey = key;
            counters.text = (GameState.repaired ? "" : "SCRAP " + GameState.scrap + " / " + GameState.ScrapNeeded + "\n")
                          + (GameState.fuelCrystals > 0 ? "FUEL CRYSTALS " + GameState.fuelCrystals + "\n" : "")
                          + (GameState.coil && !GameState.coilInstalled ? "WARP COIL aboard\n" : "")
                          + (GameState.salvage > 0 ? "SALVAGE " + GameState.salvage : "");
        }

        float LavaUnder(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            if (t == null) return 0f;
            var td = t.terrainData;
            Vector3 l = p - t.transform.position;
            int x = Mathf.Clamp((int)(l.x / td.size.x * td.alphamapWidth), 0, td.alphamapWidth - 1);
            int z = Mathf.Clamp((int)(l.z / td.size.z * td.alphamapHeight), 0, td.alphamapHeight - 1);
            var a = td.GetAlphamaps(x, z, 1, 1);
            return a.GetLength(2) > 3 ? a[0, 0, 3] : 0f;
        }
    }
}
