using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    // Detector unico de paradas: hueco real entre Update consecutivos con Stopwatch.GetTimestamp (orden de ejecucion -32000).
    // Registra ProfilerRecorder de marcadores del motor y, en un hueco >300 ms, imprime los 5 mayores del frame anterior.
    [DefaultExecutionOrder(-32000)]
    public sealed class RecoveredHitchDiag : MonoBehaviour
    {
        private static readonly double Ms = 1000.0 / Stopwatch.Frequency;
        private long last, t0; private int frame; private static int fontRebuilds;
        private readonly List<ProfilerRecorder> recs = new List<ProfilerRecorder>();
        private readonly List<string> names = new List<string>();
        private readonly List<long> vals = new List<long>();
        private static int delayFlag = -1; // se resuelve en el hilo principal (persistentDataPath no se puede leer desde otros hilos)
        public static bool DelayCatalog()
        {
            if (delayFlag >= 0) return delayFlag == 1;
            delayFlag = Probe() ? 1 : 0; return delayFlag == 1;
        }
        private static bool Probe()
        {
            return System.IO.File.Exists(System.IO.Path.Combine(Application.persistentDataPath, "bbpc_delay_catalog")) || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-bbpcDelayCatalog") >= 0;
        }
        // Retrasa ~60 s el parse del catalogo en hilo (A/B del diagnostico).
        public static void MaybeDelayCatalog() { try { if (delayFlag == 1) { UnityEngine.Debug.Log("[BBPC.Hitch] parse de catalogo retrasado 60 s (flag)"); System.Threading.Thread.Sleep(60000); } } catch (System.Exception) { } }
        // Costes propios por frame (tag -> ms), volcados junto al hueco: Cost(tag, ticksInicio).
        private static readonly Dictionary<string, double> costs = new Dictionary<string, double>();
        private static readonly Dictionary<string, int> costN = new Dictionary<string, int>();
        public static long Mark() { return Stopwatch.GetTimestamp(); }
        public static void Cost(string tag, long t0)
        {
            double ms = (Stopwatch.GetTimestamp() - t0) * Ms; double v; costs.TryGetValue(tag, out v); costs[tag] = v + ms; int n; costN.TryGetValue(tag, out n); costN[tag] = n + 1;
            if (ms > 50) UnityEngine.Debug.Log("[BBPC.Slow] " + tag + " " + ms.ToString("F0") + " ms (main thread)");
        }
        private static string T() { return (Stopwatch.GetTimestamp() * Ms).ToString("F0"); }
        // La consola del Player (Development Build) se llenaba de diagnostico: 392 textureRebuilt + 312 FontWarmup, cada linea con su traza (13920 de 21583 lineas en el log del usuario del 23-dic). Detalle solo con BBPC_DIAG=1.
        public static readonly bool Verbose = System.Environment.GetEnvironmentVariable("BBPC_DIAG") == "1";
        private void Awake()
        {
            if (!Verbose) Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None); // avisos, errores y excepciones conservan su traza
            t0 = last = Stopwatch.GetTimestamp(); DelayCatalog();
            Font.textureRebuilt += f => { fontRebuilds++; if (Verbose && fontRebuilds <= 400) UnityEngine.Debug.Log("[BBPC.Hitch] Font.textureRebuilt " + (f == null ? "?" : f.name) + " t=" + ((Stopwatch.GetTimestamp() - t0) * Ms).ToString("F0") + " frame=" + Time.frameCount); };
            if (System.Environment.GetEnvironmentVariable("BBPC_WARMUP") == "1") StartCoroutine(WarmShaders());
            UnityEngine.Debug.Log("[BBPC.Hitch] init runInBackground=" + Application.runInBackground + " focused=" + Application.isFocused + " dev=" + UnityEngine.Debug.isDebugBuild + " flagDelay=" + DelayCatalog());
            // Latido en hilo secundario: si tambien se retrasa, el proceso entero se detuvo (CPU/SO/antivirus); si no, bloqueo del hilo principal.
            var hb = new System.Threading.Thread(() => { long p = Stopwatch.GetTimestamp(); while (true) { System.Threading.Thread.Sleep(20); long n2 = Stopwatch.GetTimestamp(); double d = (n2 - p) * Ms; p = n2; if (d > 300) UnityEngine.Debug.Log("[BBPC.Hitch] hilo-latido parado " + d.ToString("F0") + " ms t=" + ((n2 - t0) * Ms).ToString("F0")); } }); hb.IsBackground = true; hb.Start();
            try
            {
                var all = new List<ProfilerRecorderHandle>(); ProfilerRecorderHandle.GetAvailable(all);
                string[] keys = { "Canvas", "GC", "Font", "Text", "Loading", "Gfx", "Integrate", "PersistentManager", "WaitForPresent", "Render", "PlayerLoop", "Semaphore", "Garbage" };
                var sb = new StringBuilder(); int n = 0;
                foreach (var h in all)
                {
                    var d = ProfilerRecorderHandle.GetDescription(h);
                    if (d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds && d.UnitType != ProfilerMarkerDataUnit.Bytes && d.UnitType != ProfilerMarkerDataUnit.Count) continue;
                    bool m = false; foreach (var k in keys) if (d.Name.IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0) { m = true; break; }
                    if (!m || n >= 150) continue;
                    var r = new ProfilerRecorder(h, 1); if (!r.Valid) continue; r.Start(); recs.Add(r);
                    string nm = d.Name + (d.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds ? "" : "[" + d.UnitType + "]"); names.Add(nm); n++; sb.Append(nm).Append('|');
                    if (sb.Length > 1800) { UnityEngine.Debug.Log("[BBPC.Hitch] markers " + sb); sb.Length = 0; }
                }
                UnityEngine.Debug.Log("[BBPC.Hitch] markers(" + n + "/" + all.Count + ") " + sb);
                // Marcadores explicitos del hilo principal (el filtro por palabras clave de arriba deja fuera los importantes).
                string[] want = { "Update.ScriptRunBehaviourUpdate", "Update.ScriptRunDelayedStartupFrame", "PreLateUpdate.ScriptRunBehaviourLateUpdate", "PostLateUpdate.PlayerUpdateCanvases", "Canvas.SendWillRenderCanvases", "Canvas.BuildBatch", "Canvas.GeometryJob", "Layout", "PostLateUpdate.UpdateCanvasRectTransform", "GC.Collect", "Gfx.WaitForPresentOnGfxThread", "Gfx.WaitForGfxCommandsFromMainThread", "Gfx.WaitForRenderThread", "PostLateUpdate.FinishFrameRendering", "Camera.Render", "UpdateScreenManagerAndInput", "PostLateUpdate.PresentAfterDraw", "Loading.UpdatePreloading", "Loading.ReadObject", "Loading.AsyncRead", "Shader.CreateGPUProgram", "Shader.ParseThreaded", "Shader.Compile", "TextGenerator.Populate", "Font.CacheGlyph", "Font.RebuildAtlas", "Texture2D.Apply", "Texture2D.LoadImage", "Mesh.UploadMeshData", "Gfx.CreateTexture", "Gfx.UploadTexture", "Gfx.CreateBuffer", "Gfx.CreateGraphicsPipelineState", "Gfx.CreateShader", "Gfx.CreateProgram", "Application.UnloadUnusedAssets", "Resources.UnloadUnusedAssets", "GarbageCollector.Collect", "Rendering.CreateShaderVariant" };
                var cats = new[] { ProfilerCategory.Internal, ProfilerCategory.Render, ProfilerCategory.Gui, ProfilerCategory.Scripts, ProfilerCategory.Loading, ProfilerCategory.Memory, ProfilerCategory.Animation, ProfilerCategory.Audio, ProfilerCategory.Lighting };
                var got = new StringBuilder(); var have = new HashSet<string>(names);
                foreach (var w in want) foreach (var c in cats)
                {
                    if (have.Contains(w)) break;
                    var r = new ProfilerRecorder(c, w, 1); if (!r.Valid) { r.Dispose(); continue; } r.Start(); recs.Add(r); names.Add(w); have.Add(w); got.Append(w).Append('|'); break;
                }
                UnityEngine.Debug.Log("[BBPC.Hitch] markers explicitos " + got);
            }
            catch (System.Exception e) { UnityEngine.Debug.Log("[BBPC.Hitch] profiler no disponible: " + e.Message); }
        }
        // Experimento (BBPC_WARMUP=1): precalienta shaders durante el splash y mide cuanto cuesta.
        private System.Collections.IEnumerator WarmShaders()
        {
            yield return new WaitForSeconds(2f);
            long t = Stopwatch.GetTimestamp(); Shader.WarmupAllShaders();
            UnityEngine.Debug.Log("[BBPC.Hitch] WarmupAllShaders " + ((Stopwatch.GetTimestamp() - t) * Ms).ToString("F0") + " ms");
        }
        private void Update()
        {
            long now = Stopwatch.GetTimestamp(); double gap = (now - last) * Ms; last = now; frame++;
            string cs = ""; if (costs.Count > 0) { var sc = new StringBuilder(" costes:"); foreach (var kv in costs) sc.Append(' ').Append(kv.Key).Append('=').Append(kv.Value.ToString("F0")).Append("ms/").Append(costN[kv.Key]); cs = sc.ToString(); costs.Clear(); costN.Clear(); }
            if (gap <= (UnityEngine.Debug.isDebugBuild ? 100 : 300) || frame < 3) return; // build normal: solo hitches grandes
            vals.Clear(); for (int i = 0; i < recs.Count; i++) vals.Add(recs[i].Valid ? recs[i].LastValue : 0);
            var sb = new StringBuilder();
            for (int k = 0; k < 9; k++)
            {
                int bi = -1; long bv = 0; for (int i = 0; i < vals.Count; i++) if (vals[i] > bv) { bv = vals[i]; bi = i; }
                if (bi < 0) break; sb.Append(names[bi]).Append('=').Append(names[bi].EndsWith("]") ? bv.ToString() : (bv / 1000000.0).ToString("F1") + "ms").Append(' '); vals[bi] = 0;
            }
            UnityEngine.Debug.Log("[BBPC.Hitch] gap=" + gap.ToString("F0") + " ms t=" + ((now - t0) * Ms).ToString("F0") + " frame=" + frame + " unscaledDt=" + (int)(Time.unscaledDeltaTime * 1000) + " rib=" + Application.runInBackground + " focus=" + Application.isFocused + " paso=" + RecoveredBoot.Last + " top: " + sb + cs);
        }
        private void OnApplicationFocus(bool f) { UnityEngine.Debug.Log("[BBPC.Hitch] focus=" + f + " tms=" + ((Stopwatch.GetTimestamp() - t0) * Ms).ToString("F0") + " rib=" + Application.runInBackground); }
        private void OnApplicationPause(bool p) { UnityEngine.Debug.Log("[BBPC.Hitch] pause=" + p + " tms=" + ((Stopwatch.GetTimestamp() - t0) * Ms).ToString("F0")); }
    }
}
