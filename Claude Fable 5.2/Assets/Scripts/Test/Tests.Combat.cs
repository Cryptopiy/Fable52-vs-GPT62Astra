using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>Self-tests, part 2: combat rules (W-20, W-21, W-23, W-28, W-29).</summary>
    public static partial class SelfTests
    {
        /// <summary>A stretch of shore near a point: water for ships, land right next to it and land further inland.</summary>
        static bool FindShore(World w, float2 near, out float2 water, out float2 landNear, out float2 landFar)
        {
            MapData m = w.map;
            water = landNear = landFar = near;
            NavLayer naval = w.nav.naval;
            int cx = m.CellX(near.x), cz = m.CellZ(near.y), reach = (int)(900f * m.invCell);
            float best = float.MaxValue; bool found = false;
            for (int z = math.max(3, cz - reach); z < math.min(m.navRes - 3, cz + reach); z += 2)
                for (int x = math.max(3, cx - reach); x < math.min(m.navRes - 3, cx + reach); x += 2)
                {
                    int c = z * m.navRes + x;
                    if (m.navGround[c] != 0 || m.coastDist[c] < 2 || m.coastDist[c] > 5) continue;
                    float2 p = m.CellCenter(x, z);
                    float d = math.distance(p, near);
                    if (d >= best) continue;
                    int wc = w.nav.NearestPassableCell(NavSystem.Naval, p, 0);
                    if (wc < 0 || naval.compSize[naval.ComponentOfCell(wc)] < 2000) continue;
                    float2 wp = m.CellCenter(wc);
                    if (math.distance(wp, p) > 62f) continue;
                    // inland point 110..150 m from the water, on the same land mass
                    float2 inland = wp + math.normalize(p - wp) * 130f;
                    int lc = w.nav.NearestPassableCell(NavSystem.Ground, inland, w.nav.ComponentAt(NavSystem.Ground, p));
                    if (lc < 0) continue;
                    float2 lf = m.CellCenter(lc);
                    float dl = math.distance(lf, wp);
                    if (dl < 100f || dl > 170f) continue;
                    best = d; water = wp; landNear = p; landFar = lf; found = true;
                }
            return found;
        }

        /// <summary>The "can attack" table of the specification, written out independently of Config.</summary>
        static bool SpecCanAttack(UnitType attacker, TargetClass target)
        {
            switch (attacker)
            {
                case UnitType.MainRobot: case UnitType.Tank: case UnitType.Artillery: case UnitType.Apc: case UnitType.Infantry: case UnitType.Bomber:
                    return target == TargetClass.Ground || target == TargetClass.Naval;
                case UnitType.MobileAA: case UnitType.Fighter: return target == TargetClass.Air;
                case UnitType.Scout: return target == TargetClass.Ground;
                case UnitType.Cruiser: return target == TargetClass.Air || target == TargetClass.Ground;
                case UnitType.Destroyer: case UnitType.Battleship: return target == TargetClass.Naval;
                default: return false;      // Air Recon is unarmed
            }
        }

        public static IEnumerator TargetClasses(TestContext c)
        {
            World w = c.EmptyWorld(c.Map5);
            w.enemyPassive = true;
            float2 arena = c.Map5.starts[0];
            float2 water, landNear, landFar;
            bool shore = FindShore(w, arena, out water, out landNear, out landFar);
            if (!shore) { c.Report("target classes (W-20)", false, "no shore found for the naval cases"); w.Dispose(); yield break; }
            float2 water2 = c.Map5.CellCenter(w.nav.NearestPassableCell(NavSystem.Naval, water + math.normalize(water - landNear) * 90f, 0));

            int wrong = 0, cases = 0;
            var sb = new System.Text.StringBuilder();
            for (int a = 0; a < Types.UnitCount; a++)
            {
                for (int t = 0; t < Types.Count; t++)
                {
                    if (Types.IsBuilding(t) && t != (int)UnitType.GroundFactory) continue;     // one building stands for the class "building"
                    UnitDef ad = Config.Units[a], td = Config.Units[t];
                    w.ClearUnits(3, true, false);
                    for (int b = w.buildings.list.Count - 1; b >= 0; b--) w.KillUnit(w.buildings.list[b].unit, false);

                    // Positions: every pair starts well inside the attacker's range.
                    float2 ap, tp;
                    bool aNaval = ad.move == MoveClass.Naval, tNaval = td.move == MoveClass.Naval;
                    if (aNaval && tNaval) { ap = water; tp = water2; }
                    else if (aNaval) { ap = water; tp = td.move == MoveClass.Air ? water : landFar; }
                    else if (tNaval) { ap = (ad.move == MoveClass.Air || a == (int)UnitType.Artillery) ? landFar : landNear; tp = water; }
                    else { ap = arena + new float2(-28f, 0f); tp = arena + new float2(32f, 0f); if (a == (int)UnitType.Artillery || ad.move == MoveClass.Air) ap = arena + new float2(-95f, 0f); }

                    int target;
                    if (Types.IsBuilding(t))
                    {
                        string why;
                        Building b = w.buildings.SpawnNear((UnitType)t, Types.Enemy, tp, out why);
                        target = b != null ? b.unit : -1;
                    }
                    else target = w.SpawnUnit((UnitType)t, Types.Enemy, tp, 0f);
                    int attacker = w.SpawnUnit((UnitType)a, Types.Player, ap, 0f);
                    if (target < 0 || attacker < 0) { wrong++; sb.Append(" spawn-failed:" + ad.name + ">" + td.name); continue; }
                    w.units.hp[target] = 1e7f;
                    float seconds = a == (int)UnitType.Bomber ? 17f : (a == (int)UnitType.AirRecon ? 2f :
                                    (ad.weaponA.kind == ShotKind.Arc || ad.weaponA.kind == ShotKind.Missile ? 10f : 4f));
                    TestContext.StepSeconds(w, seconds);
                    bool damaged = w.units.hp[target] < 1e7f - 0.5f;
                    bool expected = SpecCanAttack((UnitType)a, td.targetClass);
                    cases++;
                    if (damaged != expected) { wrong++; if (sb.Length < 400) sb.Append(' ').Append(ad.name).Append('>').Append(td.name).Append(damaged ? " fired!" : " did not fire"); }
                }
                yield return null;
            }
            w.Dispose();
            c.Report("target-class restrictions (W-20)", wrong == 0 && cases >= 13 * 14,
                cases + " attacker/target pairs simulated (13 unit types x 13 units + building), mismatches with the spec table: " + wrong + sb);
        }

        static int AddEnemy(World w, UnitType t, float2 p, float hpShare = 1f)
        {
            int i = w.SpawnUnit(t, Types.Enemy, p, 0f);
            if (i >= 0) w.units.hp[i] = Config.Def(t).hp * hpShare;
            return i;
        }

        public static IEnumerator TargetSelection(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map5);
            w.enemyPassive = true;
            float2 o = c.Map5.starts[0];
            UnitStore u = w.units;

            // rule 1: an enemy that can attack me beats a harmless one, even when it is farther away
            int tank = w.SpawnUnit(UnitType.Tank, Types.Player, o, 0f);
            w.orders.Hold(new List<int> { tank });
            int aa = AddEnemy(w, UnitType.MobileAA, o + new float2(40f, 0f));
            int inf = AddEnemy(w, UnitType.Infantry, o + new float2(-70f, 0f));
            TestContext.StepSeconds(w, 2.5f);
            bool r1 = u.target[tank] == inf;
            c.Report("target rule 1: threat over harmless (W-29)", r1, "Tank between Mobile AA (40 m, cannot hit it) and Infantry (70 m): target = " + Name(w, u.target[tank]));

            // rule 2: damage bonus (counter) beats distance
            w.ClearUnits(2, true, false);
            int eTank = AddEnemy(w, UnitType.Tank, o + new float2(40f, 0f));
            int eApc = AddEnemy(w, UnitType.Apc, o + new float2(-80f, 0f));
            u.acquireT[tank] = 0f; u.target[tank] = -1;
            TestContext.StepSeconds(w, 2.5f);
            c.Report("target rule 2: counter bonus (W-29)", u.target[tank] == eApc, "Tank between enemy Tank (40 m) and APC (80 m, x1.6): target = " + Name(w, u.target[tank]));

            // rule 3: closer
            w.ClearUnits(2, true, false);
            int near = AddEnemy(w, UnitType.Apc, o + new float2(45f, 0f), 1f);
            int far = AddEnemy(w, UnitType.Apc, o + new float2(-85f, 0f), 0.3f);
            u.acquireT[tank] = 0f; u.target[tank] = -1;
            TestContext.StepSeconds(w, 1.0f);
            bool r3 = u.target[tank] == near;
            c.Report("target rule 3: closer (W-29)", r3, "two APCs at 45 m (full HP) and 85 m (30 % HP): target = " + (u.target[tank] == near ? "near" : (u.target[tank] == far ? "far" : "none")));

            // rule 4: lower HP at equal distance
            w.ClearUnits(2, true, false);
            int healthy = AddEnemy(w, UnitType.Apc, o + new float2(60f, 0f), 1f);
            int hurt = AddEnemy(w, UnitType.Apc, o + new float2(-60f, 0f), 0.4f);
            u.acquireT[tank] = 0f; u.target[tank] = -1;
            TestContext.StepSeconds(w, 1.0f);
            c.Report("target rule 4: lower HP (W-29)", u.target[tank] == hurt, "two APCs at 60 m, 100 % and 40 % HP: target = " + (u.target[tank] == hurt ? "damaged one" : (u.target[tank] == healthy ? "healthy one" : "none")));
            yield return null;

            // artillery prefers the cluster
            w.ClearUnits(3, true, false);
            int art = w.SpawnUnit(UnitType.Artillery, Types.Player, o, 0f);
            w.orders.Hold(new List<int> { art });
            int spotter = w.SpawnUnit(UnitType.Scout, Types.Player, o + new float2(0f, 30f), 0f);
            w.orders.Hold(new List<int> { spotter });
            int lone = AddEnemy(w, UnitType.Tank, o + new float2(110f, 0f));
            var cluster = new List<int>();
            for (int k = 0; k < 6; k++) cluster.Add(AddEnemy(w, UnitType.Infantry, o + new float2(-170f + (k % 3) * 5f, -5f + (k / 3) * 5f)));
            TestContext.StepSeconds(w, 3f);
            c.Report("artillery prefers clusters (W-29)", cluster.Contains(u.target[art]),
                "lone Tank at 110 m vs 6 Infantry at 170 m: target = " + Name(w, u.target[art]));

            // anti-air prefers Bombers over Air Recon
            w.ClearUnits(3, true, false);
            int maa = w.SpawnUnit(UnitType.MobileAA, Types.Player, o, 0f);
            w.orders.Hold(new List<int> { maa });
            int fighter = w.SpawnUnit(UnitType.Fighter, Types.Player, o + new float2(0f, 20f), 0f);
            w.orders.Hold(new List<int> { fighter });
            int recon = AddEnemy(w, UnitType.AirRecon, o + new float2(20f, 0f));
            int bomber = AddEnemy(w, UnitType.Bomber, o + new float2(-30f, 10f));
            u.hp[recon] = 1e6f; u.hp[bomber] = 1e6f;
            int aaVotes = 0, fVotes = 0, samples = 0;
            for (int k = 0; k < 40; k++)
            {
                TestContext.Step(w, 5);
                if (u.target[maa] >= 0) { samples++; if (u.target[maa] == bomber) aaVotes++; }
                if (u.target[fighter] == bomber) fVotes++;
            }
            c.Report("anti-air prefers Bombers (W-29)", samples > 10 && aaVotes >= samples * 0.9f && fVotes >= 30,
                "Mobile AA targeted the Bomber in " + aaVotes + "/" + samples + " samples, Fighter in " + fVotes + "/40 (Air Recon was closer)");
            yield return null;

            // never keep firing at a fogged enemy
            w.ClearUnits(3, true, false);
            art = w.SpawnUnit(UnitType.Artillery, Types.Player, o, 0f);
            w.orders.Hold(new List<int> { art });
            float2 enemyAt = o + new float2(-275f, 0f);        // beyond the artillery's own vision (220 m), inside its range (320 m)
            int cellE = w.nav.NearestPassableCell(NavSystem.Ground, enemyAt, 0);
            enemyAt = c.Map5.CellCenter(cellE);
            int victim = AddEnemy(w, UnitType.Tank, enemyAt);
            u.hp[victim] = 1e6f;
            TestContext.StepSeconds(w, 3f);
            bool blindBefore = u.target[art] < 0 && u.hp[victim] >= 1e6f - 1f;
            spotter = w.SpawnUnit(UnitType.Scout, Types.Player, enemyAt + new float2(60f, 0f), 0f);
            w.orders.Hold(new List<int> { spotter });
            TestContext.StepSeconds(w, 12f);
            bool firedWhileSeen = u.hp[victim] < 1e6f - 10f;
            w.KillUnit(spotter, false);
            TestContext.StepSeconds(w, 6f);                     // shells already in the air may still land
            float hpAfterFog = u.hp[victim];
            int targetAfterFog = u.target[art];
            TestContext.StepSeconds(w, 14f);
            bool silent = u.hp[victim] >= hpAfterFog - 0.01f && targetAfterFog < 0 && u.target[art] < 0;
            c.Report("no fire at fogged enemies (W-16, W-29)", blindBefore && firedWhileSeen && silent,
                "unseen: no target " + blindBefore + "; with spotter: hit " + firedWhileSeen + "; spotter gone: no target and no damage " + silent);
            w.Dispose();
        }

        static string Name(World w, int unit)
        {
            return unit < 0 || !w.units.IsAlive(unit) ? "none" : Config.Units[w.units.type[unit]].name;
        }

        /// <summary>One duel at equal total cost; returns the HP share the expected winner kept (0 when it lost).</summary>
        static float Duel(World w, UnitType strong, int nStrong, UnitType weak, int nWeak, float2 arena, int run)
        {
            w.ClearUnits(3, true, false);
            float ang = run * 0.628f;                       // every run fights along another axis
            float2 dir = new float2(math.cos(ang), math.sin(ang));
            float sep = Config.Def(strong).move == MoveClass.Air ? 110f : 32f + (run % 3) * 4f;
            var a = new List<int>(); var b = new List<int>();
            TestContext.SpawnBlob(w, strong, Types.Player, arena - dir * sep, nStrong, a, ang);
            TestContext.SpawnBlob(w, weak, Types.Enemy, arena + dir * sep, nWeak, b, ang + math.PI);
            float startHp = TestContext.TotalHp(w, Types.Player);
            for (int t = 0; t < 20 * 240; t++)
            {
                TestContext.Step(w, 1);
                if (w.unitCount[Types.Player] == 0 || w.unitCount[Types.Enemy] == 0) break;
            }
            bool won = w.unitCount[Types.Enemy] == 0 && w.unitCount[Types.Player] > 0;
            return won ? TestContext.TotalHp(w, Types.Player) / startHp : 0f;
        }

        public static IEnumerator CounterDuels(TestContext c)
        {
            World w = c.EmptyWorld(c.Map5);
            float2 arena = c.Map5.starts[0];
            // (winner, loser): unit counts give exactly equal total cost
            var pairs = new[]
            {
                new[] { (int)UnitType.Tank, (int)UnitType.Apc },
                new[] { (int)UnitType.Apc, (int)UnitType.Infantry },
                new[] { (int)UnitType.Infantry, (int)UnitType.Tank },
                new[] { (int)UnitType.Fighter, (int)UnitType.Bomber },
            };
            for (int p = 0; p < pairs.Length; p++)
            {
                UnitDef s = Config.Units[pairs[p][0]], k = Config.Units[pairs[p][1]];
                int total = Lcm(s.cost, k.cost);
                while (total / s.cost < 6 || total / k.cost < 6) total *= 2;
                int nS = total / s.cost, nK = total / k.cost;
                int wins = 0; float worst = 1f, sum = 0f;
                for (int run = 0; run < Config.DuelRuns; run++)
                {
                    float left = Duel(w, s.type, nS, k.type, nK, arena, run);
                    if (left >= Config.DuelMinHpLeft) wins++;
                    worst = math.min(worst, left); sum += left;
                    yield return null;
                }
                c.Report("duel " + s.name + " beats " + k.name + " (W-21)", wins >= Config.DuelWinsRequired,
                    nS + " " + s.name + " vs " + nK + " " + k.name + " (cost " + total + " each): " + wins + "/" + Config.DuelRuns +
                    " wins with >= 25 % HP, HP left avg " + (sum / Config.DuelRuns * 100f).ToString("F0") + " %, worst " + (worst * 100f).ToString("F0") + " %");
            }
            w.Dispose();
        }

        static int Lcm(int a, int b)
        {
            int x = a, y = b;
            while (y != 0) { int t = x % y; x = y; y = t; }
            return a / x * b;
        }

        public static IEnumerator SplashDamage(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map5);
            w.enemyPassive = true;
            float2 o = c.Map5.starts[0];
            UnitStore u = w.units;
            int tank = w.SpawnUnit(UnitType.Tank, Types.Player, o + new float2(-70f, 0f), 0f);
            int main = AddEnemy(w, UnitType.Apc, o);
            int near = AddEnemy(w, UnitType.Infantry, o + new float2(0f, 4.7f));
            int mid = AddEnemy(w, UnitType.Infantry, o + new float2(0f, -5.7f));
            int far = AddEnemy(w, UnitType.Infantry, o + new float2(0f, 16f));
            int friend = w.SpawnUnit(UnitType.Infantry, Types.Player, o + new float2(4.7f, 0f), 0f);
            w.playerPassive = false;
            w.orders.Hold(new List<int> { friend });
            var units = new[] { main, near, mid, far, friend };
            foreach (int i in units) u.hp[i] = 100000f;
            w.orders.Attack(new List<int> { tank }, main, false);
            TestContext.StepSeconds(w, 16f);
            float dMain = 100000f - u.hp[main], dNear = 100000f - u.hp[near], dMid = 100000f - u.hp[mid], dFar = 100000f - u.hp[far], dFriend = 100000f - u.hp[friend];
            // The friendly Infantry also shoots at the APC (single-target grenades), which does not disturb the neighbours.
            bool ok = dMain > 0f && dNear > 0f && dMid > 0f && dNear > dMid && dFar == 0f && dFriend > 0f;
            c.Report("tank splash with falloff and friendly fire (W-23)", ok,
                "direct " + dMain.ToString("F0") + ", enemy at 4.7 m " + dNear.ToString("F0") + ", at 5.7 m " + dMid.ToString("F0") + ", at 16 m " + dFar.ToString("F0") +
                ", own Infantry at 4.7 m " + dFriend.ToString("F0"));

            w.ClearUnits(3, true, false);
            int art = w.SpawnUnit(UnitType.Artillery, Types.Player, o + new float2(-150f, 0f), 0f);
            int spot = w.SpawnUnit(UnitType.Scout, Types.Player, o + new float2(-60f, 0f), 0f);
            w.orders.Hold(new List<int> { art, spot });
            var cluster = new List<int>();
            for (int k = 0; k < 5; k++) cluster.Add(AddEnemy(w, UnitType.Infantry, o + new float2((k - 2) * 4.5f, 0f)));
            int away = AddEnemy(w, UnitType.Infantry, o + new float2(0f, 45f));
            foreach (int i in cluster) u.hp[i] = 100000f;
            u.hp[away] = 100000f;
            TestContext.StepSeconds(w, 22f);
            int hitCount = 0;
            foreach (int i in cluster) if (u.hp[i] < 100000f) hitCount++;
            c.Report("artillery area damage (W-23)", hitCount >= 4, hitCount + "/5 clustered Infantry damaged by indirect shells (arc flight), unit 45 m away damaged: " + (u.hp[away] < 100000f));
            w.Dispose();
        }

        public static IEnumerator AutoAcquire(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map5);
            w.enemyPassive = true;
            float2 o = c.Map5.starts[0];
            UnitStore u = w.units;

            // idle unit: attack what enters the acquisition range, then return to its place
            int tank = w.SpawnUnit(UnitType.Tank, Types.Player, o, 0f);
            int scout = AddEnemy(w, UnitType.Scout, o + new float2(165f, 0f));
            TestContext.StepSeconds(w, 14f);
            bool killed = !u.IsAlive(scout);
            float away = 0f;
            TestContext.StepSeconds(w, 10f);
            away = math.distance(u.pos[tank], o);
            c.Report("idle auto-acquire and return (W-28)", killed && away < 4f,
                "enemy Scout at 165 m (outside gun range, inside acquisition range) destroyed: " + killed + ", tank back at its post: " + away.ToString("F1") + " m off");

            // plain Move does not stop to fight, attack-move does
            float[] times = new float[2]; bool[] apcDead = new bool[2];
            for (int mode = 0; mode < 2; mode++)
            {
                w.ClearUnits(3, true, false);
                float2 from = o + new float2(-180f, 0f), to = o + new float2(180f, 0f);
                tank = w.SpawnUnit(UnitType.Tank, Types.Player, from, 0f);
                int apc = AddEnemy(w, UnitType.Apc, o + new float2(0f, 45f));
                w.orders.Move(new List<int> { tank }, to, false, mode == 0 ? OrderType.Move : OrderType.AttackMove);
                int t = 0;
                for (; t < 20 * 90; t++)
                {
                    TestContext.Step(w, 1);
                    if (math.distance(u.pos[tank], to) < 6f) break;
                }
                times[mode] = t * Config.SimDt;
                apcDead[mode] = !u.IsAlive(apc);
            }
            float direct = 360f / Config.Def(UnitType.Tank).speed;
            c.Report("Move does not stop, attack-move fights (W-28, W-47)", times[0] < direct * 1.35f + 3f && !apcDead[0] && apcDead[1] && times[1] > times[0] + 2f,
                "360 m past an enemy APC: Move " + times[0].ToString("F1") + " s (straight drive " + direct.ToString("F1") + " s, APC alive " + !apcDead[0] +
                "), attack-move " + times[1].ToString("F1") + " s (APC destroyed " + apcDead[1] + ")");
            w.Dispose();
        }
    }
}
