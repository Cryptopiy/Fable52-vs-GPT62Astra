using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Light that never changes is computed once per map (V-02): a normal map of the height field (smooth shading at
    /// any zoom) and a "light map" with the sun visibility behind hills (soft terrain shadows that also exist far
    /// beyond the realtime shadow distance), ambient occlusion in valleys, the density of the forests (dark forest
    /// floor, far shading of the canopy) and the soft shadow of the forests. A fraction of a second per map.
    /// </summary>
    public static class TerrainBake
    {
        public static Texture2D NormalMap(MapData map)
        {
            int n = map.hRes;
            var data = new NativeArray<ushort>(n * n * 2, Allocator.TempJob);
            new TerrainNormalJob { heights = map.heights, hRes = n, cell = map.cell, data = data }.Schedule(n, 16).Complete();
            var tex = new Texture2D(n, n, TextureFormat.RG32, true, true)
            { name = "WSTerrainNormals", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixelData(data, 0);
            tex.Apply(true, true);
            data.Dispose();
            return tex;
        }

        public static Texture2D LightMap(MapData map, Vector3 toSun)
        {
            int n = Config.LightMapSize;
            float texel = map.size / n;
            var pixels = new NativeArray<Color32>(n * n, Allocator.TempJob);
            float2 sunXZ = math.normalizesafe(new float2(toSun.x, toSun.z), new float2(1f, 0f));
            float tanElevation = toSun.y / math.max(0.05f, math.length(new float2(toSun.x, toSun.z)));
            new TerrainLightJob
            {
                heights = map.heights, hRes = map.hRes, invCell = map.invCell, mapSize = map.size, size = n, texel = texel,
                sunXZ = sunXZ, tanElevation = tanElevation, steps = Config.LightMapShadowSteps, softness = Config.LightMapShadowSoftness,
                aoRadius = Config.LightMapAoRadius, aoStrength = Config.LightMapAoStrength, pixels = pixels
            }.Schedule(n, 8).Complete();
            new ForestSplatJob
            {
                trees = map.trees, size = n, texel = texel, radius = Config.ForestSplatRadius,
                shadowOffset = -sunXZ * (6f / math.max(tanElevation, 0.2f)), pixels = pixels
            }.Run();
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true, true)
            { name = "WSTerrainLight", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixelData(pixels, 0);
            tex.Apply(true, true);
            pixels.Dispose();
            return tex;
        }
    }

    /// <summary>x and z of the unit normal at every height sample, 16 bit each.</summary>
    [BurstCompile]
    public struct TerrainNormalJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float> heights;
        public int hRes;
        public float cell;
        [NativeDisableParallelForRestriction] public NativeArray<ushort> data;

        public void Execute(int z)
        {
            int zm = math.max(z - 1, 0), zp = math.min(z + 1, hRes - 1);
            for (int x = 0; x < hRes; x++)
            {
                int xm = math.max(x - 1, 0), xp = math.min(x + 1, hRes - 1);
                float dx = (heights[z * hRes + xm] - heights[z * hRes + xp]) / ((xp - xm) * cell);
                float dz = (heights[zm * hRes + x] - heights[zp * hRes + x]) / ((zp - zm) * cell);
                float3 n = math.normalize(new float3(dx, 1f, dz));
                data[(z * hRes + x) * 2] = (ushort)((n.x * 0.5f + 0.5f) * 65535f);
                data[(z * hRes + x) * 2 + 1] = (ushort)((n.z * 0.5f + 0.5f) * 65535f);
            }
        }
    }

    /// <summary>R = soft sun visibility (height field ray march towards the sun), G = ambient occlusion.</summary>
    [BurstCompile]
    public struct TerrainLightJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float> heights;
        public int hRes, size, steps;
        public float invCell, mapSize, texel, tanElevation, softness, aoRadius, aoStrength;
        public float2 sunXZ;
        [NativeDisableParallelForRestriction] public NativeArray<Color32> pixels;

        float Height(float2 p) { return MapMath.SampleHeight(heights, hRes, invCell, p.x, p.y); }

        public void Execute(int z)
        {
            for (int x = 0; x < size; x++)
            {
                float2 p = new float2((x + 0.5f) * texel, (z + 0.5f) * texel);
                float h0 = math.max(Height(p), Config.WaterLevel) + 0.8f;

                // sun: the smallest clearance of the ray above the terrain, relative to the distance, gives a soft edge
                float visibility = 1f, t = texel * 0.8f;
                for (int k = 0; k < steps; k++)
                {
                    float2 q = p + sunXZ * t;
                    if (q.x < 0f || q.y < 0f || q.x > mapSize || q.y > mapSize) break;
                    float clearance = h0 + t * tanElevation - Height(q);
                    visibility = math.min(visibility, softness * clearance / t);
                    if (visibility <= 0f) break;
                    t += texel * (0.8f + k * 0.02f);
                }
                visibility = math.saturate(visibility);

                // ambient occlusion: how much of the horizon is blocked by nearby higher ground
                float blocked = 0f;
                for (int d = 0; d < 8; d++)
                {
                    float a = d * (math.PI * 0.25f);
                    float2 dir = new float2(math.cos(a), math.sin(a));
                    float top = 0f;
                    for (int j = 1; j <= 4; j++)
                    {
                        float r = aoRadius * j * 0.25f;
                        top = math.max(top, (math.max(Height(math.clamp(p + dir * r, 0f, mapSize)), Config.WaterLevel) - h0) / r);
                    }
                    blocked += top;
                }
                float ao = math.saturate(1f - blocked * 0.125f * aoStrength);
                pixels[z * size + x] = new Color32((byte)(visibility * 255f), (byte)(math.lerp(0.35f, 1f, ao) * 255f), 0, 0);
            }
        }
    }

    /// <summary>Adds the forests: B = canopy density, A = their soft shadow on the ground (pushed away from the sun).</summary>
    [BurstCompile]
    public struct ForestSplatJob : IJob
    {
        [ReadOnly] public NativeArray<DecorInstance> trees;
        public int size;
        public float texel, radius;
        public float2 shadowOffset;
        public NativeArray<Color32> pixels;

        void Splat(NativeArray<float> target, float2 centre, float r, float amount)
        {
            int x0 = math.max(0, (int)((centre.x - r) / texel)), x1 = math.min(size - 1, (int)((centre.x + r) / texel));
            int z0 = math.max(0, (int)((centre.y - r) / texel)), z1 = math.min(size - 1, (int)((centre.y + r) / texel));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = math.distance(new float2((x + 0.5f) * texel, (z + 0.5f) * texel), centre) / r;
                    if (d < 1f) target[z * size + x] += amount * (1f - d * d);
                }
        }

        public void Execute()
        {
            var density = new NativeArray<float>(size * size, Allocator.Temp);
            var shadow = new NativeArray<float>(size * size, Allocator.Temp);
            // A splat is never smaller than one and a half texels, so single trees still leave a mark on the big map.
            for (int i = 0; i < trees.Length; i++)
            {
                DecorInstance t = trees[i];
                float r = math.max(radius * t.scale, texel * 1.5f);
                float2 p = new float2(t.pos.x, t.pos.z);
                Splat(density, p, r, 0.55f);
                Splat(shadow, p + shadowOffset * t.scale, r * 1.15f, 0.5f);
            }
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                c.b = (byte)(math.saturate(density[i]) * 255f);
                c.a = (byte)(math.saturate(shadow[i]) * 255f);
                pixels[i] = c;
            }
            density.Dispose();
            shadow.Dispose();
        }
    }
}
