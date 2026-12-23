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
        private static Font TryAsset(RecoveredUiData d, string id) { try { return RecoveredUiBuilder.Asset<Font>(d, id); } catch (Exception) { return null; } }
        // Packs de UI ya convertidos primero (fuentes de tienda/VS: tamanos 50/19 del pack de tienda reconstruian el atlas al abrirla), luego ui.json y navigation.
        public static IEnumerator RunAll(params RecoveredUiData[] main)
        {
            yield return null; yield return null;
            foreach (var key in RecoveredUiPacks.AllPackKeys())
            {
                var d = RecoveredUiPacks.Load(new RemoteSongFile { md5 = key }); // un pack por frame (el parse del pack.json es sincrono)
                yield return null;
                if (d != null) yield return Run(d);
            }
            yield return Run(main);
        }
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
                    Font f;
                    if (!fonts.TryGetValue(t.font, out f))
                    {
                        f = null; UiAsset fa = null; foreach (var a in data.assets) if (a.id == t.font) { fa = a; break; }
                        long lf = System.Diagnostics.Stopwatch.GetTimestamp();
                        if (fa != null && !string.IsNullOrEmpty(fa.resource) && !fa.resource.StartsWith("file:", StringComparison.Ordinal))
                        { var rq = Resources.LoadAsync<Font>(fa.resource); while (!rq.isDone) yield return null; f = rq.asset as Font; } // carga de la fuente sin bloquear
                        else if (fa != null) f = TryAsset(data, t.font);
                        if (RecoveredHitchDiag.Verbose) UnityEngine.Debug.Log("[BBPC.Boot] FontWarmup fuente " + (fa == null ? t.font : fa.resource) + " " + ((System.Diagnostics.Stopwatch.GetTimestamp() - lf) * 1000.0 / System.Diagnostics.Stopwatch.Frequency).ToString("F0") + " ms");
                        fonts[t.font] = f;
                    }
                    if (f == null || !f.dynamic) continue;
                    combos++;
                    // tramos de 12 caracteres, uno por frame: ninguna peticion reconstruye el atlas con todo el juego de caracteres a la vez
                    int chunk = t.size >= 100 ? 2 : t.size >= 60 ? 4 : 12;
                    for (int i = 0; i < Chars.Length; i += chunk)
                    {
                        // pausa mientras el jugador interactua (el atlas se calienta solo en reposo)
                        while (Input.anyKey || Input.GetMouseButton(0) || Input.mouseScrollDelta.sqrMagnitude > 0f || Time.unscaledDeltaTime > 0.05f) yield return null;
                        long s = System.Diagnostics.Stopwatch.GetTimestamp();
                        f.RequestCharactersInTexture(Chars.Substring(i, Math.Min(chunk, Chars.Length - i)), t.size, (FontStyle)t.style);
                        RecoveredHitchDiag.Cost("FontWarmup size=" + t.size + " style=" + t.style, s);
                        yield return null;
                    }
                }
            }
            if (RecoveredHitchDiag.Verbose) UnityEngine.Debug.Log("[BBPC.Boot] FontWarmup " + combos + " combinaciones fuente/tamano " + ((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency).ToString("F0") + " ms (repartido en frames)");
        }
    }
}
