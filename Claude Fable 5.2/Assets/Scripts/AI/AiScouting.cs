using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Scouting and field capture (W-64, W-65). Scouts explore the map cell by cell (nearest unexplored first,
    /// skipping places where enemy defences were seen); any known field that is not ours gets the nearest free unit
    /// sent to stand on it until it is captured. Everything is based on the AI's own explored / visible grids.
    /// </summary>
    public sealed class AiScouting : AiModule
    {
        const int Res = 12;                                   // exploration cells per side

        sealed class Task
        {
            public float2 target;
            public float deadline;
            public int field = -1;                             // capture mission
            public int cell = -1;                              // exploration cell
        }

        readonly EnemyAI ai;
        readonly World world;
        readonly Dictionary<int, Task> tasks = new Dictionary<int, Task>();
        readonly float[] claimedUntil = new float[Res * Res];
        readonly int[] fieldAssignee;
        readonly List<int> one = new List<int>(1), scratch = new List<int>();
        public float exploredFraction;
        public int capturesSent;

        public AiScouting(EnemyAI ai)
        {
            this.ai = ai;
            world = ai.world;
            name = "Scouting";
            interval = Config.AiScoutInterval;
            fieldAssignee = new int[world.fields.all.Length];
            for (int i = 0; i < fieldAssignee.Length; i++) fieldAssignee[i] = -1;
        }

        public override void Step()
        {
            UnitStore u = world.units;
            int me = ai.me;
            float now = world.Time;
            exploredFraction = world.fog.ExploredFraction(me);

            // forget tasks of units that are gone or were re-assigned
            scratch.Clear();
            foreach (var kv in tasks)
                if (!u.IsAlive(kv.Key) || u.faction[kv.Key] != me) scratch.Add(kv.Key);
            for (int i = 0; i < scratch.Count; i++) Release(scratch[i]);

            AssignCaptures(now);

            AiGroup scouts = ai.army.scouts;
            int active = 0;
            for (int k = 0; k < scouts.units.Count; k++)
            {
                int s = scouts.units[k];
                if (!u.IsAlive(s) || u.faction[s] != me) continue;
                active++;
                Task t;
                tasks.TryGetValue(s, out t);
                if (t != null && t.field >= 0) continue;                                    // busy capturing
                bool idle = u.order[s] == (byte)OrderType.None;
                if (t != null && !idle && now < t.deadline) continue;                       // still travelling
                if (t != null) Release(s);
                Explore(s, now);
            }
            status = "explored " + (int)(exploredFraction * 100f) + " %, scouts " + active + ", capture missions " + CountCaptures();
        }

        int CountCaptures()
        {
            int n = 0;
            for (int i = 0; i < fieldAssignee.Length; i++) if (fieldAssignee[i] >= 0) n++;
            return n;
        }

        void Release(int unit)
        {
            Task t;
            if (!tasks.TryGetValue(unit, out t)) return;
            if (t.field >= 0 && fieldAssignee[t.field] == unit) fieldAssignee[t.field] = -1;
            tasks.Remove(unit);
        }

        // ------------------------------------------------------------------ exploration

        void Explore(int scout, float now)
        {
            UnitStore u = world.units;
            MapData map = world.map;
            UnitDef d = Config.Units[u.type[scout]];
            bool flying = d.move == MoveClass.Air;
            float2 p = u.pos[scout];
            float cellSize = map.size / Res;
            int comp = flying ? 0 : world.nav.ComponentAt(NavSystem.Ground, p);
            FogSystem fog = world.fog;
            int fogBase = ai.me * fog.cells;

            float best = 0f; int bestCell = -1; float2 bestPos = float2.zero;
            for (int c = 0; c < Res * Res; c++)
            {
                if (claimedUntil[c] > now) continue;
                float2 centre = new float2((c % Res + 0.5f) * cellSize, (c / Res + 0.5f) * cellSize);
                // unexplored share of the cell from a 3x3 sample of the AI's own explored grid
                int unknown = 0;
                for (int k = 0; k < 9; k++)
                {
                    float2 sp = centre + new float2((k % 3 - 1) * cellSize * 0.33f, (k / 3 - 1) * cellSize * 0.33f);
                    if (fog.explored[fogBase + fog.CellOf(sp)] == 0) unknown++;
                }
                if (unknown == 0) continue;
                // W-65: stay away from places where defences were seen
                if (ai.memory.DangerAround(centre, Config.AiDangerRadius) > (flying ? 3000f : 1200f)) continue;
                float2 goal = centre;
                if (!flying)
                {
                    // A reachable spot inside the cell: the centre or one of eight points around it (open sea has none).
                    bool found = false;
                    for (int k = 0; k < 9 && !found; k++)
                    {
                        int kk = (k + 4) % 9;
                        float2 sp = centre + new float2((kk % 3 - 1) * cellSize * 0.3f, (kk / 3 - 1) * cellSize * 0.3f);
                        if (comp != 0 && world.nav.ground.ComponentOfCell(map.CellAt(sp)) == comp) { goal = sp; found = true; }
                    }
                    if (!found) continue;
                }
                float score = unknown / (300f + math.distance(p, goal));
                if (score > best) { best = score; bestCell = c; bestPos = goal; }
            }

            if (bestCell < 0)
            {
                // Everything reachable is explored: keep the picture fresh by visiting known places again.
                float2 goal = world.map.starts[ai.foe];
                int pick = ai.rng.NextInt(world.fields.all.Length + 1);
                if (pick < world.fields.all.Length) goal = world.fields.all[pick].pos;
                if (ai.memory.DangerAround(goal, Config.AiDangerRadius) > 1200f) return;
                bestPos = goal;
            }
            else claimedUntil[bestCell] = now + 90f;

            one.Clear(); one.Add(scout);
            // Exploring is a plain Move (scouts do not stop to fight). Once the map is known the unarmed Air Recon
            // keeps the picture fresh with Patrol orders between the places it knows (W-67).
            if (bestCell < 0 && flying) world.orders.Patrol(one, bestPos, false);
            else world.orders.Move(one, bestPos, false);
            tasks[scout] = new Task { target = bestPos, cell = bestCell, deadline = now + math.distance(p, bestPos) / d.speed * 2f + 25f };
        }

        // ------------------------------------------------------------------ field capture

        void AssignCaptures(float now)
        {
            UnitStore u = world.units;
            int me = ai.me;
            float2 basePos = world.map.starts[me];
            for (int i = 0; i < world.fields.all.Length; i++)
            {
                FieldSystem.Field f = world.fields.all[i];
                int a = fieldAssignee[i];
                if (a >= 0)
                {
                    Task t;
                    bool valid = u.IsAlive(a) && u.faction[a] == me && tasks.TryGetValue(a, out t) && t.field == i;
                    if (!valid) { fieldAssignee[i] = -1; a = -1; }
                    else if (f.owner == me || now > tasks[a].deadline) { Release(a); a = -1; }   // done (or gave up): back to exploring
                }
                if (a >= 0) continue;
                if (!f.discovered[me] || f.knownOwner[me] == me) continue;                        // unknown to us, or already ours
                if (ai.memory.DangerAround(f.pos, 260f) > 500f) continue;                         // defended: a job for the army
                int unit = NearestCapturer(f.pos, basePos);
                if (unit < 0) continue;
                Release(unit);
                // A wave unit drafted for a capture is handed to the scout group so the wave's gather order leaves it alone.
                if (u.aiGroup[unit] != ai.army.scouts.id) ai.army.MakeScout(unit);
                one.Clear(); one.Add(unit);
                world.orders.Move(one, f.pos, false);
                float eta = math.distance(u.pos[unit], f.pos) / Config.Units[u.type[unit]].speed;
                tasks[unit] = new Task { target = f.pos, field = i, deadline = now + eta * 2f + 30f };
                fieldAssignee[i] = unit;
                capturesSent++;
            }
        }

        /// <summary>A free scout if there is one (fast), otherwise any unit of the forming wave near the field.</summary>
        int NearestCapturer(float2 fieldPos, float2 basePos)
        {
            UnitStore u = world.units;
            int best = -1; float bestD = float.MaxValue;
            AiGroup scouts = ai.army.scouts;
            for (int k = 0; k < scouts.units.Count; k++)
            {
                int s = scouts.units[k];
                if (!u.IsAlive(s) || Config.Units[u.type[s]].move != MoveClass.Ground) continue;
                Task t;
                if (tasks.TryGetValue(s, out t) && t.field >= 0) continue;
                if (!world.nav.SameComponent(NavSystem.Ground, u.pos[s], fieldPos)) continue;
                float d = math.distancesq(u.pos[s], fieldPos);
                if (d < bestD) { bestD = d; best = s; }
            }
            if (best >= 0) return best;
            AiGroup forming = ai.army.forming;
            if (forming.state != GroupState.Forming) return -1;
            for (int k = 0; k < forming.units.Count && k < 64; k++)
            {
                int s = forming.units[k];
                if (!u.IsAlive(s) || tasks.ContainsKey(s)) continue;
                if (!world.nav.SameComponent(NavSystem.Ground, u.pos[s], fieldPos)) continue;
                float d = math.distancesq(u.pos[s], fieldPos);
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }
    }
}
