using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Shared state of one self-test run (W-93 .. W-95). The tests create real World instances and drive the real
    /// simulation by ticks; nothing of the game logic is copied into the tests.
    /// </summary>
    public sealed class TestContext
    {
        public int passed, failed;
        public readonly List<string> lines = new List<string>();
        public string filter;
        public bool realFrames;            // true in the player (one enumerator step = one rendered frame)
        public float frameDelta = 1f / 60f; // real seconds of the last step, set by the runner
        MapData map5, map10;
        public readonly List<int> list = new List<int>(256);

        public void Report(string id, bool ok, string details)
        {
            if (ok) passed++; else failed++;
            string line = "[SELFTEST] " + (ok ? "PASS " : "FAIL ") + id + " : " + details;
            lines.Add(line);
            Log.Info(line);
        }

        public MapData Map5 { get { if (map5 == null) map5 = MapGenerator.GenerateNow(Config.Map5, Config.Map5.seed); return map5; } }
        public MapData Map10 { get { if (map10 == null) map10 = MapGenerator.GenerateNow(Config.Map10, Config.Map10.seed); return map10; } }

        /// <summary>A fresh match on a shared map. Victory is off and paths are synchronous so runs are deterministic.</summary>
        public World NewWorld(MapData map, bool aiOn)
        {
            var w = new World(map, aiOn, false);
            w.victoryEnabled = false;
            w.syncPaths = true;
            return w;
        }

        /// <summary>A world with no units at all (the two Main Robots are removed) for isolated experiments.</summary>
        public World EmptyWorld(MapData map)
        {
            World w = NewWorld(map, false);
            w.ClearUnits(3, true, false);
            return w;
        }

        public static void Step(World w, int ticks)
        {
            for (int i = 0; i < ticks; i++) { w.BeginFrame(); w.Tick(); }
        }

        public static void StepSeconds(World w, float seconds) { Step(w, (int)math.ceil(seconds / Config.SimDt)); }

        /// <summary>Spawns `count` units in a compact blob around a point, using the same slot finder as the spawn tool.</summary>
        public static void SpawnBlob(World w, UnitType type, int faction, float2 centre, int count, List<int> into, float yaw = 0f)
        {
            UnitDef d = Config.Def(type);
            var slots = new List<float2>();
            if (d.move == MoveClass.Air) SlotFinder.FindAir(w.map, centre, count, 26f, slots);
            else
            {
                int layer = d.move == MoveClass.Naval ? NavSystem.Naval : NavSystem.Ground;
                int cell = w.nav.NearestPassableCell(layer, centre, 0);
                w.nav.slots.Find(layer, cell, centre, count, d.radius * Config.SlotSpacingFactor, slots);
            }
            for (int i = 0; i < slots.Count && i < count; i++)
            {
                int u = w.SpawnUnit(type, faction, slots[i], yaw);
                if (u >= 0 && into != null) into.Add(u);
            }
        }

        public static float TotalHp(World w, int faction)
        {
            float sum = 0f;
            UnitStore u = w.units;
            for (int i = 0; i < u.highWater; i++)
                if (u.alive[i] != 0 && u.faction[i] == faction) sum += math.max(0f, u.hp[i]);
            return sum;
        }

        public void Dispose()
        {
            if (map5 != null) { map5.Dispose(); map5 = null; }
            if (map10 != null) { map10.Dispose(); map10 = null; }
        }
    }
}
