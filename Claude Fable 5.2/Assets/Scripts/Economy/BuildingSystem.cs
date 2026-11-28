using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>One building: footprint, construction state and (for factories) the production queue.</summary>
    public sealed class Building
    {
        public int unit;
        public ushort gen;
        public UnitType type;
        public int faction;
        public int x0, z0, x1, z1;              // footprint in nav cells, inclusive
        public float2 centre;
        public bool complete;
        public float progress;                  // construction 0..1
        public int field = -1;                  // Extractor: index of its resource field
        public readonly List<UnitType> queue = new List<UnitType>(Config.ProductionQueueMax);
        public float prodProgress;              // 0..1 of the first queue item
        public bool prodPaid;                   // cost of the first item already taken
        public bool waitingResources, waitingCap;
        public float2 rally, exit;
        public bool hasRally;
        public int rallyCounter;
        public bool IsFactory { get { return type == UnitType.GroundFactory || type == UnitType.AirFactory || type == UnitType.Shipyard; } }
    }

    /// <summary>
    /// Buildings (W-36 .. W-43): construction by the Main Robot, production queues with rally points, cancel with
    /// full refund, capacity and income bookkeeping. Placement rules live in BuildingSystem.Placement.cs.
    /// </summary>
    public sealed partial class BuildingSystem
    {
        readonly World world;
        public readonly List<Building> list = new List<Building>();
        readonly Dictionary<int, Building> byUnit = new Dictionary<int, Building>();
        readonly List<int> oneUnit = new List<int>(1);
        bool recount = true;

        public BuildingSystem(World world) { this.world = world; }

        public Building Get(int unit)
        {
            Building b;
            return byUnit.TryGetValue(unit, out b) ? b : null;
        }

        public int CountComplete(int faction, UnitType type)
        {
            int n = 0;
            for (int i = 0; i < list.Count; i++) if (list[i].faction == faction && list[i].type == type && list[i].complete) n++;
            return n;
        }

        public int Count(int faction, UnitType type)
        {
            int n = 0;
            for (int i = 0; i < list.Count; i++) if (list[i].faction == faction && list[i].type == type) n++;
            return n;
        }

        /// <summary>
        /// Creates the building at an already validated footprint. `instant` = finished at once (test panel spawn).
        /// The caller is responsible for the cost.
        /// </summary>
        public Building Create(UnitType type, int faction, in Footprint fp, bool instant)
        {
            UnitDef def = Config.Def(type);
            int unit = world.SpawnBuildingEntity(type, faction, fp.centre, fp.height, !instant);
            if (unit < 0) return null;
            var b = new Building
            {
                unit = unit, gen = world.units.gen[unit], type = type, faction = faction,
                x0 = fp.x0, z0 = fp.z0, x1 = fp.x1, z1 = fp.z1, centre = fp.centre, field = fp.field, exit = fp.exit
            };
            list.Add(b);
            byUnit[unit] = b;
            world.nav.QueueFootprint(b.x0, b.z0, b.x1, b.z1, true);     // W-56: paths update around the new obstacle
            if (b.field >= 0)
            {
                FieldSystem.Field f = world.fields.all[b.field];
                f.extractor = unit; f.extractorGen = b.gen;
            }
            world.units.airTimer[unit] = 0f;
            if (instant) Complete(b);
            return b;
        }

        void Complete(Building b)
        {
            b.complete = true;
            b.progress = 1f;
            UnitStore u = world.units;
            u.flags[b.unit] = (byte)(u.flags[b.unit] & ~UF.Construction);
            world.stats.buildingsBuilt[b.faction]++;
            recount = true;
            // The builder is free again.
            int robot = world.mainRobot[b.faction];
            if (robot >= 0 && u.order[robot] == (byte)OrderType.Build && u.orderUnit[robot] == b.unit) world.orders.StopUnit(robot);
        }

        /// <summary>Cancels a construction in progress with a full refund (W-42).</summary>
        public bool Cancel(Building b)
        {
            if (b == null || b.complete) return false;
            world.economy.Refund(b.faction, Config.Def(b.type).cost);
            Log.Info("Construction of " + Config.Def(b.type).name + " cancelled, " + Config.Def(b.type).cost + " refunded");
            world.KillUnit(b.unit, false);
            return true;
        }

        public bool Enqueue(Building b, UnitType t)
        {
            if (b == null || !b.complete || !b.IsFactory || b.queue.Count >= Config.ProductionQueueMax) return false;
            b.queue.Add(t);
            return true;
        }

        /// <summary>Removes a queue item; the running item returns its full cost (W-42).</summary>
        public bool CancelItem(Building b, int index)
        {
            if (b == null || index < 0 || index >= b.queue.Count) return false;
            if (index == 0)
            {
                if (b.prodPaid) world.economy.Refund(b.faction, Config.Def(b.queue[0]).cost);
                b.prodPaid = false; b.prodProgress = 0f;
            }
            b.queue.RemoveAt(index);
            return true;
        }

        public void ClearQueue(Building b)
        {
            while (b.queue.Count > 0) CancelItem(b, b.queue.Count - 1);
        }

        public void SetRally(Building b, float2 p)
        {
            b.rally = world.map.ClampToMap(p, 10f);
            b.hasRally = true;
            b.rallyCounter = 0;
        }

        /// <summary>Entity is about to be removed (destroyed or cancelled).</summary>
        public void OnDestroyed(int unit)
        {
            Building b;
            if (!byUnit.TryGetValue(unit, out b)) return;
            byUnit.Remove(unit);
            list.Remove(b);
            world.nav.QueueFootprint(b.x0, b.z0, b.x1, b.z1, false);    // W-56: routes reopen
            if (b.field >= 0)
            {
                FieldSystem.Field f = world.fields.all[b.field];
                if (f.extractor == unit) f.extractor = -1;
            }
            recount = true;
            UpdateEconomyCounts();      // W-43: a lost Storage shrinks the capacity immediately
        }

        /// <summary>Clears the Building bits this match wrote into a map that outlives it (shared map of the self-tests).</summary>
        public void RestoreMapFlags()
        {
            MapData map = world.map;
            for (int i = 0; i < list.Count; i++)
            {
                Building b = list[i];
                for (int z = b.z0; z <= b.z1; z++)
                    for (int x = b.x0; x <= b.x1; x++)
                    {
                        int c = z * map.navRes + x;
                        map.navGround[c] = (byte)(map.navGround[c] & ~NavFlag.Building);
                        map.navNaval[c] = (byte)(map.navNaval[c] & 1);
                    }
            }
        }

        public void Transfer(int unit, int newFaction)
        {
            Building b;
            if (!byUnit.TryGetValue(unit, out b)) return;
            b.faction = newFaction;
            world.TransferEntity(unit, newFaction);
            recount = true;
        }

        void UpdateEconomyCounts()
        {
            if (!recount) return;
            recount = false;
            Economy e = world.economy;
            for (int f = 0; f < Types.FactionCount; f++) { e.extractors[f] = 0; e.storages[f] = 0; }
            for (int i = 0; i < list.Count; i++)
            {
                Building b = list[i];
                if (!b.complete) continue;
                if (b.type == UnitType.Storage) e.storages[b.faction]++;
                // W-41: an Extractor pays only while its field belongs to its faction.
                else if (b.type == UnitType.Extractor && b.field >= 0 && world.fields.all[b.field].owner == b.faction) e.extractors[b.faction]++;
            }
            e.RecomputeCapacity();
        }

        public void Tick()
        {
            UnitStore u = world.units;
            float dt = Config.SimDt;
            // Field ownership can change without any building event: refresh the income counts twice a second.
            if (world.tick % 10 == 0) recount = true;
            UpdateEconomyCounts();

            for (int i = list.Count - 1; i >= 0; i--)
            {
                Building b = list[i];
                UnitDef def = Config.Def(b.type);
                if (!b.complete)
                {
                    // Construction advances only while the Main Robot is assigned to this site and close to it.
                    int robot = world.mainRobot[b.faction];
                    if (robot < 0 || u.order[robot] != (byte)OrderType.Build || u.orderUnit[robot] != b.unit || u.orderUnitGen[robot] != b.gen) continue;
                    if (math.distance(u.pos[robot], b.centre) - def.radius > Config.BuildRange) continue;
                    float step = dt / def.buildTime;
                    b.progress += step;
                    u.airTimer[b.unit] = b.progress;        // the renderer reads the progress from this per-entity float
                    u.hp[b.unit] = math.min(def.hp, u.hp[b.unit] + def.hp * 0.9f * step);
                    if (b.progress >= 1f) Complete(b);
                    continue;
                }
                if (b.IsFactory && b.queue.Count > 0) Produce(b, dt);
            }
        }

        void Produce(Building b, float dt)
        {
            UnitType item = b.queue[0];
            UnitDef def = Config.Def(item);
            if (!b.prodPaid)
            {
                // The cost is taken when the item starts (documented choice for W-38); until then it just waits.
                b.waitingCap = world.unitCount[b.faction] >= Config.MaxUnitsPerFaction;
                if (b.waitingCap) { world.capReached = true; return; }
                b.waitingResources = !world.economy.TrySpend(b.faction, def.cost);
                if (b.waitingResources) return;
                b.prodPaid = true;
                b.prodProgress = 0f;
            }
            b.prodProgress += dt / def.buildTime;
            if (b.prodProgress < 1f) return;

            float2 at = b.type == UnitType.AirFactory ? b.centre : b.exit;
            float2 outward = math.normalizesafe(at - b.centre, math.normalizesafe(world.map.Center - b.centre, new float2(1f, 0f)));
            int unit = world.SpawnUnit(item, b.faction, at, math.atan2(outward.y, outward.x));
            if (unit < 0) return;                       // cap reached in the meantime: retry next tick, cost stays paid
            b.queue.RemoveAt(0);
            b.prodPaid = false;
            b.prodProgress = 0f;

            // Leave the exit free: walk to the rally point (W-38) or a few metres out of the factory.
            float2 target = b.hasRally ? b.rally : world.map.ClampToMap(at + outward * Config.RallyDefaultDistance, 10f);
            oneUnit.Clear();
            oneUnit.Add(unit);
            world.orders.MoveToSlot(oneUnit, target, b.rallyCounter);
            b.rallyCounter = (b.rallyCounter + 1) % 96;
            world.ai.OnUnitProduced(unit, b.faction);
        }
    }
}
