using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>
    /// The little bit of screen text the game keeps: a short "E  ..." prompt when something can be used,
    /// and a black fade for moving between the cabin, the outside and the rover.
    /// </summary>
    public class Hud : MonoBehaviour
    {
        static Hud inst;
        static Hud I
        {
            get
            {
                if (inst == null)
                {
                    var go = new GameObject("HUD");
                    DontDestroyOnLoad(go);
                    inst = go.AddComponent<Hud>();
                    inst.Build();
                }
                return inst;
            }
        }

        Text prompt, flash, mission;
        float flashT;
        Image fade;
        string want;
        int wantFrame = -1;
        public static bool Fading => inst != null && inst.fading;
        bool fading;

        void Build()
        {
            var cgo = new GameObject("Canvas");
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var pgo = new GameObject("Prompt");
            pgo.transform.SetParent(cgo.transform, false);
            var rt = pgo.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.3f);
            rt.sizeDelta = new Vector2(900, 60);
            prompt = pgo.AddComponent<Text>();
            prompt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            prompt.fontSize = 26;
            prompt.alignment = TextAnchor.MiddleCenter;
            prompt.color = new Color(0.92f, 0.96f, 1f, 0.9f);
            prompt.raycastTarget = false;
            var sh = pgo.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.7f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);

            var lgo = Instantiate(pgo, cgo.transform);
            lgo.name = "Status";
            var lrt = lgo.GetComponent<RectTransform>();
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.22f);
            flash = lgo.GetComponent<Text>();
            flash.fontSize = 20;
            flash.color = new Color(1f, 0.85f, 0.45f, 0.9f);

            var mgo = Instantiate(pgo, cgo.transform);
            mgo.name = "Mission";
            var mrt = mgo.GetComponent<RectTransform>();
            mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(0f, 1f);
            mrt.anchoredPosition = new Vector2(28f, -22f);
            mrt.sizeDelta = new Vector2(1300, 40);
            mission = mgo.GetComponent<Text>();
            mission.fontSize = 21;
            mission.alignment = TextAnchor.UpperLeft;
            mission.color = new Color(0.75f, 0.92f, 1f, 0.92f);
            mission.text = "";

            var fgo = new GameObject("Fade");
            fgo.transform.SetParent(cgo.transform, false);
            var frt = fgo.AddComponent<RectTransform>();
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.offsetMin = frt.offsetMax = Vector2.zero;
            fade = fgo.AddComponent<Image>();
            fade.color = new Color(0, 0, 0, 0);
            fade.raycastTarget = false;
        }

        /// <summary>A short status line for a moment (switches toggled from the pilot seat).</summary>
        public static void Flash(string text, float seconds = 1.8f) { I.flash.text = text; I.flashT = seconds; }

        /// <summary>The current mission line at the top left (null hides it).</summary>
        public static void Mission(string text)
        {
            if (inst == null && text == null) return;
            I.mission.text = text ?? "";
        }

        /// <summary>Show a prompt this frame (call every frame while it applies).</summary>
        public static void Prompt(string text)
        {
            var h = I;
            h.want = text;
            h.wantFrame = Time.frameCount;
        }

        /// <summary>Fade to black, run the action, fade back in.</summary>
        public static void FadeThen(Action action, float hold = 0.15f)
        {
            if (I.fading) return;
            I.StartCoroutine(I.DoFade(action, hold));
        }

        IEnumerator DoFade(Action action, float hold)
        {
            fading = true;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / 0.28f) { fade.color = new Color(0, 0, 0, t); yield return null; }
            fade.color = Color.black;
            try { action?.Invoke(); }
            catch (Exception e) { Debug.LogException(e); }
            yield return new WaitForSecondsRealtime(hold);
            for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / 0.4f) { fade.color = new Color(0, 0, 0, t); yield return null; }
            fade.color = new Color(0, 0, 0, 0);
            fading = false;
        }

        void LateUpdate()
        {
            bool show = wantFrame >= Time.frameCount - 1 && !fading;
            prompt.text = show ? want : "";
            if (flashT > 0f) { flashT -= Time.unscaledDeltaTime; if (flashT <= 0f) flash.text = ""; }
        }
    }
}
