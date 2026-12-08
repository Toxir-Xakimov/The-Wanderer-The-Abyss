using UnityEngine;

namespace Wanderer
{
    /// <summary>A scratched stone left somewhere hard to reach. Walk up to it to read what someone wrote.</summary>
    public class SecretNote : MonoBehaviour
    {
        [TextArea] public string text;
        public float radius = 4f;
        Renderer glyph; float seen;

        void Awake() { var g = transform.Find("Glyph"); if (g != null) glyph = g.GetComponent<Renderer>(); }

        void Update()
        {
            var a = AstronautController.Current;
            if (a == null || !a.isActiveAndEnabled || GameMenu.Blocked) return;
            Vector3 d = a.transform.position - transform.position;
            bool near = d.sqrMagnitude < radius * radius;
            if (near)
            {
                Hud.Prompt("“" + text + "”");
                GameState.taken.Add("note:" + GameState.WorldTag(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name) + ":" + Mathf.RoundToInt(transform.position.x) + "," + Mathf.RoundToInt(transform.position.z));
            }
            seen = Mathf.MoveTowards(seen, near ? 1f : 0f, Time.deltaTime * 2f);
            if (glyph != null)
            {
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_EmissionColor", Color.Lerp(new Color(0.2f, 0.6f, 0.9f), new Color(0.6f, 1.6f, 2.4f), seen) * (0.8f + 0.2f * Mathf.Sin(Time.time * 2f)));
                glyph.SetPropertyBlock(mpb);
            }
        }
    }
}
