using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>
    /// The opening cutscene (scene "Intro", sets built by Wanderer > Worlds > Intro):
    ///  1. Earth in 2303 from space, its night side: the continents one web of city lights.
    ///  2. Down into a megacity: towers, sky bridges, maglev cars racing, people, robocops (captions say what 2303 is like).
    ///  3. First person on the promenade: looking side to side at the towers and the maglev traffic (no people: owner, round 3).
    ///  4. A food store full of goods - then the same store after the shortages: dark and empty.
    ///  5. The launch pad at dusk: the crew walks out.  6. The pilot's helmet.  7. The crew boards the ship.
    /// Hold Space / Enter / Esc to skip. Ends by loading the playable LaunchPad scene (the player at the ship's controls).
    /// </summary>
    public class IntroCutscene : MonoBehaviour
    {
        [Header("Set (filled by the builder)")]
        public Camera cam;
        public Transform ship, shipSpace, earth, kepler, pad, spaceOrigin;
        public Transform[] plumes, plumesSpace;           // exhaust flames (mesh cones), scaled by the throttle
        public SuitWalker[] crew;
        public ParticleSystem[] engineFire, engineDust, entryFire;
        public Light engineLight, sun;
        public Transform[] gantryArm;
        public AudioClip music;
        public GameObject starDome;
        public Material duskSky;
        [Header("Earth, 2303 (owner's notes, Dec 2026)")]
        public Transform earthGreen;                        // the same globe as it once was, green
        public Transform citySet, storeSet, storeFull, holoOwner;
        public FilmHolo holo;
        public Transform cop;                               // the robocop the walker looks at

        Image top, bottom, flash, tint;
        Text caption, title, skipHint;
        float skipHold, shake;
        bool done;
        AudioSource rumble, musicSrc;
        public static bool Running;

        void Start()
        {
            Running = true;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            BuildUI();
            BuildAudio();
            StartCoroutine(Run());
        }

        void OnDestroy() { Running = false; }

        // ------------------------------------------------------------------ UI: letterbox, captions, flashes
        void BuildUI()
        {
            var canvas = UIKit.MakeCanvas(transform, "Cutscene UI", 80);
            Image Bar(string n, Vector2 a)
            {
                var r = UIKit.Rect(canvas.transform, n, Vector2.zero, new Vector2(0f, 0f), a);
                r.anchorMin = new Vector2(0f, a.y); r.anchorMax = new Vector2(1f, a.y); r.pivot = new Vector2(0.5f, a.y);
                r.sizeDelta = new Vector2(0f, 0f);
                var i = r.gameObject.AddComponent<Image>(); i.color = Color.black; i.raycastTarget = false; return i;
            }
            top = Bar("Top", new Vector2(0.5f, 1f)); bottom = Bar("Bottom", new Vector2(0.5f, 0f));
            var t = UIKit.Fill(canvas.transform, "Tint"); tint = t.gameObject.AddComponent<Image>(); tint.color = new Color(1f, 0.3f, 0.05f, 0f); tint.raycastTarget = false;
            var f = UIKit.Fill(canvas.transform, "Flash"); flash = f.gameObject.AddComponent<Image>(); flash.color = Color.black; flash.raycastTarget = false;
            caption = UIKit.Label(canvas.transform, "", new Vector2(0f, 62f), new Vector2(1500f, 80f), 30, new Color(0.92f, 0.94f, 0.97f, 0f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f));
            title = UIKit.Label(canvas.transform, "", Vector2.zero, new Vector2(1600f, 220f), 84, new Color(1f, 1f, 1f, 0f));
            skipHint = UIKit.Label(canvas.transform, "", new Vector2(-40f, 40f), new Vector2(500f, 30f), 16, new Color(1f, 1f, 1f, 0.35f), TextAnchor.MiddleRight, new Vector2(1f, 0f));
            skipHint.rectTransform.pivot = new Vector2(1f, 0f);
            foreach (var x in new[] { caption, title }) { var sh = x.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.8f); sh.effectDistance = new Vector2(2f, -2f); }
        }

        void BuildAudio()
        {
            musicSrc = gameObject.AddComponent<AudioSource>(); musicSrc.clip = music; musicSrc.loop = true; musicSrc.volume = 0f; musicSrc.spatialBlend = 0f;
            if (music != null) musicSrc.Play();
            // launch rumble: brown noise, generated
            int n = 44100 * 4; var data = new float[n]; float last = 0f; var r = new System.Random(3);
            for (int i = 0; i < n; i++) { last = Mathf.Clamp(last + ((float)r.NextDouble() * 2f - 1f) * 0.08f, -1f, 1f); data[i] = last * 0.9f; }
            var clip = AudioClip.Create("Rumble", n, 1, 44100, false); clip.SetData(data, 0);
            rumble = gameObject.AddComponent<AudioSource>(); rumble.clip = clip; rumble.loop = true; rumble.volume = 0f; rumble.Play();
        }

        IEnumerator Fade(Func<float, float> f, float dur, Action<float> set)
        {
            for (float t = 0; t < dur; t += Time.deltaTime) { set(f(t / dur)); yield return null; }
            set(f(1f));
        }

        void Caption(string s, float hold)
        {
            StartCoroutine(CaptionRun(s, hold));
        }

        IEnumerator CaptionRun(string s, float hold)
        {
            caption.text = s;
            yield return Fade(x => x, 0.8f, a => caption.color = new Color(caption.color.r, caption.color.g, caption.color.b, a));
            yield return new WaitForSeconds(hold);
            yield return Fade(x => 1f - x, 0.8f, a => caption.color = new Color(caption.color.r, caption.color.g, caption.color.b, a));
        }

        void Letterbox(float k)
        {
            float h = 1080f * 0.12f * k;
            top.rectTransform.sizeDelta = new Vector2(0f, h); bottom.rectTransform.sizeDelta = new Vector2(0f, h);
        }

        // ------------------------------------------------------------------ camera helpers
        static float Ease(float x) => x * x * (3f - 2f * x);

        /// <summary>Move the camera from one framing to another over 'dur' seconds while 'update' runs each frame.</summary>
        IEnumerator Shot(float dur, Func<float, (Vector3 pos, Vector3 look, float fov)> frame, Action<float> update = null)
        {
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                if (done) yield break;
                float k = t / dur;
                update?.Invoke(k);
                var (p, l, fov) = frame(k);
                Vector3 jitter = Vector3.zero;
                if (shake > 0f)
                {
                    float tt = Time.time * 22f;
                    jitter = new Vector3(Mathf.PerlinNoise(tt, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, tt) - 0.5f, 0f) * shake;
                }
                cam.transform.position = p;
                cam.transform.rotation = Quaternion.LookRotation(l - p, Vector3.up) * Quaternion.Euler(jitter.y * 2f, jitter.x * 2f, jitter.x * 1.5f);
                cam.fieldOfView = fov;
                yield return null;
            }
        }

        void Throttle(Transform[] list, float k)
        {
            if (list == null) return;
            foreach (var p in list)
            {
                if (p == null) continue;
                p.gameObject.SetActive(k > 0.01f);
                float f = 1f + (Mathf.PerlinNoise(Time.time * 23f, p.name.Length * 3.7f) - 0.5f) * 0.12f;   // flicker
                p.localScale = new Vector3(Mathf.Lerp(0.6f, 1f, k), k * f, Mathf.Lerp(0.6f, 1f, k));
            }
        }

        void SetFire(ParticleSystem[] list, bool on, float rate = -1f)
        {
            if (list == null) return;
            foreach (var p in list)
            {
                if (p == null) continue;
                if (rate >= 0f) { var em = p.emission; em.rateOverTimeMultiplier = rate; }
                if (on && !p.isPlaying) p.Play(); else if (!on && p.isPlaying) p.Stop();
            }
        }

        enum Look { Space, Dusk, City, Store, StoreFull }
        void SetMode(Look m)
        {
            SpaceMode(m == Look.Space);
            if (citySet) citySet.gameObject.SetActive(m == Look.City);
            if (storeSet) storeSet.gameObject.SetActive(m == Look.Store);
            if (storeFull) storeFull.gameObject.SetActive(m == Look.StoreFull);
            if (m == Look.StoreFull)                                      // before the shortages: a bright, busy shop in daylight
            {
                RenderSettings.skybox = null; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.62f, 0.75f, 0.9f);
                RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = new Color(0.7f, 0.8f, 0.9f); RenderSettings.fogDensity = 0.003f;
                if (sun) { sun.intensity = 1.6f; sun.color = new Color(1f, 0.96f, 0.88f); sun.transform.rotation = Quaternion.Euler(40f, 60f, 0f); }
                RenderSettings.ambientSkyColor = new Color(0.75f, 0.78f, 0.82f); RenderSettings.ambientEquatorColor = new Color(0.6f, 0.58f, 0.55f); RenderSettings.ambientGroundColor = new Color(0.3f, 0.28f, 0.26f);
                return;
            }
            if (m == Look.City || m == Look.Store)
            {
                bool city = m == Look.City;
                RenderSettings.skybox = null; cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = city ? new Color(0.02f, 0.03f, 0.07f) : new Color(0.14f, 0.15f, 0.17f);
                RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = city ? new Color(0.04f, 0.06f, 0.13f) : new Color(0.12f, 0.13f, 0.15f);
                RenderSettings.fogDensity = city ? 0.0019f : 0.004f;
                if (sun) { sun.intensity = city ? 0.15f : 0.3f; sun.color = city ? new Color(0.5f, 0.6f, 1f) : new Color(0.75f, 0.82f, 0.9f); sun.transform.rotation = Quaternion.Euler(city ? 50f : 35f, 30f, 0f); }
                RenderSettings.ambientSkyColor = city ? new Color(0.22f, 0.27f, 0.45f) : new Color(0.12f, 0.14f, 0.16f);      // the empty store: dark, power cut
                RenderSettings.ambientEquatorColor = city ? new Color(0.16f, 0.17f, 0.28f) : new Color(0.08f, 0.09f, 0.1f);
                RenderSettings.ambientGroundColor = city ? new Color(0.03f, 0.04f, 0.07f) : new Color(0.03f, 0.03f, 0.035f);
            }
            else { RenderSettings.fogDensity = 0.0021f; RenderSettings.fogColor = new Color(0.55f, 0.4f, 0.3f); }
        }

        /// <summary>Space shots: black sky with stars, no fog, white sunlight. Ground shots: dusk sky, dusty haze.</summary>
        void SpaceMode(bool on)
        {
            RenderSettings.fog = !on;
            RenderSettings.skybox = on ? null : duskSky;
            cam.clearFlags = on ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
            cam.backgroundColor = Color.black;
            if (starDome) starDome.SetActive(on);
            if (sun)
            {
                if (!sunSaved) { sunDusk = sun.transform.rotation; skyAmb = RenderSettings.ambientSkyColor; eqAmb = RenderSettings.ambientEquatorColor; gndAmb = RenderSettings.ambientGroundColor; sunSaved = true; }
                sun.color = on ? new Color(1f, 0.96f, 0.9f) : new Color(1f, 0.62f, 0.38f); sun.intensity = on ? 2.8f : 2.2f;
                // in space the sun shines from over the camera's left shoulder, so we see Earth's day side
                sun.transform.rotation = on ? Quaternion.LookRotation(new Vector3(0.55f, -0.2f, 0.8f)) : sunDusk;
            }
            RenderSettings.ambientSkyColor = on ? new Color(0.05f, 0.06f, 0.09f) : skyAmb;
            RenderSettings.ambientEquatorColor = on ? new Color(0.04f, 0.045f, 0.06f) : eqAmb;
            RenderSettings.ambientGroundColor = on ? new Color(0.02f, 0.02f, 0.03f) : gndAmb;
        }
        bool sunSaved; Quaternion sunDusk; Color skyAmb, eqAmb, gndAmb;

        // ------------------------------------------------------------------ the film
        IEnumerator Run()
        {
            flash.color = Color.black;
            Letterbox(1f);
            SetFire(engineFire, false); SetFire(engineDust, false); SetFire(entryFire, false);
            if (engineLight) engineLight.intensity = 0f;
            foreach (var w in crew) if (w) { w.speed = 0f; w.gameObject.SetActive(true); }
            StartCoroutine(Fade(x => x, 4f, v => musicSrc.volume = v * 0.55f));

            // 1. EARTH, 2303: THE NIGHT SIDE ------------------------------------ the continents one web of light
            SetMode(Look.Space);
            float er = earth.localScale.x;
            Vector3 E = earth.position;
            Vector3 L = sun ? sun.transform.forward : new Vector3(0.55f, -0.2f, 0.8f).normalized;   // the way the sunlight travels
            if (earthGreen) earthGreen.gameObject.SetActive(false);
            earth.gameObject.SetActive(true);
            StartCoroutine(Fade(x => 1f - x, 3f, a => flash.color = new Color(0, 0, 0, a)));
            // the camera hangs over the night side with a thin sunlit rim at the edge of the globe, far enough out that the
            // planet stays sharp, and drifts slowly round it
            Vector3 nightDir = (L * 0.85f + Vector3.up * 0.35f + Vector3.Cross(Vector3.up, L).normalized * 0.4f).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, nightDir).normalized;
            StartCoroutine(TitleRun("2 3 0 3", 0.8f, 2.6f));
            StartCoroutine(Later(4.6f, () => Caption("Earth.  Thirty billion people, and cities that never sleep.", 3.4f)));
            yield return Shot(10f, k =>
            {
                float e = Ease(k);
                Vector3 d = (nightDir + side * Mathf.Lerp(-0.42f, -0.1f, e) + Vector3.up * Mathf.Lerp(0.15f, 0.05f, e)).normalized;
                Vector3 p = E + d * er * Mathf.Lerp(3.3f, 2.5f, e);
                return (p, E + side * er * Mathf.Lerp(0.18f, 0.05f, e), Mathf.Lerp(36f, 32f, e));
            }, k => earth.Rotate(0f, Time.deltaTime * 0.8f, 0f, Space.World));
            if (done) { Finish(); yield break; }

            // 2. DOWN TOWARDS THE LIGHTS --------------------------------------- a short fall, then the flash through the clouds
            Vector3 d0 = (nightDir + side * -0.1f + Vector3.up * 0.05f).normalized;
            yield return Shot(3.2f, k =>
            {
                float e = k * k;
                Vector3 p = E + d0 * er * Mathf.Lerp(2.5f, 1.7f, e);
                return (p, Vector3.Lerp(E + side * er * 0.05f, E + d0 * er, e * 0.9f), Mathf.Lerp(32f, 40f, e));
            }, k => earth.Rotate(0f, Time.deltaTime * 0.8f, 0f, Space.World));
            if (done) { Finish(); yield break; }
            flash.color = new Color(0.6f, 0.85f, 1f, 1f);                                    // through the clouds
            StartCoroutine(Fade(x => 1f - x, 0.8f, a => flash.color = new Color(0.6f, 0.85f, 1f, a)));

            // 3. THE CITY FROM ABOVE ------------------------------------------- descend over the avenue at night
            SetMode(Look.City);
            Vector3 C = citySet ? citySet.position : Vector3.zero;
            Caption("Towers of glass and light, a kilometre high, joined by bridges in the sky.", 3.6f);
            yield return Shot(8f, k =>
            {
                float e = Ease(k);
                Vector3 p = C + new Vector3(Mathf.Lerp(-40f, 10f, e), Mathf.Lerp(210f, 34f, e), Mathf.Lerp(-360f, -150f, e));
                Vector3 look = C + new Vector3(0f, Mathf.Lerp(0f, 18f, e), Mathf.Lerp(40f, 60f, e));
                return (p, look, Mathf.Lerp(52f, 46f, e));
            });
            if (done) { Finish(); yield break; }
            yield return Cut(0.2f);

            // 4. FIRST PERSON ON THE PROMENADE ---------------------------------- looking side to side; a robocop; the wrist ID
            Letterbox(0.55f);
            float yaw = 0f, pitch = 0f;
            (float t, float yaw, float pitch)[] keys = { (0f, 0f, 4f), (0.1f, 40f, -2f), (0.2f, 62f, -4f), (0.3f, -20f, 18f), (0.38f, -55f, 30f), (0.46f, -6f, 2f), (0.56f, -10f, 0f), (0.64f, 8f, -2f), (0.72f, 6f, -6f), (1f, -4f, -9f) };
            StartCoroutine(Later(0.4f, () => Caption("Maglev cars race a hand's width above the road.  No fuel, no noise.", 3.4f)));
            StartCoroutine(Later(5.6f, () => Caption("Every tower is a town of its own: homes, farms and parks stacked into the sky.", 3.4f)));
            StartCoroutine(Later(10.6f, () => Caption("Nothing burns fuel any more.  The whole city runs on light.", 2.6f)));
            yield return Shot(15f, k =>
            {
                float walkT = k * 15f;
                Vector3 p = C + new Vector3(1.4f, 1.72f, -80f + walkT * 1.9f);
                float step = walkT * 1.9f / 0.72f * Mathf.PI;                                          // one bob per footstep
                p.y += (Mathf.Abs(Mathf.Sin(step)) - 0.5f) * 0.03f; p.x += Mathf.Sin(step * 0.5f) * 0.02f;
                int i = 0; while (i < keys.Length - 2 && k > keys[i + 1].t) i++;
                float f = Ease(Mathf.Clamp01((k - keys[i].t) / (keys[i + 1].t - keys[i].t)));
                yaw = Mathf.Lerp(keys[i].yaw, keys[i + 1].yaw, f); pitch = Mathf.Lerp(keys[i].pitch, keys[i + 1].pitch, f);
                Vector3 look = p + Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward * 10f;
                if (cop && k > 0.44f && k < 0.66f)                                                   // eyes on the robocop
                    look = Vector3.Lerp(look, cop.position + Vector3.up * 2.2f, Mathf.Sin(Mathf.Clamp01((k - 0.44f) / 0.22f) * Mathf.PI) * 0.9f);
                if (holoOwner && k > 0.7f)                                                          // eyes on the stranger and her ID
                    look = Vector3.Lerp(look, holoOwner.position + Vector3.up * 1.5f, Ease(Mathf.Clamp01((k - 0.7f) / 0.1f)) * 0.85f);
                return (p, look, 62f);
            }, k =>
            {
                if (holo) holo.on = Mathf.Clamp01((k - 0.68f) / 0.06f) * Mathf.Clamp01((0.98f - k) / 0.05f);
            });
            if (holo) holo.on = 0f;
            if (done) { Finish(); yield break; }
            Letterbox(1f);
            yield return Cut(0.3f);

            // 5. THE FOOD STORE, BEFORE ------------------------------------------ full shelves, people shopping in daylight
            SetMode(Look.StoreFull);
            Vector3 Sf = storeFull ? storeFull.position : Vector3.zero;
            Caption("Shops full of food from every corner of the world.", 3.2f);
            yield return Shot(6f, k =>
            {
                float e = Ease(k);
                Vector3 p = Sf + new Vector3(Mathf.Lerp(-9f, -3.4f, e), Mathf.Lerp(3.2f, 1.75f, e), Mathf.Lerp(-13f, -5.2f, e));
                return (p, Sf + new Vector3(0f, 1.3f, 0.3f), Mathf.Lerp(44f, 38f, e));
            });
            if (done) { Finish(); yield break; }

            // 6. THE SAME STORE, AFTER ------------------------------------------- the same framing: dark and empty
            flash.color = Color.black;
            SetMode(Look.Store);
            Vector3 St = storeSet ? storeSet.position : Vector3.zero;
            yield return new WaitForSeconds(0.5f);
            flash.color = Color.clear;
            Caption("Then Earth began to run out of everything.", 3f);
            StartCoroutine(Later(4.4f, () => Caption("Food.   Crops.   Metal.   Water.", 2.8f)));
            yield return Shot(8.5f, k =>
            {
                float e = Ease(k);
                Vector3 p = St + new Vector3(Mathf.Lerp(-3.4f, -2.6f, e), 1.75f, Mathf.Lerp(-5.2f, -4.2f, e));
                return (p, St + new Vector3(0f, 1.3f, 0.3f), Mathf.Lerp(38f, 34f, e));
            });
            if (done) { Finish(); yield break; }
            yield return Cut(0.35f);

            // 7. THE LAUNCH PAD AT DUSK -------------------------------------- crane down as the crew walks out
            SetMode(Look.Dusk);
            foreach (var w in crew) if (w) w.speed = 1.15f;
            Caption("Five people.  One ship.  One mission: find humanity a new home.", 3.8f);
            Vector3 P = pad.position;
            yield return Shot(8.5f, k =>
            {
                Vector3 from = P + new Vector3(-62f, 34f, -70f), to = P + new Vector3(-42f, 3.2f, -44f);
                Vector3 look = Vector3.Lerp(P + new Vector3(0f, 18f, 0f), crew[Mathf.Min(2, crew.Length - 1)].transform.position + Vector3.up * 1.4f, Ease(k));
                return (Vector3.Lerp(from, to, Ease(k)), look, Mathf.Lerp(42f, 34f, k));
            });
            if (done) { Finish(); yield break; }
            yield return Cut(0.2f);

            // 8. CLOSE ON THE HELMET ---------------------------------------- dolly alongside the pilot, long lens
            var hero = crew[0].transform;
            Caption("Tony Holfield, commander.   Sade Nalton, medic.   Luke Winston, engineer.   And you.", 4.6f);
            yield return Shot(6.5f, k =>
            {
                Vector3 head = hero.position + Vector3.up * 1.68f;
                Vector3 side2 = hero.right * 1.55f + hero.forward * Mathf.Lerp(1.6f, 0.9f, k) + Vector3.up * 0.05f;
                return (head + side2, head + hero.forward * 0.25f, 24f);
            });
            if (done) { Finish(); yield break; }
            yield return Cut(0.25f);

            // 9. BOARDING ---------------------------------------------------- wide on the ship as the crew reaches the gantry; then it's yours
            Vector3 lift = P + new Vector3(-13f, 0f, -3.6f);
            var order = new System.Collections.Generic.List<SuitWalker>(crew);
            order.RemoveAll(w => w == null);
            order.Sort((a, b) => Vector3.Distance(a.transform.position, lift).CompareTo(Vector3.Distance(b.transform.position, lift)));
            for (int i = 0; i < order.Count; i++)                                                        // (the cut hides the jump)
            {
                var w = order[i]; Vector3 fw = Flat(lift - w.transform.position).normalized;
                Vector3 np = lift - fw * (2.6f + i * 2.4f); np.y = w.transform.position.y;
                w.transform.SetPositionAndRotation(np, Quaternion.LookRotation(fw));
            }
            yield return Shot(6f, k =>
            {
                Vector3 camPos = P + new Vector3(-52f, 3f, -60f) + new Vector3(4f, 1.5f, 6f) * Ease(k);
                Vector3 look = Vector3.Lerp(crew[0].transform.position + Vector3.up * 2f, P + Vector3.up * 16f, Ease(k));
                return (camPos, look, Mathf.Lerp(30f, 34f, k));
            }, k =>
            {
                foreach (var w in crew)                                                                  // into the gantry lift, one by one
                    if (w && w.gameObject.activeSelf && Vector3.Distance(Flat(w.transform.position), Flat(lift)) < 0.8f) w.gameObject.SetActive(false);
            });
            if (done) { Finish(); yield break; }
            yield return Fade(x => x, 1.2f, a => flash.color = new Color(0, 0, 0, a));
            Finish();
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        IEnumerator Later(float t, Action a)
        {
            yield return new WaitForSeconds(t);
            if (!done) a();
        }

        IEnumerator Cut(float black)
        {
            flash.color = Color.black;
            yield return new WaitForSeconds(black);
            StartCoroutine(Fade(x => 1f - x, 0.5f, a => flash.color = new Color(0, 0, 0, a)));
        }

        IEnumerator TitleRun(string s, float delay, float hold)
        {
            yield return new WaitForSeconds(delay);
            title.text = s;
            yield return Fade(x => x, 1.2f, a => title.color = new Color(1, 1, 1, a));
            yield return new WaitForSeconds(hold);
            yield return Fade(x => 1f - x, 1.2f, a => title.color = new Color(1, 1, 1, a));
        }

        void Update()
        {
            var kb = Keyboard.current;
            bool held = kb != null && (kb.spaceKey.isPressed || kb.enterKey.isPressed || kb.escapeKey.isPressed);
            skipHold = held ? skipHold + Time.deltaTime : Mathf.Max(0f, skipHold - Time.deltaTime * 2f);
            skipHint.text = skipHold > 0.05f ? "skipping...  " + Mathf.RoundToInt(Mathf.Clamp01(skipHold / 1f) * 100f) + "%" : "hold SPACE to skip";
            if (skipHold > 1f && !done) { done = true; StopAllCoroutines(); Finish(); }
        }

        void Finish()
        {
            if (Running == false && done) return;
            done = true;
            Running = false;
            flash.color = Color.black;
            SceneManager.LoadScene("LaunchPad");
        }
    }
}
