using Unity.Mathematics;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace WarStrategy
{
    /// <summary>
    /// Null-safe access to keyboard and mouse through the Input System package (headless runs have no devices).
    /// Scripted runs inject events into the same devices, so everything downstream is exercised exactly like real input.
    /// </summary>
    public static class GameInput
    {
        public static Keyboard Kb { get { return Keyboard.current; } }
        public static Mouse Ms { get { return Mouse.current; } }

        public static bool Down(Key k) { Keyboard kb = Keyboard.current; return kb != null && kb[k].wasPressedThisFrame; }
        public static bool Up(Key k) { Keyboard kb = Keyboard.current; return kb != null && kb[k].wasReleasedThisFrame; }
        public static bool Held(Key k) { Keyboard kb = Keyboard.current; return kb != null && kb[k].isPressed; }
        public static bool Shift { get { return Held(Key.LeftShift) || Held(Key.RightShift); } }
        public static bool Ctrl { get { return Held(Key.LeftCtrl) || Held(Key.RightCtrl); } }

        public static Vector2 MousePos { get { Mouse m = Mouse.current; return m != null ? m.position.ReadValue() : new Vector2(-1f, -1f); } }
        /// <summary>Wheel movement in notches (some platforms report 120 units per notch, others 1).</summary>
        public static float Scroll
        {
            get
            {
                Mouse m = Mouse.current;
                float v = m != null ? m.scroll.ReadValue().y : 0f;
                return math.abs(v) >= 20f ? v / 120f : v;
            }
        }
        public static Vector2 MouseDelta { get { Mouse m = Mouse.current; return m != null ? m.delta.ReadValue() : Vector2.zero; } }

        public static bool LeftDown { get { Mouse m = Mouse.current; return m != null && m.leftButton.wasPressedThisFrame; } }
        public static bool LeftUp { get { Mouse m = Mouse.current; return m != null && m.leftButton.wasReleasedThisFrame; } }
        public static bool LeftHeld { get { Mouse m = Mouse.current; return m != null && m.leftButton.isPressed; } }
        public static bool RightDown { get { Mouse m = Mouse.current; return m != null && m.rightButton.wasPressedThisFrame; } }
        public static bool MiddleHeld { get { Mouse m = Mouse.current; return m != null && m.middleButton.isPressed; } }

        public static bool MouseInWindow
        {
            get
            {
                Vector2 p = MousePos;
                return p.x >= 0f && p.y >= 0f && p.x <= Screen.width && p.y <= Screen.height;
            }
        }

        /// <summary>True while the pointer is over a UI element: world clicks are then ignored (W-57).</summary>
        public static bool OverUi
        {
            get { EventSystem es = EventSystem.current; return es != null && es.IsPointerOverGameObject(); }
        }

        /// <summary>True while a text field has the keyboard focus: hotkeys must not fire while typing numbers.</summary>
        public static bool Typing
        {
            get
            {
                EventSystem es = EventSystem.current;
                if (es == null || es.currentSelectedGameObject == null) return false;
                return es.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>() != null;
            }
        }

        static readonly Key[] digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
        public static Key DigitKey(int oneToNine) { return digits[oneToNine - 1]; }

        /// <summary>Ray from the camera through a screen position.</summary>
        public static Ray ScreenRay(Camera cam, Vector2 screen) { return cam.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f)); }

        /// <summary>
        /// Where a ray hits the terrain (or the water surface): marches along the ray in steps that shrink with the
        /// height above ground, then refines by bisection. Works from any zoom, 5 m to 20 km.
        /// </summary>
        public static bool GroundPoint(MapData map, Ray ray, out float3 hit)
        {
            float3 o = ray.origin, d = ray.direction;
            hit = o;
            if (d.y >= -1e-4f && o.y > 400f) return false;
            float t = 0f, prev = 0f;
            for (int i = 0; i < 400; i++)
            {
                float3 p = o + d * t;
                float ground = math.max(map.Height(p.xz), Config.WaterLevel);
                float above = p.y - ground;
                if (above <= 0f)
                {
                    float lo = prev, hi = t;
                    for (int k = 0; k < 16; k++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        float3 q = o + d * mid;
                        if (q.y - math.max(map.Height(q.xz), Config.WaterLevel) > 0f) lo = mid; else hi = mid;
                    }
                    hit = o + d * hi;
                    hit.y = math.max(map.Height(hit.xz), Config.WaterLevel);
                    return map.InMap(hit.xz);
                }
                prev = t;
                t += math.max(above * 0.5f, 0.5f);
                if (t > 60000f) break;
            }
            return false;
        }
    }
}
