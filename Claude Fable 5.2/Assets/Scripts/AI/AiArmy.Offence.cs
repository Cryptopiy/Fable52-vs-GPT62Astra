using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    public sealed partial class AiArmy
    {
        readonly List<int> fighters = new List<int>(), bombers = new List<int>(), arrived = new List<int>(64);

        // ------------------------------------------------------------------ attack waves (W-67)

        void UpdateWaves()
        {
            float now = world.Time;
            AiMemory mem = ai.memory;

            if (forming.state == GroupState.Forming)
            {
                // Keep the wave gathered at the rally point: members still on their way are called in with one shared
                // order, the ones that have arrived hold position there until the wave is launched (W-67), so the
                // assembly does not drift off after every stray enemy.
                if (forming.units.Count > 0 && now - forming.orderTime > 15f)
                {
                    UnitStore u = world.units;
                    tmp.Clear(); arrived.Clear();
                    for (int k = 0; k < forming.units.Count; k++)
                    {
                        int i = forming.units[k];
                        if (u.order[i] == (byte)OrderType.Hold) continue;
                        if (math.distance(u.pos[i], rally) < Config.AiRegroupRadius) arrived.Add(i); else tmp.Add(i);
                    }
                    if (tmp.Count > 0) world.orders.Move(tmp, rally, false, OrderType.AttackMove);
                    if (arrived.Count > 0) world.orders.Hold(arrived);
                    forming.orderTime = now; forming.target = rally; forming.targetName = "gather and hold at the rally point";
                }
                // Attack when the wave is big enough for what we know of the enemy, never as a trickle of small groups.
                int need = (int)(Config.AiFirstWaveSize * math.pow(Config.AiWaveGrowth, math.min(wavesLaunched, 6)));
                float enemy = mem.threatGround + mem.threatAir * 0.5f;
                bool strong = forming.units.Count >= need && forming.value >= enemy * Config.AiAttackAdvantage;
                bool overdue = wavesLaunched == 0 && now >= Config.AiFirstWaveLatest && forming.units.Count >= 6;
                bool huge = forming.units.Count >= need * 2;
                if (strong || overdue || huge) Launch();
            }

            for (int k = waves.Count - 1; k >= 0; k--)
            {
                AiGroup w = waves[k];
                if (w.units.Count == 0) { waves.RemoveAt(k); groups.Remove(w); continue; }
                if (w.state == GroupState.Marching)
                {
                    float around = mem.DangerAround(w.centroid, 320f);
                    if (w.value < w.startValue * Config.AiRetreatRatio && around > w.value)
                    {
                        // Clearly losing: pull out and regroup with the next wave instead of feeding units piecemeal.
                        world.orders.Move(w.units, rally, false, OrderType.Move);
                        w.state = GroupState.Retreating; w.orderTime = now; w.target = rally; w.targetName = "retreat and regroup";
                        Log.Info("[AI] wave retreats: " + (int)w.value + " of " + (int)w.startValue + " left against ~" + (int)around);
                        continue;
                    }
                    bool arrived = math.distance(w.centroid, w.target) < 220f;
                    bool cleared = mem.DangerAround(w.target, 300f) < 200f;
                    if ((arrived && cleared && now - w.orderTime > 8f) || now - w.orderTime > 40f)
                    {
                        PickTarget(w);
                        Send(w);
                    }
                }
                else if (w.state == GroupState.Retreating)
                {
                    if (math.distance(w.centroid, rally) < Config.AiRegroupRadius || now - w.orderTime > 150f)
                    {
                        MoveAll(w, forming);
                        waves.RemoveAt(k); groups.Remove(w);
                    }
                }
            }
        }

        void Launch()
        {
            AiGroup w = NewGroup(GroupRole.Wave, GroupState.Marching);
            MoveAll(forming, w);
            Refresh(w);
            w.startValue = w.value;
            waves.Add(w);
            wavesLaunched++;
            if (firstWaveTime < 0f) firstWaveTime = world.Time;
            PickTarget(w);
            Send(w);
            Log.Info("[AI] attack wave " + wavesLaunched + " launched at " + world.Time.ToString("F0") + " s: " + w.units.Count +
                     " units (value " + (int)w.value + ") -> " + w.targetName);
        }

        void Send(AiGroup w)
        {
            world.orders.Move(w.units, w.target, false, OrderType.AttackMove);
            w.orderTime = world.Time;
            w.state = GroupState.Marching;
        }

        /// <summary>
        /// Strategic target (W-68): the enemy Main Robot when it was seen recently and the wave can kill it, otherwise
        /// the weakest defended known Extractor, then factories and other buildings, else the enemy start area.
        /// </summary>
        void PickTarget(AiGroup w)
        {
            AiMemory mem = ai.memory;
            float now = world.Time;
            if (mem.robotKnown && now - mem.robotSeenTime < 45f && w.value >= 4500f)
            {
                w.target = mem.robotPos; w.targetName = "enemy Main Robot (seen, killable)";
                return;
            }
            KnownBuilding best = null; float bestScore = float.MinValue; float bestDefence = 0f;
            foreach (var kv in mem.buildings)
            {
                KnownBuilding kb = kv.Value;
                float defended = mem.DangerAround(kb.pos, 300f);
                float score = kb.type == UnitType.Extractor ? 900f : (kb.type == UnitType.Storage ? 300f : 600f);
                score -= defended * 0.25f + math.distance(w.centroid, kb.pos) * 0.05f;
                if (defended > w.value * 1.2f) score -= 2000f;             // not a fight this wave can win
                if (score > bestScore) { bestScore = score; best = kb; bestDefence = defended; }
            }
            if (best != null)
            {
                w.target = best.pos;
                w.targetName = "enemy " + Config.Def(best.type).name + " (defence ~" + (int)bestDefence + ")";
                return;
            }
            float2 enemyStart = world.map.starts[ai.foe];
            if (math.distance(w.centroid, enemyStart) > 260f || mem.DangerAround(enemyStart, 300f) > 200f)
            {
                w.target = enemyStart; w.targetName = "enemy start area";
                return;
            }
            // Nothing known and the enemy base is empty: sweep a field the enemy might hold.
            int n = world.fields.all.Length;
            FieldSystem.Field f = world.fields.all[ai.rng.NextInt(n)];
            w.target = f.pos; w.targetName = "sweep towards a resource field";
        }

        // ------------------------------------------------------------------ navy (W-70)

        void UpdateNavy()
        {
            if (naval.units.Count == 0 || naval.state == GroupState.Responding) return;
            float now = world.Time;
            if (now - naval.orderTime < 12f) return;
            AiMemory mem = ai.memory;
            MapData map = world.map;

            if (now - mem.shipsSeenTime < 60f)
            {
                world.orders.Move(naval.units, mem.shipsPos, false, OrderType.AttackMove);
                naval.target = mem.shipsPos; naval.targetName = "counter enemy ships"; naval.orderTime = now; naval.state = GroupState.Marching;
                return;
            }
            // Enemy assets within ~440 m of the sea: Cruiser missiles reach them from the water.
            KnownBuilding best = null; float bestD = float.MaxValue;
            foreach (var kv in mem.buildings)
            {
                KnownBuilding kb = kv.Value;
                if (map.coastDist[map.CellAt(kb.pos)] == 255) continue;
                float d = math.distance(naval.centroid, kb.pos);
                if (d < bestD) { bestD = d; best = kb; }
            }
            if (best != null)
            {
                world.orders.Move(naval.units, best.pos, false, OrderType.AttackMove);
                naval.target = best.pos; naval.targetName = "attack coastal " + Config.Def(best.type).name; naval.orderTime = now; naval.state = GroupState.Marching;
                return;
            }
            if (naval.state != GroupState.Guarding || now - naval.orderTime > 90f)
            {
                // Nothing to attack: patrol the home waters between two points off our coast.
                float2 basePos = map.starts[ai.me];
                float2 side = math.normalizesafe(new float2(-(map.Center.y - basePos.y), map.Center.x - basePos.x), new float2(1f, 0f));
                float2 far = math.distance(naval.centroid, basePos + side * 350f) > math.distance(naval.centroid, basePos - side * 350f)
                    ? basePos + side * 350f : basePos - side * 350f;
                world.orders.Patrol(naval.units, far, false);
                naval.target = basePos; naval.targetName = "patrol home waters"; naval.orderTime = now; naval.state = GroupState.Guarding;
            }
        }

        // ------------------------------------------------------------------ air force (W-70)

        void UpdateAirForce()
        {
            if (air.units.Count == 0 || air.state == GroupState.Responding) return;
            float now = world.Time;
            if (now - air.orderTime < 10f) return;
            air.orderTime = now;
            UnitStore u = world.units;
            AiMemory mem = ai.memory;
            fighters.Clear(); bombers.Clear();
            for (int k = 0; k < air.units.Count; k++)
            {
                int i = air.units[k];
                if (u.type[i] == (byte)UnitType.Bomber) bombers.Add(i); else fighters.Add(i);
            }
            int robot = world.mainRobot[ai.me];

            // Bombers fly only with cover once the enemy has shown Fighters or AA.
            float enemyAntiAir = mem.known[(int)UnitType.Fighter] + mem.known[(int)UnitType.MobileAA] + mem.known[(int)UnitType.Cruiser];
            bool covered = enemyAntiAir < 2f || fighters.Count >= 2;
            bool raid = false; float2 raidTarget = float2.zero; string raidName = "";
            if (bombers.Count > 0 && covered)
            {
                if (now - mem.shipsSeenTime < 60f) { raid = true; raidTarget = mem.shipsPos; raidName = "bomb enemy ships"; }
                else
                {
                    KnownBuilding best = null; float bestScore = float.MinValue;
                    foreach (var kv in mem.buildings)
                    {
                        KnownBuilding kb = kv.Value;
                        float score = (kb.type == UnitType.Extractor ? 900f : 600f) - mem.DangerAround(kb.pos, 300f) * 0.25f;
                        if (score > bestScore) { bestScore = score; best = kb; }
                    }
                    if (best != null) { raid = true; raidTarget = best.pos; raidName = "bomb enemy " + Config.Def(best.type).name; }
                    else if (mem.robotKnown && now - mem.robotSeenTime < 45f) { raid = true; raidTarget = mem.robotPos; raidName = "bomb enemy Main Robot"; }
                }
            }
            if (bombers.Count > 0)
            {
                if (raid) world.orders.Move(bombers, raidTarget, false, OrderType.AttackMove);
                else if (robot >= 0) world.orders.GuardUnit(bombers, robot, false);
            }
            if (fighters.Count > 0)
            {
                if (now - mem.airSeenTime < 30f) world.orders.Move(fighters, mem.airPos, false, OrderType.AttackMove);
                else if (raid && bombers.Count > 0) world.orders.GuardUnit(fighters, bombers[0], false);     // escort the raid
                else if (robot >= 0) world.orders.GuardUnit(fighters, robot, false);                          // cover the base
            }
            air.targetName = raid ? raidName + (fighters.Count > 0 ? " with fighter escort" : "")
                                  : (bombers.Count > 0 && !covered ? "bombers held back: enemy AA / fighters seen, no cover" : "cover the base");
            air.target = raid ? raidTarget : world.map.starts[ai.me];
        }
    }
}
