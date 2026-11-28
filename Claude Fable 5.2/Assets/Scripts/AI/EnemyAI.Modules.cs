using System.Collections.Generic;
using System.Text;

namespace WarStrategy
{
    public sealed partial class EnemyAI
    {
        public AiMemory memory;
        public AiEconomy economy;
        public AiProduction production;
        public AiScouting scouting;
        public AiArmy army;
        public AiDefence defence;
        public bool robotRetreating;
        readonly List<int> stopList = new List<int>();
        readonly StringBuilder debug = new StringBuilder(2048);

        void CreateModules()
        {
            memory = new AiMemory(this);
            economy = new AiEconomy(this);
            production = new AiProduction(this);
            army = new AiArmy(this);
            scouting = new AiScouting(this);
            defence = new AiDefence(this);
            Add(memory); Add(economy); Add(production); Add(scouting); Add(army); Add(defence);
        }

        /// <summary>
        /// W-58: switching the AI off means no decisions at all. Pending production is taken back (with refund) and
        /// every unit is told to stop, so no earlier order keeps capturing or attacking; units then only defend
        /// themselves with the default auto-acquire behaviour.
        /// </summary>
        public void OnDisabled()
        {
            UnitStore u = world.units;
            for (int i = 0; i < world.buildings.list.Count; i++)
            {
                Building b = world.buildings.list[i];
                if (b.faction == me) world.buildings.ClearQueue(b);
            }
            stopList.Clear();
            for (int i = 0; i < u.highWater; i++)
                if (u.alive[i] != 0 && u.faction[i] == me && !Types.IsBuilding(u.type[i])) stopList.Add(i);
            world.orders.Stop(stopList);
            economy.reserve = 0;
            // Groups forget their orders so everything is re-issued when the AI is switched on again.
            for (int g = 0; g < army.groups.Count; g++) { army.groups[g].orderTime = -1000f; army.groups[g].ward = -1; }
        }

        public void Dispose()
        {
            memory.Dispose();
        }

        /// <summary>Text of the AI debug view (W-76): plan per subsystem, known enemy army, threats, production, groups, economy.</summary>
        public string DebugText()
        {
            StringBuilder s = debug;
            s.Length = 0;
            Economy e = world.economy;
            s.Append("ENEMY AI (").Append(Config.AiDifficultyName).Append(")  ").Append(world.aiEnabled ? "ON" : "OFF")
             .Append("   t=").Append((int)world.Time).Append(" s   cpu avg ").Append(avgMsPerTick.ToString("F3")).Append(" ms/tick, worst step ")
             .Append(maxStepMs.ToString("F2")).Append(" ms\n");
            s.Append("Resources ").Append((int)e.bank[me]).Append(" / ").Append(e.capacity[me]).Append("   income +").Append(e.incomePerSecond[me].ToString("F1"))
             .Append("/s   extractors ").Append(e.extractors[me]).Append("   fields ").Append(world.fields.OwnedBy(me)).Append('\n');
            for (int i = 0; i < modules.Count; i++)
                s.Append("  ").Append(modules[i].name).Append(": ").Append(modules[i].status).Append('\n');
            s.Append("Build plan: ").Append(economy.plan).Append('\n');
            s.Append("Production target: ").Append(production.target).Append(production.urgentMode ? "  [URGENT]" : "").Append('\n');
            s.Append("Reason: ").Append(production.reason).Append('\n');

            s.Append("Known enemy army (seen now / remembered):");
            bool any = false;
            for (int t = 0; t < Types.Count; t++)
            {
                if (memory.known[t] < 0.5f && memory.seen[t] == 0) continue;
                s.Append(any ? ", " : " ").Append(Config.Units[t].name).Append(' ').Append(memory.seen[t]).Append('/').Append((int)(memory.known[t] + 0.5f));
                any = true;
            }
            if (!any) s.Append(" nothing seen yet");
            s.Append('\n');
            s.Append("Threat estimate: ground ").Append((int)memory.threatGround).Append("  air ").Append((int)memory.threatAir)
             .Append("  naval ").Append((int)memory.threatNaval).Append("   own army value ").Append((int)memory.ownArmyValue).Append('\n');
            s.Append("Groups (").Append(army.groups.Count).Append("):\n");
            int shown = 0;
            for (int g = 0; g < army.groups.Count && shown < 12; g++)
            {
                AiGroup grp = army.groups[g];
                if (grp.units.Count == 0) continue;
                s.Append("  ").Append(grp.role).Append(" x").Append(grp.units.Count).Append(" [").Append(grp.state).Append("] ").Append(grp.targetName).Append('\n');
                shown++;
            }
            return s.ToString();
        }
    }
}
