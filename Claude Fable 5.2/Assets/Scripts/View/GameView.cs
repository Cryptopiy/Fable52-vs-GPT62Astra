using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarStrategy
{
    /// <summary>
    /// Everything visual and interactive, created by code (no scene setup): camera, sun, sky, post-processing,
    /// renderers, input controllers and the UI. Exists only when the game runs with graphics; GameApp calls
    /// BeforeSim / AfterSim / Render once per frame so that input, simulation and drawing happen in a fixed order.
    /// </summary>
    public sealed class GameView
    {
        public readonly GameApp app;
        public World world;
        public readonly Camera cam;
        public readonly CameraRig rig;
        public readonly Look look;

        public TerrainRenderer terrain;
        public DecorRenderer decor;
        public UnitRenderer units;
        public WorldMarkers markers;
        public readonly EffectsSystem effects = new EffectsSystem();
        public readonly PlayerKnowledge knowledge = new PlayerKnowledge();
        public readonly SpriteBatch spriteGround, spriteSmoke, spriteAdd, spriteOverlay;

        public Selection selection;
        public PlayerController controller;
        public SpawnTool spawnTool;

        public readonly Hud hud;
        public readonly Menus menus;
        public readonly DebugOverlay overlay;
        public readonly TestPanel testPanel;
        public readonly PerfMonitor perf = new PerfMonitor();
        public readonly IconStudio icons;
        public readonly ScatterRenderer scatter;
        public bool uiVisible = true;
        public float lastPrepMs;
        int frame;
        static readonly int IdTime = Shader.PropertyToID("_WSTime");

        public GameView(GameApp app)
        {
            this.app = app;
            RenderAssets.Load();
            ProcTextures.Build();
            UnitMeshes.Build();
            WorldMeshes.Build();
            DecorMeshes.Build();
            scatter = new ScatterRenderer();

            // ---- camera, sun, sky
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            Object.DontDestroyOnLoad(camGo);
            cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = Config.CameraFov;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowMSAA = true;
            cam.allowHDR = true;
            camGo.AddComponent<AudioListener>();
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            rig = new CameraRig(cam);

            // sun, ambient, sky, haze and the post-processing volume: the whole art direction (V-01 .. V-04)
            look = new Look();

            // ---- UI
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            Object.DontDestroyOnLoad(es);
            es.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            UiKit.Init();
            icons = new IconStudio();
            UiKit.portraits = icons.atlas;
            hud = new Hud(this);
            overlay = new DebugOverlay(this, hud.canvas.transform);
            testPanel = new TestPanel(this, hud.canvas.transform);
            menus = new Menus(app);
            hud.SetVisible(false);

            spriteGround = new SpriteBatch(RenderAssets.spriteGround, 72000, true);
            spriteSmoke = new SpriteBatch(RenderAssets.spriteSmoke, 18000);
            spriteAdd = new SpriteBatch(RenderAssets.spriteAdd, 24000);
            spriteOverlay = new SpriteBatch(RenderAssets.spriteOverlay, 112000);
        }

        public void OnMatchLoaded(World w)
        {
            world = w;
            w.viewConsumesEvents = true;
            terrain = new TerrainRenderer(w.map, w.fog);
            decor = new DecorRenderer(w.map);
            units = new UnitRenderer(w);
            markers = new WorldMarkers(w);
            selection = new Selection(w);
            spawnTool = new SpawnTool(w);
            controller = new PlayerController(this);
            effects.Clear();
            knowledge.ghosts.Clear();
            rig.Attach(w.map, w.map.starts[Types.Player]);
            uiVisible = true;
            hud.SetVisible(true);
            testPanel.OnMatchChanged();
        }

        public void OnMatchUnloaded()
        {
            if (world == null) return;
            if (terrain != null) terrain.Dispose();
            if (decor != null) decor.Dispose();
            if (units != null) units.Dispose();
            if (selection != null) selection.Dispose();
            terrain = null; decor = null; units = null; markers = null; selection = null; controller = null; spawnTool = null;
            world = null;
            hud.SetVisible(false);
        }

        /// <summary>W-58: the enemy AI switch (F3 and the test panel check box).</summary>
        public void SetAi(bool on)
        {
            if (world == null) return;
            world.SetAiEnabled(on);
            testPanel.Sync();
            hud.ShowMessage("ENEMY AI: " + (on ? "ON" : "OFF"));
        }

        public void Screenshot()
        {
            string path = Path.Combine(Paths.ScreenshotFolder, "screenshot_" + Paths.Stamp() + "_" + frame + ".png");
            ScreenCapture.CaptureScreenshot(path);
            Log.Info("Screenshot saved: " + path);
        }

        /// <summary>Input for this frame (before the simulation advances).</summary>
        public void BeforeSim(float dt)
        {
            frame++;
            menus.MenuKeys();
            if (GameInput.Down(Key.F12)) Screenshot();
            if (world == null) return;
            if (app.BackdropActive)
            {
                // the main menu's background match: nobody plays it, the camera is flown by MenuBackdrop
                rig.inputEnabled = false;
                if (!rig.freeMode) rig.SetFree(true);
                return;
            }
            bool typing = GameInput.Typing;
            if (GameInput.Down(Key.F1)) overlay.Toggle();
            if (GameInput.Down(Key.F2)) testPanel.Toggle();
            if (GameInput.Down(Key.F3)) SetAi(!world.aiEnabled);
            if (GameInput.Down(Key.F8))
            {
                // Hides the whole HUD, health bars, rings and cursors; menus stay (the game cannot go on without them).
                uiVisible = !uiVisible;
                hud.SetVisible(uiVisible);
                Log.Info("UI " + (uiVisible ? "shown" : "hidden") + " (F8)");
            }
            bool playing = app.state == GameApp.State.Playing;
            if (GameInput.Down(Key.Escape) && playing && !typing)
            {
                if (menus.PauseOpen) app.SetPauseMenu(false);
                else if (!controller.CancelMode()) app.SetPauseMenu(true);
            }
            bool active = playing && !menus.PauseOpen && !app.inputLocked;
            rig.inputEnabled = active;
            if (active) controller.Update(dt);
            rig.Update(dt, GameInput.OverUi);
        }

        /// <summary>After the simulation: effects, fog memory and UI texts.</summary>
        public void AfterSim(float dt)
        {
            if (world == null) return;
            spawnTool.Update();
            effects.Consume(world);
            world.ClearFrameEvents();
            effects.Update(SimDelta(dt), world, cam.transform.position, dt);
            rig.shake = app.automation ? 0f : effects.shake;
            if (frame % 6 == 0) knowledge.Update(world);
            hud.Update(dt);
            overlay.Update(dt);
            testPanel.Update(dt);
            perf.Sample(dt, world.perf, lastPrepMs);
        }

        /// <summary>Grass tufts around the point in the middle of the screen (close zoom, High preset).</summary>
        void DrawScatter()
        {
            Transform t = cam.transform;
            Vector3 f = t.forward, p = t.position;
            if (f.y > -0.08f) { scatter.drawn = 0; return; }
            float ground = Mathf.Max(world.map.Height(new Unity.Mathematics.float2(p.x, p.z)), 0f);
            float along = Mathf.Min((p.y - ground) / -f.y, 400f);
            Vector3 hit = p + f * along;
            scatter.Draw(new Unity.Mathematics.float2(hit.x, hit.z), along);
        }

        /// <summary>Game time that passes in a frame of `dt` real seconds (0 while paused): drives all visual animation.</summary>
        float SimDelta(float dt) { return world.paused || app.SimHalted ? 0f : dt * world.gameSpeed; }

        /// <summary>Submits all draws of the frame. Everything world-related goes through instanced calls.</summary>
        public void Render(float dt)
        {
            icons.Tick();
            Shader.SetGlobalFloat(IdTime, app.realTime);
            if (world == null) return;
            long t0 = Stopwatch.GetTimestamp();
            RenderStats.BeginFrame();
            units.clock = app.realTime;
            terrain.UpdateFog(dt, world.paused ? 0.25f : world.gameSpeed);
            look.Update(rig.HeightAboveGround, rig.distance);
            bool shadows = look.shadows;

            terrain.Draw(cam);
            decor.Draw(cam, shadows);
            DrawScatter();
            spriteGround.Clear(); spriteSmoke.Clear(); spriteAdd.Clear(); spriteOverlay.Clear();
            effects.EmitDecals(spriteGround);
            markers.Emit(spriteGround, spriteOverlay, this, dt, uiVisible);
            units.Draw(cam, shadows, uiVisible, SimDelta(dt), effects, knowledge, spriteGround, spriteOverlay);
            effects.Emit(world, spriteAdd, spriteSmoke, spriteGround, SimDelta(dt), world.Interpolation);
            spriteGround.Draw(); spriteSmoke.Draw(); spriteAdd.Draw(); spriteOverlay.Draw();
            lastPrepMs = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
        }

        public void Dispose()
        {
            OnMatchUnloaded();
            spriteGround.Dispose(); spriteSmoke.Dispose(); spriteAdd.Dispose(); spriteOverlay.Dispose();
            effects.Dispose();
            icons.Dispose();
            scatter.Dispose();
            perf.Dispose();
        }
    }
}
