using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>Self-tests, part 3: fog of war, fields, buildings, production, economy (W-16 .. W-19, W-36 .. W-43).</summary>
    public static partial class SelfTests
    {
        static int NearestField(World w, float2 p, int skip = -1)
        {
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < w.fields.all.Length; i++)
            {
                if (i == skip) continue;
                float d = math.distance(w.fields.all[i].pos, p);
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        public static IEnumerator FogOfWar(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map5);
            w.enemyPassive = true; w.playerPassive = true;
            MapData m = c.Map5;
            FogSystem fog = w.fog;
            // away from the start, whose surroundings the Main Robot had already explored before it was removed
            float2 o = m.CellCenter(w.nav.NearestPassableCell(NavSystem.Ground, m.starts[0] + math.normalize(m.Center - m.starts[0]) * 900f, 0));
            int tank = w.SpawnUnit(UnitType.Tank, Types.Player, o, 0f);
            TestContext.StepSeconds(w, 1f);
            float r = Config.Def(UnitType.Tank).vision;
            bool inside = fog.IsVisible(Types.Player, o + new float2(r - 15f, 0f)) && fog.IsVisible(Types.Player, o + new float2(0f, -(r - 15f)));
            bool outside = !fog.IsVisible(Types.Player, o + new float2(r + 25f, 0f)) && !fog.IsExplored(Types.Player, o + new float2(r + 25f, 0f));
            c.Report("vision radius (W-17)", inside && outside, "Tank sees " + r + " m: inside visible " + inside + ", beyond unexplored " + outside);

            // three states: unexplored -> visible -> explored but not visible
            float2 spot = o + new float2(r - 20f, 0f);
            w.orders.Move(new List<int> { tank }, m.starts[0], false);
            TestContext.StepSeconds(w, 60f);
            bool remembered = fog.IsExplored(Types.Player, spot) && !fog.IsVisible(Types.Player, spot);
            bool never = !fog.IsExplored(Types.Player, m.starts[1]);
            c.Report("three fog states (W-16)", remembered && never, "left area stays explored but not visible: " + remembered + ", far side never seen: " + never);

            // hidden enemies carry no visibility bit (not rendered / selectable / targetable), visible ones do
            int hidden = w.SpawnUnit(UnitType.Tank, Types.Enemy, m.starts[1], 0f);
            int shown = w.SpawnUnit(UnitType.Tank, Types.Enemy, w.units.pos[tank] + new float2(60f, 0f), 0f);
            TestContext.StepSeconds(w, 1f);
            bool bits = (w.units.visMask[hidden] & 1) == 0 && (w.units.visMask[shown] & 1) != 0;
            // "Reveal map" only changes the player's side
            fog.revealPlayer = true;
            TestContext.StepSeconds(w, 0.5f);
            bool revealed = (w.units.visMask[hidden] & 1) != 0;
            bool enemyStillBlind = (w.units.visMask[tank] & 2) != 0 && !fog.IsVisible(Types.Enemy, o);
            fog.revealPlayer = false;
            c.Report("hidden units are not visible to the player (W-16)", bits && revealed,
                "enemy in fog has no visibility bit: " + bits + "; with Reveal map it has: " + revealed + "; enemy vision unchanged by Reveal: " + enemyStillBlind);

            // measured vision ordering (W-18) from the real fog grid
            w.ClearUnits(3, true, false);
            float[] seen = new float[3];
            UnitType[] probe = { UnitType.Tank, UnitType.Scout, UnitType.AirRecon };
            for (int k = 0; k < 3; k++)
            {
                w.ClearUnits(3, true, false);
                w.SpawnUnit(probe[k], Types.Enemy, m.starts[1], 0f);
                fog.UpdateFaction(w.units, w.tables, Types.Enemy);
                int n = 0;
                for (int i = 0; i < fog.cells; i++) n += fog.visible[fog.cells + i];
                seen[k] = math.sqrt(n / math.PI) / fog.inv;
            }
            c.Report("measured vision Tank < Scout < Air Recon (W-18)", seen[1] >= 1.9f * seen[0] && seen[2] >= 1.45f * seen[1],
                "radius measured from the fog grid: Tank " + seen[0].ToString("F0") + " m, Scout " + seen[1].ToString("F0") + " m, Air Recon " + seen[2].ToString("F0") + " m");
            w.Dispose();
        }

        public static IEnumerator FogPerformance(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map10);
            w.enemyPassive = true; w.playerPassive = true;
            MapData m = c.Map10;
            var all = new List<int>();
            // 5 000 own units of all kinds in four armies, all on the move
            UnitType[] mix = { UnitType.Tank, UnitType.Infantry, UnitType.Apc, UnitType.Scout, UnitType.Artillery, UnitType.MobileAA, UnitType.Fighter, UnitType.AirRecon };
            for (int k = 0; k < 4; k++)
            {
                float2 at = m.starts[0] + new float2(k % 2 * 500f, k / 2 * 500f);
                for (int t = 0; t < mix.Length; t++) TestContext.SpawnBlob(w, mix[t], Types.Player, at + new float2(t * 30f, 0f), 5000 / 4 / mix.Length + 1, all);
            }
            w.orders.Move(all, m.Center, false);
            TestContext.StepSeconds(w, 3f);
            w.fog.maxUpdateMs = 0f;
            double sum = 0; int n = 0;
            for (int k = 0; k < 120; k++)
            {
                TestContext.Step(w, 1);
                w.fog.UpdateFaction(w.units, w.tables, Types.Player);
                sum += w.fog.lastUpdateMs; n++;
            }
            float avg = (float)(sum / n);
            c.Report("fog update cost with 5 000 moving units (W-19)", w.fog.maxUpdateMs < 3f && w.unitCount[0] >= 5000,
                w.unitCount[0] + " own units, 10x10 km (fog grid " + w.fog.res + "x" + w.fog.res + ", " + (1f / w.fog.inv).ToString("F2") + " m cells): avg " +
                avg.ToString("F3") + " ms, worst " + w.fog.maxUpdateMs.ToString("F3") + " ms per update (limit 3 ms)");
            w.Dispose();
        }

        public static IEnumerator FieldCapture(TestContext c)
        {
            yield return null;
            World w = c.EmptyWorld(c.Map5);
            w.enemyPassive = true; w.playerPassive = true;
            float2 o = c.Map5.starts[0];
            int fi = NearestField(w, o);
            FieldSystem.Field f = w.fields.all[fi];
            int scout = w.SpawnUnit(UnitType.Scout, Types.Player, f.pos + new float2(12f, 0f), 0f);
            TestContext.StepSeconds(w, Config.CaptureTime - 0.6f);
            bool notYet = f.owner == -1 && f.progress > 0f;
            TestContext.StepSeconds(w, 1.0f);
            bool captured = f.owner == Types.Player;
            c.Report("capture after 4 s (W-40)", notYet && captured, "after 3.4 s: neutral with progress " + notYet + "; after 4.4 s: owned by player " + captured);

            // owner present blocks the enemy; owner gone -> re-capture; extractor changes side
            string why;
            Building ex = w.buildings.SpawnNear(UnitType.Extractor, Types.Player, f.pos, out why);
            int foe = w.SpawnUnit(UnitType.Scout, Types.Enemy, f.pos + new float2(-12f, 0f), 0f);
            TestContext.StepSeconds(w, 7f);
            bool blocked = f.owner == Types.Player && f.contested;
            w.KillUnit(scout, false);
            TestContext.StepSeconds(w, Config.CaptureTime + 0.6f);
            bool retaken = f.owner == Types.Enemy;
            bool transferred = ex != null && w.units.IsAlive(ex.unit) && w.units.faction[ex.unit] == Types.Enemy;
            TestContext.StepSeconds(w, 1f);
            c.Report("contested / re-capture / extractor follows the field (W-40)", blocked && retaken && transferred && w.economy.extractors[Types.Enemy] == 1,
                "both factions present: stalls " + blocked + "; owner gone: re-captured " + retaken + "; extractor now enemy " + transferred);

            // a neutral field with both factions present stays neutral
            int f2 = NearestField(w, o, fi);
            FieldSystem.Field g = w.fields.all[f2];
            w.SpawnUnit(UnitType.Scout, Types.Player, g.pos + new float2(10f, 0f), 0f);
            w.SpawnUnit(UnitType.Scout, Types.Enemy, g.pos + new float2(-10f, 0f), 0f);
            TestContext.StepSeconds(w, 8f);
            c.Report("contested neutral field stalls (W-40)", g.owner == -1 && g.contested, "owner " + g.owner + ", contested " + g.contested);
            w.Dispose();
        }

        public static IEnumerator ExtractorIncome(TestContext c)
        {
            yield return null;
            World w = c.NewWorld(c.Map5, false);
            w.enemyPassive = true; w.playerPassive = true;
            float2 o = c.Map5.starts[0];
            int robot = w.mainRobot[Types.Player];
            int fi = NearestField(w, o);
            FieldSystem.Field f = w.fields.all[fi];
            Footprint fp; string reason;
            bool before = w.buildings.CanPlace(UnitType.Extractor, Types.Player, f.pos, false, out fp, out reason);
            int scout = w.SpawnUnit(UnitType.Scout, Types.Player, f.pos + new float2(15f, 0f), 0f);
            TestContext.StepSeconds(w, Config.CaptureTime + 1f);
            bool after = w.buildings.CanPlace(UnitType.Extractor, Types.Player, f.pos, true, out fp, out reason);
            float bank0 = w.economy.bank[0];
            bool paid = after && w.economy.TrySpend(Types.Player, Config.Def(UnitType.Extractor).cost);
            Building b = paid ? w.buildings.Create(UnitType.Extractor, Types.Player, fp, false) : null;
            if (b == null) { c.Report("extractor built by the Main Robot (W-36, W-41)", false, "could not place: " + reason); w.Dispose(); yield break; }
            w.orders.Build(robot, b);

            // the robot walks there and builds; half way we pull it off the site: construction must pause
            int guard = 0;
            while (b.progress < 0.4f && guard++ < 20 * 240) TestContext.Step(w, 1);
            float walkAndStart = w.Time;
            w.orders.Move(new List<int> { robot }, w.units.pos[robot] + math.normalize(o - f.pos) * 120f, false);
            TestContext.StepSeconds(w, 9f);
            float pausedAt = b.progress;
            TestContext.StepSeconds(w, 4f);
            bool paused = !b.complete && math.abs(b.progress - pausedAt) < 0.001f;
            w.orders.Build(robot, b);
            guard = 0;
            while (!b.complete && guard++ < 20 * 120) TestContext.Step(w, 1);
            c.Report("construction by the Main Robot, pauses when it leaves (W-36)", !before && after && paused && b.complete,
                "extractor refused on neutral field: " + !before + ", allowed after capture: " + after + ", paused at " + (pausedAt * 100f).ToString("F0") +
                " % while the robot was away: " + paused + ", finished: " + b.complete + " (t=" + w.Time.ToString("F0") + " s, reached 40 % at " + walkAndStart.ToString("F0") + " s)");

            TestContext.StepSeconds(w, 1f);
            float rate = w.economy.incomePerSecond[0];
            float b0 = w.economy.bank[0];
            TestContext.StepSeconds(w, 10f);
            float gained = w.economy.bank[0] - b0;
            float expectRate = Config.ExtractorIncome + Config.MainRobotIncome;
            c.Report("extractor income (W-41)", math.abs(rate - expectRate) < 0.01f && math.abs(gained - expectRate * 10f) < 1.5f,
                "income " + rate.ToString("F1") + "/s (extractor " + Config.ExtractorIncome + " + robot " + Config.MainRobotIncome + "), bank +" + gained.ToString("F1") +
                " in 10 s; cost paid up front: " + (bank0 - Config.Def(UnitType.Extractor).cost).ToString("F0"));
            w.Dispose();
        }

        public static IEnumerator ProductionQueue(TestContext c)
        {
            yield return null;
            World w = c.NewWorld(c.Map5, false);
            w.enemyPassive = true; w.playerPassive = true;
            float2 o = c.Map5.starts[0];
            string why;
            Building gf = w.buildings.SpawnNear(UnitType.GroundFactory, Types.Player, o + new float2(90f, 0f), out why);
            Building gf2 = w.buildings.SpawnNear(UnitType.GroundFactory, Types.Player, o + new float2(-90f, 0f), out why);
            if (gf == null || gf2 == null) { c.Report("production queue (W-38)", false, "factory spawn failed: " + why); w.Dispose(); yield break; }
            TestContext.Step(w, 2);
            float bank0 = w.economy.bank[0];
            w.buildings.Enqueue(gf, UnitType.Scout);
            w.buildings.Enqueue(gf, UnitType.Infantry);
            w.buildings.Enqueue(gf, UnitType.Scout);
            w.buildings.Enqueue(gf2, UnitType.Infantry);
            float2 rally = o + new float2(90f, 140f);
            w.buildings.SetRally(gf, rally);
            float bank1Before = w.economy.bank[0];
            TestContext.Step(w, 2);
            // cost is taken when an item starts: one Scout (factory 1) + one Infantry (factory 2), not the whole queue
            float spentAtStart = bank1Before - w.economy.bank[0] + (Config.MainRobotIncome * 2 * Config.SimDt);
            bool payAtStart = math.abs(spentAtStart - (Config.Def(UnitType.Scout).cost + Config.Def(UnitType.Infantry).cost)) < 1f;
            TestContext.StepSeconds(w, Config.Def(UnitType.Infantry).buildTime + 0.5f);
            bool parallel = w.typeCount[0, (int)UnitType.Scout] == 1 && w.typeCount[0, (int)UnitType.Infantry] == 1;   // both factories delivered
            TestContext.StepSeconds(w, Config.Def(UnitType.Infantry).buildTime + Config.Def(UnitType.Scout).buildTime + 1f);
            bool allBuilt = w.typeCount[0, (int)UnitType.Scout] == 2 && w.typeCount[0, (int)UnitType.Infantry] == 2 && gf.queue.Count == 0;
            TestContext.StepSeconds(w, 25f);
            // produced units went to the rally point
            int atRally = 0;
            for (int i = 0; i < w.units.highWater; i++)
                if (w.units.alive[i] != 0 && w.units.faction[i] == 0 && w.units.type[i] == (byte)UnitType.Scout && math.distance(w.units.pos[i], rally) < 25f) atRally++;
            c.Report("production queue, parallel factories, rally point (W-38, W-39)", payAtStart && parallel && allBuilt && atRally == 2,
                "paid when started: " + payAtStart + " (" + spentAtStart.ToString("F0") + "), two factories in parallel: " + parallel + ", queue of 3 finished: " + allBuilt +
                ", scouts at rally point: " + atRally + "/2");

            // queue limit and cancel with refund
            for (int k = 0; k < 30; k++) w.buildings.Enqueue(gf, UnitType.Tank);
            bool capped = gf.queue.Count == Config.ProductionQueueMax;
            TestContext.Step(w, 2);
            float mid = w.economy.bank[0];
            bool wasPaid = gf.prodPaid;
            w.buildings.ClearQueue(gf);
            float refund = w.economy.bank[0] - mid;
            c.Report("queue limit 20 and cancel refund (W-38, W-42)", capped && wasPaid && math.abs(refund - Config.Def(UnitType.Tank).cost) < 0.5f && gf.queue.Count == 0,
                "queue length " + (capped ? "20" : gf.queue.Count.ToString()) + ", running Tank refunded " + refund.ToString("F0") + " of " + Config.Def(UnitType.Tank).cost);
            w.Dispose();
        }

        public static IEnumerator PlacementRules(TestContext c)
        {
            yield return null;
            World w = c.NewWorld(c.Map5, false);
            MapData m = c.Map5;
            float2 o = m.starts[0];
            Footprint fp; string reason;
            BuildingSystem bs = w.buildings;
            bool flat = bs.CanPlace(UnitType.Storage, 0, o + new float2(70f, 0f), true, out fp, out reason);

            // find example cells of every forbidden kind
            float2 waterP = m.Center, slopeP = o, treeP = o;
            bool haveSlope = false, haveTree = false;
            for (int i = 0; i < m.navGround.Length && !(haveSlope && haveTree); i += 5)
            {
                byte fl = m.navGround[i];
                if (!haveSlope && fl == NavFlag.Slope) { slopeP = m.CellCenter(i); haveSlope = true; }
                if (!haveTree && fl == NavFlag.Tree) { treeP = m.CellCenter(i); haveTree = true; }
            }
            bool onWater = bs.CanPlace(UnitType.Storage, 0, waterP, false, out fp, out reason);
            string rWater = reason;
            bool onSlope = bs.CanPlace(UnitType.Storage, 0, slopeP, false, out fp, out reason);
            bool onTree = bs.CanPlace(UnitType.Storage, 0, treeP, false, out fp, out reason);
            // unexplored: fine without the fog check, refused with it
            float2 farLand = m.CellCenter(w.nav.NearestPassableCell(NavSystem.Ground, m.starts[1] + new float2(-70f, 0f), 0));
            bool farNoFog = bs.CanPlace(UnitType.Storage, 0, farLand, false, out fp, out reason);
            bool farFog = bs.CanPlace(UnitType.Storage, 0, farLand, true, out fp, out reason);
            string rFog = reason;
            // overlap
            string why;
            Building st = bs.SpawnNear(UnitType.Storage, 0, o + new float2(70f, 0f), out why);
            bool overlap = bs.CanPlace(UnitType.Storage, 0, st.centre + new float2(8f, 0f), true, out fp, out reason);
            // fields
            int fi = NearestField(w, o);
            bool storageOnField = bs.CanPlace(UnitType.Storage, 0, w.fields.all[fi].pos, false, out fp, out reason);
            bool extractorOffField = bs.CanPlace(UnitType.Extractor, 0, o + new float2(0f, 90f), false, out fp, out reason);
            bool extractorNeutral = bs.CanPlace(UnitType.Extractor, 0, w.fields.all[fi].pos, false, out fp, out reason);
            w.fields.all[fi].owner = Types.Player;
            bool extractorOwned = bs.CanPlace(UnitType.Extractor, 0, w.fields.all[fi].pos, false, out fp, out reason);
            c.Report("placement rules (W-37)", flat && !onWater && haveSlope && !onSlope && haveTree && !onTree && farNoFog && !farFog && !overlap &&
                                                !storageOnField && !extractorOffField && !extractorNeutral && extractorOwned,
                "flat land ok " + flat + "; water " + onWater + " (" + rWater + "); slope " + onSlope + "; trees " + onTree + "; unexplored " + farFog + " (" + rFog +
                "); overlapping a building " + overlap + "; storage on a field " + storageOnField + "; extractor off field " + extractorOffField +
                " / neutral field " + extractorNeutral + " / own field " + extractorOwned);

            // Shipyard: never inland, possible on the shore, and then it really straddles the water line
            bool inland = bs.CanPlace(UnitType.Shipyard, 0, o + new float2(0f, -70f), false, out fp, out reason);
            string rInland = reason;
            bool shoreOk = false; int wet = 0, dry = 0; Footprint best = default;
            int cx = m.CellX(o.x), cz = m.CellZ(o.y), reach = (int)(900f * m.invCell);
            for (int z = math.max(4, cz - reach); z < math.min(m.navRes - 4, cz + reach) && !shoreOk; z += 2)
                for (int x = math.max(4, cx - reach); x < math.min(m.navRes - 4, cx + reach) && !shoreOk; x += 2)
                {
                    byte cd = m.coastDist[z * m.navRes + x];
                    if (cd < 1 || cd > 3) continue;
                    if (bs.CanPlace(UnitType.Shipyard, 0, m.CellCenter(x, z), false, out fp, out reason)) { shoreOk = true; best = fp; }
                }
            if (shoreOk)
            {
                for (int z = best.z0; z <= best.z1; z++)
                    for (int x = best.x0; x <= best.x1; x++)
                        if ((m.navGround[z * m.navRes + x] & NavFlag.Water) != 0) wet++; else dry++;
            }
            bool exitInWater = shoreOk && w.nav.naval.Passable(m.CellAt(best.exit));
            c.Report("shipyard must touch water (W-36, W-37)", !inland && shoreOk && wet > 0 && dry > 0 && exitInWater,
                "inland refused: " + !inland + " (" + rInland + "); shore site found: " + shoreOk + " with " + wet + " water + " + dry + " land cells, exit in navigable water: " + exitInWater);
            w.Dispose();
        }

        public static IEnumerator StorageAndRefund(TestContext c)
        {
            yield return null;
            World w = c.NewWorld(c.Map5, false);
            float2 o = c.Map5.starts[0];
            Economy e = w.economy;
            string why;
            int cap0 = e.capacity[0];
            Building st = w.buildings.SpawnNear(UnitType.Storage, 0, o + new float2(70f, 0f), out why);
            Building st2 = w.buildings.SpawnNear(UnitType.Storage, 0, o + new float2(-70f, 0f), out why);
            TestContext.Step(w, 2);
            int cap2 = e.capacity[0];
            e.bank[0] = cap2 - 500f;
            w.KillUnit(st.unit, true);
            TestContext.Step(w, 1);
            bool shrink = e.capacity[0] == cap0 + Config.StorageCapacity && e.bank[0] <= e.capacity[0] + 0.01f;
            c.Report("storages stack; destroying one caps the bank (W-39, W-43)", cap0 == Config.BaseBankCapacity && cap2 == cap0 + 2 * Config.StorageCapacity && shrink,
                "capacity " + cap0 + " -> " + cap2 + " with two Storages -> " + e.capacity[0] + " after losing one, bank capped to " + e.bank[0].ToString("F0"));

            // FULL: income above the capacity is lost
            e.bank[0] = e.capacity[0] - 1f;
            TestContext.StepSeconds(w, 3f);
            c.Report("bank never overflows, FULL flag (W-26)", e.full[0] && e.bank[0] <= e.capacity[0] + 0.01f, "bank " + e.bank[0].ToString("F1") + " / " + e.capacity[0] + ", FULL = " + e.full[0]);

            // cancelling a construction returns the full price
            e.bank[0] = 3000f;
            Footprint fp; string reason;
            bool ok = w.buildings.CanPlace(UnitType.GroundFactory, 0, o + new float2(0f, 110f), true, out fp, out reason);
            float refund = -1f;
            if (ok && e.TrySpend(0, Config.Def(UnitType.GroundFactory).cost))
            {
                Building gf = w.buildings.Create(UnitType.GroundFactory, 0, fp, false);
                w.orders.Build(w.mainRobot[0], gf);
                TestContext.StepSeconds(w, 12f);
                float beforeCancel = e.bank[0];
                w.buildings.Cancel(gf);
                refund = e.bank[0] - beforeCancel;
                TestContext.Step(w, 3);
            }
            c.Report("cancel construction with full refund (W-42)", math.abs(refund - Config.Def(UnitType.GroundFactory).cost) < 0.5f && w.buildingCount[0] == 1,
                "refund " + refund.ToString("F0") + " of " + Config.Def(UnitType.GroundFactory).cost + ", buildings left " + w.buildingCount[0] + " (" + (ok ? "site ok" : reason) + ")");
            w.Dispose();
        }
    }
}
