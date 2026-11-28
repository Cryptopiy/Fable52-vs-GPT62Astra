using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>Direction byte stored per cell of a flow-field tile.</summary>
    public static class FlowDir
    {
        public const byte None = 255;     // blocked, outside the corridor or not reached
        public const byte Goal = 254;     // the goal cell itself
        public const int Steps = 240;     // 1.5 degree quantisation

        public static byte Encode(float2 d)
        {
            float a = math.atan2(d.y, d.x);
            if (a < 0f) a += math.PI * 2f;
            int s = (int)math.round(a * (Steps / (math.PI * 2f)));
            return (byte)(s >= Steps ? s - Steps : s);
        }

        public static void FillTable(NativeArray<float2> table)
        {
            for (int i = 0; i < 256; i++)
            {
                if (i >= Steps) { table[i] = float2.zero; continue; }
                float a = i * (math.PI * 2f / Steps);
                table[i] = new float2(math.cos(a), math.sin(a));
            }
        }
    }

    /// <summary>
    /// One background path computation, shared by a whole group of units (W-49, W-55):
    ///  1. Dijkstra over the region graph from the goal region (a few thousand nodes).
    ///  2. The sectors on the coarse routes of all start cells (+ one ring) form the corridor.
    ///  3. Bucket-queue Dijkstra on the 4.88 m grid, restricted to the corridor, from the goal cell.
    ///  4. One direction byte per corridor cell is written to the output tiles.
    /// The job only reads the nav layer and writes its own buffers, so it can run for many frames on a worker thread.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct FlowFieldJob : IJob
    {
        [ReadOnly] public NativeArray<byte> cost;
        [ReadOnly] public NativeArray<byte> regionLocal;
        [ReadOnly] public NativeArray<int> sectorRegionStart;
        [ReadOnly] public NativeArray<int> regionSector;
        [ReadOnly] public NativeArray<int> edgeStart;
        [ReadOnly] public NativeArray<int> edgeTo;
        [ReadOnly] public NativeArray<float> edgeCost;
        public int res, resShift, sectorsPerSide;
        public int wallPenalty;

        public int goalCell;
        [ReadOnly] public NativeArray<int> startCells;
        [ReadOnly] public NativeArray<byte> keepSectors;   // corridor of the previous version of this field (extension)

        public NativeArray<int> dist;            // scratch: res * res
        public NativeArray<byte> corridor;       // scratch: sectorCount
        public NativeList<int> outSectors;       // sector index of each output tile
        public NativeList<byte> outTiles;        // 1024 direction bytes per output tile

        const int Inf = 0x3FFFFFFF;

        int RegionOf(int cell)
        {
            int l = regionLocal[cell];
            if (l == 0) return -1;
            int x = cell & (res - 1), z = cell >> resShift;
            return sectorRegionStart[(z >> 5) * sectorsPerSide + (x >> 5)] + l - 1;
        }

        public void Execute()
        {
            outSectors.Clear(); outTiles.Clear();
            int sectorCount = sectorsPerSide * sectorsPerSide;
            for (int s = 0; s < sectorCount; s++) corridor[s] = keepSectors[s];

            int goalRegion = RegionOf(goalCell);
            if (goalRegion < 0) return;
            CoarseCorridor(goalRegion);

            // one ring of neighbour sectors: nearly optimal fine paths and slack for units pushed sideways
            var grown = new NativeArray<byte>(sectorCount, Allocator.Temp);
            for (int s = 0; s < sectorCount; s++)
            {
                if (corridor[s] == 0) continue;
                int sx = s % sectorsPerSide, sz = s / sectorsPerSide;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = sx + dx, nz = sz + dz;
                        if (nx >= 0 && nz >= 0 && nx < sectorsPerSide && nz < sectorsPerSide) grown[nz * sectorsPerSide + nx] = 1;
                    }
            }
            for (int s = 0; s < sectorCount; s++) corridor[s] = grown[s];
            grown.Dispose();

            FineDijkstra();
            WriteTiles();
        }

        /// <summary>Dijkstra over regions from the goal; marks the sectors along every start's coarse route.</summary>
        void CoarseCorridor(int goalRegion)
        {
            int n = regionSector.Length;
            var rDist = new NativeArray<float>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var rParent = new NativeArray<int>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var done = new NativeArray<byte>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) { rDist[i] = float.MaxValue; rParent[i] = -1; }

            // Binary heap of (float cost bits << 32 | region): positive floats order like their bit patterns.
            var heap = new NativeList<ulong>(1024, Allocator.Temp);
            rDist[goalRegion] = 0f;
            HeapPush(ref heap, 0f, goalRegion);
            while (heap.Length > 0)
            {
                ulong top = HeapPop(ref heap);
                int r = (int)(top & 0xFFFFFFFFu);
                if (done[r] != 0) continue;
                done[r] = 1;
                float d = rDist[r];
                for (int e = edgeStart[r]; e < edgeStart[r + 1]; e++)
                {
                    int to = edgeTo[e];
                    float nd = d + edgeCost[e];
                    if (nd < rDist[to]) { rDist[to] = nd; rParent[to] = r; HeapPush(ref heap, nd, to); }
                }
            }

            var walked = new NativeArray<byte>(n, Allocator.Temp);
            corridor[regionSector[goalRegion]] = 1;
            for (int i = 0; i < startCells.Length; i++)
            {
                int r = RegionOf(startCells[i]);
                if (r < 0 || done[r] == 0) continue;           // blocked start or other component
                while (r >= 0 && walked[r] == 0)
                {
                    walked[r] = 1;
                    corridor[regionSector[r]] = 1;
                    r = rParent[r];
                }
            }
            rDist.Dispose(); rParent.Dispose(); done.Dispose(); heap.Dispose(); walked.Dispose();
        }

        static void HeapPush(ref NativeList<ulong> heap, float key, int value)
        {
            ulong item = ((ulong)math.asuint(key) << 32) | (uint)value;
            heap.Add(item);
            int i = heap.Length - 1;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (heap[parent] <= item) break;
                heap[i] = heap[parent];
                i = parent;
            }
            heap[i] = item;
        }

        static ulong HeapPop(ref NativeList<ulong> heap)
        {
            ulong top = heap[0];
            int last = heap.Length - 1;
            ulong item = heap[last];
            heap.RemoveAtSwapBack(last);
            if (last > 0)
            {
                int i = 0;
                while (true)
                {
                    int child = i * 2 + 1;
                    if (child >= last) break;
                    if (child + 1 < last && heap[child + 1] < heap[child]) child++;
                    if (heap[child] >= item) break;
                    heap[i] = heap[child];
                    i = child;
                }
                heap[i] = item;
            }
            return top;
        }

        /// <summary>Dial's algorithm: integer step costs 10 / 14 (+ wall penalty) in 32 circular buckets.</summary>
        void FineDijkstra()
        {
            UnsafeUtility.MemSet(dist.GetUnsafePtr(), 0xFF, (long)dist.Length * 4);    // -1 = closed
            int sectorCount = sectorsPerSide * sectorsPerSide;
            for (int s = 0; s < sectorCount; s++)
            {
                if (corridor[s] == 0) continue;
                int bx = (s % sectorsPerSide) << 5, bz = (s / sectorsPerSide) << 5;
                for (int z = 0; z < 32; z++)
                {
                    int row = (bz + z) * res + bx;
                    for (int x = 0; x < 32; x++)
                        if (cost[row + x] != 0) dist[row + x] = Inf;
                }
            }
            if (dist[goalCell] != Inf) return;

            const int B = 32;
            var buckets = new NativeArray<UnsafeList<int>>(B, Allocator.Temp);
            for (int i = 0; i < B; i++) buckets[i] = new UnsafeList<int>(512, Allocator.Temp);

            dist[goalCell] = 0;
            var first = buckets[0]; first.Add(goalCell); buckets[0] = first;
            int pending = 1, d = 0;
            // Neighbour offsets: 4 orthogonal first, then 4 diagonals with the two cells that must be free (no corner cutting).
            while (pending > 0)
            {
                var bucket = buckets[d & (B - 1)];
                for (int i = 0; i < bucket.Length; i++)
                {
                    int c = bucket[i];
                    pending--;
                    if (dist[c] != d) continue;        // stale entry
                    Relax(c, c - 1, d, 10, ref buckets, ref pending);
                    Relax(c, c + 1, d, 10, ref buckets, ref pending);
                    Relax(c, c - res, d, 10, ref buckets, ref pending);
                    Relax(c, c + res, d, 10, ref buckets, ref pending);
                    bool l = cost[c - 1] != 0, r = cost[c + 1] != 0, dn = cost[c - res] != 0, up = cost[c + res] != 0;
                    if (l && dn) Relax(c, c - 1 - res, d, 14, ref buckets, ref pending);
                    if (r && dn) Relax(c, c + 1 - res, d, 14, ref buckets, ref pending);
                    if (l && up) Relax(c, c - 1 + res, d, 14, ref buckets, ref pending);
                    if (r && up) Relax(c, c + 1 + res, d, 14, ref buckets, ref pending);
                }
                bucket.Clear();
                buckets[d & (B - 1)] = bucket;
                d++;
            }
            for (int i = 0; i < B; i++) buckets[i].Dispose();
            buckets.Dispose();
        }

        void Relax(int from, int n, int d, int step, ref NativeArray<UnsafeList<int>> buckets, ref int pending)
        {
            int cur = dist[n];
            if (cur < 0) return;                                  // blocked or outside the corridor
            int nd = d + step + (cost[n] == 2 ? wallPenalty : 0);
            if (nd >= cur) return;
            dist[n] = nd;
            var b = buckets[nd & 31];
            b.Add(n);
            buckets[nd & 31] = b;
            pending++;
        }

        void WriteTiles()
        {
            int sectorCount = sectorsPerSide * sectorsPerSide;
            for (int s = 0; s < sectorCount; s++)
            {
                if (corridor[s] == 0) continue;
                outSectors.Add(s);
                int baseIndex = outTiles.Length;
                outTiles.ResizeUninitialized(baseIndex + 1024);
                int bx = (s % sectorsPerSide) << 5, bz = (s / sectorsPerSide) << 5;
                for (int z = 0; z < 32; z++)
                    for (int x = 0; x < 32; x++)
                        outTiles[baseIndex + (z << 5) + x] = DirectionAt((bz + z) * res + bx + x);
            }
        }

        bool Valid(int n) { int v = dist[n]; return v >= 0 && v < Inf; }

        byte DirectionAt(int c)
        {
            int v = dist[c];
            if (v < 0 || v >= Inf) return FlowDir.None;
            if (v == 0) return FlowDir.Goal;

            bool l = Valid(c - 1), r = Valid(c + 1), dn = Valid(c - res), up = Valid(c + res);
            bool ld = l && dn && Valid(c - 1 - res), rd = r && dn && Valid(c + 1 - res);
            bool lu = l && up && Valid(c - 1 + res), ru = r && up && Valid(c + 1 + res);
            if (l && r && dn && up && ld && rd && lu && ru)
            {
                // Open ground: the gradient of the integration field gives smooth any-angle directions.
                float2 g = new float2(dist[c - 1] - dist[c + 1], dist[c - res] - dist[c + res]);
                if (math.lengthsq(g) > 0.5f) return FlowDir.Encode(g);
            }
            // Next to obstacles: step to the cheapest reachable neighbour (never across a blocked corner).
            int best = v; float2 dir = float2.zero;
            if (l && dist[c - 1] < best) { best = dist[c - 1]; dir = new float2(-1, 0); }
            if (r && dist[c + 1] < best) { best = dist[c + 1]; dir = new float2(1, 0); }
            if (dn && dist[c - res] < best) { best = dist[c - res]; dir = new float2(0, -1); }
            if (up && dist[c + res] < best) { best = dist[c + res]; dir = new float2(0, 1); }
            if (ld && dist[c - 1 - res] < best) { best = dist[c - 1 - res]; dir = new float2(-1, -1); }
            if (rd && dist[c + 1 - res] < best) { best = dist[c + 1 - res]; dir = new float2(1, -1); }
            if (lu && dist[c - 1 + res] < best) { best = dist[c - 1 + res]; dir = new float2(-1, 1); }
            if (ru && dist[c + 1 + res] < best) { best = dist[c + 1 + res]; dir = new float2(1, 1); }
            return best < v ? FlowDir.Encode(dir) : FlowDir.None;
        }
    }
}
