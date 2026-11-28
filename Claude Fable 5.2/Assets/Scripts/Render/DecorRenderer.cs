using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    /// <summary>
    /// Trees and rocks (W-03, V-07): all instances live in one static GPU buffer. Every instance gets one of three
    /// visual variants of its map shape, its own size, rotation and colour tint. Each frame only the 16x16 chunks
    /// are tested against the frustum; the indices of visible instances are written per (variant, LOD) and drawn
    /// with one instanced call each. Far trees use a few triangles, so the whole 10x10 km forest stays cheap (W-07);
    /// beyond the cull distance the terrain shader paints the forest as a dark mass.
    /// </summary>
    public sealed class DecorRenderer : IDisposable
    {
        const int Chunks = 16;
        const int Shapes = DecorMeshes.Shapes;
        readonly MapData map;
        readonly GraphicsBuffer instanceBuffer, visibleBuffer;
        NativeArray<int> sorted;                 // instance indices grouped by (chunk, shape)
        NativeArray<uint> visible;               // per frame: indices to draw, grouped by (shape, lod)
        readonly int[] rangeStart = new int[Chunks * Chunks * Shapes + 1];
        readonly int[] drawStart = new int[Shapes * 2], drawCount = new int[Shapes * 2];
        readonly int[] chunkLod = new int[Chunks * Chunks];
        readonly MaterialPropertyBlock[] blocks = new MaterialPropertyBlock[Shapes * 2];
        readonly Plane[] planes = new Plane[6];
        readonly int total;
        public int VisibleCount { get; private set; }
        public int NearCount { get; private set; }

        static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
            return x;
        }

        public DecorRenderer(MapData map)
        {
            this.map = map;
            total = map.trees.Length + map.rocks.Length;
            int cap = math.max(total, 1);
            var data = new NativeArray<UnitInstance>(cap, Allocator.Temp);
            var chunkOf = new NativeArray<int>(cap, Allocator.Temp);
            var counts = new int[Chunks * Chunks * Shapes];
            for (int i = 0; i < total; i++)
            {
                bool tree = i < map.trees.Length;
                DecorInstance d = tree ? map.trees[i] : map.rocks[i - map.trees.Length];
                // variant and tint come from the position, so the mirrored halves of the map do not look copied
                uint h = Hash((uint)(d.pos.x * 7.31f) * 73856093u ^ (uint)(d.pos.z * 5.17f) * 19349663u);
                int variant = (int)(h % DecorMeshes.Variants);
                float r1 = ((h >> 8) & 255) / 255f, r2 = ((h >> 16) & 255) / 255f, r3 = (h >> 24) / 255f;
                Color tint;
                float scale;
                if (tree)
                {
                    // from fresh green to a tired olive, some trees darker than others
                    float bright = 0.40f + 0.18f * r1;
                    tint = new Color(bright * (0.92f + 0.30f * r2), bright * (1.04f - 0.06f * r2), bright * (0.92f - 0.2f * r2));
                    scale = d.scale * DecorMeshes.TreeVisualScale * (0.9f + 0.2f * r3);
                }
                else
                {
                    float bright = 0.44f + 0.12f * r1;
                    tint = new Color(bright * (1f + 0.06f * r2), bright, bright * (1f - 0.08f * r2));
                    scale = d.scale / DecorMeshes.RockModelRadius;
                }
                data[i] = new UnitInstance { pos = d.pos, yaw = d.yaw + r3 * 6.283f, scale = scale, color = RenderAssets.Pack(tint, 1f), move = r1 };
                int cx = math.clamp((int)(d.pos.x / map.size * Chunks), 0, Chunks - 1), cz = math.clamp((int)(d.pos.z / map.size * Chunks), 0, Chunks - 1);
                int key = (cz * Chunks + cx) * Shapes + d.shape * DecorMeshes.Variants + variant;
                chunkOf[i] = key;
                counts[key]++;
            }
            int run = 0;
            for (int k = 0; k < counts.Length; k++) { rangeStart[k] = run; run += counts[k]; counts[k] = 0; }
            rangeStart[counts.Length] = run;
            sorted = new NativeArray<int>(cap, Allocator.Persistent);
            for (int i = 0; i < total; i++) { int key = chunkOf[i]; sorted[rangeStart[key] + counts[key]++] = i; }
            visible = new NativeArray<uint>(cap, Allocator.Persistent);
            instanceBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, cap, UnitInstance.Stride);
            instanceBuffer.SetData(data);
            visibleBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, cap, 4);
            for (int k = 0; k < blocks.Length; k++) blocks[k] = new MaterialPropertyBlock();
            data.Dispose(); chunkOf.Dispose();
        }

        public void Draw(Camera cam, bool shadows)
        {
            if (total == 0) return;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            Vector3 camPos = cam.transform.position;
            float chunkSize = map.size / Chunks;
            Config.GraphicsPreset q = Quality.Current;

            // pass 1: which chunks are visible and at which level of detail
            for (int c = 0; c < Chunks * Chunks; c++)
            {
                float x = (c % Chunks) * chunkSize, z = (c / Chunks) * chunkSize;
                var bounds = new Bounds(new Vector3(x + chunkSize * 0.5f, 50f, z + chunkSize * 0.5f), new Vector3(chunkSize + 16f, 260f, chunkSize + 16f));
                if (!GeometryUtility.TestPlanesAABB(planes, bounds)) { chunkLod[c] = -1; continue; }
                float dist = math.sqrt(bounds.SqrDistance(camPos));
                chunkLod[c] = dist > q.decorCullDistance ? -1 : (dist > q.treeLodDistance ? 1 : 0);
            }
            // pass 2: copy the index ranges, grouped by (shape, lod)
            int write = 0, nearCount = 0;
            for (int shape = 0; shape < Shapes; shape++)
                for (int lod = 0; lod < 2; lod++)
                {
                    int slot = shape * 2 + lod;
                    drawStart[slot] = write;
                    for (int c = 0; c < Chunks * Chunks; c++)
                    {
                        if (chunkLod[c] != lod) continue;
                        int key = c * Shapes + shape, n = rangeStart[key + 1] - rangeStart[key];
                        for (int k = 0; k < n; k++) visible[write + k] = (uint)sorted[rangeStart[key] + k];
                        write += n;
                    }
                    drawCount[slot] = write - drawStart[slot];
                    if (lod == 0) nearCount += drawCount[slot];
                }
            VisibleCount = write;
            NearCount = nearCount;
            if (write == 0) return;
            visibleBuffer.SetData(visible, 0, 0, write);

            for (int slot = 0; slot < Shapes * 2; slot++)
            {
                if (drawCount[slot] == 0) continue;
                int shape = slot / 2, lod = slot % 2;
                MaterialPropertyBlock b = blocks[slot];
                b.SetBuffer(RenderAssets.IdInstances, instanceBuffer);
                b.SetBuffer(RenderAssets.IdVisible, visibleBuffer);
                b.SetInt(RenderAssets.IdInstanceBase, drawStart[slot]);
                var rp = new RenderParams(RenderAssets.decor)
                {
                    worldBounds = RenderAssets.Everywhere, matProps = b, receiveShadows = true,
                    shadowCastingMode = (shadows && lod == 0) ? ShadowCastingMode.On : ShadowCastingMode.Off
                };
                Graphics.RenderMeshPrimitives(rp, lod == 0 ? DecorMeshes.near[shape] : DecorMeshes.far[shape], 0, drawCount[slot]);
                RenderStats.submitted++;
            }
        }

        public void Dispose()
        {
            if (sorted.IsCreated) sorted.Dispose();
            if (visible.IsCreated) visible.Dispose();
            instanceBuffer.Dispose();
            visibleBuffer.Dispose();
        }
    }
}
