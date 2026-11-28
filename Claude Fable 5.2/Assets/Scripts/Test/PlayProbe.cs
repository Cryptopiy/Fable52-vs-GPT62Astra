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
    /// `-playprobe`: measures normal play with a big battle on screen (visual upgrade V-20). Two armies of 1 200
    /// units together fight on the 10 x 10 km map while the camera looks at them from three zoom levels; for each
    /// the average FPS, the 1 % low and what was drawn are written to Benchmarks\playprobe_*.md. VSync stays on
    /// (only the benchmark may switch it off), so results at the refresh rate of the monitor mean "at the cap".
    /// </summary>
    public static class PlayProbe
    {
        public static IEnumerator Run(GameApp app)
        {
            GameView view = app.view;
            if (view == null) { Log.Info("[PROBE] needs graphics"); app.Quit(1); yield break; }
            yield return app.StartCoroutine(app.LoadMatch(Config.Map10, false));
            World w = app.world;
            w.victoryEnabled = false;
            w.fog.revealPlayer = true;
            w.economy.Grant(Types.Player, 20000);
            MapData map = w.map;
            float2 start = map.starts[Types.Player];
            float2 dir = math.normalize(map.Center - start), right = new float2(dir.y, -dir.x);
            float home = math.degrees(math.atan2(dir.x, dir.y));
            float2 field = start + dir * 1500f;

            var blue = new List<int>(); var red = new List<int>();
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Player, field, 230, blue);
            TestContext.SpawnBlob(w, UnitType.Apc, Types.Player, field - right * 150f, 120, blue);
            TestContext.SpawnBlob(w, UnitType.Infantry, Types.Player, field + right * 150f, 170, blue);
            TestContext.SpawnBlob(w, UnitType.Artillery, Types.Player, field - dir * 120f, 30, blue);
            TestContext.SpawnBlob(w, UnitType.MobileAA, Types.Player, field - dir * 80f + right * 80f, 30, blue);
            TestContext.SpawnBlob(w, UnitType.Fighter, Types.Player, field - dir * 200f, 20, blue);
            float2 foe = field + dir * 330f;
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Enemy, foe, 230, red);
            TestContext.SpawnBlob(w, UnitType.Apc, Types.Enemy, foe + right * 150f, 120, red);
            TestContext.SpawnBlob(w, UnitType.Infantry, Types.Enemy, foe - right * 150f, 170, red);
            TestContext.SpawnBlob(w, UnitType.Artillery, Types.Enemy, foe + dir * 120f, 30, red);
            TestContext.SpawnBlob(w, UnitType.Bomber, Types.Enemy, foe + dir * 260f, 20, red);
            TestContext.SpawnBlob(w, UnitType.Fighter, Types.Enemy, foe + dir * 220f, 30, red);
            w.orders.Move(blue, foe, false, OrderType.AttackMove);
            w.orders.Move(red, field, false, OrderType.AttackMove);
            int total = blue.Count + red.Count;
            Log.Info("[PROBE] " + total + " units spawned, preset " + Quality.Current.name + ", window " + Screen.width + "x" + Screen.height + ", refresh " +
                     Screen.currentResolution.refreshRateRatio.value.ToString("F0", CultureInfo.InvariantCulture) + " Hz, vSync " + QualitySettings.vSyncCount);

            var md = new StringBuilder();
            md.AppendLine("# War Strategy play probe (normal play, big battle in view)");
            md.AppendLine();
            md.AppendLine("- Date: " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            md.AppendLine("- Graphics preset: " + Quality.Current.name + ", window " + Screen.width + " x " + Screen.height + ", VSync on (monitor " +
                          Screen.currentResolution.refreshRateRatio.value.ToString("F0", CultureInfo.InvariantCulture) + " Hz: results at that value are capped)");
            md.AppendLine("- Map 10 x 10 km, " + total + " units (two armies fighting), enemy AI off, fog revealed");
            md.AppendLine("- GPU: " + SystemInfo.graphicsDeviceName + ", CPU: " + SystemInfo.processorType);
            md.AppendLine();
            md.AppendLine("| View | Camera distance m | Avg FPS | 1% low FPS | Worst frame ms | Models drawn | Icons | Detailed models | Particles | Draw calls (own) |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");

            float2 middle = (field + foe) * 0.5f;
            string[] names = { "whole battle, mid zoom", "front line", "close up" };
            float[] distances = { 900f, 380f, 110f };
            var frames = new List<float>(4096);
            for (int s = 0; s < 3; s++)
            {
                view.rig.SetView(middle, distances[s], home + s * 25f);
                float settle = 3f;
                while (settle > 0f) { settle -= Time.unscaledDeltaTime; yield return null; }
                frames.Clear();
                float time = 0f;
                int models = 0, icons = 0, detailed = 0, particles = 0, draws = 0;
                while (time < 8f)
                {
                    float dt = Time.unscaledDeltaTime;
                    time += dt;
                    frames.Add(dt);
                    models = math.max(models, view.units.drawnInstances);
                    icons = math.max(icons, view.units.iconCount);
                    detailed = math.max(detailed, view.units.detailInstances);
                    particles = math.max(particles, view.effects.ParticleCount);
                    draws = math.max(draws, RenderStats.lastFrame);
                    yield return null;
                }
                frames.Sort();
                float sum = 0f;
                for (int i = 0; i < frames.Count; i++) sum += frames[i];
                int worstCount = math.max(1, frames.Count / 100);
                float worstSum = 0f;
                for (int i = frames.Count - worstCount; i < frames.Count; i++) worstSum += frames[i];
                float avg = frames.Count / sum, low = worstCount / worstSum, worst = frames[frames.Count - 1] * 1000f;
                string line = "| " + names[s] + " | " + distances[s].ToString("F0", CultureInfo.InvariantCulture) + " | " + avg.ToString("F1", CultureInfo.InvariantCulture) + " | " +
                              low.ToString("F1", CultureInfo.InvariantCulture) + " | " + worst.ToString("F1", CultureInfo.InvariantCulture) + " | " + models + " | " + icons + " | " + detailed + " | " +
                              particles + " | " + draws + " |";
                md.AppendLine(line);
                Log.Info("[PROBE] " + line);
            }
            string path = Path.Combine(Paths.BenchmarkFolder, "playprobe_" + Paths.Stamp() + "_" + Quality.Current.name.ToLowerInvariant() + ".md");
            File.WriteAllText(path, md.ToString());
            Log.Info("[PROBE] written: " + path);
            app.Quit(0);
        }
    }
}
