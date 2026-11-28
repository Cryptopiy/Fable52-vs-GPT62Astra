using System;
using Unity.Collections;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>One entry of a unit's order queue (Shift+order, patrol legs).</summary>
    public struct QueuedOrder
    {
        public byte type;          // OrderType
        public byte loop;          // 1 = patrol leg: re-queued at the end when finished
        public ushort unitGen;
        public int unit;           // attack target / guard ward, -1 = none
        public float2 slot;        // personal destination
        public float2 center;      // group destination (flow-field goal)
    }

    /// <summary>Bits of UnitStore.flags.</summary>
    public static class UF
    {
        public const byte Arrived = 1;      // reached the slot of the current order
        public const byte Engaging = 2;     // left its task to chase an auto-acquired target
        public const byte Stationary = 4;   // did not want to move this tick (heavier in soft collisions)
        public const byte Construction = 8; // building not finished yet
        public const byte DirectSeek = 16;  // steering straight at the slot instead of following the field
    }

    /// <summary>Bits of UnitStore.events (set by jobs, consumed by managed code after the tick).</summary>
    public static class UE
    {
        public const byte OrderDone = 1;    // current order finished and the queue is not empty
        public const byte NeedPath = 2;     // standing outside the corridor of its flow field
        public const byte NeedChase = 4;    // explicit attack / guard target is far: wants a flow field to it
    }

    /// <summary>
    /// Struct-of-arrays storage for every unit and building of the match. Slots are stable (index + generation),
    /// freed slots are reused. All simulation jobs work directly on these arrays.
    /// </summary>
    public sealed class UnitStore : IDisposable
    {
        public const int QueueSize = 8;
        public readonly int capacity;
        public int highWater;                    // one past the highest slot in use
        public int aliveCount;
        readonly int[] freeStack;
        int freeCount;

        // identity
        public NativeArray<byte> alive, type, faction, flags, events;
        public NativeArray<ushort> gen;
        // transform (pos = x,z)
        public NativeArray<float2> pos, prevPos, vel, nextPos;
        public NativeArray<float> yaw, prevYaw, nextYaw, height, prevHeight, nextHeight;
        // state
        public NativeArray<float> hp;
        public NativeArray<byte> visMask;        // bit f = currently visible to faction f
        public NativeArray<byte> selected;
        public NativeArray<int> lastHitTick, lastAttacker;
        public NativeArray<ushort> aiGroup;
        // orders
        public NativeArray<byte> order, queueCount;
        public NativeArray<float2> slot, anchor, desiredVel;
        public NativeArray<int> fieldId, orderUnit;
        public NativeArray<ushort> orderUnitGen;
        public NativeArray<float> stuckT, bestDist;
        public NativeArray<float> airTimer;       // aircraft: egress timer; buildings: construction progress 0..1
        public NativeArray<QueuedOrder> queue;   // capacity * QueueSize
        // combat
        public NativeArray<int> target, targetB;
        public NativeArray<ushort> targetGen, targetBGen;
        public NativeArray<float> cdA, cdB, acquireT;
        public NativeArray<byte> shot;           // bit 0 = weapon A fired this tick, bit 1 = weapon B

        public UnitStore(int capacity)
        {
            this.capacity = capacity;
            freeStack = new int[capacity];
            var a = Allocator.Persistent;
            alive = new NativeArray<byte>(capacity, a); type = new NativeArray<byte>(capacity, a); faction = new NativeArray<byte>(capacity, a);
            flags = new NativeArray<byte>(capacity, a); events = new NativeArray<byte>(capacity, a); gen = new NativeArray<ushort>(capacity, a);
            pos = new NativeArray<float2>(capacity, a); prevPos = new NativeArray<float2>(capacity, a); vel = new NativeArray<float2>(capacity, a);
            nextPos = new NativeArray<float2>(capacity, a);
            yaw = new NativeArray<float>(capacity, a); prevYaw = new NativeArray<float>(capacity, a); nextYaw = new NativeArray<float>(capacity, a);
            height = new NativeArray<float>(capacity, a); prevHeight = new NativeArray<float>(capacity, a); nextHeight = new NativeArray<float>(capacity, a);
            hp = new NativeArray<float>(capacity, a); visMask = new NativeArray<byte>(capacity, a); selected = new NativeArray<byte>(capacity, a);
            lastHitTick = new NativeArray<int>(capacity, a); lastAttacker = new NativeArray<int>(capacity, a); aiGroup = new NativeArray<ushort>(capacity, a);
            order = new NativeArray<byte>(capacity, a); queueCount = new NativeArray<byte>(capacity, a);
            slot = new NativeArray<float2>(capacity, a); anchor = new NativeArray<float2>(capacity, a); desiredVel = new NativeArray<float2>(capacity, a);
            fieldId = new NativeArray<int>(capacity, a); orderUnit = new NativeArray<int>(capacity, a); orderUnitGen = new NativeArray<ushort>(capacity, a);
            stuckT = new NativeArray<float>(capacity, a); bestDist = new NativeArray<float>(capacity, a); airTimer = new NativeArray<float>(capacity, a);
            queue = new NativeArray<QueuedOrder>(capacity * QueueSize, a);
            target = new NativeArray<int>(capacity, a); targetB = new NativeArray<int>(capacity, a);
            targetGen = new NativeArray<ushort>(capacity, a); targetBGen = new NativeArray<ushort>(capacity, a);
            cdA = new NativeArray<float>(capacity, a); cdB = new NativeArray<float>(capacity, a); acquireT = new NativeArray<float>(capacity, a);
            shot = new NativeArray<byte>(capacity, a);
        }

        /// <summary>Allocates a slot and initialises every field. Returns -1 when the store is full.</summary>
        public int Create(UnitType t, int fac, float2 p, float y, float heading, float hitPoints)
        {
            int i;
            if (freeCount > 0) i = freeStack[--freeCount];
            else if (highWater < capacity) i = highWater++;
            else return -1;
            aliveCount++;
            alive[i] = 1; type[i] = (byte)t; faction[i] = (byte)fac; flags[i] = 0; events[i] = 0;
            pos[i] = p; prevPos[i] = p; nextPos[i] = p; vel[i] = float2.zero;
            yaw[i] = heading; prevYaw[i] = heading; nextYaw[i] = heading;
            height[i] = y; prevHeight[i] = y; nextHeight[i] = y;
            hp[i] = hitPoints; visMask[i] = (byte)(1 << fac); selected[i] = 0;
            lastHitTick[i] = -100000; lastAttacker[i] = -1; aiGroup[i] = 0;
            order[i] = (byte)OrderType.None; queueCount[i] = 0;
            slot[i] = p; anchor[i] = p; desiredVel[i] = float2.zero;
            fieldId[i] = -1; orderUnit[i] = -1; orderUnitGen[i] = 0;
            stuckT[i] = 0f; bestDist[i] = float.MaxValue; airTimer[i] = 0f;
            target[i] = -1; targetB[i] = -1; targetGen[i] = 0; targetBGen[i] = 0;
            // Stagger the first target search so thousands of units spawned together do not all scan in one tick.
            cdA[i] = 0f; cdB[i] = 0f; acquireT[i] = MapMath.Hash01((uint)i * 7919u + 13u) * Config.AcquireInterval;
            shot[i] = 0;
            return i;
        }

        /// <summary>Frees a slot. The generation changes so stale handles (targets, wards) stop matching.</summary>
        public void Free(int i)
        {
            if (alive[i] == 0) return;
            alive[i] = 0;
            gen[i] = (ushort)(gen[i] + 1);
            selected[i] = 0; fieldId[i] = -1; target[i] = -1; targetB[i] = -1; shot[i] = 0; events[i] = 0; queueCount[i] = 0;
            freeStack[freeCount++] = i;
            aliveCount--;
        }

        public bool IsValid(int i, ushort generation) { return i >= 0 && i < highWater && alive[i] != 0 && gen[i] == generation; }
        public bool IsAlive(int i) { return i >= 0 && i < highWater && alive[i] != 0; }

        public void Dispose()
        {
            alive.Dispose(); type.Dispose(); faction.Dispose(); flags.Dispose(); events.Dispose(); gen.Dispose();
            pos.Dispose(); prevPos.Dispose(); vel.Dispose(); nextPos.Dispose();
            yaw.Dispose(); prevYaw.Dispose(); nextYaw.Dispose(); height.Dispose(); prevHeight.Dispose(); nextHeight.Dispose();
            hp.Dispose(); visMask.Dispose(); selected.Dispose(); lastHitTick.Dispose(); lastAttacker.Dispose(); aiGroup.Dispose();
            order.Dispose(); queueCount.Dispose(); slot.Dispose(); anchor.Dispose(); desiredVel.Dispose();
            fieldId.Dispose(); orderUnit.Dispose(); orderUnitGen.Dispose(); stuckT.Dispose(); bestDist.Dispose(); airTimer.Dispose();
            queue.Dispose(); target.Dispose(); targetB.Dispose(); targetGen.Dispose(); targetBGen.Dispose();
            cdA.Dispose(); cdB.Dispose(); acquireT.Dispose(); shot.Dispose();
        }
    }
}
