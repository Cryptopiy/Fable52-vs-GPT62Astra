using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Owns the two navigation layers (ground, naval), applies dynamic obstacle edits (buildings, W-56) and answers
    /// reachability questions. Edits are deferred until no background flow-field job reads the grids.
    /// </summary>
    public sealed class NavSystem : IDisposable
    {
        public const int Ground = 0;
        public const int Naval = 1;
        const byte NavalBuildingBit = 2;

        public readonly MapData map;
        public readonly NavLayer ground;
        public readonly NavLayer naval;
        public FlowFieldSystem fields;
        public SlotFinder slots;

        struct Edit { public int x0, z0, x1, z1; public bool block; }
        readonly List<Edit> pendingEdits = new List<Edit>();
        readonly Dictionary<long, int> nearestCache = new Dictionary<long, int>();

        public bool HasPendingEdits { get { return pendingEdits.Count > 0; } }

        public NavSystem(MapData map)
        {
            this.map = map;
            ground = new NavLayer(map.navRes);
            naval = new NavLayer(map.navRes);
            FullBuild(ground, map.navGround);
            FullBuild(naval, map.navNaval);
            fields = new FlowFieldSystem(this);
            slots = new SlotFinder(this);
            Log.Info("Nav built: ground regions " + ground.RegionCount + " (components " + (ground.compSize.Length - 1) +
                     "), naval regions " + naval.RegionCount + " (components " + (naval.compSize.Length - 1) + ")");
        }

        public NavLayer Layer(int index) { return index == Naval ? naval : ground; }

        void FullBuild(NavLayer L, NativeArray<byte> blocked)
        {
            new CostGridJob { blocked = blocked, cost = L.cost, res = L.res, x0 = 0, x1 = L.res - 1, zBase = 0 }.Schedule(L.res, 32).Complete();
            var all = new NativeArray<int>(L.sectorCount, Allocator.TempJob);
            for (int i = 0; i < all.Length; i++) all[i] = i;
            RebuildRegions(L, all);
            all.Dispose();
        }

        void RebuildRegions(NavLayer L, NativeArray<int> sectors)
        {
            new SectorRegionsJob { sectors = sectors, cost = L.cost, regionLocal = L.regionLocal, sectorRegionCount = L.sectorRegionCount, res = L.res, sectorsPerSide = L.sectorsPerSide }
                .Schedule(sectors.Length, 8).Complete();
            new RegionGraphJob
            {
                regionLocal = L.regionLocal, sectorRegionCount = L.sectorRegionCount, sectorRegionStart = L.sectorRegionStart,
                regionCenter = L.regionCenter, regionSector = L.regionSector, regionSize = L.regionSize, regionComp = L.regionComp,
                edgeStart = L.edgeStart, edgeTo = L.edgeTo, edgeCost = L.edgeCost, compSize = L.compSize, res = L.res, sectorsPerSide = L.sectorsPerSide
            }.Run();
            L.version++;
        }

        /// <summary>Queues blocking / unblocking of a building footprint (cell rectangle, inclusive).</summary>
        public void QueueFootprint(int x0, int z0, int x1, int z1, bool block)
        {
            pendingEdits.Add(new Edit { x0 = x0, z0 = z0, x1 = x1, z1 = z1, block = block });
        }

        /// <summary>Applies queued edits. Must only be called while no flow-field job is running.</summary>
        public void ApplyEdits()
        {
            if (pendingEdits.Count == 0) return;
            int N = map.navRes;
            var dirty = new HashSet<int>();
            bool navalTouched = false;
            foreach (Edit e in pendingEdits)
            {
                for (int z = e.z0; z <= e.z1; z++)
                    for (int x = e.x0; x <= e.x1; x++)
                    {
                        int i = z * N + x;
                        if (e.block)
                        {
                            map.navGround[i] |= NavFlag.Building;
                            if ((map.navNaval[i] & 1) == 0) navalTouched = true;
                            map.navNaval[i] |= NavalBuildingBit;
                        }
                        else
                        {
                            map.navGround[i] = (byte)(map.navGround[i] & ~NavFlag.Building);
                            if ((map.navNaval[i] & NavalBuildingBit) != 0 && (map.navNaval[i] & 1) == 0) navalTouched = true;
                            map.navNaval[i] = (byte)(map.navNaval[i] & ~NavalBuildingBit);
                        }
                    }
                // The cost of the cells around the footprint changes too ("next to an obstacle").
                int cx0 = math.max(0, e.x0 - 1), cx1 = math.min(N - 1, e.x1 + 1), cz0 = math.max(0, e.z0 - 1), cz1 = math.min(N - 1, e.z1 + 1);
                new CostGridJob { blocked = map.navGround, cost = ground.cost, res = N, x0 = cx0, x1 = cx1, zBase = cz0 }.Schedule(cz1 - cz0 + 1, 16).Complete();
                new CostGridJob { blocked = map.navNaval, cost = naval.cost, res = N, x0 = cx0, x1 = cx1, zBase = cz0 }.Schedule(cz1 - cz0 + 1, 16).Complete();
                for (int sz = cz0 >> 5; sz <= cz1 >> 5; sz++)
                    for (int sx = cx0 >> 5; sx <= cx1 >> 5; sx++)
                        dirty.Add(sz * ground.sectorsPerSide + sx);
            }
            pendingEdits.Clear();
            nearestCache.Clear();          // answers may change with the grid

            var sectors = new NativeArray<int>(dirty.Count, Allocator.TempJob);
            int k = 0;
            foreach (int s in dirty) sectors[k++] = s;
            RebuildRegions(ground, sectors);
            fields.OnNavChanged(Ground, sectors);
            if (navalTouched)
            {
                RebuildRegions(naval, sectors);
                fields.OnNavChanged(Naval, sectors);
            }
            sectors.Dispose();
        }

        // ------------------------------------------------------------------ queries

        /// <summary>
        /// Nearest passable cell to p, optionally restricted to one connected component (0 = any).
        /// Searches rings of sectors outwards, so far-away answers stay cheap. Returns -1 if nothing exists.
        /// </summary>
        public int NearestPassableCell(int layerIndex, float2 p, int component)
        {
            NavLayer L = Layer(layerIndex);
            int N = L.res;
            int cx = math.clamp((int)(p.x * map.invCell), 0, N - 1), cz = math.clamp((int)(p.y * map.invCell), 0, N - 1);
            int start = cz * N + cx;
            if (L.cost[start] != 0 && (component == 0 || L.ComponentOfCell(start) == component)) return start;
            long key = ((long)layerIndex << 62) | ((long)component << 32) | (uint)start;
            int cached;
            if (nearestCache.TryGetValue(key, out cached)) return cached;

            float2 pc = new float2(p.x * map.invCell, p.y * map.invCell);
            int sx0 = cx >> 5, sz0 = cz >> 5;
            int best = -1; float bestD = float.MaxValue;
            int foundRing = -1;
            for (int ring = 0; ring < L.sectorsPerSide; ring++)
            {
                if (foundRing >= 0 && ring > foundRing + 1) break;     // one extra ring guarantees the true nearest
                for (int sz = sz0 - ring; sz <= sz0 + ring; sz++)
                {
                    if (sz < 0 || sz >= L.sectorsPerSide) continue;
                    for (int sx = sx0 - ring; sx <= sx0 + ring; sx++)
                    {
                        if (sx < 0 || sx >= L.sectorsPerSide) continue;
                        if (math.max(math.abs(sx - sx0), math.abs(sz - sz0)) != ring) continue;
                        int s = sz * L.sectorsPerSide + sx;
                        int rs = L.sectorRegionStart[s], rn = L.sectorRegionCount[s];
                        if (rn == 0) continue;
                        if (component != 0)
                        {
                            bool any = false;
                            for (int r = rs; r < rs + rn; r++) if (L.regionComp[r] == component) { any = true; break; }
                            if (!any) continue;
                        }
                        for (int z = sz << 5; z < (sz << 5) + 32; z++)
                            for (int x = sx << 5; x < (sx << 5) + 32; x++)
                            {
                                int c = z * N + x;
                                int l = L.regionLocal[c];
                                if (l == 0) continue;
                                if (component != 0 && L.regionComp[rs + l - 1] != component) continue;
                                float d = math.distancesq(pc, new float2(x + 0.5f, z + 0.5f));
                                if (d < bestD) { bestD = d; best = c; }
                            }
                    }
                }
                if (best >= 0 && foundRing < 0) foundRing = ring;
            }
            if (nearestCache.Count > 8192) nearestCache.Clear();
            nearestCache[key] = best;
            return best;
        }

        public int CellOf(float2 p) { return map.CellAt(p); }

        /// <summary>Component a unit standing at p belongs to (looks at the nearest passable cell when p itself is blocked).</summary>
        public int ComponentAt(int layerIndex, float2 p)
        {
            NavLayer L = Layer(layerIndex);
            int c = map.CellAt(p);
            int comp = L.ComponentOfCell(c);
            if (comp != 0) return comp;
            int n = NearestPassableCell(layerIndex, p, 0);
            return n < 0 ? 0 : L.ComponentOfCell(n);
        }

        public bool SameComponent(int layerIndex, float2 a, float2 b)
        {
            int ca = ComponentAt(layerIndex, a);
            return ca != 0 && ca == ComponentAt(layerIndex, b);
        }

        public void Dispose()
        {
            fields.Dispose();
            slots.Dispose();
            ground.Dispose();
            naval.Dispose();
        }
    }
}
