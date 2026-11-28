using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// The single entry point for orders, used by the player UI, the enemy AI, factories (rally) and the tests, so
    /// every faction plays by the same rules. A group order is planned once: units are split by movement class and
    /// reachable area, get a shared flow field per destination and personal arrival slots (W-46 .. W-52).
    /// OrderSystem.cs = public orders and group planning; OrderSystem.Events.cs = queue handling and path events.
    /// </summary>
    public sealed partial class OrderSystem
    {
        readonly World world;
        readonly List<int> ground = new List<int>(), naval = new List<int>(), air = new List<int>();
        readonly List<int> startCells = new List<int>(), single = new List<int>(1);
        readonly List<float2> slots = new List<float2>();
        readonly Dictionary<int, List<int>> byComponent = new Dictionary<int, List<int>>();
        readonly Stack<List<int>> listPool = new Stack<List<int>>();
        float[] sortKeys = new float[256];
        int[] sortItems = new int[256];

        /// <summary>Latest notice for the player ("destination unreachable"), with the tick it was raised.</summary>
        public string notice;
        public int noticeTick = -1000;

        public OrderSystem(World world) { this.world = world; }

        void Notice(List<int> who, string text)
        {
            if (who.Count > 0 && world.units.faction[who[0]] == Types.Player) { notice = text; noticeTick = world.tick; }
        }

        static bool CompletesByItself(byte order)
        {
            return order == (byte)OrderType.Move || order == (byte)OrderType.AttackMove || order == (byte)OrderType.Attack ||
                   order == (byte)OrderType.Patrol || order == (byte)OrderType.Build;
        }

        // ------------------------------------------------------------------ public orders

        /// <summary>Move (type = Move) or attack-move (type = AttackMove) of a group to a point.</summary>
        public void Move(List<int> who, float2 target, bool queue, OrderType type = OrderType.Move)
        {
            PlanGroup(who, target, type, queue, 0, 0, false);
        }

        /// <summary>Single-unit style move that takes the n-th slot around the target (factory rally points).</summary>
        public void MoveToSlot(List<int> who, float2 target, int slotOffset)
        {
            PlanGroup(who, target, OrderType.Move, false, 0, slotOffset, false);
        }

        /// <summary>Patrol between the place the group stands now and the target, attacking on the way (W-47).</summary>
        public void Patrol(List<int> who, float2 target, bool queue)
        {
            if (who.Count == 0) return;
            UnitStore u = world.units;
            if (queue)
            {
                // Shift+Patrol on a patrolling group adds one more point to the loop.
                PlanGroup(who, target, OrderType.Patrol, true, 1, 0, false);
                return;
            }
            float2 centroid = float2.zero;
            for (int k = 0; k < who.Count; k++) centroid += u.pos[who[k]];
            centroid /= who.Count;
            PlanGroup(who, target, OrderType.Patrol, false, 1, 0, false);     // first leg: go to the target
            PlanGroup(who, centroid, OrderType.Patrol, true, 1, 0, true);     // second leg: back to where we started
        }

        /// <summary>Attack one enemy unit or building. Units whose weapons cannot hit it attack-move next to it instead.</summary>
        public void Attack(List<int> who, int enemy, bool queue)
        {
            UnitStore u = world.units;
            if (!u.IsAlive(enemy)) return;
            int targetBit = 1 << (int)Config.Units[u.type[enemy]].targetClass;
            ground.Clear();     // reused as "cannot attack" list
            for (int k = 0; k < who.Count; k++)
            {
                int i = who[k];
                if (!u.IsAlive(i) || Types.IsBuilding(u.type[i])) continue;
                UnitDef d = Config.Units[u.type[i]];
                if (!d.weaponA.Enabled || ((int)d.weaponA.targets & targetBit) == 0) { ground.Add(i); continue; }
                var q = new QueuedOrder { type = (byte)OrderType.Attack, unit = enemy, unitGen = u.gen[enemy], slot = u.pos[enemy], center = u.pos[enemy] };
                Issue(i, q, queue, false, -2);
            }
            if (ground.Count > 0)
            {
                var others = new List<int>(ground);
                Move(others, u.pos[enemy], queue, OrderType.AttackMove);
            }
        }

        /// <summary>Guard a friendly unit: follow it and fight whatever comes near (W-46, W-47).</summary>
        public void GuardUnit(List<int> who, int ward, bool queue)
        {
            UnitStore u = world.units;
            if (!u.IsAlive(ward)) return;
            for (int k = 0; k < who.Count; k++)
            {
                int i = who[k];
                if (i == ward || !u.IsAlive(i) || Types.IsBuilding(u.type[i])) continue;
                var q = new QueuedOrder { type = (byte)OrderType.Guard, unit = ward, unitGen = u.gen[ward], slot = u.pos[ward], center = u.pos[ward] };
                Issue(i, q, queue, false, -1);
            }
        }

        /// <summary>Guard a position: go there, then hold the area and return after every fight.</summary>
        public void GuardPosition(List<int> who, float2 target, bool queue)
        {
            PlanGroup(who, target, OrderType.Move, queue, 0, 0, false);
            // The Guard order itself is queued behind the move with each unit's own slot as its post.
            UnitStore u = world.units;
            for (int k = 0; k < who.Count; k++)
            {
                int i = who[k];
                if (!u.IsAlive(i) || Types.IsBuilding(u.type[i])) continue;
                float2 post = LastQueuedSlot(i);
                var q = new QueuedOrder { type = (byte)OrderType.Guard, unit = -1, slot = post, center = post };
                Issue(i, q, true, false, -1);
            }
        }

        public void Stop(List<int> who)
        {
            for (int k = 0; k < who.Count; k++) StopUnit(who[k]);
        }

        public void StopUnit(int i)
        {
            UnitStore u = world.units;
            if (!u.IsAlive(i) || Types.IsBuilding(u.type[i])) return;
            u.order[i] = (byte)OrderType.None;
            u.queueCount[i] = 0;
            u.fieldId[i] = -1;
            u.anchor[i] = u.pos[i]; u.slot[i] = u.pos[i];
            u.orderUnit[i] = -1;
            u.flags[i] = (byte)(u.flags[i] & ~(UF.Arrived | UF.Engaging | UF.DirectSeek));
            u.stuckT[i] = 0f; u.bestDist[i] = float.MaxValue;
        }

        public void Hold(List<int> who)
        {
            UnitStore u = world.units;
            for (int k = 0; k < who.Count; k++)
            {
                int i = who[k];
                if (!u.IsAlive(i) || Types.IsBuilding(u.type[i])) continue;
                StopUnit(i);
                u.order[i] = (byte)OrderType.Hold;
            }
        }

        /// <summary>Sends the Main Robot to a construction site; it builds while it stays next to it (W-36).</summary>
        public void Build(int robot, Building site)
        {
            UnitStore u = world.units;
            if (!u.IsAlive(robot) || site == null) return;
            float2 from = math.normalizesafe(u.pos[robot] - site.centre, new float2(1f, 0f));
            // Stand beyond the footprint's corner distance so the goal can never end up inside the new building.
            float hx = (site.x1 - site.x0 + 1) * world.map.cell * 0.5f, hz = (site.z1 - site.z0 + 1) * world.map.cell * 0.5f;
            float2 stand = site.centre + from * (math.sqrt(hx * hx + hz * hz) + 6f);
            var q = new QueuedOrder { type = (byte)OrderType.Build, unit = site.unit, unitGen = site.gen, slot = stand, center = stand };
            u.queueCount[robot] = 0;
            ActivateWithPath(robot, q);
        }

        // ------------------------------------------------------------------ group planning

        List<int> RentList() { return listPool.Count > 0 ? listPool.Pop() : new List<int>(); }

        void PlanGroup(List<int> who, float2 target, OrderType type, bool queue, byte loop, int slotOffset, bool append)
        {
            UnitStore u = world.units;
            target = world.map.ClampToMap(target, world.map.cell * 2f);
            ground.Clear(); naval.Clear(); air.Clear();
            for (int k = 0; k < who.Count; k++)
            {
                int i = who[k];
                if (!u.IsAlive(i)) continue;
                MoveClass mc = Config.Units[u.type[i]].move;
                if (mc == MoveClass.Ground) ground.Add(i);
                else if (mc == MoveClass.Naval) naval.Add(i);
                else if (mc == MoveClass.Air) air.Add(i);
            }
            bool unreachable = false;
            PlanLayer(ground, NavSystem.Ground, target, type, queue, loop, slotOffset, append, ref unreachable);
            PlanLayer(naval, NavSystem.Naval, target, type, queue, loop, slotOffset, append, ref unreachable);
            PlanAir(air, target, type, queue, loop, append);
            if (unreachable) Notice(who, "Destination unreachable: moving to the nearest reachable point");
        }

        void PlanLayer(List<int> list, int layer, float2 target, OrderType type, bool queue, byte loop, int slotOffset, bool append, ref bool unreachable)
        {
            if (list.Count == 0) return;
            UnitStore u = world.units;
            NavSystem nav = world.nav;
            MapData map = world.map;

            // Units standing in different connected areas (islands, lakes) each go to their own nearest reachable goal.
            foreach (var kv in byComponent) { kv.Value.Clear(); listPool.Push(kv.Value); }
            byComponent.Clear();
            for (int k = 0; k < list.Count; k++)
            {
                int comp = nav.ComponentAt(layer, u.pos[list[k]]);
                if (comp == 0) continue;
                List<int> sub;
                if (!byComponent.TryGetValue(comp, out sub)) { sub = RentList(); byComponent[comp] = sub; }
                sub.Add(list[k]);
            }

            foreach (var kv in byComponent)
            {
                List<int> sub = kv.Value;
                int n = sub.Count;
                int goalCell = nav.NearestPassableCell(layer, target, kv.Key);
                if (goalCell < 0) continue;
                float2 goal = map.CellCenter(goalCell);
                if (math.distance(goal, target) > map.cell * 2.5f) unreachable = true;      // W-51 / W-52

                float rSum = 0f, rMax = 0f;
                for (int k = 0; k < n; k++) { float r = Config.Units[u.type[sub[k]]].radius; rSum += r; rMax = math.max(rMax, r); }
                float spacing = Config.SlotSpacingFactor * 0.5f * (rSum / n + rMax);
                slots.Clear();
                nav.slots.Find(layer, goalCell, target, n + slotOffset, spacing, slots);
                if (slots.Count == 0) slots.Add(goal);

                // W-49: nearest unit takes the innermost slot, later arrivals fill the space around it.
                if (sortKeys.Length < n) { sortKeys = new float[n * 2]; sortItems = new int[n * 2]; }
                for (int k = 0; k < n; k++) { sortItems[k] = sub[k]; sortKeys[k] = math.distancesq(u.pos[sub[k]], goal); }
                Array.Sort(sortKeys, sortItems, 0, n);

                startCells.Clear();
                for (int k = 0; k < n; k++)
                {
                    int cell = map.CellAt(u.pos[sortItems[k]]);
                    if (!nav.Layer(layer).Passable(cell)) cell = nav.NearestPassableCell(layer, u.pos[sortItems[k]], kv.Key);
                    if (cell >= 0) startCells.Add(cell);
                }
                // One shared flow field for the whole group; it is computed in the background over the next frames.
                int fid = nav.fields.Request(layer, goalCell, startCells, world.tick);
                for (int k = 0; k < n; k++)
                {
                    float2 s = slots[math.min(k + slotOffset, slots.Count - 1)];
                    var q = new QueuedOrder { type = (byte)type, loop = loop, unit = -1, slot = s, center = goal };
                    Issue(sortItems[k], q, queue, append, fid);
                }
            }
        }

        void PlanAir(List<int> list, float2 target, OrderType type, bool queue, byte loop, bool append)
        {
            if (list.Count == 0) return;
            UnitStore u = world.units;
            int n = list.Count;
            slots.Clear();
            SlotFinder.FindAir(world.map, target, n, 26f, slots);
            if (sortKeys.Length < n) { sortKeys = new float[n * 2]; sortItems = new int[n * 2]; }
            for (int k = 0; k < n; k++) { sortItems[k] = list[k]; sortKeys[k] = math.distancesq(u.pos[list[k]], target); }
            Array.Sort(sortKeys, sortItems, 0, n);
            for (int k = 0; k < n; k++)
            {
                var q = new QueuedOrder { type = (byte)type, loop = loop, unit = -1, slot = slots[k], center = target };
                Issue(sortItems[k], q, queue, append, -1);
            }
        }
    }
}
