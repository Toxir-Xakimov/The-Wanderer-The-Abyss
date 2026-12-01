using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Wanderer
{
    /// <summary>Small helpers to build the menus in code: dark glass panels, buttons, sliders, option rows.</summary>
    public static class UIKit
    {
        public static readonly Color Acc = new Color(0.45f, 0.85f, 1f);
        public static readonly Color Gold = new Color(1f, 0.82f, 0.45f);
        public static readonly Color Txt = new Color(0.88f, 0.92f, 0.98f);
        public static readonly Color Dim = new Color(0.58f, 0.64f, 0.74f);
        public static readonly Color Glass = new Color(0.04f, 0.06f, 0.1f, 0.84f);
        public static readonly Color Btn = new Color(0.12f, 0.15f, 0.22f, 0.92f);
        public static readonly Color BtnHi = new Color(0.2f, 0.27f, 0.38f, 0.96f);
        public static readonly Color BtnOn = new Color(0.2f, 0.45f, 0.62f, 0.96f);

        static Font font;
        public static Font F => font != null ? font : (font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        public static Canvas MakeCanvas(Transform parent, string name, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            var s = go.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920, 1080);
            s.matchWidthOrHeight = 1f;
            go.AddComponent<GraphicRaycaster>();
            return c;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 pos, Vector2 size, Vector2? anchor = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            Vector2 a = anchor ?? new Vector2(0.5f, 0.5f);
            rt.anchorMin = rt.anchorMax = a;
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            return rt;
        }

        public static RectTransform Fill(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image Box(Transform parent, Vector2 pos, Vector2 size, Color c, Vector2? anchor = null)
        {
            var img = Rect(parent, "Box", pos, size, anchor).gameObject.AddComponent<Image>();
            img.color = c;
            return img;
        }

        public static Text Label(Transform parent, string text, Vector2 pos, Vector2 size, int fontSize, Color c,
                                 TextAnchor align = TextAnchor.MiddleCenter, Vector2? anchor = null)
        {
            var t = Rect(parent, "Label", pos, size, anchor).gameObject.AddComponent<Text>();
            t.font = F; t.fontSize = fontSize; t.color = c; t.alignment = align; t.text = text;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        public static Button Button(Transform parent, string text, Vector2 pos, Vector2 size, Action onClick, int fontSize = 22)
        {
            var rt = Rect(parent, "Button " + text, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.white;
            var b = rt.gameObject.AddComponent<Button>();
            var cb = b.colors;
            cb.normalColor = Btn; cb.highlightedColor = BtnHi; cb.selectedColor = Btn; cb.pressedColor = BtnOn; cb.disabledColor = new Color(0.1f, 0.1f, 0.12f, 0.5f);
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            b.targetGraphic = img;
            b.onClick.AddListener(() => { Click(); onClick?.Invoke(); });
            var t = Label(rt, text, Vector2.zero, size, fontSize, Txt);
            t.name = "Text";
            return b;
        }

        /// <summary>First click asks "SURE?", the second one confirms.</summary>
        public static bool SetConfirm(Button b)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t.text == "SURE?") return true;
            t.text = "SURE?";
            return false;
        }

        public static void SetText(Button b, string s) { var t = b.GetComponentInChildren<Text>(); if (t) t.text = s; }

        static AudioSource clicker;
        static void Click()
        {
            var clip = Resources.Load<AudioClip>("pickup");
            if (clip == null) return;
            if (clicker == null)
            {
                var go = new GameObject("UI sound"); UnityEngine.Object.DontDestroyOnLoad(go);
                clicker = go.AddComponent<AudioSource>(); clicker.ignoreListenerPause = true; clicker.spatialBlend = 0f;
            }
            clicker.pitch = 1.6f;
            clicker.PlayOneShot(clip, 0.25f);
        }

        /// <summary>A labelled slider: label on the left, value on the right.</summary>
        public static Slider Slider(Transform parent, string label, Vector2 pos, float min, float max, float value, Func<float, string> fmt, Action<float> onChange)
        {
            var row = Rect(parent, "Slider " + label, pos, new Vector2(820, 44));
            Label(row, label, new Vector2(-250, 0), new Vector2(320, 40), 21, Txt, TextAnchor.MiddleLeft);
            var valText = Label(row, fmt(value), new Vector2(355, 0), new Vector2(110, 40), 20, Dim, TextAnchor.MiddleRight);

            var area = Rect(row, "Track", new Vector2(110, 0), new Vector2(360, 26));
            var bg = Box(area, Vector2.zero, new Vector2(360, 6), new Color(1, 1, 1, 0.12f));
            var fillArea = Fill(area, "Fill Area");
            fillArea.offsetMin = new Vector2(0, 10); fillArea.offsetMax = new Vector2(0, -10);
            var fill = Fill(fillArea, "Fill").gameObject.AddComponent<Image>();
            fill.color = Acc;
            var handleArea = Fill(area, "Handle Area");
            var handle = Rect(handleArea, "Handle", Vector2.zero, new Vector2(22, 22)).gameObject.AddComponent<Image>();
            handle.sprite = Disc(); handle.color = Color.white;

            var s = area.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.minValue = min; s.maxValue = max; s.value = value;
            handle.rectTransform.sizeDelta = new Vector2(26, 0);     // the slider stretches it to the track's height: a 26 px disc
            s.onValueChanged.AddListener(v => { valText.text = fmt(v); onChange(v); });
            return s;
        }

        /// <summary>A row of buttons where one is selected (Quality: Low / Medium / High).</summary>
        public static Action OptionRow<T>(Transform parent, string label, Vector2 pos, (T value, string name)[] options, Func<T> get, Action<T> set, float bw = 110f)
        {
            var row = Rect(parent, "Option " + label, pos, new Vector2(820, 44));
            Label(row, label, new Vector2(-250, 0), new Vector2(320, 40), 21, Txt, TextAnchor.MiddleLeft);
            var buttons = new Button[options.Length];
            Action refresh = () =>
            {
                for (int i = 0; i < options.Length; i++)
                {
                    bool on = Equals(options[i].value, get());
                    var c = buttons[i].colors; c.normalColor = on ? BtnOn : Btn; c.selectedColor = c.normalColor; buttons[i].colors = c;
                }
            };
            for (int i = 0; i < options.Length; i++)
            {
                var opt = options[i];
                buttons[i] = Button(row, opt.name, new Vector2(-70 + bw * 0.5f + i * (bw + 8), 0), new Vector2(bw, 38), () => { set(opt.value); refresh(); }, 18);
            }
            refresh();
            return refresh;
        }

        static Sprite disc;
        public static Sprite Disc()
        {
            if (disc != null) return disc;
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = new Vector2(x - N / 2f + 0.5f, y - N / 2f + 0.5f).magnitude / (N / 2f);
                    px[y * N + x] = new Color(1, 1, 1, Mathf.Clamp01((1f - d) * 20f));
                }
            t.SetPixels(px); t.Apply();
            return disc = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f));
        }
    }
}
