using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // VSPopupManager.CheckAndShow (Ghidra Pages.MainRoom.Popup.Manager.VSPopupManager): PopupQueue(999) con registries por prioridad:
    // SeasonDescription 0, WorldFaction 1, Holiday 2, WorldBoss 3, TrialPrepare 4, Trial 5. Se evalua ShouldShow al abrir el panel VS y cada dialogo espera su cierre (WaitForDismiss).
    // Portados: SeasonDescription, Holiday, WorldBoss. NO portados: WorldFaction, TrialPrepare, Trial (sin dialogos en el port).
    public static class RecoveredVsPopupQueue
    {
        private static bool running;
        private const string KeySeasonSaved = "__VS_SEASON_ID_SAVED__", KeyIsNew = "__VS_IS_NEW_SEASON_SAVED__", KeyLastShow = "__VS_NEW_SEASON_PANEL_LAST_SHOWTIME__";
        private static string lastWorldBossPopupId = ""; // estatico en memoria (original: campo estatico, no persiste)
        private static bool RoomBlocks() { var r = RecoveredPrivateRoom.Current; return r != null && r.Engaged; }
        // RankBar.<SequentialPopupDialogsAndAnimation>d__39 (0x27254AC): tras la animacion de rango y las recompensas abre la cola solo si no estan FriendsDialog ni BattleBFTeamEditDialog y !SceneHelper.ShouldIgnoreShowPopup (0x2CA0EA8: escenas de
        // sala/carga/partida online). No mira Record ni Season: su unico bloqueo es BattleButton, desactivado mientras dura la secuencia (VSNormalPanel.<LoadData>b__17_1 0x2750248 = BehaviourAbilityScope(battleButton)).
        private static bool Ignored(RecoveredFrontend f)
        {
            if (RoomBlocks() || f.Phase != FrontendPhase.MainRoom || RecoveredVsMatch.Current != null || RecoveredBossFight.Current != null || RecoveredWorldBoss.Current != null) return true;
            var fr = f.GetComponentInChildren<RecoveredFriendsDialog>(true); var bt = f.GetComponentInChildren<RecoveredBattleTeamDialog>(true); return (fr != null && fr.IsOpen) || (bt != null && bt.IsOpen);
        }
        // Record y Season abiertos por el jugador. El original tiene el popup listo al entrar (bundle de Unity); aqui el pack puede tardar en convertirse la primera vez, y si entretanto se abrio uno de los dos se espera a que lo cierre en vez de taparlo.
        public static bool PlayerDialogOpen(RecoveredFrontend f)
        {
            var r = f.GetComponentInChildren<RecoveredRecordDialog>(true); var s = f.GetComponentInChildren<RecoveredSeasonDialog>(true); var d = f.GetComponentInChildren<RecoveredSeasonDisplayDialog>(true);
            return (r != null && r.IsOpen) || (s != null && s.IsOpen) || (d != null && d.IsOpen);
        }
        private static UnityEngine.UI.Button BattleButton(RecoveredFrontend f) { var g = f.Navigation.Pages[MainPage.Versus].Find("BattleButton"); return g != null ? g.GetComponent<UnityEngine.UI.Button>() : null; }
        public static void Offer(RecoveredFrontend f) { if (f != null && !running) f.StartCoroutine(Run(f)); }

        private static IEnumerator Run(RecoveredFrontend f)
        {
            running = true; UnityEngine.UI.Button battle = null;
            try
            {
                // Bug 20: aceptar invitacion abre la pagina VS (EnsureVsPage) y SetOpen ofrece la cola; en sala/uniendose el original no muestra popups sobre la sala.
                yield return null; if (RoomBlocks()) yield break;
                float until = Time.unscaledTime + 25f; while (Time.unscaledTime < until && (f.Services.Season == null || f.Services.CurrentServerTimestamp == null)) yield return null;
                var s = f.Services; if (s.Season == null || s.CurrentServerTimestamp == null || Ignored(f)) yield break;
                battle = BattleButton(f); if (battle != null) battle.enabled = false; f.StartCoroutine(RecoveredHolidayEvent.PreloadPopup(f)); // el pack del popup se prepara mientras se resuelven los anteriores
                // 0 SeasonDescription. VersusPanel.LoadData (0x274...): si RankHelper.SeasonIDSaved (__VS_SEASON_ID_SAVED__) != temporada actual -> IsNewSeason (__VS_IS_NEW_SEASON_SAVED__) = true.
                // VSGameManager.RefreshSeasonInfoAsync_d__89: GET battle/season con need_description=1 si NewSeasonPanelLastShowTime (__VS_NEW_SEASON_PANEL_LAST_SHOWTIME__) + 24 h < ahora,
                // o IsNewSeason, o no existe Pref.VS.Season.Description. ShouldShow = VSSeasonModel.Description (+0x50, solo viene con need_description) no vacia.
                // Tarea: guarda Pref.VS.Season.Description(.Detail), abre SeasonDisplayDialog, LastShowTime = ahora, SeasonIDSaved = temporada, IsNewSeason = false.
                long nowTs = s.CurrentServerTimestamp.Value; long lastShow; long.TryParse(PlayerPrefs.GetString(KeyLastShow, "0"), out lastShow);
                if (PlayerPrefs.GetInt(KeySeasonSaved, 0) != s.Season.season_id) PlayerPrefs.SetString(KeyIsNew, "true");
                bool needDesc = lastShow + 86400000L < nowTs || PlayerPrefs.GetString(KeyIsNew, "false") == "true" || !PlayerPrefs.HasKey("Pref.VS.Season.Description");
                if (needDesc)
                {
                    string body = null; yield return f.Services.FetchObserved(RecoveredReadContracts.Season, v => body = v, new Dictionary<string, string> { { "need_description", "1" } });
                    string desc = null, detail = null;
                    if (body != null) { try { var d = RecoveredConfiguration.Parse(body).Values; object o; if (d.TryGetValue("description", out o) && o is string) desc = (string)o; if (d.TryGetValue("description_detail", out o) && o is string) detail = (string)o; } catch (Exception) { } }
                    var dlg = UnityEngine.Object.FindObjectOfType<RecoveredSeasonDisplayDialog>();
                    if (RoomBlocks()) yield break;
                    if (!string.IsNullOrEmpty(desc) && dlg != null)
                    {
                        PlayerPrefs.SetString("Pref.VS.Season.Description", desc); PlayerPrefs.SetString("Pref.VS.Season.Description.Detail", detail ?? "");
                        PlayerPrefs.SetString(KeyLastShow, nowTs.ToString()); PlayerPrefs.SetInt(KeySeasonSaved, s.Season.season_id); PlayerPrefs.SetString(KeyIsNew, "false"); PlayerPrefs.Save();
                        dlg.Open(); Debug.Log("[BBPC.VsPopup] SeasonDescription mostrado season=" + s.Season.season_id);
                        yield return null; while (dlg.IsOpen) yield return null;
                    }
                }
                if (Ignored(f)) yield break;
                // 2 Holiday
                yield return RecoveredHolidayEvent.PopupFlow(f);
                // 3 WorldBoss
                var wb = Ignored(f) ? null : WorldBossCandidate(f);
                if (wb != null)
                {
                    lastWorldBossPopupId = wb.id;
                    Debug.Log("[BBPC.VsPopup] WorldBoss mostrado id=" + wb.id);
                    RecoveredWorldBoss.Open(f); yield return null;
                    while (RecoveredWorldBoss.Current != null) yield return null;
                }
                // 5 Trial (TrialPopupRegistry; TrialPrepare 4 no portado)
                yield return RecoveredTrial.PopupFlow(f);
            }
            finally { running = false; if (battle != null) battle.enabled = true; }
        }

        // WorldBossRegistry.ShouldShow (0x291D6B8): season_id >= 11; entrada = GetCurrentDisplayingWorldBoss(now) con GetRelation==1 (Opening), id != ultimo mostrado (WorldBossManager),
        // CanPlay, RewardReceiveInfo.CanReceiveRewards y min_rank <= rango del jugador.
        private static RecoveredWorldBoss.Entry WorldBossCandidate(RecoveredFrontend f)
        {
            var s = f.Services; if (s.Season.season_id < 11 || string.IsNullOrEmpty(s.Season.raw)) return null;
            var env = SongCatalog.Read<RecoveredWorldBoss.Env>(s.Season.raw); var list = env != null && env.data != null ? env.data.world_boss_entry : null; if (list == null) return null;
            long now = s.CurrentServerTimestamp.Value; RecoveredWorldBoss.Entry cur = null;
            foreach (var e in list) if (!(e.close_ts < now || (e.start_ts <= now && e.remaining_plays < 1))) { cur = e; break; }
            if (cur == null && list.Length > 0) cur = list[list.Length - 1]; if (cur == null) return null;
            int rank = s.Season.player_rank >= 0 ? s.Season.player_rank : 100;
            bool opening = cur.start_ts <= now && now < cur.close_ts, canPlay = cur.remaining_plays >= 1, canReceive = cur.reward_receive != null && cur.reward_receive.current < cur.reward_receive.max;
            if (!opening || !canPlay || !canReceive || cur.id == lastWorldBossPopupId || cur.min_rank > rank) return null;
            return cur;
        }
    }
}
