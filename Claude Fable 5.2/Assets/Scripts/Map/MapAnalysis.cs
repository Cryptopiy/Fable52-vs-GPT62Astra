using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>Per-cell base flags from the height field: water, steep slope (W-04), map edge (W-08), deep water for ships.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct CellFlagsJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float> heights;
        public int hRes, navRes;
        public float cell, maxSlopeTan, wadeDepth, draft;
        [NativeDisableParallelForRestriction] public NativeArray<byte> navGround;
        [NativeDisableParallelForRestriction] public NativeArray<byte> navalRaw;   // 0 = deep enough for ships
        [NativeDisableParallelForRestriction] public NativeArray<byte> waterMask;  // 1 = water surface visible (h < 0)

        public void Execute(int z)
        {
            float inv2 = 1f / (2f * cell);
            for (int x = 0; x < navRes; x++)
            {
                int hi = z * hRes + x;
                float h00 = heights[hi], h10 = heights[hi + 1], h01 = heights[hi + hRes], h11 = heights[hi + hRes + 1];
                float avg = (h00 + h10 + h01 + h11) * 0.25f;
                float gx = ((h10 + h11) - (h00 + h01)) * inv2;
                float gz = ((h01 + h11) - (h00 + h10)) * inv2;
                bool edge = x == 0 || z == 0 || x == navRes - 1 || z == navRes - 1;
                byte f = 0;
                if (avg < -wadeDepth) f |= NavFlag.Water;
                else if (gx * gx + gz * gz > maxSlopeTan * maxSlopeTan) f |= NavFlag.Slope;
                if (edge) f |= NavFlag.Edge;
                int i = z * navRes + x;
                navGround[i] = f;
                float hMax = math.max(math.max(h00, h10), math.max(h01, h11));
                navalRaw[i] = (byte)((hMax < -draft && !edge) ? 0 : 1);
                waterMask[i] = (byte)(avg < 0f ? 1 : 0);
            }
        }
    }

    /// <summary>Grows the blocked set of a 0/1 grid by `radius` cells (separable box dilation). Used as ship hull clearance.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct DilateBlockedJob : IJob
    {
        [ReadOnly] public NativeArray<byte> src;
        public NativeArray<byte> tmp;
        public NativeArray<byte> dst;
        public int res, radius;

        public void Execute()
        {
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    byte b = 0;
                    int x0 = math.max(0, x - radius), x1 = math.min(res - 1, x + radius);
                    for (int k = x0; k <= x1; k++) b |= src[z * res + k];
                    tmp[z * res + x] = b;
                }
            for (int z = 0; z < res; z++)
            {
                int z0 = math.max(0, z - radius), z1 = math.min(res - 1, z + radius);
                for (int x = 0; x < res; x++)
                {
                    byte b = 0;
                    for (int k = z0; k <= z1; k++) b |= tmp[k * res + x];
                    dst[z * res + x] = b;
                }
            }
        }
    }

    /// <summary>
    /// 4-connected component labelling of all cells where member[i] == 1.
    /// labels: 0 = not a member, 1.. = component id. sizes / border are indexed by id (index 0 unused).
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct LabelJob : IJob
    {
        [ReadOnly] public NativeArray<byte> member;
        public NativeArray<int> labels;
        public NativeList<int> sizes;
        public NativeList<byte> border;
        public int res;

        public void Execute()
        {
            for (int i = 0; i < labels.Length; i++) labels[i] = 0;
            sizes.Clear(); border.Clear();
            sizes.Add(0); border.Add(0);
            var stack = new NativeList<int>(4096, Allocator.Temp);
            int next = 1;
            for (int start = 0; start < labels.Length; start++)
            {
                if (member[start] == 0 || labels[start] != 0) continue;
                int id = next++;
                int count = 0; byte touches = 0;
                labels[start] = id;
                stack.Add(start);
                while (stack.Length > 0)
                {
                    int c = stack[stack.Length - 1];
                    stack.RemoveAtSwapBack(stack.Length - 1);
                    count++;
                    int x = c % res, z = c / res;
                    if (x == 0 || z == 0 || x == res - 1 || z == res - 1) touches = 1;
                    if (x > 0) Visit(c - 1, id, ref stack);
                    if (x < res - 1) Visit(c + 1, id, ref stack);
                    if (z > 0) Visit(c - res, id, ref stack);
                    if (z < res - 1) Visit(c + res, id, ref stack);
                }
                sizes.Add(count); border.Add(touches);
            }
            stack.Dispose();
        }

        void Visit(int n, int id, ref NativeList<int> stack)
        {
            if (member[n] == 0 || labels[n] != 0) return;
            labels[n] = id;
            stack.Add(n);
        }
    }

    /// <summary>Breadth-first distance (in cells, capped) from every cell to the nearest source cell.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct GridDistanceJob : IJob
    {
        [ReadOnly] public NativeArray<int> comp;   // source cells: comp[i] == sourceId
        public int sourceId;
        public NativeArray<byte> dist;
        public int res, cap;

        public void Execute()
        {
            var frontier = new NativeList<int>(65536, Allocator.Temp);
            var next = new NativeList<int>(65536, Allocator.Temp);
            for (int i = 0; i < dist.Length; i++)
            {
                if (comp[i] == sourceId) { dist[i] = 0; frontier.Add(i); }
                else dist[i] = 255;
            }
            for (int d = 1; d <= cap && frontier.Length > 0; d++)
            {
                next.Clear();
                for (int k = 0; k < frontier.Length; k++)
                {
                    int c = frontier[k];
                    int x = c % res, z = c / res;
                    if (x > 0 && dist[c - 1] == 255) { dist[c - 1] = (byte)d; next.Add(c - 1); }
                    if (x < res - 1 && dist[c + 1] == 255) { dist[c + 1] = (byte)d; next.Add(c + 1); }
                    if (z > 0 && dist[c - res] == 255) { dist[c - res] = (byte)d; next.Add(c - res); }
                    if (z < res - 1 && dist[c + res] == 255) { dist[c + res] = (byte)d; next.Add(c + res); }
                }
                var t = frontier; frontier = next; next = t;
            }
            frontier.Dispose(); next.Dispose();
        }
    }

    /// <summary>member[i] = 1 where the ground grid is passable (flags == 0).</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct PassableMaskJob : IJob
    {
        [ReadOnly] public NativeArray<byte> flags;
        public NativeArray<byte> member;
        public void Execute() { for (int i = 0; i < flags.Length; i++) member[i] = (byte)(flags[i] == 0 ? 1 : 0); }
    }

    /// <summary>Sets the Sealed flag on every passable cell whose component is smaller than minCells.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct SealPocketsJob : IJob
    {
        [ReadOnly] public NativeArray<int> labels;
        [ReadOnly] public NativeList<int> sizes;
        public NativeArray<byte> flags;
        public int minCells;
        public void Execute()
        {
            for (int i = 0; i < flags.Length; i++)
            {
                int id = labels[i];
                if (id != 0 && sizes[id] < minCells) flags[i] |= NavFlag.Sealed;
            }
        }
    }
}
