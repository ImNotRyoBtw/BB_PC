using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Entrada de la lista de jugadores del resultado de World Boss y 3v3: PlayerResultScrollerAnimation._DoAnimation_d__13 (0x2A697F0) + PlayerResultCellAnimation.DoAnimation (0x2A68760).
    // De la ultima celda a la primera, las 3 primeras lentas; tiempos del typetree de level18 y de android_S28_config_teamvs (iguales).
    internal static class RecoveredResultList
    {
        private const float QuickInterval = 0.2f, QuickMove = 0.5f, SlowInterval = 0.5f, SlowMove = 0.5f, ReferenceScreenX = 1536f;

        internal static IEnumerator Animate(MonoBehaviour host, ScrollRect scroll, List<Transform> cells, Func<bool> alive)
        {
            int n = cells.Count; var rts = new List<RectTransform>(); foreach (var c in cells) rts.Add((RectTransform)c.Find("Parent"));
            var x0 = new float[n]; for (int i = 0; i < n; i++) { x0[i] = rts[i].anchoredPosition.x; rts[i].gameObject.SetActive(false); } // PlayerResultCellAnimation.Start 0x2A68734: Parent apagado
            if (scroll != null) scroll.verticalNormalizedPosition = 0f; // empieza abajo
            for (int i = n - 1; i >= 0 && alive(); i--)
            {
                bool slow = i < 3; float interval = slow ? SlowInterval : QuickInterval, move = slow ? SlowMove : QuickMove;
                yield return EnsureInRange(scroll, ((RectTransform)cells[0]).sizeDelta.y, i, interval, alive);
                if (!alive()) yield break;
                host.StartCoroutine(CellIn(rts[i], x0[i], move, alive)); yield return new WaitForSecondsRealtime(interval);
            }
        }

        // Parent activo, x += referenceScreenX -> DOAnchorPosX(original, moveTs) y, al llegar, SE_Worldboss_Rank (AppendCallback _DoAnimation_b__9_0 0x2A689A8)
        private static IEnumerator CellIn(RectTransform rt, float x0, float dur, Func<bool> alive)
        {
            rt.gameObject.SetActive(true); rt.anchoredPosition = new Vector2(x0 + ReferenceScreenX, rt.anchoredPosition.y); float t = 0;
            while (t < dur && alive()) { t += Time.unscaledDeltaTime; rt.anchoredPosition = new Vector2(Mathf.Lerp(x0 + ReferenceScreenX, x0, OutQuad(t / dur)), rt.anchoredPosition.y); yield return null; }
            if (!alive()) yield break;
            rt.anchoredPosition = new Vector2(x0, rt.anchoredPosition.y); RecoveredSoundManager.PlayOneShot("SE_Worldboss_Rank");
        }

        // EnsureInRange 0x2A69530: desplaza el Content para que la celda quede dentro del viewport
        private static IEnumerator EnsureInRange(ScrollRect scroll, float h, int idx, float dur, Func<bool> alive)
        {
            if (scroll == null || scroll.content == null || scroll.viewport == null) yield break;
            float view = scroll.viewport.rect.height, y0 = scroll.content.anchoredPosition.y, y = y0;
            if (idx * h < y0) y = idx * h; else if ((idx + 1) * h > y0 + view) y = (idx + 1) * h - view;
            y = Mathf.Clamp(y, 0f, Mathf.Max(0f, scroll.content.rect.height - view)); if (Mathf.Abs(y - y0) < 0.5f) yield break;
            float t = 0; while (t < dur && alive()) { t += Time.unscaledDeltaTime; scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, Mathf.Lerp(y0, y, OutQuad(t / dur))); yield return null; }
            if (alive()) scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, y);
        }

        private static float OutQuad(float k) { k = 1f - Mathf.Clamp01(k); return 1f - k * k; } // DOTween: ease por defecto

        // WinParticleEffect._ShowWinParticles_d__1 (0x2A6B7AC): 0,5 s, SE_Win_Arena, 0,05 s, WinParticle1..4 con 0,34 / 0,34 / 0,385 s entre ellas
        internal static IEnumerator WinParticles(Transform host, Func<bool> alive)
        {
            yield return new WaitForSecondsRealtime(0.5f); if (!alive()) yield break;
            RecoveredSoundManager.PlayOneShot("SE_Win_Arena"); yield return new WaitForSecondsRealtime(0.05f);
            float[] gap = { 0.34f, 0.34f, 0.385f, 0f };
            for (int i = 1; i <= 4 && alive(); i++)
            {
                var par = host != null ? host.Find("WinParticle" + i) : null;
                if (par != null)
                {
                    par.gameObject.SetActive(true); foreach (Transform c in par) c.gameObject.SetActive(false);
                    var h = new GameObject("BBPC_WinFx" + i, typeof(RectTransform)); h.layer = par.gameObject.layer; h.transform.SetParent(par, false);
                    var rt = (RectTransform)h.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.anchoredPosition = Vector2.zero; rt.sizeDelta = Vector2.zero; rt.localScale = Vector3.one;
                    try { h.AddComponent<RecoveredRankFx>().Build("win", null, i == 4 ? 240f : 120f); } catch (Exception e) { Debug.LogWarning("[BBPC.ResultList] WinParticle" + i + ": " + e.Message); }
                }
                if (gap[i - 1] > 0) yield return new WaitForSecondsRealtime(gap[i - 1]);
            }
        }
    }
}
