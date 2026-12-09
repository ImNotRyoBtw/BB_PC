using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    // Precalienta el atlas de las fuentes dinamicas con los (fuente, tamano, estilo) reales de los Text de ui.json/navigation:
    // evita reconstrucciones del atlas (Font.textureRebuilt) en el primer frame de la lista/tienda. Troceado por frames.
    public static class RecoveredFontWarmup
    {
        private const string Chars = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~áéíóúñÁÉÍÓÚÑ¿¡üÜ";
        public static IEnumerator Run(params RecoveredUiData[] sources)
        {
            long t0 = RecoveredHitchDiag.Mark(); int combos = 0; var seen = new HashSet<string>();
            foreach (var data in sources)
            {
                if (data == null || data.scenes == null || data.assets == null) continue;
                var fonts = new Dictionary<string, Font>();
                foreach (var scene in data.scenes) foreach (var o in scene.objects)
                {
                    var t = o.text; if (t == null || string.IsNullOrEmpty(t.font) || t.size <= 0) continue;
                    string key = t.font + "|" + t.size + "|" + t.style; if (!seen.Add(key)) continue;
                    Font f; if (!fonts.TryGetValue(t.font, out f)) { f = null; try { f = RecoveredUiBuilder.Asset<Font>(data, t.font); } catch (Exception) { } fonts[t.font] = f; }
                    if (f == null || !f.dynamic) continue;
                    combos++;
                    // tramos de 12 caracteres, uno por frame: ninguna peticion reconstruye el atlas con todo el juego de caracteres a la vez
                    for (int i = 0; i < Chars.Length; i += 12)
                    {
                        long s = System.Diagnostics.Stopwatch.GetTimestamp();
                        f.RequestCharactersInTexture(Chars.Substring(i, Math.Min(12, Chars.Length - i)), t.size, (FontStyle)t.style);
                        RecoveredHitchDiag.Cost("FontWarmup", s);
                        yield return null;
                    }
                }
            }
            UnityEngine.Debug.Log("[BBPC.Boot] FontWarmup " + combos + " combinaciones fuente/tamano " + ((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency).ToString("F0") + " ms (repartido en frames)");
        }
    }
}
