using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>Self-tests, part 4: movement and pathfinding (W-30, W-49, W-52, W-54 .. W-56), victory (W-15), unit cap (W-35).</summary>
    public static partial class SelfTests
    {
        static bool OnPassable(World w, int unit)
        {
            UnitDef d = w.DefOf(unit);
            NavLayer L = d.move == MoveClass.Naval ? w.nav.naval : w.nav.ground;
            return L.Passable(w.map.CellAt(w.units.pos[unit]));
        }

        public static IEnumerator Unreachable(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map5);
            MapData m = c.Map5;
            UnitStore u = w.units;
            float2 water, landNear, landFar;
            if (!FindShore(w, m.starts[0], out water, out landNear, out landFar)) { c.Report("unreachable destination (W-52)", false, "no shore found"); w.Dispose(); yield break; }
            float2 seaPoint = water + math.normalize(water - landNear) * 160f;

            // ground unit ordered into the sea
            int tank = w.SpawnUnit(UnitType.Tank, Types.Player, landFar, 0f);
            w.orders.notice = null;
            w.orders.Move(new List<int> { tank }, seaPoint, false);
            bool said = w.orders.notice != null && w.orders.notice.Contains("unreachable");
            bool always = true;
            for (int t = 0; t < 20 * 40; t++) { TestContext.Step(w, 1); if (!OnPassable(w, tank)) always = false; }
            float2 rest = u.pos[tank];
            int nearestCell = w.nav.NearestPassableCell(NavSystem.Ground, seaPoint, w.nav.ComponentAt(NavSystem.Ground, landFar));
            float offNearest = math.distance(rest, m.CellCenter(nearestCell));
            TestContext.StepSeconds(w, 6f);
            float drift = math.distance(rest, u.pos[tank]);
            bool idle = u.order[tank] == (byte)OrderType.None && (u.flags[tank] & UF.Stationary) != 0;
            c.Report("unreachable: ground unit ordered into the sea (W-52)", said && always && offNearest < 12f && drift < 0.5f && idle,
                "notice: " + said + ", stayed on land: " + always + ", stopped " + offNearest.ToString("F1") + " m from the nearest reachable point, drift afterwards " +
                drift.ToString("F2") + " m, idle: " + idle);

            // ship ordered onto land
            int ship = w.SpawnUnit(UnitType.Destroyer, Types.Player, seaPoint, 0f);
            w.orders.notice = null;
            w.orders.Move(new List<int> { ship }, landFar, false);
            bool saidShip = w.orders.notice != null && w.orders.notice.Contains("unreachable");
            bool wet = true;
            for (int t = 0; t < 20 * 60; t++) { TestContext.Step(w, 1); if (!OnPassable(w, ship)) wet = false; }
            float2 shipRest = u.pos[ship];
            TestContext.StepSeconds(w, 6f);
            float shipDrift = math.distance(shipRest, u.pos[ship]);
            float toTarget = math.distance(shipRest, landFar);
            c.Report("unreachable: ship ordered onto land says so and stops at the shore (W-51, W-52)", saidShip && wet && shipDrift < 0.5f && toTarget < 260f,
                "notice: " + saidShip + ", stayed in navigable water: " + wet + ", stopped " + toTarget.ToString("F0") + " m from the land target, drift " + shipDrift.ToString("F2") + " m");
            w.Dispose();
        }

        public static IEnumerator ArrivalSpread(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map5);
            MapData m = c.Map5;
            UnitStore u = w.units;
            float2 o = m.starts[0];
            var group = new List<int>();
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Player, o + new float2(-60f, -60f), 120, group);
            TestContext.SpawnBlob(w, UnitType.Infantry, Types.Player, o + new float2(-120f, 20f), 120, group);
            float2 target = o + new float2(150f, 120f);
            var sw = Stopwatch.StartNew();
            w.orders.Move(group, target, false);
            double planMs = sw.Elapsed.TotalMilliseconds;
            TestContext.StepSeconds(w, 75f);

            int moving = 0; float worstOverlap = 0f; float maxRadius = 0f;
            for (int a = 0; a < group.Count; a++)
            {
                int i = group[a];
                if ((u.flags[i] & UF.Stationary) == 0) moving++;
                maxRadius = math.max(maxRadius, math.distance(u.pos[i], target));
                for (int b = a + 1; b < group.Count; b++)
                {
                    int j = group[b];
                    float need = Config.Units[u.type[i]].radius + Config.Units[u.type[j]].radius;
                    float overlap = need - math.distance(u.pos[i], u.pos[j]);
                    if (overlap > worstOverlap) worstOverlap = overlap;
                }
            }
            var before = new float2[group.Count];
            for (int a = 0; a < group.Count; a++) before[a] = u.pos[group[a]];
            TestContext.StepSeconds(w, 8f);
            float drift = 0f;
            for (int a = 0; a < group.Count; a++) drift = math.max(drift, math.distance(before[a], u.pos[group[a]]));
            c.Report("group arrival: spread out, no stacking, no oscillation (W-30, W-49)", moving == 0 && worstOverlap < 1.0f && maxRadius < 140f && maxRadius > 25f && drift < 0.6f,
                group.Count + " units: still moving " + moving + ", worst overlap " + worstOverlap.ToString("F2") + " m, blob radius " + maxRadius.ToString("F0") +
                " m, max drift in the next 8 s " + drift.ToString("F2") + " m, planning " + planMs.ToString("F2") + " ms");

            // planning a 1 000 unit order stays far below one 100 ms frame (the path itself is computed in the background)
            w.ClearUnits(3, true, false);
            group.Clear();
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Player, o, 1000, group);
            sw.Restart();
            w.orders.Move(group, m.starts[1], false);
            planMs = sw.Elapsed.TotalMilliseconds;
            c.Report("group order for 1 000 units planned in one frame (W-49)", planMs < 100.0, "planning (slots, distance sort, field request) took " + planMs.ToString("F2") + " ms (limit 100 ms)");
            w.Dispose();
        }

        public static IEnumerator DynamicObstacles(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map5);
            MapData m = c.Map5;
            UnitStore u = w.units;
            float2 o = m.starts[0];
            float2 from = o + new float2(-170f, 0f), to = o + new float2(170f, 0f);
            int tank = w.SpawnUnit(UnitType.Tank, Types.Player, from, 0f);
            w.orders.Move(new List<int> { tank }, to, false);
            TestContext.StepSeconds(w, 2f);
            // three factories appear across the route while the tank is under way (the middle one right on the line)
            string why;
            var wall = new List<Building>();
            for (int k = -1; k <= 1; k++) wall.Add(w.buildings.SpawnNear(UnitType.GroundFactory, Types.Enemy, o + new float2(40f, k * 46f), out why));
            w.enemyPassive = true; w.playerPassive = true;
            bool inside = false; float minZ = float.MaxValue, maxZ = float.MinValue;
            int t = 0;
            for (; t < 20 * 60; t++)
            {
                TestContext.Step(w, 1);
                if (t > 4 && !OnPassable(w, tank)) inside = true;
                minZ = math.min(minZ, u.pos[tank].y); maxZ = math.max(maxZ, u.pos[tank].y);
                if (math.distance(u.pos[tank], to) < 6f) break;
            }
            bool arrived = math.distance(u.pos[tank], to) < 6f;
            float detour = math.max(o.y - minZ, maxZ - o.y);
            // buildings destroyed: the straight route is open again
            foreach (Building b in wall) if (b != null) w.KillUnit(b.unit, false);
            int tank2 = w.SpawnUnit(UnitType.Tank, Types.Player, from, 0f);
            w.orders.Move(new List<int> { tank2 }, to, false);
            float minZ2 = float.MaxValue, maxZ2 = float.MinValue;
            int t2 = 0;
            for (; t2 < 20 * 60; t2++)
            {
                TestContext.Step(w, 1);
                minZ2 = math.min(minZ2, u.pos[tank2].y); maxZ2 = math.max(maxZ2, u.pos[tank2].y);
                if (math.distance(u.pos[tank2], to) < 6f) break;
            }
            float detour2 = math.max(o.y - minZ2, maxZ2 - o.y);
            c.Report("paths update around new and destroyed buildings (W-56)", arrived && !inside && detour > 12f && detour2 < 6f,
                "with 3 factories on the line: arrived " + arrived + " in " + (t * Config.SimDt).ToString("F1") + " s, detour " + detour.ToString("F0") + " m, entered a building: " + inside +
                "; after destroying them: " + (t2 * Config.SimDt).ToString("F1") + " s, detour " + detour2.ToString("F0") + " m");
            w.Dispose();
        }

        public static IEnumerator PathAcross5(TestContext c) { return PathAcross(c, c.Map5, "5x5"); }
        public static IEnumerator PathAcross10(TestContext c) { return PathAcross(c, c.Map10, "10x10"); }

        /// <summary>
        /// Follows the real flow field cell by cell from one point to another. Returns the path length in metres,
        /// or -1 when the field has a hole, leads into an obstacle or does not reach the goal.
        /// </summary>
        static float TraceField(World w, int layer, float2 from, float2 to)
        {
            NavSystem nav = w.nav;
            NavLayer L = nav.Layer(layer);
            FlowFieldSystem ff = nav.fields;
            int comp = nav.ComponentAt(layer, from);
            int start = nav.NearestPassableCell(layer, from, comp), goal = nav.NearestPassableCell(layer, to, comp);
            if (start < 0 || goal < 0) return -1f;
            int fid = ff.Request(layer, goal, new List<int> { start }, w.tick);
            ff.FlushSync(w.tick);
            if (fid < 0 || ff.fieldState[fid] != FlowFieldSystem.StateReady) return -1f;
            int cell = start; float length = 0f;
            for (int guard = 0; guard < L.res * 8; guard++)
            {
                int cx = cell & (L.res - 1), cz = cell >> L.resShift;
                int tile = ff.sectorTile[fid * ff.sectorCount + L.SectorOfCell(cell)];
                if (tile < 0) return -1f;
                byte dir = ff.tilePool[tile * 1024 + ((cz & 31) << 5) + (cx & 31)];
                if (dir == FlowDir.Goal) return length;
                if (dir == FlowDir.None) return -1f;
                float2 d = ff.dirTable[dir];
                int dx = d.x > 0.38f ? 1 : (d.x < -0.38f ? -1 : 0), dz = d.y > 0.38f ? 1 : (d.y < -0.38f ? -1 : 0);
                int next = cell + dx + dz * L.res;
                if (!L.Passable(next)) return -1f;                                   // a path must never enter an obstacle
                if (dx != 0 && dz != 0 && !L.Passable(cell + dx) && !L.Passable(cell + dz * L.res)) return -1f;   // nor squeeze through a corner
                length += w.map.cell * math.sqrt(dx * dx + dz * dz);
                cell = next;
            }
            return -1f;
        }

        static IEnumerator PathAcross(TestContext c, MapData m, string id)
        {
            yield return null;
            World w = c.EmptyWorld(m);
            UnitStore u = w.units;
            float2 a = m.starts[0], b = m.starts[1];
            float straight = math.distance(a, b);
            float2 wa, la, lfa, wb, lb, lfb;
            bool shores = FindShore(w, a, out wa, out la, out lfa) & FindShore(w, b, out wb, out lb, out lfb);

            // 1) the path data itself: every cell of the route from start to start, on land and by sea
            float landPath = TraceField(w, NavSystem.Ground, a, b);
            float seaPath = shores ? TraceField(w, NavSystem.Naval, wa, wb) : -1f;
            c.Report("flow-field routes across the " + id + " map (W-54, W-51)", landPath > 0f && landPath < straight * 1.5f && seaPath > 0f,
                "start to start " + straight.ToString("F0") + " m straight; land route " + landPath.ToString("F0") + " m (" + (landPath / straight).ToString("F2") +
                " x), sea route between the two shores " + seaPath.ToString("F0") + " m, never through an obstacle");
            yield return null;

            // 2) units really drive it: a Scout the whole way, Tank and Destroyer for the first minute
            int scout = w.SpawnUnit(UnitType.Scout, Types.Player, a + new float2(-10f, 0f), 0f);
            int tank = w.SpawnUnit(UnitType.Tank, Types.Player, a + new float2(10f, 0f), 0f);
            int ship = shores ? w.SpawnUnit(UnitType.Destroyer, Types.Player, wa, 0f) : -1;
            w.orders.Move(new List<int> { tank, scout }, b, false);
            if (ship >= 0) w.orders.Move(new List<int> { ship }, wb, false);
            float2 tank0 = u.pos[tank], ship0 = ship >= 0 ? u.pos[ship] : float2.zero;
            float tankRun = 0f, shipRun = 0f, scoutLength = 0f, arrival = -1f;
            float2 last = u.pos[scout], lastTank = tank0, lastShip = ship0;
            int blockedSamples = 0;
            int limit = (int)(straight * 2.2f / Config.Def(UnitType.Scout).speed / Config.SimDt);
            for (int t = 0; t < limit && arrival < 0f; t++)
            {
                TestContext.Step(w, 1);
                scoutLength += math.distance(u.pos[scout], last); last = u.pos[scout];
                if (t % 5 == 0 && (!OnPassable(w, scout) || !OnPassable(w, tank) || (ship >= 0 && !OnPassable(w, ship)))) blockedSamples++;
                if (t < 1200)
                {
                    tankRun += math.distance(u.pos[tank], lastTank); lastTank = u.pos[tank];
                    if (ship >= 0) { shipRun += math.distance(u.pos[ship], lastShip); lastShip = u.pos[ship]; }
                }
                if (math.distance(u.pos[scout], b) < 25f) arrival = t * Config.SimDt;
                if (t % 2000 == 1999) yield return null;
            }
            float tankExpected = Config.Def(UnitType.Tank).speed * 60f, shipExpected = Config.Def(UnitType.Destroyer).speed * 60f;
            bool ok = arrival > 0f && scoutLength < straight * 1.6f && blockedSamples == 0 && tankRun > tankExpected * 0.75f && shipRun > shipExpected * 0.6f;
            c.Report("units drive across the " + id + " map (W-54)", ok,
                "Scout arrived after " + arrival.ToString("F0") + " s and " + scoutLength.ToString("F0") + " m (" + (scoutLength / straight).ToString("F2") +
                " x straight); first minute: Tank " + tankRun.ToString("F0") + " m of " + tankExpected.ToString("F0") + " possible, Destroyer " + shipRun.ToString("F0") +
                " m of " + shipExpected.ToString("F0") + "; position samples inside obstacles: " + blockedSamples);
            w.Dispose();
        }

        public static IEnumerator GroupMovePerformance(TestContext c)
        {
            yield return null;
            MapData m = c.Map10;
            World w = c.EmptyWorld(m);
            w.syncPaths = false;                       // the real, asynchronous path pipeline is what is measured here
            var group = new List<int>();
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Player, m.starts[0], 1000, group);
            const float cap = 1f / 60f;                // frames cannot be shorter than a 60 Hz refresh for the FPS ratio

            // idle baseline: 3 s of frames with 1 000 standing units
            double idleSum = 0; int idleFrames = 0; float elapsed = 0f;
            var sw = new Stopwatch();
            while (elapsed < 3f)
            {
                sw.Restart();
                w.BeginFrame(); w.Advance(cap);
                float cpu = (float)sw.Elapsed.TotalSeconds;
                yield return null;
                float frame = c.realFrames ? c.frameDelta : math.max(cpu, cap);
                idleSum += math.max(frame, cap); idleFrames++; elapsed += math.max(frame, cap);
            }
            float idleFps = (float)(idleFrames / idleSum);

            // the order: 1 000 ground units across the whole 10x10 km map
            sw.Restart();
            w.orders.Move(group, m.starts[1], false);
            float orderMs = (float)sw.Elapsed.TotalMilliseconds;
            double sum = 0; int frames = 0; float worst = orderMs / 1000f; elapsed = 0f;
            float firstMove = -1f;
            while (elapsed < 5f)
            {
                sw.Restart();
                w.BeginFrame(); w.Advance(cap);
                float cpu = (float)sw.Elapsed.TotalSeconds;
                yield return null;
                float frame = c.realFrames ? c.frameDelta : math.max(cpu, cap);
                worst = math.max(worst, math.max(frame, cpu));
                sum += math.max(frame, cap); frames++; elapsed += math.max(frame, cap);
                if (firstMove < 0f)
                {
                    int moving = 0;
                    for (int k = 0; k < group.Count; k += 10) if ((w.units.flags[group[k]] & UF.Stationary) == 0) moving++;
                    if (moving >= 90) firstMove = elapsed;
                }
            }
            float fps = (float)(frames / sum);
            c.Report("1 000 units ordered across the 10x10 km map (W-55)", fps >= 0.6f * idleFps && worst <= 0.1f && firstMove >= 0f,
                "idle " + idleFps.ToString("F1") + " FPS, 5 s after the order " + fps.ToString("F1") + " FPS (" + (fps / idleFps * 100f).ToString("F0") + " %), worst frame " +
                (worst * 1000f).ToString("F1") + " ms (limit 100), order call " + orderMs.ToString("F2") + " ms, 90 % moving after " + firstMove.ToString("F2") +
                " s, flow-field job " + w.nav.fields.LastJobMs.ToString("F1") + " ms in the background");
            w.Dispose();
        }

        public static IEnumerator Victory(TestContext c)
        {
            yield return null;
            // (a) enemy Main Robot destroyed -> victory
            World w = c.NewWorld(c.Map5, false);
            w.victoryEnabled = true;
            w.units.hp[w.mainRobot[Types.Enemy]] = 0f;
            TestContext.Step(w, 2);
            bool a = w.winner == Types.Player;
            w.Dispose();
            // the player's Main Robot destroyed -> defeat
            w = c.NewWorld(c.Map5, false);
            w.victoryEnabled = true;
            w.units.hp[w.mainRobot[Types.Player]] = 0f;
            TestContext.Step(w, 2);
            bool lose = w.winner == Types.Enemy;
            w.Dispose();
            // (b) every enemy unit and building destroyed -> victory (robots kept out of this scenario)
            w = c.EmptyWorld(c.Map5);
            w.ResetVictoryState();
            w.victoryEnabled = true;
            float2 o = c.Map5.starts[0];
            w.SpawnUnit(UnitType.Tank, Types.Player, o, 0f);
            int foe = w.SpawnUnit(UnitType.Scout, Types.Enemy, c.Map5.starts[1], 0f);
            string why;
            Building st = w.buildings.SpawnNear(UnitType.Storage, Types.Enemy, c.Map5.starts[1] + new float2(60f, 0f), out why);
            TestContext.Step(w, 2);
            bool running = w.winner < 0;
            w.units.hp[foe] = 0f;
            TestContext.Step(w, 2);
            bool stillRunning = w.winner < 0;              // a building is left
            w.units.hp[st.unit] = 0f;
            TestContext.Step(w, 2);
            bool b = w.winner == Types.Player;
            c.Report("victory conditions (W-15)", a && lose && running && stillRunning && b,
                "enemy Main Robot destroyed -> victory: " + a + "; own Main Robot destroyed -> defeat: " + lose + "; all enemy units and buildings destroyed -> victory: " + b +
                " (not before the last building fell: " + stillRunning + ")");
            w.Dispose();
        }

        public static IEnumerator UnitCap(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map5);
            w.enemyPassive = true; w.playerPassive = true;
            float2 o = c.Map5.starts[0];
            var sw = Stopwatch.StartNew();
            TestContext.SpawnBlob(w, UnitType.Scout, Types.Player, o, Config.MaxUnitsPerFaction + 50, null);
            yield return null;
            TestContext.SpawnBlob(w, UnitType.Scout, Types.Enemy, c.Map5.starts[1], Config.MaxUnitsPerFaction + 50, null);
            double spawnMs = sw.Elapsed.TotalMilliseconds;
            bool flagged = w.capReached;
            int extra = w.SpawnUnit(UnitType.Tank, Types.Player, o, 0f);
            sw.Restart();
            TestContext.Step(w, 5);
            double tickMs = sw.Elapsed.TotalMilliseconds / 5.0;
            c.Report("unit cap 25 000 per faction (W-35)", w.unitCount[0] == Config.MaxUnitsPerFaction && w.unitCount[1] == Config.MaxUnitsPerFaction && extra < 0 && flagged,
                "player " + w.unitCount[0] + ", enemy " + w.unitCount[1] + " (total " + (w.unitCount[0] + w.unitCount[1]) + "), further spawn refused: " + (extra < 0) +
                ", cap message raised: " + flagged + ", simulation tick with 50 000 units: " + tickMs.ToString("F1") + " ms, spawning took " + spawnMs.ToString("F0") + " ms");
            w.Dispose();
        }
    }
}
