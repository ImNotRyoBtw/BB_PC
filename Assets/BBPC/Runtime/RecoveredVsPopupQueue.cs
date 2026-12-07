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
        private const string PrefSeasonSaved = "BBPC_SeasonIDSaved", PrefWorldBoss = "BBPC_WorldBossPopupId";
        public static void Offer(RecoveredFrontend f) { if (f != null && !running) f.StartCoroutine(Run(f)); }

        private static IEnumerator Run(RecoveredFrontend f)
        {
            running = true;
            try
            {
                float until = Time.unscaledTime + 25f; while (Time.unscaledTime < until && (f.Services.Season == null || f.Services.CurrentServerTimestamp == null)) yield return null;
                var s = f.Services; if (s.Season == null || s.CurrentServerTimestamp == null) yield break;
                // 0 SeasonDescription: ShouldShow = VSSeasonModel.Description (+0x50) no vacia; se carga con need_description=1 cuando SeasonIDSaved != temporada actual (VersusPanel.LoadData 0x274...).
                // La tarea guarda Pref.VS.Season.Description(.Detail), abre SeasonDisplayDialog, NewSeasonPanelLastShowTime, SeasonIDSaved = temporada e IsNewSeason = false.
                int saved = PlayerPrefs.GetInt(PrefSeasonSaved, -1);
                if (saved != s.Season.season_id)
                {
                    var dlg = UnityEngine.Object.FindObjectOfType<RecoveredSeasonDisplayDialog>();
                    if (dlg != null)
                    {
                        PlayerPrefs.DeleteKey("Pref.VS.Season.Description"); PlayerPrefs.DeleteKey("Pref.VS.Season.Description.Detail"); // el dialogo vuelve a pedirla (need_description=1)
                        PlayerPrefs.SetInt(PrefSeasonSaved, s.Season.season_id); PlayerPrefs.Save();
                        dlg.Open(); Debug.Log("[BBPC.VsPopup] SeasonDescription mostrado season=" + s.Season.season_id);
                        yield return null; while (dlg.IsOpen) yield return null;
                    }
                }
                // 2 Holiday
                yield return RecoveredHolidayEvent.PopupFlow(f);
                // 3 WorldBoss
                var wb = WorldBossCandidate(f);
                if (wb != null)
                {
                    PlayerPrefs.SetString(PrefWorldBoss, wb.id); PlayerPrefs.Save();
                    Debug.Log("[BBPC.VsPopup] WorldBoss mostrado id=" + wb.id);
                    RecoveredWorldBoss.Open(f); yield return null;
                    while (RecoveredWorldBoss.Current != null) yield return null;
                }
            }
            finally { running = false; }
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
            if (!opening || !canPlay || !canReceive || cur.id == PlayerPrefs.GetString(PrefWorldBoss, "") || cur.min_rank > rank) return null;
            return cur;
        }
    }
}
