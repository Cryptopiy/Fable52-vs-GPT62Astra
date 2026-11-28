using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Uniform grids rebuilt every tick by counting sort (O(units + cells), no allocation):
    ///  - collision grid (19.5 m cells): every surface entity, used for soft collisions and splash damage;
    ///  - target grids (39 m cells), one per faction: every entity, used for target acquisition and area queries.
    /// Layout: start has cells + 2 entries; after the build the items of cell c are items[start[c] .. start[c + 1]).
    /// </summary>
    public sealed class SpatialGrids : IDisposable
    {
        public readonly int colRes, tgtRes;
        public readonly float colInv, tgtInv;       // cells per metre
        public readonly int tgtStride;              // entries per faction in tgtStart
        public NativeArray<int> colStart, colItems;
        public NativeArray<int> tgtStart, tgtItems; // faction f uses [f * tgtStride ...] and [f * capacity ...]
        public readonly int capacity;

        public SpatialGrids(MapData map, int capacity)
        {
            this.capacity = capacity;
            colRes = map.navRes / 4;
            tgtRes = map.navRes / 8;
            colInv = colRes / map.size;
            tgtInv = tgtRes / map.size;
            tgtStride = tgtRes * tgtRes + 2;
            colStart = new NativeArray<int>(colRes * colRes + 2, Allocator.Persistent);
            colItems = new NativeArray<int>(capacity, Allocator.Persistent);
            tgtStart = new NativeArray<int>(tgtStride * Types.FactionCount, Allocator.Persistent);
            tgtItems = new NativeArray<int>(capacity * Types.FactionCount, Allocator.Persistent);
        }

        public JobHandle ScheduleBuild(UnitStore u, SimTables tables, JobHandle dep)
        {
            var col = new BuildCollisionGridJob
            {
                alive = u.alive, type = u.type, pos = u.pos, stats = tables.stats, count = u.highWater,
                res = colRes, inv = colInv, start = colStart, items = colItems
            }.Schedule(dep);
            var tgt = new BuildTargetGridsJob
            {
                alive = u.alive, faction = u.faction, pos = u.pos, count = u.highWater,
                res = tgtRes, inv = tgtInv, stride = tgtStride, capacity = capacity, start = tgtStart, items = tgtItems
            }.Schedule(dep);
            return JobHandle.CombineDependencies(col, tgt);
        }

        public void Dispose()
        {
            colStart.Dispose(); colItems.Dispose(); tgtStart.Dispose(); tgtItems.Dispose();
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct BuildCollisionGridJob : IJob
    {
        [ReadOnly] public NativeArray<byte> alive, type;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<UnitStats> stats;
        public int count, res;
        public float inv;
        public NativeArray<int> start;
        public NativeArray<int> items;

        public void Execute()
        {
            Unity.Collections.LowLevel.Unsafe.UnsafeUtility.MemClear(
                Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility.GetUnsafePtr(start), (long)start.Length * 4);
            int max = res - 1;
            for (int i = 0; i < count; i++)
            {
                if (alive[i] == 0 || stats[type[i]].moveClass == (byte)MoveClass.Air) continue;
                int cx = math.clamp((int)(pos[i].x * inv), 0, max), cz = math.clamp((int)(pos[i].y * inv), 0, max);
                start[cz * res + cx + 2]++;
            }
            int cells = res * res;
            for (int c = 0; c < cells; c++) start[c + 2] += start[c + 1];
            for (int i = 0; i < count; i++)
            {
                if (alive[i] == 0 || stats[type[i]].moveClass == (byte)MoveClass.Air) continue;
                int cx = math.clamp((int)(pos[i].x * inv), 0, max), cz = math.clamp((int)(pos[i].y * inv), 0, max);
                int c = cz * res + cx;
                items[start[c + 1]++] = i;
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct BuildTargetGridsJob : IJob
    {
        [ReadOnly] public NativeArray<byte> alive, faction;
        [ReadOnly] public NativeArray<float2> pos;
        public int count, res, stride, capacity;
        public float inv;
        public NativeArray<int> start;
        public NativeArray<int> items;

        public void Execute()
        {
            Unity.Collections.LowLevel.Unsafe.UnsafeUtility.MemClear(
                Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility.GetUnsafePtr(start), (long)start.Length * 4);
            int max = res - 1;
            for (int i = 0; i < count; i++)
            {
                if (alive[i] == 0) continue;
                int cx = math.clamp((int)(pos[i].x * inv), 0, max), cz = math.clamp((int)(pos[i].y * inv), 0, max);
                start[faction[i] * stride + cz * res + cx + 2]++;
            }
            int cells = res * res;
            for (int f = 0; f < Types.FactionCount; f++)
            {
                int o = f * stride;
                for (int c = 0; c < cells; c++) start[o + c + 2] += start[o + c + 1];
            }
            for (int i = 0; i < count; i++)
            {
                if (alive[i] == 0) continue;
                int cx = math.clamp((int)(pos[i].x * inv), 0, max), cz = math.clamp((int)(pos[i].y * inv), 0, max);
                int f = faction[i];
                int c = f * stride + cz * res + cx;
                items[f * capacity + start[c + 1]++] = i;
            }
        }
    }
}
