using System.Collections.Generic;
using System.Diagnostics;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>One time-sliced part of the enemy AI. Each module runs at its own human-plausible rate (W-73).</summary>
    public abstract class AiModule
    {
        public string name;
        public float interval;          // game seconds between two steps
        public float nextTime;
        public float lastMs, maxMs;     // CPU cost of its steps (W-72)
        public int steps;
        public string status = "";      // one line for the AI debug view (W-76)
        public abstract void Step();
    }

    /// <summary>
    /// Enemy AI of one faction. It plays through exactly the same interfaces as the player (OrderSystem,
    /// BuildingSystem, Economy) and only knows what its own fog-of-war grid shows (AiMemory), so it cannot cheat.
    /// The scheduler runs at most ONE module step per simulation tick; the modules themselves work on groups and
    /// aggregated grids, never per unit against all enemy units (W-72).
    /// </summary>
    public sealed partial class EnemyAI
    {
        public readonly World world;
        public readonly int me, foe;
        public Random rng;                                   // seeded (W-74)
        public readonly List<AiModule> modules = new List<AiModule>();
        public float avgMsPerTick, maxStepMs;
        public string slowestStep = "";                      // which module took maxStepMs, and when (diagnostics, W-72)
        public int totalSteps;

        public EnemyAI(World world, int faction)
        {
            this.world = world;
            me = faction;
            foe = 1 - faction;
            rng = new Random((uint)Config.AiSeed);
            CreateModules();
            // Spread the first steps so the modules never line up on the same tick.
            for (int i = 0; i < modules.Count; i++) modules[i].nextTime = 0.25f + i * 0.17f;
        }

        public void Add(AiModule m) { modules.Add(m); }

        /// <summary>Called once per simulation tick while the AI is enabled.</summary>
        public void Tick()
        {
            float now = world.Time;
            AiModule due = null;
            float worst = 0f;
            for (int i = 0; i < modules.Count; i++)
            {
                float late = now - modules[i].nextTime;
                if (late >= 0f && (due == null || late > worst)) { due = modules[i]; worst = late; }
            }
            float ms = 0f;
            if (due != null)
            {
                long t0 = Stopwatch.GetTimestamp();
                due.Step();
                ms = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
                due.lastMs = ms;
                if (ms > due.maxMs) due.maxMs = ms;
                if (ms > maxStepMs) { maxStepMs = ms; slowestStep = due.name + " at " + (int)now + " s"; }
                due.steps++;
                totalSteps++;
                // Small seeded jitter: decisions do not happen on a perfectly regular beat.
                due.nextTime = now + due.interval * rng.NextFloat(0.9f, 1.1f);
            }
            avgMsPerTick = math.lerp(avgMsPerTick, ms, 0.02f);
        }
    }
}
