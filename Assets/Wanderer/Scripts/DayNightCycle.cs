using UnityEngine;
using UnityEngine.InputSystem;

namespace Wanderer
{
    /// <summary>
    /// Moves the sun across the sky, drives sunrise/sunset colours, night with moonlight and stars,
    /// and darkens everything when the camera is inside a cave.
    /// N held = fast-forward time.
    /// </summary>
    [ExecuteAlways]
    public class DayNightCycle : MonoBehaviour
    {
        [Range(0f, 1f)] public float timeOfDay = 0.33f;   // 0.25 sunrise, 0.5 noon, 0.75 sunset
        public float dayLengthMinutes = 20f;
        public float fastForward = 60f;
        public float sunAzimuth = -38f;

        public Light sun;
        public Light moon;
        public Material sky;
        public Material stars;
        public Transform starDome;

        [Header("Day")]
        public Color sunNoon = new Color(1f, 0.87f, 0.72f);
        public Color sunLow = new Color(1f, 0.46f, 0.2f);
        public float sunIntensity = 2.1f;
        public Color skyDay = new Color(0.52f, 0.56f, 0.66f);
        public Color horizonDay = new Color(0.66f, 0.54f, 0.44f);
        public Color groundDay = new Color(0.36f, 0.26f, 0.18f);
        public Color fogDay = new Color(0.78f, 0.64f, 0.52f);
        public Color fogSunset = new Color(0.85f, 0.45f, 0.28f);
        public Color zenithDay = new Color(0.25f, 0.4f, 0.7f);
        public Color belowDay = new Color(0.3f, 0.3f, 0.3f);
        [Header("Night")]
        public Color skyNight = new Color(0.018f, 0.024f, 0.05f);
        public Color horizonNight = new Color(0.02f, 0.022f, 0.04f);
        public Color fogNight = new Color(0.025f, 0.028f, 0.045f);

        float caveDark;
        public float spaceAltitude = 1760f;
        public float fogDensity = 0.00085f;
        public bool starsAlways;                 // Umbra: a dark world under a permanent starry sky

        void Start()
        {
            if (Application.isPlaying && GameState.timeOfDay >= 0f) timeOfDay = GameState.timeOfDay;
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        void Update()
        {
            if (Application.isPlaying)
            {
                float speed = 1f;
                var kb = Keyboard.current;
                if (kb != null && kb.nKey.isPressed) speed = fastForward;
                timeOfDay = Mathf.Repeat(timeOfDay + Time.deltaTime * speed / (dayLengthMinutes * 60f), 1f);
                GameState.timeOfDay = timeOfDay;
            }

            var cam = Camera.main;
            float targetDark = cam != null ? CaveZone.Darkness(cam.transform.position) : 0f;
            caveDark = Application.isPlaying ? Mathf.MoveTowards(caveDark, targetDark, Time.deltaTime * 0.8f) : targetDark;
            Apply();
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (starDome != null && cam != null) starDome.position = cam.transform.position;
        }

        void Apply()
        {
            float h = Mathf.Sin((timeOfDay - 0.25f) * Mathf.PI * 2f);      // sun height, -1..1
            float day = Smooth(-0.1f, 0.25f, h);
            float low = 1f - Smooth(0.02f, 0.35f, h);                        // sunrise / sunset warmth
            float sunset = Smooth(-0.12f, 0.03f, h) * (1f - Smooth(0.05f, 0.3f, h));
            float lit = 1f - caveDark * 0.97f;
            var camNow = Camera.main;
            float high = camNow != null ? Smooth(500f, spaceAltitude, camNow.transform.position.y) : 0f;   // the sky goes black as the air thins

            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(timeOfDay * 360f - 90f, sunAzimuth, 0f);
                float i = sunIntensity * Smooth(-0.03f, 0.12f, h);
                sun.intensity = i;
                sun.color = Color.Lerp(sunNoon, sunLow, low);
                sun.enabled = i > 0.005f;
            }
            if (moon != null)
            {
                moon.transform.rotation = Quaternion.Euler(timeOfDay * 360f + 90f - 20f, sunAzimuth + 150f, 0f);
                float mi = 0.6f * (1f - Smooth(-0.15f, 0.05f, h));
                moon.intensity = mi;
                moon.enabled = mi > 0.005f;
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            Color warm = new Color(1f, 0.7f, 0.5f);
            // nights are dark but readable: a moonlit blue you can walk around in
            const float NightLift = 3.6f;
            RenderSettings.ambientSkyColor = Color.Lerp(skyNight * NightLift, skyDay, day) * lit;
            RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(horizonNight * NightLift, horizonDay, day), horizonDay * warm * 1.2f, sunset * 0.6f) * lit;
            RenderSettings.ambientGroundColor = Color.Lerp(horizonNight * 0.5f * NightLift, groundDay, day) * lit;
            RenderSettings.reflectionIntensity = Mathf.Lerp(0.08f, 1f, day) * lit;

            Color fog = Color.Lerp(fogNight, fogDay, day);
            fog = Color.Lerp(fog, fogSunset, sunset * 0.7f);
            RenderSettings.fogColor = Color.Lerp(fog, new Color(0.008f, 0.007f, 0.007f), caveDark);
            RenderSettings.fogDensity = Mathf.Lerp(fogDensity, 0.012f, caveDark) * (1f - 0.6f * high);

            if (sky != null)
            {
                if (sky.HasProperty("_Zenith"))
                {
                    // the original's gradient sky: day colours fade to deep night, warm band at sunrise / sunset
                    float space = 1f - 0.92f * high;
                    sky.SetColor("_Zenith", Color.Lerp(skyNight * 0.6f, zenithDay, day) * space * lit);
                    sky.SetColor("_Horizon", Color.Lerp(horizonNight, horizonDay, day) * Mathf.Lerp(1f, 0.25f, high) * lit);
                    sky.SetColor("_Ground", Color.Lerp(horizonNight * 0.5f, Color.Lerp(belowDay, fog, 0.5f), day) * lit);
                    sky.SetFloat("_SunsetK", sunset);
                    sky.SetColor("_SunColor", Color.Lerp(sunNoon, sunLow, low) * (sun != null && sun.enabled ? 1f : 0f));
                    if (sun != null) sky.SetVector("_SunDir", -sun.transform.forward);
                    sky.SetFloat("_Exposure", 1f);
                }
                else
                {
                    sky.SetFloat("_Exposure", Mathf.Lerp(0.04f, 1.15f, day) * (1f - 0.88f * high));
                    sky.SetColor("_GroundColor", fog * 0.9f);
                }
            }
            float starK = starsAlways ? 1f : Mathf.Max(1f - Smooth(-0.18f, 0.06f, h), high * 0.9f);
            if (stars != null) stars.SetFloat("_Fade", starK * (1f - caveDark));
        }
    }
}
