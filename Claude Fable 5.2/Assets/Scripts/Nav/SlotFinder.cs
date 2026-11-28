using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Arrival layout of a group order (W-30, W-49): a best-first flood from the goal cell over passable cells,
    /// ordered by distance to the clicked point, emits one slot per lattice position. The result is a formation-free
    /// blob that wraps around obstacles and is already sorted "nearest to the destination first".
    /// The flood runs as a Burst job (called synchronously): thousands of slots cost well under a millisecond.
    /// </summary>
    public sealed class SlotFinder : System.IDisposable
    {
        NativeArray<byte> visited;          // one byte per nav cell, zero outside of a running search
        NativeList<int> touched;
        NativeList<ulong> heap;
        NativeList<float2> output;
        readonly NavSystem nav;

        public SlotFinder(NavSystem nav)
        {
            this.nav = nav;
            visited = new NativeArray<byte>(nav.ground.res * nav.ground.res, Allocator.Persistent);
            touched = new NativeList<int>(4096, Allocator.Persistent);
            heap = new NativeList<ulong>(4096, Allocator.Persistent);
            output = new NativeList<float2>(1024, Allocator.Persistent);
        }

        /// <summary>
        /// Appends up to `count` slot positions around goalCell to `slots`. `spacing` is the wanted distance between
        /// neighbouring units in metres. Works for the ground and the naval layer.
        /// </summary>
        public void Find(int layerIndex, int goalCell, float2 target, int count, float spacing, List<float2> slots)
        {
            NavLayer L = nav.Layer(layerIndex);
            MapData map = nav.map;
            if (goalCell < 0 || L.cost[goalCell] == 0 || count <= 0) return;
            // Small units share a nav cell (2x2 sub-slots); bigger ones use every step-th cell of a lattice.
            bool sub = spacing < map.cell * 0.75f;
            int step = sub ? 1 : math.max(1, (int)math.round(spacing / map.cell));
            new SlotFindJob
            {
                cost = L.cost, res = L.res, resShift = L.resShift, cell = map.cell, goalCell = goalCell, target = target * map.invCell,
                count = count, step = step, sub = sub, limit = count * step * step * 6 + 4000,
                visited = visited, touched = touched, heap = heap, slots = output
            }.Run();
            for (int i = 0; i < output.Length; i++) slots.Add(output[i]);
        }

        /// <summary>Slots for aircraft: a plain hexagonal spiral around the target (no obstacles in the air).</summary>
        public static void FindAir(MapData map, float2 target, int count, float spacing, List<float2> slots)
        {
            slots.Add(map.ClampToMap(target, 20f));
            int ring = 1;
            while (slots.Count < count)
            {
                // Walk the six edges of hex ring `ring`.
                float2 p = target + new float2(spacing * ring, 0f);
                for (int side = 0; side < 6 && slots.Count < count; side++)
                {
                    float a = math.radians(120f + side * 60f);
                    float2 dir = new float2(math.cos(a), math.sin(a)) * spacing;
                    for (int k = 0; k < ring && slots.Count < count; k++)
                    {
                        slots.Add(map.ClampToMap(p, 20f));
                        p += dir;
                    }
                }
                ring++;
            }
        }

        public void Dispose()
        {
            visited.Dispose(); touched.Dispose(); heap.Dispose(); output.Dispose();
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public struct SlotFindJob : IJob
    {
        [ReadOnly] public NativeArray<byte> cost;
        public NativeArray<byte> visited;
        public NativeList<int> touched;
        public NativeList<ulong> heap;
        public NativeList<float2> slots;
        public int res, resShift, goalCell, count, step, limit;
        public float cell;
        public float2 target;       // in cell units
        public bool sub;

        public void Execute()
        {
            slots.Clear(); heap.Clear(); touched.Clear();
            int gx = goalCell & (res - 1), gz = goalCell >> resShift;
            Push(0f, goalCell);
            visited[goalCell] = 1; touched.Add(goalCell);
            int produced = 0, expanded = 0;
            float q = cell * 0.25f;
            while (heap.Length > 0 && produced < count && expanded < limit)
            {
                int c = Pop();
                expanded++;
                int x = c & (res - 1), z = c >> resShift;
                float2 centre = new float2((x + 0.5f) * cell, (z + 0.5f) * cell);
                if (sub)
                {
                    for (int k = 0; k < 4 && produced < count; k++)
                    {
                        slots.Add(centre + new float2((k & 1) == 0 ? -q : q, (k & 2) == 0 ? -q : q));
                        produced++;
                    }
                }
                else if ((x - gx) % step == 0 && (z - gz) % step == 0)
                {
                    slots.Add(centre);
                    produced++;
                }
                // Border cells are always blocked, so the four neighbours of a passable cell are inside the grid.
                Visit(c - 1); Visit(c + 1); Visit(c - res); Visit(c + res);
            }
            for (int i = 0; i < touched.Length; i++) visited[touched[i]] = 0;
        }

        void Visit(int n)
        {
            if (cost[n] == 0 || visited[n] != 0) return;
            visited[n] = 1;
            touched.Add(n);
            float2 p = new float2((n & (res - 1)) + 0.5f, (n >> resShift) + 0.5f);
            Push(math.distancesq(p, target), n);
        }

        void Push(float key, int value)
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

        int Pop()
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
            return (int)(top & 0xFFFFFFFFu);
        }
    }
}
