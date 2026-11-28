using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Decides what the AI's Main Robot builds next (W-64, W-70, W-71, W-73). It is a stateless priority list that is
    /// re-evaluated every step, so the AI recovers by itself from lost factories or an empty bank.
    /// Buildings are placed through the same CanPlace / Create / Build calls the player uses and paid in full.
    /// </summary>
    public sealed class AiEconomy : AiModule
    {
        readonly EnemyAI ai;
        readonly World world;
        public float2 basePos;
        public UnitType urgentFactory = UnitType.MainRobot;   // MainRobot = none; set by AiProduction when a counter needs a missing factory
        public string urgentReason = "";
        public int reserve;                                   // resources production must not spend (saving for a building)
        public string plan = "";
        Building site;
        float siteProgress, siteProgressTime, siteBestDistance;
        readonly List<float2> badSites = new List<float2>();
        readonly List<float> badSiteUntil = new List<float>();
        float2 shipyardSite;
        bool shipyardSiteKnown;
        float nextShipyardSearch;
        int seaComponent = -1;
        readonly List<int> oneUnit = new List<int>(1);

        public AiEconomy(EnemyAI ai)
        {
            this.ai = ai;
            world = ai.world;
            name = "Economy";
            interval = Config.AiEconomyInterval;
            basePos = world.map.starts[ai.me];
        }

        int Count(UnitType t) { return world.buildings.Count(ai.me, t); }

        public override void Step()
        {
            int me = ai.me;
            UnitStore u = world.units;
            int robot = world.mainRobot[me];
            if (robot < 0) { status = "Main Robot lost"; return; }
            float now = world.Time;
            for (int i = badSites.Count - 1; i >= 0; i--)
                if (badSiteUntil[i] < now) { badSites.RemoveAt(i); badSiteUntil.RemoveAt(i); }

            if (ai.robotRetreating) { reserve = 0; status = "robot retreating to base"; return; }

            // --- a construction is running: watch it
            if (site != null && (!u.IsValid(site.unit, site.gen) || site.complete)) site = null;
            if (site != null)
            {
                // Progress = the building grows, or the robot is still getting closer (far fields are a long walk).
                float away = math.distance(u.pos[robot], site.centre);
                if (site.progress > siteProgress + 0.005f || away < siteBestDistance - Config.AiSiteApproachStep)
                {
                    siteProgress = site.progress; siteProgressTime = now;
                    siteBestDistance = math.min(siteBestDistance, away);
                }
                else if (now - siteProgressTime > Config.AiConstructionStallSeconds)
                {
                    // The robot cannot reach the site: give the money back and try somewhere else.
                    badSites.Add(site.centre); badSiteUntil.Add(now + Config.AiBadSiteSeconds);
                    world.buildings.Cancel(site);
                    site = null;
                    status = "cancelled a stalled construction";
                    return;
                }
                if (u.order[robot] != (byte)OrderType.Build || u.orderUnit[robot] != site.unit) world.orders.Build(robot, site);
                reserve = 0;
                status = "building " + Config.Def(site.type).name + " " + (int)(site.progress * 100f) + " %";
                return;
            }

            // --- resume any unfinished site of ours (e.g. after a retreat)
            for (int i = 0; i < world.buildings.list.Count; i++)
            {
                Building b = world.buildings.list[i];
                if (b.faction != me || b.complete) continue;
                Begin(robot, b);
                status = "resuming " + Config.Def(b.type).name;
                return;
            }

            // --- choose the next building
            UnitType want; string why; int fieldIndex;
            Decide(out want, out why, out fieldIndex);
            if (want == UnitType.MainRobot)
            {
                reserve = 0;
                plan = "nothing to build";
                status = plan;
                // W-71: an idle commander waits at home, not somewhere in the field.
                if (u.order[robot] == (byte)OrderType.None && math.distance(u.pos[robot], basePos) > 80f)
                {
                    oneUnit.Clear(); oneUnit.Add(robot);
                    world.orders.Move(oneUnit, basePos, false);
                }
                return;
            }

            UnitDef def = Config.Def(want);
            plan = def.name + " (" + why + ")";
            if (world.economy.bank[me] < def.cost)
            {
                // W-73: out of money -> wait; production leaves the reserve alone until the building is paid.
                reserve = def.cost;
                status = "saving for " + plan;
                return;
            }
            Footprint fp;
            if (!FindSite(want, fieldIndex, out fp)) { reserve = 0; status = "no site for " + plan; return; }
            if (!world.economy.TrySpend(me, def.cost)) return;
            Building nb = world.buildings.Create(want, me, fp, false);
            if (nb == null) { world.economy.Refund(me, def.cost); return; }
            Begin(robot, nb);
            reserve = 0;
            if (want == urgentFactory) urgentFactory = UnitType.MainRobot;
            status = "started " + plan;
            Log.Info("[AI] builds " + def.name + ": " + why);
        }

        void Begin(int robot, Building b)
        {
            site = b;
            siteProgress = b.progress;
            siteProgressTime = world.Time;
            siteBestDistance = math.distance(world.units.pos[robot], b.centre);
            world.orders.Build(robot, b);
        }

        void Decide(out UnitType want, out string why, out int fieldIndex)
        {
            int me = ai.me;
            Economy e = world.economy;
            fieldIndex = -1;
            int gf = Count(UnitType.GroundFactory), af = Count(UnitType.AirFactory), sy = Count(UnitType.Shipyard), st = Count(UnitType.Storage);
            float income = e.incomePerSecond[me];

            if (gf == 0) { want = UnitType.GroundFactory; why = "no ground factory"; return; }
            if (urgentFactory != UnitType.MainRobot && Count(urgentFactory) == 0 && (urgentFactory != UnitType.Shipyard || HaveShipyardSite()))
            { want = urgentFactory; why = urgentReason; return; }

            // W-65: an Air Factory early (the Air Recon comes from it), as soon as the first Extractors pay for it.
            if (af == 0 && income >= Config.AiAirFactoryIncome) { want = UnitType.AirFactory; why = "income " + income.ToString("F0") + "/s allows air power and an Air Recon"; return; }
            // W-70: a navy when enemy ships were seen or the economy is good enough (and a shore site exists).
            if (sy == 0 && (ai.memory.threatNaval > 0f || income >= Config.AiShipyardIncome) && HaveShipyardSite())
            { want = UnitType.Shipyard; why = ai.memory.threatNaval > 0f ? "enemy ships seen" : "income " + income.ToString("F0") + "/s allows a navy"; return; }

            // Extractors: nearest owned field first. The commander walks to fields next to the base alone, to fields
            // on our side of the map with its escort, and to far fields only when the army already holds them (W-71).
            float best = float.MaxValue;
            float2 enemyStart = world.map.starts[ai.foe];
            bool escorted = ai.army.defence.units.Count >= Config.AiEscortMinUnits;
            for (int i = 0; i < world.fields.all.Length; i++)
            {
                FieldSystem.Field f = world.fields.all[i];
                if (f.knownOwner[me] != me || f.owner != me || world.fields.HasLiveExtractor(f)) continue;
                if (IsBadSite(f.pos)) continue;
                float d = math.distance(f.pos, basePos);
                bool quiet = ai.memory.DangerAround(f.pos, Config.AiFieldDangerRadius) < Config.AiFieldDangerLimit;
                bool ourSide = d < math.distance(f.pos, enemyStart) * Config.AiOwnSideFactor;
                bool secured = ai.memory.OwnAround(f.pos, Config.AiSecuredFieldRadius) >= Config.AiSecuredFieldOwnValue;
                bool safe = d <= Config.AiSafeFieldRadius || (quiet && ((ourSide && escorted) || secured));
                if (safe && d < best) { best = d; fieldIndex = i; }
            }
            if (fieldIndex >= 0) { want = UnitType.Extractor; why = "captured field " + (int)best + " m from base"; return; }

            if (e.bank[me] >= Config.AiStorageAtFill * e.capacity[me] && st < Config.AiMaxStorages)
            { want = UnitType.Storage; why = "bank at " + (int)(100f * e.bank[me] / e.capacity[me]) + " % of capacity"; return; }

            if (gf < 3 && income >= Config.AiSecondFactoryIncome * gf && e.bank[me] > 1500f)
            { want = UnitType.GroundFactory; why = "income " + income.ToString("F0") + "/s exceeds what " + gf + " factory can spend"; return; }

            want = UnitType.MainRobot; why = "";
        }

        bool IsBadSite(float2 p)
        {
            for (int i = 0; i < badSites.Count; i++) if (math.distancesq(badSites[i], p) < 30f * 30f) return true;
            return false;
        }

        bool FindSite(UnitType type, int fieldIndex, out Footprint fp)
        {
            string reason;
            if (type == UnitType.Extractor)
                return world.buildings.CanPlace(type, ai.me, world.fields.all[fieldIndex].pos, true, out fp, out reason);
            if (type == UnitType.Shipyard)
            {
                fp = default;
                return HaveShipyardSite() && world.buildings.CanPlace(type, ai.me, shipyardSite, true, out fp, out reason);
            }
            // Rings around the base, seeded start angle; keep lanes between buildings for the army.
            float myRadius = Config.Def(type).radius;
            float start = ai.rng.NextFloat(0f, math.PI * 2f);
            for (float ring = 75f; ring <= Config.AiBaseRadius; ring += 37f)
            {
                int n = (int)(ring / 14f);
                for (int k = 0; k < n; k++)
                {
                    float a = start + k * (math.PI * 2f / n);
                    float2 p = basePos + new float2(math.cos(a), math.sin(a)) * ring;
                    if (!world.map.InMap(p) || IsBadSite(p)) continue;
                    if (!world.buildings.CanPlace(type, ai.me, p, true, out fp, out reason)) continue;
                    bool crowded = false;
                    for (int i = 0; i < world.buildings.list.Count && !crowded; i++)
                    {
                        Building b = world.buildings.list[i];
                        if (math.distance(b.centre, fp.centre) < Config.Def(b.type).radius + myRadius + 16f) crowded = true;
                    }
                    if (!crowded) return true;
                }
            }
            fp = default;
            return false;
        }

        /// <summary>Looks (rarely) for a shore site near the base whose exit lies in the biggest body of water.</summary>
        bool HaveShipyardSite()
        {
            float now = world.Time;
            if (shipyardSiteKnown && !IsBadSite(shipyardSite)) return true;
            if (now < nextShipyardSearch) return false;
            nextShipyardSearch = now + 30f;
            shipyardSiteKnown = false;

            MapData map = world.map;
            NavLayer naval = world.nav.naval;
            if (seaComponent < 0)
            {
                seaComponent = 0;
                for (int c = 1; c < naval.compSize.Length; c++)
                    if (seaComponent == 0 || naval.compSize[c] > naval.compSize[seaComponent]) seaComponent = c;
            }
            int N = map.navRes;
            int bx = map.CellX(basePos.x), bz = map.CellZ(basePos.y);
            int reach = (int)(1100f * map.invCell);
            float best = float.MaxValue;
            Footprint fp; string reason;
            for (int z = math.max(4, bz - reach); z <= math.min(N - 5, bz + reach); z += 3)
                for (int x = math.max(4, bx - reach); x <= math.min(N - 5, bx + reach); x += 3)
                {
                    byte cd = map.coastDist[z * N + x];
                    if (cd < 1 || cd > 3) continue;
                    float2 p = map.CellCenter(x, z);
                    float d = math.distance(p, basePos);
                    if (d >= best || d < 90f || IsBadSite(p)) continue;
                    if (!world.buildings.CanPlace(UnitType.Shipyard, ai.me, p, true, out fp, out reason)) continue;
                    if (naval.ComponentOfCell(map.CellAt(fp.exit)) != seaComponent) continue;
                    best = d; shipyardSite = p; shipyardSiteKnown = true;
                }
            return shipyardSiteKnown;
        }
    }
}
