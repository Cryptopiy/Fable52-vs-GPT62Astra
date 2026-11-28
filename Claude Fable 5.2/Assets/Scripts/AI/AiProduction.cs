using System.Text;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Chooses what the AI's factories produce (W-66, W-70). The wanted army is a balanced baseline plus counters to
    /// the remembered enemy composition (AiMemory.known); the type with the biggest shortfall is queued next.
    /// When one enemy unit kind dominates, production switches urgently: queues are refilled with its counters and,
    /// if the counter needs a factory the AI does not have, AiEconomy is told to build it first.
    /// </summary>
    public sealed class AiProduction : AiModule
    {
        readonly EnemyAI ai;
        readonly World world;
        public readonly float[] need = new float[Types.UnitCount];        // value still missing per type
        public readonly float[] demand = new float[Types.UnitCount];      // counter demand per type
        readonly float[] ownValue = new float[Types.UnitCount];
        readonly bool[] urgent = new bool[Types.UnitCount];
        public string target = "";             // current production target (debug view)
        public string reason = "";             // why (debug view, W-66: "seen 100 Bomber -> need AA")
        public bool urgentMode;
        public bool coastHarassed;             // set by AiDefence: ships are attacking our shore
        public bool airAttacked;               // set by AiDefence: aircraft are attacking us
        readonly StringBuilder sb = new StringBuilder(256);

        public AiProduction(EnemyAI ai)
        {
            this.ai = ai;
            world = ai.world;
            name = "Production";
            interval = Config.AiProductionInterval;
        }

        static UnitType FactoryOf(UnitType t)
        {
            if (t >= UnitType.Cruiser) return UnitType.Shipyard;
            if (t >= UnitType.Fighter) return UnitType.AirFactory;
            return UnitType.GroundFactory;
        }

        /// <summary>Own units of a type: alive plus everything already queued in the factories.</summary>
        void CountOwn()
        {
            for (int t = 0; t < Types.UnitCount; t++) ownValue[t] = ai.memory.own[t] * Config.Units[t].cost;
            for (int i = 0; i < world.buildings.list.Count; i++)
            {
                Building b = world.buildings.list[i];
                if (b.faction != ai.me) continue;
                for (int k = 0; k < b.queue.Count; k++) ownValue[(int)b.queue[k]] += Config.Def(b.queue[k]).cost;
            }
        }

        public int QueuedOrAlive(UnitType t)
        {
            int n = world.typeCount[ai.me, (int)t];
            for (int i = 0; i < world.buildings.list.Count; i++)
            {
                Building b = world.buildings.list[i];
                if (b.faction != ai.me) continue;
                for (int k = 0; k < b.queue.Count; k++) if (b.queue[k] == t) n++;
            }
            return n;
        }

        public override void Step()
        {
            int me = ai.me;
            AiMemory mem = ai.memory;
            CountOwn();
            bool haveAir = world.buildings.CountComplete(me, UnitType.AirFactory) > 0;
            bool haveYard = world.buildings.CountComplete(me, UnitType.Shipyard) > 0;

            // ---- counter demand from what was seen (W-66)
            for (int t = 0; t < Types.UnitCount; t++) { demand[t] = 0f; urgent[t] = false; }
            UnitType worstType = UnitType.MainRobot; float worstValue = 0f;
            for (int k = 0; k < Config.AiCounters.Length; k++)
            {
                Config.AiCounter c = Config.AiCounters[k];
                float seenValue = mem.known[(int)c.against] * math.max(Config.Def(c.against).cost, Config.AiCounterMinUnitValue);
                if (seenValue <= 0f) continue;
                demand[(int)c.with] += seenValue * c.weight * Config.AiCounterWeight;
                if (c.against != UnitType.MainRobot && seenValue > worstValue) { worstValue = seenValue; worstType = c.against; }
            }
            if (coastHarassed)
            {
                // W-66 / W-69: ships shelling the shore -> Bombers and Artillery hit them, Cruisers and Destroyers hold the coast.
                demand[(int)UnitType.Bomber] += Config.AiCoastBomberDemand; demand[(int)UnitType.Artillery] += Config.AiCoastArtilleryDemand;
                demand[(int)UnitType.Cruiser] += Config.AiCoastShipDemand; demand[(int)UnitType.Destroyer] += Config.AiCoastShipDemand;
            }
            float enemyAir = mem.known[(int)UnitType.Bomber] + mem.known[(int)UnitType.Fighter] + mem.known[(int)UnitType.AirRecon];
            int ownAA = QueuedOrAlive(UnitType.MobileAA) + QueuedOrAlive(UnitType.Fighter);
            if ((enemyAir >= 1f || airAttacked) && ownAA == 0) demand[(int)UnitType.MobileAA] += Config.AiNoAaDemand;      // enemy air but no AA: priority AA
            // Bombers are only worth it with cover once the enemy has shown Fighters or AA (W-70).
            float enemyAntiAir = mem.known[(int)UnitType.Fighter] + mem.known[(int)UnitType.MobileAA] + mem.known[(int)UnitType.Cruiser];
            bool bombersNeedCover = enemyAntiAir >= 2f && QueuedOrAlive(UnitType.Fighter) < math.max(2f, mem.known[(int)UnitType.Fighter]);

            // ---- wanted value per type = baseline share of the army budget + counter demand
            float budget = math.max(Config.AiMinArmyBudget, mem.ownArmyValue * Config.AiArmyBudgetGrowth + Config.AiArmyBudgetExtra);
            float top = 0f; int topType = -1;
            for (int t = 1; t < Types.UnitCount; t++)
            {
                float baseShare = Config.AiBaseline[t];
                if (t == (int)UnitType.Bomber && bombersNeedCover) { baseShare *= Config.AiBomberShareWithoutCover; demand[t] *= Config.AiBomberDemandWithoutCover; demand[(int)UnitType.Fighter] += Config.AiEscortFighterDemand; }
                if ((UnitType)t >= UnitType.Cruiser && haveYard) baseShare = t == (int)UnitType.Destroyer ? Config.AiNavyShareDestroyer : (t == (int)UnitType.Cruiser ? Config.AiNavyShareCruiser : Config.AiNavyShareBattleship);
                need[t] = baseShare * budget + demand[t] - ownValue[t];
                if (need[t] > top) { top = need[t]; topType = t; }
            }
            // Scouts first (W-65): eyes before anything else.
            if (QueuedOrAlive(UnitType.Scout) < Config.AiScoutsEarly) need[(int)UnitType.Scout] += 100000f;
            if (haveAir && QueuedOrAlive(UnitType.AirRecon) < 1) need[(int)UnitType.AirRecon] += 50000f;

            // ---- urgent switch: one enemy kind is massed and our counters are far behind
            urgentMode = false;
            reason = mem.KnownUnitsTotal() < 0.5f ? "nothing seen yet -> balanced army with scouts" : "balanced army + counters";
            if (worstType != UnitType.MainRobot && worstValue >= Config.AiUrgentThreatValue)
            {
                float counterOwn = 0f, counterWant = 0f;
                for (int k = 0; k < Config.AiCounters.Length; k++)
                {
                    if (Config.AiCounters[k].against != worstType) continue;
                    counterOwn += ownValue[(int)Config.AiCounters[k].with];
                    counterWant += worstValue * Config.AiCounters[k].weight;
                }
                if (counterOwn < counterWant * 0.6f)
                {
                    urgentMode = true;
                    sb.Length = 0;
                    sb.Append("seen ").Append((int)math.round(mem.known[(int)worstType])).Append(' ').Append(Config.Def(worstType).name).Append(" -> need ");
                    bool first = true;
                    UnitType missingFactory = UnitType.MainRobot; float missingWeight = 0f; bool anyBuildable = false;
                    for (int k = 0; k < Config.AiCounters.Length; k++)
                    {
                        if (Config.AiCounters[k].against != worstType) continue;
                        UnitType w = Config.AiCounters[k].with;
                        urgent[(int)w] = true;
                        if (!first) sb.Append(" / ");
                        sb.Append(Config.Def(w).name);
                        first = false;
                        UnitType fac = FactoryOf(w);
                        if (world.buildings.CountComplete(me, fac) > 0) anyBuildable = true;
                        else if (Config.AiCounters[k].weight > missingWeight) { missingWeight = Config.AiCounters[k].weight; missingFactory = fac; }
                    }
                    reason = sb.ToString();
                    // The counter needs a factory we do not have: the economy builds it before anything else.
                    if (missingFactory != UnitType.MainRobot && (!anyBuildable || missingWeight >= 0.4f))
                    {
                        ai.economy.urgentFactory = missingFactory;
                        ai.economy.urgentReason = reason;
                    }
                }
            }
            else if (enemyAir >= Config.AiAirUrgentCount && ownAA == 0)
            {
                urgentMode = true;
                urgent[(int)UnitType.MobileAA] = true; urgent[(int)UnitType.Fighter] = true;
                reason = "enemy aircraft seen and no AA of our own -> priority Mobile AA";
            }
            if (!haveAir && (need[(int)UnitType.Fighter] > 1500f || need[(int)UnitType.Bomber] > 2500f) && ai.economy.urgentFactory == UnitType.MainRobot && urgentMode)
            { ai.economy.urgentFactory = UnitType.AirFactory; ai.economy.urgentReason = reason; }

            FillQueues(me);
            target = topType >= 0 ? Config.Units[topType].name : "-";
            status = (urgentMode ? "URGENT " : "") + "target " + target + " | " + reason;
        }

        void FillQueues(int me)
        {
            Economy e = world.economy;
            for (int i = 0; i < world.buildings.list.Count; i++)
            {
                Building b = world.buildings.list[i];
                if (b.faction != me || !b.complete || !b.IsFactory) continue;
                UnitType[] products = Config.ProductsOf(b.type);

                if (urgentMode)
                {
                    // Drop waiting items that are not counters (the running item keeps going), then fill with counters.
                    bool makesCounter = false;
                    for (int p = 0; p < products.Length; p++) if (urgent[(int)products[p]]) makesCounter = true;
                    if (makesCounter)
                    {
                        for (int k = b.queue.Count - 1; k >= 1; k--)
                            if (!urgent[(int)b.queue[k]]) world.buildings.CancelItem(b, k);
                        if (b.queue.Count > 0 && !urgent[(int)b.queue[0]] && b.prodProgress < 0.5f) world.buildings.CancelItem(b, 0);
                        for (int guard = 0; b.queue.Count < Config.AiUrgentQueueDepth && guard < 20; guard++)
                        {
                            int pick = BestOf(products, true);
                            if (pick < 0) break;
                            world.buildings.Enqueue(b, (UnitType)pick);
                            need[pick] -= Config.Units[pick].cost;
                        }
                        continue;
                    }
                }

                // Normal operation: a short queue, and never dip into what the economy is saving for a building.
                if (ai.economy.reserve > 0 && b.queue.Count > 0 && !b.prodPaid && b.queue[0] != UnitType.Scout &&
                    e.bank[me] < Config.Def(b.queue[0]).cost + ai.economy.reserve)
                    world.buildings.CancelItem(b, 0);       // unpaid item would eat the savings: take it back
                for (int guard = 0; b.queue.Count < Config.AiQueueDepth && guard < 8; guard++)
                {
                    int pick = BestOf(products, false);
                    if (pick < 0) break;
                    int cost = Config.Units[pick].cost;
                    if (b.queue.Count > 0 && e.bank[me] < cost + ai.economy.reserve) break;
                    if (b.queue.Count == 0 && ai.economy.reserve > 0 && e.bank[me] < cost + ai.economy.reserve && pick != (int)UnitType.Scout) break;
                    world.buildings.Enqueue(b, (UnitType)pick);
                    need[pick] -= cost;
                }
            }
        }

        int BestOf(UnitType[] products, bool urgentOnly)
        {
            int best = -1; float bestNeed = 0f;
            for (int p = 0; p < products.Length; p++)
            {
                int t = (int)products[p];
                if (urgentOnly && !urgent[t]) continue;
                float n = urgentOnly ? need[t] + 1e6f : need[t];
                if (n > bestNeed) { bestNeed = n; best = t; }
            }
            return best;
        }

        /// <summary>The counter table as text for README / debug.</summary>
        public static string CounterTableText()
        {
            var s = new StringBuilder();
            UnitType last = UnitType.MainRobot; bool any = false;
            for (int k = 0; k < Config.AiCounters.Length; k++)
            {
                if (!any || Config.AiCounters[k].against != last)
                {
                    if (any) s.Append('\n');
                    s.Append(Config.Def(Config.AiCounters[k].against).name).Append(" -> ");
                    last = Config.AiCounters[k].against; any = true;
                }
                else s.Append(", ");
                s.Append(Config.Def(Config.AiCounters[k].with).name).Append(' ').Append((int)(Config.AiCounters[k].weight * 100f)).Append('%');
            }
            return s.ToString();
        }
    }
}
