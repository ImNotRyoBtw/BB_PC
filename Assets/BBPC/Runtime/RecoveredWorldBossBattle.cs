using System;
using System.Collections;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // WorldBoss: IN 1040 (sala de 9 jugadores + event_detail.world_boss) -> carga del stage propio (el que trae `stage`, hit_type 2) -> HUD level19 -> 1042 GameWillStart.
    // Mensajes: LOG_NET_v4 / _mcp_data\server_replies\worldboss\ws_1040_in.json. Los otros 8 son registros de golpes (hit_type 1, match_id/process_id), pendientes (paso 3).
    public sealed class WbWinCondition { public int type, value; }
    public sealed class WbBoss { public string rid, title; public SongImage icon; }
    public sealed class WbWorldBossInfo { public WbBoss boss; public WbWinCondition[] win_conditions; }
    public sealed class WbEvent { public WbWorldBossInfo world_boss; public RecoveredBattleUdpServer udp_server; public RecoveredBattlePing ping_config; public long start_ts; }
    public sealed class WbPlayerInner { public RecoveredServerUser user; public RecoveredBattleRank rank_info; public int relation; }
    public sealed class WbBossFightState { public int duty, online, hit_type, status; }
    public sealed class WbPlayer { public WbPlayerInner player; public WbBossFightState boss_fight; public string match_id, process_id; public SongMetadata stage; public int loading_progress; }
    public sealed class WbRoom { public string id, utoken; public int battle_id; public WbPlayer[] players; }
    public sealed class WbPayload { public WbRoom room; public WbEvent event_detail; }
    public sealed class WbAct { public int ts, key, ts_hit_offset, ts_hit_end, hit_result, hit_check_count; }
    public sealed class WbMiss { public int ts, key; }
    public sealed class WbFreeMove { public int ts, key; }
    public sealed class WbGodEffect { public int ts, type; public string eff_id; }
    public sealed class WbEmoSend { public int ts; public string eid; }
    public sealed class WbEmoUrl { public string url, md5; }
    public sealed class WbEmoAsset { public WbEmoUrl android; }
    public sealed class WbEmoInfo { public string eid; public WbEmoAsset asset; }
    public sealed class WbProc { public WbEmoSend[] emoticon_send_actions; public Dictionary<string, WbEmoInfo> emoticon_info; public WbAct[] actions; public WbMiss[] miss_events; public WbFreeMove[] free_moves; public WbGodEffect[] god_effects; } // free_moves/god_effects: replay del maker en Trial (RestoreEmptyHit/RestoreGodSkill)
    public sealed class WbProcWrap { public WbProc process; }
    public sealed class WbProcRes { public Dictionary<string, WbProcWrap> processes; }
    public sealed class WbMsg { public int type; public string auid, player_id; public WbPayload payload; }

    public sealed class RecoveredWorldBossBattle : MonoBehaviour
    {
        public enum Stage { Idle, Loading, Ready, Playing, Done }
        public const string HudPack = "b055f16e1d2e3a4b5c6d7e8f9a0b1c2d";
        public static RecoveredWorldBossBattle Current { get; private set; }
        public Stage State { get; private set; }

        private RecoveredFrontend fe; private WbMsg start; private WbPlayer me; private bool sim; private float loadStarted;
        private List<RecoveredRaidHit>[] rec; private int[] cursor; private double[] scores; private int selfIdx = -1; private double ownScore; private int comboTotal = 1, fullScore = 5000; private WorldBossHud hud; private bool ending; private int bossNodes, bossDone; private RecoveredWorldBossLoading load; private WorldBossRoles roles; private RecoveredWorldBossRoomEnd roomEnd; private RecoveredWorldBossSocket sock; private bool reporting; private string procJson; private int[] fakeProg; private float[] fakeNext; private bool recordsLoaded;

        // Sim (Development Build): reproduce el IN 1040 grabado sin red; el jugador con `stage` hace de "yo" y 1042 se simula a +4 s.
        public static RecoveredWorldBossBattle SimFrom1040(RecoveredFrontend frontend, string json)
        {
            var b = frontend.gameObject.AddComponent<RecoveredWorldBossBattle>(); b.fe = frontend; b.sim = true; Current = b; b.StartLoading(json); return b;
        }

        // Sim solo de la pantalla de resultados: IN 1040 grabado (jugadores/stage propio) + IN 1131 grabado, sin cargar ni jugar la cancion.
        public static RecoveredWorldBossBattle SimEndFrom(RecoveredFrontend frontend, string json1040, string json1131)
        {
            var b = frontend.gameObject.AddComponent<RecoveredWorldBossBattle>(); b.fe = frontend; b.sim = true; Current = b; b.start = Parse(json1040);
            if (b.start == null || b.start.payload == null || b.start.payload.room == null) { Debug.LogWarning("[BBPC.WBBattle] 1040 ilegible"); return b; }
            foreach (var p in b.start.payload.room.players) if (p != null && p.stage != null) { b.me = p; break; }
            b.State = Stage.Playing; b.reporting = true; b.StartCoroutine(b.ShowEnd(json1131)); return b;
        }

        // Partida real: IN 1040 del WS de World Boss, con la pantalla de busqueda ya montada.
        private RecoveredWorldBoss owner; private int version, lastPct; private string roomId; private bool got1131, interrupted;
        public static RecoveredWorldBossBattle RealStart(RecoveredFrontend frontend, RecoveredWorldBoss owner, RecoveredWorldBossSocket socket, RecoveredWorldBossLoading loading, string json1040)
        {
            var b = frontend.gameObject.AddComponent<RecoveredWorldBossBattle>(); b.fe = frontend; b.owner = owner; b.sock = socket; b.load = loading; Current = b; b.StartLoading(json1040);
            if (b.State == Stage.Idle) b.Leave("1040 no valido"); return b;
        }
        internal void RoomGone() { if (State == Stage.Done) return; owner = null; if (fe != null && fe.PlayRoom != null) { fe.PlayRoom.StateChanged -= OnPlayState; if (fe.PlayRoom.State != RecoveredPlayState.Closed && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu(); } End(); }
        private void Leave(string why)
        {
            if (State == Stage.Done) return; Debug.LogWarning("[BBPC.WBBattle] fin: " + why); var o = owner; RoomGone(); if (o != null) o.ReturnTab(roomId);
        }
        // SendLoadAssetsProgress 0x29A7F30 y, al 100 %, _SendLoadFinishMessageToServer 0x29AB820 (LOG_NET_v4:146..331).
        private void SendProgress(int pct) { lastPct = pct; sock.Send(1041, "{\"loading_progress\":" + pct + ",\"battle_id\":" + sock.BattleId + ",\"version\":" + version + "}"); }
        private long ClientOffset() { return RecoveredCountdown.ClientOffsetMs(fe.PlayRoom.Content.Chart.bpm, roles != null ? roles.EntryShift() : 0); }

        // WorldBossPlayRoomPresenter: sala perdida en plena partida -> audio parado y dialogo de partida interrumpida.
        private void WatchSocket()
        {
            if (sim || interrupted || State != Stage.Playing || got1131 || ending || sock == null || !sock.ClosedByRemote) return;
            interrupted = true; Debug.LogWarning("[BBPC.WBBattle] WS de la partida perdido"); StopAllCoroutines(); DismissWaiting(); if (fe.PlayRoom != null && fe.PlayRoom.Audio != null) fe.PlayRoom.Audio.StopPlayback();
            RecoveredOnlineAlert.ShowGameInterrupted(fe, () => Leave("WS perdido"));
        }
        private GameObject waitDlg;
        private void ShowWaiting() { DismissWaiting(); waitDlg = RecoveredWaitForResultDialog.Show(fe, fe.transform, RecoveredLocalization.Text("vs_online_waiting_battle_result", "Waiting for the battle result..."), () => { waitDlg = null; Leave("play_end_wait_cancel"); }); }
        private void DismissWaiting() { if (waitDlg != null) { Destroy(waitDlg); waitDlg = null; } }

        private static WbMsg Parse(string json) { try { return SongCatalog.Read<WbMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.WBBattle] json ilegible: " + e.Message); return null; } }
        private long ServerNow() { var s = fe.Services != null ? fe.Services.CurrentServerTimestamp : null; long http = s.HasValue ? s.Value : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); return sock != null ? sock.TimeSync.Now(http) : http; } // OnlineVSTimeSyncer.GetSyncTime 0x26EB634 (el reloj HTTP solo si no hubo ecos 910)

        private void StartLoading(string json)
        {
            start = Parse(json);
            if (start == null || start.payload == null || start.payload.room == null || start.payload.room.players == null || start.payload.event_detail == null) { Debug.LogWarning("[BBPC.WBBattle] 1040 sin room/event_detail"); return; }
            string self = fe.Services != null && fe.Services.Identity != null ? fe.Services.Identity.Auid : null;
            foreach (var p in start.payload.room.players) if (p != null && p.stage != null && (sim || (p.player != null && p.player.user != null && p.player.user.auid == self))) { me = p; break; }
            if (me == null) { Debug.LogWarning("[BBPC.WBBattle] 1040 sin jugador propio con stage"); return; }
            { var gc = me.stage.game_config; if (gc != null && gc.vs_asset != null && !string.IsNullOrEmpty(gc.vs_asset.url)) gc.asset = gc.vs_asset; } // GameConfigure.get_CurrentAsset
            State = Stage.Loading; loadStarted = Time.realtimeSinceStartup;
            var room0 = start.payload.room.players; roles = WorldBossRoles.Begin(fe, room0, me); // _LoadPlayerRoleAssets: roles de los 9 jugadores durante la carga
            for (int i = 0; i < room0.Length; i++) if (ReferenceEquals(room0[i], me)) selfIdx = i;
            fakeProg = new int[room0.Length]; fakeNext = new float[room0.Length];
            var ev0 = start.payload.event_detail;
            var boss0 = ev0.world_boss != null ? ev0.world_boss.boss : null; var conds0 = ev0.world_boss != null ? ev0.world_boss.win_conditions : null;
            if (load != null) load.Fill(room0, me, boss0, me.stage, conds0); else load = RecoveredWorldBossLoading.Show(fe, room0, me, boss0, me.stage, conds0);
            if (!sim) { roomId = start.payload.room.id; sock.Token = roomId; sock.BattleId = start.payload.room.battle_id; RecoveredWebSocket.SetLocation(8, 2, roomId); sock.SendLocation(2); }
            if (load != null) load.OnReturn = () => { if (sim) End(); else Leave("ReturnButton"); }; StartCoroutine(BeginLoadingSoon());
            Debug.Log("[BBPC.WBBattle] 1040 IN stage=" + me.stage.sid + "/" + me.stage.aid + " players=" + start.payload.room.players.Length + " boss=" + (start.payload.event_detail.world_boss != null && start.payload.event_detail.world_boss.boss != null ? start.payload.event_detail.world_boss.boss.rid : "?"));
            if (!sim) StartCoroutine(FetchRecords()); StartCoroutine(LoadFlow());
        }

        // WorldBossManager.TryLoadFakeUserHitRecordWithProgressIfNeed: GET battle/process/resource/v2 de los jugadores con process_id, durante la carga (misma peticion que BossFight, V4_2 #224).
        private IEnumerator FetchRecords()
        {
            var ids = new List<string>(); foreach (var p in start.payload.room.players) if (p != null && !ReferenceEquals(p, me) && !string.IsNullOrEmpty(p.process_id)) ids.Add(p.process_id);
            if (ids.Count == 0) { procJson = ""; yield break; }
            var q = new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() }, { "process_ids", string.Join(",", ids.ToArray()) } };
            string body = null; if (sock.Local) body = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/process_resource_v2_worldboss.json")); else yield return fe.Services.FetchObserved(RecoveredReadContracts.VsProcessResourceV2, v => body = v, q);
            procJson = body ?? ""; recordsLoaded = procJson.Length > 0; Debug.Log("[BBPC.WBBattle] GET process/resource/v2 ids=" + ids.Count + " bytes=" + procJson.Length);
        }

        // StartMatch (WorldBossLoadingPresenter): tras recibir el 1040 pasa de Matching a Loading (BossInfo, condiciones, loadingStart).
        private IEnumerator BeginLoadingSoon() { yield return new WaitForSecondsRealtime(1.5f); if (load != null) load.BeginLoading(); }

        // WorldBossManager.TryLoadFakeUserHitRecordWithProgressIfNeed.FakeLoadingTask (Ghidra): cada jugador-registro avanza progress += Range(1,3)*3 + Range(1,6)*2 (tope 95) cada
        // Delay(Range(Range(1,3)*50, Range(0,100)+200) ms) hasta que llega su registro (GET process/resource/v2); entonces queda cargado (100).
        private void TickFakeProgress()
        {
            if (load == null || start == null) return; var room = start.payload.room.players;
            for (int i = 0; i < room.Length; i++)
            {
                if (i == selfIdx || room[i] == null || string.IsNullOrEmpty(room[i].process_id)) continue;
                if (recordsLoaded) fakeProg[i] = 100;
                else if (Time.realtimeSinceStartup >= fakeNext[i])
                {
                    fakeProg[i] = Math.Min(95, fakeProg[i] + UnityEngine.Random.Range(1, 3) * 3 + UnityEngine.Random.Range(1, 6) * 2);
                    fakeNext[i] = Time.realtimeSinceStartup + UnityEngine.Random.Range(UnityEngine.Random.Range(1, 3) * 50, UnityEngine.Random.Range(0, 100) + 200) / 1000f;
                }
                load.SetProgress(i, fakeProg[i]);
            }
        }

        private IEnumerator LoadFlow()
        {
            RecoveredStageContent.RoomBattleStage = true;
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(new SongItem { stage = me.stage }, true));
            float t0 = Time.realtimeSinceStartup;
            while (true)
            {
                if (fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared) break;
                if (Time.realtimeSinceStartup - t0 > 3f && (fe.Phase == FrontendPhase.MainRoom || fe.Phase == FrontendPhase.Splash)) { Debug.LogWarning("[BBPC.WBBattle] la carga fallo: " + fe.TutorialPreparationError); if (sim) End(); else Leave("fallo de carga"); yield break; }
                if (Time.realtimeSinceStartup - t0 > 240f) { Debug.LogWarning("[BBPC.WBBattle] carga > 240 s: aborto"); if (sim) End(); else Leave("carga > 240 s"); yield break; }
                int own = Mathf.Min(95, (int)(fe.LoadingProgress * 100f)); if (!sim && own >= lastPct + 5) SendProgress(own / 5 * 5);
                if (load != null) { load.SetProgress(selfIdx, Mathf.Min(95, (int)(fe.LoadingProgress * 100f))); TickFakeProgress(); if (fe.Loading != null && fe.Loading.Root.activeSelf) fe.Loading.Root.SetActive(false); } // la carga generica del port la tapa la pantalla WorldBossLoading
                yield return null;
            }
            if (!sim) { float tw = Time.realtimeSinceStartup; while (procJson == null && Time.realtimeSinceStartup - tw < 20f) { TickFakeProgress(); yield return null; } } // registros de los demas antes de armar la partida
            AttachSession(); State = Stage.Ready;
            if (load != null) { load.SetProgress(selfIdx, 100); TickFakeProgress(); if (fe.Loading != null) fe.Loading.Root.SetActive(false); }
            Debug.Log("[BBPC.WBBattle] cargado en " + (int)((Time.realtimeSinceStartup - loadStarted) * 1000) + " ms");
            for (float te = Time.realtimeSinceStartup; roles != null && !roles.EntryReady && Time.realtimeSinceStartup - te < 10f;) yield return null;
            long off = ClientOffset(); Debug.Log("[BBPC.WBBattle] 1041 100 client_offset=" + off + (sim ? " (no enviado)" : ""));
            if (sim) { StartCoroutine(RunMatch(ServerNow() + 4000)); yield break; }
            sock.Send(1041, "{\"loading_progress\":100,\"version\":" + version + ",\"client_offset\":" + off + ".0,\"battle_id\":" + sock.BattleId + "}", true);
            float t1 = Time.realtimeSinceStartup; while (State == Stage.Ready && Time.realtimeSinceStartup - t1 < 90f && !sock.ClosedByRemote) yield return null;
            if (State == Stage.Ready) { Leave("sin 1042"); yield break; }
            yield return new WaitForSecondsRealtime(0.1f); RecoveredWebSocket.SetLocation(8, 3, roomId); sock.SendLocation(3);
        }

        // IN 1042 GameWillStart {start_ts} (WS real).
        public void OnWs(int type, string json)
        {
            if (State == Stage.Done) return;
            var vm = System.Text.RegularExpressions.Regex.Match(json, "\"version\"\\s*:\\s*(\\d+)"); int v; if (type != 1131 && vm.Success && int.TryParse(vm.Groups[1].Value, out v)) version = Math.Max(version, v);
            if (type == 1131 && !got1131) { got1131 = true; DismissWaiting(); StartCoroutine(ShowEnd(json)); return; }
            if (type == 1221) { Leave("1221 GameInvalidEnd"); return; }
            if (type == 1042 && State == Stage.Ready) { var m = Parse(json); if (m != null && m.payload != null && m.payload.event_detail != null) StartCoroutine(RunMatch(m.payload.event_detail.start_ts)); }
        }

        private IEnumerator BreakEntry(Canvas canvas) { while (fe.PlayRoom.State == RecoveredPlayState.Countdown) yield return null; if (roles != null) roles.BreakEntry(canvas); }

        private IEnumerator RunMatch(long startTs)
        {
            State = Stage.Playing; long wait = startTs - ServerNow(); Debug.Log("[BBPC.WBBattle] start_ts en " + wait + " ms");
            // Con el 1042 entra la transicion y se descarga WorldBossLoading; los efectos de entrada retrasan la cuenta atras y la cancion (PlayRoomTimeCoordinator.AssignSynchronizedGameStartTs 0x2A55BD4).
            long shift = roles != null ? roles.EntryShift() : 0; Debug.Log("[BBPC.WBBattle] EntryEffectTs=" + shift + " ms"); var canvas = hud != null ? hud.Mc.GetComponent<Canvas>() : null;
            RecoveredArenaTransition.Play(fe, fe.transform, () => { if (load != null) { load.Dispose(); load = null; } });
            if (shift > 0) StartCoroutine(roles.PlayEntry(canvas)); startTs += shift;
            while (ServerNow() < startTs) yield return null;
            if (load != null) { load.Dispose(); load = null; }
            fe.PlayRoom.StartPreparedPlaybackVs(ServerNow, startTs); if (shift > 0) StartCoroutine(BreakEntry(canvas));
            Debug.Log("[BBPC.WBBattle] partida iniciada");
            float skip; if (sock != null && sock.Local && float.TryParse(Environment.GetEnvironmentVariable("BBPC_WB_SKIP"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out skip) && skip > 0) // Dev: acorta la cancion
            { yield return new WaitForSecondsRealtime(skip); OnEnded(new RecoveredStageResult { perfect = 10, nodeCount = comboTotal, progress = 100 }); }
        }

        private void AttachSession()
        {
            var pr = fe.PlayRoom; var s = pr.Session;
            comboTotal = Math.Max(1, s.Summary().nodeCount); fullScore = me.stage.CurrentDifficulty * 1000; ownScore = 0; // VSScoreHelper.GetTotalScore = dificultad*1000
            foreach (var n in s.Notes) if (!n.Human) bossNodes += n.Hold ? 1 + n.Checkpoints.Length : 1;
            var prevJ = s.Judged; s.Judged = (n, q) => { if (prevJ != null) prevJ(n, q); if (n.Human) { ownScore = Math.Min(fullScore, Math.Max(0.0, ownScore + HitVs(q))); if (hud != null && q != HitQuality.Miss) hud.HeadBeat(selfIdx); } }; // ViewModelNeedRecord b__128_0 0x2A8A068: suelo 0 y tope en cada golpe
            if (pr.Roles != null) pr.Roles.BeginRaid(); if (roles != null) roles.Listen(pr); LoadRecords(); pr.StateChanged += OnPlayState; pr.SetVsMode(true); pr.Session.NoDeath = true; // modos online: sin muerte/Revive (solo GameStageController, freeplay)
            var prevE = s.Ended; s.Ended = r => { if (prevE != null) prevE(r); OnEnded(r); };
            var ev = start.payload.event_detail;
            hud = WorldBossHud.Create(fe, pr, me.stage.CurrentDifficulty, s.FinishDuration, ev.world_boss != null ? ev.world_boss.win_conditions : null, start.payload.room.players, me, roles);
            if (hud != null && hud.Mc != null) { var keys = RecoveredRivalKeys.Attach(pr, hud.Mc, false); s.CpuPoint = (n, q, check) => { keys(n.Action.key, false); if (hud != null) hud.HeadBeat(-1); }; } // WorldBossPlayRoomPresenter: RivalEffect en cada registro de la CPU
        }

        // Jugadores 2..9: registros de golpes (hit_type 1, process_id) de GET battle/process/resource/v2 (WorldBossFakeUserCenter): se reproducen a su ts_hit_offset con el mismo reparto de puntos; miss_events restan.
        private void LoadRecords()
        {
            var room = start.payload.room.players; scores = new double[room.Length]; rec = new List<RecoveredRaidHit>[room.Length]; cursor = new int[room.Length];
            for (int i = 0; i < room.Length; i++) if (ReferenceEquals(room[i], me)) selfIdx = i;
            WbProcRes res; try { res = SongCatalog.Read<WbProcRes>(!sim ? procJson : System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/process_resource_v2_worldboss.json"))); } catch (Exception e) { recordsLoaded = true; Debug.LogWarning("[BBPC.WBBattle] registros ilegibles: " + e.Message); return; }
            int n = 0;
            for (int i = 0; i < room.Length; i++)
            {
                WbProcWrap w; if (i == selfIdx || room[i] == null || string.IsNullOrEmpty(room[i].process_id) || res == null || res.processes == null || !res.processes.TryGetValue(room[i].process_id, out w) || w.process == null) continue;
                var l = rec[i] = RecoveredRaidRecords.Build(fe.PlayRoom.Session, w.process); n++;
                if (Debug.isDebugBuild) { double sc = 0; foreach (var h in l) sc = Math.Min(fullScore, Math.Max(0.0, sc + HitVs(h.q))); Debug.Log("[BBPC.WBBattle] registro " + i + " golpes=" + l.Count + " score final=" + RecoveredVsRound.I(sc)); }
            }
            recordsLoaded = true; Debug.Log("[BBPC.WBBattle] registros cargados: " + n);
        }

        private double HitVs(HitQuality q) { double one = (double)fullScore / comboTotal; switch (q) { case HitQuality.Perfect: return one; case HitQuality.Great: return one * 0.75; case HitQuality.Good: return one * 0.5; case HitQuality.Miss: return -one; default: return 0; } }

        private void Update()
        {
            WatchSocket();
            if (hud == null || State != Stage.Playing || fe.PlayRoom == null || fe.PlayRoom.Session == null) return;
            var s = fe.PlayRoom.Session; int done = 0; // BossScore = RivalScore: GameStageViewModel.VSAddRivalScore (0x2CF90BC) suma VSScoreHelper.GetRiverOneComboHitScore(Perfect) por cada registro CPU del boss (= full/riverComboCount)
            foreach (var n in s.Notes) if (!n.Human && n.Complete) done += n.Hold ? 1 + n.Checkpoints.Length : 1;
            float bossScore = bossNodes > 0 ? (float)fullScore * Math.Min(done, bossNodes) / bossNodes : 0f;
            for (int i = 0; rec != null && i < rec.Length; i++) { var l = rec[i]; if (l == null) continue; while (cursor[i] < l.Count && l[cursor[i]].t <= s.TimeMs) { var h = l[cursor[i]++]; scores[i] = Math.Min(fullScore, Math.Max(0.0, scores[i] + HitVs(h.q))); hud.PlayerHit(i, h); } }
            if (selfIdx >= 0) scores[selfIdx] = ownScore;
            var ints = new int[scores.Length]; for (int i = 0; i < ints.Length; i++) ints[i] = RecoveredVsRound.I(scores[i]);
            hud.SetTime(s.TimeMs); hud.Refresh(bossScore, ints);
        }

        // ---- fin de partida: OUT 1130 GameResultReport + OUT 1132 -> IN 1131 -> ArenaTransition -> WorldBossPlayRoomEnd (WorldBossWSMessageHandler.StartGameEnd 0x2A63BD0 -> SceneHelper.ShowWorldBossResultRoom)
        private void OnEnded(RecoveredStageResult r)
        {
            if (State != Stage.Playing || reporting) return; reporting = true;
            if (hud != null) { hud.Dispose(); hud = null; }
            StartCoroutine(Report(r));
        }

        private static string Q(string v) { return v == null ? "null" : "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

        private IEnumerator Report(RecoveredStageResult r)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; int battleId = start.payload.room.battle_id;
            double score = ownScore; int own = RecoveredVsRound.I(score);
            if (sim || sock == null)
            {
                Debug.Log("[BBPC.WBBattle] SIM OUT 1130 (no enviado) score=" + own + "/" + fullScore + " P/G/g/M=" + r.perfect + "/" + r.great + "/" + r.good + "/" + r.miss + " battle_id=" + battleId);
                yield return new WaitForSecondsRealtime(0.36f); Debug.Log("[BBPC.WBBattle] SIM OUT 1132 {battle_id:" + battleId + "} (no enviado)");
                yield return new WaitForSecondsRealtime(1.0f);
                string path = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/ws_1131_in_worldboss.json");
                yield return ShowEnd(System.IO.File.ReadAllText(path)); yield break;
            }
            if (fe.PlayRoom.UsedBotplay && !sock.Local) { Debug.Log("[BBPC.WBBattle] botplay: no se envia 1130 (sin reporte real)"); Leave("botplay"); yield break; }
            ShowWaiting();
            // payload de LOG_NET_v4:23821 (result{client_id,sid,aid,progress,score,full_score,interrupt_score,P/G/g/M,pass/total_note_count,total_combo_count,play_type,battle{...},back_run,net_unstable,c_count}, battle_id)
            var prof = fe.Services.Account.Profile; string bf = string.IsNullOrEmpty(prof.bf) ? "__DEFAULT_BF__" : prof.bf;
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"result\":{\"client_id\":\"").Append(Guid.NewGuid().ToString("D")).Append("\",\"sid\":").Append(Q(r.sid)).Append(",\"aid\":").Append(Q(r.aid)).Append(",\"progress\":").Append(Math.Min(100, r.progress))
              .Append(",\"score\":").Append(own).Append(",\"full_score\":").Append(fullScore).Append(",\"interrupt_score\":").Append(((float)score).ToString("0.###", inv))
              .Append(",\"perfect\":").Append(r.perfect).Append(",\"great\":").Append(r.great).Append(",\"good\":").Append(r.good).Append(",\"miss\":").Append(r.miss)
              .Append(",\"pass_note_count\":0,\"total_note_count\":0,\"total_combo_count\":0,\"play_type\":0,\"battle\":{\"result\":2,\"battle_bfs\":[").Append(Q(bf)).Append(",null,null],\"battle_exbf_level\":[null,null,null],\"entry_effects\":[\"__WORLDBOSS_ENTRY__\",null],\"result_status\":0,\"room\":{\"room_id\":").Append(Q(start.payload.room.id)).Append(",\"battle_id\":").Append(battleId).Append(",\"duty\":2},\"c_count\":0,\"arrow\":\"__DEFAULT__\",\"click_effect\":\"__DEFAULT__\",\"season_id\":").Append(fe.Services.Season != null ? fe.Services.Season.season_id : 0)
              .Append("},\"back_run\":0,\"net_unstable\":0,\"c_count\":").Append(r.clickCount).Append("},\"battle_id\":").Append(battleId).Append("}");
            Debug.Log("[BBPC.WBBattle] POST-WS 1130 GameResultReport score=" + own + " body=" + sb.Length + " B"); sock.Send(1130, sb.ToString(), true);
            yield return new WaitForSecondsRealtime(0.36f); Debug.Log("[BBPC.WBBattle] POST-WS 1132 battle_id=" + battleId); sock.Send(1132, "{\"battle_id\":" + battleId + "}", false);
            while (!got1131 && State == Stage.Playing) { yield return new WaitForSecondsRealtime(3.0f); if (got1131 || State != Stage.Playing) break; Debug.Log("[BBPC.WBBattle] POST-WS 1132 (reenvio)"); sock.Send(1132, "{\"battle_id\":" + battleId + "}", false); } // cada 3 s hasta el 1131, como en BossFight
        }

        private IEnumerator ShowEnd(string json)
        {
            if (roomEnd != null || ending) yield break; ending = true; reporting = false; if (hud != null) { hud.Dispose(); hud = null; } // el HUD (y sus 9 roles) se descarga al pasar a RoomEnd (tambien si 1131 llega antes que OnEnded)
            WbEndMsg m = null; try { m = SongCatalog.Read<WbEndMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.WBBattle] 1131 ilegible: " + e.Message); }
            if (m == null || m.payload == null || m.payload.event_detail == null) { Debug.LogWarning("[BBPC.WBBattle] 1131 sin event_detail"); if (sim) End(); else Leave("1131 sin event_detail"); yield break; }
            if (!sim) { RecoveredWebSocket.SetLocation(8, 4, roomId); sock.SendLocation(4); }
            var end = m.payload.event_detail; Debug.Log("[BBPC.WBBattle] IN 1131 scores=" + (end.scores != null ? end.scores.Length : 0) + " rewards=" + (end.rewards != null ? end.rewards.Length : 0) + " condition_meet=" + (end.condition_meet != null ? string.Join(",", Array.ConvertAll(end.condition_meet, x => x.ToString())) : "-"));
            var ev = start.payload.event_detail; var conds = ev != null && ev.world_boss != null ? ev.world_boss.win_conditions : null;
            RecoveredArenaTransition.Play(fe, fe.transform, () => { roomEnd = RecoveredWorldBossRoomEnd.Show(fe, start.payload.room.players, me, me.stage, conds, end, FinishEnd, !sim); }, () => { if (roomEnd != null) roomEnd.PlayEffect(); });
        }

        // GoToNextGame (no en guild): ArenaTransition -> vuelta al lobby (DisconnectAndReturnTab / ChangeLocation: sin verificar en Ghidra)
        private void FinishEnd()
        {
            if (!sim) { Leave("resultado cerrado"); return; }
            if (roomEnd != null) { roomEnd.Dispose(); roomEnd = null; }
            if (fe.PlayRoom != null && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu();
            End();
        }

        public void ReplayWin() { if (roomEnd != null) roomEnd.ReplayWin(); }

        private void OnPlayState(RecoveredPlayState st) { if (st == RecoveredPlayState.Closed && State != Stage.Done && !ending) { if (sim) End(); else Leave("partida cerrada"); } }

        public void End()
        {
            if (State == Stage.Done) return; State = Stage.Done; DismissWaiting(); RecoveredStageContent.RoomBattleStage = false;
            if (hud != null) { hud.Dispose(); hud = null; }
            if (load != null) { load.Dispose(); load = null; }
            if (roles != null) { roles.Dispose(); roles = null; }
            if (roomEnd != null) { roomEnd.Dispose(); roomEnd = null; }
            if (fe != null && fe.PlayRoom != null) { fe.PlayRoom.StateChanged -= OnPlayState; fe.PlayRoom.SetVsMode(false); }
            if (Current == this) Current = null; Destroy(this);
        }
    }

    // Escena WorldBossPlayRoom (level19, pack b055f16e): WorldBossLifeBar (Init/CalcCoefficient/UpdateLifeBarByScore/UpdateLifeTypeA, Ghidra 0x2A8B2B0/0x2A8B834/0x2A88F24/0x2A8BE6C),
    // VSPlayTimeBar, WorldBossScoreComponent (PlayerScoreCell: RefreshName/RefreshScore). NO portado: emoticonos, LifeBar (sangre), RPG.
    public sealed class WorldBossHud : MonoBehaviour
    {
        public Transform Mc { get { return mc; } }
        private WorldBossRoles roles; private RecoveredUiTree tree; private Transform mc; private Slider life, timeBar; private Text timeText; private float durationMs, curTime;
        private RecoveredRaidHeads heads; private readonly float[] headX = { 35f, 75f, 105f, 140f, 175f, 210f, 245f, 280f, 315f }; /* iconPos = sitio de cada icono en level19 */ private int selfIdx = -1, refScore, halfRef; private readonly Dictionary<int, float> cond = new Dictionary<int, float>();
        private readonly List<Text> scoreTexts = new List<Text>(); private int players;

        private Transform P(string path) { return mc != null ? mc.Find(path) : null; }
        private T C<T>(string path) where T : Component { var t = P(path); return t != null ? t.GetComponent<T>() : null; }
        private void Off(string path) { var t = P(path); if (t != null) t.gameObject.SetActive(false); }

        public static WorldBossHud Create(RecoveredFrontend fe, RecoveredPlayRoom pr, int difficulty, float durationMs, WbWinCondition[] conds, WbPlayer[] room, WbPlayer self, WorldBossRoles roles)
        {
            var h = pr.gameObject.AddComponent<WorldBossHud>();
            h.roles = roles; try { h.Build(fe, pr, difficulty, durationMs, conds, room, self); } catch (Exception e) { Debug.LogWarning("[BBPC.WBHud] " + e); }
            return h;
        }

        private void Build(RecoveredFrontend fe, RecoveredPlayRoom pr, int difficulty, float dur, WbWinCondition[] conds, WbPlayer[] room, WbPlayer self)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredWorldBossBattle.HudPack }); if (pack == null) { Debug.LogWarning("[BBPC.WBHud] " + RecoveredUiPacks.LastError); return; }
            tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], pr.transform, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find("MainCanvas"); mc = cgo.transform; cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 200;
            var r = (RectTransform)mc; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
            foreach (var n in new[] { "VSTouchEffect", "UI/LagPanel", "UI/TipsMask", "UI/CoinUI", "UI/WorldBossEmoticonPresenter", "UI/Stage/HItResult", "UI/Stage/LifeBar", "UI/Stage/VocationalProgressComponent", "UI/Stage/VSNetGroup", "Notes", "RoomDecors",
                "Keys/KeysContainer/KeyBoard1", "Keys/KeysContainer/KeyBoard2", "Keys/KeysContainer/KeyBoard3", "Keys/KeysContainer/KeyBoard4", "Keys/KeysContainer/Drum1", "Keys/KeysContainer/Drum2", "Keys/KeysContainer/Drum3", "Keys/KeysContainer/Drum4" }) Off(n);
            int own = -1; for (int k = 0; room != null && k < room.Length; k++) if (ReferenceEquals(room[k], self)) own = k;
            heads = new RecoveredRaidHeads(fe, P("UI/Stage/WorldBossLifeBar/Slider/Handle Slide Area/Handle"), 0, room, own, self.stage, 9, 9); if (roles != null) roles.RoleChanged = heads.SetRole;
            life = C<Slider>("UI/Stage/WorldBossLifeBar/Slider"); refScore = difficulty * 250; halfRef = refScore / 2; // SetDifficulty
            timeBar = C<Slider>("UI/Stage/TimeBar/ProgressBar"); timeText = C<Text>("UI/Stage/TimeBar/TimeText"); durationMs = dur; if (timeBar != null) timeBar.value = 0; if (timeText != null) timeText.text = "00:00";
            // Init(conditions): texto + coeficiente por condicion (hasta 2); el padre del texto se activa solo si hay condicion.
            int maxScore = difficulty * 1000; string[] paths = { "UI/Stage/Conditions/ConditionText1/Text1", "UI/Stage/Conditions/ConditionText2/Text2" };
            for (int i = 0; i < 2; i++)
            {
                var t = P(paths[i]); bool has = conds != null && i < conds.Length && conds[i] != null;
                if (t != null && t.parent != null) t.parent.gameObject.SetActive(has);
                if (!has) continue;
                var c = conds[i]; var tx = t != null ? t.GetComponent<Text>() : null;
                if (tx != null) tx.text = RecoveredLocalization.Text("win_condition_type_" + c.type, "").Replace("_$$_", c.value.ToString());
                cond[c.type] = CalcCoefficient(maxScore, c);
            }
            // WorldBossScoreComponent.InitData: ranking = clave de CurrentPlayers = Pos = indice del jugador en la lista del servidor (WorldBossManager.ConvertIndexToPos 0x29A72E8); solo hay 3 celdas (ranking>=3 se ignora).
            players = room != null ? room.Length : 0; if (room != null) for (int k = 0; k < room.Length; k++) if (ReferenceEquals(room[k], self)) selfIdx = k;
            for (int i = 0; i < 3; i++)
            {
                var cell = P("UI/Stage/PlayerScoreInfo/PlayerScoreCell" + (i + 1)); if (cell == null) continue;
                var nt = cell.Find("Parents/NameText"); var st = cell.Find("Parents/ScoreText");
                bool has = room != null && i < room.Length && room[i] != null && room[i].player != null && room[i].player.user != null;
                cell.gameObject.SetActive(has); scoreTexts.Add(st != null ? st.GetComponent<Text>() : null);
                if (has && nt != null) nt.GetComponent<Text>().text = room[i].player.user.screen_name;
                if (has && st != null) st.GetComponent<Text>().text = "0";
            }
            if (roles != null) roles.AttachHud(mc, new[] { RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:1_71"), RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:2_58"), RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:3_65") }); // WorldBossContainerPresenter.Init
            Debug.Log("[BBPC.WBHud] HUD montado dificultad=" + difficulty + " duracion=" + dur + " ms condiciones=" + cond.Count);
            RecoveredHitTips.Attach(pr, mc, () => pr.State == RecoveredPlayState.Prepared); // nodo apagado en level19: lo enciende el callback de los efectos de entrada
        }

        // WorldBossLifeBar.CalcCoefficient: tipo 1 = value/maxScore; tipo 2 = (value/maxScore)/3.
        private static float CalcCoefficient(int maxScore, WbWinCondition c)
        {
            if (c.type == 1) return c.value / (float)maxScore;
            if (c.type == 2) return c.value / (float)maxScore / 3f;
            return 0f;
        }

        // UpdateLifeBarByScore (tipos 1/2): rio1 = c1*boss vs el mejor jugador; rio2 = c2*(n*boss) vs la suma; gana el de menor "present" (GetMaxPresent). UpdateLifeTypeA: max=ref, valor=(rio-jugador)+half.
        public void Refresh(float bossScore, int[] sc)
        {
            for (int i = 0; i < scoreTexts.Count && i < sc.Length; i++) if (scoreTexts[i] != null) scoreTexts[i].text = sc[i].ToString(); // RefreshScore por ranking (celdas 0..2)
            if (roles != null) roles.RefreshScore(sc);
            if (life == null) return;
            int sum = 0, max = 0, n = 0; float c1, c2;
            foreach (var v in sc) { if (v < 0) break; sum += v; if (v > max) max = v; n++; } // UpdateLifeBarByScore: id vacio o puntuacion < 0 corta la enumeracion
            n = Math.Max(1, n);
            cond.TryGetValue(1, out c1); cond.TryGetValue(2, out c2);
            if (!cond.ContainsKey(1) && !cond.ContainsKey(2)) return;
            int river1 = (int)(c1 * bossScore), river2 = (int)(c2 * (n * bossScore));
            float p1 = (float)((river1 - max) + halfRef) / refScore, p2 = (float)((river2 - sum) + halfRef) / refScore;
            int player, river; if (p1 <= p2) { player = max; river = river1; } else { player = sum; river = river2; }
            life.maxValue = refScore; life.value = (river - player) + halfRef;
            // UpdateLifeTypeA 0x2A8BE6C -> RefreshLife 0x2A8C0A0: el primero en el hueco 0 y el k-esimo a (1 - barra) * 700 * (1 - suyo / mejor) + 35 k + 35, entre 35 y (1 - barra) * 700 + 35.
            var order = new List<int>(); for (int i = 0; i < sc.Length; i++) order.Add(i); order.Sort((a, b) => sc[b] != sc[a] ? sc[b].CompareTo(sc[a]) : a.CompareTo(b));
            if (max > 0) { float len = (1f - life.value / life.maxValue) * 700f; for (int k = 1; k < order.Count && k < headX.Length; k++) headX[k] = Math.Min(Math.Max(len * (1f - (float)sc[order[k]] / max) + 35f * k + 35f, 35f), len + 35f); }
            if (heads != null) heads.Place(order, headX);
        }

        public void PlayerHit(int player, RecoveredRaidHit h) { if (roles != null) roles.Hit(player, h); if (h.q != HitQuality.Miss) HeadBeat(player); }
        public void HeadBeat(int player) { if (heads == null) return; if (player < 0) heads.BeatBoss(); else heads.Beat(player); } // b__90_0 0x2A89BB4: UpdateLife en cada golpe valido propio y en cada registro del jefe
        public void SetTime(float ms)
        {
            if (ms < curTime || timeBar == null) return; curTime = ms; if (durationMs <= 0) return; timeBar.value = Mathf.Clamp01(ms / durationMs);
            var left = TimeSpan.FromMilliseconds(Math.Max(0, durationMs - ms)); if (timeText != null) timeText.text = left.Hours < 1 ? left.ToString(@"mm\:ss") : left.ToString(@"hh\:mm\:ss");
        }

        public void Dispose() { if (roles != null) { roles.Dispose(); roles = null; } if (tree != null && tree.Root != null) Destroy(tree.Root); Destroy(this); }
    }
}
