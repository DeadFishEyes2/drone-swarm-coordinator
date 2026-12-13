using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Patr.Viewer
{
    /// <summary>Small helpers to build a uGUI interface from code (no prefabs or assets needed).</summary>
    public static class UiKit
    {
        public const int UiLayer = 5;

        public static readonly Color CBg = new Color(0.055f, 0.063f, 0.078f, 0.88f);
        public static readonly Color CBg2 = new Color(0.10f, 0.115f, 0.14f, 0.92f);
        public static readonly Color CLine = new Color(1f, 1f, 1f, 0.08f);
        public static readonly Color CText = new Color(0.90f, 0.92f, 0.94f);
        public static readonly Color CDim = new Color(0.58f, 0.62f, 0.68f);
        public static readonly Color CAccent = new Color(0.27f, 0.72f, 1f);
        public static readonly Color CGood = new Color(0.36f, 0.86f, 0.45f);
        public static readonly Color CWarn = new Color(1f, 0.72f, 0.18f);
        public static readonly Color CBad = new Color(1f, 0.32f, 0.27f);
        public static readonly Color CButton = new Color(0.16f, 0.18f, 0.22f, 1f);
        public static readonly Color CButtonOn = new Color(0.18f, 0.45f, 0.70f, 1f);

        static Font font;
        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        public static string Hex(Color c) { return ColorUtility.ToHtmlStringRGB(c); }

        public static RectTransform Rect(Transform parent, string name)
        {
            GameObject g = new GameObject(name, typeof(RectTransform));
            g.layer = UiLayer;
            g.transform.SetParent(parent, false);
            return (RectTransform)g.transform;
        }

        /// <summary>Anchors (0..1 of the parent) plus pixel offsets of the lower-left and upper-right corners.</summary>
        public static RectTransform Place(RectTransform rt, float ax0, float ay0, float ax1, float ay1, float x0, float y0, float x1, float y1)
        {
            rt.anchorMin = new Vector2(ax0, ay0);
            rt.anchorMax = new Vector2(ax1, ay1);
            rt.offsetMin = new Vector2(x0, y0);
            rt.offsetMax = new Vector2(x1, y1);
            return rt;
        }

        /// <summary>Fixed-size rectangle positioned from the parent's top-left corner (y grows downwards).</summary>
        public static RectTransform TopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        public static Image Panel(Transform parent, string name, Color c)
        {
            RectTransform rt = Rect(parent, name);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = c.a > 0.01f;
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color c, TextAnchor align = TextAnchor.UpperLeft, FontStyle style = FontStyle.Normal)
        {
            RectTransform rt = Rect(parent, "Text");
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.fontSize = size;
            t.color = c;
            t.alignment = align;
            t.fontStyle = style;
            t.text = text;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        public sealed class Btn
        {
            public Button Button;
            public Image Image;
            public Text Label;
            bool on;
            public bool On
            {
                get { return on; }
                set { on = value; Image.color = value ? CButtonOn : CButton; }
            }
        }

        public static Btn MakeButton(Transform parent, string label, Action onClick, int size = 13)
        {
            Btn b = new Btn();
            b.Image = Panel(parent, "Button " + label, CButton);
            b.Image.raycastTarget = true;
            b.Button = b.Image.gameObject.AddComponent<Button>();
            ColorBlock cb = b.Button.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.25f, 1.25f, 1.3f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.85f);
            cb.colorMultiplier = 1.4f;
            b.Button.colors = cb;
            b.Button.targetGraphic = b.Image;
            if (onClick != null) b.Button.onClick.AddListener(new UnityAction(onClick));
            b.Label = Label(b.Image.transform, label, size, CText, TextAnchor.MiddleCenter);
            Place(b.Label.rectTransform, 0, 0, 1, 1, 2, 0, -2, 0);
            return b;
        }

        /// <summary>Thin rectangle outline made of four images (for boxes on camera images).</summary>
        public sealed class Outline
        {
            public RectTransform Root;
            readonly Image[] sides = new Image[4];
            public Outline(Transform parent, Color c, float thickness)
            {
                Root = Rect(parent, "Outline");
                Root.anchorMin = Root.anchorMax = new Vector2(0f, 1f);
                Root.pivot = new Vector2(0f, 1f);
                for (int i = 0; i < 4; i++)
                {
                    sides[i] = Panel(Root, "side", c);
                    sides[i].raycastTarget = false;
                }
                Place(sides[0].rectTransform, 0, 1, 1, 1, 0, -thickness, 0, 0);
                Place(sides[1].rectTransform, 0, 0, 1, 0, 0, 0, 0, thickness);
                Place(sides[2].rectTransform, 0, 0, 0, 1, 0, 0, thickness, 0);
                Place(sides[3].rectTransform, 1, 0, 1, 1, -thickness, 0, 0, 0);
            }
            public void Set(float x, float y, float w, float h, Color c)
            {
                Root.anchoredPosition = new Vector2(x, -y);
                Root.sizeDelta = new Vector2(Mathf.Max(1f, w), Mathf.Max(1f, h));
                for (int i = 0; i < 4; i++) sides[i].color = c;
                if (!Root.gameObject.activeSelf) Root.gameObject.SetActive(true);
            }
            public void Hide() { if (Root.gameObject.activeSelf) Root.gameObject.SetActive(false); }
        }

        /// <summary>Vertical scroll area; returns the content RectTransform (top-anchored, height set by the caller).</summary>
        public static RectTransform Scroll(Transform parent, string name, out ScrollRect scroll)
        {
            Image view = Panel(parent, name, new Color(0, 0, 0, 0.001f));
            view.raycastTarget = true;
            view.gameObject.AddComponent<RectMask2D>();
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            RectTransform content = Rect(view.transform, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = new Vector2(0f, -100f);
            content.offsetMax = Vector2.zero;
            scroll.viewport = (RectTransform)view.transform;
            scroll.content = content;
            return content;
        }

        public static void SetHeight(RectTransform content, float h)
        {
            content.sizeDelta = new Vector2(content.sizeDelta.x, h);
        }

        // ------------------------------------------------------------------ generated shapes (map icons)

        static Sprite dot, ring, ringSmall, arrow, cross, diamond, square;
        /// <summary>Ring with a thick line, for small rings (a thin ring would vanish when scaled down).</summary>
        public static Sprite RingSmall { get { return ringSmall != null ? ringSmall : (ringSmall = Shape(64, (x, y) => Mathf.Clamp01(1f - Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.86f) * 9f))); } }
        public static Sprite Dot { get { return dot != null ? dot : (dot = Shape(64, (x, y) => Mathf.Clamp01((1f - Mathf.Sqrt(x * x + y * y)) * 20f))); } }
        public static Sprite Ring { get { return ring != null ? ring : (ring = Shape(512, (x, y) => Mathf.Clamp01(1f - Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.985f) * 140f))); } }
        public static Sprite Arrow { get { return arrow != null ? arrow : (arrow = Shape(64, ArrowShape)); } }
        public static Sprite Cross { get { return cross != null ? cross : (cross = Shape(64, (x, y) => Mathf.Clamp01((0.16f - Mathf.Min(Mathf.Abs(x - y), Mathf.Abs(x + y)) / 1.414f) * 30f) * (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) < 0.85f ? 1f : 0f))); } }
        public static Sprite Diamond { get { return diamond != null ? diamond : (diamond = Shape(64, (x, y) => Mathf.Clamp01((0.9f - Mathf.Abs(x) - Mathf.Abs(y)) * 20f))); } }
        public static Sprite Square { get { return square != null ? square : (square = Shape(32, (x, y) => Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) < 0.9f ? 1f : 0f)); } }

        static float ArrowShape(float x, float y)
        {
            // arrowhead pointing up (+y), with a notch at the back
            float inside = (y < 0.9f && y > -0.75f && Mathf.Abs(x) < (0.9f - y) * 0.55f && !(y < -0.25f && Mathf.Abs(x) < (-0.25f - y) * 1.2f)) ? 1f : 0f;
            return inside;
        }

        static Sprite Shape(int n, Func<float, float, float> alpha)
        {
            Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true);
            t.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    // 2x2 supersampling for smooth edges
                    float a = 0f;
                    for (int s = 0; s < 4; s++)
                    {
                        float x = ((i + 0.25f + 0.5f * (s & 1)) / n) * 2f - 1f, y = ((j + 0.25f + 0.5f * (s >> 1)) / n) * 2f - 1f;
                        a += alpha(x, y) * 0.25f;
                    }
                    px[j * n + i] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(a)));
                }
            t.SetPixels32(px);
            t.Apply(true);
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Image Icon(Transform parent, Sprite s, Color c, float size)
        {
            Image img = Panel(parent, "icon", c);
            img.sprite = s;
            img.raycastTarget = false;
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            img.rectTransform.sizeDelta = new Vector2(size, size);
            return img;
        }

        /// <summary>Thin line between two points (in the parent's local space, centre-anchored).</summary>
        public static void SetLine(Image line, Vector2 a, Vector2 b, float width, Color c)
        {
            RectTransform rt = line.rectTransform;
            Vector2 d = b - a;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = a;
            rt.sizeDelta = new Vector2(d.magnitude, width);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            line.color = c;
            if (!line.gameObject.activeSelf) line.gameObject.SetActive(true);
        }
    }

    /// <summary>Forwards pointer events of a UI element (timeline scrubbing, hover, clicks on rows).</summary>
    public sealed class PointerRelay : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Action<PointerEventData> Down, Drag, Click;
        public Action<bool> Hover;
        public bool Inside { get; private set; }

        public void OnPointerDown(PointerEventData e) { if (Down != null) Down(e); }
        public void OnDrag(PointerEventData e) { if (Drag != null) Drag(e); }
        public void OnPointerClick(PointerEventData e) { if (Click != null) Click(e); }
        public void OnPointerEnter(PointerEventData e) { Inside = true; if (Hover != null) Hover(true); }
        public void OnPointerExit(PointerEventData e) { Inside = false; if (Hover != null) Hover(false); }
    }
}
