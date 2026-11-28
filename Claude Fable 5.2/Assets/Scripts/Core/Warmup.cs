using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace WarStrategy
{
    /// <summary>
    /// Compiles every method of the game up front while the loading screen is shown. The scripting backend is Mono
    /// (JIT): without this the first call of each bigger method costs milliseconds in the middle of a match (the
    /// first AI decision, the first group order, the first explosion), which shows up as single slow frames.
    /// </summary>
    public static class Warmup
    {
        static bool done;
        public static int methods;
        public static float milliseconds;

        public static void JitAll()
        {
            if (done) return;
            done = true;
            long t0 = Stopwatch.GetTimestamp();
            const BindingFlags all = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (Type t in typeof(Warmup).Assembly.GetTypes())
            {
                if (t.IsGenericTypeDefinition || t.IsInterface) continue;
                foreach (MethodInfo m in t.GetMethods(all)) Prepare(m);
                foreach (ConstructorInfo c in t.GetConstructors(all)) Prepare(c);
            }
            milliseconds = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
            Log.Info("Warm-up: " + methods + " methods compiled ahead in " + milliseconds.ToString("F0") + " ms");
        }

        static void Prepare(MethodBase m)
        {
            if (m.IsAbstract || m.ContainsGenericParameters) return;
            if ((m.GetMethodImplementationFlags() & (MethodImplAttributes.InternalCall | MethodImplAttributes.Runtime)) != 0) return;
            if ((m.Attributes & MethodAttributes.PinvokeImpl) != 0) return;
            try
            {
                RuntimeHelpers.PrepareMethod(m.MethodHandle);
                // On Mono asking for the native entry point is what actually triggers the compilation.
                m.MethodHandle.GetFunctionPointer();
                methods++;
            }
            catch (Exception)
            {
                // A method the runtime cannot prepare ahead of time is simply compiled on its first call instead.
            }
        }
    }
}
