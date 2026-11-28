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
        public static void Frame()
        {
            if (Time.unscaledDeltaTime > 0.5f) UnityEngine.Debug.Log("[BBPC.Hitch] frame " + (int)(Time.unscaledDeltaTime * 1000) + " ms; ultimo paso=" + Last + " t=" + Clock.ElapsedMilliseconds);
        }
    }
}
