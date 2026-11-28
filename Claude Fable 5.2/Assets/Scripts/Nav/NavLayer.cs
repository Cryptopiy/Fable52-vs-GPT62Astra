using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Navigation data of one movement class (ground or naval): a per-cell cost grid plus the sector/region graph
    /// built on top of it. Sectors are 32x32 cells; a region is one 4-connected passable blob inside one sector.
    /// </summary>
    public sealed class NavLayer : IDisposable
    {
        public int res, resShift, sectorsPerSide, sectorCount;
        public NativeArray<byte> cost;              // 0 = blocked, 1 = open, 2 = open but next to an obstacle
        public NativeArray<byte> regionLocal;       // region id inside the sector, 0 = blocked
        public NativeArray<int> sectorRegionCount;  // regions per sector
        public NativeArray<int> sectorRegionStart;  // prefix sum, sectorCount + 1 entries
        public NativeList<float2> regionCenter;     // cell-space centre of each region
        public NativeList<int> regionSector;
        public NativeList<int> regionSize;          // cells
        public NativeList<int> regionComp;          // connected component id (1..)
        public NativeList<int> edgeStart;           // CSR adjacency, regionCount + 1 entries
        public NativeList<int> edgeTo;
        public NativeList<float> edgeCost;
        public NativeList<int> compSize;            // cells per component, index = component id
        public int version;                         // bumped on every rebuild

        public int RegionCount { get { return regionCenter.Length; } }

        public NavLayer(int res)
        {
            this.res = res;
            resShift = (int)math.round(math.log2(res));
            sectorsPerSide = res / Config.NavSectorCells;
            sectorCount = sectorsPerSide * sectorsPerSide;
            cost = new NativeArray<byte>(res * res, Allocator.Persistent);
            regionLocal = new NativeArray<byte>(res * res, Allocator.Persistent);
            sectorRegionCount = new NativeArray<int>(sectorCount, Allocator.Persistent);
            sectorRegionStart = new NativeArray<int>(sectorCount + 1, Allocator.Persistent);
            regionCenter = new NativeList<float2>(4096, Allocator.Persistent);
            regionSector = new NativeList<int>(4096, Allocator.Persistent);
            regionSize = new NativeList<int>(4096, Allocator.Persistent);
            regionComp = new NativeList<int>(4096, Allocator.Persistent);
            edgeStart = new NativeList<int>(4096, Allocator.Persistent);
            edgeTo = new NativeList<int>(16384, Allocator.Persistent);
            edgeCost = new NativeList<float>(16384, Allocator.Persistent);
            compSize = new NativeList<int>(64, Allocator.Persistent);
        }

        public int SectorOfCell(int cell)
        {
            int x = cell & (res - 1), z = cell >> resShift;
            return (z >> 5) * sectorsPerSide + (x >> 5);
        }

        /// <summary>Global region index of a cell, or -1 when the cell is blocked.</summary>
        public int RegionOfCell(int cell)
        {
            int l = regionLocal[cell];
            return l == 0 ? -1 : sectorRegionStart[SectorOfCell(cell)] + l - 1;
        }

        public int ComponentOfCell(int cell)
        {
            int r = RegionOfCell(cell);
            return r < 0 ? 0 : regionComp[r];
        }

        public bool Passable(int cell) { return cost[cell] != 0; }

        public void Dispose()
        {
            cost.Dispose(); regionLocal.Dispose(); sectorRegionCount.Dispose(); sectorRegionStart.Dispose();
            regionCenter.Dispose(); regionSector.Dispose(); regionSize.Dispose(); regionComp.Dispose();
            edgeStart.Dispose(); edgeTo.Dispose(); edgeCost.Dispose(); compSize.Dispose();
        }
    }

    /// <summary>cost = 0 where blocked, 2 next to a blocked cell (8-neighbourhood), else 1. Only rows z0..z1 are written.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct CostGridJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<byte> blocked;   // != 0 = blocked
        [NativeDisableParallelForRestriction] public NativeArray<byte> cost;
        public int res, x0, x1, zBase;

        public void Execute(int index)
        {
            int z = zBase + index;
            for (int x = x0; x <= x1; x++)
            {
                int i = z * res + x;
                if (blocked[i] != 0) { cost[i] = 0; continue; }
                byte near = 0;
                for (int dz = -1; dz <= 1; dz++)
                {
                    int zz = z + dz;
                    if (zz < 0 || zz >= res) { near = 1; continue; }
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx;
                        if (xx < 0 || xx >= res || blocked[zz * res + xx] != 0) near = 1;
                    }
                }
                cost[i] = (byte)(near != 0 ? 2 : 1);
            }
        }
    }

    /// <summary>Flood-fills the passable cells of each listed sector into local regions (4-connectivity).</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct SectorRegionsJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int> sectors;    // sector indices to rebuild
        [ReadOnly] public NativeArray<byte> cost;
        [NativeDisableParallelForRestriction] public NativeArray<byte> regionLocal;
        [NativeDisableParallelForRestriction] public NativeArray<int> sectorRegionCount;
        public int res, sectorsPerSide;

        public void Execute(int index)
        {
            int s = sectors[index];
            int bx = (s % sectorsPerSide) << 5, bz = (s / sectorsPerSide) << 5;
            for (int z = 0; z < 32; z++)
                for (int x = 0; x < 32; x++)
                    regionLocal[(bz + z) * res + bx + x] = 0;

            var stack = new NativeArray<int>(1024, Allocator.Temp);
            int next = 1;
            for (int z = 0; z < 32; z++)
                for (int x = 0; x < 32; x++)
                {
                    int c = (bz + z) * res + bx + x;
                    if (cost[c] == 0 || regionLocal[c] != 0) continue;
                    // More than 254 blobs in one sector cannot happen with sealed pockets; clamp to stay in a byte anyway.
                    byte id = (byte)math.min(next, 254);
                    next++;
                    int top = 0;
                    stack[top++] = (z << 5) | x;
                    regionLocal[c] = id;
                    while (top > 0)
                    {
                        int l = stack[--top];
                        int lx = l & 31, lz = l >> 5;
                        if (lx > 0) Push(bx, bz, lx - 1, lz, id, ref stack, ref top);
                        if (lx < 31) Push(bx, bz, lx + 1, lz, id, ref stack, ref top);
                        if (lz > 0) Push(bx, bz, lx, lz - 1, id, ref stack, ref top);
                        if (lz < 31) Push(bx, bz, lx, lz + 1, id, ref stack, ref top);
                    }
                }
            sectorRegionCount[s] = math.min(next - 1, 254);
            stack.Dispose();
        }

        void Push(int bx, int bz, int lx, int lz, byte id, ref NativeArray<int> stack, ref int top)
        {
            int c = (bz + lz) * res + bx + lx;
            if (cost[c] == 0 || regionLocal[c] != 0) return;
            regionLocal[c] = id;
            stack[top++] = (lz << 5) | lx;
        }
    }

    /// <summary>Builds the region list, the CSR adjacency between regions of neighbouring sectors and the components.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct RegionGraphJob : IJob
    {
        [ReadOnly] public NativeArray<byte> regionLocal;
        [ReadOnly] public NativeArray<int> sectorRegionCount;
        public NativeArray<int> sectorRegionStart;
        public NativeList<float2> regionCenter;
        public NativeList<int> regionSector, regionSize, regionComp, edgeStart, edgeTo, compSize;
        public NativeList<float> edgeCost;
        public int res, sectorsPerSide;

        public void Execute()
        {
            int sectorCount = sectorsPerSide * sectorsPerSide;
            int total = 0;
            for (int s = 0; s < sectorCount; s++) { sectorRegionStart[s] = total; total += sectorRegionCount[s]; }
            sectorRegionStart[sectorCount] = total;

            regionCenter.ResizeUninitialized(total); regionSector.ResizeUninitialized(total);
            regionSize.ResizeUninitialized(total); regionComp.ResizeUninitialized(total);
            for (int r = 0; r < total; r++) { regionCenter[r] = float2.zero; regionSize[r] = 0; regionComp[r] = 0; }

            // centres and sizes
            for (int s = 0; s < sectorCount; s++)
            {
                int start = sectorRegionStart[s];
                if (sectorRegionCount[s] == 0) continue;
                int bx = (s % sectorsPerSide) << 5, bz = (s / sectorsPerSide) << 5;
                for (int z = 0; z < 32; z++)
                    for (int x = 0; x < 32; x++)
                    {
                        int l = regionLocal[(bz + z) * res + bx + x];
                        if (l == 0) continue;
                        int r = start + l - 1;
                        regionCenter[r] += new float2(bx + x + 0.5f, bz + z + 0.5f);
                        regionSize[r] += 1;
                        regionSector[r] = s;
                    }
            }
            for (int r = 0; r < total; r++) regionCenter[r] /= math.max(1, regionSize[r]);

            // edges across the right and upper border of every sector
            var pairs = new NativeList<int2>(total * 3 + 16, Allocator.Temp);
            for (int s = 0; s < sectorCount; s++)
            {
                int sx = s % sectorsPerSide, sz = s / sectorsPerSide;
                int bx = sx << 5, bz = sz << 5;
                if (sx + 1 < sectorsPerSide)
                {
                    int startA = sectorRegionStart[s], startB = sectorRegionStart[s + 1];
                    int2 last = new int2(-1, -1);
                    for (int z = 0; z < 32; z++)
                    {
                        int a = regionLocal[(bz + z) * res + bx + 31], b = regionLocal[(bz + z) * res + bx + 32];
                        if (a == 0 || b == 0) { last = new int2(-1, -1); continue; }
                        var p = new int2(startA + a - 1, startB + b - 1);
                        if (!p.Equals(last)) { pairs.Add(p); last = p; }
                    }
                }
                if (sz + 1 < sectorsPerSide)
                {
                    int startA = sectorRegionStart[s], startB = sectorRegionStart[s + sectorsPerSide];
                    int2 last = new int2(-1, -1);
                    for (int x = 0; x < 32; x++)
                    {
                        int a = regionLocal[(bz + 31) * res + bx + x], b = regionLocal[(bz + 32) * res + bx + x];
                        if (a == 0 || b == 0) { last = new int2(-1, -1); continue; }
                        var p = new int2(startA + a - 1, startB + b - 1);
                        if (!p.Equals(last)) { pairs.Add(p); last = p; }
                    }
                }
            }

            // CSR
            edgeStart.ResizeUninitialized(total + 1);
            for (int r = 0; r <= total; r++) edgeStart[r] = 0;
            for (int i = 0; i < pairs.Length; i++) { edgeStart[pairs[i].x + 1]++; edgeStart[pairs[i].y + 1]++; }
            for (int r = 0; r < total; r++) edgeStart[r + 1] += edgeStart[r];
            edgeTo.ResizeUninitialized(pairs.Length * 2);
            edgeCost.ResizeUninitialized(pairs.Length * 2);
            var fill = new NativeArray<int>(total, Allocator.Temp);
            for (int i = 0; i < pairs.Length; i++)
            {
                int a = pairs[i].x, b = pairs[i].y;
                float c = math.max(1f, math.distance(regionCenter[a], regionCenter[b]));
                int ia = edgeStart[a] + fill[a]++; edgeTo[ia] = b; edgeCost[ia] = c;
                int ib = edgeStart[b] + fill[b]++; edgeTo[ib] = a; edgeCost[ib] = c;
            }

            // connected components
            compSize.Clear(); compSize.Add(0);
            var stack = new NativeList<int>(1024, Allocator.Temp);
            for (int r0 = 0; r0 < total; r0++)
            {
                if (regionComp[r0] != 0) continue;
                int id = compSize.Length, cells = 0;
                regionComp[r0] = id; stack.Add(r0);
                while (stack.Length > 0)
                {
                    int r = stack[stack.Length - 1];
                    stack.RemoveAtSwapBack(stack.Length - 1);
                    cells += regionSize[r];
                    for (int e = edgeStart[r]; e < edgeStart[r + 1]; e++)
                    {
                        int n = edgeTo[e];
                        if (regionComp[n] == 0) { regionComp[n] = id; stack.Add(n); }
                    }
                }
                compSize.Add(cells);
            }
            pairs.Dispose(); fill.Dispose(); stack.Dispose();
        }
    }
}
