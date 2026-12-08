using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// Makes a world feel alive: gusting wind that slowly changes strength and direction, and what it carries -
    /// sand / snow / ash streaming along the ground, leaves and seeds on green worlds, big soft dust clouds rolling
    /// past, and now and then a dust devil on the dusty worlds. Everything follows the camera; it stops indoors,
    /// in caves and high in the air.
    /// </summary>
    public class WindFX : MonoBehaviour
    {
        public string weather = "ash";         // ash, pollen, ember, snow, spore
        public Color groundTint = new Color(0.9f, 0.75f, 0.6f, 1f);
        public Material soft;                  // alpha-blended soft round particle (tinted per particle)
        public float baseWind = 7f;            // m/s at full gust

        /// <summary>The wind right now (direction * speed), and how gusty it is (0..1).</summary>
        public static Vector3 Wind;
        public static float Gust;

        ParticleSystem drift, carried, puffs;
        ParticleSystem.EmissionModule driftEm, carriedEm, puffEm;
        float driftRate, carriedRate, puffRate;
        Transform rig;
        float devilT = 20f, seed;

        /// <summary>How many specks the quality setting allows. The streaks are thin and fast, so thinning them
        /// out reads as the same wind; high keeps every one.</summary>
        static float Amount => Settings.Quality == "low" ? 0.5f : Settings.Quality == "medium" ? 0.75f : 1f;

        bool Green => weather == "pollen";
        bool Dusty => weather == "ash" || weather == "ember";

        void Start()
        {
            seed = Random.value * 100f;
            rig = new GameObject("Wind").transform;
            if (soft == null) { enabled = false; return; }

            // 1. streaks hugging the ground
            Color streak = weather == "snow" ? new Color(1f, 1f, 1f, 0.45f)
                         : weather == "ember" ? new Color(0.28f, 0.24f, 0.22f, 0.5f)
                         : weather == "spore" ? new Color(0.25f, 0.2f, 0.32f, 0.4f)
                         : Green ? new Color(0.85f, 0.9f, 0.7f, 0.18f)
                         : new Color(groundTint.r, groundTint.g, groundTint.b, 0.35f);
            drift = Make("Ground drift", new Vector3(70f, 0.8f, 70f), 0.5f, 2.5f, 4.5f, Green ? 0.04f : 0.12f, Green ? 0.25f : 0.6f, streak, 3000);
            var dr = drift.GetComponent<ParticleSystemRenderer>();
            dr.renderMode = ParticleSystemRenderMode.Stretch; dr.velocityScale = 0.12f; dr.lengthScale = 2f;
            driftRate = Green ? 150f : weather == "snow" ? 1400f : 900f;
            driftEm = drift.emission;

            // 2. things carried higher on the wind: leaves and seeds, snowflakes, glowing embers, spores
            if (Green)
            {
                carried = Make("Leaves", new Vector3(50f, 10f, 50f), 5f, 6f, 10f, 0.07f, 0.16f, new Color(0.45f, 0.6f, 0.2f, 1f), 600);
                var main = carried.main;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.62f, 0.18f), new Color(0.78f, 0.62f, 0.22f));
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                var rot = carried.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
                carriedRate = 45f;
            }
            else if (weather == "ember")
            {
                carried = Make("Embers", new Vector3(50f, 6f, 50f), 2f, 3f, 6f, 0.04f, 0.1f, new Color(3f, 1.1f, 0.25f, 1f), 600);
                carriedRate = 60f;
            }
            else if (weather == "snow")
            {
                carried = Make("Snowfall", new Vector3(50f, 12f, 50f), 8f, 4f, 7f, 0.05f, 0.12f, new Color(1f, 1f, 1f, 0.9f), 2500);
                carriedRate = 500f;
            }
            else if (weather == "spore")
            {
                carried = Make("Spores", new Vector3(50f, 8f, 50f), 3f, 7f, 11f, 0.06f, 0.14f, new Color(0.45f, 2.4f, 1.9f, 1f), 600);
                carriedRate = 55f;
            }
            if (carried != null) carriedEm = carried.emission;

            // 3. big soft dust clouds rolling past
            Color puff = weather == "snow" ? new Color(1f, 1f, 1f, 0.1f)
                       : Green ? new Color(0.9f, 0.95f, 0.85f, 0.035f)
                       : new Color(groundTint.r, groundTint.g, groundTint.b, weather == "spore" ? 0.05f : 0.08f);
            puffs = Make("Dust clouds", new Vector3(160f, 4f, 160f), 2f, 9f, 13f, 6f, 14f, puff, 120);
            var pm = puffs.main; pm.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            var sz = puffs.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.4f));
            puffRate = 4f;
            puffEm = puffs.emission;
        }

        ParticleSystem Make(string name, Vector3 box, float height, float lifeMin, float lifeMax, float sizeMin, float sizeMax, Color col, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(rig, false);
            go.transform.localPosition = new Vector3(0f, height, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = col;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = box;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            // 2D noise looks the same on small drifting specks and costs far less than the default 3D per particle
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.8f; noise.frequency = 0.3f; noise.scrollSpeed = 0.4f;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = soft;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static void SetVel(ParticleSystem ps, Vector3 w, float spread, float up)
        {
            if (ps == null) return;
            var v = ps.velocityOverLifetime;
            v.x = new ParticleSystem.MinMaxCurve(w.x - spread, w.x + spread);
            v.z = new ParticleSystem.MinMaxCurve(w.z - spread, w.z + spread);
            v.y = new ParticleSystem.MinMaxCurve(up - 0.3f, up + 0.3f);
        }

        void Update()
        {
            float t = Time.time * 0.06f + seed;
            Gust = Mathf.Clamp01(0.25f + 0.85f * Mathf.PerlinNoise(t, 0.3f) * Mathf.PerlinNoise(t * 2.7f, 1.7f) * 1.6f);
            float ang = Mathf.PerlinNoise(t * 0.25f, 5.1f) * 360f * 1.4f;
            Wind = Quaternion.Euler(0f, ang, 0f) * Vector3.forward * baseWind * (0.3f + Gust);

            var cam = Camera.main;
            bool show = cam != null && !AstronautController.indoors && !InteriorController.Inside && !GameMenu.InMenu;
            float ground = 0f, above = 999f;
            var terrain = Terrain.activeTerrain;
            if (show && terrain != null)
            {
                ground = terrain.SampleHeight(cam.transform.position) + terrain.transform.position.y;
                above = cam.transform.position.y - ground;
                if (CaveZone.Darkness(cam.transform.position) > 0.3f) show = false;
            }
            else show = false;

            if (rig != null && show) rig.position = new Vector3(cam.transform.position.x, ground, cam.transform.position.z);
            float near = show ? Mathf.Clamp01(1f - (above - 30f) / 60f) : 0f;      // fades out as you climb
            near *= Amount;
            if (drift != null) { driftEm.rateOverTime = driftRate * Gust * near; SetVel(drift, Wind * (weather == "snow" ? 1.6f : 1.4f), 1.5f, 0.1f); }
            if (carried != null)
            {
                float up = weather == "ember" ? 1.2f : weather == "snow" ? -1.6f : weather == "spore" ? 0.25f : 0.2f;
                carriedEm.rateOverTime = carriedRate * (0.5f + Gust) * near;
                SetVel(carried, Wind * (Green ? 0.8f : weather == "spore" ? 0.25f : 0.6f), 1f, up);
            }
            if (puffs != null) { puffEm.rateOverTime = puffRate * Gust * near; SetVel(puffs, Wind * 0.9f, 0.6f, 0.2f); }

            // a dust devil now and then on the dusty worlds
            if (Dusty && show && near > 0.5f && (devilT -= Time.deltaTime) <= 0f)
            {
                devilT = Random.Range(25f, 55f);
                Vector3 off = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(45f, 110f);
                Vector3 p = cam.transform.position + off;
                p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
                Devil(p);
            }
        }

        void Devil(Vector3 at)
        {
            var go = new GameObject("Dust devil");
            go.transform.position = at;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 14f; main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
            main.startColor = new Color(groundTint.r, groundTint.g, groundTint.b, 0.22f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 700;
            var em = ps.emission; em.rateOverTime = 120f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 1.2f; sh.rotation = new Vector3(-90f, 0f, 0f);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalY = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            vel.radial = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            vel.y = new ParticleSystem.MinMaxCurve(3.5f, 7f);
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);   // every axis in the same (two-constant) mode
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f); vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.2f));
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.6f, 0.7f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = soft; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            go.AddComponent<WindDrifter>();
            Destroy(go, 20f);
        }

        void OnDestroy() { if (rig != null) Destroy(rig.gameObject); }
    }

    /// <summary>Moves a dust devil along with the wind, wandering a little.</summary>
    public class WindDrifter : MonoBehaviour
    {
        void Update()
        {
            var p = transform.position + (WindFX.Wind * 0.7f + new Vector3(Mathf.Sin(Time.time * 0.7f), 0f, Mathf.Cos(Time.time * 0.5f)) * 1.5f) * Time.deltaTime;
            var t = Terrain.activeTerrain;
            if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y;
            transform.position = p;
        }
    }
}
