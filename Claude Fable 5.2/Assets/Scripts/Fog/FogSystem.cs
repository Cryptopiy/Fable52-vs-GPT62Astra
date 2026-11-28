using System;
using System.Diagnostics;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Fog of war for both factions (W-16 .. W-19). One byte per 9.77 m cell: `visible` (now) and `explored` (ever).
    /// An update rebuilds the visible grid of ONE faction: a dedupe pass turns the units into unique (cell, radius)
    /// stamps, then horizontal bands stamp circle spans with memset in parallel. Factions alternate, so each one is
    /// refreshed at 5 Hz. The enemy AI reads its own grid exactly like the player does.
    /// </summary>
    public sealed class FogSystem : IDisposable
    {
        public readonly int res, cells;
        public readonly float inv;                  // fog cells per metre
        public NativeArray<byte> visible;           // [faction * cells + z * res + x]
        public NativeArray<byte> explored;
        NativeArray<byte> stamped;                  // dedupe scratch: biggest radius already stamped from a cell
        NativeList<int3> stamps;                    // (cx, cz, radius in 1/8 cells)
        public readonly int[] version = new int[Types.FactionCount];
        public float lastUpdateMs;                  // wall time of the latest update (F1 overlay, W-19)
        public float maxUpdateMs;
        public bool revealPlayer;                   // test panel "Reveal map": player display and targeting only
        int nextFaction;
        const int BandRows = 32;

        public FogSystem(MapData map)
        {
            res = map.navRes / Config.FogCellsPerNavCell;
            cells = res * res;
            inv = res / map.size;
            visible = new NativeArray<byte>(cells * Types.FactionCount, Allocator.Persistent);
            explored = new NativeArray<byte>(cells * Types.FactionCount, Allocator.Persistent);
            stamped = new NativeArray<byte>(cells, Allocator.Persistent);
            stamps = new NativeList<int3>(4096, Allocator.Persistent);
        }

        /// <summary>Refreshes the next faction's vision.</summary>
        public void Update(UnitStore u, SimTables tables)
        {
            UpdateFaction(u, tables, nextFaction);
            nextFaction = 1 - nextFaction;
        }

        public void UpdateFaction(UnitStore u, SimTables tables, int fac)
        {
            long t0 = Stopwatch.GetTimestamp();
            var collect = new FogCollectJob
            {
                alive = u.alive, type = u.type, faction = u.faction, pos = u.pos, stats = tables.stats, count = u.highWater,
                fac = fac, res = res, inv = inv, stamped = stamped, stamps = stamps
            }.Schedule();
            int bands = (res + BandRows - 1) / BandRows;
            new FogStampJob
            {
                stamps = stamps.AsDeferredJobArray(), visible = visible, explored = explored, offset = fac * cells, res = res, bandRows = BandRows
            }.Schedule(bands, 1, collect).Complete();
            version[fac]++;
            lastUpdateMs = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
            if (lastUpdateMs > maxUpdateMs) maxUpdateMs = lastUpdateMs;
        }

        public int CellOf(float2 p)
        {
            int cx = math.clamp((int)(p.x * inv), 0, res - 1), cz = math.clamp((int)(p.y * inv), 0, res - 1);
            return cz * res + cx;
        }

        public bool IsVisible(int fac, float2 p)
        {
            if (fac == Types.Player && revealPlayer) return true;
            return visible[fac * cells + CellOf(p)] != 0;
        }

        public bool IsExplored(int fac, float2 p)
        {
            if (fac == Types.Player && revealPlayer) return true;
            return explored[fac * cells + CellOf(p)] != 0;
        }

        /// <summary>Explored share of the map (AI scouting statistics).</summary>
        public float ExploredFraction(int fac)
        {
            int n = 0, o = fac * cells;
            for (int i = 0; i < cells; i += 7) if (explored[o + i] != 0) n++;
            return n / (float)(cells / 7 + 1);
        }

        public void Dispose()
        {
            visible.Dispose(); explored.Dispose(); stamped.Dispose(); stamps.Dispose();
        }
    }

    /// <summary>Collects one stamp per (cell, radius): thousands of units in one army collapse to a few hundred stamps.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct FogCollectJob : IJob
    {
        [ReadOnly] public NativeArray<byte> alive, type, faction;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<UnitStats> stats;
        public NativeArray<byte> stamped;
        public NativeList<int3> stamps;
        public int count, fac, res;
        public float inv;

        public void Execute()
        {
            UnsafeUtility.MemClear(stamped.GetUnsafePtr(), stamped.Length);
            stamps.Clear();
            for (int i = 0; i < count; i++)
            {
                if (alive[i] == 0 || faction[i] != fac) continue;
                float r = stats[type[i]].vision * inv;                 // radius in cells
                int cx = math.clamp((int)(pos[i].x * inv), 0, res - 1), cz = math.clamp((int)(pos[i].y * inv), 0, res - 1);
                int c = cz * res + cx;
                byte rq = (byte)math.min(255f, r);
                if (stamped[c] >= rq) continue;                        // a stamp at least this big already covers the cell
                stamped[c] = rq;
                stamps.Add(new int3(cx, cz, (int)(r * 8f)));
            }
        }
    }

    /// <summary>One band of rows: clear, stamp the circle spans that fall into the band, then mark them explored.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct FogStampJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int3> stamps;
        [NativeDisableParallelForRestriction] public NativeArray<byte> visible;
        [NativeDisableParallelForRestriction] public NativeArray<byte> explored;
        public int offset, res, bandRows;

        public void Execute(int band)
        {
            int z0 = band * bandRows, z1 = math.min(res, z0 + bandRows) - 1;
            byte* vis = (byte*)visible.GetUnsafePtr() + offset;
            byte* exp = (byte*)explored.GetUnsafePtr() + offset;
            UnsafeUtility.MemClear(vis + z0 * res, (long)(z1 - z0 + 1) * res);

            for (int k = 0; k < stamps.Length; k++)
            {
                int3 s = stamps[k];
                float r = s.z * 0.125f;
                int ri = (int)r;
                int a = math.max(z0, s.y - ri), b = math.min(z1, s.y + ri);
                if (a > b) continue;
                float r2 = r * r;
                for (int z = a; z <= b; z++)
                {
                    float dz = z - s.y;
                    int half = (int)math.sqrt(r2 - dz * dz);
                    int x0 = math.max(0, s.x - half), x1 = math.min(res - 1, s.x + half);
                    UnsafeUtility.MemSet(vis + z * res + x0, 1, x1 - x0 + 1);
                }
            }
            int begin = z0 * res, end = (z1 + 1) * res;
            for (int i = begin; i < end; i++) exp[i] |= vis[i];
        }
    }
}
