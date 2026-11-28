using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarStrategy
{
    /// <summary>
    /// Self-tests of the visual systems that can be checked without looking at a picture (visual upgrade, work
    /// process 4): the graphics presets (V-19), the caps and the graceful degradation of the effect pools (V-14)
    /// and the switching between detailed model, simple model and icon (V-11, W-32). They run without a window.
    /// </summary>
    public static partial class SelfTests
    {
        public static IEnumerator GraphicsPresets(TestContext c)
        {
            yield return null;
            Config.GraphicsPreset before = Quality.Current;
            Config.GraphicsPreset hi = Config.PresetHigh, lo = Config.PresetPerformance;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

            Quality.Set(lo);
            bool loOk = Quality.Current == lo && Quality.IsPerformance && Quality.KeywordEnabled;
            bool loUrp = urp == null || (urp.msaaSampleCount == lo.msaa && urp.mainLightShadowmapResolution == lo.shadowResolution && urp.shadowCascadeCount == lo.shadowCascades);
            float loNear = Quality.ShadowDistance(0f), loFar = Quality.ShadowDistance(100000f);
            bool loShadowsOff = !Quality.ShadowsAt(lo.shadowsOffAboveHeight + 1f) && Quality.ShadowsAt(lo.shadowsOffAboveHeight - 1f);

            Quality.Set(hi);
            bool hiOk = Quality.Current == hi && !Quality.IsPerformance && !Quality.KeywordEnabled;
            bool hiUrp = urp == null || (urp.msaaSampleCount == hi.msaa && urp.mainLightShadowmapResolution == hi.shadowResolution && urp.shadowCascadeCount == hi.shadowCascades);
            float hiNear = Quality.ShadowDistance(0f), hiMid = Quality.ShadowDistance(500f), hiFar = Quality.ShadowDistance(100000f);

            bool names = Config.PresetByName("performance") == lo && Config.PresetByName("PERF") == lo && Config.PresetByName("high") == hi && Config.PresetByName(null) == hi &&
                         Config.PresetByName("nonsense") == hi;
            // "Performance" must never be the more expensive one
            bool cheaper = lo.msaa <= hi.msaa && lo.shadowResolution <= hi.shadowResolution && lo.shadowCascades <= hi.shadowCascades && lo.shadowDistanceMax <= hi.shadowDistanceMax &&
                           lo.maxParticles < hi.maxParticles && lo.softParticles < hi.softParticles && lo.maxDecals < hi.maxDecals && lo.effectDistance <= hi.effectDistance &&
                           lo.unitDetailPixels >= hi.unitDetailPixels && lo.treeLodDistance <= hi.treeLodDistance && lo.decorCullDistance <= hi.decorCullDistance &&
                           !lo.scatter && !lo.depthOfField && !lo.cloudShadows && !lo.detailTerrain;
            bool distances = Mathf.Approximately(loNear, lo.shadowDistanceMin) && Mathf.Approximately(loFar, lo.shadowDistanceMax) &&
                             Mathf.Approximately(hiNear, hi.shadowDistanceMin) && Mathf.Approximately(hiFar, hi.shadowDistanceMax) && hiMid > hiNear && hiMid < hiFar;

            c.Report("graphics presets High and Performance (V-19)", loOk && loUrp && hiOk && hiUrp && names && cheaper && distances && loShadowsOff,
                "Performance: preset active " + loOk + ", pipeline settings applied " + loUrp + " (MSAA " + lo.msaa + ", shadow map " + lo.shadowResolution + ", " + lo.shadowCascades +
                " cascades), shadow distance " + loNear.ToString("F0") + ".." + loFar.ToString("F0") + " m, shadow pass off above " + lo.shadowsOffAboveHeight.ToString("F0") + " m: " + loShadowsOff +
                "; High: active " + hiOk + ", applied " + hiUrp + " (MSAA " + hi.msaa + ", shadow map " + hi.shadowResolution + ", " + hi.shadowCascades + " cascades), shadow distance " +
                hiNear.ToString("F0") + ".." + hiFar.ToString("F0") + " m; -quality names parsed: " + names + "; Performance is cheaper in every setting: " + cheaper);
            Quality.Set(before);
        }

        public static IEnumerator EffectPoolCaps(TestContext c)
        {
            yield return null;
            Config.GraphicsPreset before = Quality.Current;
            var fx = new EffectsSystem();
            bool ok = true;
            var report = new System.Text.StringBuilder();
            foreach (Config.GraphicsPreset preset in new[] { Config.PresetHigh, Config.PresetPerformance })
            {
                Quality.Set(preset);
                fx.Clear();
                fx.SetCamera(new float3(1000f, 60f, 1000f));

                // one explosion next to the camera, with an empty pool: the full recipe
                fx.Explosion(new float3(1010f, 0f, 1000f), 8f, false);
                int full = fx.ParticleCount;
                // the same explosion far away: reduced
                fx.Clear();
                fx.Explosion(new float3(1000f + preset.effectDistance * 4f, 0f, 1000f), 8f, false);
                int far = fx.ParticleCount;

                // a storm of 20 000 explosions, muzzle flashes and hits in one frame
                fx.Clear();
                int maxSeen = 0;
                for (int k = 0; k < 20000; k++)
                {
                    float3 p = new float3(1000f + (k % 200) * 2f, 0f, 1000f + (k / 200) * 2f);
                    fx.Explosion(p, 6f, false);
                    fx.MuzzleFlash(p + new float3(0f, 2f, 0f), new float3(1f, 0f, 0f), 2f, true);
                    fx.HitSparks(p, 6);
                    maxSeen = math.max(maxSeen, fx.ParticleCount);
                }
                int storm = fx.ParticleCount, stormDecals = fx.DecalCount, refused = fx.rejected;
                bool degraded = fx.Degraded;
                // while degraded an explosion costs only its flash
                int beforeOne = fx.ParticleCount;
                fx.Explosion(new float3(1010f, 0f, 1000f), 8f, false);
                int lean = fx.ParticleCount - beforeOne;

                // everything burns out: nothing stays in the pool
                for (int step = 0; step < 80 && fx.ParticleCount > 0; step++) fx.Simulate(0.1f);
                int left = fx.ParticleCount;

                bool pass = full > 20 && far < full && far <= 2 && maxSeen <= preset.maxParticles && storm <= preset.maxParticles && stormDecals <= preset.maxDecals &&
                            degraded && lean <= 2 && left == 0;
                ok &= pass;
                report.Append(preset.name).Append(": one explosion ").Append(full).Append(" particles near, ").Append(far).Append(" far away; 20 000 explosions + flashes + hits in one frame -> ")
                      .Append(maxSeen).Append(" particles at most (cap ").Append(preset.maxParticles).Append("), ").Append(stormDecals).Append(" scorch marks (cap ").Append(preset.maxDecals)
                      .Append("), ").Append(refused).Append(" spawns refused, degraded mode ").Append(degraded).Append(" (an explosion then costs ").Append(lean)
                      .Append(" particles); after 8 s ").Append(left).Append(" left. ");
            }
            c.Report("effect pools are capped and degrade gracefully (V-14, W-33)", ok, report.ToString());
            fx.Dispose();
            Quality.Set(before);
        }

        public static IEnumerator LodSwitching(TestContext c)
        {
            yield return null;
            Config.GraphicsPreset before = Quality.Current;
            MapData m = c.Map5;
            World w = c.EmptyWorld(m);
            w.fog.revealPlayer = true;
            float2 at = m.starts[0];
            var tanks = new List<int>();
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Player, at, 20, tanks);
            TestContext.Step(w, 2);
            float ground = math.max(m.Height(at), 0f);

            var go = new GameObject("SelfTestCamera");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.fieldOfView = Config.CameraFov; cam.aspect = 16f / 9f;
            cam.nearClipPlane = 1f; cam.farClipPlane = 40000f;
            var renderer = new UnitRenderer(w);
            var groundBatch = new SpriteBatch(null, 4096);
            var overlayBatch = new SpriteBatch(null, 4096);

            // straight down from growing heights: the same 20 tanks must go from detailed models to simple ones to icons
            float[] heights = { 80f, 500f, 6000f };
            var counts = new int[2, 3, 3];
            Config.GraphicsPreset[] presets = { Config.PresetHigh, Config.PresetPerformance };
            float detailLimit = 0f, iconLimit = 0f;
            for (int p = 0; p < 2; p++)
            {
                Quality.Set(presets[p]);
                for (int h = 0; h < 3; h++)
                {
                    go.transform.SetPositionAndRotation(new Vector3(at.x, ground + heights[h], at.y), Quaternion.Euler(90f, 0f, 0f));
                    groundBatch.Clear(); overlayBatch.Clear();
                    float camHeight;
                    renderer.Prepare(cam, true, 0f, groundBatch, overlayBatch, out camHeight);
                    int detail, simple, icons;
                    renderer.CountLods(out detail, out simple, out icons);
                    counts[p, h, 0] = detail; counts[p, h, 1] = simple; counts[p, h, 2] = icons;
                }
            }
            // a height at which the High preset still shows detailed tanks and Performance already simple ones
            float pixelScale = cam.pixelHeight / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)), uiScale = cam.pixelHeight / 1080f;
            float size = Config.Def(UnitType.Tank).radius * 2f * pixelScale;
            detailLimit = size / (Config.PresetHigh.unitDetailPixels * uiScale);
            iconLimit = size / (Config.IconPixelThreshold * uiScale);
            float between = size / ((Config.PresetHigh.unitDetailPixels + Config.PresetPerformance.unitDetailPixels) * 0.5f * uiScale);
            int[] mid = new int[2];
            for (int p = 0; p < 2; p++)
            {
                Quality.Set(presets[p]);
                go.transform.SetPositionAndRotation(new Vector3(at.x, ground + between, at.y), Quaternion.Euler(90f, 0f, 0f));
                groundBatch.Clear(); overlayBatch.Clear();
                float camHeight;
                renderer.Prepare(cam, true, 0f, groundBatch, overlayBatch, out camHeight);
                int detail, simple, icons;
                renderer.CountLods(out detail, out simple, out icons);
                mid[p] = detail;
            }

            bool high = counts[0, 0, 0] == 20 && counts[0, 1, 1] == 20 && counts[0, 2, 2] == 20;
            bool perf = counts[1, 0, 0] == 20 && counts[1, 1, 1] == 20 && counts[1, 2, 2] == 20;
            bool differ = mid[0] == 20 && mid[1] == 0;
            c.Report("level of detail: detailed model, simple model, icon (V-11, W-32)", high && perf && differ,
                "20 tanks seen from 80 / 500 / 6000 m: High " + counts[0, 0, 0] + " detailed / " + counts[0, 1, 1] + " simple / " + counts[0, 2, 2] + " icons, Performance " +
                counts[1, 0, 0] + " / " + counts[1, 1, 1] + " / " + counts[1, 2, 2] + "; from " + between.ToString("F0") + " m High draws " + mid[0] + " detailed tanks and Performance " + mid[1] +
                " (a tank is detailed up to " + detailLimit.ToString("F0") + " m on High and becomes an icon beyond " + iconLimit.ToString("F0") + " m)");

            renderer.Dispose(); groundBatch.Dispose(); overlayBatch.Dispose();
            Object.DestroyImmediate(go);
            w.Dispose();
            Quality.Set(before);
        }
    }
}
