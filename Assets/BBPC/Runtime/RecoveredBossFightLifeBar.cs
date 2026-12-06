using System;
using System.Collections.Generic;

namespace BBPC.UnityRuntime
{
    // Logica pura de BossFightLifeBar (Ghidra _global/BossFightLifeBar.c; traduccion en analysis/agent-reports/explor-bf-lifebar.md, seccion "Traduccion completa").
    // Sin UI: el PlayRoom de BossFight aun no esta portado (sin log real de 1040/1131). Dudosos del explorador: D1 (Count>=3), D2 (maxValue), D3 (river por defecto en asalto), D4, D5 (NaN), D6 (s3>0 sin comprobar), D7.
    public static class RecoveredBossFightLifeBar
    {
        public struct Result { public float max, value; public float? secondX, thirdX, forthX; }

        // winType: 1 OnePlayerScore, 2 ThreePlayerTotalScore (WinConditionType). assaultMode: 0 None, 1 Invade, 2 BeInvaded, 3 GodInvade, 4 GodBeInvaded.
        public static Result UpdateLifeBar(int assaultMode, int winType, float coefficient, int referenceFixScore, int halfReferenceFixScore, int bossScore, string assaultBossID, IEnumerable<KeyValuePair<string, int>> entries, bool dealNormalOnly)
        {
            var list = new List<int>(); int sum = 0, max = 0;
            if (!dealNormalOnly && assaultMode != 0) return Assault(winType, referenceFixScore, halfReferenceFixScore, bossScore, assaultBossID, entries);
            foreach (var kv in entries)
            {
                if (kv.Value < 0 || string.IsNullOrEmpty(kv.Key)) { if (dealNormalOnly) break; return Assault(winType, referenceFixScore, halfReferenceFixScore, bossScore, assaultBossID, entries); } // D4
                list.Add(kv.Value); sum += kv.Value; if (kv.Value > max) max = kv.Value;
            }
            list.Sort();
            int player = winType != 1 ? sum : max; float riverRaw = winType != 1 ? bossScore * 3f : bossScore;
            float rf = coefficient * riverRaw; int river = float.IsInfinity(rf) || float.IsNaN(rf) ? int.MinValue : (int)rf;
            return TypeA(player, river, list, referenceFixScore, halfReferenceFixScore);
        }

        // DealAssaultScore: sin coefficient ni x3; el jefe asaltante (assaultBossID) fija river = su puntuacion y no cuenta como jugador.
        public static Result Assault(int winType, int referenceFixScore, int halfReferenceFixScore, int bossScore, string assaultBossID, IEnumerable<KeyValuePair<string, int>> entries)
        {
            var arr = new List<KeyValuePair<string, int>>(entries); int river = bossScore; // D3: valor por defecto del original no verificado
            if (arr.Count > 0 && arr[0].Key == assaultBossID) river = arr[0].Value;
            var list = new List<int>(); int sum = 0, max = 0;
            foreach (var kv in arr)
            {
                if (kv.Value < 0 || string.IsNullOrEmpty(kv.Key)) break;
                if (kv.Key != assaultBossID) { list.Add(kv.Value); sum += kv.Value; if (kv.Value > max) max = kv.Value; }
            }
            list.Sort();
            int player;
            if (winType == 2) { player = sum; river = (int)(river * 2.5f); } else player = max;
            return TypeA(player, river, list, referenceFixScore, halfReferenceFixScore);
        }

        public static Result TypeA(int player, int river, List<int> scores, int referenceFixScore, int halfReferenceFixScore)
        {
            var r = new Result(); float frac;
            if (player + river == 0 || river - player == 0) { r.max = 1f; r.value = 0.5f; frac = 0.5f; }
            else { r.max = referenceFixScore; r.value = (river - player) + halfReferenceFixScore; frac = r.max != 0f ? r.value / r.max : 0f; } // D2
            float b = (1f - frac) * 700f; int n = scores.Count; // RefreshLife(base, scores)
            if (n >= 3 && n > 2 && scores[2] > 0) // D1
            {
                if (n == 3)
                {
                    float x = b * (1f - (float)scores[0] / scores[2]) + 105f, y = b * (1f - (float)scores[1] / scores[2]) + 70f;
                    x = Math.Min(Math.Max(x, 35f), 700f); y = Math.Max(y, 35f);
                    r.secondX = Math.Min(y, b + 35f); r.thirdX = Math.Min(x, b + 35f);
                }
                else
                {
                    float x = b * (1f - (float)scores[0] / scores[3]) + 140f, y = b * (1f - (float)scores[1] / scores[3]) + 105f, z = b * (1f - (float)scores[2] / scores[3]) + 70f; // D6: s3>0 sin comprobar en el original
                    x = Math.Min(Math.Max(x, 35f), 700f); y = Math.Min(Math.Max(y, 35f), 700f); z = Math.Min(Math.Max(z, 35f), 700f);
                    r.forthX = Math.Min(x, b + 35f); r.thirdX = Math.Min(y, b + 35f); r.secondX = Math.Min(z, b + 35f);
                }
            }
            return r;
        }
    }
}
