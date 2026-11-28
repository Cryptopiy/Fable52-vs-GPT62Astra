using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>Self-tests, part 1: maps (W-01 .. W-08) and the mandatory stat relations (W-18, W-22, W-34).</summary>
    public static partial class SelfTests
    {
        static ulong Checksum(MapData m)
        {
            ulong h = 1469598103934665603UL;
            for (int i = 0; i < m.heights.Length; i += 13) { h ^= math.asuint(m.heights[i]); h *= 1099511628211UL; }
            for (int i = 0; i < m.trees.Length; i++) { h ^= math.asuint(m.trees[i].pos.x) ^ ((ulong)math.asuint(m.trees[i].pos.z) << 32); h *= 1099511628211UL; }
            for (int i = 0; i < m.rocks.Length; i++) { h ^= math.asuint(m.rocks[i].pos.x) ^ ((ulong)math.asuint(m.rocks[i].pos.z) << 32); h *= 1099511628211UL; }
            for (int i = 0; i < m.fields.Length; i++) { h ^= math.asuint(m.fields[i].pos.x) ^ ((ulong)math.asuint(m.fields[i].pos.y) << 32); h *= 1099511628211UL; }
            for (int i = 0; i < m.navGround.Length; i += 7) { h ^= m.navGround[i]; h *= 1099511628211UL; }
            return h;
        }

        public static IEnumerator Map5(TestContext c) { return MapChecks(c, c.Map5, "map 5x5", 3000, 600, 1); }
        public static IEnumerator Map10(TestContext c) { return MapChecks(c, c.Map10, "map 10x10", 12000, 2400, 2); }

        static IEnumerator MapChecks(TestContext c, MapData m, string id, int minTrees, int minRocks, int minLakes)
        {
            yield return null;
            // W-01: same seed -> same map, generated fast enough
            MapData again = MapGenerator.GenerateNow(m.preset, m.seed);
            ulong h1 = Checksum(m), h2 = Checksum(again);
            float secondRun = again.generationSeconds;
            again.Dispose();
            c.Report(id + " deterministic (W-01)", h1 == h2, "checksum " + h1.ToString("X") + " vs " + h2.ToString("X") + ", side " + m.size + " m");
            c.Report(id + " generation time (W-01)", m.generationSeconds <= 20f && secondRun <= 20f,
                m.generationSeconds.ToString("F2") + " s and " + secondRun.ToString("F2") + " s (limit 20 s)");
            yield return null;

            // W-02: sea + lakes, 20..35 % water
            c.Report(id + " water (W-02)", m.waterFraction >= 0.20f && m.waterFraction <= 0.35f && m.seaTouchesBorder && m.lakeCount >= minLakes,
                (m.waterFraction * 100f).ToString("F1") + " % water, sea reaches border: " + m.seaTouchesBorder + ", inland lakes: " + m.lakeCount + " (min " + minLakes + ")");

            // W-03: trees and rocks, two shapes each, all of them block ground cells
            var shapes = new HashSet<int>();
            int unblocked = 0;
            for (int i = 0; i < m.trees.Length; i++)
            {
                shapes.Add(m.trees[i].shape);
                if ((m.navGround[m.CellAt(m.trees[i].pos.xz)] & NavFlag.Tree) == 0) unblocked++;
            }
            for (int i = 0; i < m.rocks.Length; i++)
            {
                shapes.Add(m.rocks[i].shape);
                if ((m.navGround[m.CellAt(m.rocks[i].pos.xz)] & NavFlag.Rock) == 0) unblocked++;
            }
            c.Report(id + " trees and rocks (W-03)", m.trees.Length >= minTrees && m.rocks.Length >= minRocks && shapes.Count == 4 && unblocked == 0,
                m.trees.Length + " trees (min " + minTrees + "), " + m.rocks.Length + " rocks (min " + minRocks + "), " + shapes.Count +
                " shapes, obstacles not blocking: " + unblocked);

            // W-04: every sampled cell steeper than 35 degrees is impassable (independent slope computation)
            float limit = math.tan(math.radians(Config.MaxSlopeDegrees));
            int steep = 0, steepOpen = 0;
            for (int z = 1; z < m.navRes - 1; z += 3)
                for (int x = 1; x < m.navRes - 1; x += 3)
                {
                    float h00 = m.heights[z * m.hRes + x], h10 = m.heights[z * m.hRes + x + 1];
                    float h01 = m.heights[(z + 1) * m.hRes + x], h11 = m.heights[(z + 1) * m.hRes + x + 1];
                    float gx = ((h10 + h11) - (h00 + h01)) / (2f * m.cell), gz = ((h01 + h11) - (h00 + h10)) / (2f * m.cell);
                    if (math.sqrt(gx * gx + gz * gz) <= limit) continue;
                    steep++;
                    if (m.navGround[z * m.navRes + x] == 0) steepOpen++;
                }
            c.Report(id + " steep slopes blocked (W-04)", steep > 0 && steepOpen == 0, steep + " sampled cells steeper than 35 deg, passable among them: " + steepOpen);
            yield return null;

            // W-05: fields
            int half = m.fields.Length / 2, coastA = 0, coastB = 0;
            for (int i = 0; i < m.fields.Length; i++)
                if (m.fields[i].isCoast) { if (i < half) coastA++; else coastB++; }
            c.Report(id + " fields (W-05)", m.fields.Length == m.preset.fields && coastA >= 3 && coastB >= 3,
                m.fields.Length + " fields (need " + m.preset.fields + "), shore fields within 150 m of the sea: " + coastA + " + " + coastB);

            // W-06: fair starts
            float diagonal = m.size * math.SQRT2;
            float apart = math.distance(m.starts[0], m.starts[1]);
            bool fair = apart >= 0.7f * diagonal && m.startHomeFields[0] == m.startHomeFields[1] && m.startHomeFields[0] >= 1 &&
                        m.startCoastDistance[0] <= Config.StartCoastMaxDistance && m.startCoastDistance[1] <= Config.StartCoastMaxDistance && m.startsConnected;
            float hA = m.Height(m.starts[0]), hB = m.Height(m.starts[1]);
            c.Report(id + " starts (W-06)", fair && math.abs(hA - hB) < 0.01f,
                "apart " + apart.ToString("F0") + " m = " + (apart / diagonal * 100f).ToString("F0") + " % of diagonal, fields within 800 m: " +
                m.startHomeFields[0] + "/" + m.startHomeFields[1] + ", coast at " + m.startCoastDistance[0].ToString("F0") + "/" +
                m.startCoastDistance[1].ToString("F0") + " m, heights " + hA.ToString("F1") + "/" + hB.ToString("F1") + ", land route: " + m.startsConnected);

            // W-08: the outer ring is closed for ground units and ships
            int open = 0;
            for (int k = 0; k < m.navRes; k++)
            {
                if (m.navGround[k] == 0 || m.navGround[(m.navRes - 1) * m.navRes + k] == 0 || m.navGround[k * m.navRes] == 0 || m.navGround[k * m.navRes + m.navRes - 1] == 0) open++;
                if (m.navNaval[k] == 0 || m.navNaval[(m.navRes - 1) * m.navRes + k] == 0 || m.navNaval[k * m.navRes] == 0 || m.navNaval[k * m.navRes + m.navRes - 1] == 0) open++;
            }
            c.Report(id + " map edge closed (W-08)", open == 0, "open border cells: " + open);
        }

        public static IEnumerator StatOrderings(TestContext c)
        {
            yield return null;
            System.Func<UnitType, UnitDef> D = Config.Def;
            // W-22 cost
            bool cost = D(UnitType.Scout).cost < D(UnitType.Infantry).cost && D(UnitType.Infantry).cost < D(UnitType.Apc).cost &&
                        D(UnitType.Apc).cost < D(UnitType.Tank).cost && D(UnitType.Tank).cost < D(UnitType.Battleship).cost &&
                        D(UnitType.Destroyer).cost < D(UnitType.Battleship).cost && D(UnitType.AirRecon).cost < D(UnitType.Fighter).cost;
            bool cheapest = true;
            for (int t = 1; t < Types.UnitCount; t++)
            {
                if (t != (int)UnitType.Scout && Config.Units[t].cost <= D(UnitType.Scout).cost) cheapest = false;
                bool combat = Config.Units[t].weaponA.Enabled && t != (int)UnitType.Scout;
                if (combat && t != (int)UnitType.Infantry && Config.Units[t].cost <= D(UnitType.Infantry).cost) cheapest = false;
            }
            c.Report("cost ordering (W-22)", cost && cheapest, "Scout " + D(UnitType.Scout).cost + " < Infantry " + D(UnitType.Infantry).cost + " < APC " +
                D(UnitType.Apc).cost + " < Tank " + D(UnitType.Tank).cost + " < Battleship " + D(UnitType.Battleship).cost + "; Destroyer " +
                D(UnitType.Destroyer).cost + "; AirRecon " + D(UnitType.AirRecon).cost + " < Fighter " + D(UnitType.Fighter).cost);

            // W-22 hp / range / speed, battleship supremacy
            float artRange = D(UnitType.Artillery).weaponA.range;
            bool range = artRange > D(UnitType.Tank).weaponA.range && artRange > D(UnitType.Apc).weaponA.range && artRange > D(UnitType.Infantry).weaponA.range &&
                         artRange > D(UnitType.MainRobot).weaponA.range && artRange >= 2f * D(UnitType.Tank).weaponA.range;
            bool longestGround = true, fastestAll = true, fastestGround = true;
            for (int t = 0; t < Types.UnitCount; t++)
            {
                UnitDef d = Config.Units[t];
                if (d.move == MoveClass.Ground && t != (int)UnitType.Artillery && d.weaponA.range >= artRange) longestGround = false;
                if (t != (int)UnitType.AirRecon && d.speed >= D(UnitType.AirRecon).speed) fastestAll = false;
                if (d.move == MoveClass.Ground && t != (int)UnitType.Scout && d.speed >= D(UnitType.Scout).speed) fastestGround = false;
            }
            UnitDef bs = D(UnitType.Battleship), cr = D(UnitType.Cruiser), de = D(UnitType.Destroyer);
            bool ships = bs.hp > cr.hp && bs.hp > de.hp && bs.cost > cr.cost && bs.cost > de.cost && bs.speed < cr.speed && bs.speed < de.speed &&
                         bs.weaponA.damage > math.max(cr.weaponA.damage, cr.weaponB.damage) && bs.weaponA.damage > de.weaponA.damage &&
                         bs.weaponA.damage / bs.weaponA.reload > de.weaponA.damage / de.weaponA.reload && bs.weaponA.range > de.weaponA.range;
            c.Report("hp, range, speed orderings (W-22)", D(UnitType.Artillery).hp < D(UnitType.Tank).hp && range && longestGround && fastestAll && fastestGround && ships,
                "Artillery hp " + D(UnitType.Artillery).hp + " < Tank " + D(UnitType.Tank).hp + ", Artillery range " + artRange + " vs Tank " +
                D(UnitType.Tank).weaponA.range + ", AirRecon fastest " + fastestAll + ", Scout fastest ground " + fastestGround + ", Battleship biggest/slowest ship " + ships);

            // W-18 vision ordering
            float scout = D(UnitType.Scout).vision, recon = D(UnitType.AirRecon).vision, tank = D(UnitType.Tank).vision;
            bool vision = scout >= 2f * tank && recon >= 1.5f * scout;
            for (int t = 0; t < Types.Count; t++)
                if (t != (int)UnitType.Scout && t != (int)UnitType.AirRecon && Config.Units[t].vision >= scout) vision = false;
            bool airWider = D(UnitType.Fighter).vision > D(UnitType.Tank).vision && D(UnitType.Bomber).vision > D(UnitType.Artillery).vision && recon > scout;
            c.Report("vision ordering (W-17, W-18)", vision && airWider, "AirRecon " + recon + " >= 1.5 x Scout " + scout + " >= 2 x Tank " + tank + ", all others below Scout, air > ground per role");

            // W-34 crossing times of the 10 km map
            float tTank = 10000f / D(UnitType.Tank).speed / 60f, tRecon = 10000f / D(UnitType.AirRecon).speed, tBs = 10000f / bs.speed / 60f;
            c.Report("crossing times (W-34)", tTank >= 6f && tTank <= 12f && tRecon <= 90f && tBs >= 12f && tBs <= 20f,
                "10 km: Tank " + tTank.ToString("F1") + " min (6-12), AirRecon " + tRecon.ToString("F0") + " s (<=90), Battleship " + tBs.ToString("F1") + " min (12-20)");

            // W-26 starting reserve: Ground Factory + 8 Infantry Robots without any other building
            int opening = D(UnitType.GroundFactory).cost + 8 * D(UnitType.Infantry).cost;
            c.Report("starting reserve (W-26)", Config.StartResources >= opening && Config.BaseBankCapacity == 5000,
                "start " + Config.StartResources + " >= factory + 8 infantry = " + opening + ", base capacity " + Config.BaseBankCapacity);
            yield return null;

            // Main Robot toughness: time one Tank needs to kill it vs. to kill a Tank must be 5..10 x (measured in the simulation)
            World w = c.EmptyWorld(c.Map5);
            w.enemyPassive = true;
            float2 at = c.Map5.starts[0];
            float dTank = MeasureDamage(w, UnitType.Tank, UnitType.Tank, at, 20f);
            float dRobot = MeasureDamage(w, UnitType.Tank, UnitType.MainRobot, at, 20f);
            w.Dispose();
            float ratio = (dTank > 0f && dRobot > 0f) ? (D(UnitType.MainRobot).hp / dRobot) / (D(UnitType.Tank).hp / dTank) : 0f;
            c.Report("Main Robot toughness (W-20 table)", ratio >= 5f && ratio <= 10f,
                "killing it takes " + ratio.ToString("F2") + " x the tank-fire needed for a Tank (required 5-10)");
        }

        /// <summary>Damage one attacker deals to one passive enemy target standing 50 m away during `seconds`.</summary>
        static float MeasureDamage(World w, UnitType attacker, UnitType target, float2 at, float seconds)
        {
            w.ClearUnits(3, true, false);
            int a = w.SpawnUnit(attacker, Types.Player, at + new float2(-25f, 0f), 0f);
            int t = w.SpawnUnit(target, Types.Enemy, at + new float2(25f, 0f), math.PI);
            float before = w.units.hp[t];
            // Give the target a huge HP pool so it survives the measurement.
            w.units.hp[t] = 1e7f;
            TestContext.StepSeconds(w, 2f);                  // fog + acquisition warm-up
            float h0 = w.units.hp[t];
            TestContext.StepSeconds(w, seconds);
            float dealt = h0 - w.units.hp[t];
            w.units.hp[t] = before;
            if (a < 0) return 0f;
            return dealt;
        }
    }
}
