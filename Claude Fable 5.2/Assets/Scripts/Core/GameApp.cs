using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    /// <summary>
    /// Application root, created by code before the (empty) main scene loads: nothing has to be set up in the editor.
    /// Owns the match (World) and the top-level state machine (menu, loading, playing, ended). Everything visual lives
    /// in GameView and is skipped in headless runs (-batchmode -nographics), where only the simulation runs (W-62).
    /// </summary>
    public sealed class GameApp : MonoBehaviour
    {
        public enum State { Menu, Loading, Playing, Ended }

        public static GameApp Instance { get; private set; }
        public State state = State.Menu;
        // Runtime-only references: nothing of this component is meant to be serialized by Unity.
        [NonSerialized] public World world;
        [NonSerialized] public GameView view;
        [NonSerialized] public CommandLine args;
        public bool headless;
        [NonSerialized] public MapGenerator generator;          // non-null while the map is being generated
        [NonSerialized] public MenuBackdrop backdrop;           // the battle behind the main menu (null without graphics)
        [NonSerialized] public Config.MapPreset currentPreset;
        public int currentSeed;
        public bool automation;                 // a scripted run (self-test / benchmark / acceptance) drives the game
        public bool inputLocked;                // scripted runs that must not be disturbed by the mouse
        public float realTime;                  // seconds of rendered time since start (drives every animation that is not simulation)
        public float fixedFrameDt;              // > 0: every frame advances by exactly this much (screenshot mode), otherwise real time
        public float frameDt;                   // time step of the current frame
        public int exitCode;
        bool pauseMenu, lastAi = true, quitting;

        /// <summary>True while the world on screen is only the living background of the main menu.</summary>
        public bool BackdropActive { get { return backdrop != null && backdrop.active; } }

        /// <summary>The simulation does not advance while the pause menu is open or no match is running.</summary>
        public bool SimHalted { get { return pauseMenu || (state != State.Playing && !BackdropActive); } }

        /// <summary>
        /// The editor may enter play mode without reloading the scripts (Enter Play Mode Options): static state of the
        /// previous session is cleared here so that every session starts the same way.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            World.Current = null;
            Log.ResetCounters();
            Benchmark.ResetState();
            CursorKit.ResetState();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("GameApp");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<GameApp>();
        }

        void Awake()
        {
            Log.Install();
            args = CommandLine.Parse();
            headless = Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 1;                 // VSync is ON by default (common rules 5.7)
            Application.targetFrameRate = headless ? 120 : -1;
            Log.Info("War Strategy starting. headless=" + headless + " gfx=" + SystemInfo.graphicsDeviceType + " " + Screen.width + "x" + Screen.height +
                     " cpu=" + SystemInfo.processorCount + " threads, burst=" + Unity.Burst.BurstCompiler.IsEnabled);
            Quality.Set(Config.PresetByName(args.quality));
            if (!headless)
            {
                ApplyDisplayDefaults();
                view = new GameView(this);
                backdrop = new MenuBackdrop(this);
            }
        }

        /// <summary>Without explicit -screen-* arguments the game always starts as a borderless full-screen window.</summary>
        void ApplyDisplayDefaults()
        {
            foreach (string a in Environment.GetCommandLineArgs())
            {
                string k = a.ToLowerInvariant();
                if (k.StartsWith("-screen-") || k == "-popupwindow" || k == "-window-mode") return;
            }
#if !UNITY_EDITOR
            Resolution r = Screen.currentResolution;
            Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow);
#endif
        }

        void Start()
        {
            automation = args.selfTest || args.benchmark || args.acceptance || args.shots != null || args.playProbe;
            inputLocked = args.selfTest || args.benchmark || args.shots != null || args.playProbe;
            if (args.shots != null) StartCoroutine(ShotMode.Run(this));
            else if (args.playProbe) StartCoroutine(PlayProbe.Run(this));
            else if (args.selfTest) { if (view != null) view.menus.Show(State.Loading); StartCoroutine(SelfTestRunner.RunInPlayer(this)); }
            else if (args.benchmark) StartCoroutine(Benchmark.Run(this, true));
            else if (args.acceptance) StartCoroutine(AcceptanceRun.Run(this));
            else if (args.map != 0 || headless) StartMatch(Config.MapById(args.map == 0 ? 5 : args.map), args.aiGiven ? args.aiOn : true);
            else if (backdrop != null) StartCoroutine(backdrop.Load());
        }

        public int SeedFor(Config.MapPreset preset) { return args.seedGiven ? args.seed : preset.seed; }

        public void StartMatch(Config.MapPreset preset, bool aiOn)
        {
            if (state == State.Loading) return;
            StartCoroutine(LoadMatch(preset, aiOn));
        }

        /// <summary>Generates the map (with a loading screen) and creates the match.</summary>
        public IEnumerator LoadMatch(Config.MapPreset preset, bool aiOn)
        {
            state = State.Loading;
            if (view != null) { view.menus.Show(State.Loading); view.menus.SetLoading(0f, "Starting"); }
            while (backdrop != null && backdrop.loading) yield return null;       // let the menu background finish, then drop it
            UnloadMatch();
            yield return null;
            currentPreset = preset;
            currentSeed = SeedFor(preset);
            lastAi = aiOn;
            generator = new MapGenerator();
            IEnumerator gen = generator.Generate(preset, currentSeed);
            while (gen.MoveNext())
            {
                if (view != null) view.menus.SetLoading(generator.Progress * 0.7f, generator.Stage);
                yield return null;
            }
            if (view != null) view.menus.SetLoading(0.75f, "Building navigation");
            yield return null;
            world = new World(generator.Result, aiOn);
            World.Current = world;
            generator = null;
            if (view != null)
            {
                view.menus.SetLoading(0.9f, "Preparing the battlefield");
                yield return null;
                view.OnMatchLoaded(world);
            }
            pauseMenu = false;
            state = State.Playing;
            if (view != null) view.menus.Show(State.Playing);
            Log.Info("Match started on " + preset.name + " (seed " + currentSeed + "), enemy AI " + (aiOn ? "ON" : "OFF"));
        }

        public void UnloadMatch()
        {
            if (backdrop != null) backdrop.Stop();
            if (view != null) view.OnMatchUnloaded();
            if (world != null) { world.Dispose(); world = null; }
            World.Current = null;
            pauseMenu = false;
        }

        public void Restart()
        {
            if (currentPreset != null) StartMatch(currentPreset, lastAi);
        }

        public void ToMainMenu()
        {
            UnloadMatch();
            state = State.Menu;
            if (view != null) view.menus.Show(State.Menu);
            if (backdrop != null && !automation) StartCoroutine(backdrop.Load());
            Log.Info("Back in the main menu");
        }

        public void SetPauseMenu(bool open)
        {
            if (state != State.Playing) return;
            pauseMenu = open;
            if (view != null) view.menus.SetPause(open);
        }

        public void RunBenchmark()
        {
            if (Benchmark.Running) return;
            Log.Info("Test panel: benchmark started");
            inputLocked = true;
            StartCoroutine(BenchmarkThenUnlock());
        }

        IEnumerator BenchmarkThenUnlock()
        {
            yield return StartCoroutine(Benchmark.Run(this, false));
            inputLocked = false;
        }

        void Update()
        {
            float dt = fixedFrameDt > 0f ? fixedFrameDt : Time.unscaledDeltaTime;
            frameDt = dt;
            realTime += dt;
            if (view != null) view.BeforeSim(dt);
            if (world != null && state == State.Playing)
            {
                world.BeginFrame();
                if (!pauseMenu) world.Advance(dt);
                if (world.winner >= 0)
                {
                    // W-15: the match is decided -> Victory / Defeat screen with the statistics.
                    state = State.Ended;
                    if (view != null) { view.menus.ShowEnd(world); view.menus.Show(State.Ended); }
                }
            }
            else if (world != null && BackdropActive)
            {
                // the battle behind the main menu
                world.BeginFrame();
                world.Advance(dt);
                backdrop.Update(dt);
            }
            else if (world != null) world.BeginFrame();
            if (view != null) view.AfterSim(dt);
            if (args.autoQuit > 0f && Time.realtimeSinceStartup >= args.autoQuit) Quit(exitCode);
        }

        void LateUpdate()
        {
            if (view != null) view.Render(frameDt);
        }

        /// <summary>Clean shutdown with an exit code (used by -selftest and -benchmark).</summary>
        public void Quit(int code)
        {
            if (quitting) return;
            quitting = true;
            exitCode = code;
            Log.Summary();
            UnloadMatch();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(code);
#endif
        }

        void OnDestroy()
        {
            if (view != null) { view.Dispose(); view = null; }
            if (world != null) { world.Dispose(); world = null; }
        }
    }
}
