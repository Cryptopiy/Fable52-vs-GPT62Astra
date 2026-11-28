using System;
using UnityEditor;

namespace WarStrategy.EditorTools
{
    /// <summary>
    /// Runs the game's self-test suite inside the editor without entering play mode (the simulation does not need
    /// GameObjects):
    ///   Unity.exe -batchmode -nographics -projectPath "War Strategy" -executeMethod WarStrategy.EditorTools.EditorSelfTest.Run [-selftest-only NAME]
    /// The editor exits with code 0 when all tests pass, 1 otherwise.
    /// </summary>
    public static class EditorSelfTest
    {
        public static void Run()
        {
            string filter = null;
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < a.Length; i++)
                if (a[i].ToLowerInvariant() == "-selftest-only") filter = a[i + 1];
            int code = 1;
            try { code = SelfTestRunner.RunSync(filter); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
            EditorApplication.Exit(code);
        }
    }
}
