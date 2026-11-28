using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>Where the game writes its files (screenshots, benchmark results).</summary>
    public static class Paths
    {
        /// <summary>
        /// The delivery folder: in the editor the parent of the Unity project, in a build the parent of the Build
        /// folder (when the exe sits in &lt;working folder&gt;\Build), otherwise the folder of the exe.
        /// </summary>
        public static string WorkingFolder
        {
            get
            {
                string data = Application.dataPath;
#if UNITY_EDITOR
                return Path.GetFullPath(Path.Combine(data, "..", ".."));
#else
                string exeDir = Path.GetFullPath(Path.Combine(data, ".."));
                string parent = Path.GetFullPath(Path.Combine(exeDir, ".."));
                bool delivered = Directory.Exists(Path.Combine(parent, "War Strategy")) || File.Exists(Path.Combine(parent, "MASTER_PROMPT.md"));
                return delivered ? parent : exeDir;
#endif
            }
        }

        /// <summary>&lt;project&gt;/Screenshots (common rules 4): the Unity project folder when it exists next to the build.</summary>
        public static string ScreenshotFolder
        {
            get
            {
                string project = Path.Combine(WorkingFolder, "War Strategy");
                string dir = Directory.Exists(project) ? Path.Combine(project, "Screenshots") : Path.Combine(WorkingFolder, "Screenshots");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string BenchmarkFolder
        {
            get
            {
                string dir = Path.Combine(WorkingFolder, "Benchmarks");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string Stamp() { return DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture); }
    }

    /// <summary>
    /// Machine state for the benchmark's safety stops (W-89): free physical RAM through the Windows API and the GPU
    /// temperature through nvidia-smi (asynchronously; "not available" when the tool is missing).
    /// </summary>
    public sealed class SystemProbe
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        struct MemoryStatusEx
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        /// <summary>Free physical memory in GB, or -1 when it cannot be read.</summary>
        public static float FreeRamGb()
        {
            try
            {
                var m = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf(typeof(MemoryStatusEx)) };
                return GlobalMemoryStatusEx(ref m) ? m.ullAvailPhys / (1024f * 1024f * 1024f) : -1f;
            }
            catch (Exception) { return -1f; }
        }

        float nextQuery;
        public int gpuTemperature = -1;      // degrees C, -1 = unknown
        public int gpuMemoryMb = -1;
        public int peakTemperature = -1, peakMemoryMb = -1;
        volatile int answerTemperature = -1, answerMemoryMb = -1;
        volatile bool busy, unavailable;
        readonly WaitCallback query;

        public SystemProbe() { query = Query; }

        /// <summary>
        /// Call every frame: takes over the last answer and starts the next query every `interval` seconds. Starting
        /// the tool takes about 20 ms, so the whole query runs on a pool thread and never stalls a frame.
        /// </summary>
        public void Update(float now, float interval)
        {
            int t = answerTemperature, mem = answerMemoryMb;
            if (t >= 0) { gpuTemperature = t; if (t > peakTemperature) peakTemperature = t; }
            if (mem >= 0) { gpuMemoryMb = mem; if (mem > peakMemoryMb) peakMemoryMb = mem; }
            if (unavailable || busy || now < nextQuery) return;
            nextQuery = now + interval;
            busy = true;
            ThreadPool.QueueUserWorkItem(query);
        }

        void Query(object state)
        {
            try
            {
                var info = new ProcessStartInfo("nvidia-smi", "--query-gpu=temperature.gpu,memory.used --format=csv,noheader,nounits")
                { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                using (Process process = Process.Start(info))
                {
                    string line = process.StandardOutput.ReadLine();
                    process.WaitForExit(3000);
                    if (!string.IsNullOrEmpty(line))
                    {
                        string[] parts = line.Split(',');
                        int t, mem;
                        if (parts.Length >= 2 && int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out t) &&
                            int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mem))
                        {
                            answerTemperature = t; answerMemoryMb = mem;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // No NVIDIA tool on this machine: the temperature stop is simply not available.
                unavailable = true;
            }
            busy = false;
        }

        /// <summary>Nothing to release: a query that is still running finishes on its own.</summary>
        public void Dispose() { unavailable = true; }
    }
}
