using System;
using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.UI;

namespace WarStrategy
{
    /// <summary>
    /// Frame statistics shared by the F1 overlay and the benchmark: FPS (current, 5 s average, 1 % low), frame time,
    /// smoothed per-system CPU times and the render counters of the engine (real measurements, nothing is estimated).
    /// </summary>
    public sealed class PerfMonitor : IDisposable
    {
        const int Capacity = 4096;
        readonly float[] frameTimes = new float[Capacity];
        readonly float[] stamps = new float[Capacity];
        readonly float[] scratch = new float[Capacity];
        int head, filled;
        public float fpsNow, fpsAvg5, fpsLow1, frameMs;
        public float simMs, pathMs, fogMs, aiMs, renderPrepMs;
        ProfilerRecorder drawCalls, batches, setPass, triangles;
        int retryIn, attempts;
        static readonly List<ProfilerRecorderHandle> handles = new List<ProfilerRecorderHandle>();
        public bool CountersValid { get { return drawCalls.Valid; } }
        public long DrawCalls { get { return drawCalls.Valid ? drawCalls.LastValue : -1; } }
        public long Batches { get { return batches.Valid ? batches.LastValue : -1; } }
        public long SetPass { get { return setPass.Valid ? setPass.LastValue : -1; } }
        public long Triangles { get { return triangles.Valid ? triangles.LastValue : -1; } }

        public PerfMonitor() { StartCounters(); }

        void StartCounters()
        {
            drawCalls = Open("Draw Calls Count");
            batches = Open("Batches Count");
            setPass = Open("SetPass Calls Count");
            triangles = Open("Triangles Count");
        }

        /// <summary>A render statistic by name: first in the Render category, then among everything the player registers.</summary>
        static ProfilerRecorder Open(string name)
        {
            ProfilerRecorder r = ProfilerRecorder.StartNew(ProfilerCategory.Render, name);
            if (r.Valid) return r;
            r.Dispose();
            handles.Clear();
            ProfilerRecorderHandle.GetAvailable(handles);
            for (int i = 0; i < handles.Count; i++)
            {
                if (ProfilerRecorderHandle.GetDescription(handles[i]).Name != name) continue;
                r = new ProfilerRecorder(handles[i], 1);
                r.Start();
                return r;
            }
            return default(ProfilerRecorder);
        }

        /// <summary>
        /// The game boots before the first frame is rendered; in a built player the render counters do not exist
        /// that early and a recorder created then stays invalid, so it is created again until the engine has them.
        /// </summary>
        void EnsureCounters()
        {
            if (drawCalls.Valid || attempts >= 4 || --retryIn > 0) return;
            retryIn = 90;
            attempts++;
            Dispose();
            StartCounters();
            if (drawCalls.Valid) Log.Info("Render counters of the engine are available (draw calls, batches, set-pass calls, triangles)");
            else if (attempts == 4)
                Log.Info("Render counters of the engine are not available in this player (" + handles.Count +
                         " profiler statistics registered); the F1 overlay shows the instanced draws submitted by the game instead");
        }

        /// <summary>Call once per frame with the real (unscaled) frame time and this frame's system times.</summary>
        public void Sample(float dt, in SimPerf perf, float prepMs)
        {
            EnsureCounters();
            frameTimes[head] = dt;
            stamps[head] = Time.unscaledTime;
            head = (head + 1) % Capacity;
            if (filled < Capacity) filled++;
            frameMs = dt * 1000f;
            fpsNow = Mathf.Lerp(fpsNow, dt > 0f ? 1f / dt : 0f, 0.2f);
            // Per-frame cost of each system, smoothed (ticks do not run on every frame).
            const float k = 0.08f;
            simMs = Mathf.Lerp(simMs, perf.simMs, k); pathMs = Mathf.Lerp(pathMs, perf.pathMs, k);
            fogMs = Mathf.Lerp(fogMs, perf.fogMs, k); aiMs = Mathf.Lerp(aiMs, perf.aiMs, k);
            renderPrepMs = Mathf.Lerp(renderPrepMs, prepMs, k);
        }

        /// <summary>Average FPS and 1 % low over the last `seconds` (the slowest 1 % of the frames).</summary>
        public void Window(float seconds, out float average, out float low1, out float minFps, out float worstMs)
        {
            float now = Time.unscaledTime, sum = 0f, worst = 0f;
            int n = 0;
            for (int k = 0; k < filled; k++)
            {
                int i = (head - 1 - k + Capacity) % Capacity;
                if (now - stamps[i] > seconds) break;
                scratch[n++] = frameTimes[i];
                sum += frameTimes[i];
                if (frameTimes[i] > worst) worst = frameTimes[i];
            }
            if (n == 0 || sum <= 0f) { average = low1 = minFps = worstMs = 0f; return; }
            average = n / sum;
            Array.Sort(scratch, 0, n);
            int slow = Mathf.Max(1, Mathf.CeilToInt(n * 0.01f));
            float slowSum = 0f;
            for (int k = n - slow; k < n; k++) slowSum += scratch[k];
            low1 = slow / slowSum;
            minFps = 1f / worst;
            worstMs = worst * 1000f;
        }

        public void RefreshSummary()
        {
            float min, worst;
            Window(5f, out fpsAvg5, out fpsLow1, out min, out worst);
        }

        public void Dispose()
        {
            drawCalls.Dispose(); batches.Dispose(); setPass.Dispose(); triangles.Dispose();
        }
    }

    /// <summary>F1 debug overlay (W-85): FPS, frame time, CPU time per system, draw calls and all the counts.</summary>
    public sealed class DebugOverlay
    {
        readonly GameView view;
        readonly RectTransform panel;
        readonly Text text;
        readonly StringBuilder sb = new StringBuilder(2048);
        float timer;
        public bool Visible { get { return panel.gameObject.activeSelf; } }

        public DebugOverlay(GameView view, Transform hudRoot)
        {
            this.view = view;
            panel = UiKit.Panel(hudRoot, "DebugOverlay", UiKit.PanelColor, false);
            UiKit.Place(panel, new Vector2(0f, 1f), 12f, -46f, 620f, 388f);
            text = UiKit.Label(panel, "", 15, TextAnchor.UpperLeft, new Color(0.85f, 1f, 0.85f));
            UiKit.Stretch(text.rectTransform, 10f, 8f, 10f, 8f);
            text.lineSpacing = 1.05f;
            panel.gameObject.SetActive(false);
        }

        public void Toggle() { panel.gameObject.SetActive(!panel.gameObject.activeSelf); timer = 0f; }

        public void Update(float dt)
        {
            if (!Visible) return;
            timer -= dt;
            if (timer > 0f) return;
            timer = 0.25f;
            World w = view.world;
            PerfMonitor p = view.perf;
            p.RefreshSummary();
            sb.Length = 0;
            sb.Append("FPS ").Append(p.fpsNow.ToString("F1")).Append("   avg 5 s ").Append(p.fpsAvg5.ToString("F1")).Append("   1% low ").Append(p.fpsLow1.ToString("F1"))
              .Append("   frame ").Append(p.frameMs.ToString("F2")).Append(" ms\n");
            sb.Append("CPU ms/frame: sim ").Append(p.simMs.ToString("F2")).Append("  path ").Append(p.pathMs.ToString("F2")).Append("  fog ").Append(p.fogMs.ToString("F2"))
              .Append("  AI ").Append(p.aiMs.ToString("F2")).Append("  render prep ").Append(p.renderPrepMs.ToString("F2")).Append('\n');
            if (p.CountersValid)
                sb.Append("Draw calls ").Append(p.DrawCalls).Append("   batches ").Append(p.Batches).Append("   set-pass ").Append(p.SetPass)
                  .Append("   triangles ").Append((p.Triangles / 1000f).ToString("F0")).Append(" k   (instanced draws by the game ").Append(RenderStats.lastFrame).Append(")\n");
            else sb.Append("Instanced draws submitted by the game ").Append(RenderStats.lastFrame).Append("   (engine draw-call counter not available)\n");
            if (w == null) { text.text = sb.ToString(); return; }

            int moving, idle;
            w.CountMoving(out moving, out idle);
            sb.Append("Map ").Append(w.map.preset.name).Append(" (seed ").Append(w.map.seed).Append(")   time ").Append(UiKit.Time(w.Time)).Append("   speed x")
              .Append(w.gameSpeed.ToString("0.##")).Append(w.paused ? " PAUSED" : "").Append('\n');
            sb.Append("Units: player ").Append(w.unitCount[0]).Append("   enemy ").Append(w.unitCount[1]).Append("   total ").Append(w.unitCount[0] + w.unitCount[1])
              .Append("   moving ").Append(moving).Append("   idle ").Append(idle).Append('\n');
            sb.Append("Buildings: player ").Append(w.buildingCount[0]).Append("   enemy ").Append(w.buildingCount[1]).Append("   projectiles ").Append(w.projectileCount[0])
              .Append("   effects ").Append(view.effects.ActiveCount).Append(view.effects.Degraded ? " (reduced)" : "").Append('\n');
            sb.Append("Per type (player / enemy):\n");
            int col = 0;
            for (int t = 0; t < Types.Count; t++)
            {
                if (w.typeCount[0, t] == 0 && w.typeCount[1, t] == 0) continue;
                sb.Append("  ").Append(Config.Units[t].name).Append(' ').Append(w.typeCount[0, t]).Append('/').Append(w.typeCount[1, t]);
                if (++col % 3 == 0) sb.Append('\n');
            }
            if (col % 3 != 0) sb.Append('\n');
            FlowFieldSystem ff = w.nav.fields;
            sb.Append("Flow fields ").Append(ff.ActiveFields).Append(" (tiles ").Append(ff.TilesInUse).Append(", jobs running ").Append(ff.JobsRunning).Append(", last ")
              .Append(ff.LastJobMs.ToString("F1")).Append(" ms)   fog update ").Append(w.fog.lastUpdateMs.ToString("F2")).Append(" ms\n");
            sb.Append("Drawn: instances ").Append(view.units.drawnInstances).Append("   icons ").Append(view.units.iconCount).Append("   terrain nodes ").Append(view.terrain.NodeCount)
              .Append("   trees+rocks ").Append(view.decor.VisibleCount).Append('\n');
            sb.Append("Camera height ").Append(view.rig.HeightAboveGround.ToString("F0")).Append(" m   AI ").Append(w.aiEnabled ? "ON" : "OFF")
              .Append("   managed memory ").Append((GC.GetTotalMemory(false) / (1024 * 1024)).ToString()).Append(" MB");
            text.text = sb.ToString();
        }
    }
}
