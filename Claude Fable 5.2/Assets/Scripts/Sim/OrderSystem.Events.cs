using Unity.Collections;
using Unity.Mathematics;

namespace WarStrategy
{
    public sealed partial class OrderSystem
    {
        const int QS = UnitStore.QueueSize;

        /// <summary>
        /// Gives one unit an order. fieldId >= 0: use this (already requested) flow field; -1: no field needed;
        /// -2: request the field when the order becomes active.
        /// queue = Shift was held (W-48): the order is appended when the unit is still busy.
        /// </summary>
        void Issue(int i, QueuedOrder q, bool queue, bool forceAppend, int fieldId)
        {
            UnitStore u = world.units;
            if (forceAppend || (queue && CompletesByItself(u.order[i])))
            {
                int c = u.queueCount[i];
                if (c < QS) { u.queue[i * QS + c] = q; u.queueCount[i] = (byte)(c + 1); }
                return;
            }
            if (!queue) u.queueCount[i] = 0;        // a plain order replaces everything that was queued
            if (fieldId == -2) ActivateWithPath(i, q);
            else Activate(i, q, fieldId);
        }

        float2 LastQueuedSlot(int i)
        {
            UnitStore u = world.units;
            int c = u.queueCount[i];
            return c > 0 ? u.queue[i * QS + c - 1].slot : u.slot[i];
        }

        void Activate(int i, QueuedOrder q, int fieldId)
        {
            UnitStore u = world.units;
            u.order[i] = q.type;
            u.slot[i] = q.slot;
            u.orderUnit[i] = q.unit;
            u.orderUnitGen[i] = q.unitGen;
            u.fieldId[i] = fieldId;
            u.flags[i] = (byte)(u.flags[i] & ~(UF.Arrived | UF.Engaging | UF.DirectSeek));
            u.stuckT[i] = 0f;
            u.bestDist[i] = float.MaxValue;
            if (q.type == (byte)OrderType.Guard) u.anchor[i] = q.unit >= 0 ? u.pos[i] : q.slot;
        }

        /// <summary>Chase goals are snapped to a 39 m lattice so a whole army hunting one target shares a few fields.</summary>
        float2 ChaseGoal(float2 p)
        {
            float g = world.map.cell * 8f;
            return (math.floor(p / g) + 0.5f) * g;
        }

        /// <summary>Activates an order for one unit and requests the flow field it needs.</summary>
        void ActivateWithPath(int i, QueuedOrder q)
        {
            UnitStore u = world.units;
            MoveClass mc = Config.Units[u.type[i]].move;
            if (q.type == (byte)OrderType.Attack)
            {
                if (!u.IsValid(q.unit, q.unitGen)) { NextOrIdle(i); return; }
                q.slot = u.pos[q.unit];
                q.center = ChaseGoal(q.slot);
            }
            if (mc == MoveClass.Air || q.type == (byte)OrderType.Guard || q.type == (byte)OrderType.Hold) { Activate(i, q, -1); return; }

            int layer = mc == MoveClass.Naval ? NavSystem.Naval : NavSystem.Ground;
            NavSystem nav = world.nav;
            int comp = nav.ComponentAt(layer, u.pos[i]);
            int goalCell = comp == 0 ? -1 : nav.NearestPassableCell(layer, q.center, comp);
            if (goalCell < 0) { StopUnit(i); return; }
            int cell = world.map.CellAt(u.pos[i]);
            if (!nav.Layer(layer).Passable(cell)) cell = nav.NearestPassableCell(layer, u.pos[i], comp);
            single.Clear();
            if (cell >= 0) single.Add(cell);
            Activate(i, q, nav.fields.Request(layer, goalCell, single, world.tick));
        }

        void NextOrIdle(int i)
        {
            UnitStore u = world.units;
            int c = u.queueCount[i];
            if (c == 0) { StopUnit(i); return; }
            QueuedOrder next = u.queue[i * QS];
            for (int k = 1; k < c; k++) u.queue[i * QS + k - 1] = u.queue[i * QS + k];
            u.queueCount[i] = (byte)(c - 1);
            ActivateWithPath(i, next);
        }

        /// <summary>Handles the events the think job raised this tick (only the units that raised one are visited).</summary>
        public void ProcessEvents(NativeList<int> eventUnits)
        {
            UnitStore u = world.units;
            for (int k = 0; k < eventUnits.Length; k++)
            {
                int i = eventUnits[k];
                if (u.alive[i] == 0) continue;
                byte ev = u.events[i];
                if ((ev & UE.OrderDone) != 0) AdvanceQueue(i);
                if ((ev & UE.NeedPath) != 0) ExtendPath(i);
                if ((ev & UE.NeedChase) != 0) RefreshChase(i);
            }
        }

        void AdvanceQueue(int i)
        {
            UnitStore u = world.units;
            int c = u.queueCount[i];
            if (u.order[i] == (byte)OrderType.Patrol)
            {
                if (c == 0) { StopUnit(i); return; }       // a loop of one point is no patrol
                // The finished leg goes to the back of the queue: patrols run until another order arrives.
                int fid = u.fieldId[i];
                float2 centre = fid >= 0 ? world.nav.fields.fieldGoal[fid] : u.slot[i];
                if (c < QS)
                {
                    u.queue[i * QS + c] = new QueuedOrder { type = (byte)OrderType.Patrol, loop = 1, unit = -1, slot = u.slot[i], center = centre };
                    u.queueCount[i] = (byte)(c + 1);
                }
            }
            NextOrIdle(i);
        }

        /// <summary>The unit stands outside the corridor of its flow field: extend the field, or stop if it got cut off.</summary>
        void ExtendPath(int i)
        {
            UnitStore u = world.units;
            int fid = u.fieldId[i];
            if (fid < 0) return;
            FlowFieldSystem ff = world.nav.fields;
            NavLayer L = world.nav.Layer(ff.LayerOf(fid));
            int cell = world.map.CellAt(u.pos[i]);
            if (!L.Passable(cell)) return;
            if (L.ComponentOfCell(cell) != L.ComponentOfCell(ff.GoalCellOf(fid)))
            {
                // A building closed the only way: this is now the nearest reachable point (W-52).
                if (u.order[i] == (byte)OrderType.Build) return;
                StopUnit(i);
                return;
            }
            ff.Extend(fid, cell, world.tick);
        }

        /// <summary>An attacked unit or a guarded ward moved on: request a field to where it is now.</summary>
        void RefreshChase(int i)
        {
            UnitStore u = world.units;
            int other = u.orderUnit[i];
            if (!u.IsValid(other, u.orderUnitGen[i])) return;
            MoveClass mc = Config.Units[u.type[i]].move;
            if (mc == MoveClass.Air) return;
            int layer = mc == MoveClass.Naval ? NavSystem.Naval : NavSystem.Ground;
            NavSystem nav = world.nav;
            int comp = nav.ComponentAt(layer, u.pos[i]);
            if (comp == 0) return;
            int goalCell = nav.NearestPassableCell(layer, ChaseGoal(u.pos[other]), comp);
            if (goalCell < 0) return;
            int cell = world.map.CellAt(u.pos[i]);
            if (!nav.Layer(layer).Passable(cell)) return;
            single.Clear();
            single.Add(cell);
            u.fieldId[i] = nav.fields.Request(layer, goalCell, single, world.tick);
            u.flags[i] = (byte)(u.flags[i] & ~UF.DirectSeek);
        }
    }
}
