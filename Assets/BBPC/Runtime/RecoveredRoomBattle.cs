using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BBPC.Gameplay;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Batalla 1v1 de sala privada (fase 1). Evidencia: Frida LOG_NET_v2 (sala JKNTDC, analysis\agent-reports\explor-battle-udp.md).
    // Secuencia: host OUT 1040 {battle_id,status:0,udp_info} -> IN 1040 (ambos: players[].stage_info, event_detail.udp_server/ping_config) -> abrir UDP, OUT 1150, carga con OUT 1041 loading_progress
    // (5..100; el 100 lleva client_offset) -> IN 1042 {event_detail.start_ts} -> OUT 1160 -> partida solo por UDP -> OUT 1130 GameResultReport -> IN 1130 -> OUT 1132 -> IN 1131 GameResult.
    public sealed class RecoveredBattleUdpServer { public string host, ip; public int port; }
    public sealed class RecoveredBattlePing { public string ip; public int interval, high_latency_threshold, other_high_latency_threshold; }
    public sealed class RecoveredBattleEvent { public RecoveredBattleUdpServer udp_server; public RecoveredBattlePing ping_config; public long start_ts; public bool is_centralized; public int fever_hit; public long fever_start_ts; public RecoveredVs1210Pk[] pk_phases_v2; public RecoveredTeamVsMatch.TvSwitch[] switches; }
    public sealed class RecoveredBattleRank { public int rank, min_star, level, star, bonus_point, rank_num; public long update_ts; }
    public sealed class RecoveredBattleRoomResult { public int result, result_status, rival_score, rival_perfect, rival_great, rival_good, rival_miss; public string rival_auid; }
    public sealed class RecoveredBattleReport { public int score, perfect, great, good, miss; public int? relics; public int? gain_diamond; public float[] multiple_factors; public RecoveredTaskReward[] extra_rewards; public RecoveredBattleRoomResult battle; }
    public sealed class RecoveredBattlePlayer { public int location, status, duty, play_type, loading_progress; public SongItem stage_info; public RecoveredServerUser user; public RecoveredBattleReport result; public RecoveredBattleRank rank_info; public int relation; public string realPlayerId; /* player_id real cuando user.player_id se sustituye (1210) */ public string RealPlayerId { get { return realPlayerId ?? (user != null && user.player_id != "sim-rival" ? user.player_id : null); } } }
    public sealed class RecoveredBattleRoom { public string id, utoken; public int battle_id; public RecoveredBattlePlayer[] players; }
    public sealed class RecoveredBattlePayload { public RecoveredBattleRoom room; public RecoveredBattleEvent event_detail; }
    // WS IN 1210 TransferToSimulation (OnlineVSGameManager.UpdateTransferBySimulationState 0x26D6D50: guarda TempRoomEvent y TransferState=1): resultado del matchmaking 1v1 SIN rival humano (stats.is_degrade): VSMatchInfoModel
    // con rival_info_v2, dummy{result_delay,kill_delay,fever_delay}, delay, pk_phases_v2... El rival es un registro grabado (GET battle/process/resource/v2?process_ids=<match_id>, mismo formato que WorldBoss). Log real: Logs_frida_v3 LOG_NET_uddp.txt:488/1257.
    public sealed class RecoveredVs1210Rival { public RecoveredServerUser user; public RecoveredBattleRank rank_info; public int relation; public string realPlayerId; }
    public sealed class RecoveredVs1210Dummy { public int result_delay, kill_delay, fever_delay; }
    public sealed class RecoveredVs1210Stats { public string id; public int match_type, battle_type, battle_times, process_score, round_index, relics; public bool is_degrade, is_arena; }
    public sealed class RecoveredVs1210Match { public RecoveredVs1210Pk[] pk_phases_v2; public SongMetadata stage; public RecoveredServerUser player_info; public string match_id; public RecoveredVs1210Rival rival_info_v2; public int play_type, delay; public RecoveredVs1210Dummy dummy; public RecoveredVs1210Stats stats; public RecoveredTeamVsMatch.TvSwitch[] switches; }
    public sealed class RecoveredVs1210Detail { public RecoveredVs1210Match match; }
    public sealed class RecoveredVs1210Payload { public RecoveredVs1210Detail event_detail; }
    public sealed class RecoveredVs1210Msg { public int type; public RecoveredVs1210Payload payload; }
    public sealed class RecoveredBattleMsg { public int type; public string auid, player_id; public RecoveredBattlePayload payload; }

    public sealed class RecoveredRoomBattle : MonoBehaviour
    {
        public static float DebugLoadHold; // solo driver (vsloadhold): retrasa el fin de la carga para capturar la pantalla de revelacion
        public enum Stage { Idle, Loading, Ready, Playing, Reporting, Done }
        public Stage State { get; private set; }
        public bool FailExit { get; private set; } // salida por fallo de carga: el llamador sale de la sala con ArenaTransition (b__24_0)
        public bool Active { get { return State != Stage.Idle && State != Stage.Done; } }
        public event Action Finished; // sin vuelta a la sala posible (abortada / 1180 no llego): el llamador sale de la sala
        public event Action<string> ReturnedToRoom; // IN 1180 propio (room de la siguiente batalla): el llamador vuelve a mostrar la sala

        private RecoveredFrontend fe; private RecoveredRoomSocket sock; private string roomId; private int battleId;
        private RecoveredVs1210Pk[] roomPk; private int[] pkSelf, pkRival; private readonly object pkLock = new object(); private bool invalidEnd;
        private RecoveredRoomUdp udp; private RecoveredBattleMsg start; private RecoveredBattlePlayer me;
        private int duty, totalMax = 1, ownScore, ownCombo; private float loadStarted; private bool gotOwn1130;
        private RecoveredVsHud hud; private RecoveredPkSliders pk; private RecoveredVsRace race; private IVsLoadView vsLoad; private bool returning; private RecoveredVsResult vsResult; private bool sim; private int simPlayType = 1; private RecoveredVs1210Match sim1210; private WbProc simRecord; private readonly List<int[]> procAct = new List<int[]>(); private readonly Dictionary<RecoveredStageNote, int> procIdx = new Dictionary<RecoveredStageNote, int>(); private readonly Dictionary<int, int> procChk = new Dictionary<int, int>(); private readonly List<int[]> pkHits = new List<int[]>(); private readonly List<string> procCombo = new List<string>(), procMiss = new List<string>();
        private RecoveredRaceCoin raceCoin, frenzyRc; private int feverHit; private long feverStartTs; // frenzyRc: Race Coin del stage ya terminado, vivo hasta el resultado (DealRaceCoin va tras el reporte)
        private RecoveredStageResult ended; private int lastProgressSent; private double vsScore; private int comboTotal = 1, fullScore = 5000; private bool awaitingNext, got1131; private long sent1180Ts;

        public static RecoveredRoomBattle Create(RecoveredFrontend frontend, RecoveredRoomSocket socket, string room, int battle)
        {
            var b = frontend.gameObject.AddComponent<RecoveredRoomBattle>(); b.fe = frontend; b.sock = socket; b.roomId = room; b.battleId = battle; return b;
        }

        // IN 1040 del WS de match 1v1 (rival humano). No hay log real de un 1040 de match (los grabados son de sala, world boss, bossfight y 3v3).
        // Con evidencia en Ghidra: 1040 -> TransferState 2 y 1042 -> 3 (UpdateTransferBySimulationState 0x26D6D50); el WS sigue abierto (solo el 1210 lo cierra); ping_config y fases/NPC salen de event_detail (UpdatePingConfig 0x26D5BA0,
        // WriteModeExtraInfo 0x26D5E00); revelacion y carga en la escena VSLoading, que durante la carga solo atiende 1041 y 1220 (_Start_b__46_2 0x2744DAC); entrada con ArenaTransition y app 4 / game 3 (ShowOnlineVSPlayRoom 0x2744578).
        // INFERIDO, SIN EVIDENCIA (se reutiliza lo de la sala): forma exacta del JSON del 1040 de matchmaking (se supone la del 1040 de sala), battle_id del 1130/1132, y que al salir no se pida otra batalla (1180).
        private bool matchMode;
        public static RecoveredRoomBattle StartMatch1040(RecoveredFrontend frontend, RecoveredRoomSocket socket, string json)
        {
            var m = Parse(json); if (m == null || m.payload == null || m.payload.room == null || string.IsNullOrEmpty(m.payload.room.id)) { Debug.LogWarning("[BBPC.RoomBattle] 1040 de match sin room"); return null; }
            var b = Create(frontend, socket, m.payload.room.id, m.payload.room.battle_id); b.matchMode = true; socket.SetRoomToken(b.roomId); b.OnWs(1040, json);
            if (b.State == Stage.Idle) { Destroy(b); return null; } return b;
        }

        private readonly System.Collections.Generic.List<RecoveredEntryEffectPlayer.Pack> eeSelf = new System.Collections.Generic.List<RecoveredEntryEffectPlayer.Pack>(), eeRival = new System.Collections.Generic.List<RecoveredEntryEffectPlayer.Pack>(); private long eeShift;
        private string simSelf; private string SelfAuid() { return simSelf ?? fe.Services.Identity.Auid; }
        private long ServerNow() { var s = fe.Services.CurrentServerTimestamp; long http = s.HasValue ? s.Value : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); return sock != null ? sock.TimeSync.Now(http) : http; } // OnlineVSTimeSyncer.GetSyncTime 0x26EB634 (el reloj HTTP solo si no hubo ecos 910)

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
            if (matchMode && (State == Stage.Loading || State == Stage.Ready) && (type == 1050 || type == 1060 || type == 1070 || type == 1110)) { Debug.Log("[BBPC.RoomBattle] match: IN " + type + " durante la carga (VSLoadingPresenter no lo atiende)"); return; }
            if (matchMode && type == 1220 && (State == Stage.Loading || State == Stage.Ready)) { MatchEndedInLoading(json); return; }
            if (type == 1041 && vsLoad != null && (State == Stage.Loading || State == Stage.Ready)) { OnRivalProgress(json); return; }
            if ((type == 1050 || type == 1060) && (State == Stage.Loading || State == Stage.Ready) && !sim) { OnPlayerExit(json); return; }
            if ((type == 1050 || type == 1060) && State == Stage.Playing && hud != null && !sim) { OnRivalLeftInGame(json); return; }
            if (type == 1110 && (State == Stage.Loading || State == Stage.Ready) && !sim) { OnRoomRestart(json); return; }
            if (type == 1042 && State == Stage.Ready) { RecoveredBattleMsg m = Parse(json); if (m != null && m.payload != null && m.payload.event_detail != null) { centralized = m.payload.event_detail.is_centralized; StartCoroutine(RunMatch(m.payload.event_detail.start_ts)); } return; }
            if (type == 3020) { var em = Parse(json); string ra = em != null ? em.auid : null; if (ra == null || ra == SelfAuid()) return; string raw = RecoveredVsEmoji.RawEmoticon(json); if (vsResult != null && RecoveredVsSocial.Current != null) RecoveredVsSocial.Current.Receive(ra, raw); else if (vsEmoji != null) vsEmoji.Receive(ra, raw); return; } // EmoticonManager.SubscribeEmoticonReceiveEvent: el eco propio (IsSelfSendResponse) se ignora
            if (type == 1130 && State == Stage.Reporting) { OnOtherReport(json); return; }
            if (type == 1131 && (State == Stage.Reporting || State == Stage.Playing)) { OnGameResult(json); return; }
            if ((type == 1220 || type == 1070) && (State == Stage.Loading || State == Stage.Ready)) { OnRoomEndedInLoading(type); return; } // OnlineLoadingPresenter (0x4c4 GameEndInLoading / 0x42e RoomDismiss): hasBrokeLoad + cancela la carga + ShowRoomDismissTipDialog
            if (type == 1221 && !sim && State != Stage.Idle && State != Stage.Done) { OnInvalidEnd(); return; } // WSMessageType.GameInvalidEnd -> OnlineVSGameManager.InvalidEnd (0x26D6xxx)
            if (type == 1170) { Debug.Log("[BBPC.RoomBattle] IN 1170 (RequestNextBattleInfo, sala " + roomId + ")"); return; }
            if (type == 1180 && awaitingNext) { OnNextBattle(json); return; }
        }

        // Solo Development Build (paso "vs1040" del driver): reproduce un IN 1040 grabado (Frida) sin red: sin UDP ni WS, el primer jugador hace de "yo".
        public static RecoveredRoomBattle SimFrom1040(RecoveredFrontend frontend, string json)
        {
            var b = frontend.gameObject.AddComponent<RecoveredRoomBattle>(); b.fe = frontend; b.sim = true; b.roomId = "SIM"; b.battleId = 1;
            var m = Parse(json); if (m == null || m.payload == null || m.payload.room == null || m.payload.room.players == null || m.payload.room.players.Length == 0) { Debug.LogWarning("[BBPC.RoomBattle] vs1040: json sin players"); return b; }
            foreach (var p in m.payload.room.players) if (p != null && p.user != null && p.stage_info != null && p.stage_info.stage != null) { b.simSelf = p.user.auid; break; }
            if (Environment.GetEnvironmentVariable("BBPC_SIM_1042") == "match") { b.matchMode = true; RecoveredVsMatching.Show(frontend, null); } // rama de match 1v1 (1040 de sala reutilizado: no hay uno de match)
            b.StartLoading(json); return b;
        }

        // VSHelper.GetSelfRank 0x2766784: el 1210 no trae el rango propio; sale del record de la temporada (battle/season). Sin el, la placa propia salia sin insignia en la carga y en el resultado.
        private static RecoveredBattleRank SelfRank(RecoveredFrontend fe)
        {
            var d = SeasonRank(fe, "rank_info"); if (d == null) return null; Func<string, int> g = k => { object v; return d.TryGetValue(k, out v) ? (int)N(v) : 0; };
            return new RecoveredBattleRank { rank = g("rank"), level = g("level"), star = g("star"), rank_num = g("rank_num"), bonus_point = g("bonus_point") };
        }
        private static void Players1210(RecoveredFrontend fe, RecoveredVs1210Match md, out RecoveredBattlePlayer me1, out RecoveredBattlePlayer rv1)
        {
            int pt = md.play_type == 0 ? 1 : md.play_type; me1 = new RecoveredBattlePlayer { play_type = pt, duty = 1, stage_info = new SongItem { stage = md.stage }, user = md.player_info, rank_info = SelfRank(fe) };
            rv1 = new RecoveredBattlePlayer { play_type = pt == 1 ? 2 : 1, user = md.rival_info_v2.user, rank_info = md.rival_info_v2.rank_info, relation = md.rival_info_v2.relation }; if (rv1.user.player_id != "sim-rival") md.rival_info_v2.realPlayerId = rv1.user.player_id; rv1.realPlayerId = md.rival_info_v2.realPlayerId; rv1.user.player_id = "sim-rival";
        }
        // VSLoadingPresenter.MatchGame: revelacion del rival antes de pedir su registro y cargar.
        public static RecoveredVsMatching Reveal1210(RecoveredFrontend fe, RecoveredVs1210Match md)
        {
            if (RecoveredVsMatching.Current == null || md.rival_info_v2 == null || md.rival_info_v2.user == null || md.player_info == null || md.stage == null) return null;
            RecoveredBattlePlayer me1, rv1; Players1210(fe, md, out me1, out rv1); return RecoveredVsMatching.Current.Reveal(me1, rv1, md.stage, 0);
        }

        // Matchmaking 1v1 por simulacion (RecoveredVsMatch): 1210 real + registro del rival (process/resource/v2) -> misma carga/partida que la sala (StartLoading) sin WS/UDP. Reportes (battle/report, process/report) NO se envian.
        public static RecoveredRoomBattle StartLoadingFrom1210(RecoveredFrontend frontend, string json1210, string processJson)
        {
            var m = SongCatalog.Read<RecoveredVs1210Msg>(json1210); var md = m != null && m.payload != null && m.payload.event_detail != null ? m.payload.event_detail.match : null;
            if (md == null || md.rival_info_v2 == null || md.rival_info_v2.user == null || md.player_info == null || md.stage == null) { Debug.LogWarning("[BBPC.RoomBattle] 1210 incompleto (match/rival_info_v2/player_info/stage)"); return null; }
            WbProcRes res = SongCatalog.Read<WbProcRes>(processJson); WbProcWrap w = null;
            if (res == null || res.processes == null || !res.processes.TryGetValue(md.match_id ?? "", out w) || w.process == null) { Debug.LogWarning("[BBPC.RoomBattle] process/resource/v2 sin registro para match_id=" + md.match_id); return null; }
            var b = frontend.gameObject.AddComponent<RecoveredRoomBattle>(); b.fe = frontend; b.sim = true; b.roomId = "SIM"; b.battleId = 1; b.sim1210 = md; b.simRecord = w.process; b.simPlayType = md.play_type == 0 ? 1 : md.play_type; b.simSelf = md.player_info.auid;
            RecoveredBattlePlayer me1, rv1; Players1210(frontend, md, out me1, out rv1);
            b.start = new RecoveredBattleMsg { type = 1210, payload = new RecoveredBattlePayload { room = new RecoveredBattleRoom { id = "SIM", players = new[] { me1, rv1 } }, event_detail = new RecoveredBattleEvent() } };
            Debug.Log("[BBPC.RoomBattle] 1210 -> carga: " + md.stage.sid + "/" + md.stage.aid + " rival=" + rv1.user.screen_name + " delay=" + md.delay);
            b.BeginLoading(); return b;
        }
        private static RecoveredBattleMsg Parse(string json) { try { return SongCatalog.Read<RecoveredBattleMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.RoomBattle] json ilegible: " + e.Message); return null; } }

        private void StartLoading(string json) { start = Parse(json); BeginLoading(); }
        private void BeginLoading()
        {
            string self = SelfAuid();
            if (start == null || start.payload == null || start.payload.room == null || start.payload.event_detail == null) { Debug.LogWarning("[BBPC.RoomBattle] 1040 sin room/event_detail"); return; }
            foreach (var p in start.payload.room.players) if (p != null && p.user != null && p.user.auid == self) me = p;
            if (me == null || me.stage_info == null || me.stage_info.stage == null) { Debug.LogWarning("[BBPC.RoomBattle] 1040 sin stage_info propio (auid " + self + ")"); return; }
            { var gc = me.stage_info.stage.game_config; if (gc != null && gc.vs_asset != null && !string.IsNullOrEmpty(gc.vs_asset.url)) gc.asset = gc.vs_asset; } // GameConfigure.get_CurrentAsset (0x2CC8E74): VSAsset si tiene url, si no NormalAsset; los stages VS (s28...) solo traen vs_asset
            RecoveredRaceCoin.Prefetch(fe, me.stage_info.stage.game_config); // PlayRoomConfig del evento (monedas VS) durante la carga
            duty = me.duty; State = Stage.Loading; loadStarted = Time.realtimeSinceStartup; lastProgressSent = 0;
            var ev = start.payload.event_detail; var us = ev.udp_server;
            string host = us != null ? (!string.IsNullOrEmpty(us.ip) ? us.ip : us.host) : null;
            Debug.Log("[BBPC.RoomBattle] 1040 IN stage=" + me.stage_info.stage.sid + "/" + me.stage_info.stage.aid + " play_type=" + me.play_type + " duty=" + duty + " udp=" + (string.IsNullOrEmpty(host) ? "no" : "si") + " utoken=" + (string.IsNullOrEmpty(start.payload.room.utoken) ? "no" : "si"));
            string pid = me.user.player_id;
            if (sim) Debug.Log("[BBPC.RoomBattle] vs1040 sim: sin UDP");
            else if (!string.IsNullOrEmpty(host) && !string.IsNullOrEmpty(pid))
                udp = RecoveredRoomUdp.Open(() => fe.Services.CurrentServerTimestamp ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() /* UDPSendMessage: packet.Ts = TimeCorrectionManager.CurrentServerTimestamp (HTTP), no el reloj de OnlineVSTimeSyncer */, host, us.port, start.payload.room.utoken, pid, ev.ping_config != null ? ev.ping_config.interval : 1000, ev.ping_config != null ? ev.ping_config.high_latency_threshold : 100);
            else Debug.LogWarning("[BBPC.RoomBattle] sin udp_server o player_id: no hay UDP");
            if (udp != null && ev.ping_config != null && ev.ping_config.other_high_latency_threshold > 0) udp.RivalSilentMs = ev.ping_config.other_high_latency_threshold;
            roomPk = sim1210 == null && ev.pk_phases_v2 != null && ev.pk_phases_v2.Length > 0 ? ev.pk_phases_v2 : null; pkSelf = new int[roomPk != null ? roomPk.Length : 0]; pkRival = new int[pkSelf.Length]; // IN 1040 event_detail.pk_phases_v2 (LOG_NET_v2:745)
            if (sim && sim1210 == null && Sim1042) udp = RecoveredRoomUdp.OpenSim(pid ?? "sim-self");
            if (udp != null && roomPk != null) udp.RivalPhase = (score, ts) => { int pi = PkPhaseOf(ts); if (pi >= 0) lock (pkLock) pkRival[pi] = score; }; // DealHitNoteAction -> PlayRoomPkPresenter.RefreshRivalPkScore(hitAction.PhaseScore, ts): score<0 se ignora
            var priv = RecoveredPrivateRoom.Current; if (priv != null) priv.SetBattleVisible(false);
            if (sim1210 != null) { RecoveredWebSocket.SetLocation(4, 2, roomId); udp = RecoveredRoomUdp.OpenSim("sim-self"); } else if (!sim) RecoveredWebSocket.SetLocation(matchMode ? 4 : 5, 2, roomId); // GameLocation.Loading (LOG_NET_v2: ws#1 930 app 5 game 2 al cargar, game 3 al jugar, 4 en el resultado)
            if (sim1210 != null && RecoveredVsMatching.Current != null) { vsLoad = RecoveredVsMatching.Current.Reveal(me, Rival(), me.stage_info.stage, sim1210.delay); RecoveredVsMatching.Current.StartFakeRival(); } // 1v1: la revelacion del rival ocurre en la propia escena VSLoading (level7)
            else if (matchMode && RecoveredVsMatching.Current != null) vsLoad = RecoveredVsMatching.Current.Reveal(me, Rival(), me.stage_info.stage, 0); // tambien con 1040: MatchGame -> ScrollerSnapped -> LoadMatchAssets en la escena VSLoading
            else vsLoad = RecoveredVsLoading.Show(fe, me, Rival(), me.stage_info.stage, OnReturnClick); // OnlineVSLoading (escena VS: celdas, VS, RoleInfo, sliders)
            StartCoroutine(LoadFlow());
        }

        private static bool Sim1042 { get { return Debug.isDebugBuild && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BBPC_SIM_1042")); } } // solo prueba (`vs1040`; "match" = rama de match 1v1): juega el 1040 grabado con un rival simulado en vez de esperar el 1042
        // IN 1220 con matchMode (_Start_b__46_2): FinishVersusGame + BackToTab + CreateErrorDialog(mensaje del servidor, "tips", "ok") + WSClose.
        private void MatchEndedInLoading(string json)
        {
            if (FailExit) return; Debug.LogWarning("[BBPC.RoomBattle] IN 1220 durante la carga del match: vuelta a VS"); StopAllCoroutines();
            var mm = System.Text.RegularExpressions.Regex.Match(json, "\"message\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""); var f = fe; string msg = mm.Success ? System.Text.RegularExpressions.Regex.Unescape(mm.Groups[1].Value) : null;
            if (fe.PlayRoom != null && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu(); EndBattle(); if (sock != null) sock.Close();
            RecoveredTipsDialog.ShowServerError(f, f.Navigation.Pages[MainPage.Versus].Root.transform, msg);
        }

        private IEnumerator LoadFlow()
        {
            yield return new WaitForSecondsRealtime(1.3f); // 1150 sale ~1,3 s despues del 1040 IN (LOG_NET_v2:749)
            if (sock != null) sock.Send(1150, "{\"battle_id\":" + battleId + ",\"extra\":{\"sync_time\":" + ServerNow() + ",\"sync_time_success\":true},\"status\":0}");
            if (sock != null) sock.SyncTime(battleId);
            SendProgress(5);
            RecoveredStageContent.RoomBattleStage = true;
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(me.stage_info, true));
            float t0 = Time.realtimeSinceStartup;
            while (true)
            {
                if (fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared) break;
                if (Time.realtimeSinceStartup - t0 > 3f && (fe.Phase == FrontendPhase.MainRoom || fe.Phase == FrontendPhase.Splash)) { Debug.LogWarning("[BBPC.RoomBattle] la carga de la cancion fallo: " + fe.TutorialPreparationError); LoadFailed(); yield break; }
                if (Time.realtimeSinceStartup - t0 > 240f) { Debug.LogWarning("[BBPC.RoomBattle] carga > 240 s: aborto"); LoadFailed(); yield break; }
                int pct = Mathf.Min(95, (int)(fe.LoadingProgress * 100f) / 10 * 10); if (pct >= lastProgressSent + 10) SendProgress(pct);
                if (vsLoad != null) { vsLoad.SetOwnProgress(Mathf.Min(95, (int)(fe.LoadingProgress * 100f))); if (fe.Loading != null && fe.Loading.Root.activeSelf) fe.Loading.Root.SetActive(false); } // la carga del port usa su Loading generico: lo tapa la pantalla VS
                yield return null;
            }
            // EntryEffectPresenter.Init: carga la cache de EE de ambos jugadores durante la carga (VSRoleAssets.CalculateOffsetTs -> EntryEffectTs)
            RecoveredEntryEffectVs.Managed = true; eeSelf.Clear(); eeRival.Clear();
            yield return PrepareVsRoles(me, vsSelf); yield return PrepareVsRoles(Rival(), vsRival); // VSRoleAssets.LoadPlayerPrefabsWithRefresh / TryLoadRivalPrefabsIfNeed: los (hasta 3) roles de cada jugador, durante la carga
            yield return RecoveredVsTour.Preload(fe, Switches, () => this == null || State != Stage.Loading); // TryLoadCommonModeAssets: fondos de switches[]
            { var rvp = Rival(); yield return RecoveredEntryEffectVs.Resolve(me.user != null ? me.user.entry_effects : null, "self", eeSelf, me.rank_info != null ? me.rank_info.rank : 0); yield return RecoveredEntryEffectVs.Resolve(rvp != null && rvp.user != null ? rvp.user.entry_effects : null, "rival", eeRival, rvp != null && rvp.rank_info != null ? rvp.rank_info.rank : 0); }
            { long off = RecoveredEntryEffectVs.OffsetMs(eeSelf, eeRival); eeShift = off > 0 ? off + 1800 : 0; if (eeShift > 0 && Debug.isDebugBuild && sim && Environment.GetEnvironmentVariable("BBPC_SIM_EE_SHORT") == "1") eeShift = 1500; /* solo pruebas: la partida empieza con el efecto a medias */ Debug.Log("[BBPC.RoomBattle] EntryEffectTs=" + off + " ms -> desplazo countdown/inicio " + eeShift + " ms (OnlineVSGameManager.CalculateTs: EE + 0x708)"); }
            if (sim1210 != null && sim1210.pk_phases_v2 != null) yield return RecoveredPkSliders.PreloadBars(sim1210.pk_phases_v2); // TryLoadCommonModeAssets: pk_bar dentro de la carga
            if (roomPk != null) yield return RecoveredPkSliders.PreloadBars(roomPk);
            AttachSession();
            if (DebugLoadHold > 0f) { Debug.Log("[BBPC.RoomBattle] vsloadhold " + DebugLoadHold + " s (solo driver)"); yield return new WaitForSecondsRealtime(DebugLoadHold); }
            SendProgress(100);
            if (vsLoad != null) { vsLoad.SetOwnProgress(100); vsLoad.OwnLoaded(); if (fe.Loading != null) fe.Loading.Root.SetActive(false); }
            State = Stage.Ready;
            Debug.Log("[BBPC.RoomBattle] cargado en " + (int)((Time.realtimeSinceStartup - loadStarted) * 1000) + " ms; esperando 1042 GameWillStart");
            if (sim && sim1210 == null && Sim1042) StartCoroutine(RunMatch(ServerNow() + 3000));
            // VSLoadingPresenter.StartIfNonRealTime: CreateArenaTransitionDialog -> SceneHelper.ShowVSPlayRoom (directo desde la escena VSLoading; el inicio lo fija el delay del 1210, sin 1042)
            if (sim1210 != null && simRecord != null) { var vm = vsLoad as RecoveredVsMatching; while (vm != null && !vm.RivalReady) yield return null; }
            if (sim1210 != null && simRecord != null) RecoveredArenaTransition.Play(fe, fe.transform, () => { if (vsLoad != null) { vsLoad.Dispose(); vsLoad = null; } if (State == Stage.Ready) StartCoroutine(RunMatch(ServerNow() + (eeShift > 0 ? 50 : 800) /* VSPlayRoomPresenter._Start_d__81 0x2D67288: sin efectos de entrada espera 800 ms; con ellos, nada */)); }); // la pagina rota se abre ya sobre el escenario, no sobre el VS (video 6.1, 0:20)
        }

        // IN 1041 (UpdateRivalLoadProgress): loading_progress del jugador rival -> slider del rival.
        private void OnRivalProgress(string json)
        {
            var m = Parse(json); string self = SelfAuid(); if (m == null || m.payload == null || m.payload.room == null || m.payload.room.players == null) return;
            foreach (var p in m.payload.room.players) if (p != null && p.user != null && p.user.auid != self) { vsLoad.SetRivalProgress(p.loading_progress); Debug.Log("[BBPC.RoomBattle] IN 1041 rival loading_progress=" + p.loading_progress); }
        }

        // ReturnButton (OnlineLoadingPresenter.AttemptBackToPrepareRoom): WSWaitServerResponseDialog(vs_online_return_room_wait, WSMessageType 1110 RoomRestart) -> espera el IN 1110 -> BackToPrepareRoom.
        // El OUT 1110 se envia por analogia con los demas OUT de batalla ({battle_id,status:0}): WSSendMessageWithBattleID; formato exacto no visto en los logs.
        private void OnReturnClick()
        {
            if (returning || sock == null) return; returning = true;
            Debug.Log("[BBPC.RoomBattle] ReturnButton: OUT 1110 RoomRestart y espero el IN 1110");
            WaitServer(1110); if (waitDialog == null) StartCoroutine(ReturnTimeout());
        }
        private IEnumerator ReturnTimeout() { yield return new WaitForSecondsRealtime(10f); if (returning && Active) { Debug.LogWarning("[BBPC.RoomBattle] IN 1110 no llego en 10 s: salgo de la sala"); returning = false; EndBattle(); } }
        private void OnRoomRestart(string json)
        {
            // OnlineLoadingPresenter.DealRoomRestartMessage 0x26EB0C0: si el reinicio lo pide el otro, la carga se cancela y se avisa (ShowRoomResetTipDialog 0x26C3084, vs_load_fail_return_room) antes de volver
            var priv = RecoveredPrivateRoom.Current;
            if (!returning && priv != null) { returning = true; StopAllCoroutines(); priv.ShowBattleNotice("vs_load_fail_return_room", "Loading failed, back to the room", () => OnRoomRestart(json)); return; }
            Debug.Log("[BBPC.RoomBattle] IN 1110 RoomRestart: vuelvo a la sala"); returning = false; State = Stage.Done; StopAllCoroutines(); Cleanup();
            if (udp != null) { udp.Close(); udp = null; } if (fe.PlayRoom != null) { fe.PlayRoom.InputObserved = null; fe.PlayRoom.StateChanged -= OnPlayState; if (fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu(); }
            var f = ReturnedToRoom; ReturnedToRoom = null; Finished = null; if (f != null) f(json); Destroy(this);
        }

        // ---- Solo Development Build (paso "vsload" del driver): monta la pantalla de carga VS con jugadores simulados (sin red) y avanza ambos sliders. ----
        public static void SimLoading(RecoveredFrontend frontend, int playType) { var b = frontend.gameObject.AddComponent<RecoveredRoomBattle>(); b.fe = frontend; b.sim = true; b.StartCoroutine(b.SimLoadingFlow(playType)); }
        private IEnumerator SimLoadingFlow(int playType)
        {
            var su = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null; string self = SelfAuid();
            var stage = new SongMetadata { sid = "sim", aid = "sim", title = "Cancion simulada", artist = "Artista simulado", difficulty = 3, difficulty_v2 = 3, boss_name = "Boss", bf_name = "Boyfriend" };
            me = new RecoveredBattlePlayer { play_type = playType, duty = 1, user = su ?? new RecoveredServerUser { auid = self, screen_name = "Yo" }, rank_info = new RecoveredBattleRank { rank = 600, level = 1, star = 1 } };
            var rv = new RecoveredBattlePlayer { play_type = playType == 1 ? 2 : 1, user = new RecoveredServerUser { auid = "sim-rival", screen_name = "RivalSimulado", guild = new RecoveredFriendGuild { guild_name = "Gremio Sim" } }, rank_info = new RecoveredBattleRank { rank = 500, level = 2, star = 2 } };
            vsLoad = RecoveredVsLoading.Show(fe, me, rv, stage, () => { Debug.Log("[BBPC.RoomBattle] vsload: ReturnButton pulsado (sim)"); });
            for (float t = 0; t < 14f; t += Time.unscaledDeltaTime) { if (vsLoad == null) break; vsLoad.SetOwnProgress((int)(t / 14f * 100)); vsLoad.SetRivalProgress((int)(t / 18f * 100)); yield return null; }
            if (vsLoad != null) { vsLoad.SetOwnProgress(100); vsLoad.OwnLoaded(); }
            yield return new WaitForSecondsRealtime(8f); if (vsLoad != null) { vsLoad.Dispose(); vsLoad = null; } Destroy(this);
        }

        private void SendProgress(int pct)
        {
            lastProgressSent = pct;
            string off = pct >= 100 ? ",\"client_offset\":" + RecoveredCountdown.ClientOffsetMs(fe.PlayRoom.Content.Chart.bpm, eeShift) : "";
            if (sock != null) sock.Send(1041, "{\"battle_id\":" + battleId + ",\"loading_progress\":" + pct + off + ",\"status\":0}");
        }

        private void AttachSession()
        {
            Debug.Log("[BBPC.RoomBattle] AttachSession (carga completada: pk_bar precargados)");
            var pr = fe.PlayRoom; var s = pr.Session;
            comboTotal = Math.Max(1, s.Summary().nodeCount); fullScore = me.stage_info.stage.CurrentDifficulty * 1000; vsScore = 0; // VSScoreHelper.GetTotalScore = dificultad*1000; cada combo vale full/total_combo_count (Ghidra VSScoreHelper..ctor 0x2A21E30)
            var prevJ = s.Judged; s.Judged = (n, q) => { if (prevJ != null) prevJ(n, q); OnJudged(n, q); };
            var prevE = s.Ended; s.Ended = r => { if (prevE != null) prevE(r); OnEnded(r); };
            pr.InputObserved = OnInput; pr.StateChanged += OnPlayState;
            RecoveredBattlePlayer rv = Rival(); string self = SelfAuid();
            ApplyVsRoles(pr, me.play_type == 2); StartCoroutine(RecoveredRoleDecors.ShowOnStart(pr)); fe.StartCoroutine(LoadVsDecors(pr)); pr.NoteSpawned += OnSwitchNote; tour = RecoveredVsTour.Attach(fe, Switches);
            pr.SetVsMode(true); if (pr.State == RecoveredPlayState.Prepared) pr.Overlays.Hide(); /* el icono de inicio es de freeplay: level11 no lo tiene, arranca el servidor */ s.NoDeath = true; if (sim && pr.State == RecoveredPlayState.Paused) pr.Resume(); // solo sim: una perdida de foco ANTES de SetVsMode (PauseOnFocusLoss aun true en el freeplay previo) dejaba la partida simulada pausada (icono play) y nunca llegaba al resultado
            hud = RecoveredVsHud.Create(fe, pr, me.play_type, rv != null && rv.user != null ? rv.user.screen_name ?? "" : "", GuildOf(me), GuildOf(rv), me.stage_info.stage.CurrentDifficulty, s.FinishDuration);
            if (hud != null) hud.OnQuit = QuitMatch;
            if (hud != null) { var cv = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); cv.AllowRemote = Application.isPlaying; var mr = RecoveredVsLoading.RolesOf(me); var rr = RecoveredVsLoading.RolesOf(rv); hud.SetHeadIcons(cv, mr.Count > 0 ? mr[0] : null, rr.Count > 0 ? rr[0] : null); }
            if (hud != null) hud.PlaceInfos(pr.Roles);
            if (hud != null) vsEmoji = RecoveredVsEmoji.Attach(fe, hud, pr, me.play_type, self, rv != null && rv.user != null ? rv.user.auid : null, simRecord, sim1210 != null || matchMode ? 4 : 5, battleId, !sim && sock != null ? (Action<int, string>)((t, p) => sock.Send(t, p)) : null, sim && RecoveredVsMatch.SimMode);
            if (udp != null && hud != null) udp.RivalKey = (k, empty) => { if (hud != null && (pr.HideRivalNotes == null || !pr.HideRivalNotes())) hud.RivalKey(k, empty); }; // 0x2D38ADC: con las notas del rival ocultas no hay efecto
            if (udp != null && udp.Live) AttachLive(pr, s);
            if (simRecord != null && simRecord.actions != null) // 1210: las celdas CPU siguen el registro (VSCellStateController) y el rol del rival canta en la cabeza (Judged) y en cada checkpoint
            {
                PrepareRecord(s.Notes); rivalCells.Attach(s); s.CpuPoint = (n, q, check) => { if (check && pr.Roles != null) pr.Roles.Judged(n, q, s.TimeMs); };
            }
            if (hud != null) raceCoin = RecoveredRaceCoin.Attach(fe, pr, hud, me.stage_info.stage.game_config, me.play_type); // Race Coin con evento (VSPlayRoomCoinManager.InitCoinModel)
            if (hud != null) race = RecoveredVsRace.Create(fe, hud, me.play_type == 2); // VSRacePresenter (solo S22/RunSeason)
            if (race != null) RecoveredVsPlatform.Attach(fe, race, me.play_type, me.rank_info != null ? me.rank_info.rank : SelfSeasonRank(), rv != null && rv.rank_info != null ? rv.rank_info.rank : -1); // RoleDecorContainer.RefreshSkateboard (plataformas por rango, solo S22)
            // PkSliders (UI/Stage/PKSliders, PlayRoomPkPresenter): pk_phases_v2 del 1210 o, en sala / match online, de event_detail del 1040 (LOG_NET_v2:745); ahi el rival llega por phase_score
            var pkp = sim1210 != null ? sim1210.pk_phases_v2 : roomPk;
            if (hud != null && pkp != null && pkp.Length > 0)
            {
                string sn = "YOU", rn = rv != null && rv.user != null ? rv.user.screen_name ?? "" : ""; var mr2 = RecoveredVsLoading.RolesOf(me); var rr2 = RecoveredVsLoading.RolesOf(rv);
                PrepareRecord(s.Notes); pk = RecoveredPkSliders.Attach(fe, hud, pkp, sn, rn, simRecord != null ? simRecord.actions : null, s.Notes);
                if (pk != null) pk.SetRace(race, me.play_type == 2);
                if (pk != null && sim1210 == null) pk.SetRivalScores(pkRival);
                if (pk != null && sim1210 == null) pk.SendScore = SendPkScore;
                if (pk != null) pk.SetHeadIcons(fe.GetComponent<RecoveredCoverCache>(), mr2.Count > 0 ? mr2[0] : null, rr2.Count > 0 ? rr2[0] : null);
            }
        }

        private RecoveredVsEmoji vsEmoji; private string matchReply; private bool matchReporting;
        private RecoveredBattlePlayer Rival() { string self = SelfAuid(); if (start != null && start.payload != null && start.payload.room != null && start.payload.room.players != null) foreach (var p in start.payload.room.players) if (p != null && p.user != null && p.user.auid != self) return p; return null; }
        private static string GuildOf(RecoveredBattlePlayer p) { return p != null && p.user != null && p.user.guild != null ? p.user.guild.guild_name : null; }

        private void Update()
        {
            WatchSocket();
            if (hud == null || udp == null || fe.PlayRoom == null || fe.PlayRoom.Session == null || State != Stage.Playing) return;
            hud.SetScores(Live5000(0), udp.RivalScore); if (race != null) race.SetScore(Live5000(0), udp.RivalScore); hud.SetTime(fe.PlayRoom.Session.TimeMs); if (pk != null) pk.Tick(fe.PlayRoom.Session.TimeMs); hud.SetNet(Application.internetReachability == NetworkReachability.NotReachable ? -1 : udp.SelfNetState, udp.RivalNetState); /* LatencyWatcher.GetSelfNetState 0x2C7A900: sin red = -1 */
        }

        // ---- VS 1v1 contra una persona (OnlineVSPlayRoomPresenter) ----
        private bool centralized, rivalGone, interrupted, lagBad; private int lagBadCount, lagOkCount; private double rivalOne; private GameObject waitDialog;
        private sealed class RemoteHit { public int offset; public bool miss; }
        private readonly Dictionary<long, RemoteHit> remote = new Dictionary<long, RemoteHit>(); // (ts, key) -> lo que el rival dijo de esa nota: vsTsHitOffset / vsHitResult
        private static long NoteId(int ts, int key) { return ((long)ts << 3) | (uint)(key & 7); }
        private void AttachLive(RecoveredPlayRoom pr, RecoveredStageSession s)
        {
            int combos = 0; foreach (var n in s.Notes) if (!n.Human) combos += 1 + (n.CheckpointTimes != null ? n.CheckpointTimes.Length : 0); rivalOne = (double)fullScore / Math.Max(1, combos);
            udp.PlayTime = () => fe.PlayRoom != null && fe.PlayRoom.Session != null ? fe.PlayRoom.Session.TimeMs : 0f;
            udp.RivalNote = a => { RemoteHit h; long id = NoteId(a.Ts, a.Key); if (!remote.TryGetValue(id, out h)) remote[id] = h = new RemoteHit { offset = a.TsHitOffset }; if (a.HitResult == 2) { h.miss = true; h.offset = a.TsHitOffset; } };
            udp.RivalLast = OnRivalLast; udp.Global = OnGlobal; s.CpuJudge = JudgeRivalNote;
            pr.RemoteRivalAnim = () => !rivalGone;
            pr.HideRivalNotes = () => lagBad || (!matchMode && udp != null && (udp.SelfNetState == 1 || (!rivalGone && udp.RivalNetState == 1))); // UpdateRivalNotesNeedHide 0x2D37658 -> get_IsPrivateRoomAndHasHighLatency 0x2D3530C: solo latencia alta (1); con el rival fuera (-1) sus notas se siguen viendo
        }
        // VSCellStateController 0x2A213C4: la nota del rival se resuelve con lo recibido; sin datos es Miss al pasar ts + 150.
        // En matchmaking y con el rival desconectado, VSDealRecord cuenta ese Miss en local (ViewModelNeedRecord 0x2D3AEB4): resta un combo de la puntuacion del rival. En sala privada el marcador se queda como estaba.
        private HitQuality JudgeRivalNote(RecoveredStageNote n, float t)
        {
            RemoteHit h; int limit = n.Action.ts + 150;
            if (remote.TryGetValue(NoteId(n.Action.ts, n.Action.key), out h))
            {
                if (h.miss) return t >= (n.Head != HitQuality.None ? h.offset : limit) ? HitQuality.Miss : HitQuality.None;
                return t >= h.offset ? HitQuality.Perfect : HitQuality.None;
            }
            if (t <= limit) return HitQuality.None;
            if (rivalGone && matchMode && udp != null) udp.LocalRivalMiss(rivalOne);
            return HitQuality.Miss;
        }
        // DealRemoteHitActions 0x2D36600 con lastHitAction: PlayRoleHitAnim 0x2D3C244 (el toque vacio solo mueve al rol en sala privada), UpdateRivalRoleIfNeed 0x2D3C408 y DealLagForHideNote 0x2D3C45C (mas de 150 ms, 5 veces -> ocultar; 1 buena -> mostrar).
        private void OnRivalLast(RoomUdpHitAction a)
        {
            var pr = fe.PlayRoom; if (pr == null || pr.Session == null || State != Stage.Playing) return;
            if (pr.Roles != null && (a.Type == 1 || !matchMode)) pr.Roles.PlayVsHit(vsRival.boss, a.Key, a.HitResult == 1 || a.HitResult == 2);
            SetRole(vsRival, a.RoleIndex);
            if ((long)pr.Session.TimeMs - a.TsHitOffset > 150) { if (++lagBadCount >= 5) { if (!lagBad) Debug.Log("[BBPC.RoomBattle] notas del rival ocultas por retraso"); lagBad = true; lagOkCount = 0; } }
            else if (++lagOkCount >= 1) { lagBad = false; lagBadCount = 0; }
        }
        // SendPkScore 0x2817950: a fin+300 ms, solo si el 1042 trajo is_centralized; [propio, rival].
        private void SendPkScore(int phase, int own, int rivalScore)
        {
            if (!centralized || udp == null || !udp.Live) return; var rv = Rival(); string rid = rv != null && rv.user != null && !string.IsNullOrEmpty(rv.user.player_id) ? rv.user.player_id : udp.RivalPlayerId;
            udp.SendSync(RoomUdpSyncEvent.PkScore, phase, new List<RoomUdpPkResult> { new RoomUdpPkResult { PlayerId = me.user.player_id, Score = own }, new RoomUdpPkResult { PlayerId = rid, Score = rivalScore } });
        }
        // GLOBAL_MESSAGE tipo 3 -> PlayRoomPkPresenter.SyncPkScore 0x2817CCC: manda el servidor en los dos lados (barra, decision de fase y pk_results del 1130).
        private void OnGlobal(RoomUdpGlobalMessage g)
        {
            if (g.Type != 3 || g.PhaseId < 0 || g.PhaseId >= pkSelf.Length) return; int? own = null, riv = null;
            foreach (var k in g.PkResults) if (k.PlayerId == me.user.player_id) own = k.Score; else riv = k.Score;
            if (own.HasValue) pkSelf[g.PhaseId] = own.Value; if (riv.HasValue) lock (pkLock) pkRival[g.PhaseId] = riv.Value;
            if (pk != null) pk.SyncScores(g.PhaseId, own, riv); Debug.Log("[BBPC.RoomBattle] PK fase " + g.PhaseId + " del servidor: propio=" + own + " rival=" + riv);
        }
        // WS cerrado con los reintentos agotados (WSState 0): StartSubscribeRoomState b__181_0 0x2D3D228 en partida y _SendBattleResultAsync_d__49 al reportar -> ShowGameInterruptedDialog. En sala privada lo vigila RecoveredPrivateRoom.
        private void WatchSocket()
        {
            if (!matchMode || sim || interrupted || got1131 || sock == null || !sock.ClosedByRemote || (State != Stage.Playing && State != Stage.Reporting)) return;
            interrupted = true; Debug.LogWarning("[BBPC.RoomBattle] WS de la partida perdido: dialogo de partida interrumpida"); StopAllCoroutines(); CloseWait();
            if (fe.PlayRoom != null && fe.PlayRoom.Audio != null) fe.PlayRoom.Audio.StopPlayback();
            RecoveredOnlineAlert.ShowGameInterrupted(fe, () => { if (fe.PlayRoom != null && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu(); EndBattle(); });
        }
        private void CloseWait() { if (waitDialog != null) Destroy(waitDialog); waitDialog = null; }
        private void OnDestroy() { CloseWait(); }
        // WSWaitServerResponseDialog (Show 0x26C5CF0, .ctor 0x26C61C4): envia su WSMessageType con battle_id, espera la respuesta sin limite y a los 10 s enseña Cancel, que saca de la sala.
        private void WaitServer(int type)
        {
            sock.Send(type, "{\"battle_id\":" + battleId + ",\"status\":0}"); CloseWait();
            waitDialog = RecoveredWaitForResultDialog.Show(fe, fe.transform, RecoveredLocalization.Text("vs_online_return_room_wait", "Waiting to return to the room..."), EndBattle);
        }

        public void CleanupNow() { Cleanup(); }
        private void Cleanup()
        {
            CloseWait();
            if (raceCoin != null) { raceCoin.Dispose(); raceCoin = null; } frenzyRc = null; if (vsLoad != null) { vsLoad.Dispose(); vsLoad = null; } if (hud != null) { hud.Dispose(); hud = null; } if (vsResult != null) { vsResult.Dispose(); vsResult = null; }
            if (tour != null) { Destroy(tour.gameObject); tour = null; }
            if (fe != null && fe.PlayRoom != null) { fe.PlayRoom.NoteSpawned -= OnSwitchNote; fe.PlayRoom.SetVsMode(false); }
        }

        // ---- Solo Development Build (paso "vssim" del driver): simula 1040 (jugadores/stage), HitActions del rival, NET_INFO y 1131 sin red ni POST. Requiere una cancion ya en Playing. ----
        public static RecoveredRoomBattle CreateSim(RecoveredFrontend frontend, int playType)
        {
            var b = frontend.gameObject.AddComponent<RecoveredRoomBattle>(); b.fe = frontend; b.sim = true; b.simPlayType = playType; return b;
        }
        // Solo Development Build (paso "vs1210"): 1210 grabado + registro del rival (process/resource/v2) -> partida contra el registro, sin red ni POST. match/v2 y el resto del matchmaking 1v1 NO estan portados.
        public static RecoveredRoomBattle CreateSimFrom1210(RecoveredFrontend frontend, string json1210, string processJson)
        {
            var m = SongCatalog.Read<RecoveredVs1210Msg>(json1210); var md = m != null && m.payload != null && m.payload.event_detail != null ? m.payload.event_detail.match : null;
            if (md == null || md.rival_info_v2 == null || md.rival_info_v2.user == null) { Debug.LogWarning("[BBPC.RoomBattle] 1210 sin match/rival_info_v2"); return null; }
            WbProcRes res = SongCatalog.Read<WbProcRes>(processJson); WbProcWrap w = null;
            if (res == null || res.processes == null || !res.processes.TryGetValue(md.match_id ?? "", out w) || w.process == null) { Debug.LogWarning("[BBPC.RoomBattle] process/resource/v2 sin registro para match_id=" + md.match_id); return null; }
            var b = frontend.gameObject.AddComponent<RecoveredRoomBattle>(); b.fe = frontend; b.sim = true; b.simPlayType = md.play_type == 0 ? 1 : md.play_type; b.sim1210 = md; b.simRecord = w.process;
            Debug.Log("[BBPC.RoomBattle] 1210 TransferToSimulation match=" + md.match_id + " rival=" + md.rival_info_v2.user.screen_name + " is_degrade=" + (md.stats != null && md.stats.is_degrade) + " delay=" + md.delay + " dummy result/kill/fever=" + (md.dummy != null ? md.dummy.result_delay + "/" + md.dummy.kill_delay + "/" + md.dummy.fever_delay : "-") + " acciones=" + (w.process.actions != null ? w.process.actions.Length : 0));
            return b;
        }
        public void StartSim()
        {
            var pr = fe.PlayRoom; var d = pr.Content.Definition; string self = SelfAuid();
            var su = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null;
            var stage = new SongMetadata { sid = d.sid, aid = d.aid, title = d.title, artist = d.artist, difficulty = pr.StageDifficulty, difficulty_v2 = pr.StageDifficulty };
            me = new RecoveredBattlePlayer { play_type = simPlayType, duty = 1, stage_info = new SongItem { stage = stage }, user = new RecoveredServerUser { auid = self, screen_name = su != null ? su.screen_name : "Yo", player_id = "sim-self" } };
            var rv = new RecoveredBattlePlayer { play_type = simPlayType == 1 ? 2 : 1, user = sim1210 != null ? sim1210.rival_info_v2.user : new RecoveredServerUser { auid = "sim-rival", screen_name = "RivalSimulado", player_id = "sim-rival", guild = new RecoveredFriendGuild { guild_name = "Gremio Sim" } } };
            if (sim1210 != null) { rv.user.player_id = "sim-rival"; }
            start = new RecoveredBattleMsg { payload = new RecoveredBattlePayload { room = new RecoveredBattleRoom { id = "SIM", players = new[] { me, rv } } } };
            roomId = "SIM"; State = Stage.Playing; udp = RecoveredRoomUdp.OpenSim("sim-self"); AttachSession(); StartCoroutine(simRecord != null ? SimRecorded() : SimRival());
            if (Environment.GetEnvironmentVariable("BBPC_EE_VS") == "sim") { var v = RecoveredEntryEffectPlayer.Shipped("vip"); if (v != null) { eeSelf.Add(v); eeRival.Add(v); long o = RecoveredEntryEffectVs.OffsetMs(eeSelf, eeRival); Debug.Log("[BBPC.RoomBattle] vssim EE: EntryEffectTs=" + o + " ms"); StartCoroutine(PlayEntryEffects()); } }
            Debug.Log("[BBPC.RoomBattle] vssim: partida simulada (sin red) playType=" + simPlayType);
        }
        // Rival = registro grabado: cada accion se reproduce a su ts_hit_offset (HitActions Type 1 con el puntaje acumulado y HitResult del registro; 5 perfect, 4 great, 3 good, 2 miss); miss_events restan y cortan el combo (igual que WorldBoss).
        private List<int[]> recordMiss; private int rivalCombo; // notas del lado CPU ausentes del registro (ts+150, key); combos del lado del rival
        private readonly RecoveredRivalRecord rivalCells = new RecoveredRivalRecord();
        private List<int[]> recordChecks; // (ts, key) de los checkpoints de hold que puntua el rival grabado
        // Registro del rival -> lo que puntua su lado CPU. CombineRecordToBeatMap (0x29F5808) pone vsHitResult = ComputeHitResult y vsCheckHitCount (ausente = -1, ctor 0x29F2D8C; los rivales ficticios no traen ninguno).
        // VSCellStateController.DealHoldCellModelHit: con cabeza distinta de Miss, cada checkpoint i vale Perfect al llegar a ts + intervalo*(i+1) - 60 (HoldIntermediateCheckDelta 0x2D0E7BC), hasta vsCheckHitCount o, si es -1, mientras no pase ts_hit_end + 60.
        private void PrepareRecord(IList<RecoveredStageNote> notes)
        {
            if (recordChecks != null || notes == null || simRecord == null || simRecord.actions == null) return; recordChecks = new List<int[]>(); var seen = new HashSet<RecoveredStageNote>();
            foreach (var a in simRecord.actions)
            {
                int limit = a.hit_result == 0 ? -1 : a.hit_check_count; a.hit_result = RecoveredLegacyRules.RecordedHitResult(a.hit_result == 0 ? -1 : a.hit_result, a.ts, a.ts_hit_offset, a.ts_hit_end);
                foreach (var n in notes) if (!n.Human && n.Action.ts == a.ts && n.Action.key == a.key) { seen.Add(n); if (n.Action.action_flag == 1 && a.hit_result != 2) rivalSwitch.Add(new[] { a.ts_hit_offset, a.key }); break; }
                RecoveredStageNote note = null; foreach (var n in notes) if (n.Hold && n.Action.ts == a.ts && n.Action.key == a.key) { note = n; if (!n.Human) break; }
                rivalCells.Add(a.ts, a.key, a.ts_hit_offset, 0, a.hit_result, 0); if (note == null || a.hit_result == 2) continue; int done = 0;
                foreach (int t in note.CheckpointTimes) { if (limit >= 0 ? done >= limit : a.ts_hit_end + 60 <= t - 60) break; recordChecks.Add(new[] { Math.Max(t - 60, a.ts_hit_offset), a.key }); done++; }
                rivalCells.Add(a.ts, a.key, a.ts_hit_offset, limit >= 0 ? a.ts_hit_end : a.ts_hit_end + 60, a.hit_result, done); a.hit_check_count = done;
            }
            // Celda CPU sin tsHitOffset (nota que el registro no tiene): Miss al pasar ts+150 (VSCellStateController 0x2A213C4). Es de donde salen los Miss del rival; miss_events trae los mismos en los registros humanos y falta en los ficticios.
            // VSScoreHelper..ctor 0x2A21E30: el rival reparte TotalScore entre SUS combos (riverComboCount, VSRefreshVSScoreHelper 0x2D08064), no entre los del jugador.
            recordMiss = new List<int[]>(); foreach (var n in notes) if (!n.Human) { rivalCombo += 1 + (n.CheckpointTimes != null ? n.CheckpointTimes.Length : 0); if (!seen.Contains(n)) recordMiss.Add(new[] { (int)n.Action.ts + 150, n.Action.key }); }
            Debug.Log("[BBPC.RoomBattle] registro del rival: combos=" + rivalCombo + " (propios " + comboTotal + ") sin registrar=" + recordMiss.Count);
        }
        private IEnumerator SimRecorded()
        {
            PrepareRecord(fe.PlayRoom != null && fe.PlayRoom.Session != null ? fe.PlayRoom.Session.Notes : null);
            var ev = new List<KeyValuePair<int, RoomUdpHitAction>>(); double one = (double)fullScore / Math.Max(1, rivalCombo > 0 ? rivalCombo : comboTotal), score = 0; int combo = 0;
            var acts = new List<KeyValuePair<int, int[]>>(); // (ts, {tipo 0=accion 1=miss, key, hit_result})
            if (simRecord.actions != null) foreach (var a in simRecord.actions) acts.Add(new KeyValuePair<int, int[]>(a.hit_result == 2 ? a.ts + 150 : a.ts_hit_offset, new[] { 0, a.key, a.hit_result }));
            if (recordChecks != null) foreach (var c in recordChecks) acts.Add(new KeyValuePair<int, int[]>(c[0], new[] { 0, c[1], 5 }));
            if (recordMiss != null) foreach (var m in recordMiss) acts.Add(new KeyValuePair<int, int[]>(m[0], new[] { 1, m[1], 2 }));
            else if (simRecord.miss_events != null) foreach (var m in simRecord.miss_events) acts.Add(new KeyValuePair<int, int[]>(m.ts, new[] { 1, m.key, 2 }));
            acts.Sort((x, y) => x.Key.CompareTo(y.Key));
            foreach (var kv in acts)
            {
                int hr = kv.Value[2]; score += kv.Value[0] == 1 || hr == 2 ? -one : hr == 5 ? one : hr == 4 ? one * 0.75 : hr == 3 ? one * 0.5 : 0; if (score < 0) score = 0; if (score > fullScore) score = fullScore;
                combo = kv.Value[0] == 1 || hr == 2 ? 0 : combo + 1;
                ev.Add(new KeyValuePair<int, RoomUdpHitAction>(kv.Key, new RoomUdpHitAction { Type = 1, Key = kv.Value[1], HitResult = hr, Ts = kv.Key, TsHitOffset = kv.Key, Score = (int)Math.Round(score), Combo = combo }));
            }
            rivalSwitch.Sort((x, y) => x[0].CompareTo(y[0])); int i = 0, sw = 0; Debug.Log("[BBPC.RoomBattle] vs1210: reproduciendo " + ev.Count + " eventos del rival, SwitchBF acertadas=" + rivalSwitch.Count);
            while (State == Stage.Playing && udp != null && (i < ev.Count || sw < rivalSwitch.Count))
            {
                var pr = fe.PlayRoom; if (pr == null || pr.Session == null) { yield return null; continue; }
                while (i < ev.Count && ev[i].Key <= pr.Session.TimeMs) { udp.InjectRival("sim-rival", ev[i].Value); i++; }
                while (sw < rivalSwitch.Count && rivalSwitch[sw][0] <= pr.Session.TimeMs) SwitchRole(vsRival, rivalSwitch[sw++][1]);
                yield return null;
            }
        }
        private IEnumerator SimRival()
        {
            int score = 0, combo = 0, i = 0, simPh = -1, simPts = 0;
            while (State == Stage.Playing && udp != null)
            {
                yield return new WaitForSecondsRealtime(0.6f); if (udp == null) yield break; i++; int key = i % 4;
                udp.InjectRival("sim-rival", new RoomUdpHitAction { Type = 0, Key = key, Score = score, Combo = combo });
                if (i % 2 == 0) { score = Math.Min(fullScore, score + (int)Math.Round((double)fullScore / Math.Max(1, comboTotal))); combo++; /* mismo valor por perfect y tope dificultad*1000 que el jugador (VSScoreHelper.GetTotalScore) */ udp.InjectRival("sim-rival", new RoomUdpHitAction { Type = 1, Key = key, HitResult = 5, Score = score, Combo = combo }); }
                if (roomPk != null) { int ph = PkPhaseOf((int)fe.PlayRoom.Session.TimeMs); if (ph != simPh) { simPh = ph; simPts = 0; } if (ph >= 0) udp.InjectRival("sim-rival", new RoomUdpHitAction { Type = 1, Key = key, HitResult = 5, Score = score, Combo = combo, Ts = (int)fe.PlayRoom.Session.TimeMs, PhaseScore = simPts += 3 }); }
                if (i == 12) udp.InjectRivalNet("sim-rival", 1); if (i == 20) udp.InjectRivalNet("sim-rival", 0); if (i == 28 && hud != null) hud.SetRivalLeft(); /* solo sim: rival fuera */
            }
        }
        // BBPC_SIM_EXTRA="tipo:cant,..." (sin comillas: el entorno del Player las pierde); tipo:cant[:id_coleccion]; ej. real LOG_NET_v2:18429 = 11:1:s28_mariomadness,1:3,1:3,1:3,15:1 (type 1 con convert_refer = coleccion convertida en diamantes)
        private static RecoveredTaskReward[] SimExtra(string v)
        {
            if (string.IsNullOrEmpty(v)) return null; var l = new System.Collections.Generic.List<RecoveredTaskReward>();
            foreach (var p in v.Split(',')) { var q = p.Split(':'); int t, n; if (q.Length >= 2 && int.TryParse(q[0], out t) && int.TryParse(q[1], out n)) l.Add(new RecoveredTaskReward { type = t, quantity = n, keepsake = q.Length > 2 ? new RecoveredRewardKeepsake { id = q[2] } : null }); }
            return l.ToArray();
        }
        private RecoveredBattleReport SimResult(RecoveredStageResult r)
        {
            int own = RecoveredVsRound.I(vsScore), rs = udp != null ? udp.RivalScore : 0; if (Debug.isDebugBuild && RecoveredVsMatch.SimMode && Environment.GetEnvironmentVariable("BBPC_SIM_NARROW") == "1") rs = own + 50; // solo sim: marcador ajustado
            int simRel; var simEx = Environment.GetEnvironmentVariable("BBPC_SIM_EXTRA"); int simDia; bool hasDia = int.TryParse(Environment.GetEnvironmentVariable("BBPC_SIM_DIAMOND"), out simDia); /* solo sim: gain_diamond + multiple_factors reales de LOG_NET_v2:18429 */ return new RecoveredBattleReport { gain_diamond = hasDia ? (int?)simDia : null, multiple_factors = hasDia ? new float[] { 2, 3, 4, 5, 4, 3, 2 } : null, extra_rewards = SimExtra(simEx), relics = int.TryParse(Environment.GetEnvironmentVariable("BBPC_SIM_RELICS"), out simRel) ? (int?)simRel : null, score = own, perfect = r.perfect, great = r.great, good = r.good, miss = r.miss, battle = new RecoveredBattleRoomResult { result = own > rs ? 2 : own < rs ? 0 : 1, rival_score = rs, rival_perfect = udp != null ? udp.RivalPerfect : 0, rival_great = udp != null ? udp.RivalGreat : 0, rival_good = udp != null ? udp.RivalGood : 0, rival_miss = udp != null ? udp.RivalMiss : 0 } };
        }

        private IEnumerator RunMatch(long startTs)
        {
            State = Stage.Playing; RecoveredWebSocket.SetLocation(sim1210 != null || matchMode ? 4 : 5, 3, roomId); // GameLocation.PlayRoom (match: app 4, Logs_frida_v3 #518)
            long wait = startTs - ServerNow(); Debug.Log("[BBPC.RoomBattle] 1042 GameWillStart start_ts en " + wait + " ms");
            if (wait < 0) { Debug.LogWarning("[BBPC.RoomBattle] start_ts ya pasado (OnlineLoadingPresenter.StartGame: vs_return_by_load_fail): aborto"); Abort(); yield break; } // original: dialogo de error y vuelta
            // IN 1042 -> OnlineLoadingPresenter.StartGame 0x26EB4DC -> EnterPlayRoom 0x26EB7B4: CreateArenaTransitionDialog.Init(mid = SceneHelper.EnterOnlinePlayRoomWithUnloadLoading (b__19_0 0x26EC358), finish = inicio de partida con start_ts (b__1 0x26EC468)): animacion FIGHT al entrar.
            if (matchMode && vsLoad != null) vsLoad.SetRivalProgress(100); // VSLoadingPresenter._TryStartIfTransferToOnline_d__66
            if (!sim || (Sim1042 && sim1210 == null)) RecoveredArenaTransition.Play(fe, fe.transform, () => { if (vsLoad != null) { vsLoad.Dispose(); vsLoad = null; } });
            if (eeShift > 0) StartCoroutine(PlayEntryEffects());
            if (wait > 300) yield return new WaitForSecondsRealtime((wait - 300) / 1000f);
            if (sock != null) sock.Send(1160, "{\"battle_id\":" + battleId + ",\"extra\":{\"sync_time\":" + ServerNow() + ",\"sync_time_success\":true},\"status\":0}");
            startTs += eeShift; // CurrentCountDownStartTs / CurrentMatchStartTs = start_ts + diff (diff = EE + 1800 con efectos)
            while (ServerNow() < startTs) yield return null;
            // OnlineVSPlayRoomPresenter: la cuenta atras sigue el reloj de servidor desde start_ts (CountDownStartTs = start_ts + 0) y el audio se agenda en start_ts + 4*periodo + 16 + 1000 ms (RecoveredPlayRoom.StartPreparedPlaybackVs).
            if (vsLoad != null) { vsLoad.Dispose(); vsLoad = null; } // OnlineLoadingPresenter.EnterPlayRoom: la pantalla de carga se va al entrar a la partida
            fe.PlayRoom.StartPreparedPlaybackVs(ServerNow, startTs, simRecord == null && sim1210 == null);
            if (simRecord != null) StartCoroutine(SimRecorded()); else if (sim && sim1210 == null) StartCoroutine(SimRival());
            Debug.Log("[BBPC.RoomBattle] partida iniciada en start_ts (+" + (ServerNow() - startTs) + " ms)");
        }

        // OnlineVSPlayRoomPresenter.CheckGameSyncStart -> ShowBothPlayerEntryEffect (EntryEffectStartTs = ahora + 1000 ms al entrar a la sala de juego).
        private IEnumerator PlayEntryEffects()
        {
            var rr = fe.PlayRoom != null ? fe.PlayRoom.Roles : null; if (rr == null) yield break;
            bool selfBoss = me != null && me.play_type == 2; // InitData: play_type 2 -> el propio es el lado boss
            // VSPlayRoomPresenter._Start_d__81 (repeticion): SetCanvasEnable(false) y ShowBothPlayerEntryEffect nada mas entrar, asi que la pagina rota se abre sin HUD (video 6.1, 0:21). La espera de 1 s es solo de la partida online.
            var canv = new System.Collections.Generic.List<Canvas>(); if (sim1210 != null) { if (hud != null) canv = hud.SetCanvasEnable(false, null); } else yield return new WaitForSecondsRealtime(1f); // OnlineVSPlayRoomPresenter.SetCanvasEnable(false) -> mainCanvas.enabled = false mientras dura el EE (aqui: canvas del HUD VS; el fondo/roles del port viven en View y no se tocan)
            yield return RecoveredEntryEffectVs.ShowBoth(selfBoss ? rr.BossRoot : rr.BfRoot, eeSelf, selfBoss ? rr.BfRoot : rr.BossRoot, eeRival, on =>
            {
                if (!on) rr.ShowVsDecors(true); /* SetCanvasEnable(true) 0x2D37F5C -> SetRoleDecorsEnable(true) */ if (hud == null || (on && canv.Count > 0)) return; canv = hud.SetCanvasEnable(!on, on ? null : canv);
            }, rr.SceneCamera);
        }

        // VSScoreHelper.GetPlayerOneComboHitScore: Miss -100%, Good 50%, Great 75%, Perfect 100% de full/total_combo_count (el miss RESTA).
        private double HitVs(HitQuality q) { double one = (double)fullScore / comboTotal; switch (q) { case HitQuality.Perfect: return one; case HitQuality.Great: return one * 0.75; case HitQuality.Good: return one * 0.5; case HitQuality.Miss: return -one; default: return 0; } }
        private int Live5000(int unused) { return RecoveredVsRound.I(vsScore); }

        private void OnInput(LaneContact c, float time)
        {
            if (c.Phase != LaneInputPhase.Began) return;
            if (sim1210 == null && fe.PlayRoom.Roles != null) fe.PlayRoom.Roles.PlayVsHit(vsSelf.boss, c.Key, false); // 0x2D38EA0: cada pulsacion hace cantar al rol propio, menos en la partida traspasada a simulacion
            if (udp == null) return;
            var s = fe.PlayRoom.Session; ownScore = Live5000(s.Score.Score); ownCombo = s.Score.CurrentCombo;
            udp.AddAction(new RoomUdpHitAction { Key = c.Key, TsHitOffset = (int)time, Score = ownScore, Combo = ownCombo, RoleIndex = vsSelf.index }); // pulsacion cruda (type 0): vista en el log sin hit_result
        }

        private void OnJudged(RecoveredStageNote n, HitQuality q)
        {
            if (udp == null || !n.Human) return;
            int roleIndex = vsSelf.index; // GetSelfRoleIndex se lee al emitir el golpe y ViewModelNeedRecord 0x2D3AEB4 emite antes de TrySwitchRole: la nota SwitchBF lleva todavia el rol anterior
            if (n.Action.action_flag == 1 && q != HitQuality.Miss && switched.Add(n)) SwitchRole(vsSelf, n.Action.key);
            var s = fe.PlayRoom.Session; vsScore = Math.Min(fullScore, Math.Max(0.0, vsScore + HitVs(q))); // GameStageViewModel.VSAddPlayerScore 0x2CF8D3C: score<=0 -> 0 y tope TotalScore (VSScoreHelper+0x28)
            ownScore = Live5000(0); ownCombo = s.Score.CurrentCombo; if (q != HitQuality.Miss && hud != null) hud.HitHead(true);
            if (sim1210 != null) // registro de golpes propio (VSPlayerHitRecordModel, formato de process/resource/v2): accion al juzgar; los Miss van a miss_events; combo_events por cada combo
            {
                int th = (int)s.TimeMs;
                if (q != HitQuality.Miss) pkHits.Add(new[] { n.Action.ts, (int)q }); if (q != HitQuality.Miss && pk != null) pk.SelfHit(n.Action.ts, (int)q); /* ts de la NOTA, no del golpe: PreparePkAction marca cell+0x5F en las que empiezan dentro de la fase y el juicio solo mira esa marca (VSPlayRoomPresenter.<InitializeViewModel>b__1 0x2D66BD4) */ // PlayRoomPkPresenter.CalculatePkScore: cada juicio suma PlayRoomPkManager.GetScore (InnerHitResult 3/4/5 -> 1/2/3) a la fase actual
                if (q == HitQuality.Miss) procMiss.Add("{\"ts\":" + (int)n.Action.ts + ",\"key\":" + n.Action.key + "}");
                else
                {
                    // VSPlayerHitRecordManager.AddAction 0x29F6... (por id de accion): la 1a llamada crea {ts,key,ts_hit_offset,ts_hit_end=0,hit_result,hit_check_count=-1}; las siguientes (checkpoints del hold) solo actualizan ts_hit_end y hit_check_count=max.
                    int idx; bool hold = n.CheckpointTimes != null && n.CheckpointTimes.Length > 0;
                    if (!procIdx.TryGetValue(n, out idx)) { procIdx[n] = procAct.Count; procAct.Add(new[] { (int)n.Action.ts, n.Action.key, th, 0, (int)q, -1 }); }
                    else { var a2 = procAct[idx]; a2[3] = th; { int c; procChk.TryGetValue(idx, out c); procChk[idx] = ++c; a2[5] = Math.Max(a2[5], c); } }
                }
                // PlayRoomResultNodes.VSUpdatePlayerResult 0x2CFDDA8 y AddMissHitResult 0x2CFDD18: el fallo lleva el ts de la nota; el combo se apunta tambien en el fallo (nota + 151) y en los checkpoints con su instante teorico. Igual en los registros reales de process/resource/v2.
                int point = -1; if (n.Hold) for (int i = 0; i < n.Checkpoints.Length; i++) if (n.Checkpoints[i].HasValue) point = i;
                procCombo.Add("{\"ts\":" + (point >= 0 ? n.CheckpointTimes[point] : q == HitQuality.Miss ? (int)n.Action.ts + 151 : th) + ",\"combo\":" + s.Score.CurrentCombo + "}");
            }
            // PlayRoomPkPresenter.CalculatePkScore (via OnlineVSPlayRoomPresenter.<InitializeViewModel>b__0): solo notas isPkNode (ts dentro de una fase PK); suma GetScore (3/4/5 -> 1/2/3) a la fase y envia su total como phase_score; el resto -1.
            int phaseScore = -1, pph = PkPhaseOf((int)n.Action.ts); if (pph >= 0) { if (q == HitQuality.Good || q == HitQuality.Great || q == HitQuality.Perfect) pkSelf[pph] += (int)q - 2; phaseScore = pkSelf[pph]; if (pk != null && q != HitQuality.Miss) pk.SelfHit(n.Action.ts, (int)q); }
            // <InitializeViewModel>b__0 0x2D3E050: HitCheckPoint = vsCheckHitCount, checkpoints del hold ya acertados (0 en la cabeza, en las notas simples y en Miss). NoteType (EffectNodeType) no se envia: el port no tiene esas notas y LOG_NET_v2 no trae ninguna.
            int check = 0; if (q != HitQuality.Miss && n.Hold) foreach (var c in n.Checkpoints) if (c.HasValue && ResultCounts.IsValid(c.Value.Quality)) check++;
            udp.AddAction(new RoomUdpHitAction { Type = 1, Key = n.Action.key, Ts = (int)n.Action.ts, TsHitOffset = (int)s.JudgeMs, HitCheckPoint = check, RoleIndex = roleIndex, HitResult = (int)q, Score = ownScore, Combo = ownCombo, PhaseScore = phaseScore });
        }

        private void OnPlayState(RecoveredPlayState st)
        {
            if (st != RecoveredPlayState.Closed || !(State == Stage.Reporting || State == Stage.Playing || State == Stage.Done)) return;
            Cleanup();
            if (sim) { State = Stage.Done; if (udp != null) { udp.Close(); udp = null; } fe.PlayRoom.InputObserved = null; fe.PlayRoom.StateChanged -= OnPlayState; Destroy(this); return; }
            // El jugador deja los resultados: el original pide la siguiente batalla con OUT 1180 {battle_id,status:0} (GoToNextBattle, LOG_NET_v2:19257) y vuelve a la sala con el IN 1180 propio (battle_id+1).
            if (got1131 && !matchMode && sock != null && State != Stage.Done && !awaitingNext) { awaitingNext = true; if (udp != null) { udp.Close(); udp = null; } fe.PlayRoom.InputObserved = null; fe.PlayRoom.StateChanged -= OnPlayState; sock.Send(1180, "{\"battle_id\":" + battleId + ",\"status\":0}"); StartCoroutine(NextWait()); return; }
            EndBattle();
        }

        // VSRoleAsset de cada jugador: roles con prefab cargado (IsSinglePrefabAsset = uno solo) y el que esta en pantalla.
        private sealed class VsRoles { public bool boss; public readonly List<RecoveredServerRole> roles = new List<RecoveredServerRole>(); public readonly List<string> md5 = new List<string>(); /* null = BF_Default */ public readonly List<List<RecoveredRoleDecors.Part>> decors = new List<List<RecoveredRoleDecors.Part>>(); public int index; }
        private readonly VsRoles vsSelf = new VsRoles(), vsRival = new VsRoles(); private RecoveredVsTour tour;
        private readonly HashSet<RecoveredStageNote> switched = new HashSet<RecoveredStageNote>(); private readonly List<int[]> rivalSwitch = new List<int[]>(); // (ts_hit_offset, key) de las SwitchBF que el registro del rival acerto
        private RecoveredTeamVsMatch.TvSwitch[] Switches { get { return sim1210 != null ? sim1210.switches : start != null && start.payload != null && start.payload.event_detail != null ? start.payload.event_detail.switches : null; } }
        private IEnumerator PrepareVsRoles(RecoveredBattlePlayer p, VsRoles set)
        {
            // El indice viaja en RoleIndex: cada rol del jugador conserva su posicion. El BF por defecto tambien es un rol (LoadPrefabAsync d__85 lo carga del juego) y uno que aqui no se puede cargar sale como BF_Default sin correr a los demas.
            set.roles.Clear(); set.md5.Clear(); set.decors.Clear(); set.index = 0; var all = RecoveredVsLoading.RolesOf(p); if (sim) RecoveredRoleDecors.SimEquip(all);
            foreach (var r in all)
            {
                if (r == null) continue; set.roles.Add(r); set.md5.Add(null); set.decors.Add(new List<RecoveredRoleDecors.Part>()); if (r.animation == null || string.IsNullOrEmpty(r.animation.md5) || r.rid == "__DEFAULT_BF__") continue;
                string err = null; yield return RecoveredDynamicRoles.PrepareRole(r.rid, r.animation.url, r.animation.md5, null, e => err = e, () => this == null, "BF");
                if (err != null) Debug.LogWarning("[BBPC.RoomBattle] rol " + r.rid + " no cargado: " + err); else { set.md5[set.md5.Count - 1] = r.animation.md5; Debug.Log("[BBPC.RoomBattle] rol de jugador listo: " + r.rid); }
            }
        }
        // VSRoleAssets._LoadAllDecors_d__25 las carga junto con los roles. Aqui cada una se convierte la primera vez (3-6 s): en segundo plano, de una en una y con prioridad baja, para no retrasar el "cargado" frente al reloj del servidor.
        // Primero las de los roles en pantalla; si no llegan a la cuenta atras aparecen en cuanto estan. Al acabar la partida termina la que este a medias (queda en cache) y para. Corre en fe: si este objeto se destruye, PrepareRole no se queda a medias.
        private IEnumerator LoadVsDecors(RecoveredPlayRoom pr)
        {
            var song = pr.Session; Func<bool> stop = () => this == null || pr == null || pr.Roles == null || pr.Session != song || pr.State == RecoveredPlayState.Closed || pr.State == RecoveredPlayState.Results;
            for (int i = 0; i < 3; i++) foreach (var v in new[] { vsSelf, vsRival })
            {
                if (stop()) yield break; if (i >= v.roles.Count) continue; var l = v.decors[i]; RecoveredDynamicRoles.LowPriority = true; yield return RecoveredRoleDecors.Prepare(fe, v.roles[i], l, stop, true); RecoveredDynamicRoles.LowPriority = false; if (stop()) yield break;
                if (l.Count > 0 && v.index == i) { pr.Roles.SetVsDecors(v.boss, l); if (hud != null) hud.PlaceInfos(pr.Roles, v == vsSelf ? 0 : 1); }
            }
        }
        // InitPrefabList: play_type 1 -> BF = propio, Boss = rival; play_type 2 -> al reves. Sin rol cargado -> BF_Default.
        private void ApplyVsRoles(RecoveredPlayRoom pr, bool selfBoss)
        {
            var rr = pr.Roles; if (rr == null) return; rr.BeginVsRoles(); vsSelf.boss = selfBoss; vsRival.boss = !selfBoss;
            foreach (var v in new[] { vsSelf, vsRival })
            {
                var r = v.roles.Count > 0 ? v.roles[0] : null; bool own = rr.SetVsRole(v.boss, r != null ? v.md5[0] : null); rr.SetVsDecors(v.boss, r != null ? v.decors[0] : null);
                Debug.Log("[BBPC.RoomBattle] " + (v.boss ? "Boss (izquierda)" : "BF (derecha)") + " = " + (v == vsSelf ? "propio " : "rival ") + (own ? r.rid : "BF_Default") + " de " + v.roles.Count);
            }
        }
        // Nota SwitchBF (action_flag 1). VSRoleAnimationPresenter.TrySwitchRole 0x2D6C6A0: acertada (no Miss) y, si es hold, solo con su cabeza -> siguiente rol del lado de la nota, con vuelta al primero; con un solo rol no hace nada.
        // Refresca prefab, icono de la barra de vida y de PkSliders y la etiqueta. Aplazar el cambio (PostponeSwitch...) solo ocurre durante las animaciones de S14/S17.
        private void SwitchRole(VsRoles v, int key)
        {
            if (v.roles.Count < 2) return; SetRole(v, (v.index + 1) % v.roles.Count); if (fe.PlayRoom != null && fe.PlayRoom.Roles != null) fe.PlayRoom.Roles.PlayVsHit(v.boss, key);
        }
        // UpdateRivalRoleIfNeed 0x2D3C408 / InstantiateBfByIndex: indice absoluto del rol; fuera de la lista o el que ya esta = nada.
        private void SetRole(VsRoles v, int index)
        {
            var rr = fe.PlayRoom != null ? fe.PlayRoom.Roles : null; if (rr == null || index == v.index || index < 0 || index >= v.roles.Count) return;
            v.index = index; var r = v.roles[index]; rr.SetVsRole(v.boss, v.md5[index]); rr.SetVsDecors(v.boss, v.decors[index]);
            var cv = fe.GetComponent<RecoveredCoverCache>(); RecoveredServerRole a = v == vsSelf ? r : null, b = v == vsRival ? r : null;
            if (hud != null) { hud.PlaceInfos(rr, v == vsSelf ? 0 : 1); if (cv != null) hud.SetHeadIcons(cv, a, b); } if (pk != null && cv != null) pk.SetHeadIcons(cv, a, b);
            Debug.Log("[BBPC.RoomBattle] cambio de rol " + (v == vsSelf ? "propio" : "rival") + " -> " + r.rid + " (" + (v.index + 1) + "/" + v.roles.Count + ") t=" + (int)fe.PlayRoom.Session.TimeMs);
        }
        // SingleHit/SingleHoldBeatmapCell.RefreshHeadSpriteIfInVersusPlayRoom: HeadNode = switchLight (note_switch la propia, note_switch_reival la CPU), 156x156, solo si el jugador de ese lado tiene mas de un rol; con uno se ve como nota normal.
        private static Sprite[] switchSprites;
        private void OnSwitchNote(RecoveredStageNote n, RecoveredUiTree tree)
        {
            if (n.Action.action_flag != 1 || (n.Human ? vsSelf : vsRival).roles.Count < 2) return; PaintSwitch(n, tree);
        }
        public static void PaintSwitch(RecoveredStageNote n, RecoveredUiTree tree)
        {
            if (switchSprites == null || switchSprites[0] == null)
            {
                switchSprites = new Sprite[2]; for (int i = 0; i < 2; i++) { var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(System.IO.File.ReadAllBytes(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/VsSwitch/" + (i == 0 ? "note_switch" : "note_switch_reival") + ".png"))); switchSprites[i] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f)); }
            }
            var head = tree.Find("HeadNode"); var im = head != null ? head.GetComponent<UnityEngine.UI.Image>() : null; if (im == null) return;
            im.sprite = switchSprites[n.Human ? 0 : 1]; ((RectTransform)head.transform).sizeDelta = new Vector2(156f, 156f); Debug.Log("[BBPC.RoomBattle] nota SwitchBF " + (n.Human ? "propia" : "rival") + " ts=" + n.Action.ts + " key=" + n.Action.key);
        }
        private int PkPhaseOf(int ts)
        {
            if (roomPk == null) return -1;
            for (int i = 0; i < roomPk.Length; i++) { var ph = roomPk[i]; if (ph != null && ph.phase != null && ts >= ph.phase.start && ts <= ph.phase.end) return i; }
            return -1;
        }
        // pk_results del 1130 (VSResultBattleInfoModel.PkData por fase de pk_phases_v2, PlayRoomPkPresenter.GetSelfPkData): result Fail 0/Draw 1/Win 2 con comparacion estricta del score de fase propio vs el del rival (phase_score de sus hit actions).
        private string RoomPkResultsJson()
        {
            if (roomPk == null) return "";
            var sb = new StringBuilder(",\"pk_results\":["); int c = 0;
            for (int i = 0; i < roomPk.Length; i++)
            {
                var ph = roomPk[i]; if (ph == null || ph.phase == null) continue; int mine = pkSelf[i], rv; lock (pkLock) rv = pkRival[i];
                var rs = ph.resolutions != null && ph.resolutions.Length > 0 ? ph.resolutions[0] : null;
                if (c++ > 0) sb.Append(',');
                sb.Append("{\"result\":").Append(mine > rv ? 2 : mine == rv ? 1 : 0).Append(",\"score\":").Append(mine);
                if (rs != null) { sb.Append(",\"display_type\":").Append(rs.display_type); if (rs.box_id != null) sb.Append(",\"box_id\":").Append(Q(rs.box_id)); }
                sb.Append('}');
            }
            return sb.Append(']').ToString();
        }
        // IN 1221 GameInvalidEnd (OnlineVSGameManager.InvalidEnd, Ghidra _global/OnlineVSGameManager.c:3195): IsGameInvalidEnd = true, alerta "server_error_invalid_data" (CreateAlertDialog) -> OK: ExitGameRoom + ArenaTransition -> pestana principal de batalla.
        private void OnInvalidEnd()
        {
            if (invalidEnd) return; invalidEnd = true; Debug.LogWarning("[BBPC.RoomBattle] IN 1221 GameInvalidEnd (estado " + State + "): el servidor invalido la partida; salgo de la sala");
            StopAllCoroutines(); awaitingNext = false; State = Stage.Reporting;
            if (udp != null) { udp.Close(); udp = null; } if (fe.PlayRoom != null) { fe.PlayRoom.InputObserved = null; fe.PlayRoom.StateChanged -= OnPlayState; }
            if (hud != null) { hud.Dispose(); hud = null; }
            Action leave = () => { if (fe.PlayRoom != null && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu(); EndBattle(); };
            var priv = RecoveredPrivateRoom.Current; if (priv != null) priv.ShowBattleNotice("server_error_invalid_data", "Invalid game data", leave); else leave();
        }

        private void OnEnded(RecoveredStageResult r)
        {
            ended = r; State = Stage.Reporting; if (udp != null && udp.Live) udp.SendSync(RoomUdpSyncEvent.Finish, 0, null); /* SendFinishSyncMessage: antes del 1130 (LOG_NET_v2:18316) */ if (raceCoin != null) { raceCoin.Dispose(); frenzyRc = raceCoin; raceCoin = null; } if (hud != null) { hud.Dispose(); hud = null; } StartCoroutine(Report(r));
        }

        private static string Q(string v) { return v == null ? "null" : "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        private static long N(object o) { try { return Convert.ToInt64(o, CultureInfo.InvariantCulture); } catch { return 0; } }
        // VSRankModel (JsonProperty rank/level/star/bonus_point/rank_num/update_ts); sin min_star.
        private static string RankJson(RecoveredBattleRank r) { return "{\"rank\":" + r.rank + ",\"level\":" + r.level + ",\"star\":" + r.star + ",\"bonus_point\":" + r.bonus_point + ",\"rank_num\":" + r.rank_num + ",\"update_ts\":" + r.update_ts + "}"; }
        private static string RankJson(System.Collections.Generic.Dictionary<string, object> d)
        {
            Func<string, long> g = k => { object v; return d.TryGetValue(k, out v) ? N(v) : 0; };
            return "{\"rank\":" + g("rank") + ",\"level\":" + g("level") + ",\"star\":" + g("star") + ",\"bonus_point\":" + g("bonus_point") + ",\"rank_num\":" + g("rank_num") + ",\"update_ts\":" + g("update_ts") + "}";
        }
        private System.Collections.Generic.Dictionary<string, object> SeasonRank(string key) { return SeasonRank(fe, key); }
        private static System.Collections.Generic.Dictionary<string, object> SeasonRank(RecoveredFrontend fe, string key)
        {
            var se = fe != null && fe.Services != null ? fe.Services.Season : null; if (se == null || string.IsNullOrEmpty(se.raw)) return null;
            try { object rec; var d = RecoveredConfiguration.Parse(se.raw).Values; if (!d.TryGetValue("record", out rec)) return null; var rd = rec as System.Collections.Generic.Dictionary<string, object>; object ri; if (rd == null || !rd.TryGetValue(key, out ri)) return null; return ri as System.Collections.Generic.Dictionary<string, object>; } catch { return null; }
        }
        // VSHelper.GetSelfRank = rango propio de la temporada (battle/season record.rank_info); la sala 1210 simulada no trae rank_info del jugador
        private int SelfSeasonRank() { var d = SeasonRank("rank_info"); object v; if (d == null || !d.TryGetValue("rank", out v)) return -1; try { return Convert.ToInt32(v); } catch (Exception) { return -1; } }
        private string Slots(string[] ids, int n) { var sb = new StringBuilder("["); for (int i = 0; i < n; i++) { if (i > 0) sb.Append(','); sb.Append(i < ids.Length ? Q(ids[i]) : "null"); } return sb.Append(']').ToString(); }


        // battle/report + battle/process/report del matchmaking 1v1 (Logs_frida_v3 LOG_NET_uddp.txt:1178-1185; VSPlayerResultManager._ReportPlayResult/_TryReportHitRecord): ambos llevan el mismo VSPlayResultModel (process/report = gzip(JSON) con "process" y "room":null),
        // query rjm = RecoveredResult606.ReportQueryValue(score, udid, auid, client_id, sid). pk_results (sistema PK S14: PlayRoomPkManager/PkPhase) NO portado. Recorder = VSPlayerHitRecordManager.AddAction (Ghidra); role = VSMatchInfoModel.GetPlayerHitType (play_type 1->2 BF, 2->1 BOSS); pass_note_count = PlayedNoteCount; c_count = clickCount del resultado de la partida (TryCachePlayResult +0x90).
        // pk_results (VSResultBattleInfoModel.PkData: result, score, display_type, box_id): por fase de pk_phases_v2, score propio = suma de GetScore (3/4/5 -> 1/2/3) de los juicios con ts de sesion dentro de [start,end];
        // result = PkResultType (Fail 0 / Draw 1 / Win 2), comparacion estricta (PlayRoomPkPresenter._ExecutePk_d__18, sin tolerancia) con el score del rival: GetScore del registro grabado ponderado por (1+hit_check_count). Verificado con el log real v3: propios 90/213/237 y rival 90/209/237 -> 1/2/1 = pk_results reales;
                private string PkResultsJson()
        {
            if (sim1210 == null || sim1210.pk_phases_v2 == null || sim1210.pk_phases_v2.Length == 0) return "";
            var sb = new StringBuilder(",\"pk_results\":["); int n = 0;
            foreach (var ph in sim1210.pk_phases_v2)
            {
                if (ph == null || ph.phase == null) continue; int mine = 0, rival = 0;
                foreach (var h in pkHits) if (h[0] >= ph.phase.start && h[0] <= ph.phase.end) mine += h[1] >= 3 && h[1] <= 5 ? h[1] - 2 : 0;
                if (simRecord != null && simRecord.actions != null) foreach (var a in simRecord.actions) if (a.ts >= ph.phase.start && a.ts <= ph.phase.end) rival += (a.hit_result >= 3 && a.hit_result <= 5 ? a.hit_result - 2 : 0) * (1 + Math.Max(a.hit_check_count, 0)); // el replay CPU aplica CalculatePkScore tambien en cada checkpoint del hold (verificado con v3: fases 90/209/237 -> Draw/Win/Draw = pk_results reales)
                var rs = ph.resolutions != null && ph.resolutions.Length > 0 ? ph.resolutions[0] : null;
                if (n++ > 0) sb.Append(',');
                sb.Append("{\"result\":").Append(mine > rival ? 2 : mine == rival ? 1 : 0).Append(",\"score\":").Append(mine);
                if (rs != null) { sb.Append(",\"display_type\":").Append(rs.display_type); if (rs.box_id != null) sb.Append(",\"box_id\":").Append(Q(rs.box_id)); }
                sb.Append('}');
            }
            return sb.Append(']').ToString();
        }
        private IEnumerator ReportMatch(RecoveredStageResult r)
        {
            var inv = CultureInfo.InvariantCulture;
            double score = vsScore; /* el acumulado del marcador (suelo 0 y tope en cada golpe, VSAddPlayerScore 0x2CF8D3C), no la suma de las cuentas: TryCachePlayResult guarda PlayerScore */ int own = RecoveredVsRound.I(score), rivalScore = udp != null ? udp.RivalScore : 0, res = own > rivalScore ? 2 : own < rivalScore ? 0 : 1;
            var prof = fe.Services.Account.Profile; string bf = string.IsNullOrEmpty(prof.bf) ? "__DEFAULT_BF__" : prof.bf; int humanNotes = 0; foreach (var n in fe.PlayRoom.Session.Notes) if (n.Human) humanNotes++;
            var su = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null;
            var bfs = new string[3]; if (su != null && su.battle_bfs != null) for (int i = 0; i < 3 && i < su.battle_bfs.Length; i++) bfs[i] = su.battle_bfs[i] != null && !string.IsNullOrEmpty(su.battle_bfs[i].rid) ? su.battle_bfs[i].rid : null;
            if (bfs[0] == null && bfs[1] == null && bfs[2] == null && su != null && su.bf != null && !string.IsNullOrEmpty(su.bf.rid)) bfs[0] = su.bf.rid;
            var efs = new string[2]; if (su != null && su.entry_effects != null) for (int i = 0; i < 2 && i < su.entry_effects.Length; i++) efs[i] = su.entry_effects[i] != null ? su.entry_effects[i].efid : null;
            string clientId = Guid.NewGuid().ToString("D"); var rk = SeasonRank("rank_info"); var mrk = SeasonRank("max_rank_info"); var rvu = sim1210.rival_info_v2; var st = sim1210.stats ?? new RecoveredVs1210Stats();
            string emoJson = RecoveredVsEmoji.RecordJson(vsEmoji);
            Func<bool, string> build = withProcess =>
            {
                var sb = new StringBuilder();
                sb.Append("{\"client_id\":\"").Append(clientId).Append("\",\"sid\":\"").Append(r.sid).Append("\",\"aid\":\"").Append(r.aid).Append("\",\"progress\":").Append(Math.Min(100, r.progress)).Append(",\"score\":").Append(own).Append(",\"full_score\":").Append(fullScore).Append(",\"interrupt_score\":").Append(((float)score).ToString("0.###", inv))
                  .Append(",\"perfect\":").Append(r.perfect).Append(",\"great\":").Append(r.great).Append(",\"good\":").Append(r.good).Append(",\"miss\":").Append(r.miss).Append(",\"pass_note_count\":").Append(procAct.Count).Append(",\"total_note_count\":").Append(humanNotes).Append(",\"total_combo_count\":").Append(r.nodeCount)
                  .Append(",\"bf\":").Append(Q(bf)).Append(",\"play_type\":").Append(me.play_type).Append(",\"battle\":{\"result\":").Append(res).Append(",\"battle_bfs\":").Append(Slots(bfs, 3)).Append(",\"battle_exbf_level\":").Append(RecoveredExBf.BattleLevelsJson(fe.Account != null ? fe.Account.ServerRoles : null, bfs)).Append(",\"entry_effects\":").Append(Slots(efs, 2)).Append(",\"battle_decors\":[{},{},{}],\"result_status\":0")
                  .Append(",\"rival_perfect\":").Append(udp != null ? udp.RivalPerfect : 0).Append(",\"rival_great\":").Append(udp != null ? udp.RivalGreat : 0).Append(",\"rival_good\":").Append(udp != null ? udp.RivalGood : 0).Append(",\"rival_miss\":").Append(udp != null ? udp.RivalMiss : 0);
                if (withProcess) sb.Append(",\"room\":null");
                sb.Append(",\"c_count\":0,\"arrow\":").Append(Q(string.IsNullOrEmpty(prof.arrow) ? "__DEFAULT__" : prof.arrow)).Append(",\"click_effect\":").Append(Q(string.IsNullOrEmpty(prof.click_effect) ? "__DEFAULT__" : prof.click_effect)).Append(",\"season_id\":").Append(fe.Services.Season != null ? fe.Services.Season.season_id : 0).Append(",\"match_id\":").Append(Q(sim1210.match_id));
                if (rk != null) sb.Append(",\"rank_info\":").Append(RankJson(rk)); if (mrk != null) sb.Append(",\"max_rank_info\":").Append(RankJson(mrk));
                sb.Append(",\"rival_auid\":").Append(Q(rvu.user.auid)); if (rvu.rank_info != null) sb.Append(",\"rival_rank_info\":").Append(RankJson(rvu.rank_info)); sb.Append(",\"rival_score\":").Append(rivalScore).Append(PkResultsJson()).Append("}");
                if (withProcess) sb.Append(",\"process\":{\"client_version\":\"" + RecoveredServiceClient.AppVersion + "\",\"miss_expire\":150,\"sid\":\"").Append(r.sid).Append("\",\"bm_md5\":").Append(Q(me.stage_info.stage.beatmap != null ? me.stage_info.stage.beatmap.md5 : null)).Append(",\"role\":").Append(me.play_type == 1 ? 2 : me.play_type == 2 ? 1 : 0).Append(",\"actions\":[").Append(string.Join(",", procAct.ConvertAll(x => "{\"ts\":" + x[0] + ",\"key\":" + x[1] + ",\"ts_hit_offset\":" + x[2] + ",\"ts_hit_end\":" + x[3] + ",\"hit_result\":" + x[4] + ",\"hit_check_count\":" + x[5] + "}").ToArray())).Append("],").Append(emoJson).Append(",\"miss_events\":[").Append(string.Join(",", procMiss.ToArray())).Append("],\"combo_events\":[").Append(string.Join(",", procCombo.ToArray())).Append("]}");
                sb.Append(",\"stats\":{\"id\":").Append(Q(st.id)).Append(",\"match_type\":").Append(st.match_type).Append(",\"battle_type\":").Append(st.battle_type).Append(",\"battle_times\":").Append(st.battle_times).Append(",\"process_score\":").Append(st.process_score).Append(",\"is_degrade\":").Append(st.is_degrade ? "true" : "false").Append(",\"is_arena\":").Append(st.is_arena ? "true" : "false").Append(",\"round_index\":").Append(st.round_index).Append(",\"relics\":").Append(st.relics).Append("},\"back_run\":0,\"net_unstable\":0,\"c_count\":").Append(r.clickCount).Append("}");
                return sb.ToString();
            };
            string rep = build(false), proc = build(true); string rjm = null;
            try { rjm = RecoveredResult606.ReportQueryValue(own, fe.Services.Identity.Udid, fe.Services.Identity.Auid, clientId, r.sid); } catch (Exception e) { Debug.LogWarning("[BBPC.VsMatch] rjm: " + e.Message); }
            RecoveredVsMatch.SaveReport("vs_battle_report.json", rep); RecoveredVsMatch.SaveReport("vs_process_report.json", proc);
            Debug.Log("[BBPC.VsMatch] battle/report body=" + rep.Length + " B, process/report json=" + proc.Length + " B (acciones=" + procAct.Count + " miss=" + procMiss.Count + ") rjm=" + rjm + " score=" + own + " rival=" + rivalScore + " res=" + res);
            var legacy = RecoveredLegacyRecorder.Begin(fe.Services, RecoveredVsMatch.SimMode); if (legacy != null) legacy.AddHttp("battle_report_out", rep);
            if (!RecoveredNetPolicy.SendUnverified("BBPC_VS_REAL") || RecoveredVsMatch.SimMode) { Debug.Log("[BBPC.VsMatch] DRY-RUN: battle/report y process/report NO enviados"); if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_SIM_REPLY") == "1") matchReply = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/battle_report_reply_s29.json")); yield break; }
            matchReporting = true; string back = null; yield return fe.Services.PostVsReport("/beatmusic/battle/report", Encoding.UTF8.GetBytes(rep), false, rjm, v => back = v); matchReply = back; matchReporting = false; RecoveredVsMatch.SaveReport("vs_battle_report_reply.json", back ?? "null"); if (legacy != null) legacy.AddHttp("battle_report_reply", back ?? "null");
            string back2 = null; yield return fe.Services.PostVsReport("/beatmusic/battle/process/report", RecoveredVsMatch.Gzip(proc), true, rjm, v => back2 = v); RecoveredVsMatch.SaveReport("vs_process_report_reply.json", back2 ?? "null");
        }
        private IEnumerator Report(RecoveredStageResult r)
        {
            if (sim1210 != null) StartCoroutine(ReportMatch(r));
            GameObject waitDlg = null; if (sim1210 != null && sim1210.dummy != null && sim1210.dummy.result_delay > 0) waitDlg = RecoveredWaitForResultDialog.Show(fe, fe.transform, RecoveredLocalization.Text("vs_online_waiting_battle_result", "Waiting for the battle result...")); // ShowDummyWaitingResultDialog
            if (sim) { yield return new WaitForSecondsRealtime(sim1210 != null && sim1210.dummy != null && sim1210.dummy.result_delay > 0 ? sim1210.dummy.result_delay / 1000f : 1f); if (waitDlg != null) Destroy(waitDlg); if (int.TryParse(Environment.GetEnvironmentVariable("BBPC_SIM_FEVER"), out feverHit)) feverStartTs = ServerNow() + 3000; while (matchReporting) yield return null; HandleResult(WithReply(SimResult(r))); yield break; } // dummy.result_delay (VSMatchInfoModel.DummyModel): espera al resultado del rival simulado (ShowDummyWaitingResultDialog sin portar; uso inferido del nombre). kill_delay/fever_delay sin consumidor encontrado en Ghidra.
            if (fe.PlayRoom.UsedBotplay && !(Debug.isDebugBuild && RecoveredVsMatch.SimWs) /* simws: el WS es 127.0.0.1 */ && !(matchMode && RecoveredNetPolicy.SendUnverified("BBPC_VS_REAL"))) { Debug.Log("[BBPC.RoomBattle] botplay: no se envia 1130 (sin reporte real)"); yield break; }
            var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder();
            // score/interrupt_score = suma float de VSScoreHelper (TryCachePlayResult 0x29E8834: score=RoundToInt(f), interrupt_score=f, full_score=dificultad*1000); combos = nodeCount (= total_combo_count)
            double score = vsScore; int own = RecoveredVsRound.I(score); // PlayerScore acumulado, igual que ReportMatch
            int rivalScore = udp != null ? udp.RivalScore : 0;
            int res = own > rivalScore ? 2 : own < rivalScore ? 0 : 1; // VSBattleResult Fail 0 / Draw 1 / Win 2 (dump.cs:112263); el servidor decide el definitivo en 1131
            var prof = fe.Services.Account.Profile; string bf = string.IsNullOrEmpty(prof.bf) ? "__DEFAULT_BF__" : prof.bf;
            int humanNotes = 0; foreach (var n in fe.PlayRoom.Session.Notes) if (n.Human) humanNotes++;
            var su = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null; string self = SelfAuid();
            // battle_bfs: rids de los 3 slots del perfil (VSTeamRolesManager.GetSelectedRids); sin lista, el BF equipado en el primero (igual que RecoveredPrivateRoom/BattleTeamDialog)
            var bfs = new string[3];
            if (su != null && su.battle_bfs != null) for (int i = 0; i < 3 && i < su.battle_bfs.Length; i++) bfs[i] = su.battle_bfs[i] != null && !string.IsNullOrEmpty(su.battle_bfs[i].rid) ? su.battle_bfs[i].rid : null;
            if (bfs[0] == null && bfs[1] == null && bfs[2] == null && su != null && su.bf != null && !string.IsNullOrEmpty(su.bf.rid)) bfs[0] = su.bf.rid;
            var efs = new string[2]; if (su != null && su.entry_effects != null) for (int i = 0; i < 2 && i < su.entry_effects.Length; i++) efs[i] = su.entry_effects[i] != null ? su.entry_effects[i].efid : null;
            RecoveredBattlePlayer rival = null; foreach (var p in start.payload.room.players) if (p != null && p.user != null && p.user.auid != self) rival = p;
            var priv = RecoveredPrivateRoom.Current; string decors = priv != null ? priv.RoomDecorsJson() : "{}";
            var rk = SeasonRank("rank_info"); var mrk = SeasonRank("max_rank_info");
            sb.Append("{\"battle_id\":").Append(battleId).Append(",\"result\":{\"client_id\":\"").Append(Guid.NewGuid().ToString("D")).Append("\",\"sid\":\"").Append(r.sid).Append("\",\"aid\":\"").Append(r.aid)
              .Append("\",\"progress\":").Append(Math.Min(100, r.progress)).Append(",\"score\":").Append(own).Append(",\"full_score\":").Append(fullScore).Append(",\"interrupt_score\":").Append(((float)score).ToString("0.###", inv))
              .Append(",\"perfect\":").Append(r.perfect).Append(",\"great\":").Append(r.great).Append(",\"good\":").Append(r.good).Append(",\"miss\":").Append(r.miss)
              .Append(",\"pass_note_count\":").Append(humanNotes).Append(",\"total_note_count\":").Append(humanNotes).Append(",\"total_combo_count\":").Append(r.nodeCount)
              .Append(",\"bf\":").Append(Q(bf)).Append(",\"play_type\":").Append(me != null ? me.play_type : 0).Append(",\"battle\":{\"result\":").Append(res).Append(",\"battle_bfs\":").Append(Slots(bfs, 3)).Append(",\"battle_exbf_level\":").Append(RecoveredExBf.BattleLevelsJson(fe.Account != null ? fe.Account.ServerRoles : null, bfs)).Append(",\"entry_effects\":").Append(Slots(efs, 2)).Append(",\"battle_decors\":[{},{},{}],\"result_status\":0")
              .Append(",\"rival_perfect\":").Append(udp != null ? udp.RivalPerfect : 0).Append(",\"rival_great\":").Append(udp != null ? udp.RivalGreat : 0).Append(",\"rival_good\":").Append(udp != null ? udp.RivalGood : 0).Append(",\"rival_miss\":").Append(udp != null ? udp.RivalMiss : 0)
              .Append(",\"room\":{\"room_id\":").Append(Q(roomId)).Append(",\"battle_id\":").Append(battleId).Append(",\"duty\":").Append(duty).Append(",\"decors\":").Append(decors).Append("},\"c_count\":0,\"arrow\":").Append(Q(string.IsNullOrEmpty(prof.arrow) ? "__DEFAULT__" : prof.arrow)).Append(",\"click_effect\":").Append(Q(string.IsNullOrEmpty(prof.click_effect) ? "__DEFAULT__" : prof.click_effect)).Append(",\"world_faction\":0")
              .Append(",\"season_id\":").Append(fe.Services.Season != null ? fe.Services.Season.season_id : 0);
            if (rk != null) sb.Append(",\"rank_info\":").Append(RankJson(rk)); else if (me != null && me.rank_info != null) sb.Append(",\"rank_info\":").Append(RankJson(me.rank_info));
            if (mrk != null) sb.Append(",\"max_rank_info\":").Append(RankJson(mrk));
            if (rival != null) { sb.Append(",\"rival_auid\":").Append(Q(rival.user.auid)); if (rival.rank_info != null) sb.Append(",\"rival_rank_info\":").Append(RankJson(rival.rank_info)); }
            sb.Append(",\"rival_score\":").Append(rivalScore).Append(RoomPkResultsJson())
              .Append("},\"back_run\":0,\"net_unstable\":0,\"c_count\":").Append(r.clickCount).Append("},\"status\":0}");
            // pk_results: ver RoomPkResultsJson (fases de pk_phases_v2 del IN 1040).
            Debug.Log("[BBPC.RoomBattle] fin de partida: score=" + own + "/" + fullScore + " (" + score.ToString("0.###", inv) + ") rival(UDP)=" + rivalScore + " P/G/g/M=" + r.perfect + "/" + r.great + "/" + r.good + "/" + r.miss + " -> OUT 1130");
            // _SendBattleResultAsync_d__49: el mismo 1130 (cuerpo y client_id) cada 1000 ms hasta el IN 1130 propio; despues el 1132 cada 1000 ms hasta el IN 1131, sin limite (LOG_NET_v2:18339/18363 y 18385/18411).
            waitDialog = RecoveredWaitForResultDialog.Show(fe, fe.transform, RecoveredLocalization.Text("vs_online_waiting_battle_result", "Waiting for the battle result...")); // ShowWaitingResultDialog 0x29E9E90
            string body = sb.ToString(), confirm = "{\"battle_id\":" + battleId + ",\"status\":0}", idReport = Guid.NewGuid().ToString("N"), idConfirm = Guid.NewGuid().ToString("N");
            while (!gotOwn1130 && !got1131 && State == Stage.Reporting) { sock.Send(1130, body, idReport); float t = Time.realtimeSinceStartup + 1f; while (!gotOwn1130 && !got1131 && Time.realtimeSinceStartup < t) yield return null; }
            while (!got1131 && State == Stage.Reporting) { sock.Send(1132, confirm, idConfirm); float t = Time.realtimeSinceStartup + 1f; while (!got1131 && Time.realtimeSinceStartup < t) yield return null; }
        }

        // 1210: gemas, multiplicadores, premios y "me gusta" del resultado salen de la respuesta de battle/report (VSPlayRoomEndPresenter: gain_diamond, multiple_factors, extra_rewards, relics, likes). El marcador es el local.
        private VsLike[] matchLikes;
        private RecoveredBattleReport WithReply(RecoveredBattleReport rep)
        {
            if (rep == null || string.IsNullOrEmpty(matchReply)) return rep; VsReportReply p = null; try { p = SongCatalog.Read<VsReportReply>(matchReply); } catch (Exception e) { Debug.LogWarning("[BBPC.VsMatch] respuesta de battle/report ilegible: " + e.Message); }
            if (p == null || p.data == null) return rep; rep.gain_diamond = p.data.gain_diamond ?? rep.gain_diamond; rep.multiple_factors = p.data.multiple_factors ?? rep.multiple_factors; rep.extra_rewards = p.data.extra_rewards ?? rep.extra_rewards; rep.relics = p.data.relics ?? rep.relics; matchLikes = p.data.likes;
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BBPC_SIM_FEVER"))) feverHit = p.data.fever_hit; // ReportResultModel.FeverType -> OnReportResultFinish -> DealRaceCoin (FeverGate)
            if (RecoveredVsMatch.SimMode && matchLikes != null) { var rv = Rival(); var su = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null; foreach (var l in matchLikes) if (l != null && l.from == "<redacted>") { l.from = rv != null ? rv.RealPlayerId : null; l.to = su != null && !string.IsNullOrEmpty(su.player_id) ? su.player_id : me.user.player_id; } } // solo sim: la muestra trae los ids tapados
            return rep;
        }

        private void OnOtherReport(string json)
        {
            var m = Parse(json); string self = SelfAuid(); if (m != null && m.auid == self) gotOwn1130 = true; // solo el propio confirma; el del rival puede llegar antes (LOG_NET_v2)
            Debug.Log("[BBPC.RoomBattle] IN 1130 de " + (m != null ? m.auid : "?") + (m != null && m.auid == self ? " (propio)" : " (rival)"));
        }

        private void OnGameResult(string json)
        {
            var m = Parse(json); string self = SelfAuid(); RecoveredBattleReport mine = null;
            RecoveredBattlePlayer pOwn = null, pRiv = null;
            if (m != null && m.payload != null && m.payload.room != null) foreach (var p in m.payload.room.players) if (p != null && p.user != null) { if (p.user.auid == self) { pOwn = p; mine = p.result; } else pRiv = p; } // 1131 trae user/rank_info de ambos
            var ed = m != null && m.payload != null ? m.payload.event_detail : null; feverHit = ed != null ? ed.fever_hit : 0; feverStartTs = ed != null ? ed.fever_start_ts : 0; // OnlineVSEventDetailModel.FeverType (fever_hit) / FeverStartTs
            HandleResult(mine, pOwn, pRiv);
        }

        private void HandleResult(RecoveredBattleReport mine, RecoveredBattlePlayer pOwn = null, RecoveredBattlePlayer pRiv = null)
        {
            string self = SelfAuid(); string txt;
            if (mine == null || mine.battle == null) txt = "Batalla terminada (1131 sin resultado propio)";
            else
            {
                string[] names = { "Derrota", "Empate", "Victoria" }; int r = mine.battle.result;
                txt = "Batalla de sala: " + (r >= 0 && r <= 2 ? names[r] : "?") + "  " + mine.score + " vs " + mine.battle.rival_score;
            }
            Debug.Log("[BBPC.RoomBattle] IN 1131 GameResult -> " + txt + " (resultado final del servidor)");
            Sprite evIcon = frenzyRc != null ? frenzyRc.LightSprite : null; int evPoint = frenzyRc != null ? frenzyRc.SelfCoins : -1; // VSPlayRoomCoinManager: !NoActivity -> EventActivePoint = selfCoinCount (+0x18 .Value)
            if (frenzyRc != null) { var ss = fe.Services != null ? fe.Services.Season : null; frenzyRc.FeverGate(feverHit, feverStartTs, ss != null ? ss.season_id : 0); frenzyRc = null; } // OnReportResultFinish -> DealRaceCoin
            if (ended != null) fe.Results.SetReportStatus(ended, mine != null && mine.battle != null ? "" : txt); // el resultado original no lleva este texto: solo sirve si no hay resultado que montar
            if (mine != null) RecoveredRelicUsage.UpdateRelics(fe, mine.relics); // VSReportHelper.UpdateResultIfInOnlineVSModel (0x27333B0): self RoomUserModel.Result(+0x50).Relics (OnlineVSBattleRoomResultModel+0xB8) -> RelicCenter.Update si HasValue; JSON: players[].result.relics (LOG_NET_v2:18429, 62)
            if (mine != null && mine.battle != null && me != null && me.stage_info != null && me.stage_info.stage != null)
            {
                RecoveredBattlePlayer rv = Rival(); var su = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null;
                var own = new VsSideResult { name = su != null ? su.screen_name : "", guild = GuildOf(me), score = mine.score, perfect = mine.perfect, great = mine.great, good = mine.good, miss = mine.miss, player = pOwn ?? me, rewards = mine.extra_rewards, eventPoint = evPoint, eventIcon = evIcon, gainDiamond = mine.gain_diamond ?? 0, multiples = mine.multiple_factors, fullScore = fullScore, totalCombo = comboTotal };
                var riv = new VsSideResult { name = rv != null && rv.user != null ? rv.user.screen_name : "", guild = GuildOf(rv), score = mine.battle.rival_score, perfect = mine.battle.rival_perfect, great = mine.battle.rival_great, good = mine.battle.rival_good, miss = mine.battle.rival_miss, player = pRiv ?? rv, fullScore = fullScore, totalCombo = RivalCombos() };
                var social = new VsSocialContext { selfAuid = self, appLocation = sim1210 != null || matchMode ? 4 : 5, dryRun = sim && (RecoveredVsMatch.SimMode || sim1210 == null), realOnline = !sim, likes = matchLikes }; if (!sim) { social.roomToken = roomId; social.battleId = battleId; if (sock != null) social.send = (t, p) => sock.Send(t, p); }
                // _TryProcessToNext_g__OnReportResultFinish_133_0 / OnlineVSPlayRoomPresenter._ProcessToNext_b__157_0 0x2D3D820: tras DealRaceCoin, ArenaTransitionDialog.Open(SceneHelper.ShowVSResultRoom): la pagina rota cierra y el resultado aparece con todo tapado.
                if (vsResult != null) vsResult.Dispose();
                RecoveredArenaTransition.Play(fe, fe.transform, () => { if (this != null && fe.PlayRoom != null && fe.PlayRoom.State != RecoveredPlayState.Closed) vsResult = RecoveredVsResult.Show(fe, fe.PlayRoom, me.stage_info.stage, me.play_type, me.stage_info.stage.title, me.stage_info.stage.artist, me.stage_info.stage.CurrentDifficulty, own, riv, () => { if (fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu(); }, social); });
            }
            CloseWait(); if (matchMode && sock != null) sock.StopReconnect();
            if (!got1131) { got1131 = true; // OnlineVSPlayerResultManager.RequestNextBattleInfo (0x29E9958): OUT 930 game_location 4 (PlayRoomResult) y OUT 1170 {battle_id, extra{sync_time,sync_time_success:false}} (LOG_NET_v2:18450/18455)
                if (!sim) RecoveredWebSocket.SetLocation(matchMode ? 4 : 5, 4, roomId);
                if (!sim && !matchMode) sock.Send(1170, "{\"battle_id\":" + battleId + ",\"extra\":{\"sync_time\":" + ServerNow() + ",\"sync_time_success\":false},\"status\":0}"); }
        }

        private int RivalCombos() { int c = 0; var s = fe.PlayRoom != null ? fe.PlayRoom.Session : null; if (s != null) foreach (var n in s.Notes) if (!n.Human) c += 1 + (n.CheckpointTimes != null ? n.CheckpointTimes.Length : 0); return c; }
        // GoToNextBattle(1) desde el OK del resultado -> DelayShowWaitingDialog (0x29EA7AC): si en 1 s no hay sala nueva, dialogo de espera con Cancel a los 10 s; sin salida automatica.
        private IEnumerator NextWait()
        {
            yield return new WaitForSecondsRealtime(1f); if (!awaitingNext || State == Stage.Done) yield break;
            waitDialog = RecoveredWaitForResultDialog.Show(fe, fe.transform, RecoveredLocalization.Text("vs_online_return_room_wait", "Waiting to return to the room..."), EndBattle);
            if (waitDialog == null) StartCoroutine(NextTimeout());
        }
        private IEnumerator NextTimeout() { yield return new WaitForSecondsRealtime(10f); if (awaitingNext && State != Stage.Done) { Debug.LogWarning("[BBPC.RoomBattle] IN 1180 no llego en 10 s: salgo de la sala"); awaitingNext = false; EndBattle(); } }
        private void OnNextBattle(string json)
        {
            var m = Parse(json); if (m == null || m.auid != SelfAuid() || m.payload == null || m.payload.room == null) return; // el 1180 del rival llega antes: no cambia la UI
            awaitingNext = false; State = Stage.Done; Debug.Log("[BBPC.RoomBattle] IN 1180 propio: vuelvo a la sala battle_id=" + m.payload.room.battle_id);
            var f = ReturnedToRoom; ReturnedToRoom = null; Finished = null; if (f != null) f(json); Destroy(this);
        }
        // ShowEnterPlayRoomFailDialog: "vs_return_by_load_fail" + OK -> ExitGameRoom + ArenaTransition -> lista principal (OnlineLoadingPresenter.__c b__24_0).
        private void LoadFailed()
        {
            var priv = RecoveredPrivateRoom.Current; FailExit = true;
            if (priv != null) priv.ShowBattleNotice("vs_return_by_load_fail", "Loading failed", EndBattle); else EndBattle();
        }
        // IN 1220 GameEndInLoading / 1070 RoomDismiss durante la carga: hasBrokeLoad = true, CTS de la carga cancelado, ShowRoomDismissTipDialog ("vs_room_dismissed" + OK -> ExitGameRoom + ArenaTransition -> lista principal).
        private void OnRoomEndedInLoading(int type)
        {
            if (FailExit) return; FailExit = true; Debug.LogWarning("[BBPC.RoomBattle] IN " + type + " durante la carga: carga cancelada, sala terminada");
            StopAllCoroutines(); if (udp != null) { udp.Close(); udp = null; }
            var priv = RecoveredPrivateRoom.Current; if (priv != null) priv.ShowBattleNotice("vs_room_dismissed", "Room owner left, tap to exit", EndBattle); else EndBattle();
        }
        // IN 1050/1060 con el rival ya fuera mientras carga: ShowLoadAssetsFailDialog("vs_return_by_player_exit") -> OK -> OUT 1110 + espera de IN 1110 -> vuelta a la sala (OnlineLoadingPresenter.AttemptBackToPrepareRoom).
        // OnlineVSPlayRoomPresenter.AddQuitActionToVSNetGroup b__182_0 (QuitAction): isWaitQuit = isGameInterrupted = true; host (duty 1) -> WSWaitServerResponseDialog que espera IN 1180 (0x49C)
        // -> ShowOnlinePrepareRoom (vuelta a la sala), si falla ExitPrivateRoom; invitado -> ExitPrivateRoom directo.
        private void QuitMatch()
        {
            if (State != Stage.Playing || awaitingNext) return;
            // Con TransferBySimulation (matchmaking) b__182_0 para el audio, oculta las notas y llama a ProcessToNext 0x2D3B528: el resultado se reporta en ese momento, con el UDP y el WS todavia abiertos.
            if (matchMode && !sim && fe.PlayRoom != null && fe.PlayRoom.Session != null) { Debug.Log("[BBPC.RoomBattle] QuitButton en matchmaking: termino y reporto"); fe.PlayRoom.Session.EndNow(); return; }
            bool host = me != null && me.duty == 1; Debug.Log("[BBPC.RoomBattle] QuitButton: " + (host ? "host, espero IN 1180" : "invitado, salgo de la sala"));
            if (udp != null) { udp.Close(); udp = null; } fe.PlayRoom.InputObserved = null; fe.PlayRoom.StateChanged -= OnPlayState;
            if (hud != null) { hud.Dispose(); hud = null; }
            if (fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu();
            if (host && !matchMode && sock != null) { awaitingNext = true; WaitServer(1180); if (waitDialog == null) StartCoroutine(NextTimeout()); } else EndBattle(); // el dialogo del host lleva WSMessageType 0x49C y lo envia al abrirse
        }
        private bool rivalLeftShown;
        private void OnRivalLeftInGame(string json)
        {
            var m = Parse(json); string self = SelfAuid(); if (m == null || m.payload == null || m.payload.room == null || m.payload.room.players == null) return;
            foreach (var p in m.payload.room.players) if (p != null && p.user != null && p.user.auid != self) return;
            rivalGone = true; hud.SetRivalLeft(); if (udp != null) udp.RivalCombo = 0; // UpdateWeakNetTip 0x2D37450
        }
        private void OnPlayerExit(string json)
        {
            var m = Parse(json); string self = SelfAuid(); if (m == null || m.payload == null || m.payload.room == null || m.payload.room.players == null || rivalLeftShown || returning) return;
            foreach (var p in m.payload.room.players) if (p != null && p.user != null && p.user.auid != self) return;
            rivalLeftShown = true; Debug.Log("[BBPC.RoomBattle] el rival salio durante la carga (IN " + m.type + ")");
            var priv = RecoveredPrivateRoom.Current; if (priv != null) priv.ShowBattleNotice("vs_return_by_player_exit", "Other player left", OnReturnClick); else OnReturnClick();
        }
        // Solo pruebas del driver: simula el rival que sale / el fallo de carga sin red de batalla.
        public void DebugSim(string what)
        {
            State = Stage.Loading; if (what == "idle") return; // idle: solo estado Loading (para inyectar IN 1220/1070 con wsinject)
            if (what == "fail") LoadFailed(); else OnPlayerExit("{\"type\":1050,\"payload\":{\"room\":{\"players\":[]}}}");
        }
        // OnlineLoadingPresenter.StartGame con start_ts pasado: ShowEnterPlayRoomFailDialog y vuelta. La cancion ya esta preparada: hay que cerrarla o se queda el escenario de freeplay en pantalla.
        private void Abort()
        {
            if (fe.PlayRoom != null && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu();
            if (RecoveredPrivateRoom.Current != null) { LoadFailed(); return; }
            var f = fe; var s = sock; EndBattle(); if (s != null) s.Close(); RecoveredOnlineAlert.ShowMessage(f, "vs_return_by_load_fail", "Loading failed");
        }

        private void EndBattle()
        {
            if (State == Stage.Done || State == Stage.Idle) return;
            State = Stage.Done; if (!FailExit) Cleanup(); RecoveredStageContent.RoomBattleStage = false; RecoveredEntryEffectVs.Managed = false; // FailExit: la pantalla VS sigue hasta que la ArenaTransition la cubre (CleanupNow en el callback intermedio, b__24_0)
            if (udp != null) { udp.Close(); udp = null; }
            if (fe.PlayRoom != null) { fe.PlayRoom.InputObserved = null; fe.PlayRoom.StateChanged -= OnPlayState; }
            var f = Finished; Finished = null; if (f != null) f();
            Destroy(this);
        }
    }
}
