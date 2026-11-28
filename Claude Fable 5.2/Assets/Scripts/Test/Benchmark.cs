using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Built-in stress test (W-86 .. W-90): spawns two mixed armies in growing steps (100 .. 40 000 units), sends them
    /// at each other with attack-move so combat, pathfinding and projectiles are part of the load, measures 10 s per
    /// step and writes a CSV and a Markdown report to &lt;working folder&gt;\Benchmarks. All numbers are measured, none
    /// are estimated. The run stops early on collapse (&lt; 5 FPS), low free RAM or a hot GPU.
    /// </summary>
    public static class Benchmark
    {
        public struct Step
        {
            public int requested, spawned, projectiles, effects;
            public float avgFps, low1, minFps, worstMs, simMs, pathMs, fogMs, aiMs, prepMs, drawCalls, managedMb;
        }

        public static bool Running { get; private set; }
        public static void ResetState() { Running = false; }
        public static string LastReport = "";

        static void Layout(World w, float2[] ground, float2[] sea)
        {
            // A stretch of coast on the west side of the map: land armies inland, fleets in the sea next to them.
            MapData m = w.map;
            int N = m.navRes, zMid = N / 2;
            float2 shore = m.Center;
            for (int x = 3; x < N / 2; x++)
            {
                int c = zMid * N + x;
                if (m.navGround[c] == 0 && m.coastDist[c] >= 50 && m.coastDist[c] <= 85) { shore = m.CellCenter(x, zMid); break; }
            }
            float half = math.min(Config.BenchmarkArmyDistance, m.size * 0.2f) * 0.5f;
            NavLayer naval = w.nav.naval;
            int seaComp = 0;
            for (int c = 1; c < naval.compSize.Length; c++) if (seaComp == 0 || naval.compSize[c] > naval.compSize[seaComp]) seaComp = c;
            int landComp = w.nav.ComponentAt(NavSystem.Ground, m.starts[0]);
            for (int f = 0; f < 2; f++)
            {
                float2 p = shore + new float2(0f, f == 0 ? -half : half);
                int cell = w.nav.NearestPassableCell(NavSystem.Ground, p, landComp);
                ground[f] = cell >= 0 ? m.CellCenter(cell) : p;
                int wc = w.nav.NearestPassableCell(NavSystem.Naval, ground[f] + new float2(-m.size * 0.07f, 0f), seaComp);
                sea[f] = wc >= 0 ? m.CellCenter(wc) : ground[f];
            }
        }

        /// <summary>Splits `total` units into the configured mix (largest remainders, so the sum is exact).</summary>
        static void MixCounts(int total, int[] counts)
        {
            int given = 0;
            for (int t = 0; t < Types.UnitCount; t++) { counts[t] = (int)(Config.BenchmarkMix[t] * total); given += counts[t]; }
            while (given < total)
            {
                int best = 1; float bestRem = -1f;
                for (int t = 1; t < Types.UnitCount; t++)
                {
                    float rem = Config.BenchmarkMix[t] * total - counts[t];
                    if (rem > bestRem) { bestRem = rem; best = t; }
                }
                counts[best]++; given++;
            }
        }

        public static IEnumerator Run(GameApp app, bool quitAfter)
        {
            if (Running) yield break;
            Running = true;
            Config.MapPreset preset = Config.MapById(app.args.map == 0 ? 10 : app.args.map);
            Log.Info("Benchmark: loading " + preset.name);
            yield return app.StartCoroutine(app.LoadMatch(preset, false));
            World w = app.world;
            GameView view = app.view;
            w.victoryEnabled = false;
            w.SetAiEnabled(false);
            w.fog.revealPlayer = true;
            w.gameSpeed = 1f; w.paused = false;
            int oldVsync = QualitySettings.vSyncCount, oldTarget = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;                   // W-90: uncapped only for the benchmark
            Application.targetFrameRate = -1;

            var ground = new float2[2]; var sea = new float2[2];
            Layout(w, ground, sea);
            if (view != null) view.rig.SetView((ground[0] + ground[1] + sea[0] + sea[1]) * 0.25f, Config.BenchmarkCameraDistance, 90f);

            var results = new List<Step>();
            var probe = new SystemProbe();
            string stopReason = "all steps completed";
            var counts = new int[Types.UnitCount];
            var slots = new List<float2>();
            var lists = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };   // [faction*3 + class]
            var frames = new List<float>(8192);
            float startRam = SystemProbe.FreeRamGb();

            foreach (int total in Config.BenchmarkSteps)
            {
                // ---- spawn both armies (a few thousand units per frame)
                foreach (var l in lists) l.Clear();
                int spawned = 0, budget = Config.SpawnPerFrame;
                for (int f = 0; f < 2; f++)
                {
                    MixCounts(total / 2, counts);
                    float yaw = f == 0 ? math.PI * 0.5f : -math.PI * 0.5f;
                    for (int cls = 0; cls < 3; cls++)
                    {
                        int n = 0;
                        for (int t = 1; t < Types.UnitCount; t++) if ((int)Config.Units[t].move == cls) n += counts[t];
                        if (n == 0) continue;
                        slots.Clear();
                        if (cls == (int)MoveClass.Air) SlotFinder.FindAir(w.map, ground[f], n, 22f, slots);
                        else if (cls == (int)MoveClass.Naval) w.nav.slots.Find(NavSystem.Naval, w.map.CellAt(sea[f]), sea[f], n, 30f, slots);
                        else w.nav.slots.Find(NavSystem.Ground, w.map.CellAt(ground[f]), ground[f], n, 7.2f, slots);
                        // deal the types evenly over the slots so the army is a real mix, not blocks of one type
                        int placed = 0;
                        while (placed < slots.Count)
                        {
                            bool any = false;
                            for (int t = 1; t < Types.UnitCount && placed < slots.Count; t++)
                            {
                                if ((int)Config.Units[t].move != cls || counts[t] <= 0) continue;
                                int take = math.max(1, (int)(Config.BenchmarkMix[t] * 20f));
                                for (int k = 0; k < take && counts[t] > 0 && placed < slots.Count; k++)
                                {
                                    int unit = w.SpawnUnit((UnitType)t, f, slots[placed++], yaw);
                                    counts[t]--;
                                    any = true;
                                    if (unit >= 0) { lists[f * 3 + cls].Add(unit); spawned++; }
                                    if (--budget <= 0) { budget = Config.SpawnPerFrame; yield return null; }
                                }
                            }
                            if (!any) break;
                        }
                    }
                }
                for (int f = 0; f < 2; f++)
                {
                    int e = 1 - f;
                    w.orders.Move(lists[f * 3 + (int)MoveClass.Ground], ground[e], false, OrderType.AttackMove);
                    w.orders.Move(lists[f * 3 + (int)MoveClass.Naval], sea[e], false, OrderType.AttackMove);
                    w.orders.Move(lists[f * 3 + (int)MoveClass.Air], ground[e], false, OrderType.AttackMove);
                }
                Log.Info("Benchmark: step " + total + " units (" + spawned + " spawned), settling");

                // ---- settle, then measure
                string abort = null;
                for (float t = 0f; t < Config.BenchmarkSettleSeconds && abort == null; t += Time.unscaledDeltaTime)
                {
                    probe.Update(Time.unscaledTime, 4f);
                    abort = SafetyStop(probe);
                    yield return null;
                }
                frames.Clear();
                var s = new Step { requested = total, spawned = spawned };
                double sim = 0, path = 0, fog = 0, ai = 0, prep = 0, draws = 0; float managedPeak = 0f;
                for (float t = 0f; t < Config.BenchmarkMeasureSeconds && abort == null; t += Time.unscaledDeltaTime)
                {
                    yield return null;
                    float dt = Time.unscaledDeltaTime;
                    frames.Add(dt);
                    sim += w.perf.simMs; path += w.perf.pathMs; fog += w.perf.fogMs; ai += w.perf.aiMs;
                    if (view != null) { prep += view.lastPrepMs; if (view.perf.CountersValid) draws += view.perf.DrawCalls; else draws += RenderStats.lastFrame; s.effects = math.max(s.effects, view.effects.ActiveCount); }
                    s.projectiles = math.max(s.projectiles, w.projectileCount[0]);
                    managedPeak = math.max(managedPeak, GC.GetTotalMemory(false) / (1024f * 1024f));
                    probe.Update(Time.unscaledTime, 4f);
                    abort = SafetyStop(probe);
                }
                if (frames.Count > 0)
                {
                    float sum = 0f, worst = 0f;
                    foreach (float dt in frames) { sum += dt; worst = math.max(worst, dt); }
                    frames.Sort();
                    int slow = math.max(1, (int)math.ceil(frames.Count * 0.01f));
                    float slowSum = 0f;
                    for (int k = frames.Count - slow; k < frames.Count; k++) slowSum += frames[k];
                    int n = frames.Count;
                    s.avgFps = n / sum; s.low1 = slow / slowSum; s.minFps = 1f / worst; s.worstMs = worst * 1000f;
                    s.simMs = (float)(sim / n); s.pathMs = (float)(path / n); s.fogMs = (float)(fog / n); s.aiMs = (float)(ai / n); s.prepMs = (float)(prep / n);
                    s.drawCalls = (float)(draws / n); s.managedMb = managedPeak;
                    results.Add(s);
                    Log.Info("Benchmark: " + total + " units -> avg " + s.avgFps.ToString("F1") + " FPS, 1% low " + s.low1.ToString("F1") + ", min " + s.minFps.ToString("F1") +
                             ", worst frame " + s.worstMs.ToString("F1") + " ms, sim " + s.simMs.ToString("F2") + " ms, render prep " + s.prepMs.ToString("F2") + " ms");
                }

                // ---- clear everything for the next step
                w.ClearUnits(3, false, false);
                if (view != null) view.effects.Clear();
                for (float t = 0f; t < Config.BenchmarkPauseSeconds; t += Time.unscaledDeltaTime) yield return null;

                if (abort != null) { stopReason = abort; break; }
                if (s.avgFps < Config.BenchmarkStopBelowFps) { stopReason = "average FPS fell below " + Config.BenchmarkStopBelowFps + " at " + total + " units"; break; }
            }
            probe.Dispose();
            QualitySettings.vSyncCount = oldVsync;
            Application.targetFrameRate = oldTarget;
            w.fog.revealPlayer = false;

            WriteReport(app, preset, results, stopReason, probe, startRam);
            Running = false;
            if (view != null) view.hud.ShowMessage("Benchmark finished: results are in the Benchmarks folder");
            if (quitAfter) app.Quit(0);
        }

        static string SafetyStop(SystemProbe probe)
        {
            float ram = SystemProbe.FreeRamGb();
            if (ram >= 0f && ram < Config.BenchmarkMinFreeRamGb) return "free RAM fell below " + Config.BenchmarkMinFreeRamGb + " GB (" + ram.ToString("F1") + " GB)";
            if (probe.gpuTemperature >= Config.BenchmarkMaxGpuTemp) return "GPU temperature reached " + probe.gpuTemperature + " C";
            if (probe.gpuMemoryMb >= Config.BenchmarkMaxVramMb) return "VRAM in use reached " + probe.gpuMemoryMb + " MB";
            return null;
        }

        static string F(float v, string format = "F1") { return v.ToString(format, CultureInfo.InvariantCulture); }

        static void WriteReport(GameApp app, Config.MapPreset preset, List<Step> results, string stopReason, SystemProbe probe, float startRam)
        {
            int playable = 0, comfort = 0, collapse = 0;
            foreach (Step s in results)
            {
                if (s.avgFps >= 30f) playable = s.requested;
                if (s.avgFps >= 60f) comfort = s.requested;
                if (collapse == 0 && s.avgFps < 10f) collapse = s.requested;
            }
            string stamp = Paths.Stamp();
            Config.GraphicsPreset quality = Quality.Current;       // V-19: the result files say which graphics preset was measured
            string baseName = Path.Combine(Paths.BenchmarkFolder, "benchmark_" + preset.id + "x" + preset.id + "_" + stamp + "_" + quality.name.ToLowerInvariant());

            var csv = new StringBuilder();
            csv.AppendLine("units_requested,units_spawned,avg_fps,low1_fps,min_fps,worst_frame_ms,sim_ms,path_ms,fog_ms,ai_ms,render_prep_ms,draw_calls,managed_mb,projectiles_peak,effects_peak,graphics_preset");
            foreach (Step s in results)
                csv.AppendLine(s.requested + "," + s.spawned + "," + F(s.avgFps) + "," + F(s.low1) + "," + F(s.minFps) + "," + F(s.worstMs) + "," + F(s.simMs, "F3") + "," +
                               F(s.pathMs, "F3") + "," + F(s.fogMs, "F3") + "," + F(s.aiMs, "F3") + "," + F(s.prepMs, "F3") + "," + F(s.drawCalls, "F0") + "," + F(s.managedMb, "F0") + "," +
                               s.projectiles + "," + s.effects + "," + quality.name);
            File.WriteAllText(baseName + ".csv", csv.ToString());

            var md = new StringBuilder();
            md.AppendLine("# War Strategy benchmark");
            md.AppendLine();
            md.AppendLine("- Date: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            md.AppendLine("- Map: " + preset.name + " (seed " + app.currentSeed + "), enemy AI off, fog revealed, VSync off");
            md.AppendLine("- Window: " + Screen.width + " x " + Screen.height + (app.headless ? " (headless run: no rendering, FPS = simulation loop only)" : ""));
            md.AppendLine("- Graphics preset: " + quality.name + " (MSAA " + quality.msaa + "x, shadow map " + quality.shadowResolution + " with " + quality.shadowCascades +
                          " cascades, up to " + quality.maxParticles + " particles)");
            md.AppendLine("- CPU: " + SystemInfo.processorType + " (" + SystemInfo.processorCount + " threads), RAM " + (SystemInfo.systemMemorySize / 1024) + " GB");
            md.AppendLine("- GPU: " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsMemorySize + " MB), API " + SystemInfo.graphicsDeviceType);
            md.AppendLine("- Mix per army: " + MixText());
            md.AppendLine("- Each step: spawn, attack-move both armies at each other, 5 s settle, 10 s measured, clear, 2 s pause");
            md.AppendLine();
            md.AppendLine("| Units | Spawned | Avg FPS | 1% low | Min FPS | Worst frame ms | Sim ms | Path ms | Fog ms | AI ms | Render prep ms | Draw calls | Managed MB | Projectiles | Effects |");
            md.AppendLine("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
            foreach (Step s in results)
                md.AppendLine("| " + s.requested + " | " + s.spawned + " | " + F(s.avgFps) + " | " + F(s.low1) + " | " + F(s.minFps) + " | " + F(s.worstMs) + " | " + F(s.simMs, "F2") + " | " +
                              F(s.pathMs, "F2") + " | " + F(s.fogMs, "F2") + " | " + F(s.aiMs, "F2") + " | " + F(s.prepMs, "F2") + " | " + F(s.drawCalls, "F0") + " | " + F(s.managedMb, "F0") + " | " +
                              s.projectiles + " | " + s.effects + " |");
            md.AppendLine();
            md.AppendLine("## Summary");
            md.AppendLine();
            md.AppendLine("- Comfort limit (largest step with average FPS >= 60): " + (comfort > 0 ? comfort + " units" : "none"));
            md.AppendLine("- Playable limit (largest step with average FPS >= 30): " + (playable > 0 ? playable + " units" : "none"));
            md.AppendLine("- Collapse point (first step with average FPS < 10): " + (collapse > 0 ? collapse + " units" : "not reached"));
            md.AppendLine("- Stopped because: " + stopReason);
            md.AppendLine("- Free RAM at start / end: " + F(startRam) + " / " + F(SystemProbe.FreeRamGb()) + " GB");
            md.AppendLine("- GPU peak during the run: " + (probe.peakTemperature >= 0 ? probe.peakTemperature + " C, " + probe.peakMemoryMb + " MB VRAM in use (whole system)" : "not available (nvidia-smi not found)"));
            File.WriteAllText(baseName + ".md", md.ToString());

            LastReport = "comfort " + comfort + ", playable " + playable + ", collapse " + (collapse > 0 ? collapse.ToString() : "not reached");
            Log.Info("Benchmark summary: comfort limit " + comfort + " units, playable limit " + playable + " units, collapse point " +
                     (collapse > 0 ? collapse + " units" : "not reached") + "; stopped because: " + stopReason);
            Log.Info("Benchmark files: " + baseName + ".csv / .md");
        }

        static string MixText()
        {
            var s = new StringBuilder();
            for (int t = 1; t < Types.UnitCount; t++)
            {
                if (Config.BenchmarkMix[t] <= 0f) continue;
                if (s.Length > 0) s.Append(", ");
                s.Append(Config.Units[t].name).Append(' ').Append((Config.BenchmarkMix[t] * 100f).ToString("F0", CultureInfo.InvariantCulture)).Append('%');
            }
            return s.ToString();
        }
    }
}
