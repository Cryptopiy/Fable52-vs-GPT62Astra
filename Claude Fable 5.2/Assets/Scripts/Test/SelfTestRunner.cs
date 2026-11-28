using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;

namespace WarStrategy
{
    /// <summary>
    /// Automated self-tests (W-93): `WarStrategy.exe -selftest` (windowed or with -batchmode -nographics).
    /// Prints one PASS/FAIL line per test and a summary; the process exit code is 0 only when everything passed.
    /// The same suite can be run from the editor in batch mode (WarStrategy.EditorTools.EditorSelfTest.Run).
    /// </summary>
    public static class SelfTestRunner
    {
        struct Entry
        {
            public string name;
            public Func<TestContext, IEnumerator> run;
            public Entry(string n, Func<TestContext, IEnumerator> r) { name = n; run = r; }
        }

        static List<Entry> Suite()
        {
            return new List<Entry>
            {
                new Entry("map-5x5", SelfTests.Map5),
                new Entry("map-10x10", SelfTests.Map10),
                new Entry("stat-orderings", SelfTests.StatOrderings),
                new Entry("target-classes", SelfTests.TargetClasses),
                new Entry("target-selection", SelfTests.TargetSelection),
                new Entry("counter-duels", SelfTests.CounterDuels),
                new Entry("splash-damage", SelfTests.SplashDamage),
                new Entry("auto-acquire", SelfTests.AutoAcquire),
                new Entry("fog-of-war", SelfTests.FogOfWar),
                new Entry("fog-performance", SelfTests.FogPerformance),
                new Entry("field-capture", SelfTests.FieldCapture),
                new Entry("extractor-income", SelfTests.ExtractorIncome),
                new Entry("production-queue", SelfTests.ProductionQueue),
                new Entry("placement-rules", SelfTests.PlacementRules),
                new Entry("storage-and-refund", SelfTests.StorageAndRefund),
                new Entry("unreachable", SelfTests.Unreachable),
                new Entry("arrival-spread", SelfTests.ArrivalSpread),
                new Entry("dynamic-obstacles", SelfTests.DynamicObstacles),
                new Entry("path-5x5", SelfTests.PathAcross5),
                new Entry("path-10x10", SelfTests.PathAcross10),
                new Entry("group-move-performance", SelfTests.GroupMovePerformance),
                new Entry("victory", SelfTests.Victory),
                new Entry("unit-cap", SelfTests.UnitCap),
                new Entry("selection-5000", SelfTests.SelectionPerformance),
                new Entry("spawn-tool", SelfTests.SpawnToolRules),
                new Entry("ai-fog-honesty", SelfTests.AiFogHonesty),
                new Entry("ai-adaptation", SelfTests.AiAdaptation),
                new Entry("ai-opening", SelfTests.AiOpening),
                new Entry("ai-performance", SelfTests.AiPerformance),
                new Entry("graphics-presets", SelfTests.GraphicsPresets),
                new Entry("effect-pool-caps", SelfTests.EffectPoolCaps),
                new Entry("lod-switching", SelfTests.LodSwitching),
            };
        }

        /// <summary>Extra long-running checks, only with -selftest-only NAME (not part of the 3 minute suite).</summary>
        static List<Entry> Extras()
        {
            return new List<Entry>
            {
                new Entry("ai-full-match-5x5", SelfTests.AiFullMatch),
                new Entry("ai-full-match-10x10", SelfTests.AiFullMatch10),
            };
        }

        static List<Entry> Selected(string filter)
        {
            List<Entry> suite = Suite();
            if (string.IsNullOrEmpty(filter)) return suite;
            suite.AddRange(Extras());
            string[] wanted = filter.Split(',');
            return suite.FindAll(e => System.Array.Exists(wanted, w => w.Length > 0 && e.name.Contains(w)));
        }

        static void Summary(TestContext ctx, double seconds)
        {
            Log.Info("[SELFTEST] ==================== SUMMARY ====================");
            for (int i = 0; i < ctx.lines.Count; i++) if (ctx.lines[i].Contains("FAIL")) Log.Info(ctx.lines[i]);
            Log.Info("[SELFTEST] " + ctx.passed + " passed, " + ctx.failed + " failed, " + seconds.ToString("F1") + " s. RESULT: " +
                     (ctx.failed == 0 ? "ALL PASS" : "FAILURES"));
        }

        /// <summary>Player entry point: one enumerator step per rendered frame keeps the window alive.</summary>
        public static IEnumerator RunInPlayer(GameApp app)
        {
            var ctx = new TestContext { filter = app.args.testFilter, realFrames = true };
            var sw = Stopwatch.StartNew();
            long last = Stopwatch.GetTimestamp();
            foreach (Entry e in Selected(ctx.filter))
            {
                Log.Info("[SELFTEST] --- " + e.name);
                double t0 = sw.Elapsed.TotalSeconds;
                IEnumerator run = e.run(ctx);
                while (run.MoveNext())
                {
                    yield return null;
                    long now = Stopwatch.GetTimestamp();
                    ctx.frameDelta = (float)((now - last) / (double)Stopwatch.Frequency);
                    last = now;
                }
                Log.Info("[SELFTEST]     (" + e.name + " took " + (sw.Elapsed.TotalSeconds - t0).ToString("F1") + " s)");
            }
            Summary(ctx, sw.Elapsed.TotalSeconds);
            ctx.Dispose();
            app.Quit(ctx.failed == 0 ? 0 : 1);
        }

        /// <summary>Synchronous entry point (editor batch mode): returns the process exit code.</summary>
        public static int RunSync(string filter)
        {
            Log.Install();
            var ctx = new TestContext { filter = filter, realFrames = false };
            var sw = Stopwatch.StartNew();
            long last = Stopwatch.GetTimestamp();
            foreach (Entry e in Selected(filter))
            {
                Log.Info("[SELFTEST] --- " + e.name);
                double t0 = sw.Elapsed.TotalSeconds;
                IEnumerator run = e.run(ctx);
                while (run.MoveNext())
                {
                    long now = Stopwatch.GetTimestamp();
                    ctx.frameDelta = (float)((now - last) / (double)Stopwatch.Frequency);
                    last = now;
                }
                Log.Info("[SELFTEST]     (" + e.name + " took " + (sw.Elapsed.TotalSeconds - t0).ToString("F1") + " s)");
            }
            Summary(ctx, sw.Elapsed.TotalSeconds);
            ctx.Dispose();
            Log.Summary();
            return ctx.failed == 0 ? 0 : 1;
        }
    }
}
