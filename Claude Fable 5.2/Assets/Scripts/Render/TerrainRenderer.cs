using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    /// <summary>
    /// Terrain, water and fog-of-war textures (W-02, W-07, W-16, W-81).
    /// Terrain uses a CDLOD-style quadtree: every frame the visible nodes are selected by distance, each node is one
    /// instance of the same 32x32 grid mesh displaced in the vertex shader. Looking at the whole 10x10 km map costs
    /// a few dozen big nodes, a close-up a few dozen small ones: the triangle count stays roughly constant.
    /// </summary>
    public sealed class TerrainRenderer : IDisposable
    {
        readonly MapData map;
        readonly FogSystem fog;
        Texture2D heightTex, normalTex, lightTex, fogTex, fogPrevTex;
        NativeArray<byte> fogPixels, fogSums;
        public float bakeMs;
        readonly Mesh grid;
        readonly GraphicsBuffer nodeBuffer;
        NativeArray<float4> nodes;
        int nodeCount;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly GameObject waterObject;
        readonly Plane[] planes = new Plane[6];
        readonly int maxDepth;
        int fogVersion = -1;
        float fogBlend = 1f;
        public int NodeCount { get { return nodeCount; } }

        static readonly int IdNodes = Shader.PropertyToID("_Nodes");
        static readonly int IdHeightTex = Shader.PropertyToID("_WSHeightTex");
        static readonly int IdHeightParams = Shader.PropertyToID("_WSHeightParams");
        static readonly int IdFogTex = Shader.PropertyToID("_WSFogTex");
        static readonly int IdFogPrevTex = Shader.PropertyToID("_WSFogPrevTex");
        static readonly int IdMapParams = Shader.PropertyToID("_WSMapParams");
        static readonly int IdNormalTex = Shader.PropertyToID("_WSNormalTex");
        static readonly int IdLightTex = Shader.PropertyToID("_WSLightTex");

        public TerrainRenderer(MapData map, FogSystem fog)
        {
            this.map = map;
            this.fog = fog;
            // Height texture: one float per nav-cell corner, with mips for stable shading at any distance.
            heightTex = new Texture2D(map.hRes, map.hRes, TextureFormat.RFloat, true, true)
            { name = "WSHeights", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            heightTex.SetPixelData(map.heights, 0);
            heightTex.Apply(true, true);
            Shader.SetGlobalTexture(IdHeightTex, heightTex);
            Shader.SetGlobalVector(IdHeightParams, new Vector4(map.invCell / map.hRes, 0.5f / map.hRes, 1f / map.hRes, map.cell));

            // Baked once per map: smooth normals and the light map (sun behind hills, occlusion, forests).
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            normalTex = TerrainBake.NormalMap(map);
            lightTex = TerrainBake.LightMap(map, Quality.ToSun);
            bakeMs = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            Shader.SetGlobalTexture(IdNormalTex, normalTex);
            Shader.SetGlobalTexture(IdLightTex, lightTex);
            Shader.SetGlobalVector(IdMapParams, new Vector4(map.size, 1f / map.size, 1f, fog.revealPlayer ? 0f : 1f));
            Log.Info("Terrain light baked in " + bakeMs.ToString("F0") + " ms (normals " + map.hRes + " px, light map " + Config.LightMapSize + " px)");

            fogTex = NewFogTexture("WSFog");
            fogPrevTex = NewFogTexture("WSFogPrev");
            fogPixels = new NativeArray<byte>(fog.cells * 2, Allocator.Persistent);
            fogSums = new NativeArray<byte>(fog.cells * 2, Allocator.Persistent);
            Shader.SetGlobalTexture(IdFogTex, fogTex);
            Shader.SetGlobalTexture(IdFogPrevTex, fogPrevTex);

            grid = WorldMeshes.TerrainGrid(Config.TerrainGridQuads);
            nodes = new NativeArray<float4>(2048, Allocator.Persistent);
            nodeBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, nodes.Length, 16);
            // Leaf nodes show the full resolution of the height field (one quad per nav cell).
            maxDepth = (int)math.round(math.log2(map.navRes / (float)Config.TerrainGridQuads));

            // Water: one big quad at the water level, reaching far beyond the map so the sea meets the horizon.
            waterObject = new GameObject("Water") { hideFlags = HideFlags.DontSave };
            float m = 30000f;
            var mesh = new Mesh { name = "WaterPlane", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(new[] { new Vector3(-m, 0f, -m), new Vector3(-m, 0f, map.size + m), new Vector3(map.size + m, 0f, map.size + m), new Vector3(map.size + m, 0f, -m) });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            waterObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = waterObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = RenderAssets.water;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            waterObject.transform.position = new Vector3(0f, Config.WaterLevel, 0f);
        }

        Texture2D NewFogTexture(string name)
        {
            // R = visible now, G = explored; both blurred over a few cells, so the edge is a soft line and not a staircase.
            var t = new Texture2D(fog.res, fog.res, TextureFormat.RG16, false, true)
            { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var black = new NativeArray<byte>(fog.cells * 2, Allocator.Temp);
            t.SetPixelData(black, 0);
            t.Apply(false);
            black.Dispose();
            return t;
        }

        /// <summary>Uploads the player's fog grid when it changed and advances the blend between the last two states.</summary>
        public void UpdateFog(float unscaledDeltaTime, float gameSpeed)
        {
            int v = fog.version[Types.Player];
            if (v != fogVersion)
            {
                fogVersion = v;
                Texture2D t = fogPrevTex; fogPrevTex = fogTex; fogTex = t;      // the old state becomes "previous"
                int radius = Config.FogBlurRadius;
                JobHandle rows = new FogBlurRowsJob
                {
                    visible = fog.visible, explored = fog.explored, sums = fogSums, offset = Types.Player * fog.cells, res = fog.res, radius = radius
                }.Schedule(fog.res, 32);
                new FogBlurColumnsJob { sums = fogSums, pixels = fogPixels, res = fog.res, radius = radius }.Schedule(fog.res, 32, rows).Complete();
                fogTex.SetPixelData(fogPixels, 0);
                fogTex.Apply(false);
                Shader.SetGlobalTexture(IdFogTex, fogTex);
                Shader.SetGlobalTexture(IdFogPrevTex, fogPrevTex);
                fogBlend = 0f;
            }
            // One fog refresh per faction every 0.2 s of game time: blend over that interval.
            float interval = Config.SimDt * Config.FogUpdateEveryTicks * Types.FactionCount;
            fogBlend = math.saturate(fogBlend + unscaledDeltaTime * math.max(gameSpeed, 0.25f) / interval);
            Shader.SetGlobalVector(IdMapParams, new Vector4(map.size, 1f / map.size, fogBlend, fog.revealPlayer ? 0f : 1f));
        }

        /// <summary>Selects the terrain nodes for this camera and submits the draw.</summary>
        public void Draw(Camera cam)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            nodeCount = 0;
            Select(0f, 0f, map.size, 0, cam.transform.position);
            if (nodeCount == 0) return;
            nodeBuffer.SetData(nodes, 0, 0, nodeCount);
            block.SetBuffer(IdNodes, nodeBuffer);
            var rp = new RenderParams(RenderAssets.terrain)
            {
                worldBounds = RenderAssets.Everywhere, matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true
            };
            Graphics.RenderMeshPrimitives(rp, grid, 0, nodeCount);
            RenderStats.submitted++;
        }

        void Select(float x, float z, float size, int depth, Vector3 camPos)
        {
            var bounds = new Bounds(new Vector3(x + size * 0.5f, 45f, z + size * 0.5f), new Vector3(size, 230f, size));
            if (!GeometryUtility.TestPlanesAABB(planes, bounds)) return;
            // Split while the camera is close compared to the node size (distance to the node's box, not its centre).
            float dx = math.max(math.max(x - camPos.x, camPos.x - (x + size)), 0f);
            float dz = math.max(math.max(z - camPos.z, camPos.z - (z + size)), 0f);
            float dy = math.max(camPos.y - 60f, 0f);
            float dist = math.sqrt(dx * dx + dy * dy + dz * dz);
            if (depth < maxDepth && dist < size * Config.TerrainLodFactor && nodeCount < nodes.Length - 4)
            {
                float h = size * 0.5f;
                Select(x, z, h, depth + 1, camPos); Select(x + h, z, h, depth + 1, camPos);
                Select(x, z + h, h, depth + 1, camPos); Select(x + h, z + h, h, depth + 1, camPos);
                return;
            }
            if (nodeCount < nodes.Length) nodes[nodeCount++] = new float4(x, z, size, depth);
        }

        public void Dispose()
        {
            ProcTextures.BindDefaults();
            if (heightTex != null) UnityEngine.Object.Destroy(heightTex);
            if (normalTex != null) UnityEngine.Object.Destroy(normalTex);
            if (lightTex != null) UnityEngine.Object.Destroy(lightTex);
            if (fogTex != null) UnityEngine.Object.Destroy(fogTex);
            if (fogPrevTex != null) UnityEngine.Object.Destroy(fogPrevTex);
            if (waterObject != null) UnityEngine.Object.Destroy(waterObject);
            if (grid != null) UnityEngine.Object.Destroy(grid);
            if (fogPixels.IsCreated) fogPixels.Dispose();
            if (fogSums.IsCreated) fogSums.Dispose();
            if (nodes.IsCreated) nodes.Dispose();
            nodeBuffer.Dispose();
        }
    }

    /// <summary>
    /// Fog grid -> texture, step 1 (W-16, V-15): for every cell the number of visible / explored cells in a
    /// horizontal window. Together with the column pass this is a box blur over (2 r + 1)^2 cells.
    /// </summary>
    [BurstCompile]
    public struct FogBlurRowsJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<byte> visible, explored;
        [NativeDisableParallelForRestriction] public NativeArray<byte> sums;
        public int offset, res, radius;

        public void Execute(int z)
        {
            int row = offset + z * res;
            for (int x = 0; x < res; x++)
            {
                int v = 0, e = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int i = row + math.clamp(x + k, 0, res - 1);
                    v += visible[i] != 0 ? 1 : 0;
                    e += explored[i] != 0 ? 1 : 0;
                }
                sums[(z * res + x) * 2] = (byte)v;
                sums[(z * res + x) * 2 + 1] = (byte)e;
            }
        }
    }

    /// <summary>Step 2: the vertical window, scaled to 0..255. R = visible now, G = explored.</summary>
    [BurstCompile]
    public struct FogBlurColumnsJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<byte> sums;
        [NativeDisableParallelForRestriction] public NativeArray<byte> pixels;
        public int res, radius;

        public void Execute(int z)
        {
            int window = (2 * radius + 1) * (2 * radius + 1);
            for (int x = 0; x < res; x++)
            {
                int v = 0, e = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int i = (math.clamp(z + k, 0, res - 1) * res + x) * 2;
                    v += sums[i];
                    e += sums[i + 1];
                }
                pixels[(z * res + x) * 2] = (byte)(v * 255 / window);
                pixels[(z * res + x) * 2 + 1] = (byte)(e * 255 / window);
            }
        }
    }
}
