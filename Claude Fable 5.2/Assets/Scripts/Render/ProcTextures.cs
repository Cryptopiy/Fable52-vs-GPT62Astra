using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// All textures of the game are generated here by code at start-up (no image files): a tileable noise texture
    /// used by every shader, the wave normals of the water, and the seven ground materials of the terrain as two
    /// texture arrays (colour + height, normal + roughness + occlusion). Built once per process by Burst jobs.
    /// </summary>
    public static class ProcTextures
    {
        public const int Layers = 7;        // lush grass, dry grass, earth, sand, rock, snow, forest floor
        public static Texture2D noise, waterNormal;
        public static Texture2DArray terrainAlbedo, terrainNormal;
        public static float buildMs;

        static readonly int IdNoise = Shader.PropertyToID("_WSNoiseTex");
        static readonly int IdWaterNormal = Shader.PropertyToID("_WSWaterNormalTex");
        static readonly int IdTerrainAlbedo = Shader.PropertyToID("_WSTerrainAlbedo");
        static readonly int IdTerrainNormal = Shader.PropertyToID("_WSTerrainNormal");

        public static void Build()
        {
            if (noise == null)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                BuildNoise();
                BuildWaterNormal();
                BuildTerrain();
                buildMs = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                Log.Info("Procedural textures generated in " + buildMs.ToString("F0") + " ms (noise, water normals, " + Layers + " terrain materials at " +
                         Config.TerrainTextureSize + " px)");
            }
            BindDefaults();
            Shader.SetGlobalTexture(IdNoise, noise);
            Shader.SetGlobalTexture(IdWaterNormal, waterNormal);
            Shader.SetGlobalTexture(IdTerrainAlbedo, terrainAlbedo);
            Shader.SetGlobalTexture(IdTerrainNormal, terrainNormal);
        }

        static Texture2D neutralLight, flatNormal, zeroHeight;

        static Texture2D Solid(string name, Color32 c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { name = name, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels32(new[] { c });
            t.Apply(false, true);
            return t;
        }

        /// <summary>
        /// Map-wide textures while no map is loaded (main menu, portraits): full sun, no forest, flat ground,
        /// everything visible. The terrain renderer replaces them per match and calls this again when it is disposed.
        /// </summary>
        public static void BindDefaults()
        {
            if (neutralLight == null)
            {
                neutralLight = Solid("WSNeutralLight", new Color32(255, 255, 0, 0));
                flatNormal = Solid("WSFlatNormal", new Color32(128, 128, 255, 255));
                zeroHeight = Solid("WSZeroHeight", new Color32(0, 0, 0, 0));
            }
            Shader.SetGlobalTexture("_WSLightTex", neutralLight);
            Shader.SetGlobalTexture("_WSNormalTex", flatNormal);
            Shader.SetGlobalTexture("_WSHeightTex", zeroHeight);
            Shader.SetGlobalTexture("_WSFogTex", Texture2D.whiteTexture);
            Shader.SetGlobalTexture("_WSFogPrevTex", Texture2D.whiteTexture);
        }

        static void BuildNoise()
        {
            const int n = 256;
            var px = new NativeArray<Color32>(n * n, Allocator.TempJob);
            new NoiseJob { size = n, pixels = px }.Schedule(n, 8).Complete();
            noise = new Texture2D(n, n, TextureFormat.RGBA32, true, true)
            { name = "WSNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.HideAndDontSave };
            noise.SetPixelData(px, 0);
            noise.Apply(true, true);
            px.Dispose();
        }

        static void BuildWaterNormal()
        {
            const int n = 256;
            var heights = new NativeArray<float>(n * n, Allocator.TempJob);
            var px = new NativeArray<Color32>(n * n, Allocator.TempJob);
            new WaterHeightJob { size = n, heights = heights }.Schedule(n, 8).Complete();
            new NormalFromHeightJob { size = n, heights = heights, pixels = px, strength = 5.5f, roughness = 0.1f }.Schedule(n, 8).Complete();
            waterNormal = new Texture2D(n, n, TextureFormat.RGBA32, true, true)
            { name = "WSWaterNormal", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.HideAndDontSave };
            waterNormal.SetPixelData(px, 0);
            waterNormal.Apply(true, true);
            heights.Dispose(); px.Dispose();
        }

        static void BuildTerrain()
        {
            int n = Config.TerrainTextureSize;
            terrainAlbedo = new Texture2DArray(n, n, Layers, TextureFormat.RGBA32, true, false)
            { name = "WSTerrainAlbedo", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.HideAndDontSave };
            terrainNormal = new Texture2DArray(n, n, Layers, TextureFormat.RGBA32, true, true)
            { name = "WSTerrainNormal", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.HideAndDontSave };
            var palette = new NativeArray<float3>(Layers * 3, Allocator.TempJob);
            for (int i = 0; i < Layers * 3; i++) { Color c = Config.TerrainLayerColors[i]; palette[i] = new float3(c.r, c.g, c.b); }
            var albedo = new NativeArray<Color32>(n * n, Allocator.TempJob);
            var normal = new NativeArray<Color32>(n * n, Allocator.TempJob);
            var heights = new NativeArray<float>(n * n, Allocator.TempJob);
            for (int layer = 0; layer < Layers; layer++)
            {
                new TerrainLayerJob { size = n, layer = layer, palette = palette, albedo = albedo, heights = heights }.Schedule(n, 8).Complete();
                new NormalFromHeightJob
                {
                    size = n, heights = heights, pixels = normal, strength = Config.TerrainLayerBump[layer], roughness = Config.TerrainLayerRoughness[layer]
                }.Schedule(n, 8).Complete();
                terrainAlbedo.SetPixelData(albedo, 0, layer);
                terrainNormal.SetPixelData(normal, 0, layer);
            }
            terrainAlbedo.Apply(true, true);
            terrainNormal.Apply(true, true);
            palette.Dispose(); albedo.Dispose(); normal.Dispose(); heights.Dispose();
        }
    }

    /// <summary>R, G: two fractal noises, B: cell (Worley) distance, A: fine grain.</summary>
    [BurstCompile]
    public struct NoiseJob : IJobParallelFor
    {
        public int size;
        [NativeDisableParallelForRestriction] public NativeArray<Color32> pixels;

        public void Execute(int y)
        {
            for (int x = 0; x < size; x++)
            {
                float2 uv = new float2(x + 0.5f, y + 0.5f) / size;
                float r = ProcNoise.Fbm(uv, 4, 6, 1);
                float g = ProcNoise.Fbm(uv, 6, 5, 47);
                float f1, f2, id;
                ProcNoise.Cells(uv, 12, 91, out f1, out f2, out id);
                float a = ProcNoise.Value(uv * 128f, 128, 128, 133);
                // stretch the fractal noise to the full range: thresholds in the shaders rely on it
                r = math.saturate((r - 0.5f) * 1.9f + 0.5f);
                g = math.saturate((g - 0.5f) * 1.9f + 0.5f);
                pixels[y * size + x] = new Color32((byte)(r * 255f), (byte)(g * 255f), (byte)(math.saturate(f1) * 255f), (byte)(a * 255f));
            }
        }
    }

    /// <summary>Height field of small water waves: a few octaves of fractal noise, sharpened towards the crests.</summary>
    [BurstCompile]
    public struct WaterHeightJob : IJobParallelFor
    {
        public int size;
        [NativeDisableParallelForRestriction] public NativeArray<float> heights;

        public void Execute(int y)
        {
            for (int x = 0; x < size; x++)
            {
                float2 uv = new float2(x + 0.5f, y + 0.5f) / size;
                float a = ProcNoise.Fbm(uv, 5, 5, 201);
                float b = ProcNoise.Fbm(uv + new float2(a * 0.06f, 0f), 9, 4, 233);
                float h = a * 0.6f + b * 0.4f;
                heights[y * size + x] = 1f - math.abs(h * 2f - 1f);      // ridged: crests are sharper than troughs
            }
        }
    }

    /// <summary>RG = tangent-space normal from a tileable height field, B = roughness, A = occlusion (low spots are darker).</summary>
    [BurstCompile]
    public struct NormalFromHeightJob : IJobParallelFor
    {
        public int size;
        public float strength, roughness;
        [ReadOnly] public NativeArray<float> heights;
        [NativeDisableParallelForRestriction] public NativeArray<Color32> pixels;

        public void Execute(int y)
        {
            int ym = (y + size - 1) % size, yp = (y + 1) % size;
            for (int x = 0; x < size; x++)
            {
                int xm = (x + size - 1) % size, xp = (x + 1) % size;
                float h = heights[y * size + x];
                float dx = heights[y * size + xp] - heights[y * size + xm];
                float dy = heights[yp * size + x] - heights[ym * size + x];
                float3 n = math.normalize(new float3(-dx * strength, -dy * strength, 1f));
                float rough = math.saturate(roughness + (0.5f - h) * 0.12f);
                float ao = math.saturate(0.62f + h * 0.55f);
                pixels[y * size + x] = new Color32((byte)((n.x * 0.5f + 0.5f) * 255f), (byte)((n.y * 0.5f + 0.5f) * 255f), (byte)(rough * 255f), (byte)(ao * 255f));
            }
        }
    }

    /// <summary>One ground material: colour in RGB, height in A (used for height-blended transitions and the normals).</summary>
    [BurstCompile]
    public struct TerrainLayerJob : IJobParallelFor
    {
        public int size, layer;
        [ReadOnly] public NativeArray<float3> palette;       // three colours per layer
        [NativeDisableParallelForRestriction] public NativeArray<Color32> albedo;
        [NativeDisableParallelForRestriction] public NativeArray<float> heights;

        public void Execute(int y)
        {
            float3 A = palette[layer * 3], B = palette[layer * 3 + 1], C = palette[layer * 3 + 2];
            for (int x = 0; x < size; x++)
            {
                float2 uv = new float2(x + 0.5f, y + 0.5f) / size;
                float3 c; float h;
                float f1, f2, id;
                switch (layer)
                {
                    case 0:
                    case 1:
                    {
                        // grass: tonal patches, blades as thin strokes in four directions, darker between the clumps
                        float patch = ProcNoise.Fbm(uv, 4, 4, 11 + layer);
                        float blades = ProcNoise.Strokes(uv, 5 + layer * 31);
                        float clump = ProcNoise.Fbm(uv, 16, 3, 23 + layer);
                        h = math.saturate(blades * 0.72f + clump * 0.42f - 0.10f);
                        c = math.lerp(A, B, patch);
                        c *= math.lerp(0.76f, 1.04f, math.smoothstep(0.15f, 0.75f, h));
                        c = math.lerp(c, C, math.smoothstep(0.74f, 0.98f, blades) * 0.34f);
                        if (layer == 1)
                        {
                            // dry grass: bare soil shows through in patches
                            float bare = math.smoothstep(0.60f, 0.78f, ProcNoise.Fbm(uv, 8, 4, 77));
                            c = math.lerp(c, palette[2 * 3 + 1], bare * 0.42f);
                            h *= 1f - bare * 0.45f;
                        }
                        break;
                    }
                    case 2:
                    {
                        // earth with scattered pebbles
                        float f = ProcNoise.Fbm(uv, 8, 5, 31);
                        float grain = ProcNoise.Value(uv * 128f, 128, 128, 53);
                        ProcNoise.Cells(uv, 30, 41, out f1, out f2, out id);
                        float stone = math.smoothstep(0.30f, 0.16f, f1) * math.step(0.80f, id);
                        c = math.lerp(A, B, f) * (0.88f + 0.22f * grain);
                        c = math.lerp(c, C * (0.70f + 1.5f * (id - 0.8f)), stone * 0.85f);
                        h = math.saturate(f * 0.50f + stone * 0.50f + grain * 0.12f);
                        break;
                    }
                    case 3:
                    {
                        // sand: fine grain and soft wind ripples
                        float f = ProcNoise.Fbm(uv, 4, 4, 61);
                        float grain = ProcNoise.Value(uv * 256f, 256, 256, 71);
                        float ripple = math.sin((uv.y * 34f + ProcNoise.Fbm(uv, 4, 3, 67) * 4.5f) * math.PI * 2f);
                        h = math.saturate(0.5f + ripple * 0.20f + (f - 0.5f) * 0.5f + (grain - 0.5f) * 0.16f);
                        c = math.lerp(A, B, f) * (0.93f + 0.14f * grain);
                        c = math.lerp(c, C, math.smoothstep(0.62f, 1f, h) * 0.35f);
                        break;
                    }
                    case 4:
                    {
                        // rock: a massive, mottled surface with fine grain and faint bedding; cracks appear only in
                        // places (a noise mask breaks the joint net up), so it never reads as paving
                        float warp = ProcNoise.Fbm(uv, 4, 4, 81);
                        float2 wuv = uv + new float2(warp, ProcNoise.Fbm(uv, 4, 4, 83)) * 0.10f;
                        ProcNoise.Cells(wuv, 4, 91, out f1, out f2, out id);
                        float mask = math.smoothstep(0.46f, 0.66f, ProcNoise.Fbm(uv, 6, 3, 87));
                        float joint = math.smoothstep(0.035f, 0f, f2 - f1) * mask;
                        float fine = ProcNoise.Fbm(uv, 24, 4, 97), mid = ProcNoise.Fbm(uv, 8, 4, 99);
                        float strata = math.sin((uv.y * 7f + warp * 2.4f) * math.PI * 2f) * 0.5f + 0.5f;
                        h = math.saturate(0.22f + mid * 0.46f + fine * 0.26f + strata * 0.08f + id * 0.06f - joint * 0.5f);
                        c = math.lerp(A, B, math.saturate(mid * 0.70f + fine * 0.36f + id * 0.12f - 0.06f));
                        c = math.lerp(c, C, math.smoothstep(0.62f, 0.90f, fine) * 0.30f + strata * 0.06f);
                        c *= math.lerp(1f, 0.6f, joint);
                        break;
                    }
                    case 5:
                    {
                        // snow: soft drifts and a few sparkling grains
                        float f = ProcNoise.Fbm(uv, 4, 4, 101);
                        float fine = ProcNoise.Fbm(uv, 32, 2, 103);
                        h = math.saturate(f * 0.8f + fine * 0.2f);
                        c = math.lerp(A, B, f);
                        c = math.lerp(c, C, math.step(0.985f, ProcNoise.Value(uv * 256f, 256, 256, 107)));
                        break;
                    }
                    default:
                    {
                        // forest floor: dark litter, needles, patches of moss
                        float f = ProcNoise.Fbm(uv, 8, 4, 111);
                        float needles = ProcNoise.Strokes(uv, 131);
                        float moss = math.smoothstep(0.44f, 0.68f, ProcNoise.Fbm(uv, 4, 4, 117));
                        h = math.saturate(f * 0.5f + needles * 0.45f);
                        c = math.lerp(A, B, f);
                        c = math.lerp(c, B * 1.5f, math.smoothstep(0.78f, 0.98f, needles) * 0.6f);
                        c = math.lerp(c, C * (0.7f + 0.5f * f), moss * 0.8f);
                        break;
                    }
                }
                c = math.saturate(c);
                albedo[y * size + x] = new Color32((byte)(c.x * 255f), (byte)(c.y * 255f), (byte)(c.z * 255f), (byte)(h * 255f));
                heights[y * size + x] = h;
            }
        }
    }
}
