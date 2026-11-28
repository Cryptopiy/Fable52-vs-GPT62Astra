using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WarStrategy.EditorTools
{
    /// <summary>
    /// One-shot project configuration: creates the (empty) main scene and applies the player settings
    /// the game relies on. Everything in the scene is built by code at runtime (GameApp bootstrap).
    /// </summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("War Strategy/Configure Project")]
        public static void Configure()
        {
            if (!File.Exists(ScenePath))
            {
                // Empty scene on purpose: camera, light, sky and all game objects are created by GameApp.
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.runInBackground = true;       // automated tests must keep running without focus
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowUnsafeCode = true;       // Burst jobs use raw memset/memcpy
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            AssetDatabase.SaveAssets();
            Debug.Log("[ProjectSetup] configured, main scene = " + ScenePath);
        }

        /// <summary>Batch-mode entry point that only proves the project imports and compiles.</summary>
        public static void CompileCheck()
        {
            Configure();
            Debug.Log("[ProjectSetup] COMPILE_OK");
        }
    }
}
