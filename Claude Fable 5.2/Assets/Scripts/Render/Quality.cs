using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarStrategy
{
    /// <summary>
    /// The active graphics preset (V-19): "High" is the full look, "Performance" the cheaper one. Chosen in the main
    /// menu or with -quality high|performance. A preset is three things: numbers the renderers read every frame
    /// (Quality.Current), settings of the render pipeline asset (MSAA, shadow map) and the global shader keyword
    /// WS_PERFORMANCE that switches the shaders to their cheaper paths. Works without graphics too (self-tests).
    /// </summary>
    public static class Quality
    {
        public const string Keyword = "WS_PERFORMANCE";
        static Config.GraphicsPreset current = Config.PresetHigh;
        /// <summary>Counts the changes: whoever caches preset-dependent state compares this number.</summary>
        public static int version;

        public static Config.GraphicsPreset Current { get { return current; } }
        public static bool IsPerformance { get { return current == Config.PresetPerformance; } }
        public static bool KeywordEnabled { get { return Shader.IsKeywordEnabled(Keyword); } }

        /// <summary>Unit vector from the ground towards the sun (the light's direction is the opposite).</summary>
        public static Vector3 ToSun
        {
            get { return -(Quaternion.Euler(Config.SunElevation, Config.SunAzimuth, 0f) * Vector3.forward); }
        }

        public static void Set(Config.GraphicsPreset preset)
        {
            current = preset ?? Config.PresetHigh;
            version++;
            if (IsPerformance) Shader.EnableKeyword(Keyword); else Shader.DisableKeyword(Keyword);
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.msaaSampleCount = current.msaa;
                urp.mainLightShadowmapResolution = current.shadowResolution;
                urp.shadowCascadeCount = current.shadowCascades;
                urp.shadowDistance = current.shadowDistanceMin;
            }
            Log.Info("Graphics preset: " + current.name + " (MSAA " + current.msaa + "x, shadow map " + current.shadowResolution + ", " +
                     current.shadowCascades + " cascades, up to " + current.maxParticles + " particles)");
        }

        /// <summary>Realtime shadows reach further the higher the camera is, so they stay sharp up close (V-02).</summary>
        public static float ShadowDistance(float cameraHeight)
        {
            return Mathf.Clamp(current.shadowDistanceMin + cameraHeight * current.shadowDistancePerHeight, current.shadowDistanceMin, current.shadowDistanceMax);
        }

        public static bool ShadowsAt(float cameraHeight) { return cameraHeight < current.shadowsOffAboveHeight; }
    }
}
