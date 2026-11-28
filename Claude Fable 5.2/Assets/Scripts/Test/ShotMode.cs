using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace WarStrategy
{
    /// <summary>
    /// Reproducible screenshot mode for comparing the look of the game between versions:
    ///   WarStrategy.exe -shots NAME [-shotonly 3,5]
    /// sets up the same eleven views every time (one map, one seed, fixed 60 Hz time steps, synchronous paths),
    /// renders them off screen at Config.ShotWidth x ShotHeight and writes
    /// &lt;working folder&gt;\Screenshots\NAME\NN_view.png. The window itself may be small: the camera renders into
    /// a texture, and the UI goes through a stacked UI camera so that it is laid out and rasterised for the capture
    /// resolution (and is not touched by the post-processing of the world camera).
    /// </summary>
    public static partial class ShotMode
    {
        const int UiLayer = 5;
        static GameApp app;
        static GameView view;
        static World w;
        static RenderTexture target;
        static Texture2D readback;
        static Camera uiCamera;
        static string folder;
        static HashSet<int> only;
        static int captured;

        public static IEnumerator Run(GameApp application)
        {
            app = application;
            view = app.view;
            if (view == null) { Log.Info("[SHOTS] needs graphics"); app.Quit(1); yield break; }
            folder = Path.Combine(Paths.WorkingFolder, "Screenshots", app.args.shots);
            Directory.CreateDirectory(folder);
            only = null;
            if (!string.IsNullOrEmpty(app.args.shotOnly))
            {
                only = new HashSet<int>();
                foreach (string part in app.args.shotOnly.Split(','))
                {
                    int n;
                    if (int.TryParse(part, out n)) only.Add(n);
                }
            }
            app.fixedFrameDt = 1f / Config.ShotFrameRate;
            SetupTarget();
            Log.Info("[SHOTS] capturing to " + folder + " at " + Config.ShotWidth + "x" + Config.ShotHeight);

            yield return Frames(30);
            if (Wanted(1))
            {
                // the main menu over its living background: load it and let the battle develop for a few seconds
                yield return app.StartCoroutine(app.backdrop.Load());
                yield return Seconds(8f);
                yield return Capture(1, "main_menu");
            }

            yield return app.LoadMatch(Config.Map10, false);
            w = app.world;
            w.syncPaths = true;                 // paths are computed in the frame of the order: same result every run
            w.victoryEnabled = false;
            w.economy.Grant(Types.Player, 20000);
            yield return Views();
            if (only != null) yield return Extras();        // close-ups 12 .. 17, only on request

            Log.Info("[SHOTS] finished: " + captured + " screenshots in " + folder);
            app.Quit(0);
        }

        static bool Wanted(int index) { return only == null || only.Contains(index); }

        /// <summary>The world camera renders into the capture texture; the canvases move to a stacked UI camera.</summary>
        static void SetupTarget()
        {
            target = new RenderTexture(Config.ShotWidth, Config.ShotHeight, 24, RenderTextureFormat.ARGB32) { name = "ShotTarget" };
            target.Create();
            readback = new Texture2D(Config.ShotWidth, Config.ShotHeight, TextureFormat.RGB24, false);
            Camera cam = view.cam;
            cam.targetTexture = target;
            cam.cullingMask &= ~(1 << UiLayer);

            var go = new GameObject("ShotUiCamera");
            Object.DontDestroyOnLoad(go);
            go.transform.position = new Vector3(0f, -9000f, 0f);
            uiCamera = go.AddComponent<Camera>();
            uiCamera.orthographic = true;
            uiCamera.cullingMask = 1 << UiLayer;
            uiCamera.nearClipPlane = 0.1f; uiCamera.farClipPlane = 100f;
            UniversalAdditionalCameraData data = uiCamera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Overlay;
            data.renderPostProcessing = false;
            cam.GetUniversalAdditionalCameraData().cameraStack.Add(uiCamera);
            ApplyUiCamera();
        }

        /// <summary>Canvases (and anything created in them since the last call) are drawn by the UI camera only.</summary>
        static void ApplyUiCamera()
        {
            foreach (Canvas canvas in new[] { view.hud.canvas, view.menus.canvas })
            {
                if (canvas.renderMode != RenderMode.ScreenSpaceCamera)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = uiCamera;
                    canvas.planeDistance = 10f;
                }
                SetLayer(canvas.transform);
            }
        }

        static void SetLayer(Transform t)
        {
            t.gameObject.layer = UiLayer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i));
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        /// <summary>Game seconds at the fixed capture frame rate (every frame is rendered, so effects evolve normally).</summary>
        static IEnumerator Seconds(float s) { return Frames(Mathf.CeilToInt(s * Config.ShotFrameRate)); }

        static IEnumerator Capture(int index, string name)
        {
            ApplyUiCamera();
            yield return Frames(3);
            yield return new WaitForEndOfFrame();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            RenderTexture.active = previous;
            string path = Path.Combine(folder, index.ToString("00") + "_" + name + ".png");
            File.WriteAllBytes(path, readback.EncodeToPNG());
            captured++;
            Log.Info("[SHOTS] " + index.ToString("00") + "_" + name + ".png");
            yield return null;
        }

        // ------------------------------------------------------------------ helpers of the views

        static float YawDeg(float2 dir) { return math.degrees(math.atan2(dir.x, dir.y)); }
        static float2 Turn(float2 v, float degrees)
        {
            float a = math.radians(degrees), s = math.sin(a), c = math.cos(a);
            return new float2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        static void Spawn(UnitType type, int faction, float2 at, int count, List<int> into, float2 facing)
        {
            TestContext.SpawnBlob(w, type, faction, at, count, into, math.atan2(facing.y, facing.x));
        }

        static void ClearField()
        {
            w.ClearUnits(3, false, false);
            view.effects.Clear();
            view.selection.Clear();
        }

        static void Ui(bool on)
        {
            view.uiVisible = on;
            view.hud.SetVisible(on);
        }

        static void Look(float2 at, float distance, float yawDegrees) { view.rig.SetView(at, distance, yawDegrees); }
    }
}
