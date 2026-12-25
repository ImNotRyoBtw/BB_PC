using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Pack = BBPC.UnityRuntime.RecoveredEntryEffectPlayer.Pack;

namespace BBPC.UnityRuntime
{
    // Efectos de entrada con mas de dos jugadores: BaseMultiplayerRoleAssets.CalculateOffsetTs 0x2A492C0 y BaseEntryEffectPresenter._ShowAllPlayerEntryEffect_d__12 0x26FD828
    // (World Boss: WorldBossEntryEffectPresenter._ShowAllPlayerEntryEffect_d__1 0x2A7F508).
    public static class RecoveredRaidEntry
    {
        // GetEntryEffectMetaData 0x2A48D88: el mayor de los normales + el mayor de los "god"; CalculateOffsetTs le suma 1800 ms si hay alguno. Es lo que se retrasan la cuenta atras y la cancion.
        public static long OffsetMs(IEnumerable<List<Pack>> players)
        {
            long normal = 0, god = 0;
            foreach (var l in players) { if (l == null || l.Count == 0) continue; long ms; if (RecoveredEntryEffectVs.Meta(l, out ms)) god = Math.Max(god, ms); else normal = Math.Max(normal, ms); }
            return normal + god < 1 ? 0 : normal + god + 1800;
        }

        // Retrasos de World Boss: 0,15 s por jugador, barajados.
        public static float[] ShuffledDelays(int n)
        {
            var d = new float[n]; for (int i = 0; i < n; i++) d[i] = i * 0.15f;
            for (int i = 0; i < n; i++) { int k = UnityEngine.Random.Range(i, n); var t = d[i]; d[i] = d[k]; d[k] = t; } return d;
        }

        public static IEnumerator Ortho(Camera cam, float to)
        {
            if (cam == null) yield break; float from = cam.orthographicSize; const float sec = 0.3f; // DOOrthoSize, OutQuad
            for (float t = 0f; t < sec; t += Time.unscaledDeltaTime) { float k = 1f - t / sec; cam.orthographicSize = Mathf.LerpUnclamped(from, to, 1f - k * k); yield return null; }
            cam.orthographicSize = to;
        }

        // SetCanvasEnable (BossFight 0x2C05F9C, World Boss 0x2A81A10): apaga el canvas principal y, al encenderlo, su CanvasGroup sube de 0 a 1 en 0,5 s.
        public static IEnumerator Fade(Canvas canvas)
        {
            if (canvas == null) yield break; canvas.enabled = true; CanvasGroup g; if (!canvas.TryGetComponent(out g)) yield break;
            for (float t = 0f; t < 0.5f; t += Time.unscaledDeltaTime) { if (g == null) yield break; float k = 1f - t / 0.5f; g.alpha = 1f - k * k; yield return null; } if (g != null) g.alpha = 1f;
        }
    }
}
