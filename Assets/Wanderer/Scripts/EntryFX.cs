using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>
    /// Atmospheric entry effects that live across scene changes: a burning plasma glow at the edges of the view,
    /// a haze that thickens to near-white in the upper atmosphere, camera shake and the roar of the air.
    /// The scene switch between space and a planet happens while this haze is at its thickest, so it is never seen.
    /// </summary>
    public class EntryFX : MonoBehaviour
    {
        static EntryFX inst;
        public static EntryFX I
        {
            get
            {
                if (inst == null)
                {
                    var go = new GameObject("Entry FX");
                    inst = go.AddComponent<EntryFX>();
                    DontDestroyOnLoad(go);
                }
                return inst;
            }
        }

        /// <summary>0..1 burn intensity (set every frame by whoever is flying).</summary>
        public static float Plasma;
        /// <summary>0..1 haze opacity target.</summary>
        public static float Haze;
        public static Color HazeColor = new Color(0.85f, 0.75f, 0.65f);
        /// <summary>Camera shake in metres, derived from the plasma.</summary>
        public static float Shake => Mathf.Max(I.plasmaNow * 0.35f, ExtraShake);
        /// <summary>Extra shaking set each frame (the sun's heat, the black hole, asteroid hits).</summary>
        public static float ExtraShake;

        public bool Busy => loading;

        Image hazeImg, plasmaImg;
        AudioSource roar;
        float plasmaNow, hazeNow;
        bool loading;
        float hold;               // keep the haze up for a moment after a scene switch

        void Awake()
        {
            var canvasGo = new GameObject("Overlay");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            canvasGo.AddComponent<CanvasScaler>();

            hazeImg = MakeImage(canvasGo.transform, null);
            plasmaImg = MakeImage(canvasGo.transform, PlasmaTexture());

            roar = gameObject.AddComponent<AudioSource>();
            roar.clip = Resources.Load<AudioClip>("roar");
            roar.loop = true; roar.spatialBlend = 0f; roar.volume = 0f; roar.playOnAwake = false;
            if (roar.clip != null) roar.Play();
        }

        static Image MakeImage(Transform parent, Texture2D tex)
        {
            var go = new GameObject("Layer");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.raycastTarget = false;
            if (tex != null) img.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            img.color = new Color(1f, 1f, 1f, 0f);
            return img;
        }

        // bright at the edges of the screen, strongest along the top and sides, clear in the middle
        static Texture2D PlasmaTexture()
        {
            const int W = 256, H = 144;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (W - 1f) * 2f - 1f, v = y / (H - 1f) * 2f - 1f;
                    float d = Mathf.Sqrt(u * u * 0.8f + v * v);
                    float edge = Mathf.Clamp01((d - 0.45f) / 0.75f);
                    edge = edge * edge * (3f - 2f * edge);
                    float streak = 0.75f + 0.25f * Mathf.PerlinNoise(u * 3f + 7f, Mathf.Atan2(v, u) * 4f);
                    float a = edge * streak;
                    Color c = Color.Lerp(new Color(1f, 0.85f, 0.55f), new Color(1f, 0.35f, 0.08f), edge);
                    c.a = a;
                    px[y * W + x] = c;
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>Switch scene behind a full haze. Call while the haze is already building.</summary>
        public void Transfer(string scene)
        {
            if (loading) return;
            loading = true;
            StartCoroutine(DoTransfer(scene));
        }

        System.Collections.IEnumerator DoTransfer(string scene)
        {
            // bring the haze fully in before switching
            while (hazeNow < 0.97f) { Haze = 1f; yield return null; }
            var op = SceneManager.LoadSceneAsync(scene);
            while (!op.isDone) { Haze = 1f; yield return null; }
            hold = 0.4f;
            loading = false;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (hold > 0f) { hold -= dt; Haze = Mathf.Max(Haze, 1f); }
            plasmaNow = Mathf.MoveTowards(plasmaNow, Mathf.Clamp01(Plasma), dt * 1.5f);
            ExtraShake = Mathf.MoveTowards(ExtraShake, 0f, Time.deltaTime * 2.5f);   // one-off jolts fade out
            hazeNow = Mathf.MoveTowards(hazeNow, Mathf.Clamp01(Haze), dt * (Haze > hazeNow ? 1.6f : 0.55f));

            // the air-to-space switch fades through the deep blue-black of the upper sky, never a bright flash
            var hc = Color.Lerp(HazeColor, new Color(0.02f, 0.03f, 0.06f), 0.78f); hc.a = hazeNow;
            hazeImg.color = hc;
            float flick = 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 9f, 0.3f);
            plasmaImg.color = new Color(1f, 1f, 1f, plasmaNow * flick * 0.55f);
            if (roar != null) { roar.volume = Mathf.Clamp01(plasmaNow * 1.1f + hazeNow * 0.25f); roar.pitch = 0.55f + 0.35f * plasmaNow; }
        }

        /// <summary>Random camera offset for the current frame.</summary>
        public static Vector3 ShakeOffset()
        {
            float s = Shake;
            if (s <= 0.001f) return Vector3.zero;
            float t = Time.time * 23f;
            return new Vector3(Mathf.PerlinNoise(t, 0.1f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, Mathf.PerlinNoise(t, t * 0.3f) - 0.5f) * 2f * s;
        }
    }
}
