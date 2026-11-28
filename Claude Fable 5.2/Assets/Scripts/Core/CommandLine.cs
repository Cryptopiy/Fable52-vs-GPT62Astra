using System;
using System.Globalization;

namespace WarStrategy
{
    /// <summary>
    /// Command line of the built exe (W-62):
    ///   -map 5 | -map 10     start directly on that map (skips the menu)
    ///   -ai off | -ai on     enemy AI state at match start
    ///   -seed N              overrides the map seed
    ///   -benchmark           run the stress test after loading, write Benchmarks\*, quit
    ///   -selftest            run the automated self-tests, exit code 0 = all passed, 1 = failures
    ///   -quality high | performance   graphics preset (default: high)
    ///   -batchmode -nographics   (Unity flags) headless simulation, used by the tests
    /// Development helpers used by the automated verification runs:
    ///   -autoquit SECONDS    quit after that many seconds of real time
    ///   -acceptance N        scripted acceptance scenario (section 14) with screenshots, then quit
    ///   -shots NAME          reproducible screenshot mode: eleven fixed views into <working folder>\Screenshots\NAME
    ///   -shotonly 3,5        only these views of the screenshot mode (12 .. 17 are extra close-ups)
    ///   -playprobe           measures the frame rate of normal play with 1 200 units fighting, writes Benchmarks\playprobe_*.md
    /// </summary>
    public sealed class CommandLine
    {
        public int map;                 // 0 = not given
        public bool aiGiven, aiOn = true;
        public bool seedGiven;
        public int seed;
        public bool benchmark, selfTest, acceptance;
        public float autoQuit;          // 0 = never
        public string testFilter;       // -selftest-only NAME: run only tests whose name contains NAME
        public string shots;            // -shots NAME: screenshot mode, output folder name
        public string shotOnly;         // -shotonly LIST: comma separated view numbers
        public string quality;          // -quality high | performance (null = not given)
        public bool playProbe;          // -playprobe

        public static CommandLine Parse()
        {
            var c = new CommandLine();
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
            {
                string k = a[i].ToLowerInvariant();
                string v = i + 1 < a.Length ? a[i + 1] : "";
                if (k == "-map") { int m; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out m)) c.map = m == 10 ? 10 : 5; }
                else if (k == "-ai") { c.aiGiven = true; c.aiOn = v.ToLowerInvariant() != "off"; }
                else if (k == "-seed") { int s; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out s)) { c.seed = s; c.seedGiven = true; } }
                else if (k == "-benchmark") c.benchmark = true;
                else if (k == "-selftest") c.selfTest = true;
                else if (k == "-selftest-only") { c.selfTest = true; c.testFilter = v; }
                else if (k == "-acceptance") c.acceptance = true;
                else if (k == "-shots" && v.Length > 0) c.shots = v;
                else if (k == "-shotonly") c.shotOnly = v;
                else if (k == "-quality" && v.Length > 0) c.quality = v;
                else if (k == "-playprobe") c.playProbe = true;
                else if (k == "-autoquit") { float t; if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out t)) c.autoQuit = t; }
            }
            return c;
        }
    }
}
