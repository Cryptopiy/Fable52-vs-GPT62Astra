using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Reaction to attacks on the AI's own units, buildings and fields (W-69): the defence group and the nearest
    /// reserve (the forming wave) are sent to the attacked place, the Main Robot is pulled back when it is low on HP,
    /// and production is told what kind of attacker it was (aircraft -> AA, ships -> Bombers / Cruisers / Artillery).
    /// </summary>
    public sealed class AiDefence : AiModule
    {
        readonly EnemyAI ai;
        readonly World world;
        float lastAlert = -1000f, lastAirAlert = -1000f, lastNavalAlert = -1000f, lastRobotAlert = -1000f;
        readonly List<int> one = new List<int>(1);
        public string lastEvent = "";

        public AiDefence(EnemyAI ai)
        {
            this.ai = ai;
            world = ai.world;
            name = "Defence";
            interval = Config.AiDefenceInterval;
        }

        public override void Step()
        {
            float now = world.Time;
            AiMemory mem = ai.memory;
            AiArmy army = ai.army;
            UnitStore u = world.units;
            float2 basePos = world.map.starts[ai.me];

            // The most valuable thing under attack decides where the defenders go.
            int bestIdx = -1; float bestValue = 0f;
            for (int i = 0; i < mem.alerts.Count; i++)
            {
                AiAlert a = mem.alerts[i];
                if (a.attackerClass == (byte)TargetClass.Air) lastAirAlert = now;
                else if (a.attackerClass == (byte)TargetClass.Naval) lastNavalAlert = now;
                if (a.victimIsRobot != 0) lastRobotAlert = now;
                float v = a.value + (a.victimIsBuilding != 0 ? 800f : 0f) + (a.victimIsRobot != 0 ? 3000f : 0f);
                if (v > bestValue) { bestValue = v; bestIdx = i; }
            }
            ai.production.airAttacked = now - lastAirAlert < 45f;
            ai.production.coastHarassed = now - lastNavalAlert < 60f;

            if (bestIdx >= 0)
            {
                lastAlert = now;
                AiAlert a = mem.alerts[bestIdx];
                // Only the home groups answer alarms; attack waves keep their own fights.
                bool nearHome = math.distance(a.pos, basePos) < Config.AiDefenceResponseRadius || a.victimIsBuilding != 0 || a.victimIsRobot != 0;
                if (nearHome)
                {
                    army.Respond(army.defence, a.pos);
                    if (army.forming.units.Count > 0 && math.distance(army.rally, a.pos) < Config.AiDefenceResponseRadius) army.Respond(army.forming, a.pos);
                    if (a.attackerClass == (byte)TargetClass.Naval) army.Respond(army.naval, a.pos);
                    if (a.attackerClass == (byte)TargetClass.Air) army.Respond(army.air, a.pos);
                    lastEvent = "defending at (" + (int)a.pos.x + ", " + (int)a.pos.y + ") against " +
                                (a.attackerClass == 255 ? "unknown" : ((TargetClass)a.attackerClass).ToString()) + " attackers";
                }
            }
            else if (now - lastAlert > 12f)
            {
                army.StandDown(army.defence);
                army.StandDown(army.forming);
                army.StandDown(army.naval);
                army.StandDown(army.air);
            }

            // W-69 / W-71: a hurt commander leaves the fight and goes home; healthy, it just shoots back.
            int robot = world.mainRobot[ai.me];
            if (robot >= 0)
            {
                float hpShare = u.hp[robot] / Config.Def(UnitType.MainRobot).hp;
                bool danger = now - lastRobotAlert < 20f && hpShare < Config.AiRobotRetreatHp;
                if (danger && !ai.robotRetreating)
                {
                    ai.robotRetreating = true;
                    lastEvent = "Main Robot at " + (int)(hpShare * 100f) + " % HP: retreating to base";
                    if (math.distance(u.pos[robot], basePos) > 60f)
                    {
                        one.Clear(); one.Add(robot);
                        world.orders.Move(one, basePos, false);
                    }
                }
                else if (!danger && ai.robotRetreating && now - lastRobotAlert > 25f) ai.robotRetreating = false;
            }
            status = now - lastAlert < 12f ? lastEvent : "no attack on our assets";
        }
    }
}
