using System;
using System.Collections;
using System.Globalization;
using System.Text;
using BBPC.Gameplay;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Batalla 1v1 de sala privada (fase 1). Evidencia: Frida LOG_NET_v2 (sala JKNTDC, analysis\agent-reports\explor-battle-udp.md).
    // Secuencia: host OUT 1040 {battle_id,status:0,udp_info} -> IN 1040 (ambos: players[].stage_info, event_detail.udp_server/ping_config) -> abrir UDP, OUT 1150, carga con OUT 1041 loading_progress
    // (5..100; el 100 lleva client_offset) -> IN 1042 {event_detail.start_ts} -> OUT 1160 -> partida solo por UDP -> OUT 1130 GameResultReport -> IN 1130 -> OUT 1132 -> IN 1131 GameResult.
    [Serializable] public sealed class RecoveredBattleUdpServer { public string host, ip; public int port; }
    [Serializable] public sealed class RecoveredBattlePing { public string ip; public int interval, high_latency_threshold, other_high_latency_threshold; }
    [Serializable] public sealed class RecoveredBattleEvent { public RecoveredBattleUdpServer udp_server; public RecoveredBattlePing ping_config; public long start_ts; }
    [Serializable] public sealed class RecoveredBattleRoomResult { public int result, result_status, rival_score, rival_perfect, rival_great, rival_good, rival_miss; public string rival_auid; }
    [Serializable] public sealed class RecoveredBattleReport { public int score, perfect, great, good, miss; public RecoveredBattleRoomResult battle; }
    [Serializable] public sealed class RecoveredBattlePlayer { public int location, status, duty, play_type; public SongItem stage_info; public RecoveredServerUser user; public RecoveredBattleReport result; }
    [Serializable] public sealed class RecoveredBattleRoom { public string id, utoken; public int battle_id; public RecoveredBattlePlayer[] players; }
    [Serializable] public sealed class RecoveredBattlePayload { public RecoveredBattleRoom room; public RecoveredBattleEvent event_detail; }
    [Serializable] public sealed class RecoveredBattleMsg { public int type; public string auid, player_id; public RecoveredBattlePayload payload; }

    public sealed class RecoveredRoomBattle : MonoBehaviour
    {
        public enum Stage { Idle, Loading, Ready, Playing, Reporting, Done }
        public Stage State { get; private set; }
        public bool Active { get { return State != Stage.Idle && State != Stage.Done; } }
        public event Action Finished; // el jugador volvio al menu tras la partida (PlayRoom cerrado)

        private RecoveredFrontend fe; private RecoveredRoomSocket sock; private string roomId; private int battleId;
        private RecoveredRoomUdp udp; private RecoveredBattleMsg start; private RecoveredBattlePlayer me;
        private int duty, totalMax = 1, ownScore, ownCombo; private float loadStarted; private bool sent1130, sent1132, gotOwn1130;
        private RecoveredStageResult ended; private int lastProgressSent; private int timesSent1130;

        public static RecoveredRoomBattle Create(RecoveredFrontend frontend, RecoveredRoomSocket socket, string room, int battle)
        {
            var b = frontend.gameObject.AddComponent<RecoveredRoomBattle>(); b.fe = frontend; b.sock = socket; b.roomId = room; b.battleId = battle; return b;
        }

        private long ServerNow() { var s = fe.Services.CurrentServerTimestamp; return s.HasValue ? s.Value : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }

        // BattleButton del anfitrion (OnlinePrepareManager 1040 con los RTT de los 5 PING UDP de la sala).
        public void HostStart()
        {
            if (State != Stage.Idle) return;
            string info = sock.UdpInfoJson;
            if (string.IsNullOrEmpty(info)) Debug.LogWarning("[BBPC.RoomBattle] udp_info aun vacio (los 5 PING UDP de la sala no terminaron)");
            Debug.Log("[BBPC.RoomBattle] POST-WS 1040 RoomHostStart udp_info=" + info);
            sock.Send(1040, "{\"battle_id\":" + battleId + ",\"status\":0" + (string.IsNullOrEmpty(info) ? "" : ",\"udp_info\":" + info) + "}");
        }

        // Despacho de los IN de sala relacionados con la batalla (json crudo).
        public void OnWs(int type, string json)
        {
            if (type == 1040 && State == Stage.Idle) { StartLoading(json); return; }
            if (type == 1042 && State == Stage.Ready) { RecoveredBattleMsg m = Parse(json); if (m != null && m.payload != null && m.payload.event_detail != null) StartCoroutine(RunMatch(m.payload.event_detail.start_ts)); return; }
            if (type == 1130 && State == Stage.Reporting) { OnOtherReport(json); return; }
            if (type == 1131 && (State == Stage.Reporting || State == Stage.Playing)) { OnGameResult(json); return; }
        }

        private static RecoveredBattleMsg Parse(string json) { try { return SongCatalog.Read<RecoveredBattleMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.RoomBattle] json ilegible: " + e.Message); return null; } }

        private void StartLoading(string json)
        {
            start = Parse(json); string self = fe.Services.Identity.Auid;
            if (start == null || start.payload == null || start.payload.room == null || start.payload.event_detail == null) { Debug.LogWarning("[BBPC.RoomBattle] 1040 sin room/event_detail"); return; }
            foreach (var p in start.payload.room.players) if (p != null && p.user != null && p.user.auid == self) me = p;
            if (me == null || me.stage_info == null || me.stage_info.stage == null) { Debug.LogWarning("[BBPC.RoomBattle] 1040 sin stage_info propio (auid " + self + ")"); return; }
            duty = me.duty; State = Stage.Loading; loadStarted = Time.realtimeSinceStartup; lastProgressSent = 0;
            var ev = start.payload.event_detail; var us = ev.udp_server;
            string host = us != null ? (!string.IsNullOrEmpty(us.ip) ? us.ip : us.host) : null;
            Debug.Log("[BBPC.RoomBattle] 1040 IN stage=" + me.stage_info.stage.sid + "/" + me.stage_info.stage.aid + " play_type=" + me.play_type + " duty=" + duty + " udp=" + host + ":" + (us != null ? us.port : 0) + " utoken=" + start.payload.room.utoken);
            string pid = me.user.player_id;
            if (!string.IsNullOrEmpty(host) && !string.IsNullOrEmpty(pid))
                udp = RecoveredRoomUdp.Open(ServerNow, host, us.port, start.payload.room.utoken, pid, ev.ping_config != null ? ev.ping_config.interval : 1000, ev.ping_config != null ? ev.ping_config.high_latency_threshold : 100);
            else Debug.LogWarning("[BBPC.RoomBattle] sin udp_server o player_id: no hay UDP");
            var priv = RecoveredPrivateRoom.Current; if (priv != null) priv.SetBattleVisible(false);
            StartCoroutine(LoadFlow());
        }

        private IEnumerator LoadFlow()
        {
            yield return new WaitForSecondsRealtime(1.3f); // 1150 sale ~1,3 s despues del 1040 IN (LOG_NET_v2:749)
            sock.Send(1150, "{\"battle_id\":" + battleId + ",\"extra\":{\"sync_time\":" + ServerNow() + ",\"sync_time_success\":true},\"status\":0}");
            SendProgress(5);
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(me.stage_info, true));
            float t0 = Time.realtimeSinceStartup;
            while (true)
            {
                if (fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared) break;
                if (Time.realtimeSinceStartup - t0 > 3f && (fe.Phase == FrontendPhase.MainRoom || fe.Phase == FrontendPhase.Splash)) { Debug.LogWarning("[BBPC.RoomBattle] la carga de la cancion fallo: " + fe.TutorialPreparationError); Abort(); yield break; }
                if (Time.realtimeSinceStartup - t0 > 240f) { Debug.LogWarning("[BBPC.RoomBattle] carga > 240 s: aborto"); Abort(); yield break; }
                int pct = Mathf.Min(95, (int)(fe.LoadingProgress * 100f) / 10 * 10); if (pct >= lastProgressSent + 10) SendProgress(pct);
                yield return null;
            }
            AttachSession();
            SendProgress(100);
            State = Stage.Ready;
            Debug.Log("[BBPC.RoomBattle] cargado en " + (int)((Time.realtimeSinceStartup - loadStarted) * 1000) + " ms; esperando 1042 GameWillStart");
        }

        private void SendProgress(int pct)
        {
            lastProgressSent = pct;
            string off = pct >= 100 ? ",\"client_offset\":" + (int)((Time.realtimeSinceStartup - loadStarted) * 1000) : ""; // client_offset: definicion no verificada (Ghidra TeamVSGameManager._SendLoadFinishMessageToServer suma PlayRoomConstants*1000); aqui ms de carga
            sock.Send(1041, "{\"battle_id\":" + battleId + ",\"loading_progress\":" + pct + off + ",\"status\":0}");
        }

        private void AttachSession()
        {
            var pr = fe.PlayRoom; var s = pr.Session;
            totalMax = Math.Max(1, s.Summary().maxScore); // escala VS: full_score 5000 (LOG_NET_v2:18339)
            var prevJ = s.Judged; s.Judged = (n, q) => { if (prevJ != null) prevJ(n, q); OnJudged(n, q); };
            var prevE = s.Ended; s.Ended = r => { if (prevE != null) prevE(r); OnEnded(r); };
            pr.InputObserved = OnInput; pr.StateChanged += OnPlayState;
        }

        private IEnumerator RunMatch(long startTs)
        {
            State = Stage.Playing;
            long wait = startTs - ServerNow(); Debug.Log("[BBPC.RoomBattle] 1042 GameWillStart start_ts en " + wait + " ms");
            if (wait > 300) yield return new WaitForSecondsRealtime((wait - 300) / 1000f);
            sock.Send(1160, "{\"battle_id\":" + battleId + ",\"extra\":{\"sync_time\":" + ServerNow() + ",\"sync_time_success\":true},\"status\":0}");
            while (ServerNow() < startTs) yield return null;
            // Diferencia con el original: el port arranca su cuenta atras 3-2-1 (RecoveredPlayRoom.BeginCountdown) en start_ts; el audio empieza al terminar (ambos clientes igual).
            fe.PlayRoom.StartPreparedPlayback();
            Debug.Log("[BBPC.RoomBattle] partida iniciada en start_ts (+" + (ServerNow() - startTs) + " ms)");
        }

        private int Live5000(int score) { return (int)Math.Round(5000.0 * score / totalMax); }

        private void OnInput(LaneContact c, float time)
        {
            if (udp == null || c.Phase != LaneInputPhase.Began) return;
            var s = fe.PlayRoom.Session; ownScore = Live5000(s.Score.Score); ownCombo = s.Score.CurrentCombo;
            udp.AddAction(new RoomUdpHitAction { Key = c.Key, TsHitOffset = (int)time, Score = ownScore, Combo = ownCombo }); // pulsacion cruda (type 0): vista en el log sin hit_result
        }

        private void OnJudged(RecoveredStageNote n, HitQuality q)
        {
            if (udp == null || !n.Human) return;
            var s = fe.PlayRoom.Session; ownScore = Live5000(s.Score.Score); ownCombo = s.Score.CurrentCombo;
            udp.AddAction(new RoomUdpHitAction { Type = 1, Key = n.Action.key, Ts = (int)n.Action.ts, TsHitOffset = (int)s.TimeMs, HitResult = (int)q, Score = ownScore, Combo = ownCombo, PhaseScore = -1 });
        }

        private void OnPlayState(RecoveredPlayState st)
        {
            if (st == RecoveredPlayState.Closed && (State == Stage.Reporting || State == Stage.Playing || State == Stage.Done)) EndBattle();
        }

        private void OnEnded(RecoveredStageResult r)
        {
            ended = r; State = Stage.Reporting; StartCoroutine(Report(r));
        }

        private IEnumerator Report(RecoveredStageResult r)
        {
            if (fe.PlayRoom.UsedBotplay) { Debug.Log("[BBPC.RoomBattle] botplay: no se envia 1130 (sin reporte real)"); yield break; }
            var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder();
            double full = 5000.0, score = r.maxScore > 0 ? full * r.score / r.maxScore : 0.0; int rivalScore = udp != null ? udp.RivalScore : 0; int own = (int)Math.Round(score);
            int res = own > rivalScore ? 2 : own < rivalScore ? 0 : 1; // VSBattleResult Fail 0 / Draw 1 / Win 2 (dump.cs:112263); el servidor decide el definitivo en 1131
            var prof = fe.Services.Account.Profile; string bf = string.IsNullOrEmpty(prof.bf) ? "__DEFAULT_BF__" : prof.bf;
            int humanNotes = 0; foreach (var n in fe.PlayRoom.Session.Notes) if (n.Human) humanNotes++;
            sb.Append("{\"battle_id\":").Append(battleId).Append(",\"result\":{\"client_id\":\"").Append(Guid.NewGuid().ToString("D")).Append("\",\"sid\":\"").Append(r.sid).Append("\",\"aid\":\"").Append(r.aid)
              .Append("\",\"progress\":").Append(Math.Min(100, r.progress)).Append(",\"score\":").Append(own).Append(",\"full_score\":5000,\"interrupt_score\":").Append(score.ToString("0.###", inv))
              .Append(",\"perfect\":").Append(r.perfect).Append(",\"great\":").Append(r.great).Append(",\"good\":").Append(r.good).Append(",\"miss\":").Append(r.miss)
              .Append(",\"pass_note_count\":").Append(humanNotes).Append(",\"total_note_count\":").Append(humanNotes).Append(",\"total_combo_count\":").Append(r.nodeCount)
              .Append(",\"bf\":\"").Append(bf).Append("\",\"play_type\":").Append(me != null ? me.play_type : 0).Append(",\"battle\":{\"result\":").Append(res).Append(",\"result_status\":0")
              .Append(",\"rival_perfect\":").Append(udp != null ? udp.RivalPerfect : 0).Append(",\"rival_great\":").Append(udp != null ? udp.RivalGreat : 0).Append(",\"rival_good\":").Append(udp != null ? udp.RivalGood : 0).Append(",\"rival_miss\":").Append(udp != null ? udp.RivalMiss : 0)
              .Append(",\"room\":{\"room_id\":\"").Append(roomId).Append("\",\"battle_id\":").Append(battleId).Append(",\"duty\":").Append(duty).Append("},\"c_count\":0,\"arrow\":\"__DEFAULT__\",\"click_effect\":\"__DEFAULT__\",\"world_faction\":0,\"rival_score\":").Append(rivalScore)
              .Append("},\"back_run\":0,\"net_unstable\":0,\"c_count\":").Append(r.clickCount).Append("},\"status\":0}");
            // Campos del log que el port no tiene (battle_bfs, entry_effects, rank_info, max_rank_info, season_id, pk_results, rival_auid/rival_rank_info): se omiten.
            Debug.Log("[BBPC.RoomBattle] fin de partida: score=" + own + " rival(UDP)=" + rivalScore + " P/G/g/M=" + r.perfect + "/" + r.great + "/" + r.good + "/" + r.miss + " -> OUT 1130");
            // El log muestra 1130 dos veces con ~1 s de diferencia; se reenvia una vez si no llega el 1130 propio.
            sock.Send(1130, sb.ToString()); timesSent1130 = 1; sent1130 = true;
            yield return new WaitForSecondsRealtime(1.0f);
            if (!gotOwn1130 && !sent1132) { sock.Send(1130, sb.ToString()); timesSent1130++; }
        }

        private void OnOtherReport(string json)
        {
            var m = Parse(json); string self = fe.Services.Identity.Auid; gotOwn1130 = true;
            Debug.Log("[BBPC.RoomBattle] IN 1130 de " + (m != null ? m.auid : "?") + (m != null && m.auid == self ? " (propio)" : " (rival)"));
            if (!sent1132) { sent1132 = true; sock.Send(1132, "{\"battle_id\":" + battleId + ",\"status\":0}"); StartCoroutine(Resend1132()); }
        }
        private IEnumerator Resend1132() { yield return new WaitForSecondsRealtime(1.0f); if (State == Stage.Reporting) sock.Send(1132, "{\"battle_id\":" + battleId + ",\"status\":0}"); }

        private void OnGameResult(string json)
        {
            var m = Parse(json); string self = fe.Services.Identity.Auid; RecoveredBattleReport mine = null;
            if (m != null && m.payload != null && m.payload.room != null) foreach (var p in m.payload.room.players) if (p != null && p.user != null && p.user.auid == self) mine = p.result;
            string txt;
            if (mine == null || mine.battle == null) txt = "Batalla terminada (1131 sin resultado propio)";
            else
            {
                string[] names = { "Derrota", "Empate", "Victoria" }; int r = mine.battle.result;
                txt = "Batalla de sala: " + (r >= 0 && r <= 2 ? names[r] : "?") + "  " + mine.score + " vs " + mine.battle.rival_score;
            }
            Debug.Log("[BBPC.RoomBattle] IN 1131 GameResult -> " + txt + " (resultado final del servidor; sin pantalla VSMatchResult en el port)");
            if (ended != null) fe.Results.SetReportStatus(ended, txt);
        }

        private void Abort() { EndBattle(); }

        private void EndBattle()
        {
            if (State == Stage.Done || State == Stage.Idle) return;
            State = Stage.Done;
            if (udp != null) { udp.Close(); udp = null; }
            if (fe.PlayRoom != null) { fe.PlayRoom.InputObserved = null; fe.PlayRoom.StateChanged -= OnPlayState; }
            var f = Finished; Finished = null; if (f != null) f();
            Destroy(this);
        }
    }
}
