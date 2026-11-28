using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarStrategy
{
    /// <summary>
    /// The art direction in one place (V-01 .. V-04): the sun, the coloured ambient and sky light, the haze, cloud
    /// shadows and the post-processing volume (tone mapping, colour grading, bloom, vignette, close-zoom depth of
    /// field). All numbers come from Config.Graphics.cs; the graphics preset decides which parts are active.
    /// </summary>
    public sealed class Look
    {
        public readonly Light sun;
        readonly UniversalAdditionalLightData sunData;
        readonly UniversalRenderPipelineAsset urp;
        readonly VolumeProfile profile;
        readonly Tonemapping tonemapping;
        readonly ColorAdjustments grade;
        readonly WhiteBalance balance;
        readonly Bloom bloom;
        readonly Vignette vignette;
        readonly DepthOfField dof;
        int appliedVersion = -1;
        public bool shadows = true;

        static Vector4 V(Color c, float scale = 1f) { return new Vector4(c.r * scale, c.g * scale, c.b * scale, 1f); }

        public Look()
        {
            var sunGo = new GameObject("Sun");
            Object.DontDestroyOnLoad(sunGo);
            sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Config.SunColor;
            sun.intensity = Config.SunIntensity;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(Config.SunElevation, Config.SunAzimuth, 0f);
            sunData = sun.GetUniversalAdditionalLightData();
            RenderSettings.sun = sun;
            RenderSettings.skybox = RenderAssets.sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Config.AmbientSky * Config.AmbientIntensity;
            RenderSettings.ambientEquatorColor = Config.AmbientHorizon * Config.AmbientIntensity;
            RenderSettings.ambientGroundColor = Config.AmbientGround * Config.AmbientIntensity;
            RenderSettings.fog = false;
            urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

            var volumeGo = new GameObject("PostProcessing");
            Object.DontDestroyOnLoad(volumeGo);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.hideFlags = HideFlags.HideAndDontSave;
            tonemapping = profile.Add<Tonemapping>(true);
            grade = profile.Add<ColorAdjustments>(true);
            balance = profile.Add<WhiteBalance>(true);
            bloom = profile.Add<Bloom>(true);
            vignette = profile.Add<Vignette>(true);
            dof = profile.Add<DepthOfField>(true);
            volume.sharedProfile = profile;

            SetGlobals();
        }

        /// <summary>Constants of the shaders (they are plain numbers in linear light, set once and on preset changes).</summary>
        void SetGlobals()
        {
            Config.GraphicsPreset q = Quality.Current;
            Shader.SetGlobalVector("_WSAmbientSky", V(Config.AmbientSky, Config.AmbientIntensity));
            Shader.SetGlobalVector("_WSAmbientHorizon", V(Config.AmbientHorizon, Config.AmbientIntensity));
            Shader.SetGlobalVector("_WSAmbientGround", V(Config.AmbientGround, Config.AmbientIntensity));
            Shader.SetGlobalVector("_WSSkyZenith", V(Config.SkyZenith));
            Shader.SetGlobalVector("_WSSkyHorizon", V(Config.SkyHorizon));
            Shader.SetGlobalVector("_WSSkyGround", V(Config.SkyGround));
            Shader.SetGlobalVector("_WSHazeColor", V(Config.HazeColor));
            Shader.SetGlobalVector("_WSHazeSunColor", V(Config.HazeSunColor));
            Shader.SetGlobalVector("_WSHazeParams", new Vector4(Config.HazeDensity, 1f / Config.HazeScaleHeight, Config.HazeSunScatter, Config.HazeMax));
            Shader.SetGlobalVector("_WSCloudParams", new Vector4(1f / Config.CloudScale, Config.CloudSpeed / Config.CloudScale, Config.CloudCoverage,
                q.cloudShadows ? Config.CloudShadowStrength : 0f));
            Shader.SetGlobalVector("_WSFogLook", new Vector4(Config.FogExploredLight, Config.FogExploredDesaturation, Config.FogEdgeNoise, 0f));
            Shader.SetGlobalVector("_WSWind", new Vector4(Config.WindDirection.x, Config.WindDirection.y, Config.WindStrength, 0f));
            Shader.SetGlobalVector("_WSDecorFade", new Vector4(q.decorCullDistance * 0.72f, q.decorCullDistance, 0f, 0f));
            Shader.SetGlobalVector("_WSLightParams", new Vector4(Config.ForestShadowStrength, Config.ShoreWetHeight, 0f, 0f));
            Shader.SetGlobalVector("_WSTerrainParams", new Vector4(1f / Config.TerrainTileNear, 1f / Config.TerrainTileFar, Config.TerrainDetailFade, Config.TerrainNearFade));
            Shader.SetGlobalVector("_WSTerrainParams2", new Vector4(Config.SandHeight, Config.RockSlope, Config.SnowHeight, Config.DryHeight));
            Shader.SetGlobalVector("_WSWaterShallow", V(Config.WaterShallow));
            Shader.SetGlobalVector("_WSWaterDeep", V(Config.WaterDeep));
            Shader.SetGlobalVector("_WSWaterParams", new Vector4(Config.WaterClarity, Config.WaterFoamDepth, Config.WaterWaveSpeed, 0f));
            if (Shader.GetGlobalVector("_WSMapParams").x <= 0f) Shader.SetGlobalVector("_WSMapParams", new Vector4(5000f, 1f / 5000f, 1f, 0f));
        }

        void ApplyPreset()
        {
            Config.GraphicsPreset q = Quality.Current;
            appliedVersion = Quality.version;
            SetGlobals();
            sunData.softShadowQuality = SoftShadowQuality.High;

            // V-03: neutral tone mapping keeps the team colours true; the grade adds a little warmth and contrast
            tonemapping.mode.value = TonemappingMode.Neutral;
            grade.active = balance.active = q.colorGrading;
            grade.postExposure.value = Config.PostExposure;
            grade.contrast.value = Config.PostContrast;
            grade.saturation.value = Config.PostSaturation;
            balance.temperature.value = Config.PostTemperature;
            bloom.active = q.bloom;
            bloom.threshold.value = Config.BloomThreshold;
            bloom.intensity.value = Config.BloomIntensity;
            bloom.scatter.value = Config.BloomScatter;
            bloom.highQualityFiltering.value = !Quality.IsPerformance;
            vignette.active = q.vignette;
            vignette.intensity.value = Config.VignetteIntensity;
            vignette.smoothness.value = Config.VignetteSmoothness;
            dof.active = false;
            dof.mode.value = DepthOfFieldMode.Gaussian;
            dof.gaussianMaxRadius.value = Config.DofMaxRadius;
            dof.highQualitySampling.value = true;
        }

        /// <summary>Once per frame: shadows and depth of field follow the camera (cameraHeight above the ground, distance to the view centre).</summary>
        public void Update(float cameraHeight, float cameraDistance)
        {
            if (appliedVersion != Quality.version) ApplyPreset();
            Config.GraphicsPreset q = Quality.Current;

            // No shadow pass at all when zoomed far out: the baked terrain light carries the picture there.
            shadows = Quality.ShadowsAt(cameraHeight);
            LightShadows wanted = shadows ? (q.softShadows ? LightShadows.Soft : LightShadows.Hard) : LightShadows.None;
            if (sun.shadows != wanted) sun.shadows = wanted;
            if (urp != null && shadows) urp.shadowDistance = Quality.ShadowDistance(cameraHeight);

            // Close zoom only: the background behind the view centre falls softly out of focus.
            bool blur = q.depthOfField && cameraDistance < Config.DofMaxCameraDistance;
            if (dof.active != blur) dof.active = blur;
            if (blur)
            {
                float fade = Mathf.Lerp(1f, 3f, Mathf.InverseLerp(Config.DofMaxCameraDistance * 0.5f, Config.DofMaxCameraDistance, cameraDistance));
                dof.gaussianStart.value = cameraDistance * Config.DofStartFactor * fade;
                dof.gaussianEnd.value = cameraDistance * Config.DofEndFactor * fade;
            }
        }
    }
}
