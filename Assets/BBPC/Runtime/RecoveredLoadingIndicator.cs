using System.Diagnostics;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    // Original LoadingIndicator: DOLocalRotate(0,0,-360) 1 s, loop infinito, lineal, tiempo no escalado.
    public sealed class RecoveredLoadingIndicator : MonoBehaviour
    {
        private void Update() { transform.Rotate(0, 0, -360f * Time.unscaledDeltaTime, Space.Self); }
    }
    // Medicion de arranque: "[BBPC.Boot] paso ms" y "[BBPC.Hitch]" si un frame dura >0.5 s.
    public static class RecoveredBoot
    {
        public static string Last = "inicio";
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        public static long Begin() { return Clock.ElapsedMilliseconds; }
        public static void End(string step, long start)
        {
            long ms = Clock.ElapsedMilliseconds - start; Last = step;
            UnityEngine.Debug.Log("[BBPC.Boot] " + step + " " + ms + " ms (t=" + Clock.ElapsedMilliseconds + ")");
        }
        private static int lastG0, lastG2;
        // Marcas por frame: E=primer Update (orden -32000), F=Update del Frontend, U=ultimo Update (+32000), L=LateUpdate.
        private static long pE, pF, pU, pL, cE, cF, cU, cL, ppL, pEarly, cEarly;
        public static void Early() { pEarly = cEarly; ppL = pL; pE = cE; pF = cF; pU = cU; pL = cL; cE = Clock.ElapsedMilliseconds; cEarly = cE - cL; }
        public static void EndUpdate() { cU = Clock.ElapsedMilliseconds; }
        public static void Late() { cL = Clock.ElapsedMilliseconds; }
        public static void Frame()
        {
            cF = Clock.ElapsedMilliseconds;
            string probe = " E->F(prev)=" + (pF - pE) + " F->U=" + (pU - pF) + " U->L=" + (pL - pU) + " L->E(motor)=" + (cE - pL) + " E->F=" + (cF - cE) + " frame=" + (cE - pE) + " motor(prev)=" + pEarly;
            int g0 = System.GC.CollectionCount(0), g2 = System.GC.CollectionCount(2); long heap = System.GC.GetTotalMemory(false) >> 20;
            // Time.unscaledDeltaTime da saltos de ~5 s sin que el reloj real (Stopwatch) vea ningun frame largo: se reporta como [BBPC.TimeJump], no como hitch.
            long real = System.Math.Max(cE - pE, pEarly); string tag = real > 300 ? "[BBPC.Hitch]" : "[BBPC.TimeJump]";
            if (Time.unscaledDeltaTime > 0.3f || real > 300) UnityEngine.Debug.Log(tag + " frame " + (int)(Time.unscaledDeltaTime * 1000) + " ms; ultimo paso=" + Last + " t=" + Clock.ElapsedMilliseconds + " gc0+" + (g0 - lastG0) + " gc2+" + (g2 - lastG2) + " heap=" + heap + "MB" + probe);
            lastG0 = g0; lastG2 = g2;
        }
    }
}

namespace BBPC.UnityRuntime
{
    [DefaultExecutionOrder(-32000)] public sealed class RecoveredProbeEarly : MonoBehaviour { private void Update() { RecoveredBoot.Early(); } }
    [DefaultExecutionOrder(32000)] public sealed class RecoveredProbeEnd : MonoBehaviour { private void Update() { RecoveredBoot.EndUpdate(); } }
}
