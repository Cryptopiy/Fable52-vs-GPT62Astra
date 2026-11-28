using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Everything that defines the look (visual upgrade V-01 .. V-20): the art direction's light and palette, the
    /// two graphics presets, terrain / water / sky / fog-of-war parameters. Art direction: "tabletop miniatures in
    /// golden-hour light": a warm low sun against a cool sky fill, natural slightly desaturated ground, deep teal
    /// water, gunmetal units with the team colour as an accent, HDR effects with bloom.
    /// </summary>
    public static partial class Config
    {
        // ------------------------------------------------------------------ presets (V-19)
        public sealed class GraphicsPreset
        {
            public string name;
            public int msaa;                    // 1, 2 or 4 samples
            public int shadowResolution;        // main light shadow map
            public int shadowCascades;
            public float shadowDistanceMin;     // shadow distance at the closest zoom
            public float shadowDistanceMax;     // ... and the largest one used when zoomed out
            public float shadowDistancePerHeight; // shadow distance grows with the camera height
            public float shadowsOffAboveHeight; // no realtime shadow pass above this camera height (baked terrain light stays)
            public bool softShadows;
            public bool bloom, vignette, depthOfField, colorGrading;
            public bool cloudShadows;
            public bool detailTerrain;          // second detail scale, detail normals, triplanar rock
            public bool scatter;                // grass tufts and pebbles near the camera
            public float scatterDistance;       // metres around the view centre
            public float treeLodDistance, decorCullDistance;
            public int maxParticles;            // V-14: pool of the effect system
            public int softParticles;           // above this many live particles fewer / simpler effects are spawned
            public int maxDecals;               // scorch marks kept on the ground
            public float effectDistance;        // full effect detail inside this distance from the camera
            public float unitDetailPixels;      // a unit bigger than this on screen uses the detailed mesh
            public bool waterReflections;       // sky reflection with clouds, ripples
            public bool cameraShake;
        }

        public static readonly GraphicsPreset PresetHigh = new GraphicsPreset
        {
            name = "High", msaa = 4, shadowResolution = 4096, shadowCascades = 4,
            shadowDistanceMin = 260f, shadowDistanceMax = 3200f, shadowDistancePerHeight = 2.6f, shadowsOffAboveHeight = 2600f, softShadows = true,
            bloom = true, vignette = true, depthOfField = true, colorGrading = true, cloudShadows = true, detailTerrain = true,
            scatter = true, scatterDistance = 170f, treeLodDistance = 1100f, decorCullDistance = 9000f,
            maxParticles = 16000, softParticles = 9000, maxDecals = 700, effectDistance = 1400f, unitDetailPixels = 30f,
            waterReflections = true, cameraShake = true
        };

        public static readonly GraphicsPreset PresetPerformance = new GraphicsPreset
        {
            name = "Performance", msaa = 2, shadowResolution = 2048, shadowCascades = 2,
            shadowDistanceMin = 200f, shadowDistanceMax = 900f, shadowDistancePerHeight = 1.6f, shadowsOffAboveHeight = 700f, softShadows = false,
            bloom = true, vignette = false, depthOfField = false, colorGrading = true, cloudShadows = false, detailTerrain = false,
            scatter = false, scatterDistance = 0f, treeLodDistance = 500f, decorCullDistance = 5000f,
            maxParticles = 5000, softParticles = 2500, maxDecals = 200, effectDistance = 700f, unitDetailPixels = 58f,
            waterReflections = false, cameraShake = false
        };

        public static GraphicsPreset PresetByName(string name)
        {
            return name != null && name.ToLowerInvariant().StartsWith("perf") ? PresetPerformance : PresetHigh;
        }

        // ------------------------------------------------------------------ sun, ambient, sky (V-01, V-02, V-04)
        public const float SunElevation = 37f;            // degrees above the horizon: a low, warm afternoon sun
        public const float SunAzimuth = 120.5f;           // yaw of the light: from the left of the default view, a little from behind
        public static readonly Color SunColor = new Color(1.00f, 0.90f, 0.74f);
        public const float SunIntensity = 1.75f;
        public static readonly Color AmbientSky = new Color(0.36f, 0.50f, 0.74f);       // linear light arriving from above
        public static readonly Color AmbientHorizon = new Color(0.44f, 0.46f, 0.47f);
        public static readonly Color AmbientGround = new Color(0.26f, 0.22f, 0.16f);    // warm bounce from the soil
        public const float AmbientIntensity = 0.62f;
        public static readonly Color SkyZenith = new Color(0.13f, 0.30f, 0.62f);
        public static readonly Color SkyHorizon = new Color(0.52f, 0.64f, 0.78f);
        public static readonly Color SkyGround = new Color(0.30f, 0.33f, 0.36f);
        public static readonly Color HazeColor = new Color(0.28f, 0.40f, 0.56f);        // aerial perspective
        public static readonly Color HazeSunColor = new Color(0.90f, 0.70f, 0.46f);     // haze towards the sun
        public const float HazeDensity = 0.00017f;        // optical depth per metre at sea level
        public const float HazeScaleHeight = 600f;       // the air thins out with this height constant (metres)
        public const float HazeSunScatter = 0.55f;
        public const float HazeMax = 0.55f;               // never hide more than this share of the scene
        public const float CloudScale = 2600f;            // metres per repeat of the cloud pattern
        public const float CloudSpeed = 9f;               // m/s drift
        public const float CloudCoverage = 0.50f;         // threshold: higher = fewer clouds
        public const float CloudShadowStrength = 0.36f;   // how much a cloud shadow dims the sun
        public static readonly Vector2 WindDirection = new Vector2(0.86f, 0.51f);
        public const float WindStrength = 1f;

        // ------------------------------------------------------------------ post-processing (V-03)
        public const float PostExposure = 0.05f;
        public const float PostContrast = 18f;
        public const float PostSaturation = 12f;
        public const float PostTemperature = 6f;          // slightly warm white balance
        public const float BloomThreshold = 1.15f;
        public const float BloomIntensity = 0.55f;
        public const float BloomScatter = 0.62f;
        public const float VignetteIntensity = 0.22f;
        public const float VignetteSmoothness = 0.45f;
        public const float DofMaxCameraDistance = 70f;    // close-zoom depth of field fades out above this camera distance
        public const float DofStartFactor = 1.7f;         // the blur starts at camera distance x this ...
        public const float DofEndFactor = 6f;             // ... and is complete at camera distance x this
        public const float DofMaxRadius = 0.85f;

        // ------------------------------------------------------------------ baked terrain light (V-02)
        public const int LightMapSize = 1024;             // sun visibility, ambient occlusion and forest density over the whole map
        public const int LightMapShadowSteps = 110;       // samples marched towards the sun per texel
        public const float LightMapShadowSoftness = 9f;   // bigger = harder terrain shadows
        public const float LightMapAoRadius = 46f;        // metres
        public const float LightMapAoStrength = 1.55f;
        public const float ForestShadowStrength = 0.34f;  // how dark the baked shadow of a forest is
        public const float ForestSplatRadius = 9f;        // metres of canopy per tree in the forest map

        // ------------------------------------------------------------------ terrain material (V-05)
        public const int TerrainTextureSize = 512;        // procedural layer textures (albedo + height, normal + roughness)
        public const float TerrainTileNear = 5.5f;        // metres per repeat close to the camera
        public const float TerrainTileFar = 41f;          // second, rotated repeat that hides the tiling from further away
        public const float TerrainDetailFade = 240f;      // detail normals fade out by this distance
        public const float SandHeight = 3.2f;             // beach up to this height above the water
        public const float RockSlope = 0.24f;             // 1 - normal.y where rock starts to show (35 degrees = 0.18)
        public const float SnowHeight = 190f;             // above the highest hills (150 m): this temperate map has no snow
        public const float DryHeight = 46f;
        // Three display colours (dark, base, highlight) per ground material:
        // 0 lush grass, 1 dry grass, 2 earth, 3 sand, 4 rock, 5 snow, 6 forest floor.
        public static readonly Color[] TerrainLayerColors =
        {
            new Color(0.17f, 0.27f, 0.11f), new Color(0.28f, 0.38f, 0.16f), new Color(0.44f, 0.52f, 0.25f),
            new Color(0.30f, 0.33f, 0.15f), new Color(0.40f, 0.41f, 0.20f), new Color(0.56f, 0.55f, 0.32f),
            new Color(0.30f, 0.24f, 0.17f), new Color(0.43f, 0.35f, 0.25f), new Color(0.50f, 0.47f, 0.42f),
            new Color(0.69f, 0.59f, 0.41f), new Color(0.81f, 0.72f, 0.53f), new Color(0.92f, 0.86f, 0.70f),
            new Color(0.33f, 0.31f, 0.30f), new Color(0.47f, 0.45f, 0.42f), new Color(0.62f, 0.59f, 0.54f),
            new Color(0.78f, 0.82f, 0.88f), new Color(0.90f, 0.92f, 0.95f), new Color(1.00f, 1.00f, 1.00f),
            new Color(0.20f, 0.19f, 0.11f), new Color(0.30f, 0.28f, 0.15f), new Color(0.22f, 0.32f, 0.13f)
        };
        public static readonly float[] TerrainLayerBump = { 2.6f, 2.4f, 2.6f, 1.6f, 3.4f, 1.2f, 2.6f };          // relief of the detail normals
        public static readonly float[] TerrainLayerRoughness = { 0.86f, 0.90f, 0.90f, 0.80f, 0.64f, 0.46f, 0.90f };
        public const float TerrainNearFade = 150f;        // the close-up texture scale fades into the far one by this distance
        public const float ShoreWetHeight = 1.3f;         // sand is dark and glossy up to this height above the water

        // ------------------------------------------------------------------ ground scatter (V-07, High preset only)
        public const float ScatterSpacing = 0.9f;         // metres between grass tufts
        public const int ScatterMaxSide = 200;            // at most this many tufts per side of the square around the view centre
        public const float ScatterMaxCameraDistance = 150f; // no tufts when the camera is further away than this
        public const float ScatterSize = 0.45f;           // height of an average tuft in metres

        // ------------------------------------------------------------------ water (V-06)
        public static readonly Color WaterShallow = new Color(0.14f, 0.50f, 0.50f);
        public static readonly Color WaterDeep = new Color(0.014f, 0.085f, 0.17f);
        public const float WaterClarity = 5.5f;           // metres of depth until the seabed is hidden
        public const float WaterFoamDepth = 1.7f;         // shore foam reaches this deep
        public const float WaterWaveSpeed = 1f;

        // ------------------------------------------------------------------ effects (V-12 .. V-14)
        public const float TracerSpeed = 480f;            // m/s of machine-gun and anti-aircraft tracer rounds (visual only)
        public const float ScorchSeconds = 75f;           // a burn mark fades out over the last third of this time
        public const float ShakeMinRadius = 8f;           // only explosions at least this big shake the camera ...
        public const float ShakeDistance = 420f;          // ... and only this close to it
        public const float ShakeAmplitude = 0.3f;         // metres at the strongest
        public const float BuildingSmokeInterval = 0.22f; // seconds between puffs of a damaged or working building
        public const float DamageSmokeBelow = 0.6f;       // buildings smoke below this share of their hit points ...
        public const float DamageFireBelow = 0.3f;        // ... and burn below this one
        public const int DustSamplesPerFrame = 24;        // random units checked per frame for dust behind vehicles
        public const float DustMaxDistance = 450f;

        // ------------------------------------------------------------------ main menu background (V-17)
        public const int MenuBackdropSeed = 5005;
        public const float MenuBackdropRespawnSeconds = 50f;   // the two armies are renewed this often
        public const float MenuBackdropOrbitDegrees = 3.2f;    // camera flight around the battlefield, degrees per second
        public const float MenuBackdropOrbitRadius = 290f;
        public const float MenuBackdropHeight = 95f;           // metres above the ground: low enough to show the horizon and the sky

        // ------------------------------------------------------------------ models (V-09 .. V-11)
        public const float WreckDetailCameraHeight = 260f; // below this camera height wrecks are drawn with the detailed model

        // ------------------------------------------------------------------ fog of war look (V-15)
        public const float FogExploredLight = 0.24f;      // linear light factor of explored-but-hidden ground
        public const float FogExploredDesaturation = 0.62f;
        public const float FogEdgeNoise = 26f;            // metres the fog edge is pushed around by drifting noise
        public const int FogBlurRadius = 2;               // cells of the fog grid (9.77 m each)
    }
}
