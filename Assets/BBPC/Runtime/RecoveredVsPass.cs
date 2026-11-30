using System;
using System.Collections.Generic;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // VSPassModel / VSPassLevelModel / VSPassRewardModel (dump 6.0.6) leidos de /season -> vs_pass. status: TaskRewardStatus 0 bloqueado, 1 completo (reclamable), 2 recibido.
    public sealed class RecoveredVsPassTask { public string receive_id; public RecoveredTaskReward reward; public int status; }
    public sealed class RecoveredVsPassLevel { public int level, min_exp; public double exp_by_diamond; public RecoveredVsPassTask[] free, premium; }
    public sealed class RecoveredVsPassModel
    {
        public bool is_premium, has_purchased; public int exp; public double exp_by_diamond; public RecoveredVsPassLevel[] level_tasks;
        public bool CanReceivePremium { get { return is_premium || has_purchased; } } // VSPassModel.CanReceivePremiumReward (0x2752484)
    }
    public sealed class RecoveredVsPassExchanged { public int cost, exp; } // VSPassExchangedModel: cost, exp (total)

    // VSPassManager (Singleton): estado local mutable. Se re-parsea cuando /season trae un JSON nuevo; Version sube con cada cambio para que Bar/Dialog se repinten.
    public static class RecoveredVsPassState
    {
        // RewardHelper.DealReward: case 4 = RankHelper.ShieldCount += qty, case 8 = VSStarBoosterModel.count += qty. Suma local sobre la season en memoria (el original no refetchea /season).
        public static void DealRewards(RecoveredSeasonData se, IEnumerable<RecoveredTaskReward> rewards)
        {
            if (se == null || rewards == null) return;
            foreach (var rw in rewards)
            {
                if (rw == null) continue;
                if (rw.type == (int)RecoveredRewardType.StarShield) se.star_shield += rw.quantity; else if (rw.type == (int)RecoveredRewardType.StarBooster) se.star_boost_count += rw.quantity; else continue;
                Debug.Log("[BBPC.VsPass] DealReward type=" + rw.type + " +" + rw.quantity + " -> shield=" + se.star_shield + " booster=" + se.star_boost_count);
            }
        }
        private static string lastRaw; private static RecoveredVsPassModel current;
        public static int Version { get; private set; }
        public static void Touch() { Version++; }

        public static RecoveredVsPassModel Get(RecoveredSeasonData se)
        {
            if (se == null || string.IsNullOrEmpty(se.raw)) return null;
            if (!ReferenceEquals(se.raw, lastRaw))
            {
                lastRaw = se.raw; current = null;
                try
                {
                    string obj = ExtractObject(se.raw, "vs_pass");
                    if (obj != null) { current = SongCatalog.Read<RecoveredVsPassModel>(obj); if (current != null && current.level_tasks == null) current.level_tasks = new RecoveredVsPassLevel[0]; }
                }
                catch (Exception e) { Debug.LogWarning("[BBPC.VsPass] vs_pass no parseado: " + e.Message); current = null; }
                Version++;
                if (current != null) Debug.Log("[BBPC.VsPass] vs_pass exp=" + current.exp + " premium=" + current.is_premium + " purchased=" + current.has_purchased + " levels=" + current.level_tasks.Length + " level=" + CurrentLevel(current) + " hasAnyComplete=" + HasAnyCompleteReward(current));
            }
            return current;
        }

        // Subcadena JSON del objeto "key":{...} (respeta cadenas); null si no existe.
        private static string ExtractObject(string json, string key)
        {
            int k = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal); if (k < 0) return null;
            int i = json.IndexOf('{', k); if (i < 0) return null;
            int depth = 0; bool str = false;
            for (int p = i; p < json.Length; p++)
            {
                char c = json[p];
                if (str) { if (c == '\\') p++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true; else if (c == '{') depth++; else if (c == '}') { depth--; if (depth == 0) return json.Substring(i, p - i + 1); }
            }
            return null;
        }

        // VSPassManager.GetCurrentLevelTask: ultimo nivel con minExp <= exp, si no el primero.
        public static int CurrentIndex(RecoveredVsPassModel m)
        {
            if (m == null || m.level_tasks == null || m.level_tasks.Length == 0) return -1;
            int idx = 0; for (int i = 0; i < m.level_tasks.Length; i++) if (m.level_tasks[i] != null && m.level_tasks[i].min_exp <= m.exp) idx = i;
            return idx;
        }
        public static int CurrentLevel(RecoveredVsPassModel m) { int i = CurrentIndex(m); return i < 0 ? 1 : m.level_tasks[i].level; }
        private static RecoveredVsPassLevel Cur(RecoveredVsPassModel m) { int i = CurrentIndex(m); return i < 0 ? null : m.level_tasks[i]; }
        private static RecoveredVsPassLevel Next(RecoveredVsPassModel m) { int i = CurrentIndex(m); return i >= 0 && i + 1 < m.level_tasks.Length ? m.level_tasks[i + 1] : null; }
        public static bool HasNext(RecoveredVsPassModel m) { return Next(m) != null; }
        public static int CurrentLevelExp(RecoveredVsPassModel m) { var c = Cur(m); return Next(m) == null ? 1 : m.exp - (c != null ? c.min_exp : 0); }
        public static int CurrentLevelTargetExp(RecoveredVsPassModel m) { var n = Next(m); var c = Cur(m); return n == null ? 1 : n.min_exp - (c != null ? c.min_exp : 0); }
        public static int NextRankRequireExp(RecoveredVsPassModel m) { var n = Next(m); return n == null ? 0x7fff : Math.Max(0, n.min_exp - m.exp); }
        public static float DiamondPerExp(RecoveredVsPassModel m) { var c = Cur(m); return c != null ? (float)c.exp_by_diamond : (float)m.exp_by_diamond; }
        public static int NextRankRequireCostDiamond(RecoveredVsPassModel m) { return (int)(DiamondPerExp(m) * NextRankRequireExp(m)); }

        // VSPassManager.HasAnyCompleteReward: algun free (y premium si CanReceivePremiumReward) con status 1.
        public static bool HasAnyCompleteReward(RecoveredVsPassModel m)
        {
            if (m == null || m.level_tasks == null) return false;
            foreach (var l in m.level_tasks)
            {
                if (l == null) continue;
                if (l.free != null) foreach (var t in l.free) if (t != null && t.status == 1) return true;
                if (m.CanReceivePremium && l.premium != null) foreach (var t in l.premium) if (t != null && t.status == 1) return true;
            }
            return false;
        }

        // Tras /battle/exchange: exp total nuevo y las tareas del nivel actual pasan a status 1 (ChangeRewardsStatus; premium solo si CanReceivePremiumReward). No reabre las ya recibidas.
        public static void ApplyExchange(RecoveredVsPassModel m, int totalExp)
        {
            m.exp = totalExp; var c = Cur(m);
            if (c != null)
            {
                if (c.free != null) foreach (var t in c.free) if (t != null && t.status != 2) t.status = 1;
                if (m.CanReceivePremium && c.premium != null) foreach (var t in c.premium) if (t != null && t.status != 2) t.status = 1;
            }
            Version++;
        }

        // VSPassManager.GetRemainingTimeText: "ends_in" + "<color=#FCE840> " + TimeHelper.GetRemainingTimeString(end_ts - ahora) + "</color>"; sin tiempo -> "pass_over".
        public static string RemainingText(RecoveredSeasonData se, long? now)
        {
            if (se == null || se.end_ts <= 0 || !now.HasValue) return "-";
            string time = RecoveredTimeText.RemainingString(se.end_ts - now.Value);
            if (time.Length == 0) return RecoveredLocalization.Text("pass_over", "Pass over");
            return RecoveredLocalization.Text("ends_in", "Ends in") + "<color=#FCE840> " + time + "</color>";
        }
    }
}
