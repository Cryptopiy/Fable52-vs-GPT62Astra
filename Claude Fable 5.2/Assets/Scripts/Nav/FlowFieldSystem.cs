using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;

namespace WarStrategy
{
    /// <summary>
    /// Cache and scheduler of shared flow fields. A field is identified by (layer, goal cell); all units ordered to the
    /// same destination share it. Fields are computed by background Burst jobs (never blocking a frame) and stored as
    /// 1 KB tiles in one pool that the movement job reads.
    /// </summary>
    public sealed class FlowFieldSystem : IDisposable
    {
        public const byte StateFree = 0;
        public const byte StatePending = 1;     // requested, no data yet: units wait
        public const byte StateReady = 2;
        public const byte StateDead = 3;        // goal became unreachable: units stop

        readonly NavSystem nav;
        public readonly int sectorCount;
        public readonly int maxFields;

        // Shared with the movement job (read-only there).
        public NativeArray<byte> tilePool;
        public NativeArray<int> sectorTile;     // [field * sectorCount + sector] = tile index or -1
        public NativeArray<byte> fieldState;
        public NativeArray<Unity.Mathematics.float2> dirTable;   // direction byte -> unit vector
        public NativeArray<Unity.Mathematics.float2> fieldGoal;  // world position of each field's goal cell

        sealed class FieldInfo
        {
            public int layer, goalCell;
            public int lastUseTick;
            public bool building, wantsRebuild, queued;
            public readonly List<int> starts = new List<int>();
            public readonly HashSet<int> startRegions = new HashSet<int>();
        }

        sealed class JobContext
        {
            public NativeArray<int> dist;
            public NativeArray<byte> corridor, keep;
            public NativeList<int> outSectors;
            public NativeList<byte> outTiles;
            public NativeArray<int> starts;
            public JobHandle handle;
            public int fieldId = -1;
            public long startTicks;
        }

        readonly FieldInfo[] info;
        readonly Dictionary<long, int> byKey = new Dictionary<long, int>();
        readonly Stack<int> freeFields = new Stack<int>();
        readonly Stack<int> freeTiles = new Stack<int>();
        readonly Queue<int> buildQueue = new Queue<int>();
        readonly JobContext[] contexts;
        bool poolWarned;

        // Statistics for the F1 overlay / benchmark.
        public int ActiveFields { get; private set; }
        public int JobsRunning { get; private set; }
        public int JobsCompleted { get; private set; }
        public float LastJobMs { get; private set; }
        public int TilesInUse { get { return Config.FlowFieldPoolTiles - freeTiles.Count; } }

        public FlowFieldSystem(NavSystem nav)
        {
            this.nav = nav;
            sectorCount = nav.ground.sectorCount;
            maxFields = Config.FlowFieldMaxFields;
            tilePool = new NativeArray<byte>(Config.FlowFieldPoolTiles * 1024, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            sectorTile = new NativeArray<int>(maxFields * sectorCount, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < sectorTile.Length; i++) sectorTile[i] = -1;
            fieldState = new NativeArray<byte>(maxFields, Allocator.Persistent);
            dirTable = new NativeArray<Unity.Mathematics.float2>(256, Allocator.Persistent);
            FlowDir.FillTable(dirTable);
            fieldGoal = new NativeArray<Unity.Mathematics.float2>(maxFields, Allocator.Persistent);
            info = new FieldInfo[maxFields];
            for (int i = maxFields - 1; i >= 0; i--) { info[i] = new FieldInfo(); freeFields.Push(i); }
            for (int i = Config.FlowFieldPoolTiles - 1; i >= 0; i--) freeTiles.Push(i);
            contexts = new JobContext[Config.FlowFieldMaxConcurrentJobs];
        }

        JobContext CreateContext()
        {
            int cells = nav.ground.res * nav.ground.res;
            return new JobContext
            {
                dist = new NativeArray<int>(cells, Allocator.Persistent, NativeArrayOptions.UninitializedMemory),
                corridor = new NativeArray<byte>(sectorCount, Allocator.Persistent),
                keep = new NativeArray<byte>(sectorCount, Allocator.Persistent),
                outSectors = new NativeList<int>(256, Allocator.Persistent),
                outTiles = new NativeList<byte>(256 * 1024, Allocator.Persistent)
            };
        }

        static long Key(int layer, int goalCell) { return ((long)layer << 40) | (uint)goalCell; }

        public bool AnyJobRunning
        {
            get
            {
                for (int i = 0; i < contexts.Length; i++) if (contexts[i] != null && contexts[i].fieldId >= 0) return true;
                return false;
            }
        }

        /// <summary>
        /// Returns the id of the field leading to goalCell (creating it if needed) and makes sure the given start cells
        /// will be covered by its corridor. Returns -1 only when every field slot is in use.
        /// </summary>
        public int Request(int layer, int goalCell, List<int> startCells, int tick)
        {
            long key = Key(layer, goalCell);
            int id;
            if (!byKey.TryGetValue(key, out id))
            {
                if (freeFields.Count == 0) return -1;
                id = freeFields.Pop();
                FieldInfo nf = info[id];
                nf.layer = layer; nf.goalCell = goalCell;
                nf.building = false; nf.wantsRebuild = false; nf.queued = false;
                nf.starts.Clear(); nf.startRegions.Clear();
                fieldState[id] = StatePending;
                fieldGoal[id] = nav.map.CellCenter(goalCell);
                byKey[key] = id;
                ActiveFields++;
            }
            FieldInfo f = info[id];
            f.lastUseTick = tick;
            if (fieldState[id] == StateDead) return id;
            NavLayer L = nav.Layer(layer);
            int rowBase = id * sectorCount;
            for (int i = 0; i < startCells.Count; i++)
            {
                int cell = startCells[i];
                if (fieldState[id] == StateReady && sectorTile[rowBase + L.SectorOfCell(cell)] >= 0) continue;   // already covered
                int region = L.RegionOfCell(cell);
                if (region < 0 || !f.startRegions.Add(region)) continue;                                           // one start per region is enough
                f.starts.Add(cell);
            }
            if ((f.starts.Count > 0 || fieldState[id] == StatePending) && !f.queued && !f.building) { f.queued = true; buildQueue.Enqueue(id); }
            return id;
        }

        /// <summary>Adds one more start cell to an existing field (a unit left the corridor).</summary>
        public void Extend(int id, int cell, int tick)
        {
            if (id < 0 || fieldState[id] == StateFree || fieldState[id] == StateDead) return;
            FieldInfo f = info[id];
            f.lastUseTick = tick;
            int region = nav.Layer(f.layer).RegionOfCell(cell);
            if (region < 0 || !f.startRegions.Add(region)) return;
            f.starts.Add(cell);
            if (!f.queued && !f.building) { f.queued = true; buildQueue.Enqueue(id); }
        }

        public int LayerOf(int id) { return info[id].layer; }
        public int GoalCellOf(int id) { return info[id].goalCell; }

        /// <summary>Buildings changed the grid: every field whose corridor contains a dirty sector is recomputed.</summary>
        public void OnNavChanged(int layer, NativeArray<int> dirtySectors)
        {
            for (int id = 0; id < maxFields; id++)
            {
                if (fieldState[id] == StateFree || info[id].layer != layer) continue;
                FieldInfo f = info[id];
                bool hit = false;
                for (int k = 0; k < dirtySectors.Length && !hit; k++)
                    if (sectorTile[id * sectorCount + dirtySectors[k]] >= 0) hit = true;
                if (!hit) continue;
                if (fieldState[id] == StateDead) fieldState[id] = StatePending;   // routes may have reopened
                if (f.building) f.wantsRebuild = true;
                else if (!f.queued) { f.queued = true; buildQueue.Enqueue(id); }
            }
        }

        /// <summary>Polls finished jobs, applies deferred nav edits and starts queued jobs. Called once per frame.</summary>
        public void Update(int tick)
        {
            int running = 0;
            for (int i = 0; i < contexts.Length; i++)
            {
                JobContext c = contexts[i];
                if (c == null || c.fieldId < 0) continue;
                if (c.handle.IsCompleted) Finish(c, tick); else running++;
            }

            if (nav.HasPendingEdits)
            {
                // Grids may only change while no job reads them; new jobs wait until the edits are in.
                if (running == 0) nav.ApplyEdits();
                JobsRunning = running;
                return;
            }

            for (int i = 0; i < contexts.Length && buildQueue.Count > 0; i++)
            {
                if (contexts[i] != null && contexts[i].fieldId >= 0) continue;
                int id = buildQueue.Dequeue();
                FieldInfo f = info[id];
                f.queued = false;
                if (fieldState[id] == StateFree) { i--; continue; }
                if (contexts[i] == null) contexts[i] = CreateContext();
                Start(contexts[i], id);
                running++;
            }
            JobsRunning = running;
        }

        void Start(JobContext c, int id)
        {
            FieldInfo f = info[id];
            NavLayer L = nav.Layer(f.layer);
            int rowBase = id * sectorCount;
            for (int s = 0; s < sectorCount; s++) c.keep[s] = (byte)(sectorTile[rowBase + s] >= 0 ? 1 : 0);
            c.starts = new NativeArray<int>(f.starts.Count, Allocator.Persistent);
            for (int i = 0; i < f.starts.Count; i++) c.starts[i] = f.starts[i];
            f.starts.Clear(); f.startRegions.Clear();
            f.building = true; f.wantsRebuild = false;
            c.fieldId = id;
            c.startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            c.handle = new FlowFieldJob
            {
                cost = L.cost, regionLocal = L.regionLocal, sectorRegionStart = L.sectorRegionStart,
                regionSector = L.regionSector.AsArray(), edgeStart = L.edgeStart.AsArray(), edgeTo = L.edgeTo.AsArray(), edgeCost = L.edgeCost.AsArray(),
                res = L.res, resShift = L.resShift, sectorsPerSide = L.sectorsPerSide, wallPenalty = (int)Config.WallPenalty,
                goalCell = f.goalCell, startCells = c.starts, keepSectors = c.keep,
                dist = c.dist, corridor = c.corridor, outSectors = c.outSectors, outTiles = c.outTiles
            }.Schedule();
        }

        void Finish(JobContext c, int tick)
        {
            c.handle.Complete();
            int id = c.fieldId;
            c.fieldId = -1;
            c.starts.Dispose();
            LastJobMs = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - c.startTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            JobsCompleted++;
            FieldInfo f = info[id];
            f.building = false;
            if (fieldState[id] == StateFree) return;      // released while the job was running

            ReleaseTiles(id);
            int count = c.outSectors.Length;
            if (count == 0)
            {
                fieldState[id] = StateDead;               // goal cell is blocked: units stop instead of waiting forever
            }
            else if (freeTiles.Count < count)
            {
                // Pool exhausted: keep the field pending and retry after the next garbage collection.
                if (!poolWarned) { poolWarned = true; Log.Info("Flow-field tile pool is full; a path request is waiting for free tiles"); }
                fieldState[id] = StatePending;
                f.wantsRebuild = true;
            }
            else
            {
                int rowBase = id * sectorCount;
                NativeArray<byte> src = c.outTiles.AsArray();
                for (int k = 0; k < count; k++)
                {
                    int t = freeTiles.Pop();
                    sectorTile[rowBase + c.outSectors[k]] = t;
                    NativeArray<byte>.Copy(src, k * 1024, tilePool, t * 1024, 1024);
                }
                fieldState[id] = StateReady;
            }
            if ((f.wantsRebuild || f.starts.Count > 0) && !f.queued) { f.queued = true; f.wantsRebuild = false; buildQueue.Enqueue(id); }
        }

        void ReleaseTiles(int id)
        {
            int rowBase = id * sectorCount;
            for (int s = 0; s < sectorCount; s++)
            {
                int t = sectorTile[rowBase + s];
                if (t >= 0) { freeTiles.Push(t); sectorTile[rowBase + s] = -1; }
            }
        }

        /// <summary>Frees fields that no unit references any more. `used` comes from a scan over all units.</summary>
        public void CollectGarbage(NativeArray<byte> used, int tick, int graceTicks)
        {
            for (int id = 0; id < maxFields; id++)
            {
                if (fieldState[id] == StateFree || used[id] != 0) continue;
                FieldInfo f = info[id];
                if (f.building || tick - f.lastUseTick < graceTicks) continue;
                ReleaseTiles(id);
                fieldState[id] = StateFree;
                byKey.Remove(Key(f.layer, f.goalCell));
                f.starts.Clear(); f.startRegions.Clear();
                freeFields.Push(id);
                ActiveFields--;
            }
        }

        /// <summary>
        /// Synchronous mode for fast-forwarded headless runs (self-tests): finishes every queued path computation
        /// now, so path latency is zero game time instead of depending on how fast ticks are executed.
        /// </summary>
        public void FlushSync(int tick)
        {
            for (int guard = 0; guard < 10000; guard++)
            {
                Update(tick);
                if (!AnyJobRunning && buildQueue.Count == 0 && !nav.HasPendingEdits) return;
                for (int i = 0; i < contexts.Length; i++)
                    if (contexts[i] != null && contexts[i].fieldId >= 0) contexts[i].handle.Complete();
            }
        }

        /// <summary>Blocks until every running job is done (match end / shutdown).</summary>
        public void CompleteAll()
        {
            for (int i = 0; i < contexts.Length; i++)
            {
                JobContext c = contexts[i];
                if (c == null || c.fieldId < 0) continue;
                c.handle.Complete();
                c.starts.Dispose();
                c.fieldId = -1;
            }
        }

        public void Dispose()
        {
            CompleteAll();
            for (int i = 0; i < contexts.Length; i++)
            {
                JobContext c = contexts[i];
                if (c == null) continue;
                c.dist.Dispose(); c.corridor.Dispose(); c.keep.Dispose(); c.outSectors.Dispose(); c.outTiles.Dispose();
            }
            tilePool.Dispose(); sectorTile.Dispose(); fieldState.Dispose(); dirTable.Dispose(); fieldGoal.Dispose();
        }
    }
}
