using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    // VersusPanel.LoadData (_LoadData_d__14.MoveNext 0x274C6A0, InitStatue 0x274B16C): al abrir la pagina VS se desactivan todos los paneles hijos y se activa UNO segun el resultado de pedir la temporada:
    //   requestResult != 0 -> ErrorPanel (VSErrorPanel.HandlingErrors: texto i18n segun VSRequestResult, boton "vs_update" si OLD_VERSION(4), si no "retry"; el boton repite LoadData).
    //   open_condition (VSSeasonOpenCondition: need_round > current_round) -> NeedPlayPanel (VSNeedPlayPanel.RefreshRoundOpen(need,current): "leaderboard_unlock_(1|more)" con need-current, slider current/need, texto "current/need").
    //   si no -> NormalPanel (+ PreSeason/ComeSoon, no tocados aqui). SHStartPanel (VSWaitStartPanel, sin logica propia) solo si AppConfigManager.SHMS: flag no grabado en LogReal606 (solo la clave "shms"), no se activa.
    // GoToPlayButton: _Start_b__6_0 = Tracker battle_mode/prepare_page/click_go_to_play + goToPlayAction (VersusPanel.goToPlayNormalGames, campo sin asignar en el decompilado) -> solo se registra.
    public static class RecoveredVsPanelStates
    {
        public static string Sim; // solo -bbpc-driver: "needplay" | "error" | "wait"
        private static string lastSig;

        public static string ErrorKey(int result)
        {
            switch (result)
            {
                case 1: case 3: case 5: case 6: return "vs_network_error";
                case 2: return "vs_no_internet_error";
                case 4: return "vs_version_error";
                case 7: case 8: return "vs_no_storage_error";
                case 10: return "operation_too_often";
                case 11: return "signed_in_other_device";
                default: return "vs_unknown_error";
            }
        }

        private static bool OpenCondition(RecoveredSeasonData se, out int need, out int current)
        {
            need = current = 0; if (se == null || string.IsNullOrEmpty(se.raw)) return false;
            try
            {
                object o; var d = RecoveredConfiguration.Parse(se.raw).Values; if (!d.TryGetValue("open_condition", out o)) return false;
                var c = o as Dictionary<string, object>; object a, b; if (c == null || !c.TryGetValue("need_round", out a) || !c.TryGetValue("current_round", out b)) return false;
                need = Convert.ToInt32(a, System.Globalization.CultureInfo.InvariantCulture); current = Convert.ToInt32(b, System.Globalization.CultureInfo.InvariantCulture); return true;
            }
            catch (Exception) { return false; }
        }

        private static void Set(RecoveredUiTree page, string name, bool on) { var g = page.Find(name); if (g != null && g.activeSelf != on) g.SetActive(on); }
        private static Text TextAt(RecoveredUiTree page, string panel, string path) { var g = page.Find(panel); var t = g != null ? g.transform.Find(path) : null; return t != null ? t.GetComponent<Text>() : null; }

        private static bool testDone; // solo pruebas: el panel sintetico/forzado se muestra una vez
        public static void Apply(RecoveredUiTree page, RecoveredSeasonData se, int result, Action<int> retry)
        {
            if (page == null) return;
            int need, current; bool cond = OpenCondition(se, out need, out current);
            string sim = Debug.isDebugBuild ? Sim : null;
            if (sim == "error") result = 3; else if (sim == "needplay" && !(cond && need > current)) { cond = true; need = 5; current = 2; }
            if (result == 0 && se == null && sim == null) return; // aun sin temporada: no se decide
            // VersusPanel.LoadData (0x274C6A0, tras la temporada OK): VSGameManager.CurrentSeasonModel.prev (VSPrevSeason) y RankHelper.GetShowPrevRank(prev.season_id) != 1 -> PreSeasonRankPanel.RefreshData(prev) + SetActive(true) y NO se llama VSNormalPanel.LoadData.
            int psId, psRank, psStar, psLevel; string psTitle; bool hasPrev = PrevSeason(se, out psId, out psTitle, out psRank, out psStar, out psLevel);
            bool testPrev = Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_TEST_PREVSEASON") == "1"; // solo pruebas: ignora/no escribe __SHOW_PREV_SEASON_RANK__
            if (!hasPrev && testPrev) { psId = Math.Max(1, se.season_id - 1); psRank = 300; psLevel = 2; psStar = 3; psTitle = ""; hasPrev = true; Debug.Log("[BBPC.VsPanel] TEST: prev_season sintetico (la cuenta no tiene)"); } // solo pruebas
            bool showPrev = hasPrev && (testPrev ? !testDone : PlayerPrefs.GetInt("__SHOW_PREV_SEASON_RANK__" + psId, -1) != 1);
            string sig = result + "|" + (result == 0 && cond ? need + "/" + current : "-") + "|" + sim + "|" + (showPrev ? "prev" + psId : "-");
            if (sig == lastSig) return; lastSig = sig;
            bool error = result != 0, needPlay = !error && cond && need > current, wait = !error && !needPlay && sim == "wait";
            bool pre = showPrev && !error && !needPlay && !wait;
            Set(page, "NormalPanel", !error && !needPlay && !wait && !pre); Set(page, "PreSeasonRankPanel", pre); Set(page, "NeedPlayPanel", needPlay); Set(page, "ErrorPanel", error); Set(page, "SHStartPanel", wait);
            if (error)
            {
                var et = TextAt(page, "ErrorPanel", "ErrorText"); if (et != null) et.text = RecoveredLocalization.Text(ErrorKey(result), "");
                var bt = TextAt(page, "ErrorPanel", "RetryButton/Text"); if (bt != null) bt.text = RecoveredLocalization.Text(result == 4 ? "vs_update" : "retry", result == 4 ? "Update" : "Retry");
                var rb = page.Find("RetryButton"); var b = rb != null ? rb.GetComponent<Button>() : null;
                if (b != null) { b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { lastSig = null; Debug.Log("[BBPC.VsPanel] retry result=" + result + (result == 4 ? " (abrir tienda: no portado)" : "")); if (retry != null) retry(result); }); }
                Debug.Log("[BBPC.VsPanel] ErrorPanel result=" + result + " key=" + ErrorKey(result));
            }
            else if (needPlay)
            {
                int rem = need - current;
                var rt = TextAt(page, "NeedPlayPanel", "OpenRoundText");
                if (rt != null) rt.text = RecoveredLocalization.Text(rem < 2 ? "leaderboard_unlock_1" : "leaderboard_unlock_more", "").Replace("_$$_", "<color='#DC29A8'>" + rem + "</color>");
                var os = page.Find("OpenScoreText"); if (os != null) os.SetActive(false);
                var sl = page.Find("NumSlider"); if (sl != null) { sl.SetActive(true); var s = sl.GetComponent<Slider>(); if (s != null) { s.minValue = 0; s.maxValue = 1; s.value = (float)current / need; } var nt = sl.transform.Find("NumText"); if (nt != null) nt.GetComponent<Text>().text = current + "/" + need; }
                var gb = page.Find("GoToPlayButton"); var g = gb != null ? gb.GetComponent<Button>() : null;
                if (g != null) { g.transition = Selectable.Transition.None; g.onClick.RemoveAllListeners(); g.onClick.AddListener(() => Debug.Log("[BBPC.VsPanel] click_go_to_play (goToPlayAction sin asignar en el original)")); }
                Debug.Log("[BBPC.VsPanel] NeedPlayPanel need=" + need + " current=" + current);
            }
            else if (wait) Debug.Log("[BBPC.VsPanel] SHStartPanel (simulado)");
            else if (pre) ShowPreSeason(page, psId, psTitle, psRank, psLevel, psStar, testPrev);
            else Debug.Log("[BBPC.VsPanel] NormalPanel");
        }

        // VSPrevSeason: prev_season {season_id, title, rank_info{rank, level?, star}} del GET battle/season (CurrentSeasonModel+0x48).
        private static bool PrevSeason(RecoveredSeasonData se, out int sid, out string title, out int rank, out int star, out int level)
        {
            sid = rank = star = 0; level = 3; title = ""; if (se == null || string.IsNullOrEmpty(se.raw)) return false;
            try
            {
                object o; var d = RecoveredConfiguration.Parse(se.raw).Values; if (!d.TryGetValue("prev_season", out o)) return false;
                var p = o as Dictionary<string, object>; if (p == null) return false; object v;
                if (p.TryGetValue("season_id", out v)) sid = Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture); if (p.TryGetValue("title", out v) && v != null) title = v.ToString();
                var ri = p.TryGetValue("rank_info", out v) ? v as Dictionary<string, object> : null; if (ri == null) return false;
                if (ri.TryGetValue("rank", out v)) rank = Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture);
                if (ri.TryGetValue("star", out v)) star = Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture);
                if (ri.TryGetValue("level", out v) && v != null) level = Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture); // nulo -> 3 (RefreshData)
                return sid > 0;
            }
            catch (Exception) { return false; }
        }

        private static Transform Sub(Transform t, string n) { if (t == null) return null; foreach (Transform c in t) { if (c.name == n) return c; var r = Sub(c, n); if (r != null) return r; } return null; }

        // PreSeasonRankPanel.RefreshData(prev): SeasonText = GetTitleI18NText(season_id, title); RankText = GetRankI18NText(rank, level ?? 3); NumberText = star; RankImageComponent = sprite del rango;
        // RankEffectController.TryActivityEffect(rank). ContinueButton (VersusPanel.<Start>b__10_1): panel off, SetShowPrevRank(season_id, 1), VSNormalPanel.LoadData (NormalPanel visible).
        private static void ShowPreSeason(RecoveredUiTree page, int sid, string title, int rank, int level, int star, bool testOnly)
        {
            var g = page.Find("PreSeasonRankPanel"); if (g == null) { Debug.LogWarning("[BBPC.VsPanel] PreSeasonRankPanel ausente en la pagina"); return; }
            var root = g.transform;
            var st = Sub(root, "SeasonText"); if (st != null && st.TryGetComponent<Text>(out var stx)) { string t = RecoveredLocalization.Text("vs_season_num", "Season _$$_").Replace("_$$_", sid.ToString()); if (!string.IsNullOrEmpty(title)) t += "-" + title; stx.text = t; }
            var rt = Sub(root, "RankText"); if (rt != null && rt.TryGetComponent<Text>(out var rtx)) rtx.text = RecoveredRankChange.RankText(rank, level);
            var nt = Sub(root, "NumberText"); if (nt != null && nt.TryGetComponent<Text>(out var ntx)) ntx.text = star.ToString();
            var ri = Sub(root, "RankImageComponent"); var sp = Resources.Load<Sprite>("Recovered606/Sprites/RankIcon_" + RecoveredVsHome.RankIconName(rank, level));
            if (ri != null && sp != null && ri.TryGetComponent<Image>(out var rim)) rim.sprite = sp;
            var rec = Sub(root, "RankEffectController"); if (rec != null && rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(rec, rank); } catch (Exception e) { Debug.LogWarning("[BBPC.VsPanel] efecto de rango: " + e.Message); } }
            var cb = Sub(root, "ContinueButton"); var b = cb != null ? cb.GetComponent<Button>() : null;
            if (b != null)
            {
                b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners();
                b.onClick.AddListener(() =>
                {
                    RecoveredSoundManager.PlayOneShot("SE_Tap");
                    g.SetActive(false); if (!testOnly) { PlayerPrefs.SetInt("__SHOW_PREV_SEASON_RANK__" + sid, 1); PlayerPrefs.Save(); } else { testDone = true; lastSig = null; }
                    Set(page, "NormalPanel", true); Debug.Log("[BBPC.VsPanel] PreSeasonRankPanel continuar season=" + sid);
                });
            }
            Debug.Log("[BBPC.VsPanel] PreSeasonRankPanel season=" + sid + " rank=" + rank + " level=" + level + " star=" + star + " title=" + title);
        }
    }
}
