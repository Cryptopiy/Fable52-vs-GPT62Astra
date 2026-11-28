using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WarStrategy.EditorTools
{
    /// <summary>
    /// Batch-mode proof that the project starts from the main scene in the editor's play mode without any setup:
    ///   Unity.exe -batchmode -nographics -projectPath "War Strategy" -executeMethod WarStrategy.EditorTools.EditorPlayModeSmoke.Run
    /// It opens Assets/Scenes/Main.unity, enters play mode, lets a match against the AI run for a few seconds and
    /// exits with code 0 when the match is running and the game logged no errors and no warnings.
    /// (Messages thrown by the editor's own code, e.g. its search indexer in batch mode, are listed but not counted.)
    /// </summary>
    public static class EditorPlayModeSmoke
    {
        const string Key = "WarStrategy.PlayModeSmoke";
        const float Seconds = 12f;
        static int errors, warnings, editorMessages;

        public static void Run()
        {
            EditorSceneManager.OpenScene(ProjectSetup.ScenePath);
            SessionState.SetBool(Key, true);
            Hook();
            EditorApplication.EnterPlaymode();
        }

        // If entering play mode reloads the scripts (project setting), the hooks are lost: set them up again.
        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (SessionState.GetBool(Key, false)) Hook();
        }

        static void Hook()
        {
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            EditorApplication.update -= Check;
            EditorApplication.update += Check;
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Log) return;
            if (stackTrace != null && stackTrace.Contains("UnityEditor.")) { editorMessages++; return; }
            if (type == LogType.Warning) warnings++; else errors++;
        }

        static void Check()
        {
            if (!EditorApplication.isPlaying) return;
            GameApp app = GameApp.Instance;
            if (app == null || app.realTime < Seconds) return;
            bool running = app.state == GameApp.State.Playing && app.world != null && app.world.Time > 3f;
            bool clean = errors == 0 && warnings == 0;
            Debug.Log("[SMOKE] play mode from " + ProjectSetup.ScenePath + ": match running " + running +
                      (app.world != null ? ", game time " + app.world.Time.ToString("F1") + " s, units " + (app.world.unitCount[0] + app.world.unitCount[1]) +
                                           ", buildings " + (app.world.buildingCount[0] + app.world.buildingCount[1]) : "") +
                      ", game errors " + errors + ", game warnings " + warnings + ", messages from editor code (not counted) " + editorMessages +
                      " -> " + (running && clean ? "PASS" : "FAIL"));
            SessionState.SetBool(Key, false);
            EditorApplication.update -= Check;
            Application.logMessageReceived -= OnLog;
            EditorApplication.Exit(running && clean ? 0 : 1);
        }
    }
}
