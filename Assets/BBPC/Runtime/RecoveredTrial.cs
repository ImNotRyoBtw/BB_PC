using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Modo Trial ("Trial Of God"). Entrada: battle/season data.battle_1v1_entry.summon_entry.trial (TrialEntryModel: status 1 espera, 2 Prepare, 3 Play).
    // TrialManager.UpdateFromModel (Ghidra 0x2ABCDEC): status 3 -> PlayStateViewModel, 2 -> PrepareStateViewModel, otro -> WaitingForOpen.
    // TrialPopupRegistry (prioridad 5, VSPopupManager): estado Play, end_ts > ahora, finish < target, id distinto del ultimo (Pref.Trial.last.popup.trial.id) o pasadas 24 h
    // (Pref.Trial.last.popup.shown.timestamp) -> TrialPopupDialog (pack trialdialog e8e97c15...). NO portado: TrialPrepare (flujo God sin evidencia de red), comparacion de rango de ShouldShow.
    public sealed class RecoveredTrial : MonoBehaviour
    {
        public const string DialogPack = "e8e97c15714542e4d5ff6cb8c6aacf3e";
        public const string PrefId = "Pref.Trial.last.popup.trial.id", PrefTs = "Pref.Trial.last.popup.shown.timestamp";
        [Serializable] public class Reward { [System.Runtime.Serialization.OptionalField] public int type, quantity; }
        [Serializable] public class Entry { [System.Runtime.Serialization.OptionalField] public string trial_id; [System.Runtime.Serialization.OptionalField] public int status, target, finish; [System.Runtime.Serialization.OptionalField] public long end_ts; [System.Runtime.Serialization.OptionalField] public Reward[] remaining_rewards; [NonSerialized] public int min_rank = 800; }
        public class Summon { public Entry trial; public int min_rank; }
        public class Battle { public Summon summon_entry; }
        public class Data { public Battle battle_1v1_entry; }
        public class Env { public int status; public Data data; }

        public static RecoveredTrial Current { get; private set; }
        private RecoveredFrontend fe; private Entry entry; private RecoveredUiTree dlg;

        // Sim (Development): entrada grabada (season LOG_NET_v3 l.108, status 3) con end_ts = ahora + 2 dias; ignora las Pref de ultimo popup.
        public static void OfferSim(RecoveredFrontend f, bool toList = false)
        {
            var e = JsonUtility.FromJson<Entry>(System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/trial_entry.json")));
            e.end_ts = (f.Services.CurrentServerTimestamp ?? 0) + 172800000L; if (toList) RecoveredTrialList.Open(f, e); else Open(f, e);
        }

        public static void OfferSimPrepare(RecoveredFrontend f)
        {
            var e = JsonUtility.FromJson<Entry>(System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/trial_entry.json")));
            e.status = 2; e.end_ts = (f.Services.CurrentServerTimestamp ?? 0) + 172800000L; Open(f, e);
        }

        public static Entry FromSeason(RecoveredFrontend f)
        {
            var s = f.Services; if (s.Season == null || string.IsNullOrEmpty(s.Season.raw)) return null;
            var env = SongCatalog.Read<Env>(s.Season.raw); var d = env != null ? env.data : null;
            var se0 = d != null && d.battle_1v1_entry != null ? d.battle_1v1_entry.summon_entry : null; var tr = se0 != null ? se0.trial : null;
            if (tr != null) tr.min_rank = se0.min_rank; // TrialPopupRegistry.ShouldShow: umbral = VSSeasonModel.Battle1v1Entry.SummonEntry.MinRank (Ranks)
            return tr;
        }

        // Enganche de VsPopupQueue (registry Trial, prioridad 5).
        public static IEnumerator PopupFlow(RecoveredFrontend f)
        {
            var e = FromSeason(f); long? now = f.Services.CurrentServerTimestamp; if (e == null || now == null) yield break;
            Debug.Log("[BBPC.Trial] season trial id=" + e.trial_id + " status=" + e.status + " end=" + e.end_ts + " finish=" + e.finish + "/" + e.target);
            if (e.status == 2 && e.end_ts > now.Value) { Open(f, e); yield return null; while (Current != null) yield return null; yield break; } // TrialPreparePopupRegistry (prio 4): sin la comparacion de rango/pick_status del original
            if (e.status != 3 || e.end_ts <= now.Value || e.finish >= e.target) yield break;
            { var sv = f.Services.Season; int myRank = sv != null && sv.player_rank >= 0 ? sv.player_rank : 100; if (myRank < e.min_rank) { Debug.Log("[BBPC.Trial] popup no mostrado: rango " + myRank + " < min_rank " + e.min_rank); yield break; } } // ShouldShow: rango del jugador (defecto 100) < MinRank (defecto 800) -> false
            long last; long.TryParse(PlayerPrefs.GetString(PrefTs, "0"), out last);
            if (PlayerPrefs.GetString(PrefId, "") == e.trial_id && now.Value - last < 86400001L) yield break;
            PlayerPrefs.SetString(PrefId, e.trial_id); PlayerPrefs.SetString(PrefTs, now.Value.ToString()); PlayerPrefs.Save();
            Open(f, e); yield return null;
            while (Current != null) yield return null;
        }

        public static void Open(RecoveredFrontend f, Entry e)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.Trial"); go.transform.SetParent(f.transform, false);
            var c = go.AddComponent<RecoveredTrial>(); c.fe = f; c.entry = e; Current = c;
            try { c.ShowPopup(); } catch (Exception ex) { Debug.LogWarning("[BBPC.Trial] popup fallo: " + ex); Destroy(go); Current = null; }
        }

        private Transform Parent { get { return fe.Navigation.Pages[MainPage.Versus].Root.transform; } }

        // TrialPopupDialog.Start: Tracker god_trial_window/show; Refresh(remaining, rewards): RemainingTime = I18N("ends_in") + " " + GetRemainingTimeString(end_ts - ahora); RewardDisplay por premio.
        private void ShowPopup()
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = DialogPack }); if (pack == null) throw new InvalidOperationException("pack ausente: " + RecoveredUiPacks.LastError);
            bool prep = entry.status == 2; var sc = Array.Find(pack.scenes, x => x.name == (prep ? "TrialPreparePopupDialog" : "TrialPopupDialog")); if (sc == null) throw new InvalidOperationException("escena ausente");
            dlg = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); var root = dlg.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
            RecoveredShopDialogs.Layer(root, 900);
            long now = fe.Services.CurrentServerTimestamp ?? 0;
            Text(dlg.Find("RemainingTime"), RecoveredLocalization.Text("ends_in", "Ends in") + " " + RecoveredTimeText.RemainingString(entry.end_ts - now));
            Debug.Log("[BBPC.Trial] Tracker battle_mode/god_trial_window/show; recompensas=" + (entry.remaining_rewards != null ? entry.remaining_rewards.Length : 0));
            if (!prep) FillRewards(fe, dlg.Find("RewardParent"), entry.remaining_rewards, false, true);
            Wire("Close", Dismiss);
            if (prep) { Wire("OK", () => { Debug.Log("[BBPC.Trial] TrialPreparePopup OK -> ShowGodPrepareRoom (flujo God no portado: sin evidencia de red)"); Dismiss(); }); return; }
            Wire("OK", () => { Debug.Log("[BBPC.Trial] Tracker battle_mode/god_trial_window/click_go -> ShowPlayerSongList"); Dismiss(); RecoveredTrialList.Open(fe, entry); });
        }

        public const string CellPack = "7a1e0c3ad4f84b6a9e3d5c7b1f2a4d60", ListPack = "7a1e0c32d4f84b6a9e3d5c7b1f2a4d60", ResultPack = "7a1e0c37d4f84b6a9e3d5c7b1f2a4d60", HudPack = "7a1e0c3bd4f84b6a9e3d5c7b1f2a4d60", LoadingPack = "7a1e0c3cd4f84b6a9e3d5c7b1f2a4d60";

        // RewardDisplay del original = prefab TrialReward / TrialRewardSmall (sharedassets32): hijos diamond (tipo 1), shield (KeepStar, 4), booster (StarBooster, 8) con Image + Quantity "xN".
        public static void FillRewards(RecoveredFrontend fe, GameObject parent, Reward[] rewards, bool small, bool display = false, bool fit = false)
        {
            if (parent == null || rewards == null) return;
            bool onlyTrialTypes = true; foreach (var rw0 in rewards) if (rw0.type != 1 && rw0.type != 4 && rw0.type != 8) onlyTrialTypes = false;
            // Popup (no small): el original instancia el prefab TrialReward (RewardDisplay con vistas diamond/shield/booster, 123,85 x 93 en el bundle trialdialog); solo si hay otros tipos se usa RewardDisplay generico con celda de 93.
            if (display && !(onlyTrialTypes && !small))
            {
                float cs = small ? 80f : 93f;
                foreach (var rw in rewards) RecoveredRewardDisplay.Create(fe, parent.transform, new RecoveredTaskReward { type = rw.type, quantity = rw.quantity }, cs, true); return;
            } // RewardDisplay original (componente reutilizable)
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = CellPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == (small ? "TrialRewardSmall" : "TrialReward")) : null; if (sc == null) { Debug.LogWarning("[BBPC.Trial] TrialReward ausente"); return; }
            foreach (var rw in rewards)
            {
                string kind = rw.type == 1 ? "diamond" : rw.type == 4 ? "shield" : rw.type == 8 ? "booster" : null; if (kind == null) { Debug.Log("[BBPC.Trial] premio tipo " + rw.type + " sin vista en TrialReward"); continue; }
                var t = RecoveredUiBuilder.Build(pack, sc, parent.transform, fe.PortraitCamera);
                var prefab = t.Root.transform.childCount > 0 ? t.Root.transform.GetChild(0) : t.Root.transform; // Build devuelve un contenedor; el prefab es su hijo
                foreach (Transform c in prefab) c.gameObject.SetActive(c.name == kind);
                var k = prefab.Find(kind); var q = k != null ? k.Find("Quantity") : null; if (q != null && q.TryGetComponent<Text>(out var qt)) qt.text = "x" + rw.quantity;
                var rr = (RectTransform)t.Root.transform; rr.sizeDelta = small ? new Vector2(124f, 32f) : new Vector2(124f, 93f);
                var le = t.Root.AddComponent<LayoutElement>(); le.preferredHeight = rr.sizeDelta.y; if (!fit) le.preferredWidth = rr.sizeDelta.x; else t.Root.AddComponent<HorizontalLayoutGroup>(); // fit: ancho = icono (66,3 / 58) + texto, como el HorizontalLayoutGroup del prefab
                if (rr.childCount > 0) { var inn = (RectTransform)rr.GetChild(0); inn.anchorMin = Vector2.zero; inn.anchorMax = Vector2.one; inn.offsetMin = inn.offsetMax = Vector2.zero; }
                t.Root.SetActive(true); Debug.Log("[BBPC.Trial] reward " + kind + " parentRect=" + ((RectTransform)parent.transform).rect.size + " root=" + rr.rect.size + " img=" + (k != null && k.Find("Image") != null ? ((RectTransform)k.Find("Image")).rect.size.ToString() : "-"));
            }
        }

        // ---- partida: estado pendiente entre "Enter" y el reporte. TrialGameManager.BackToTab(stars, score); report body = LOG_NET_v3 #220 (game_mode "trial").
        public static RecoveredTrialList.Level Pending;
        public static bool IsPending { get { return Pending != null; } }
        // VSScoreHelper (full = dificultad*1000; Miss -100 %, Good 50 %, Great 75 %, Perfect 100 % de full/nodos).
        public static int VsScore(RecoveredStageResult r, int difficulty)
        {
            int n = Math.Max(1, r.nodeCount); double f = difficulty * 1000.0; double v = (r.perfect + r.great * 0.75 + r.good * 0.5 - r.miss) / n * f; return RecoveredVsRound.I(Math.Max(0, v));
        }
        // TrialChallengeModel (dump.cs, orden de campos = request real LOG_NET_v3 #220): client_id, season_id, level_id, sid, aid, progress, score, perfect, great, good, miss, has_full_combo, full_score, game_mode, bfs[3], exbf_levels[3], arrow, click_effect.
        private static string Q(string v) { return v == null ? "null" : "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        public static string ReportBody(RecoveredFrontend fe, RecoveredTrialList.Level lv, RecoveredStageResult r, int score, int full)
        {
            var su = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null; var prof = fe.Services.Account.Profile;
            var bfs = new string[3]; if (su != null && su.battle_bfs != null) for (int i = 0; i < 3 && i < su.battle_bfs.Length; i++) bfs[i] = su.battle_bfs[i] != null && !string.IsNullOrEmpty(su.battle_bfs[i].rid) ? su.battle_bfs[i].rid : null;
            if (bfs[0] == null && bfs[1] == null && bfs[2] == null && su != null && su.bf != null && !string.IsNullOrEmpty(su.bf.rid)) bfs[0] = su.bf.rid;
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"client_id\":\"").Append(Guid.NewGuid().ToString()).Append("\",\"season_id\":").Append(fe.Services.Season != null ? fe.Services.Season.season_id : 0).Append(",\"level_id\":\"").Append(lv.level_id).Append("\",\"sid\":\"").Append(lv.stage.sid).Append("\",\"aid\":\"").Append(lv.stage.aid)
              .Append("\",\"progress\":").Append(Math.Min(100, r.progress)).Append(",\"score\":").Append(score).Append(",\"perfect\":").Append(r.perfect).Append(",\"great\":").Append(r.great).Append(",\"good\":").Append(r.good).Append(",\"miss\":").Append(r.miss)
              .Append(",\"has_full_combo\":").Append(r.allCombo ? "true" : "false").Append(",\"full_score\":").Append(full).Append(",\"game_mode\":\"trial\",\"bfs\":[").Append(Q(bfs[0])).Append(',').Append(Q(bfs[1])).Append(',').Append(Q(bfs[2])).Append("],\"exbf_levels\":")
              .Append(RecoveredExBf.BattleLevelsJson(fe.Account != null ? fe.Account.ServerRoles : null, bfs)).Append(",\"arrow\":").Append(Q(string.IsNullOrEmpty(prof.arrow) ? "__DEFAULT__" : prof.arrow)).Append(",\"click_effect\":").Append(Q(string.IsNullOrEmpty(prof.click_effect) ? "__DEFAULT__" : prof.click_effect)).Append("}");
            return sb.ToString();
        }
        public class ReportData { public int stars, basic_diamond; public Reward[] rewards; }
        public class ReportEnv { public int status; public ReportData data; }
        // Enganchado en RecoveredFrontend (tras BeginResult): POST battle/trial/report en DRY-RUN (solo log + archivo), estrellas por umbrales record_info.scores (consistente con la unica captura real: 2947 >= [2640,2787,2934] -> 3).
        public static void OnPlayed(RecoveredFrontend fe, RecoveredStageResult r)
        {
            var lv = Pending; Pending = null; if (lv == null) return;
            int full = lv.stage.CurrentDifficulty * 1000, score = RecoveredTrialBattle.LiveScore >= 0 ? RecoveredVsRound.I(RecoveredTrialBattle.LiveScore) : VsScore(r, lv.stage.CurrentDifficulty); // score = suma de HitVs juzgados (VSScoreHelper)
            string body = ReportBody(fe, lv, r, score, full);
            int stars = 0; if (lv.record_info != null && lv.record_info.scores != null) foreach (var t in lv.record_info.scores) if (score >= t) stars++;
            if (RecoveredNetPolicy.SendVerified("BBPC_TRIAL_REAL")) { fe.StartCoroutine(PostAndShow(fe, lv, r, score, stars, body)); return; } // build normal: envio real al terminar la partida (TrialChallengePresenter.ReportResult), como Adventure
            Debug.Log("[BBPC.Trial] POST /beatmusic/battle/trial/report (DRY-RUN, no enviado) body=" + body);
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath, "trial_report_body_dryrun.json"), body); } catch (Exception) { }
            RecoveredTrialResult.Show(fe, lv, score, stars, r);
        }

        private static System.Collections.IEnumerator PostAndShow(RecoveredFrontend fe, RecoveredTrialList.Level lv, RecoveredStageResult r, int score, int stars, string body)
        {
            string resp = null; yield return fe.Services.PostTrialReport(body, v => resp = v); int diamonds = -1;
            try { var env = resp != null ? SongCatalog.Read<ReportEnv>(resp) : null; if (env != null && env.status == 1 && env.data != null) { stars = env.data.stars; diamonds = env.data.basic_diamond; } } catch (Exception e) { Debug.LogWarning("[BBPC.Trial] respuesta de report ilegible: " + e.Message); }
            RecoveredTrialResult.Show(fe, lv, score, stars, r, diamonds);
        }

        private static void Text(GameObject go, string v) { if (go != null && go.TryGetComponent<Text>(out var t)) t.text = v; }
        private void Wire(string name, Action a)
        {
            var go = dlg.Find(name);
            if (go != null && go.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); }
            else Debug.LogWarning("[BBPC.Trial] boton ausente: " + name);
        }
        private void Dismiss() { if (dlg != null && dlg.Root != null) { dlg.Root.SetActive(false); Destroy(dlg.Root); } dlg = null; Current = null; Destroy(gameObject); }
    }
}
