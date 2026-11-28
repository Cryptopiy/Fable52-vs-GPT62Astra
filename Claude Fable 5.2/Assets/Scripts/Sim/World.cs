using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    public struct DeathEvent
    {
        public byte type, faction;
        public float3 pos;
        public float yaw;
        public float2 vel;
    }

    /// <summary>CPU time per system, accumulated over the ticks of one frame (F1 overlay, benchmark).</summary>
    public struct SimPerf
    {
        public float simMs, pathMs, fogMs, aiMs;
        public int ticks;
    }

    public sealed class MatchStats
    {
        public readonly int[] built = new int[Types.FactionCount];
        public readonly int[] lost = new int[Types.FactionCount];
        public readonly int[] buildingsBuilt = new int[Types.FactionCount];
        public readonly int[] buildingsLost = new int[Types.FactionCount];
    }

    /// <summary>
    /// One match: owns the map-bound systems and advances the simulation by fixed ticks.
    /// World.cs = lifecycle and the tick; World.Entities.cs = creating / killing units and buildings.
    /// </summary>
    public sealed partial class World : IDisposable
    {
        public static World Current;

        public readonly MapData map;
        public readonly SimTables tables;
        public readonly NavSystem nav;
        public readonly UnitStore units;
        public readonly SpatialGrids grids;
        public readonly FogSystem fog;
        public readonly Economy economy;
        public readonly FieldSystem fields;
        public readonly BuildingSystem buildings;
        public readonly OrderSystem orders;
        public readonly EnemyAI ai;
        public readonly MatchStats stats = new MatchStats();

        public NativeArray<Projectile> projectiles;
        public NativeArray<int> projectileCount;
        public NativeList<FxEvent> fx;
        NativeList<int> dead, eventUnits;
        NativeArray<byte> fieldUsed;
        public readonly List<DeathEvent> deathEvents = new List<DeathEvent>(256);

        public int tick;
        public float Time { get { return tick * Config.SimDt; } }
        public bool aiEnabled = true;
        public bool enemyPassive;                 // test panel: enemy units never fire
        public bool playerPassive;                // self-tests only
        public bool paused;                       // test panel "Pause simulation"
        public float gameSpeed = 1f;
        public bool victoryEnabled = true;        // benchmark / self-tests clear units without ending the match
        public int winner = -1;                   // -1 = running, 0 = player won, 1 = enemy won
        public SimPerf perf;
        public bool syncPaths;                    // headless fast-forward: path jobs are finished inside the tick
        readonly bool ownsMap;
        double accumulator;

        public readonly int[] unitCount = new int[Types.FactionCount];
        public readonly int[] buildingCount = new int[Types.FactionCount];
        public readonly int[,] typeCount = new int[Types.FactionCount, Types.Count];
        public readonly int[] mainRobot = { -1, -1 };

        public World(MapData map, bool aiOn, bool ownsMap = true)
        {
            Warmup.JitAll();          // once per process, while the loading screen is up
            this.map = map;
            this.ownsMap = ownsMap;
            aiEnabled = aiOn;
            tables = new SimTables();
            nav = new NavSystem(map);
            int capacity = Types.FactionCount * (Config.MaxUnitsPerFaction + Config.MaxBuildingsPerFaction) + 64;
            units = new UnitStore(capacity);
            grids = new SpatialGrids(map, capacity);
            fog = new FogSystem(map);
            projectiles = new NativeArray<Projectile>(Config.MaxProjectiles, Allocator.Persistent);
            projectileCount = new NativeArray<int>(1, Allocator.Persistent);
            fx = new NativeList<FxEvent>(4096, Allocator.Persistent);
            dead = new NativeList<int>(1024, Allocator.Persistent);
            eventUnits = new NativeList<int>(1024, Allocator.Persistent);
            fieldUsed = new NativeArray<byte>(Config.FlowFieldMaxFields, Allocator.Persistent);
            economy = new Economy(this);
            fields = new FieldSystem(this);
            buildings = new BuildingSystem(this);
            orders = new OrderSystem(this);
            ai = new EnemyAI(this, Types.Enemy);

            // W-14: each faction starts with exactly one Main Robot, facing the middle of the map.
            for (int f = 0; f < Types.FactionCount; f++)
            {
                float2 toCentre = map.Center - map.starts[f];
                mainRobot[f] = SpawnUnit(UnitType.MainRobot, f, map.starts[f], math.atan2(toCentre.y, toCentre.x), false);
            }
            fog.UpdateFaction(units, tables, Types.Player);
            fog.UpdateFaction(units, tables, Types.Enemy);
            fog.maxUpdateMs = 0f;
        }

        /// <summary>W-58: toggles the enemy AI. Switching it off also withdraws everything it had in motion.</summary>
        public void SetAiEnabled(bool on)
        {
            if (aiEnabled == on) return;
            aiEnabled = on;
            if (!on) ai.OnDisabled();
            Log.Info("Enemy AI switched " + (on ? "ON" : "OFF"));
        }

        /// <summary>Called once per rendered frame before ticking: clears the per-frame event lists and timers.</summary>
        public void BeginFrame()
        {
            if (!viewConsumesEvents) ClearFrameEvents();
            perf = default;
        }

        /// <summary>
        /// Effect and death events live until they have been shown. With a window the view clears them right after
        /// reading them, so events raised outside a tick (a test-panel "Kill all" click arrives through the UI event
        /// system, possibly after this frame's update) are not lost; headless runs simply drop them every frame.
        /// </summary>
        public bool viewConsumesEvents;
        public void ClearFrameEvents() { fx.Clear(); deathEvents.Clear(); }

        /// <summary>Runs as many fixed ticks as real time (scaled by the game speed) asks for, within the frame budget.</summary>
        public void Advance(float unscaledDeltaTime)
        {
            long t0 = Stopwatch.GetTimestamp();
            nav.fields.Update(tick);
            perf.pathMs += Ms(t0);
            if (paused || winner >= 0) return;
            accumulator += math.min(unscaledDeltaTime, 0.25f) * gameSpeed;
            long start = Stopwatch.GetTimestamp();
            int done = 0;
            while (accumulator >= Config.SimDt && done < Config.MaxTicksPerFrame)
            {
                Tick();
                accumulator -= Config.SimDt;
                done++;
                if (winner >= 0) break;
                // Graceful degradation: when ticks are expensive the simulation slows down instead of freezing the frame.
                if (Ms(start) > Config.MaxSimMsPerFrame) break;
            }
            if (accumulator > Config.SimDt * 2) accumulator = Config.SimDt * 2;   // never bank more than two ticks of debt
        }

        /// <summary>Blend factor between the previous and the current tick for rendering.</summary>
        public float Interpolation { get { return (paused || winner >= 0) ? 1f : math.saturate((float)(accumulator / Config.SimDt)); } }

        static float Ms(long since) { return (float)((Stopwatch.GetTimestamp() - since) * 1000.0 / Stopwatch.Frequency); }

        /// <summary>One fixed simulation step (Config.SimDt seconds of game time).</summary>
        public void Tick()
        {
            long t0 = Stopwatch.GetTimestamp();
            if (syncPaths) nav.fields.FlushSync(tick);
            UnitStore u = units;
            int n = u.highWater;
            NativeArray<float2>.Copy(u.pos, u.prevPos, n);
            NativeArray<float>.Copy(u.yaw, u.prevYaw, n);
            NativeArray<float>.Copy(u.height, u.prevHeight, n);

            grids.ScheduleBuild(u, tables, default).Complete();

            if (tick % Config.FogUpdateEveryTicks == 0)
            {
                long tf = Stopwatch.GetTimestamp();
                fog.Update(u, tables);
                float fogMs = Ms(tf);
                perf.fogMs += fogMs;
                perf.simMs -= fogMs;      // reported separately
            }

            FlowFieldSystem ff = nav.fields;
            byte passive = (byte)((enemyPassive ? 2 : 0) | (playerPassive ? 1 : 0));
            JobHandle vis = new VisibilityJob
            {
                alive = u.alive, faction = u.faction, pos = u.pos, visible = fog.visible, visMask = u.visMask,
                fogRes = fog.res, fogCells = fog.cells, fogInv = fog.inv, revealMask = (byte)(fog.revealPlayer ? 1 : 0)
            }.Schedule(n, 1024);

            JobHandle think = new ThinkJob
            {
                stats = tables.stats, dmgTable = tables.damageTable,
                alive = u.alive, type = u.type, faction = u.faction, visMask = u.visMask, gen = u.gen, pos = u.pos, vel = u.vel, hp = u.hp, yaw = u.yaw,
                tgtStart = grids.tgtStart, tgtItems = grids.tgtItems, colStart = grids.colStart, colItems = grids.colItems,
                tilePool = ff.tilePool, fieldState = ff.fieldState, sectorTile = ff.sectorTile, dirTable = ff.dirTable, fieldGoal = ff.fieldGoal,
                costGround = nav.ground.cost, costNaval = nav.naval.cost,
                flags = u.flags, events = u.events, order = u.order, shot = u.shot, queueCount = u.queueCount,
                slot = u.slot, anchor = u.anchor, desiredVel = u.desiredVel, fieldId = u.fieldId, orderUnit = u.orderUnit,
                target = u.target, targetB = u.targetB, orderUnitGen = u.orderUnitGen, targetGen = u.targetGen, targetBGen = u.targetBGen,
                cdA = u.cdA, cdB = u.cdB, acquireT = u.acquireT, stuckT = u.stuckT, bestDist = u.bestDist, airTimer = u.airTimer,
                dt = Config.SimDt, mapSize = map.size, invCell = map.invCell, tick = tick, navRes = map.navRes, resShift = nav.ground.resShift,
                sectorsPerSide = nav.ground.sectorsPerSide, sectorCount = nav.ground.sectorCount,
                tgtRes = grids.tgtRes, tgtStride = grids.tgtStride, capacity = grids.capacity, colRes = grids.colRes,
                tgtInv = grids.tgtInv, colInv = grids.colInv, passiveMask = passive
            }.Schedule(n, 64, vis);

            JobHandle move = new MoveJob
            {
                stats = tables.stats, alive = u.alive, type = u.type, flags = u.flags, pos = u.pos, desiredVel = u.desiredVel, yaw = u.yaw, height = u.height,
                colStart = grids.colStart, colItems = grids.colItems, target = u.target, costGround = nav.ground.cost, costNaval = nav.naval.cost, heights = map.heights,
                nextPos = u.nextPos, nextYaw = u.nextYaw, nextHeight = u.nextHeight, vel = u.vel,
                dt = Config.SimDt, mapSize = map.size, invCell = map.invCell, cell = map.cell, colInv = grids.colInv,
                navRes = map.navRes, hRes = map.hRes, colRes = grids.colRes
            }.Schedule(n, 64, think);

            new CombatJob
            {
                stats = tables.stats, dmgTable = tables.damageTable, alive = u.alive, type = u.type, faction = u.faction, shot = u.shot, events = u.events,
                gen = u.gen, pos = u.pos, vel = u.vel, height = u.height, heights = map.heights, target = u.target, targetB = u.targetB,
                colStart = grids.colStart, colItems = grids.colItems, hp = u.hp, lastHitTick = u.lastHitTick, lastAttacker = u.lastAttacker,
                projectiles = projectiles, projectileCount = projectileCount, fx = fx, dead = dead, eventUnits = eventUnits,
                count = n, tick = tick, hRes = map.hRes, colRes = grids.colRes, fxCap = Config.MaxEffects,
                dt = Config.SimDt, invCell = map.invCell, colInv = grids.colInv
            }.Schedule(move).Complete();

            // Double buffering: the positions written by the move job become current.
            var tp = u.pos; u.pos = u.nextPos; u.nextPos = tp;
            var ty = u.yaw; u.yaw = u.nextYaw; u.nextYaw = ty;
            var th = u.height; u.height = u.nextHeight; u.nextHeight = th;

            for (int k = 0; k < dead.Length; k++) KillUnit(dead[k], true);

            long tPath = Stopwatch.GetTimestamp();
            orders.ProcessEvents(eventUnits);
            float pathMs = Ms(tPath);
            perf.pathMs += pathMs;

            economy.Tick();
            fields.Tick();
            buildings.Tick();

            long tAi = Stopwatch.GetTimestamp();
            if (aiEnabled && winner < 0) ai.Tick();
            float aiMs = Ms(tAi);
            perf.aiMs += aiMs;

            if (tick % 40 == 0)
            {
                // Flow fields nobody follows any more are returned to the pool.
                new MarkFieldUseJob { alive = u.alive, fieldId = u.fieldId, used = fieldUsed, count = u.highWater }.Run();
                ff.CollectGarbage(fieldUsed, tick, 100);
            }

            tick++;
            perf.ticks++;
            perf.simMs += Ms(t0) - pathMs - aiMs;
        }

        public void Dispose()
        {
            nav.fields.CompleteAll();
            ai.Dispose();
            if (Current == this) Current = null;
            projectiles.Dispose(); projectileCount.Dispose(); fx.Dispose(); dead.Dispose(); eventUnits.Dispose(); fieldUsed.Dispose();
            fog.Dispose(); grids.Dispose(); units.Dispose(); nav.Dispose(); tables.Dispose();
            if (ownsMap) map.Dispose();
            else buildings.RestoreMapFlags();     // a shared map (self-tests) must not keep this match's buildings
        }
    }
}
