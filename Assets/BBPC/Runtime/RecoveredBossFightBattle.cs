using System;
using System.Collections;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // BossFight: partida (3 jugadores vs jefe). Secuencia real (LOG_NET_udp_V4_2 #1204..#2470):
    //   IN 1040 RoomHostStart(sala de batalla, 3 jugadores con stage, event_detail.bossfight{boss,win_conditions}) + OUT 1000 game_location 2
    //   -> BossFightLoading (level14: Canvas10/Canvas30) + OUT 1041 loading_progress (5..100, eco IN 1041 propio) + GET battle/process/resource/v2 (registros de los otros 2, hit_type 1)
    //   -> IN 1042 GameWillStart{start_ts} + OUT 1000 game_location 3 -> BossFightPlayRoom (level15 MainCanvas, pack b055f16d) -> UDP (HIT_ACTIONS)
    //   -> OUT 1130 GameResultReport + OUT 1132 (x2) + POST battle/process/report -> IN 1131 (scores/rewards/likes/condition_meet/result) + OUT 1000 game_location 4
    //   -> BossFightRoomEnd (level16 Canvas, pack b055f1a0) -> OK -> OUT 1180 {battle_id} -> IN 1180 (sala de espera battle_id+1) -> Prepare.
    // Modo SIM (BBPC_BOSS_SIM=1, solo Development Build): reproduce 1040/1042/1131/1180 grabados (Sim\bossfight_*.json, jugadores sanitizados) y los registros de golpes de los otros 2
    // (Sim\process_resource_v2_bossfight.json). Nada de esto envia por red: 1041/1000/1130/1132/1180/process-report son solo log "SIM OUT ... (no enviado)".
    public sealed class BfBoss { public string rid, title; public SongImage icon; }
    public sealed class BfInfo { public BfBoss boss; public WbWinCondition[] win_conditions; }
    public sealed class BfEvent { public BfInfo bossfight; public RecoveredBattleUdpServer udp_server; public RecoveredBattlePing ping_config; public long start_ts; public int action, err_code; public string msg; }
    public sealed class BfRoom { public string id, utoken; public int battle_id, version; public WbPlayer[] players; }
    public sealed class BfPayload { public BfRoom room; public BfEvent event_detail; }
    public sealed class BfMsg { public int type; public string auid, player_id; public BfPayload payload; }

    public sealed class RecoveredBossFightBattle : MonoBehaviour
    {
        public enum Stage { Idle, Loading, Ready, Playing, Ending, Done }
        public const string HudPack = "b055f16d1d2e3a4b5c6d7e8f9a0b1c2d";
        private const string SimDirRel = "Recovered606/Sim/";
        public static RecoveredBossFightBattle Current { get; private set; }
        public Stage State { get; private set; }

        private RecoveredFrontend fe; private RecoveredBossFight bf; private BfMsg start; private WbPlayer me; private int selfIdx = -1;
        private BossFightHud hud; private WorldBossRoles roles; private BossFightRoomEnd roomEnd; private RecoveredVsLoading helper; private RecoveredCoverCache covers;
        private List<RecoveredRaidHit>[] rec; private int[] cursor; private double[] scores; private double ownScore; private int comboTotal = 1, fullScore = 5000, bossNodes; private bool reporting, ending;
        private float loadStarted; private int[] prog = new int[3]; private int battleId;
        // Modo REAL (BBPC_BOSS_MATCH_REAL=1, solo Dev): IN 1040 real del WS de sala; todo el trafico es WS (+ GET process/resource/v2). No hay UDP de golpes en BossFight (V4_2: solo ICMP a ping_config.ip) ni phase_score/pk_results.
        private bool real, got1042, got1130Ack, got1131, aborted; private RecoveredRoomSocket sock; private string battleRoom, procJson, json1131; private long startTsReal; private int lastProgressSent;

        public static string SimPath(string file) { return System.IO.Path.Combine(Application.streamingAssetsPath, SimDirRel + file); }

        // Texto de un archivo de sim con el auid propio sustituido (los jugadores del log estan sanitizados; el propio usa la cuenta actual).
        public static string SimText(RecoveredFrontend fe, string file)
        {
            string t = System.IO.File.ReadAllText(SimPath(file)); string a = fe != null && fe.Services != null && fe.Services.Identity != null ? fe.Services.Identity.Auid : null;
            return string.IsNullOrEmpty(a) ? t : t.Replace("SIM_SELF_AUID", a);
        }

        // Sala de espera simulada: los 3 jugadores del IN 1040 grabado (sanitizados) como ranuras de Prepare.
        public static RecoveredBossFight.Slot[] SimPrepareSlots(RecoveredFrontend fe)
        {
            try { var w = SongCatalog.Read<RecoveredBossFight.WsMsg>(SimText(fe, "bossfight_1040_in.json")); return w != null && w.payload != null && w.payload.room != null ? w.payload.room.players : null; }
            catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] sim slots: " + e.Message); return null; }
        }

        // Tras la pantalla de busqueda (1032 -> ack): en el original IN 1040 llega cuando el servidor junta 3 jugadores (V4_2: +170,3 s, en sim a +1,5 s).
        public static RecoveredBossFightBattle SimStart(RecoveredFrontend frontend, RecoveredBossFight owner, int battle)
        {
            if (Current != null) return Current;
            var go = new GameObject("BBPC.BossBattle"); go.transform.SetParent(frontend.transform, false);
            var b = go.AddComponent<RecoveredBossFightBattle>(); b.fe = frontend; b.bf = owner; b.battleId = battle; Current = b; b.StartCoroutine(b.SimFlow()); return b;
        }

        // Partida REAL: IN 1040 del WS de sala (RecoveredBossFight.OnWs, solo con BBPC_BOSS_MATCH_REAL=1).
        public static RecoveredBossFightBattle RealStart(RecoveredFrontend frontend, RecoveredBossFight owner, RecoveredRoomSocket socket, string json1040)
        {
            if (Current != null) return Current;
            var go = new GameObject("BBPC.BossBattle"); go.transform.SetParent(frontend.transform, false);
            var b = go.AddComponent<RecoveredBossFightBattle>(); b.fe = frontend; b.bf = owner; b.sock = socket; b.real = true; Current = b;
            b.start = Parse(json1040); b.StartCoroutine(b.Setup()); return b;
        }
        public bool IsReal { get { return real; } }

        // IN de la sala de batalla (token = room.id del 1040): 1042 inicio, 1131 resultado, 1221 fin invalido, 1 {request_type 1130} ack del reporte.
        public void OnWs(int type, int requestType, string json)
        {
            if (type == 1050) { Debug.Log("[BBPC.BossBattle] IN 1050 PlayerExit durante la partida: ignorado (BossFightWSMessageHandler.HandleWSEvent 0x2C12F60 no tiene caso 0x41a; el original sigue esperando el 1131 con el dialogo de espera)"); return; }
            if (!real || State == Stage.Done) return;
            if (type == 1111) { OnCommonNotify(json); return; }
            if (type == 1042) { var m = Parse(json); if (m != null && m.payload != null && m.payload.event_detail != null && !got1042) { got1042 = true; startTsReal = m.payload.event_detail.start_ts; } }
            else if (type == 1131) { if (!got1131) { got1131 = true; json1131 = json; } }
            else if (type == 1221) { Debug.LogWarning("[BBPC.BossBattle] IN 1221 GameInvalidEnd: salgo de la partida"); Abort("1221 GameInvalidEnd"); }
            else if (type == 1 && requestType == 1130) got1130Ack = true;
        }

        private void SendLoc(int game)
        {
            RecoveredWebSocket.SetLocation(7, game, battleRoom); if (sock != null) sock.SendLocation(7, game); // AppLocation.VSBossFight = 7; V4_2 #1209 (2) / #1315 (3) / #2440 (4), token = sala de batalla
        }

        // Salida limpia si la partida real falla/queda colgada: restaura el token de la sala de espera y vuelve a Prepare.
        // IN 1070/1011 (BossFightWSMessageHandler -> DismissGameRoom) o 1111 con action 1: la sala desaparece; cierra PlayRoom y limpia sin volver a Prepare (el llamador sale de la sala).
        internal void RoomGone()
        {
            if (aborted || State == Stage.Done) return; aborted = true;
            if (roomEnd != null) { roomEnd.Dispose(); roomEnd = null; } if (fe != null && fe.PlayRoom != null && fe.PlayRoom.State != RecoveredPlayState.Closed && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu(); End();
        }
        // IN 1111 CommonNotify fuera de Prepare (HandleWSEvent 0x457): StopCurrentTransition; WSCommonErrorException(event_detail) -> OnlineVSHelper.DealWSCommonErrorIfNeed (action 1 DisconnectAndReturnTab = salir de la sala; 2 ReturnToPrepare; 0 nada)
        // y ShowSimpleErrorDialog(ex) con el msg del servidor (no es clave i18n; si viene vacio el original usa el mensaje de la excepcion: aqui vs_internet_error).
        private void OnCommonNotify(string json)
        {
            var m = Parse(json); var d = m != null && m.payload != null ? m.payload.event_detail : null; int act = d != null ? d.action : 0;
            string msg = RecoveredWsNotices.CommonErrorText(d != null ? d.err_code : 0, d != null ? d.msg : null); // DialogTool.CreateErrorDialog(WSCommonErrorException): msg del servidor; vacio -> por err_code; resto "vs_network_error code:N"
            Debug.LogWarning("[BBPC.BossBattle] IN 1111 CommonNotify action=" + act + " msg=" + msg);
            if (act == 1) { if (bf != null) bf.DismissRoomText(msg); return; }
            if (act == 2) Abort("1111 ReturnToPrepare");
            if (fe != null) RecoveredTipsDialog.Show(fe, fe.transform, msg, null, null, false, 2200);
        }

        private void Abort(string why)
        {
            if (aborted || State == Stage.Done) return; aborted = true; Debug.LogWarning("[BBPC.BossBattle] REAL abortada: " + why);
            var owner = bf; if (roomEnd != null) { roomEnd.Dispose(); roomEnd = null; } if (fe != null && fe.PlayRoom != null && fe.PlayRoom.State != RecoveredPlayState.Closed && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu(); /* cierra el PlayRoom (pantalla negra sin esto) */ End(); if (owner != null) owner.RealAbort();
        }

        private static BfMsg Parse(string json) { try { return SongCatalog.Read<BfMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] json ilegible: " + e.Message); return null; } }
        private long ServerNow() { var s = fe.Services != null ? fe.Services.CurrentServerTimestamp : null; long http = s.HasValue ? s.Value : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); return sock != null ? sock.TimeSync.Now(http) : http; } // OnlineVSTimeSyncer.GetSyncTime 0x26EB634 (el reloj HTTP solo si no hubo ecos 910)

        private IEnumerator SimFlow()
        {
            float hold = 1.5f; if (Debug.isDebugBuild) float.TryParse(Environment.GetEnvironmentVariable("BBPC_BOSS_SIM_MATCH"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hold); if (hold < 0.1f) hold = 1.5f; // Dev: BBPC_BOSS_SIM_MATCH=<s> alarga la busqueda simulada (capturas)
            yield return new WaitForSecondsRealtime(hold);
            start = Parse(SimText(fe, "bossfight_1040_in.json"));
            yield return Setup();
        }

        private IEnumerator Setup()
        {
            if (start == null || start.payload == null || start.payload.room == null || start.payload.room.players == null || start.payload.event_detail == null) { Debug.LogWarning("[BBPC.BossBattle] 1040 sin room/event_detail"); if (real) Abort("1040 sin room/event_detail"); else End(); yield break; }
            string self = fe.Services.Identity.Auid; var pl = start.payload.room.players;
            string myAuid = fe.Services.Identity.Auid; for (int i = 0; i < pl.Length; i++) if (pl[i] != null && pl[i].player != null && pl[i].player.user != null && pl[i].player.user.auid == myAuid) { me = pl[i]; selfIdx = i; break; } // el jugador local se identifica por auid (hit_type 2 = jugador en vivo: la sala puede traer 2 reales)
            if (me == null) for (int i = 0; i < pl.Length; i++) if (pl[i] != null && pl[i].boss_fight != null && pl[i].boss_fight.hit_type == 2) { me = pl[i]; selfIdx = i; break; } // hit_type 2 = jugador local, 1 = registro (BossFightManager.GetSelfPlayer)
            if (me == null || me.stage == null) { Debug.LogWarning("[BBPC.BossBattle] 1040 sin jugador propio (hit_type 2) con stage"); if (real) Abort("1040 sin jugador propio"); else End(); yield break; }
            { var gc = me.stage.game_config; if (gc != null && gc.vs_asset != null && !string.IsNullOrEmpty(gc.vs_asset.url)) gc.asset = gc.vs_asset; } // GameConfigure.get_CurrentAsset
            Debug.Log("[BBPC.BossBattle] " + (real ? "REAL" : "SIM") + " IN 1040 sala=" + start.payload.room.id + " battle_id=" + start.payload.room.battle_id + " jugadores=" + pl.Length + " self#" + selfIdx + " stage=" + me.stage.sid + "/" + me.stage.aid + " dif=" + me.stage.CurrentDifficulty
              + " boss=" + (start.payload.event_detail.bossfight != null && start.payload.event_detail.bossfight.boss != null ? start.payload.event_detail.bossfight.boss.title : "?") + " auid=" + self);
            if (real) { battleRoom = start.payload.room.id; sock.SetRoomToken(battleRoom); SendLoc(2); sock.SyncTime(start.payload.room.battle_id); /* BossFightLoadingPresenter._StartMatch_d__33 */ StartCoroutine(FetchRecords()); } else Debug.Log("[BBPC.BossBattle] SIM OUT 1000 game_location 2 (no enviado)");
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            helper = RecoveredVsLoading.Helper(fe, transform, me.stage, 300); RecoveredSoundManager.StopBGM(); // BossFightLoadingPresenter.Start 0x2BF9850
            roles = WorldBossRoles.Begin(fe, pl, me, true); // BossFightManager._LoadPlayerRoleAssets: rol de cada jugador mientras carga la cancion
            State = Stage.Loading; loadStarted = Time.realtimeSinceStartup;
            bool midDone = false; // BossFightWSMessageHandler.StartMatch (0x2C139D8): ArenaTransitionDialog (FIGHT); en el punto medio se pasa de Matching a Loading
            RecoveredArenaTransition.Play(fe, fe.transform, () => { try { ShowLoadingUi(); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] loading UI: " + e); } midDone = true; });
            float tw = Time.realtimeSinceStartup; while (!midDone && Time.realtimeSinceStartup - tw < 5f) yield return null;
            if (!midDone) { try { ShowLoadingUi(); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] loading UI: " + e); } }
            yield return LoadFlow();
        }

        // ---- BossFightLoading (level14): StartMatch pasa de Matching a Loading (CancelObject fuera, BossInfoCell, celdas de los 3 jugadores, condiciones, VS).
        private Transform C10(string path) { var t = bf.MatchTree10 != null ? bf.MatchTree10.Root.transform : null; return t == null ? null : Fnd(t, path); }
        private Transform C30(string path) { var t = bf.MatchTree30 != null ? bf.MatchTree30.Root.transform : null; return t == null ? null : Fnd(t, path); }
        private static Transform Fnd(Transform t, string name) { if (t == null) return null; foreach (Transform c in t) { if (c.name == name) return c; var d = Fnd(c, name); if (d != null) return d; } return null; }
        private static void Txt(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; }
        private static void On(Transform t, bool on) { if (t != null) t.gameObject.SetActive(on); }

        // Posiciones: propio = centro (MiddleCell/CorruptInfoCell2), el resto a izquierda y derecha en el orden de la sala (V4_2 foto 05:38:06: folgih izq., propio centro, Annie der.).
        private int CellOf(int roomIdx)
        {
            if (roomIdx == selfIdx) return 1; int k = 0; var pl = start.payload.room.players;
            for (int i = 0; i < pl.Length; i++) { if (i == selfIdx) continue; if (i == roomIdx) return k == 0 ? 0 : 2; k++; }
            return 1;
        }

        private void ShowLoadingUi()
        {
            if (bf == null || bf.MatchTree10 == null || bf.MatchTree30 == null) { Debug.LogWarning("[BBPC.BossBattle] sin pantalla de busqueda montada"); return; }
            var ev = start.payload.event_detail; var boss = ev.bossfight != null ? ev.bossfight.boss : null; var st = me.stage;
            bf.StartCoroutine(bf.PlayRootClip("Loading")); // trigger del Animator raiz Matching -> Loading (go5 de level14, 2,6 s de claves m_IsActive en anim.json)
            var info = C10("BossInfoCell"); var normal = info != null ? info.Find("Normal") : null; On(normal, true);
            if (normal != null)
            {
                Txt(normal.Find("BossNameText"), boss != null ? boss.title : ""); Txt(normal.Find("SongNameText"), st.title); Txt(normal.Find("SingerNameText"), ""); // singerNameText = StageMetaModel.BossName (0xA8, BossInfoComponent.RefreshUI); el stage del boss no lo trae, no st.artist
                var d = normal.Find("DifficultyText"); if (d != null && d.TryGetComponent<Text>(out var dt)) { d.gameObject.SetActive(true); RecoveredDifficultyStyles.ApplyLabel(dt, st.CurrentDifficulty); }
                var ic = normal.Find("BossIcon"); if (ic != null && boss != null && boss.icon != null && ic.TryGetComponent<RawImage>(out var raw)) { ic.gameObject.SetActive(true); var b = ic.GetComponent<RecoveredCoverBinding>() ?? ic.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; b.Bind(covers, boss.icon, raw, null, false, true); } // LoadTextureCommon(referenceSize): ajuste uniforme dentro de la caja 520x520 del BossIcon
            }
            var conds = ev.bossfight != null ? ev.bossfight.win_conditions : null; On(C30("ConditionBg"), conds != null && conds.Length > 0);
            Txt(C30("WinConditionText"), conds != null && conds.Length > 0 ? CondText(conds[0]) : ""); var w2 = C30("WinConditionText2"); On(w2, conds != null && conds.Length > 1); if (conds != null && conds.Length > 1) Txt(w2, CondText(conds[1]));
            var pl = start.payload.room.players;
            for (int i = 0; i < pl.Length; i++)
            {
                var p = pl[i]; if (p == null || p.player == null || p.player.user == null) continue; int cell = CellOf(i);
                var cc = C30("CorruptInfoCell" + (cell + 1)); On(cc, true); FillCell(cc, p, i == selfIdx);
                var slider = cc != null ? Fnd(cc, "LoadingSlider") : null; if (slider != null && slider.TryGetComponent<Slider>(out var sl)) { sl.maxValue = 100; sl.value = 0; }
                string cn = cell == 0 ? "LeftCell" : cell == 1 ? "MiddleCell" : "RightCell"; var rc = C10(cn); var q = rc != null ? rc.Find("RoleQueue") : null;
                if (q != null) { var bp = new RecoveredBattlePlayer { user = p.player.user, rank_info = p.player.rank_info }; StartCoroutine(helper.LoadRoles(q, RecoveredVsLoading.RolesOf(bp), rc)); }
            }
            youTags.Clear(); CollectYou(bf.MatchTree10.Root.transform); CollectYou(bf.MatchTree30.Root.transform); HideYou();
            Debug.Log("[BBPC.BossBattle] BossFightLoading montado (celdas=" + pl.Length + ")");
        }

        private readonly List<Transform> youTags = new List<Transform>();
        private void CollectYou(Transform t) { foreach (Transform c in t) { if (c.name == "YouImage") youTags.Add(c); CollectYou(c); } }
        private void HideYou() { foreach (var y in youTags) if (y != null && y.gameObject.activeSelf) y.gameObject.SetActive(false); } // los restos de la busqueda (PlaceYou asincrono) se limpian al pasar a carga

        private static string CondText(WbWinCondition c) { return RecoveredLocalization.Text("win_condition_type_" + c.type, "").Replace("_$$_", c.value.ToString()); }

        // PlayerInfoCell.Refresh: nombre (NameBox con nameframe + clan), rango y efecto de rango, YouImage.
        private void FillCell(Transform c, WbPlayer p, bool isSelf)
        {
            if (c == null) return; var u = p.player.user; var rk = p.player.rank_info; string guild = u.guild != null ? u.guild.guild_name : null;
            RecoveredNameBox.Bind(Fnd(c, "NameBoxComponent"), covers, u.name_box, u.screen_name, guild, false);
            var rank = Fnd(c, "RankImageComponent"); var eff = Fnd(c, "RankEffectController");
            if (rk != null) { RecoveredNameBox.ApplyRank(rank, rk.rank, rk.level, rk.rank_num); if (eff != null && rk.rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(eff, rk.rank, 80f); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] RankEffect: " + e.Message); } } }
            var fo = Fnd(c, "FriendOrEmoji"); On(fo, false); On(Fnd(c, "YouImage"), false); // foto 05:38:06: la carga no muestra YOU (ni el de la busqueda ni el de las celdas)
        }

        private void SetProgress(int cell, int pct)
        {
            var cc = C30("CorruptInfoCell" + (cell + 1)); var s = cc != null ? Fnd(cc, "LoadingSlider") : null;
            if (s != null && s.TryGetComponent<Slider>(out var sl)) { if (!s.gameObject.activeSelf) s.gameObject.SetActive(true); sl.value = Mathf.Clamp(pct, 0, 100); }
        }

        // Curva de loading_progress propio (V4_2: OUT 1041 #1212-#1303, t relativo a IN 1040 #1204 = +170307 ms): (segundos, %). La sim carga de cache al instante, asi que la barra sigue la curva real, limitada por el progreso real de la carga.
        private static readonly float[] CurveT = { 2.867f, 3.917f, 5.032f, 5.127f, 5.210f, 5.280f, 6.546f, 7.878f, 8.042f, 9.920f };
        private static readonly int[] CurveP = { 5, 10, 15, 25, 50, 60, 70, 85, 95, 100 };

        private IEnumerator LoadFlow()
        {
            RecoveredStageContent.RoomBattleStage = true;
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(new SongItem { stage = me.stage }, true));
            float t0 = Time.realtimeSinceStartup; int sent = 0; bool prepared = false;
            while (true)
            {
                if (fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared) prepared = true;
                if (Time.realtimeSinceStartup - t0 > 3f && (fe.Phase == FrontendPhase.MainRoom || fe.Phase == FrontendPhase.Splash)) { Debug.LogWarning("[BBPC.BossBattle] la carga fallo: " + fe.TutorialPreparationError); if (real) Abort("carga fallida"); else End(); yield break; }
                if (Time.realtimeSinceStartup - t0 > 240f) { Debug.LogWarning("[BBPC.BossBattle] carga > 240 s: aborto"); if (real) Abort("carga > 240 s"); else End(); yield break; }
                float t = Time.realtimeSinceStartup - loadStarted; int curve = 0; for (int k = 0; k < CurveT.Length; k++) if (CurveT[k] <= t) curve = CurveP[k];
                int realP = prepared ? 100 : Math.Min(95, (int)(fe.LoadingProgress * 100f)); int own = real ? Math.Min(realP, 95) : Math.Min(curve, realP); // real: progreso verdadero (V4_2 manda 5..95 sueltos y 100 con ack)
                if (real && own >= lastProgressSent + 5) SendProgress(own);
                if (prepared && (real || own >= 100)) break;
                HideYou();
                if (bf != null && bf.MatchTree30 != null) { SetProgress(1, own); SetOthers(own); if (fe.Loading != null && fe.Loading.Root.activeSelf) fe.Loading.Root.SetActive(false); }
                while (!real && sent < CurveP.Length && CurveP[sent] <= own && CurveP[sent] < 100) { Debug.Log("[BBPC.BossBattle] SIM OUT 1041 loading_progress " + CurveP[sent] + " (no enviado)"); sent++; }
                yield return null;
            }
            if (real) { float tw = Time.realtimeSinceStartup; while (procJson == null && Time.realtimeSinceStartup - tw < 20f) yield return null; } // registros de los otros 2 (hit_type 1) antes de armar la partida
            AttachSession(); State = Stage.Ready;
            SetProgress(1, 100); SetOthers(100); if (fe.Loading != null) fe.Loading.Root.SetActive(false);
            if (real)
            {
                float te = Time.realtimeSinceStartup; while (stageRoles != null && !stageRoles.EntryReady && Time.realtimeSinceStartup - te < 10f) yield return null;
                long off = ClientOffset();
                sock.Send(1041, "{\"loading_progress\":100,\"client_offset\":" + off + ",\"battle_id\":" + start.payload.room.battle_id + "}", true);
                Debug.Log("[BBPC.BossBattle] REAL OUT 1041 100 client_offset=" + off + "; esperando IN 1042");
                float t1 = Time.realtimeSinceStartup; while (!got1042 && Time.realtimeSinceStartup - t1 < 90f && !sock.ClosedByRemote) yield return null;
                if (!got1042) { Abort(sock.ClosedByRemote ? "WS cerrado antes del 1042" : "sin IN 1042 en 90 s"); yield break; }
                yield return new WaitForSecondsRealtime(0.1f); SendLoc(3); Debug.Log("[BBPC.BossBattle] REAL IN 1042 start_ts=" + startTsReal + " (+" + (startTsReal - ServerNow()) + " ms)");
                yield return RunMatch(startTsReal); yield break;
            }
            Debug.Log("[BBPC.BossBattle] SIM OUT 1041 loading_progress 100 client_offset=" + ClientOffset() + " (no enviado); cargado en " + (int)((Time.realtimeSinceStartup - loadStarted) * 1000) + " ms");
            yield return new WaitForSecondsRealtime(0.8f);
            var m = Parse(SimText(fe, "bossfight_1042_in.json")); long startTs = ServerNow() + 3000; // el log trae start_ts del servidor original (+3 s sobre el ts del mensaje): en sim se reancla a la hora actual
            Debug.Log("[BBPC.BossBattle] SIM IN 1042 GameWillStart (log: start_ts=" + (m != null && m.payload != null && m.payload.event_detail != null ? m.payload.event_detail.start_ts.ToString() : "?") + "; sim +3000 ms) + SIM OUT 1000 game_location 3 (no enviado)");
            yield return RunMatch(startTs);
        }

        private long ClientOffset() { return RecoveredCountdown.ClientOffsetMs(fe.PlayRoom.Content.Chart.bpm, stageRoles != null ? stageRoles.EntryShift() : 0); }

        private void SendProgress(int pct)
        {
            lastProgressSent = pct; sock.Send(1041, "{\"loading_progress\":" + pct + ",\"battle_id\":" + start.payload.room.battle_id + "}"); // V4_2 #1212 (5 %) ... #1294 (95 %), need_ack false
        }

        // GET battle/process/resource/v2?season_id&process_ids=<id1,id2> (V4_2 #1251): registros de los jugadores hit_type 1.
        private IEnumerator FetchRecords()
        {
            var ids = new List<string>(); foreach (var p in start.payload.room.players) if (p != null && p.boss_fight != null && p.boss_fight.hit_type != 2 && !string.IsNullOrEmpty(p.process_id)) ids.Add(p.process_id);
            if (ids.Count == 0) { procJson = ""; yield break; }
            var q = new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() }, { "process_ids", string.Join(",", ids.ToArray()) } };
            string body = null; yield return fe.Services.FetchObserved(RecoveredReadContracts.VsProcessResourceV2, v => body = v, q);
            procJson = body ?? ""; Debug.Log("[BBPC.BossBattle] REAL process/resource/v2 ids=" + ids.Count + " bytes=" + procJson.Length);
        }

        // En BossFight el progreso de los otros 2 llega por IN 1041 de la sala; el log V4_2 solo trae el eco propio (los registros de los otros 2 se bajan por HTTP): en sim siguen el progreso propio.
        private void SetOthers(int own) { for (int i = 0; i < start.payload.room.players.Length; i++) if (i != selfIdx) SetProgress(CellOf(i), own); }

        private IEnumerator BreakEntry(Canvas canvas) { while (fe.PlayRoom.State == RecoveredPlayState.Countdown) yield return null; if (stageRoles != null) stageRoles.BreakEntry(canvas); }

        private IEnumerator RunMatch(long startTs)
        {
            // BossFightWSMessageHandler.StartGamePlay 0x2C13C60: nada mas llegar el 1042, transicion FIGHT que descarga la pantalla de carga; con efectos de entrada, cuenta atras y cancion se retrasan (CalculateTs).
            State = Stage.Playing; long shift = stageRoles != null ? stageRoles.EntryShift() : 0; Debug.Log("[BBPC.BossBattle] EntryEffectTs=" + shift + " ms"); var canvas = hud != null ? hud.Mc.GetComponent<Canvas>() : null;
            RecoveredArenaTransition.Play(fe, fe.transform, () => { if (bf != null) bf.CloseLoading(); });
            if (shift > 0) StartCoroutine(stageRoles.PlayEntry(canvas)); startTs += shift;
            while (ServerNow() < startTs) yield return null;
            if (bf != null) bf.CloseLoading();
            fe.PlayRoom.StartPreparedPlaybackVs(ServerNow, startTs); if (shift > 0) StartCoroutine(BreakEntry(canvas));
            Debug.Log("[BBPC.BossBattle] partida iniciada");
            // Solo Dev (pruebas): BBPC_BOSS_SIM_SKIP=<s> corta la cancion tras <s> segundos con un resultado sintetico (las capturas no esperan 213 s).
            float skip; if (!real && Debug.isDebugBuild && float.TryParse(Environment.GetEnvironmentVariable("BBPC_BOSS_SIM_SKIP"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out skip) && skip > 0)
            { yield return new WaitForSecondsRealtime(skip); OnEnded(new RecoveredStageResult { perfect = 1262, great = 4, good = 3, miss = 1, nodeCount = comboTotal, progress = 100 }); }
        }

        private void AttachSession()
        {
            var pr = fe.PlayRoom; var s = pr.Session;
            comboTotal = Math.Max(1, s.Summary().nodeCount); fullScore = me.stage.CurrentDifficulty * 1000; ownScore = 0; // VSScoreHelper.GetTotalScore = dificultad*1000
            foreach (var n in s.Notes) if (!n.Human) bossNodes += n.Hold ? 1 + n.Checkpoints.Length : 1;
            var prevJ = s.Judged; s.Judged = (n, q) => { if (prevJ != null) prevJ(n, q); if (n.Human) { ownScore = Math.Min(fullScore, Math.Max(0, ownScore + HitVs(q))); if (hud != null && q != HitQuality.Miss) hud.HeadBeat(selfIdx); } }; // BossFightMatchResult.AddPlayerScore (Ghidra 0x2C01E78): acumulado con suelo 0 y techo maxScore
            if (pr.Roles != null) pr.Roles.BeginRaid(); if (roles != null) roles.Listen(pr); LoadRecords(); pr.StateChanged += OnPlayState; pr.SetVsMode(true); pr.Session.NoDeath = true; // modos online: sin muerte/Revive (Revive solo en GameStageController, freeplay; Ghidra NMNH/Game/PlayRoom/GameStageController.c)
            var prevE = s.Ended; s.Ended = r => { if (prevE != null) prevE(r); OnEnded(r); };
            var ev = start.payload.event_detail;
            hud = BossFightHud.Create(fe, pr, covers, me.stage, s.FinishDuration, ev.bossfight, start.payload.room.players, selfIdx, roles); stageRoles = roles; roles = null; // el HUD es dueno de los roles
            // BossFightPlayRoomPresenter b__91_0 0x2C0E3B0: con assaultMode 0, efecto de tecla en cada registro de la CPU (cabeza y checkpoints).
            if (hud != null && hud.Mc != null) { var keys = RecoveredRivalKeys.Attach(pr, hud.Mc, false); s.CpuPoint = (n, q, check) => { keys(n.Action.key, false); if (hud != null) hud.HeadBeat(-1); }; }
        }

        // Jugadores hit_type 1: registros de GET battle/process/resource/v2 (V4_2 #224 -> Sim\process_resource_v2_bossfight.json), reproducidos a su ts_hit_offset.
        private void LoadRecords()
        {
            var room = start.payload.room.players; scores = new double[room.Length]; rec = new List<RecoveredRaidHit>[room.Length]; cursor = new int[room.Length];
            WbProcRes res = null; try { res = SongCatalog.Read<WbProcRes>(real ? procJson : System.IO.File.ReadAllText(SimPath("process_resource_v2_bossfight.json"))); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] registros: " + e.Message); }
            int n = 0;
            for (int i = 0; i < room.Length; i++)
            {
                WbProcWrap w; if (i == selfIdx || room[i] == null || string.IsNullOrEmpty(room[i].process_id) || res == null || res.processes == null || !res.processes.TryGetValue(room[i].process_id, out w) || w.process == null) continue;
                var l = rec[i] = RecoveredRaidRecords.Build(fe.PlayRoom.Session, w.process); n++;
                if (Debug.isDebugBuild) { double sc = 0; foreach (var h in l) sc = Math.Min(fullScore, Math.Max(0.0, sc + HitVs(h.q))); Debug.Log("[BBPC.BossBattle] registro " + i + " golpes=" + l.Count + " score final=" + RecoveredVsRound.I(sc)); }
            }
            Debug.Log("[BBPC.BossBattle] registros cargados: " + n);
        }

        private double HitVs(HitQuality q) { double one = (double)fullScore / comboTotal; switch (q) { case HitQuality.Perfect: return one; case HitQuality.Great: return one * 0.75; case HitQuality.Good: return one * 0.5; case HitQuality.Miss: return -one; default: return 0; } }

        private WorldBossRoles stageRoles;
        // StartSubscribeRoomState b__162_0 0x2C0E860: sala perdida en plena partida -> audio parado y dialogo de partida interrumpida.
        private bool interrupted;
        private void WatchSocket()
        {
            if (!real || interrupted || State != Stage.Playing || got1131 || ending || sock == null || !sock.ClosedByRemote) return;
            interrupted = true; Debug.LogWarning("[BBPC.BossBattle] WS de la partida perdido"); StopAllCoroutines(); DismissWaiting(); if (fe.PlayRoom != null && fe.PlayRoom.Audio != null) fe.PlayRoom.Audio.StopPlayback();
            var owner = bf; RecoveredOnlineAlert.ShowGameInterrupted(fe, () => { if (owner != null) owner.SocketLost(); else Abort("WS perdido"); });
        }

        private void Update()
        {
            WatchSocket();
            if (hud == null || State != Stage.Playing || fe.PlayRoom == null || fe.PlayRoom.Session == null) return;
            var s = fe.PlayRoom.Session; int done = 0; // BossScore = RivalScore (suma del reparto de los nodos CPU del jefe)
            foreach (var n in s.Notes) if (!n.Human && n.Complete) done += n.Hold ? 1 + n.Checkpoints.Length : 1;
            int bossScore = bossNodes > 0 ? (int)((float)fullScore * Math.Min(done, bossNodes) / bossNodes) : 0;
            for (int i = 0; rec != null && i < rec.Length; i++) { var l = rec[i]; if (l == null) continue; while (cursor[i] < l.Count && l[cursor[i]].t <= s.TimeMs) { var h = l[cursor[i]++]; scores[i] = Math.Min(fullScore, Math.Max(0.0, scores[i] + HitVs(h.q))); hud.PlayerHit(i, h); } }
            if (selfIdx >= 0) scores[selfIdx] = ownScore;
            var ints = new int[scores.Length]; for (int i = 0; i < ints.Length; i++) ints[i] = RecoveredVsRound.I(scores[i]);
            hud.SetTime(s.TimeMs); hud.Refresh(bossScore, ints);
        }

        // ---- fin: OUT 1130 + 1132 + process/report (sim: solo log) -> IN 1131 grabado -> ArenaTransition -> RoomEnd
        private void OnEnded(RecoveredStageResult r)
        {
            if (State != Stage.Playing || reporting) return; reporting = true; State = Stage.Ending;
            if (hud != null) { hud.Dispose(); hud = null; }
            StartCoroutine(Report(r));
        }

        private IEnumerator Report(RecoveredStageResult r)
        {
            double one = (double)fullScore / Math.Max(1, r.nodeCount); double score = ownScore; int own = RecoveredVsRound.I(score); int bid = start.payload.room.battle_id;
            ShowWaiting(); // BossFightPlayerResultManager.ReportResult (0x2C02FB4): ShowWaitingResultDialog("vs_online_waiting_battle_result") antes de StartReportResult; sin timeout (solo el boton cancel tras 10 s)
            if (real) { yield return ReportReal(r, score, own, bid); yield break; }
            if (Environment.GetEnvironmentVariable("BBPC_BOSS_SIM_HOLD") == "1") { Debug.Log("[BBPC.BossBattle] SIM HOLD: sin IN 1131 hasta cancelar"); while (waitDlg != null) yield return null; yield break; }
            Debug.Log("[BBPC.BossBattle] SIM OUT 1130 GameResultReport (no enviado) score=" + own + "/" + fullScore + " P/G/g/M=" + r.perfect + "/" + r.great + "/" + r.good + "/" + r.miss + " battle_id=" + bid);
            yield return new WaitForSecondsRealtime(0.36f); Debug.Log("[BBPC.BossBattle] SIM OUT 1132 {battle_id:" + bid + "} (no enviado)");
            Debug.Log("[BBPC.BossBattle] SIM POST battle/process/report (no enviado)");
            yield return new WaitForSecondsRealtime(1.0f);
            yield return ShowEnd(SimText(fe, "bossfight_1131_in.json"));
        }

        private static string Q(string v) { return v == null ? "null" : "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        private static string Slots(string[] ids, int n) { var sb = new System.Text.StringBuilder("["); for (int i = 0; i < n; i++) { if (i > 0) sb.Append(','); sb.Append(i < ids.Length ? Q(ids[i]) : "null"); } return sb.Append(']').ToString(); }
        private static long Nn(object o) { try { return Convert.ToInt64(o, System.Globalization.CultureInfo.InvariantCulture); } catch { return 0; } }
        private string SeasonRankJson(string key, bool full)
        {
            var se = fe.Services.Season; if (se == null || string.IsNullOrEmpty(se.raw)) return null;
            try
            {
                object rec; var d = RecoveredConfiguration.Parse(se.raw).Values; if (!d.TryGetValue("record", out rec)) return null; var rd = rec as Dictionary<string, object>; object ri; if (rd == null || !rd.TryGetValue(key, out ri)) return null; var rk = ri as Dictionary<string, object>; if (rk == null) return null;
                Func<string, long> g = k => { object v; return rk.TryGetValue(k, out v) ? Nn(v) : 0; };
                return "{\"rank\":" + g("rank") + ",\"level\":" + g("level") + ",\"star\":" + g("star") + ",\"bonus_point\":" + g("bonus_point") + (full ? ",\"rank_num\":" + g("rank_num") + ",\"update_ts\":" + g("update_ts") : "") + "}"; // V4_2 #2402: rank_info 4 campos, max_rank_info con rank_num y update_ts
            }
            catch { return null; }
        }

        // OUT 1130 GameResultReport (need_ack true; V4_2 #2402) -> IN 1 ack -> OUT 1132 {battle_id} (+ reenvio a ~3 s, #2406/#2430) -> IN 1131.
        private IEnumerator ReportReal(RecoveredStageResult r, double score, int own, int bid)
        {
            if (fe.PlayRoom != null && fe.PlayRoom.UsedBotplay) Debug.LogWarning("[BBPC.BossBattle] botplay activo: se reporta igualmente para no colgar la sala (resultado real del servidor)");
            var inv = System.Globalization.CultureInfo.InvariantCulture; var prof = fe.Services.Account.Profile;
            var su = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null;
            var bfs = new string[3]; if (su != null && su.battle_bfs != null) for (int i = 0; i < 3 && i < su.battle_bfs.Length; i++) bfs[i] = su.battle_bfs[i] != null && !string.IsNullOrEmpty(su.battle_bfs[i].rid) ? su.battle_bfs[i].rid : null;
            if (bfs[0] == null && bfs[1] == null && bfs[2] == null && su != null && su.bf != null && !string.IsNullOrEmpty(su.bf.rid)) bfs[0] = su.bf.rid;
            var efs = new string[2]; if (su != null && su.entry_effects != null) for (int i = 0; i < 2 && i < su.entry_effects.Length; i++) efs[i] = su.entry_effects[i] != null ? su.entry_effects[i].efid : null;
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"result\":{\"client_id\":\"").Append(Guid.NewGuid().ToString("D")).Append("\",\"sid\":").Append(Q(r.sid)).Append(",\"aid\":").Append(Q(r.aid)).Append(",\"progress\":").Append(Math.Min(100, r.progress))
              .Append(",\"score\":").Append(own).Append(",\"full_score\":").Append(fullScore).Append(",\"interrupt_score\":").Append(((float)score).ToString("0.###", inv))
              .Append(",\"perfect\":").Append(r.perfect).Append(",\"great\":").Append(r.great).Append(",\"good\":").Append(r.good).Append(",\"miss\":").Append(r.miss)
              .Append(",\"pass_note_count\":0,\"total_note_count\":0,\"total_combo_count\":0,\"play_type\":0,\"battle\":{\"result\":0,\"battle_bfs\":").Append(Slots(bfs, 3)).Append(",\"battle_exbf_level\":").Append(RecoveredExBf.BattleLevelsJson(fe.Account != null ? fe.Account.ServerRoles : null, bfs)).Append(",\"entry_effects\":").Append(Slots(efs, 2)).Append(",\"result_status\":0")
              .Append(",\"room\":{\"room_id\":").Append(Q(start.payload.room.id)).Append(",\"battle_id\":").Append(bid).Append(",\"duty\":").Append(me.boss_fight != null ? me.boss_fight.duty : 1).Append("},\"c_count\":0,\"arrow\":").Append(Q(string.IsNullOrEmpty(prof.arrow) ? "__DEFAULT__" : prof.arrow)).Append(",\"click_effect\":").Append(Q(string.IsNullOrEmpty(prof.click_effect) ? "__DEFAULT__" : prof.click_effect)).Append(",\"world_faction\":0")
              .Append(",\"season_id\":").Append(fe.Services.Season != null ? fe.Services.Season.season_id : 0);
            string rk = SeasonRankJson("rank_info", false), mrk = SeasonRankJson("max_rank_info", true); if (rk != null) sb.Append(",\"rank_info\":").Append(rk); if (mrk != null) sb.Append(",\"max_rank_info\":").Append(mrk);
            sb.Append("},\"back_run\":0,\"net_unstable\":0,\"c_count\":").Append(r.clickCount).Append("},\"battle_id\":").Append(bid).Append("}");
            Debug.Log("[BBPC.BossBattle] REAL OUT 1130 GameResultReport score=" + own + "/" + fullScore + " P/G/g/M=" + r.perfect + "/" + r.great + "/" + r.good + "/" + r.miss + " battle_id=" + bid + " body=" + sb.Length + " B");
            Debug.Log("[BBPC.BossBattle] REAL OUT 1130 body=" + sb); sock.Send(1130, sb.ToString(), true);
            float t0 = Time.realtimeSinceStartup; while (!got1130Ack && !got1131 && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            sock.Send(1132, "{\"battle_id\":" + bid + "}"); Debug.Log("[BBPC.BossBattle] REAL OUT 1132 (ack 1130=" + got1130Ack + ")");
            float t1 = Time.realtimeSinceStartup, tn = t1 + 3f; int resends = 0; // V4_2 #2406/#2430 y #3809/#3829: el mismo client_id se reenvia a 3,0 s; el 1131 llega ~0,4 s despues. Mas alla del primer reenvio no hay evidencia: se repite cada 3 s hasta el 1131 (tope 60 s).
            while (!got1131 && Time.realtimeSinceStartup - t1 < 60f && !sock.ClosedByRemote) { if (Time.realtimeSinceStartup >= tn) { tn += 3f; resends++; sock.Send(1132, "{\"battle_id\":" + bid + "}"); Debug.Log("[BBPC.BossBattle] REAL OUT 1132 (reenvio " + resends + ")"); } yield return null; }
            // sin tope de 60 s: el original no tiene timeout (RefreshButton a los 10 s deja salir al jugador, ver ShowWaiting)
            while (!got1131 && !sock.ClosedByRemote && !aborted) { if (Time.realtimeSinceStartup >= tn) { tn += 3f; resends++; sock.Send(1132, "{\"battle_id\":" + bid + "}"); } yield return null; }
            if (aborted) yield break;
            if (!got1131) { Abort("WS cerrado esperando 1131"); yield break; }
            yield return ShowEnd(json1131);
        }

        private GameObject waitDlg;
        private void ShowWaiting() { DismissWaiting(); waitDlg = RecoveredWaitForResultDialog.Show(fe, fe.transform, RecoveredLocalization.Text("vs_online_waiting_battle_result", "Waiting for the battle result..."), () => { Debug.Log("[BBPC.BossBattle] play_end_wait_cancel: el jugador sale de la espera"); waitDlg = null; if (real) Abort("play_end_wait_cancel"); else { if (fe.PlayRoom != null && fe.PlayRoom.State != RecoveredPlayState.Closed && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu(); End(); } }); }
        private void DismissWaiting() { if (waitDlg != null) { Destroy(waitDlg); waitDlg = null; } }

        private IEnumerator ShowEnd(string json)
        {
            DismissWaiting();
            if (roomEnd != null || ending) yield break; ending = true; reporting = false; if (hud != null) { hud.Dispose(); hud = null; }
            WbEndMsg m = null; try { m = SongCatalog.Read<WbEndMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] 1131 ilegible: " + e.Message); }
            if (m == null || m.payload == null || m.payload.event_detail == null) { Debug.LogWarning("[BBPC.BossBattle] 1131 sin event_detail"); if (real) Abort("1131 sin event_detail"); else End(); yield break; }
            var end = m.payload.event_detail;
            if (real) SendLoc(4); // V4_2 #2440: OUT 1000 game_location 4 tras el IN 1131 (el POST battle/process/report #2441 NO se envia: ver informe)
            Debug.Log("[BBPC.BossBattle] " + (real ? "REAL" : "SIM") + " IN 1131 scores=" + (end.scores != null ? end.scores.Length : 0) + " rewards=" + (end.rewards != null ? end.rewards.Length : 0) + " result=" + end.result + " + SIM OUT 1000 game_location 4 (no enviado)");
            var ev = start.payload.event_detail; var conds = ev.bossfight != null ? ev.bossfight.win_conditions : null; var boss = ev.bossfight != null ? ev.bossfight.boss : null;
            RecoveredArenaTransition.Play(fe, fe.transform, () => { roomEnd = BossFightRoomEnd.Show(fe, start.payload.room.players, me, me.stage, boss, conds, end, FinishEnd); }, () => { if (roomEnd != null) roomEnd.PlayEffect(); });
        }

        // OK -> GoToNextGame: ArenaTransition -> OUT 1180 {battle_id} (need_ack) -> IN 1180 (sala de espera, battle_id+1) -> Prepare (los 3 jugadores otra vez).
        private void FinishEnd()
        {
            if (roomEnd != null) { roomEnd.Dispose(); roomEnd = null; }
            if (fe.PlayRoom != null && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu();
            if (real) { int rb = start.payload.room.battle_id; var ow = bf; End(); if (ow != null) ow.RealNext(rb); return; }
            int bid = start.payload.room.battle_id; Debug.Log("[BBPC.BossBattle] SIM OUT 1180 {battle_id:" + bid + "} (no enviado)");
            string j = SimText(fe, "bossfight_1180_in.json"); RecoveredBossFight.WsMsg w = null; try { w = SongCatalog.Read<RecoveredBossFight.WsMsg>(j); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] 1180: " + e.Message); }
            var owner = bf; End();
            if (owner != null) owner.ReturnFromBattle(w != null && w.payload != null && w.payload.room != null ? w.payload.room : null);
        }

        private void OnPlayState(RecoveredPlayState st) { if (st == RecoveredPlayState.Closed && State != Stage.Done) { if (real && !ending) Abort("el jugador cerro la partida"); else End(); } }

        public void End()
        {
            DismissWaiting();
            if (State == Stage.Done) return; State = Stage.Done; RecoveredStageContent.RoomBattleStage = false;
            if (hud != null) { hud.Dispose(); hud = null; }
            if (roles != null) { roles.Dispose(); roles = null; }
            if (roomEnd != null) { roomEnd.Dispose(); roomEnd = null; }
            if (helper != null) { helper.Dispose(); helper = null; }
            if (bf != null) bf.CloseLoading();
            if (fe != null && fe.PlayRoom != null) { fe.PlayRoom.StateChanged -= OnPlayState; fe.PlayRoom.SetVsMode(false); }
            if (Current == this) Current = null; Destroy(gameObject);
        }
    }

    // BossFightPlayRoom (level15 MainCanvas, pack b055f16d): PlayerScoreInfo (3 celdas: PlayerScoreCell.RefreshName(nombre o "YOU") + RefreshScore), BossFightLifeBar (RecoveredBossFightLifeBar.UpdateLifeBar, Ghidra _global/BossFightLifeBar),
    // TimeBar, ConditionText. Roles en escena: WorldBossRoles(bossFight=true) sobre PlayerNameRoleComponent de level15. NO portado: BossFightEmoticonPresenters, CoinUI, animaciones de cabezas (Animator Play/Play_Reverse) y la animacion de PromoteKill.
    public sealed class BossFightHud : MonoBehaviour
    {
        public Transform Mc { get { return mc; } }
        private WorldBossRoles roles; private RecoveredUiTree tree; private Transform mc; private Slider life, timeBar; private Text timeText; private float durationMs, curTime;
        private int selfIdx = -1, refScore, halfRef, totalScore, winType; private float coefficient; private readonly List<Text> nameTexts = new List<Text>(), scoreTexts = new List<Text>();
        private string[] names; private RecoveredRaidHeads heads; private readonly float[] headX = { 35f, 70f, 105f }; // firstPos / secondPos / thirdPos del .ctor 0x2B077BC

        private Transform P(string path) { if (mc == null) return null; var t = mc; foreach (var s in path.Split('/')) { t = t.Find(s); if (t == null) return null; } return t; }
        private T C<T>(string path) where T : Component { var t = P(path); return t != null ? t.GetComponent<T>() : null; }

        public static BossFightHud Create(RecoveredFrontend fe, RecoveredPlayRoom pr, RecoveredCoverCache covers, SongMetadata stage, float durationMs, BfInfo info, WbPlayer[] room, int selfIdx, WorldBossRoles roles = null)
        {
            var h = pr.gameObject.AddComponent<BossFightHud>(); h.roles = roles;
            try { h.Build(fe, pr, covers, stage, durationMs, info, room, selfIdx); } catch (Exception e) { Debug.LogWarning("[BBPC.BossHud] " + e); }
            return h;
        }

        private void Build(RecoveredFrontend fe, RecoveredPlayRoom pr, RecoveredCoverCache covers, SongMetadata stage, float dur, BfInfo info, WbPlayer[] room, int self)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredBossFightBattle.HudPack }); if (pack == null) { Debug.LogWarning("[BBPC.BossHud] " + RecoveredUiPacks.LastError); return; }
            tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], pr.transform, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find("MainCanvas"); mc = cgo.transform; cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 200;
            var r = (RectTransform)mc; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
            foreach (var n in new[] { "VSTouchEffect", "UI/LagPanel", "UI/TipsMask", "UI/CoinUI", "UI/Stage/HItResult", "UI/Stage/VSNetGroup", "UI/Stage/ScoreGroup", "Notes", "RoomDecors",
                "Keys/KeysContainer/KeyBoard1", "Keys/KeysContainer/KeyBoard2", "Keys/KeysContainer/KeyBoard3", "Keys/KeysContainer/KeyBoard4", "Keys/KeysContainer/Drum1", "Keys/KeysContainer/Drum2", "Keys/KeysContainer/Drum3", "Keys/KeysContainer/Drum4" })
            { var t = P(n); if (t != null) t.gameObject.SetActive(false); }
            durationMs = dur; selfIdx = self; names = new string[room.Length];
            // BossFightLifeBar.Init: coeficiente = valor / (tipo 1: total; otros: total*3), total = VSScoreHelper.GetTotalScore (dificultad*1000); SetDifficulty: ref = dif*250, half = ref>>1
            totalScore = stage.CurrentDifficulty * 1000; refScore = stage.CurrentDifficulty * 250; halfRef = refScore >> 1;
            var conds = info != null ? info.win_conditions : null; var c0 = conds != null && conds.Length > 0 ? conds[0] : null;
            winType = c0 != null ? c0.type : 0; coefficient = c0 == null ? 0f : (winType == 2 || winType != 1 ? (float)c0.value / totalScore / 3f : (float)c0.value / totalScore);
            string[] cp = { "UI/Stage/ConditionTextBg/ConditionText", "UI/Stage/ConditionTextBg2/ConditionText2" };
            for (int i = 0; i < 2; i++)
            {
                var t = P(cp[i]); bool has = conds != null && i < conds.Length && conds[i] != null; if (t != null && t.parent != null) t.parent.gameObject.SetActive(has);
                if (has && t != null && t.TryGetComponent<Text>(out var tx)) tx.text = RecoveredLocalization.Text("win_condition_type_" + conds[i].type, "").Replace("_$$_", conds[i].value.ToString());
            }
            life = C<Slider>("UI/Stage/BossFightLifeBar/Slider"); if (life != null) { life.maxValue = 1; life.value = 0.5f; }
            timeBar = C<Slider>("UI/Stage/TimeBar/ProgressBar"); timeText = C<Text>("UI/Stage/TimeBar/TimeText"); if (timeBar != null) timeBar.value = 0; if (timeText != null) timeText.text = "00:00";
            for (int i = 0; i < room.Length; i++) names[i] = room[i] != null && room[i].player != null && room[i].player.user != null ? room[i].player.user.screen_name : "";
            for (int i = 0; i < 3; i++)
            {
                var cell = P("UI/Stage/PlayerScoreInfo/PlayerScoreCell" + (i + 1)); if (cell == null) { nameTexts.Add(null); scoreTexts.Add(null); continue; }
                cell.gameObject.SetActive(i < room.Length); var nt = cell.Find("Parents/NameText"); var st = cell.Find("Parents/ScoreText");
                nameTexts.Add(nt != null ? nt.GetComponent<Text>() : null); scoreTexts.Add(st != null ? st.GetComponent<Text>() : null); if (st != null) st.GetComponent<Text>().text = "0";
            }
            foreach (var n in new[] { "UI/Stage/PlayerScoreInfo/PlayerScoreCellBoss", "UI/Stage/PlayerScoreInfo/PlayerScoreCellGod" }) { var t = P(n); if (t != null) t.gameObject.SetActive(false); }
            // cabezas del slider: BossHeadIcon = progress_icon del stage (jefe), BFHeadIcon1..3 = head_icon del BF de cada jugador (SetLeftHeadIcon/SetRightHeadIcon). Asignacion verificada (Ghidra BossFightLifeBar.RefreshData): Pos i (Left/Middle/Right = indice en la sala) -> Ranking First/Second/Third -> BFImage1/2/3.
            var handle = P("UI/Stage/BossFightLifeBar/Slider/Handle Slide Area/Handle"); var god = P("UI/Stage/BossFightLifeBar/Slider/Handle Slide Area/Handle/GodHeadIcon"); if (god != null) god.gameObject.SetActive(false);
            heads = new RecoveredRaidHeads(fe, handle, 1, room, self, stage, 3, 4);
            if (roles != null) roles.RoleChanged = heads.SetRole;
            if (roles != null) roles.AttachHud(mc, new[] { RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:1_71"), RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:2_58"), RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:3_65") }); // PlayerNameRoleComponent.Init: contenedores + NameRankInfo1..3
            { var rr = roles; var pres = P("UI/BossFightEmoticonPresenters"); if (pres != null && rr != null) RecoveredBattleEmoji.Attach(fe, pres, x => rr.InfoOf(x), self >= 0 && self < room.Length && room[self] != null && room[self].player != null && room[self].player.user != null ? room[self].player.user.auid : fe.Services.Identity.Auid, 8, "BBPC.BossHud"); } // BossFightEmoticonPresenters; play_mode 8 como el WS-OUT real de BossFightWebSocket (LOG_NET_udp_V4:2669)
            Debug.Log("[BBPC.BossHud] HUD montado dificultad=" + stage.CurrentDifficulty + " total=" + totalScore + " tipo=" + winType + " coef=" + coefficient + " ref=" + refScore + " duracion=" + dur + " ms");
            RecoveredHitTips.Attach(pr, mc);
        }

        public void PlayerHit(int player, RecoveredRaidHit h) { if (roles != null) roles.Hit(player, h); if (h.q != HitQuality.Miss) HeadBeat(player); }
        public void HeadBeat(int player) { if (heads == null) return; if (player < 0) heads.BeatBoss(); else heads.Beat(player); } // b__91_0 0x2C0E3B0: UpdateLife en cada golpe valido propio y en cada registro del jefe

        // UpdateLifeBar: entradas (nombre, puntuacion) de los 3 jugadores; riverRaw = bossScore (tipo 1) o bossScore*3; TypeA fija el slider y las posiciones de los iconos (RefreshLife).
        public void Refresh(int bossScore, int[] sc)
        {
            var order = new List<int>(); for (int i = 0; i < sc.Length; i++) order.Add(i);
            order.Sort((a, b) => sc[b] != sc[a] ? sc[b].CompareTo(sc[a]) : (a == selfIdx ? -1 : b == selfIdx ? 1 : b.CompareTo(a))); // celdas 1..3 por puntuacion (empate: propio primero)
            for (int k = 0; k < order.Count && k < nameTexts.Count; k++)
            {
                int pi = order[k]; if (nameTexts[k] != null) { nameTexts[k].text = pi == selfIdx ? "YOU" : names[pi]; nameTexts[k].color = pi == selfIdx ? new Color(0f, 1f, 0f, 1f) : Color.white; } // PlayerScoreCell.RefreshName(name, self): "YOU" en Color(0,1,0,1), resto Color(1,1,1,1) (Ghidra 0x2C30AE8)
                if (scoreTexts[k] != null) scoreTexts[k].text = sc[pi].ToString();
            }
            if (roles != null) roles.RefreshScore(sc);
            if (life == null) return;
            var entries = new List<KeyValuePair<string, int>>(); for (int i = 0; i < sc.Length; i++) entries.Add(new KeyValuePair<string, int>(names[i].Length > 0 ? names[i] : "p" + i, sc[i]));
            var res = RecoveredBossFightLifeBar.UpdateLifeBar(0, winType, coefficient, refScore, halfRef, bossScore, null, entries, false);
            life.maxValue = res.max; life.value = res.value;
            headX[1] = res.secondX ?? headX[1]; headX[2] = res.thirdX ?? headX[2]; if (heads != null) heads.Place(order, headX);
        }

        public void SetTime(float ms)
        {
            if (ms < curTime || timeBar == null) return; curTime = ms; if (durationMs <= 0) return; timeBar.value = Mathf.Clamp01(ms / durationMs);
            var left = TimeSpan.FromMilliseconds(Math.Max(0, durationMs - ms)); if (timeText != null) timeText.text = left.Hours < 1 ? left.ToString(@"mm\:ss") : left.ToString(@"hh\:mm\:ss");
        }

        public void Dispose() { if (roles != null) { roles.Dispose(); roles = null; } if (tree != null && tree.Root != null) Destroy(tree.Root); Destroy(this); }
    }
}
