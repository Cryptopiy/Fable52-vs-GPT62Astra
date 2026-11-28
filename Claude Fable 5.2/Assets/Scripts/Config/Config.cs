using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// The ONE central place for every tunable number of the game (common rules 1.4).
    /// Split over the partial files in Assets/Scripts/Config only to respect the 600-line rule:
    /// Config.cs (simulation, economy, map, navigation, fog, camera, rendering, benchmark), Config.Units.cs (unit and
    /// building stats, damage table), Config.AI.cs (enemy AI).
    /// </summary>
    public static partial class Config
    {
        // ------------------------------------------------------------------ simulation
        public const float SimDt = 0.05f;                 // fixed simulation step: 20 Hz
        public const int MaxTicksPerFrame = 10;           // spiral-of-death guard (8x speed at 60 FPS needs ~3)
        public const float MaxSimMsPerFrame = 45f;        // stop catching up when one frame already spent this much on ticks
        public const int MaxUnitsPerFaction = 25000;      // W-35 hard cap
        public const int MaxBuildingsPerFaction = 60;     // W-39 hard cap
        public static readonly float[] GameSpeeds = { 0.25f, 1f, 2f, 4f, 8f };   // W-60

        // ------------------------------------------------------------------ economy (W-26, W-40, W-41)
        public const int StartResources = 3000;
        public const int BaseBankCapacity = 5000;
        public const int StorageCapacity = 5000;          // each Storage adds this much
        public const float ExtractorIncome = 5f;          // resource per second per Extractor
        public const float MainRobotIncome = 3f;          // small reactor income so a broke faction can always recover (W-73)
        public const float CaptureRadius = 40f;           // W-40
        public const float CaptureTime = 4f;              // W-40
        public const int ProductionQueueMax = 20;         // W-38
        public const float BuildRange = 34f;              // Main Robot must stay this close to the edge of the site
        public const float RallyDefaultDistance = 38f;    // new units walk this far out of the factory
        public const int TestPanelResources = 10000;      // "Add resources" button (W-60)

        // ------------------------------------------------------------------ maps (W-01 .. W-08)
        public const float WaterLevel = 0f;
        public const float MaxSlopeDegrees = 35f;         // W-04
        public const float WaterFractionTarget = 0.27f;   // W-02 requires 20..35 %
        public const float ShipDraft = 2.5f;              // ships need at least this much water under them
        public const float GroundWadeDepth = 0.6f;        // ground units may enter water up to this depth
        public const int NavSectorCells = 32;             // nav cells per sector side
        public const float MaxTerrainHeight = 150f;

        public sealed class MapPreset
        {
            public string name;         // menu label
            public int id;              // -map 5 / -map 10
            public float size;          // metres
            public int navRes;          // nav cells per side (cell = size / navRes = 4.8828 m on both maps)
            public int seed;
            public int trees, rocks, fields;
            public int coastFieldsPerSide;   // fields within 150 m of the sea, per half (W-05: at least 3)
            public int homeFieldsPerSide;    // fields within 800 m of each start (W-06)
            public int lakePairs;            // mirrored inland lakes besides the central one
            public float startInset;         // start distance from both map borders, metres
        }

        public static readonly MapPreset Map5 = new MapPreset
        {
            name = "5 x 5 km", id = 5, size = 5000f, navRes = 1024, seed = 5005, trees = 4400, rocks = 900, fields = 14,
            coastFieldsPerSide = 3, homeFieldsPerSide = 2, lakePairs = 1, startInset = 700f
        };
        public static readonly MapPreset Map10 = new MapPreset
        {
            name = "10 x 10 km", id = 10, size = 10000f, navRes = 2048, seed = 1010, trees = 17600, rocks = 3600, fields = 40,
            coastFieldsPerSide = 5, homeFieldsPerSide = 3, lakePairs = 2, startInset = 1400f
        };
        public static MapPreset MapById(int id) { return id == 10 ? Map10 : Map5; }

        public const float StartFlattenRadius = 280f;     // flat buildable plateau around each start
        public const float StartClearRadius = 230f;       // no trees / rocks this close to a start
        public const float FieldClearRadius = 50f;        // no trees / rocks this close to a field
        public const float FieldCoastMaxDistance = 150f;  // W-05 definition of a "shore field"
        public const float HomeFieldMaxDistance = 800f;   // W-06
        public const float StartCoastMaxDistance = 700f;  // W-06
        public const float FieldMinSpacing = 320f;
        public const int MinPocketCells = 400;            // enclosed passable pockets smaller than this are sealed

        // ------------------------------------------------------------------ fog of war (W-16 .. W-19)
        public const int FogCellsPerNavCell = 2;          // fog cell = 2 nav cells = 9.77 m (W-19: at most 10 m)
        public const int FogUpdateEveryTicks = 2;         // one faction per update -> each faction refreshes at 5 Hz
        // (the look of explored-but-hidden ground is in Config.Graphics.cs: FogExploredLight, FogExploredDesaturation)

        // ------------------------------------------------------------------ movement and navigation
        public const float SeparationStrength = 2.2f;     // soft collision push (W-30)
        public const float ArrivalSlack = 1.2f;           // metres: a unit this close to its slot has arrived
        public const float StuckSeconds = 2.5f;           // no progress for this long near the goal -> settle where we are (W-52)
        public const float SlotSpacingFactor = 2.6f;      // slot distance = unit radius x this
        public const int FlowFieldMaxConcurrentJobs = 3;  // background corridor jobs running at once (W-49, W-55)
        public const int FlowFieldPoolTiles = 49152;      // 1 KB each: shared pool for all active flow fields
        public const int FlowFieldMaxFields = 384;
        public const float WallPenalty = 6f;              // extra path cost next to obstacles keeps units off corners
        public const float LoiterRadius = 55f;            // idle aircraft circle at this radius (W-25)
        public const float GuardFollowDistance = 26f;     // guards keep this distance to their ward
        public const float LeashFactor = 1.6f;            // auto-acquired chases end at acquire range x this from the anchor

        // ------------------------------------------------------------------ combat
        public const float AcquireInterval = 0.5f;        // seconds between target searches of one unit (staggered)
        public const float RetargetInterval = 1.5f;       // units with a valid target look for a better one this often
        public const int AcquireMaxCandidates = 96;       // candidates scored per search (bounded cost at 40 000 units)
        public const float SplashMinFactor = 0.25f;       // splash damage at the edge of the radius (W-23 falloff)
        public const float BombFallTime = 1.6f;           // seconds a bomb needs to reach the ground
        public const float WreckSeconds = 4f;             // W-31: wreck / smoke lifetime (3..5 s)
        public const int MaxProjectiles = 16384;
        public const int MaxEffects = 6144;               // effect events the simulation hands to the view per tick (the particle pools are in Config.Graphics.cs)

        // ------------------------------------------------------------------ camera (W-09 .. W-12)
        public const float CameraFov = 50f;
        public const float CameraMinHeight = 5f;          // W-10: closest zoom is at most 6 m above the ground
        public const float CameraPitchNear = 32f;         // degrees at the closest zoom
        public const float CameraPitchFar = 80f;          // degrees at the farthest zoom
        public const float CameraZoomStep = 1.22f;        // distance factor per wheel notch
        public const float CameraZoomSmoothTime = 0.12f;
        public const float CameraPanSmoothTime = 0.09f;   // V-18: the pan speed eases in and out over this time
        public const float CameraClearanceRate = 5f;      // how quickly the camera rises over / sinks behind obstacles (1 / s)
        public const float CameraClearTree = 15f;         // height kept free over trees, rocks and buildings near the camera (metres)
        public const float CameraClearRock = 7f;
        public const float CameraClearBuilding = 23f;
        public const float CameraPanSpeedPerHeight = 1.35f; // pan m/s per metre of camera distance
        public const float CameraPanMinSpeed = 14f;
        public const float CameraRotateSpeed = 100f;      // degrees per second (Q / E)
        public const float CameraEdgeScrollPixels = 10f;
        public const float CameraTerrainClearance = 2.0f; // never closer to the terrain than this
        public const float CameraStartDistance = 170f;
        public const float CameraWholeMapMargin = 1.10f;  // farthest zoom: the map's circumscribed circle plus 10 % (W-10)
        public const float KeyTapSeconds = 0.18f;         // A / S shorter than this = command, longer = camera pan

        // ------------------------------------------------------------------ rendering (W-07, W-27, W-32, W-81)
        // (shadow distances, level-of-detail distances and effect pools depend on the graphics preset: Config.Graphics.cs)
        public const float HealthBarMaxCameraHeight = 420f; // W-27: bars only when the camera is closer than this
        public const float IconPixelThreshold = 9f;       // units smaller than this on screen become icons (W-32)
        public const float IconMinPixels = 7f;            // icon size on screen
        public const int TerrainGridQuads = 32;           // quads per CDLOD node side
        public const float TerrainLodFactor = 2.4f;       // node is split while distance < node size x this
        public const int MaxSelectionLines = 400;         // waypoint lines drawn for at most this many selected units

        public static readonly Color PlayerColor = new Color(0.16f, 0.45f, 1.00f);
        public static readonly Color EnemyColor = new Color(1.00f, 0.20f, 0.16f);
        public static readonly Color NeutralColor = new Color(0.85f, 0.85f, 0.80f);
        public static Color FactionColor(int faction) { return faction == Types.Player ? PlayerColor : (faction == Types.Enemy ? EnemyColor : NeutralColor); }

        // ------------------------------------------------------------------ test panel / spawn tool (W-59)
        public const int SpawnMaxPerClick = 10000;
        public const int SpawnPerFrame = 2500;            // creation is spread over frames (no hitch above 250 ms)

        // ------------------------------------------------------------------ benchmark (W-86 .. W-92)
        public static readonly int[] BenchmarkSteps = { 100, 500, 1000, 2000, 5000, 10000, 20000, 40000 };
        public const float BenchmarkSettleSeconds = 5f;
        public const float BenchmarkMeasureSeconds = 10f;
        public const float BenchmarkPauseSeconds = 2f;
        public const float BenchmarkStopBelowFps = 5f;
        public const float BenchmarkMinFreeRamGb = 6f;
        public const int BenchmarkMaxGpuTemp = 83;
        public const int BenchmarkMaxVramMb = 10500;      // extra safety stop of this PC's rules: VRAM in use (whole system)
        public const float BenchmarkArmyDistance = 1300f; // distance between the two army centres
        public const float BenchmarkCameraDistance = 2800f; // fixed viewpoint: mid-high, the whole battlefield but not the whole map
        // Share of each unit type in a benchmark army (sums to 1). Balanced land / air / naval mix.
        public static readonly float[] BenchmarkMix =
        {
            /* MainRobot */ 0f, /* Tank */ 0.20f, /* Artillery */ 0.07f, /* Apc */ 0.14f, /* Infantry */ 0.22f, /* MobileAA */ 0.07f, /* Scout */ 0.05f,
            /* Fighter */ 0.07f, /* Bomber */ 0.06f, /* AirRecon */ 0.02f, /* Cruiser */ 0.03f, /* Destroyer */ 0.05f, /* Battleship */ 0.02f
        };

        // ------------------------------------------------------------------ screenshot mode (-shots)
        public const int ShotWidth = 2560;                // capture resolution (rendered off screen, the window may be smaller)
        public const int ShotHeight = 1440;
        public const int ShotFrameRate = 60;              // fixed time step of the screenshot mode: 1 / this

        // ------------------------------------------------------------------ self-test (W-93)
        public const int DuelRuns = 10;                   // W-21
        public const int DuelWinsRequired = 9;
        public const float DuelMinHpLeft = 0.25f;
    }
}
