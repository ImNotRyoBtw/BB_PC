#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
namespace BBPC.EditorTools
{
    // Uso: Unity -batchmode -quit -executeMethod BBPC.EditorTools.ProfileDump.Run -bbpcRaw <ruta.raw> -bbpcOut <salida.txt> [-bbpcMinFrameMs 300] [-bbpcMinSampleMs 20]
    public static class ProfileDump
    {
        private static string Arg(string name, string def) { var a = Environment.GetCommandLineArgs(); for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1]; return def; }
        public static void Run()
        {
            string raw = Arg("-bbpcRaw", null), outp = Arg("-bbpcOut", "profile_dump.txt");
            float minFrame = float.Parse(Arg("-bbpcMinFrameMs", "300")), minSample = float.Parse(Arg("-bbpcMinSampleMs", "20"));
            var sb = new StringBuilder();
            try { var ty = typeof(ProfilerDriver).Assembly.GetType("UnityEditor.Profiling.ProfilerUserSettings"); var pr = ty.GetProperty("frameCount", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic); pr.SetValue(null, 2000, null); } catch (Exception e) { sb.AppendLine("frameCount reflexion fallo: " + e.Message); } // el historial por defecto (300) descarta los frames del hitch
            if (!ProfilerDriver.LoadProfile(raw, false)) { File.WriteAllText(outp, "LoadProfile fallo"); return; }
            int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
            sb.AppendLine("frames " + first + ".." + last);
            for (int f = first; f <= last; f++)
            {
                float ft; using (var main = ProfilerDriver.GetRawFrameDataView(f, 0)) { if (main == null || !main.valid) continue; ft = main.frameTimeMs; }
                if (ft < minFrame) continue;
                sb.AppendLine("== frame " + f + " " + ft.ToString("F0") + " ms");
                for (int t = 0; t < 64; t++)
                {
                    using (var v = ProfilerDriver.GetRawFrameDataView(f, t))
                    {
                        if (v == null || !v.valid) break;
                        var stack = new System.Collections.Generic.Stack<int>(); // hijos restantes por nivel (muestras en orden de profundidad)
                        for (int i = 0; i < v.sampleCount; i++)
                        {
                            int depth = stack.Count;
                            while (stack.Count > 0 && stack.Peek() == 0) { stack.Pop(); depth = stack.Count; }
                            depth = stack.Count; if (stack.Count > 0) { int r = stack.Pop(); stack.Push(r - 1); }
                            int ch = v.GetSampleChildrenCount(i); if (ch > 0) stack.Push(ch);
                            float ms = v.GetSampleTimeMs(i); if (ms < minSample) continue;
                            sb.AppendLine("  [" + v.threadName + "] " + new string(' ', Math.Min(depth, 12)) + v.GetSampleName(i) + " " + ms.ToString("F1") + " ms");
                        }
                    }
                }
            }
            File.WriteAllText(outp, sb.ToString());
        }
    }
}
#endif
