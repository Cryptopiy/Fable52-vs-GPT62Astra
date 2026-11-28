using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>Self-tests, part 5: the enemy AI (W-64 .. W-79).</summary>
    public static partial class SelfTests
    {
        static int QueuedOrAlive(World w, int faction, UnitType t)
        {
            int n = w.typeCount[faction, (int)t];
            for (int i = 0; i < w.buildings.list.Count; i++)
            {
                Building b = w.buildings.list[i];
                if (b.faction != faction) continue;
                for (int k = 0; k < b.queue.Count; k++) if (b.queue[k] == t) n++;
            }
            return n;
        }

        /// <summary>Runs the match until the AI has a finished Ground Factory. Returns the game time, or -1.</summary>
        static float WaitForFactory(World w, float limitSeconds)
        {
            int limit = (int)(limitSeconds / Config.SimDt);
            for (int t = 0; t < limit; t++)
            {
                TestContext.Step(w, 1);
                if (w.buildings.CountComplete(Types.Enemy, UnitType.GroundFactory) > 0) return w.Time;
            }
            return -1f;
        }

        public static IEnumerator AiFogHonesty(TestContext c)
        {
            yield return null;
            World w = c.NewWorld(c.Map5, true);
            w.playerPassive = true;
            MapData m = c.Map5;
            var mine = new List<int>();
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Player, m.starts[0] + new float2(60f, 0f), 20, mine);
            TestContext.StepSeconds(w, 20f);
            AiMemory mem = w.ai.memory;
            bool blind = mem.known[(int)UnitType.Tank] == 0f && mem.seen[(int)UnitType.Tank] == 0 && !mem.robotKnown && mem.buildings.Count == 0;
            // "Reveal map" is a display toggle for the player: the AI must learn nothing from it
            w.fog.revealPlayer = true;
            TestContext.StepSeconds(w, 10f);
            bool blindAfterReveal = mem.known[(int)UnitType.Tank] == 0f && !mem.robotKnown;
            w.fog.revealPlayer = false;
            // five tanks drive into what the AI can actually see
            float2 aiBase = m.starts[1];
            var shown = new List<int>();
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Player, aiBase + math.normalize(m.Center - aiBase) * 150f, 5, shown);
            TestContext.StepSeconds(w, 4f);
            float knownNow = mem.known[(int)UnitType.Tank];
            foreach (int i in shown) w.KillUnit(i, false);
            TestContext.StepSeconds(w, Config.AiMemoryHalfLife * 2f);
            float knownLater = mem.known[(int)UnitType.Tank];
            c.Report("the AI knows only what its own vision shows (W-65, W-78)", blind && blindAfterReveal && knownNow >= 5f && knownNow < 6f && knownLater < knownNow * 0.4f,
                "20 hidden player tanks: known " + (blind ? "0" : "LEAK") + "; after Reveal map: " + (blindAfterReveal ? "0" : "LEAK") + "; 5 tanks inside its vision: known " +
                knownNow.ToString("F1") + " (the other 20 stay unknown); " + (Config.AiMemoryHalfLife * 2f) + " s later the memory decayed to " + knownLater.ToString("F1"));
            w.Dispose();
        }

        public static IEnumerator AiAdaptation(TestContext c)
        {
            MapData m = c.Map5;
            float2 aiBase = m.starts[1];
            float2 front = math.normalize(m.Center - aiBase);
            for (int test = 0; test < 3; test++)
            {
                yield return null;
                World w = c.NewWorld(m, true);
                // The spawned units only show themselves: they must not wipe out the base before the AI can answer.
                w.playerPassive = true;
                float factoryAt = WaitForFactory(w, 300f);
                w.economy.Grant(Types.Enemy, Config.TestPanelResources);
                string label; int count = 0; float reacted = -1f; string detail = "";
                float t0 = w.Time;
                if (test == 0)
                {
                    label = "100 Bombers -> AA / Fighters";
                    TestContext.SpawnBlob(w, UnitType.Bomber, Types.Player, aiBase + front * 170f, 100, null);
                    for (int t = 0; t < 20 * 90 && reacted < 0f; t++)
                    {
                        TestContext.Step(w, 1);
                        count = QueuedOrAlive(w, Types.Enemy, UnitType.MobileAA) + QueuedOrAlive(w, Types.Enemy, UnitType.Fighter);
                        if (count >= 10) reacted = w.Time - t0;
                    }
                    detail = "Mobile AA " + QueuedOrAlive(w, Types.Enemy, UnitType.MobileAA) + " + Fighter " + QueuedOrAlive(w, Types.Enemy, UnitType.Fighter);
                }
                else if (test == 1)
                {
                    label = "80 Tanks -> Infantry Robots";
                    TestContext.SpawnBlob(w, UnitType.Tank, Types.Player, aiBase + front * 200f, 80, null);
                    int baseline = QueuedOrAlive(w, Types.Enemy, UnitType.Infantry);
                    for (int t = 0; t < 20 * 90 && reacted < 0f; t++)
                    {
                        TestContext.Step(w, 1);
                        count = QueuedOrAlive(w, Types.Enemy, UnitType.Infantry);
                        if (count >= 10) reacted = w.Time - t0;
                    }
                    detail = "Infantry Robots " + count + " (before: " + baseline + ")";
                }
                else
                {
                    label = "60 Battleships -> Bombers / Destroyers";
                    float2 water, landNear, landFar;
                    bool shore = FindShore(w, aiBase, out water, out landNear, out landFar);
                    float2 sea = water + math.normalize(water - landNear) * 120f;
                    TestContext.SpawnBlob(w, UnitType.Battleship, Types.Player, sea, 60, null);
                    // make sure the AI actually sees them: its base may be out of sight of the water
                    bool seen = false;
                    for (int t = 0; t < 20 * 90 && reacted < 0f; t++)
                    {
                        TestContext.Step(w, 1);
                        if (!seen && w.ai.memory.known[(int)UnitType.Battleship] > 0f) { seen = true; t0 = w.Time; t = 0; }
                        count = QueuedOrAlive(w, Types.Enemy, UnitType.Bomber) + QueuedOrAlive(w, Types.Enemy, UnitType.Destroyer);
                        if (seen && count >= 10) reacted = w.Time - t0;
                    }
                    detail = "Bomber " + QueuedOrAlive(w, Types.Enemy, UnitType.Bomber) + " + Destroyer " + QueuedOrAlive(w, Types.Enemy, UnitType.Destroyer) +
                             ", Air Factory " + w.buildings.Count(Types.Enemy, UnitType.AirFactory) + ", Shipyard " + w.buildings.Count(Types.Enemy, UnitType.Shipyard) +
                             ", ships seen by the AI: " + seen + (shore ? "" : " (no shore found)");
                }
                c.Report("AI adaptation " + (test + 1) + ": " + label + " (W-66, W-79)", reacted >= 0f && reacted <= 90f && factoryAt > 0f,
                    (reacted >= 0f ? "reacted after " + reacted.ToString("F1") + " s of game time" : "NO reaction within 90 s") + ": " + detail +
                    " queued or built (need >= 10); AI reason: \"" + w.ai.production.reason + "\"; factory ready at " + factoryAt.ToString("F0") + " s");
                w.Dispose();
            }
        }

        public static IEnumerator AiOpening(TestContext c)
        {
            yield return null;
            World w = c.NewWorld(c.Map5, true);
            float factoryAt = -1f, scoutAt = -1f, extractorAt = -1f, captureAt = -1f;
            for (int t = 0; t < 20 * 240; t++)
            {
                TestContext.Step(w, 1);
                if (factoryAt < 0f && w.buildings.CountComplete(Types.Enemy, UnitType.GroundFactory) > 0) factoryAt = w.Time;
                if (scoutAt < 0f && w.typeCount[Types.Enemy, (int)UnitType.Scout] > 0) scoutAt = w.Time;
                if (captureAt < 0f && w.fields.OwnedBy(Types.Enemy) > 0) captureAt = w.Time;
                if (extractorAt < 0f && w.buildings.CountComplete(Types.Enemy, UnitType.Extractor) > 0) extractorAt = w.Time;
                if (t % 1200 == 1199) yield return null;
            }
            c.Report("AI opening: factory, scouts, first Extractor within 4 minutes (W-64, W-65, W-75)", factoryAt > 0f && scoutAt > 0f && extractorAt > 0f && extractorAt <= 240f,
                "Ground Factory at " + factoryAt.ToString("F0") + " s, first Scout at " + scoutAt.ToString("F0") + " s, first field captured at " + captureAt.ToString("F0") +
                " s, first Extractor at " + extractorAt.ToString("F0") + " s (limit 240 s); income now " + w.economy.incomePerSecond[1].ToString("F1") + "/s");
            w.Dispose();
        }

        public static IEnumerator AiPerformance(TestContext c)
        {
            yield return null;
            MapData m = c.Map5;
            World w = c.NewWorld(m, true);
            w.playerPassive = true;
            float2 aiBase = m.starts[1];
            UnitType[] mix = { UnitType.Tank, UnitType.Infantry, UnitType.Apc, UnitType.Artillery, UnitType.MobileAA, UnitType.Scout, UnitType.Fighter, UnitType.Bomber };
            for (int k = 0; k < mix.Length; k++)
                TestContext.SpawnBlob(w, mix[k], Types.Enemy, aiBase + new float2((k % 4 - 1.5f) * 130f, (k / 4) * 160f + 60f), 5000 / mix.Length, null);
            // the player spawns a few thousand units and deletes them again while the AI runs (W-78)
            var mine = new List<int>();
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Player, m.starts[0], 3000, mine);
            TestContext.StepSeconds(w, 5f);
            w.ai.maxStepMs = 0f;
            double aiSum = 0; int ticks = 0;
            for (int t = 0; t < 20 * 30; t++)
            {
                w.BeginFrame(); w.Tick();
                aiSum += w.perf.aiMs; ticks++;
                if (t == 200) w.ClearUnits(1, false, false);
                if (t == 300) { w.fog.revealPlayer = true; w.SetAiEnabled(false); }
                if (t == 340) { w.fog.revealPlayer = false; w.SetAiEnabled(true); }
                if (t % 200 == 199) yield return null;
            }
            float avg = (float)(aiSum / ticks);
            c.Report("AI cost with 5 000 own units (W-72, W-78)", avg < 2f && w.ai.maxStepMs <= 8f && w.unitCount[1] >= 4000,
                w.unitCount[1] + " AI units in " + w.ai.army.groups.Count + " groups: average " + avg.ToString("F3") + " ms per tick (limit 2 ms per frame), slowest single decision step " +
                w.ai.maxStepMs.ToString("F2") + " ms (limit 8 ms); survived spawn / delete / reveal / AI toggle without errors");
            w.Dispose();
        }

        public static IEnumerator AiFullMatch(TestContext c) { return FullMatch(c, c.Map5, "5x5"); }
        public static IEnumerator AiFullMatch10(TestContext c) { return FullMatch(c, c.Map10, "10x10"); }

        /// <summary>Idle player (W-75): the AI must expand, attack within 12 minutes and win within 45 minutes of game time.</summary>
        static IEnumerator FullMatch(TestContext c, MapData m, string id)
        {
            yield return null;
            World w = c.NewWorld(m, true);
            w.victoryEnabled = true;
            float extractorAt = -1f, airAt = -1f, yardAt = -1f; int maxUnits = 0;
            int limit = (int)(45f * 60f / Config.SimDt);
            for (int t = 0; t < limit && w.winner < 0; t++)
            {
                TestContext.Step(w, 1);
                if (extractorAt < 0f && w.buildings.CountComplete(Types.Enemy, UnitType.Extractor) > 0) extractorAt = w.Time;
                if (airAt < 0f && w.buildings.CountComplete(Types.Enemy, UnitType.AirFactory) > 0) airAt = w.Time;
                if (yardAt < 0f && w.buildings.CountComplete(Types.Enemy, UnitType.Shipyard) > 0) yardAt = w.Time;
                maxUnits = math.max(maxUnits, w.unitCount[1]);
                if (t % 1200 == 0)
                {
                    if (t % 6000 == 0)
                        Log.Info("[match " + id + "] t=" + (int)w.Time + " s units " + w.unitCount[1] + " buildings " + w.buildingCount[1] + " fields " + w.fields.OwnedBy(1) +
                                 " income " + w.economy.incomePerSecond[1].ToString("F0") + " bank " + (int)w.economy.bank[1] + " waves " + w.ai.army.wavesLaunched +
                                 " | " + w.ai.production.reason + " | " + w.ai.economy.plan);
                    yield return null;
                }
            }
            float wave = w.ai.army.firstWaveTime;
            bool ok = w.winner == Types.Enemy && extractorAt > 0f && extractorAt <= 240f && wave > 0f && wave <= 720f;
            c.Report("AI vs idle player on " + id + " (W-75, W-77)", ok,
                "first Extractor " + extractorAt.ToString("F0") + " s (<= 240), first attack wave " + wave.ToString("F0") + " s (<= 720), " +
                (w.winner == Types.Enemy ? "player defeated at " + (w.Time / 60f).ToString("F1") + " min (<= 45)" : "player NOT defeated within 45 min") +
                "; Air Factory at " + airAt.ToString("F0") + " s, Shipyard at " + yardAt.ToString("F0") + " s, peak army " + maxUnits + ", waves " + w.ai.army.wavesLaunched +
                ", extractors " + w.economy.extractors[1] + ", income " + w.economy.incomePerSecond[1].ToString("F0") +
                "/s, AI worst step " + w.ai.maxStepMs.ToString("F2") + " ms (" + w.ai.slowestStep + ")");
            w.Dispose();
        }
    }
}
