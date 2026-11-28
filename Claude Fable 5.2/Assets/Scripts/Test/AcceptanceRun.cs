using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace WarStrategy
{
    /// <summary>
    /// Scripted run of the acceptance scenario (specification section 14) for unattended verification:
    /// `WarStrategy.exe -acceptance N`. It drives the real game through injected mouse / keyboard events (the same
    /// devices the player uses, so UI hit-testing, selection and hotkeys are exercised for real), takes screenshots
    /// with the F12 path and prints "[ACCEPT] PASS/FAIL" lines. The scenario is split into parts that each stay
    /// below the 120 s limit for test runs on this PC.
    /// </summary>
    public static partial class AcceptanceRun
    {
        static GameApp app;
        static Mouse mouse;
        static Keyboard keyboard;
        static Vector2 mousePos = new Vector2(400f, 400f);
        static int passed, failed;

        static void Report(string step, bool ok, string details)
        {
            if (ok) passed++; else failed++;
            Log.Info("[ACCEPT] " + (ok ? "PASS " : "FAIL ") + step + " : " + details);
        }

        // ------------------------------------------------------------------ input injection

        static void SetupDevices()
        {
            // The scripted devices replace the physical ones so that a moving real mouse cannot disturb the run.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            foreach (InputDevice d in InputSystem.devices.ToArray())
                if (d is Mouse || d is Keyboard) InputSystem.DisableDevice(d);
            mouse = InputSystem.AddDevice<Mouse>("ScriptMouse");
            keyboard = InputSystem.AddDevice<Keyboard>("ScriptKeyboard");
            mouse.MakeCurrent();
            keyboard.MakeCurrent();
            // A new device reports the position (0, 0), which is the screen corner: park the cursor in the middle
            // so that edge scrolling does not move the camera before the script starts.
            mousePos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            SendMouse(false, false);
        }

        /// <summary>Camera helper: looks at the middle of the given points from a distance that shows all of them.</summary>
        static IEnumerator Frame(float distance, params float2[] points)
        {
            float2 mid = float2.zero;
            foreach (float2 p in points) mid += p;
            app.view.rig.FocusOn(mid / points.Length);
            app.view.rig.targetDistance = distance;
            yield return Seconds(0.9f);
        }

        static void SendMouse(bool left, bool right, float scroll = 0f)
        {
            var s = new MouseState { position = mousePos, scroll = new Vector2(0f, scroll) };
            s = s.WithButton(MouseButton.Left, left).WithButton(MouseButton.Right, right);
            InputSystem.QueueStateEvent(mouse, s);
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static IEnumerator Seconds(float t) { float end = Time.unscaledTime + t; while (Time.unscaledTime < end) yield return null; }

        static IEnumerator MoveMouse(Vector2 p)
        {
            mousePos = p;
            SendMouse(false, false);
            yield return Frames(3);
        }

        static IEnumerator Click(Vector2 p, bool rightButton = false)
        {
            yield return MoveMouse(p);
            SendMouse(!rightButton, rightButton);
            yield return Frames(2);
            SendMouse(false, false);
            yield return Frames(3);
        }

        static IEnumerator Drag(Vector2 a, Vector2 b)
        {
            yield return MoveMouse(a);
            SendMouse(true, false);
            yield return Frames(2);
            for (int k = 1; k <= 6; k++) { mousePos = Vector2.Lerp(a, b, k / 6f); SendMouse(true, false); yield return Frames(1); }
            yield return Frames(2);
            SendMouse(false, false);
            yield return Frames(3);
        }

        /// <summary>Drag with the middle button held; the mouse delta is part of the injected state (the camera reads it).</summary>
        static IEnumerator DragMiddle(Vector2 a, Vector2 b)
        {
            yield return MoveMouse(a);
            for (int k = 1; k <= 8; k++)
            {
                Vector2 p = Vector2.Lerp(a, b, k / 8f);
                var s = new MouseState { position = p, delta = p - mousePos }.WithButton(MouseButton.Middle, true);
                mousePos = p;
                InputSystem.QueueStateEvent(mouse, s);
                yield return Frames(1);
            }
            SendMouse(false, false);
            yield return Frames(3);
        }

        static IEnumerator Scroll(float notches)
        {
            SendMouse(false, false, notches);
            yield return Frames(1);
            SendMouse(false, false, 0f);
            yield return Frames(1);
        }

        static IEnumerator Tap(Key key, Key modifier = Key.None)
        {
            if (modifier != Key.None)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(modifier));
                yield return Frames(1);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(modifier, key));
            }
            else InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return Frames(2);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Frames(3);
        }

        static IEnumerator Hold(Key key, float seconds)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return Seconds(seconds);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Frames(2);
        }

        /// <summary>Screen position of a world point (pixels).</summary>
        static Vector2 ScreenOf(float2 p, float lift = 0f)
        {
            World w = app.world;
            Vector3 s = app.view.cam.WorldToScreenPoint(new Vector3(p.x, math.max(w.map.Height(p), 0f) + lift, p.y));
            return new Vector2(s.x, s.y);
        }

        static Vector2 ScreenOfUnit(int unit)
        {
            UnitStore u = app.world.units;
            Vector3 s = app.view.cam.WorldToScreenPoint(new Vector3(u.pos[unit].x, u.height[unit] + Config.Units[u.type[unit]].radius * 0.4f, u.pos[unit].y));
            return new Vector2(s.x, s.y);
        }

        /// <summary>Screen position of the centre of a UI element.</summary>
        static Vector2 ScreenOf(Component ui)
        {
            var rt = (RectTransform)ui.transform;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            return (corners[0] + corners[2]) * 0.5f;
        }

        static IEnumerator Shot(string label)
        {
            yield return Frames(2);
            app.view.Screenshot();
            Log.Info("[ACCEPT] screenshot: " + label);
            yield return Frames(3);
        }

        static IEnumerator WaitGame(float gameSeconds, float realLimit)
        {
            World w = app.world;
            float until = w.Time + gameSeconds, limit = Time.unscaledTime + realLimit;
            while (w.Time < until && Time.unscaledTime < limit && app.state == GameApp.State.Playing) yield return null;
        }

        // ------------------------------------------------------------------ entry

        public static IEnumerator Run(GameApp application)
        {
            app = application;
            if (app.view == null) { Log.Info("[ACCEPT] needs graphics"); app.Quit(1); yield break; }
            SetupDevices();
            int part = 1;
            string[] a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < a.Length; i++) if (a[i].ToLowerInvariant() == "-acceptance") int.TryParse(a[i + 1], out part);
            Log.Info("[ACCEPT] part " + part + " starting at " + Screen.width + "x" + Screen.height);
            switch (part)
            {
                case 1: yield return Part1(); break;
                case 2: yield return Part2(); break;
                case 3: yield return Part3(); break;
                case 4: yield return Part4(); break;
                case 5: yield return Part5(); break;
                default: yield return Part1(); break;
            }
            Log.Info("[ACCEPT] part " + part + " finished: " + passed + " passed, " + failed + " failed");
            app.Quit(failed == 0 ? 0 : 1);
        }
    }
}
