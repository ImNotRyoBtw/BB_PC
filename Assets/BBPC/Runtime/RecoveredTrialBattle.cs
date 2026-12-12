using System;
using System.Collections;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Partida de Trial contra el ghost: GET battle/trial/process/resource?process_id (data.process{actions[ts_hit_offset,hit_result], miss_events}) = grabacion del maker.
    // Se juega con la tuberia normal (PrepareRemoteStageFlow con el stage del level). El HUD VS (score propio / ghost, barra de vida, tiempo) sustituye al del port:
    // el ghost suma HitVs(hit_result) en su ts_hit_offset (como los registros CPU de WorldBoss), los miss_events restan. Score propio = suma HitVs de los golpes juzgados (VSScoreHelper, full = dificultad*1000).
    // HUD = MainCanvas de la escena TrialChallengeRoom (level36; pack HudPack) via RecoveredVsHud (mismos VSScoreGroup/VSLifeBar/VSPlayTimeBar) + TrialConditionPresenter (umbrales record_info.scores).
    public sealed class RecoveredTrialBattle : MonoBehaviour
    {
        public static string SimProcessFile; // Development: process grabado (LOG_NET_v3 #212)
        public static double LiveScore = -1; public static int LiveFull;
        private RecoveredFrontend fe; private RecoveredTrialList.Level lv; private RecoveredVsHud hud; private WbProc proc; private List<KeyValuePair<int, float>> ghost; private int cursor; private double ghostScore, ownScore; private int comboTotal = 1, full = 3000; private bool attached, ended; private RecoveredTrialLoading loading;
        public class Env { public int status; public WbProcWrap data; }

        public static void Begin(RecoveredFrontend f, RecoveredTrialList.Level level)
        {
            var go = new GameObject("BBPC.TrialBattle"); go.transform.SetParent(f.transform, false); var b = go.AddComponent<RecoveredTrialBattle>(); b.fe = f; b.lv = level; b.StartCoroutine(b.Run());
        }

        private IEnumerator Run()
        {
            LiveScore = -1; string body = null; string pid = lv.record_info != null ? lv.record_info.process_id : null;
            if (!string.IsNullOrEmpty(SimProcessFile)) body = System.IO.File.ReadAllText(SimProcessFile);
            else if (!string.IsNullOrEmpty(pid)) yield return fe.Services.FetchObserved(RecoveredReadContracts.TrialProcessResource, v => body = v, new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() }, { "process_id", pid } });
            try { var env = body != null ? SongCatalog.Read<Env>(body) : null; proc = env != null && env.data != null ? env.data.process : null; } catch (Exception e) { Debug.LogWarning("[BBPC.TrialBattle] process ilegible: " + e.Message); }
            Debug.Log("[BBPC.TrialBattle] process " + pid + " acciones=" + (proc != null && proc.actions != null ? proc.actions.Length : 0) + " miss=" + (proc != null && proc.miss_events != null ? proc.miss_events.Length : 0));
            RecoveredTrial.Pending = lv; loading = RecoveredTrialLoading.Show(fe, lv); // escena TrialLoading (level34)
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(new SongItem { stage = lv.stage, restriction = new SongRestriction { unlock_status = true } }, true));
            float t0 = Time.realtimeSinceStartup;
            while (!ended)
            {
                var pr = fe.PlayRoom;
                if (!attached && fe.Phase == FrontendPhase.PlayRoom && pr != null && pr.Session != null && (pr.State == RecoveredPlayState.Prepared || pr.State == RecoveredPlayState.Countdown || pr.State == RecoveredPlayState.Playing)) Attach();
                if (!attached && Time.realtimeSinceStartup - t0 > 240f) break;
                if (attached) { if (pr == null || pr.State == RecoveredPlayState.Closed || pr.State == RecoveredPlayState.Results) break; Tick(); }
                yield return null;
            }
            if (loading != null) { loading.Dispose(); loading = null; }
            if (hud != null) { hud.Dispose(); hud = null; }
            if (fe.PlayRoom != null) fe.PlayRoom.SetVsMode(false);
            Destroy(gameObject);
        }

        private double Hit(HitQuality q) { double one = (double)full / comboTotal; switch (q) { case HitQuality.Perfect: return one; case HitQuality.Great: return one * 0.75; case HitQuality.Good: return one * 0.5; case HitQuality.Miss: return -one; default: return 0; } }

        private void Attach()
        {
            attached = true; if (loading != null) { loading.Dispose(); loading = null; } var pr = fe.PlayRoom; var s = pr.Session;
            comboTotal = Math.Max(1, s.Summary().nodeCount); full = lv.stage.CurrentDifficulty * 1000; ownScore = 0;
            var prevJ = s.Judged; s.Judged = (n, q) => { if (prevJ != null) prevJ(n, q); if (n.Human) { ownScore += Hit(q); LiveScore = ownScore; LiveFull = full; } };
            ghost = new List<KeyValuePair<int, float>>(); double one = (double)full / comboTotal;
            if (proc != null && proc.actions != null) foreach (var a in proc.actions) ghost.Add(new KeyValuePair<int, float>(a.ts_hit_offset, (float)Hit((HitQuality)a.hit_result)));
            if (proc != null && proc.miss_events != null) foreach (var m in proc.miss_events) ghost.Add(new KeyValuePair<int, float>(m.ts, (float)-one));
            ghost.Sort((x, y) => x.Key.CompareTo(y.Key));
            pr.SetVsMode(true);
            s.NoDeath = true; // TrialPlayRoomPresenter: currentBlood<1 solo incrementa un contador de PlayRoomCenter (+0x78); sin Revive/GameOver por vida (Ghidra TrialScene, grep Revive vacio)
            string rival = lv.player != null && lv.player.user != null ? System.Text.RegularExpressions.Regex.Replace(lv.player.user.screen_name ?? "", "<[^>]+>", "") : "";
            hud = RecoveredVsHud.Create(fe, pr, 1, rival, "", "", lv.stage.CurrentDifficulty, s.FinishDuration, RecoveredTrial.HudPack, lv.record_info != null ? lv.record_info.scores : null, lv.stars); // pack level36 MainCanvas (TrialChallengeRoom) con TrialCondition
            if (pr.State == RecoveredPlayState.Prepared) pr.StartPreparedPlayback(); // TrialChallengePresenter.StartGame: cuenta atras automatica (CountDownContainer) al terminar la carga
            Debug.Log("[BBPC.TrialBattle] HUD adjunto; nodos=" + comboTotal + " full=" + full + " ghost eventos=" + ghost.Count);
        }

        private void Tick()
        {
            var s = fe.PlayRoom.Session; if (hud == null || s == null) return;
            while (cursor < ghost.Count && ghost[cursor].Key <= s.TimeMs) ghostScore += ghost[cursor++].Value;
            hud.SetScores((int)Math.Round(ownScore), (int)Math.Round(ghostScore)); hud.SetTime(s.TimeMs);
        }
    }
}
