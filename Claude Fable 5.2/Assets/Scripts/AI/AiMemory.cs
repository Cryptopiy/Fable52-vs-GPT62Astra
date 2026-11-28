using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    public struct SeenBuilding
    {
        public int unit;
        public ushort gen;
        public byte type;
        public float2 pos;
    }

    public struct AiAlert
    {
        public float2 pos;
        public byte attackerClass;   // TargetClass of the attacker, 255 = unknown
        public byte victimIsBuilding;
        public byte victimIsRobot;
        public float value;          // value of what is being hit
    }

    public sealed class KnownBuilding
    {
        public int unit;
        public ushort gen;
        public UnitType type;
        public float2 pos;
        public float lastSeen;
    }

    /// <summary>
    /// Everything the AI knows about the world (W-65). One Burst pass per second over all units collects only what
    /// its own faction can see (visMask bit) plus its own state; the managed part keeps a decaying memory of it.
    /// Nothing else in the AI is allowed to look at enemy units directly.
    /// </summary>
    public sealed class AiMemory : AiModule, IDisposable
    {
        readonly EnemyAI ai;
        readonly World world;
        public readonly int gridRes;            // influence grid cells per side
        public readonly float gridInv;          // cells per metre

        // --- job output
        NativeArray<int> seenNow, ownCount;
        NativeArray<float> foeNow, ownNow;      // value per influence cell, this scan
        NativeList<SeenBuilding> seenBuildings;
        NativeList<AiAlert> alertsNative;
        NativeArray<float> misc;                // [0..2] enemy Main Robot x, z, seen; [3..5] ships n, sum x, sum z; [6..8] aircraft n, sum x, sum z

        // --- memory
        public readonly float[] known = new float[Types.Count];       // remembered enemy count per type (decays)
        public readonly int[] seen = new int[Types.Count];            // visible right now
        public readonly int[] own = new int[Types.Count];             // own living entities per type
        public readonly float[] danger;                               // remembered enemy value per influence cell (decays)
        public readonly float[] ownInfluence;
        public readonly Dictionary<int, KnownBuilding> buildings = new Dictionary<int, KnownBuilding>();
        public readonly List<AiAlert> alerts = new List<AiAlert>();
        public bool robotKnown;
        public float2 robotPos;
        public float robotSeenTime = -1000f;
        public float firstContactTime = -1f;                          // first time any enemy unit was seen
        public float2 shipsPos, airPos;                               // centre of the enemy ships / aircraft seen last
        public float shipsSeenTime = -1000f, airSeenTime = -1000f;
        public float threatGround, threatAir, threatNaval;            // remembered enemy value by class
        public float ownArmyValue;
        readonly List<int> scratch = new List<int>();

        public AiMemory(EnemyAI ai)
        {
            this.ai = ai;
            world = ai.world;
            name = "Perception";
            interval = Config.AiPerceptionInterval;
            gridRes = world.grids.tgtRes / 2;                          // 78 m cells
            gridInv = gridRes / world.map.size;
            seenNow = new NativeArray<int>(Types.Count, Allocator.Persistent);
            ownCount = new NativeArray<int>(Types.Count, Allocator.Persistent);
            foeNow = new NativeArray<float>(gridRes * gridRes, Allocator.Persistent);
            ownNow = new NativeArray<float>(gridRes * gridRes, Allocator.Persistent);
            seenBuildings = new NativeList<SeenBuilding>(64, Allocator.Persistent);
            alertsNative = new NativeList<AiAlert>(64, Allocator.Persistent);
            misc = new NativeArray<float>(12, Allocator.Persistent);
            danger = new float[gridRes * gridRes];
            ownInfluence = new float[gridRes * gridRes];
        }

        public int CellOf(float2 p)
        {
            int cx = math.clamp((int)(p.x * gridInv), 0, gridRes - 1), cz = math.clamp((int)(p.y * gridInv), 0, gridRes - 1);
            return cz * gridRes + cx;
        }

        /// <summary>Remembered enemy value within `radius` of a point (how well defended a place is believed to be).</summary>
        public float DangerAround(float2 p, float radius) { return SumAround(danger, p, radius); }
        public float OwnAround(float2 p, float radius) { return SumAround(ownInfluence, p, radius); }

        float SumAround(float[] grid, float2 p, float radius)
        {
            int r = (int)math.ceil(radius * gridInv);
            int cx = (int)(p.x * gridInv), cz = (int)(p.y * gridInv);
            float sum = 0f;
            for (int z = cz - r; z <= cz + r; z++)
            {
                if (z < 0 || z >= gridRes) continue;
                for (int x = cx - r; x <= cx + r; x++)
                    if (x >= 0 && x < gridRes) sum += grid[z * gridRes + x];
            }
            return sum;
        }

        public override void Step()
        {
            UnitStore u = world.units;
            new AiPerceptionJob
            {
                alive = u.alive, type = u.type, faction = u.faction, visMask = u.visMask, gen = u.gen, pos = u.pos,
                lastHitTick = u.lastHitTick, lastAttacker = u.lastAttacker, stats = world.tables.stats,
                count = u.highWater, me = ai.me, tick = world.tick, gridRes = gridRes, gridInv = gridInv,
                seenNow = seenNow, ownCount = ownCount, foeNow = foeNow, ownNow = ownNow,
                seenBuildings = seenBuildings, alerts = alertsNative, misc = misc
            }.Run();

            float now = world.Time;
            float decay = math.pow(0.5f, interval / Config.AiMemoryHalfLife);
            threatGround = 0f; threatAir = 0f; threatNaval = 0f; ownArmyValue = 0f;
            bool anySeen = false;
            for (int t = 0; t < Types.Count; t++)
            {
                seen[t] = seenNow[t];
                own[t] = ownCount[t];
                if (seen[t] > 0) anySeen = true;
                // Stale information fades: the remembered count halves every AiMemoryHalfLife seconds unless refreshed.
                known[t] = math.max(seen[t], known[t] * decay);
                if (known[t] < 0.2f) known[t] = 0f;
                UnitDef d = Config.Units[t];
                if (Types.IsBuilding(t)) continue;
                float v = known[t] * d.cost;
                if (d.targetClass == TargetClass.Air) threatAir += v;
                else if (d.targetClass == TargetClass.Naval) threatNaval += v;
                else if (t != (int)UnitType.MainRobot) threatGround += v;
                if (t != (int)UnitType.MainRobot) ownArmyValue += own[t] * d.cost;
            }
            if (anySeen && firstContactTime < 0f) firstContactTime = now;

            float dangerDecay = math.pow(0.5f, interval / 60f);
            for (int i = 0; i < danger.Length; i++)
            {
                danger[i] = math.max(foeNow[i], danger[i] * dangerDecay);
                ownInfluence[i] = ownNow[i];
            }

            if (misc[2] > 0.5f) { robotKnown = true; robotPos = new float2(misc[0], misc[1]); robotSeenTime = now; }
            if (misc[3] > 0.5f) { shipsPos = new float2(misc[4], misc[5]) / misc[3]; shipsSeenTime = now; }
            if (misc[6] > 0.5f) { airPos = new float2(misc[7], misc[8]) / misc[6]; airSeenTime = now; }

            // Buildings: refresh what is visible, forget what was proven gone or is very old.
            for (int i = 0; i < seenBuildings.Length; i++)
            {
                SeenBuilding s = seenBuildings[i];
                KnownBuilding kb;
                if (!buildings.TryGetValue(s.unit, out kb) || kb.gen != s.gen) { kb = new KnownBuilding(); buildings[s.unit] = kb; }
                kb.unit = s.unit; kb.gen = s.gen; kb.type = (UnitType)s.type; kb.pos = s.pos; kb.lastSeen = now;
            }
            scratch.Clear();
            foreach (var kv in buildings)
            {
                KnownBuilding kb = kv.Value;
                if (now - kb.lastSeen < interval * 1.5f) continue;                       // seen in this scan
                bool visibleSpot = world.fog.visible[ai.me * world.fog.cells + world.fog.CellOf(kb.pos)] != 0;
                if (visibleSpot || now - kb.lastSeen > Config.AiBuildingMemorySeconds) scratch.Add(kv.Key);
            }
            for (int i = 0; i < scratch.Count; i++) buildings.Remove(scratch[i]);

            alerts.Clear();
            for (int i = 0; i < alertsNative.Length; i++) alerts.Add(alertsNative[i]);

            status = "sees " + SeenTotal() + " enemy units, remembers " + buildings.Count + " buildings, alerts " + alerts.Count;
        }

        int SeenTotal()
        {
            int n = 0;
            for (int t = 0; t < Types.UnitCount; t++) n += seen[t];
            return n;
        }

        public float KnownUnitsTotal()
        {
            float n = 0f;
            for (int t = 0; t < Types.UnitCount; t++) n += known[t];
            return n;
        }

        public void Dispose()
        {
            seenNow.Dispose(); ownCount.Dispose(); foeNow.Dispose(); ownNow.Dispose();
            seenBuildings.Dispose(); alertsNative.Dispose(); misc.Dispose();
        }
    }

    /// <summary>
    /// One linear pass over the unit arrays. Enemy entities are only counted when the visMask says the AI faction
    /// currently sees them: this is the single place where the fog-of-war rule is applied to the AI (W-78).
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct AiPerceptionJob : IJob
    {
        [ReadOnly] public NativeArray<byte> alive, type, faction, visMask;
        [ReadOnly] public NativeArray<ushort> gen;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<int> lastHitTick, lastAttacker;
        [ReadOnly] public NativeArray<UnitStats> stats;
        public int count, me, tick, gridRes;
        public float gridInv;
        public NativeArray<int> seenNow, ownCount;
        public NativeArray<float> foeNow, ownNow, misc;
        public NativeList<SeenBuilding> seenBuildings;
        public NativeList<AiAlert> alerts;

        public void Execute()
        {
            for (int t = 0; t < seenNow.Length; t++) { seenNow[t] = 0; ownCount[t] = 0; }
            for (int i = 0; i < foeNow.Length; i++) { foeNow[i] = 0f; ownNow[i] = 0f; }
            for (int i = 0; i < misc.Length; i++) misc[i] = 0f;
            seenBuildings.Clear(); alerts.Clear();
            int myBit = 1 << me;

            for (int i = 0; i < count; i++)
            {
                if (alive[i] == 0) continue;
                int t = type[i];
                UnitStats S = stats[t];
                int cx = math.clamp((int)(pos[i].x * gridInv), 0, gridRes - 1), cz = math.clamp((int)(pos[i].y * gridInv), 0, gridRes - 1);
                int cell = cz * gridRes + cx;
                if (faction[i] == me)
                {
                    ownCount[t]++;
                    if (S.isBuilding == 0 && t != (int)UnitType.MainRobot) ownNow[cell] += S.value;
                    // An own entity that was hit during the last 1.5 s raises an alert (W-69), one per influence cell.
                    if (tick - lastHitTick[i] <= 30 && alerts.Length < 64)
                    {
                        bool dup = false;
                        for (int k = 0; k < alerts.Length && !dup; k++)
                            if (math.distancesq(alerts[k].pos, pos[i]) < 150f * 150f) dup = true;
                        if (!dup)
                        {
                            int a = lastAttacker[i];
                            byte cls = 255;
                            if (a >= 0 && a < count && alive[a] != 0 && faction[a] != me) cls = stats[type[a]].targetClass;
                            alerts.Add(new AiAlert
                            {
                                pos = pos[i], attackerClass = cls, victimIsBuilding = S.isBuilding,
                                victimIsRobot = (byte)(t == (int)UnitType.MainRobot ? 1 : 0), value = math.max(S.value, 300f)
                            });
                        }
                    }
                    continue;
                }
                if ((visMask[i] & myBit) == 0) continue;            // hidden by the fog of war: the AI knows nothing about it
                seenNow[t]++;
                if (S.isBuilding != 0)
                {
                    if (seenBuildings.Length < 256) seenBuildings.Add(new SeenBuilding { unit = i, gen = gen[i], type = (byte)t, pos = pos[i] });
                    foeNow[cell] += 150f;
                }
                else
                {
                    foeNow[cell] += t == (int)UnitType.MainRobot ? 3000f : S.value;
                    if (t == (int)UnitType.MainRobot) { misc[0] = pos[i].x; misc[1] = pos[i].y; misc[2] = 1f; }
                    else if (S.targetClass == (byte)TargetClass.Naval) { misc[3] += 1f; misc[4] += pos[i].x; misc[5] += pos[i].y; }
                    else if (S.targetClass == (byte)TargetClass.Air) { misc[6] += 1f; misc[7] += pos[i].x; misc[8] += pos[i].y; }
                }
            }
        }
    }
}
