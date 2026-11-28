using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace WarStrategy.EditorTools
{
    /// <summary>
    /// Batch-mode Windows build:
    ///   Unity.exe -batchmode -nographics -quit -projectPath "War Strategy" -executeMethod WarStrategy.EditorTools.BuildScript.Build
    /// Output: &lt;working folder&gt;\Build\WarStrategy.exe (working folder = parent of the Unity project folder).
    /// </summary>
    public static class BuildScript
    {
        [MenuItem("War Strategy/Build Windows Player")]
        public static void Build()
        {
            ProjectSetup.Configure();

            string projectDir = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string workDir = Path.GetFullPath(Path.Combine(projectDir, ".."));
            string outDir = Path.Combine(workDir, "Build");
            Directory.CreateDirectory(outDir);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = Path.Combine(outDir, "WarStrategy.exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary s = report.summary;
            Debug.Log("[BuildScript] result=" + s.result + " errors=" + s.totalErrors + " warnings=" + s.totalWarnings +
                      " size=" + (s.totalSize / (1024 * 1024)) + " MB time=" + s.totalTime);
            // Every warning / error the build steps reported, so nothing hides behind the two counters above.
            foreach (BuildStep step in report.steps)
                foreach (BuildStepMessage m in step.messages)
                    if (m.type != LogType.Log) Debug.Log("[BuildScript] " + m.type + " in step '" + step.name + "': " + m.content);
            if (s.result != BuildResult.Succeeded)
            {
                // Non-zero exit code so the calling script notices the failure.
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }
    }
}
