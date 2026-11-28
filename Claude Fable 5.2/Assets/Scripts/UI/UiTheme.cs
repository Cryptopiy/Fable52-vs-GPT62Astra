using System;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// The look of the interface (V-17), drawn by code at start-up: rounded 9-slice frames and buttons with a soft
    /// gradient, a rim and a top highlight, inset slots for bars and fields, and the order icons (vector shapes
    /// rasterised from signed distance functions). All sprites are greyscale and get their colour from the Image
    /// that shows them, so one sprite serves normal, active and warning states. Sharp at 2560 x 1440: the textures
    /// are drawn at twice the size they have on a 1080p screen.
    /// </summary>
    public static class UiTheme
    {
        public static Sprite frame, button, slot, pill, check, glow, white, fadeRight;
        public static readonly Sprite[] orderIcons = new Sprite[OrderIconCount];
        public const int OrderIconCount = 12;
        public const int IconMove = 0, IconAttack = 1, IconStop = 2, IconGuard = 3, IconPatrol = 4, IconHold = 5, IconCancel = 6, IconResource = 7,
                         IconClock = 8, IconUnits = 9, IconAi = 10, IconRally = 11;

        // palette of the interface
        public static readonly Color FrameTint = new Color(0.30f, 0.38f, 0.48f, 0.94f);
        public static readonly Color ButtonTint = new Color(0.34f, 0.43f, 0.55f, 1f);
        public static readonly Color Accent = new Color(0.30f, 0.64f, 1.00f, 1f);
        public static readonly Color Gold = new Color(1.00f, 0.80f, 0.36f, 1f);
        public static readonly Color Danger = new Color(1.00f, 0.38f, 0.30f, 1f);
        public static readonly Color Good = new Color(0.42f, 0.92f, 0.50f, 1f);

        public static void Build()
        {
            if (frame != null) return;
            frame = Rounded("UiFrame", 96, 20f, 0.30f, 0.20f, 0.96f, 1.0f, 2.2f, 0.10f, 30);
            button = Rounded("UiButton", 64, 12f, 0.78f, 0.56f, 1.0f, 1.0f, 2.0f, 0.22f, 20);
            slot = Rounded("UiSlot", 48, 9f, 0.10f, 0.16f, 0.90f, 0.55f, 2.0f, 0f, 16);
            pill = Rounded("UiPill", 32, 7f, 1.0f, 0.74f, 1.0f, 1.0f, 0f, 0.25f, 12);
            check = Rounded("UiCheck", 32, 8f, 1.0f, 0.8f, 1.0f, 1.0f, 0f, 0.3f, 12);
            glow = Shape("UiGlow", 64, p => p.magnitude - 0.2f, 0.8f);
            var w = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "UiWhite", hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[16];
            for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
            w.SetPixels32(px); w.Apply(false, true);
            white = Sprite.Create(w, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
            // horizontal fade from opaque (left) to nothing (right): the shade behind the main menu
            var f = new Texture2D(64, 2, TextureFormat.RGBA32, false) { name = "UiFade", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var fp = new Color32[128];
            for (int x = 0; x < 64; x++)
            {
                float a = 1f - x / 63f;
                fp[x] = fp[64 + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            }
            f.SetPixels32(fp); f.Apply(false, true);
            fadeRight = Sprite.Create(f, new Rect(0, 0, 64, 2), new Vector2(0.5f, 0.5f), 100f);

            orderIcons[IconMove] = Shape("IconMove", 96, Move);
            orderIcons[IconAttack] = Shape("IconAttack", 96, Attack);
            orderIcons[IconStop] = Shape("IconStop", 96, p => Octagon(p, 0.66f));
            orderIcons[IconGuard] = Shape("IconGuard", 96, Shield);
            orderIcons[IconPatrol] = Shape("IconPatrol", 96, Patrol);
            orderIcons[IconHold] = Shape("IconHold", 96, Hold);
            orderIcons[IconCancel] = Shape("IconCancel", 96, p => Mathf.Min(Segment(p, new Vector2(-0.55f, -0.55f), new Vector2(0.55f, 0.55f)), Segment(p, new Vector2(-0.55f, 0.55f), new Vector2(0.55f, -0.55f))) - 0.13f);
            orderIcons[IconResource] = Shape("IconResource", 96, Crystal);
            orderIcons[IconClock] = Shape("IconClock", 96, Clock);
            orderIcons[IconUnits] = Shape("IconUnits", 96, Units);
            orderIcons[IconAi] = Shape("IconAi", 96, Chip);
            orderIcons[IconRally] = Shape("IconRally", 96, Flag);
        }

        /// <summary>
        /// Rounded rectangle for 9-slicing: vertical gradient from `top` to `bottom`, a rim of brightness `rim` and
        /// width `rimWidth`, a highlight under the upper edge. Greyscale; alpha carries the shape.
        /// </summary>
        static Sprite Rounded(string name, int size, float radius, float top, float bottom, float fillAlpha, float rim, float rimWidth, float highlight, int border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[size * size];
            float half = size * 0.5f - 1f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f);
                    Vector2 q = new Vector2(Mathf.Abs(p.x) - (half - radius), Mathf.Abs(p.y) - (half - radius));
                    float d = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;      // < 0 inside
                    float cover = Mathf.Clamp01(0.5f - d);
                    float onRim = rimWidth > 0f ? Mathf.Clamp01(d + rimWidth + 0.5f) : 0f;
                    float t = y / (float)(size - 1);
                    float v = Mathf.Lerp(bottom, top, t);
                    // a soft line of light just under the upper rim
                    float fromTop = (half - p.y) - rimWidth;
                    v += highlight * Mathf.Clamp01(1f - Mathf.Abs(fromTop - 1.5f) / 1.5f) * (1f - onRim);
                    v = Mathf.Lerp(v, rim, onRim);
                    float a = cover * Mathf.Lerp(fillAlpha, 1f, onRim);
                    px[y * size + x] = new Color(v, v, v, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 200f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        /// <summary>White shape from a signed distance function over -1 .. 1 (negative = inside), anti-aliased.</summary>
        static Sprite Shape(string name, int size, Func<Vector2, float> sdf, float softness = 0f)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[size * size];
            float texel = 2f / size;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) * texel - 1f, (y + 0.5f) * texel - 1f);
                    float d = sdf(p);
                    float a = softness > 0f ? Mathf.Clamp01(-d / softness) : Mathf.Clamp01(0.5f - d / texel);
                    if (softness > 0f) a *= a;
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        // ---- signed distance helpers
        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude;
        }

        static float Box(Vector2 p, Vector2 half)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x) - half.x, Mathf.Abs(p.y) - half.y);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f);
        }

        static float Octagon(Vector2 p, float r)
        {
            p = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y));
            return Mathf.Max(Mathf.Max(p.x, p.y), (p.x + p.y) * 0.7071f) - r;
        }

        /// <summary>Arrow with a round shaft and a triangular head whose point is at `to`.</summary>
        static float Arrow(Vector2 p, Vector2 from, Vector2 to, float width, float head)
        {
            Vector2 dir = (to - from).normalized, side = new Vector2(-dir.y, dir.x);
            float shaft = Segment(p, from, to - dir * head * 0.8f) - width;
            float along = Vector2.Dot(p - to, dir), across = Mathf.Abs(Vector2.Dot(p - to, side));
            float tip = Mathf.Max(along, Mathf.Max(-along - head, across + along * 0.85f));
            return Mathf.Min(shaft, tip);
        }

        static float Move(Vector2 p) { return Arrow(p, new Vector2(-0.6f, -0.6f), new Vector2(0.66f, 0.66f), 0.12f, 0.62f); }

        static float Attack(Vector2 p)
        {
            float ring = Mathf.Abs(p.magnitude - 0.56f) - 0.09f;
            float cross = Mathf.Min(Box(p, new Vector2(0.9f, 0.07f)), Box(p, new Vector2(0.07f, 0.9f)));
            cross = Mathf.Max(cross, 0.22f - p.magnitude);
            return Mathf.Min(Mathf.Min(ring, cross), p.magnitude - 0.1f);
        }

        static float Shield(Vector2 p)
        {
            float body = Mathf.Max(Box(p - new Vector2(0f, 0.25f), new Vector2(0.56f, 0.5f)), -1f);
            float tip = Mathf.Max(Mathf.Abs(p.x) * 0.95f + (-p.y - 0.25f) * 0.75f - 0.52f, p.y + 0.25f);
            float outer = Mathf.Min(body, tip);
            float inner = Mathf.Min(Box(p - new Vector2(0f, 0.25f), new Vector2(0.36f, 0.32f)), Mathf.Max(Mathf.Abs(p.x) * 0.95f + (-p.y - 0.2f) * 0.75f - 0.3f, p.y + 0.07f));
            return Mathf.Max(outer, -inner);
        }

        static float Patrol(Vector2 p)
        {
            return Mathf.Min(Arrow(p - new Vector2(0f, 0.3f), new Vector2(-0.7f, 0f), new Vector2(0.72f, 0f), 0.1f, 0.42f),
                             Arrow(p + new Vector2(0f, 0.3f), new Vector2(0.7f, 0f), new Vector2(-0.72f, 0f), 0.1f, 0.42f));
        }

        static float Hold(Vector2 p)
        {
            float ring = Mathf.Abs(Octagon(p, 0.72f)) - 0.08f;
            return Mathf.Min(ring, Box(p, new Vector2(0.3f, 0.3f)));
        }

        static float Crystal(Vector2 p)
        {
            float a = Mathf.Abs(p.x) * 1.5f + Mathf.Abs(p.y - 0.05f) - 0.85f;
            float b = Mathf.Abs(p.x - 0.45f) * 1.6f + Mathf.Abs(p.y + 0.3f) - 0.5f;
            float c = Mathf.Abs(p.x + 0.45f) * 1.6f + Mathf.Abs(p.y + 0.35f) - 0.42f;
            return Mathf.Min(a, Mathf.Min(b, c));
        }

        static float Clock(Vector2 p)
        {
            float ring = Mathf.Abs(p.magnitude - 0.68f) - 0.09f;
            float hands = Mathf.Min(Segment(p, Vector2.zero, new Vector2(0f, 0.42f)), Segment(p, Vector2.zero, new Vector2(0.3f, -0.12f))) - 0.07f;
            return Mathf.Min(ring, hands);
        }

        static float Units(Vector2 p)
        {
            float body = Box(p - new Vector2(0f, -0.2f), new Vector2(0.66f, 0.26f)) - 0.06f;
            float turret = Box(p - new Vector2(-0.1f, 0.22f), new Vector2(0.3f, 0.16f)) - 0.05f;
            float gun = Box(p - new Vector2(0.5f, 0.24f), new Vector2(0.4f, 0.055f));
            return Mathf.Min(body, Mathf.Min(turret, gun));
        }

        static float Chip(Vector2 p)
        {
            float body = Box(p, new Vector2(0.46f, 0.46f)) - 0.06f;
            float core = Box(p, new Vector2(0.2f, 0.2f));
            float pins = 10f;
            for (int k = -1; k <= 1; k++)
            {
                pins = Mathf.Min(pins, Box(p - new Vector2(k * 0.3f, 0f), new Vector2(0.05f, 0.8f)));
                pins = Mathf.Min(pins, Box(p - new Vector2(0f, k * 0.3f), new Vector2(0.8f, 0.05f)));
            }
            return Mathf.Max(Mathf.Min(body, pins), -core);
        }

        static float Flag(Vector2 p)
        {
            float pole = Box(p - new Vector2(-0.5f, 0f), new Vector2(0.06f, 0.82f));
            float cloth = Mathf.Max(Box(p - new Vector2(0.05f, 0.42f), new Vector2(0.5f, 0.34f)), (p.x - 0.55f) + Mathf.Abs(p.y - 0.42f) * 0.6f - 0.02f);
            return Mathf.Min(pole, cloth);
        }
    }
}
