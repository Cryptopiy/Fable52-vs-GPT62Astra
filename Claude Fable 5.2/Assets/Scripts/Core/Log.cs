using System.Globalization;
using System.Threading;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Thin logging front end. Info lines make test runs traceable (W-63); the counters let automated runs
    /// prove that a session produced no warnings or errors (common rules 1.2).
    /// </summary>
    public static class Log
    {
        public static int Warnings { get; private set; }
        public static int Errors { get; private set; }
        static bool installed;

        public static void Install()
        {
            if (installed) return;
            installed = true;
            // The PC locale uses a decimal comma; every number we print or parse must be culture independent.
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            // Plain info lines without stack traces keep the log readable; warnings and errors keep theirs.
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            Application.logMessageReceived += OnMessage;
        }

        static void OnMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Warning) Warnings++;
            else if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Errors++;
        }

        public static void ResetCounters() { Warnings = 0; Errors = 0; }

        public static void Info(string message) { Debug.Log("[WS] " + message); }
        public static void Warn(string message) { Debug.LogWarning("[WS] " + message); }
        public static void Error(string message) { Debug.LogError("[WS] " + message); }

        public static void Summary()
        {
            Debug.Log("[WS] Console summary: errors=" + Errors + " warnings=" + Warnings);
        }
    }
}
