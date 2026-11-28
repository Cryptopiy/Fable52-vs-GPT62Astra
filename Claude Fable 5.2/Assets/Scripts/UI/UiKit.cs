using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarStrategy
{
    /// <summary>Text shown by the shared tooltip while the pointer rests on a UI element (W-53, W-83).</summary>
    public sealed class TooltipSource : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string text;
        public static TooltipSource current;
        public void OnPointerEnter(PointerEventData e) { current = this; }
        public void OnPointerExit(PointerEventData e) { if (current == this) current = null; }
        void OnDisable() { if (current == this) current = null; }
    }

    /// <summary>
    /// Tiny factory for the uGUI interface. Everything is created from code (no prefabs, no image files): frames,
    /// buttons and icons are sprites drawn by UiTheme, portraits come from the IconStudio, all text uses the
    /// engine's built-in font. Positions are given in pixels of the 1920x1080 reference resolution from the
    /// top-left corner of the parent; the CanvasScaler does the rest (W-83, V-17).
    /// </summary>
    public static class UiKit
    {
        public static Font font;
        public static Texture portraits;                 // atlas of the IconStudio (null in the first frames and without graphics)
        /// <summary>Panels of this colour are drawn as themed frames (rounded, with a rim).</summary>
        public static readonly Color PanelColor = new Color(0.06f, 0.08f, 0.11f, 0.86f);
        public static readonly Color ButtonColor = UiTheme.ButtonTint;
        public static readonly Color AccentColor = UiTheme.Accent;
        public static readonly Color TextColor = new Color(0.93f, 0.95f, 0.97f, 1f);
        public static readonly Color DimText = new Color(0.62f, 0.69f, 0.76f, 1f);

        public static void Init()
        {
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            UiTheme.Build();
        }

        static void Themed(Image img, Sprite sprite, Color tint)
        {
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = tint;
        }

        /// <summary>Icon drawn by UiTheme, tinted.</summary>
        public static Image Icon(Transform parent, int icon, float x, float y, float size, Color color)
        {
            RectTransform rt = NewRect("Icon", parent);
            At(rt, x, y, size, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = UiTheme.orderIcons[icon];
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Portrait of a unit or building from the IconStudio atlas.</summary>
        public static RawImage Portrait(Transform parent, UnitType type, float x, float y, float w, float h)
        {
            RectTransform rt = NewRect("Portrait", parent);
            At(rt, x, y, w, h);
            var img = rt.gameObject.AddComponent<RawImage>();
            img.texture = portraits;
            img.uvRect = IconStudio.Uv(type);
            img.raycastTarget = false;
            img.enabled = portraits != null;
            return img;
        }

        /// <summary>Puts an icon above the caption of a button (orders).</summary>
        public static void SetButtonIcon(Button b, int icon, float size)
        {
            Text caption = Caption(b);
            RectTransform rt = (RectTransform)b.transform;
            Image img = Icon(rt, icon, 0f, 0f, size, new Color(0.86f, 0.93f, 1f, 1f));
            Place(img.rectTransform, new Vector2(0.5f, 1f), 0f, -5f, size, size);
            img.transform.SetAsFirstSibling();
            caption.alignment = TextAnchor.LowerCenter;
            Stretch(caption.rectTransform, 2f, 2f, 2f, 4f);
        }

        /// <summary>Puts the portrait of a unit / building on a button; the caption moves to a strip at the bottom.</summary>
        public static RawImage SetButtonPortrait(Button b, UnitType type, bool left = false)
        {
            Text caption = Caption(b);
            RectTransform rt = (RectTransform)b.transform;
            Transform old = rt.Find("Portrait");
            RawImage img = old != null ? old.GetComponent<RawImage>() : Portrait(rt, type, 0f, 0f, 10f, 10f);
            img.uvRect = IconStudio.Uv(type);
            img.texture = portraits;
            img.enabled = portraits != null;
            if (left)
            {
                float s = rt.sizeDelta.y - 4f;
                bool room = rt.sizeDelta.x > s * 1.25f + 40f;          // narrow slots show the portrait only
                Place(img.rectTransform, new Vector2(room ? 0f : 0.5f, 0.5f), room ? 3f : 0f, 0f, s * 1.25f, s);
                caption.alignment = TextAnchor.MiddleLeft;
                Stretch(caption.rectTransform, s * 1.25f + 7f, 1f, 2f, 1f);
                caption.enabled = room;
            }
            else
            {
                img.rectTransform.anchorMin = new Vector2(0f, 0f); img.rectTransform.anchorMax = new Vector2(1f, 1f);
                img.rectTransform.offsetMin = new Vector2(4f, 20f); img.rectTransform.offsetMax = new Vector2(-4f, -3f);
                caption.alignment = TextAnchor.LowerCenter;
                Stretch(caption.rectTransform, 2f, 2f, 2f, 3f);
            }
            img.transform.SetAsFirstSibling();
            return img;
        }

        public static Canvas CreateCanvas(string name, int order)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            UnityEngine.Object.DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>Anchors a rect to one corner / edge of its parent. anchor components are 0, 0.5 or 1.</summary>
        public static void Place(RectTransform rt, Vector2 anchor, float x, float y, float w, float h)
        {
            rt.anchorMin = anchor; rt.anchorMax = anchor; rt.pivot = anchor;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        public static void Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
        }

        public static RectTransform Panel(Transform parent, string name, Color color, bool blocksClicks = true)
        {
            RectTransform rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = blocksClicks;
            if (color == PanelColor) Themed(img, UiTheme.frame, UiTheme.FrameTint);
            return rt;
        }

        /// <summary>Child positioned from the top-left corner of its parent.</summary>
        public static void At(RectTransform rt, float x, float y, float w, float h)
        {
            Place(rt, new Vector2(0f, 1f), x, -y, w, h);
        }

        public static Text Label(Transform parent, string text, int size, TextAnchor align, Color color)
        {
            RectTransform rt = NewRect("Text", parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.alignment = align; t.color = color; t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            if (size >= 17)
            {
                // a soft drop shadow keeps bigger text readable over the bright battlefield
                var shadow = rt.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
                shadow.effectDistance = new Vector2(1f, -1f);
            }
            return t;
        }

        public static Text LabelAt(Transform parent, string text, int size, float x, float y, float w, float h, TextAnchor align = TextAnchor.MiddleLeft)
        {
            Text t = Label(parent, text, size, align, TextColor);
            At(t.rectTransform, x, y, w, h);
            return t;
        }

        /// <summary>Button with a caption; the tooltip names the hotkey when there is one (W-83).</summary>
        public static Button Button(Transform parent, string caption, float x, float y, float w, float h, Action onClick, string tooltip = null, int fontSize = 15)
        {
            RectTransform rt = Panel(parent, "Button_" + caption, ButtonColor);
            At(rt, x, y, w, h);
            Themed(rt.GetComponent<Image>(), UiTheme.button, ButtonColor);
            var b = rt.gameObject.AddComponent<Button>();
            ColorBlock cb = b.colors;
            // The image colour is multiplied by these tints (times 1.5): calm normally, bright under the pointer,
            // blue while pressed, dull and half transparent when disabled.
            cb.colorMultiplier = 1.5f;
            cb.normalColor = new Color(0.56f, 0.56f, 0.56f, 1f); cb.highlightedColor = new Color(0.86f, 0.90f, 0.96f, 1f); cb.pressedColor = new Color(0.40f, 0.62f, 1f, 1f);
            cb.selectedColor = new Color(0.56f, 0.56f, 0.56f, 1f); cb.disabledColor = new Color(0.30f, 0.30f, 0.30f, 0.55f); cb.fadeDuration = 0.07f;
            b.colors = cb;
            b.navigation = new Navigation { mode = Navigation.Mode.None };      // keyboard never "clicks" a focused button
            if (onClick != null) b.onClick.AddListener(() => onClick());
            Text t = Label(rt, caption, fontSize, TextAnchor.MiddleCenter, TextColor);
            Stretch(t.rectTransform, 3f, 2f, 3f, 2f);
            if (!string.IsNullOrEmpty(tooltip)) rt.gameObject.AddComponent<TooltipSource>().text = tooltip;
            return b;
        }

        public static Text Caption(Button b) { return b.GetComponentInChildren<Text>(); }

        public static void SetTooltip(Component c, string text)
        {
            var src = c.GetComponent<TooltipSource>();
            if (src == null) src = c.gameObject.AddComponent<TooltipSource>();
            src.text = text;
        }

        public static Toggle Checkbox(Transform parent, string caption, float x, float y, float w, float h, bool value, Action<bool> onChange, string tooltip = null)
        {
            RectTransform row = NewRect("Toggle_" + caption, parent);
            At(row, x, y, w, h);
            var hit = row.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0.001f);                              // invisible, but catches the click on the whole row
            RectTransform box = Panel(row, "Box", ButtonColor);
            Place(box, new Vector2(0f, 0.5f), 2f, 0f, h - 8f, h - 8f);
            Themed(box.GetComponent<Image>(), UiTheme.slot, new Color(0.55f, 0.68f, 0.85f, 1f));
            RectTransform mark = Panel(box, "Check", AccentColor, false);
            Stretch(mark, 5f, 5f, 5f, 5f);
            Themed(mark.GetComponent<Image>(), UiTheme.check, AccentColor);
            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = box.GetComponent<Image>();
            toggle.graphic = mark.GetComponent<Image>();
            toggle.isOn = value;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onChange != null) toggle.onValueChanged.AddListener(v => onChange(v));
            Text t = Label(row, caption, 15, TextAnchor.MiddleLeft, TextColor);
            Stretch(t.rectTransform, h, 0f, 0f, 0f);
            if (!string.IsNullOrEmpty(tooltip)) row.gameObject.AddComponent<TooltipSource>().text = tooltip;
            return toggle;
        }

        /// <summary>Text field that only accepts digits (count of the spawn tool, W-59).</summary>
        public static InputField NumberField(Transform parent, float x, float y, float w, float h, string value, Action<string> onChange)
        {
            RectTransform rt = Panel(parent, "NumberField", new Color(0.02f, 0.03f, 0.04f, 1f));
            At(rt, x, y, w, h);
            Themed(rt.GetComponent<Image>(), UiTheme.slot, new Color(0.55f, 0.68f, 0.85f, 1f));
            Text t = Label(rt, value, 17, TextAnchor.MiddleCenter, TextColor);
            Stretch(t.rectTransform, 4f, 1f, 4f, 1f);
            t.supportRichText = false;
            var field = rt.gameObject.AddComponent<InputField>();
            field.textComponent = t;
            field.contentType = InputField.ContentType.IntegerNumber;
            field.characterLimit = 5;
            field.text = value;
            field.caretWidth = 2;
            field.customCaretColor = true; field.caretColor = Color.white;
            if (onChange != null) field.onValueChanged.AddListener(v => onChange(v));
            return field;
        }

        /// <summary>Horizontal bar: returns the fill rect; set its anchorMax.x to the fraction.</summary>
        public static RectTransform Bar(Transform parent, float x, float y, float w, float h, Color color)
        {
            RectTransform back = Panel(parent, "Bar", new Color(0f, 0f, 0f, 0.6f), false);
            At(back, x, y, w, h);
            Themed(back.GetComponent<Image>(), UiTheme.slot, new Color(0.5f, 0.6f, 0.75f, 1f));
            RectTransform fill = Panel(back, "Fill", color, false);
            fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0f, 1f); fill.offsetMin = new Vector2(1.5f, 1.5f); fill.offsetMax = new Vector2(-1.5f, -1.5f);
            Themed(fill.GetComponent<Image>(), UiTheme.pill, color);
            return fill;
        }

        public static void SetBar(RectTransform fill, float fraction)
        {
            fill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
            var img = fill.GetComponent<Image>();
            bool show = fraction > 0.012f;
            if (img.enabled != show) img.enabled = show;
        }

        public static string Time(float seconds)
        {
            int s = (int)seconds;
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }
    }
}
