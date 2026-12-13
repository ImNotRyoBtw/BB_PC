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
    public sealed class BfEvent { public BfInfo bossfight; public RecoveredBattleUdpServer udp_server; public RecoveredBattlePing ping_config; public long start_ts; }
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
        private List<KeyValuePair<int, float>>[] rec; private int[] cursor; private double[] scores; private double ownScore; private int comboTotal = 1, fullScore = 5000, bossNodes; private bool reporting, ending;
        private float loadStarted; private int[] prog = new int[3]; private int battleId;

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

        private static BfMsg Parse(string json) { try { return SongCatalog.Read<BfMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] json ilegible: " + e.Message); return null; } }
        private long ServerNow() { var s = fe.Services != null ? fe.Services.CurrentServerTimestamp : null; return s.HasValue ? s.Value : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }

        private IEnumerator SimFlow()
        {
            float hold = 1.5f; if (Debug.isDebugBuild) float.TryParse(Environment.GetEnvironmentVariable("BBPC_BOSS_SIM_MATCH"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hold); if (hold < 0.1f) hold = 1.5f; // Dev: BBPC_BOSS_SIM_MATCH=<s> alarga la busqueda simulada (capturas)
            yield return new WaitForSecondsRealtime(hold);
            start = Parse(SimText(fe, "bossfight_1040_in.json"));
            if (start == null || start.payload == null || start.payload.room == null || start.payload.room.players == null || start.payload.event_detail == null) { Debug.LogWarning("[BBPC.BossBattle] 1040 sin room/event_detail"); End(); yield break; }
            string self = fe.Services.Identity.Auid; var pl = start.payload.room.players;
            for (int i = 0; i < pl.Length; i++) if (pl[i] != null && pl[i].boss_fight != null && pl[i].boss_fight.hit_type == 2) { me = pl[i]; selfIdx = i; } // hit_type 2 = jugador local, 1 = registro (BossFightManager.GetSelfPlayer)
            if (me == null || me.stage == null) { Debug.LogWarning("[BBPC.BossBattle] 1040 sin jugador propio (hit_type 2) con stage"); End(); yield break; }
            { var gc = me.stage.game_config; if (gc != null && gc.vs_asset != null && !string.IsNullOrEmpty(gc.vs_asset.url)) gc.asset = gc.vs_asset; } // GameConfigure.get_CurrentAsset
            Debug.Log("[BBPC.BossBattle] SIM IN 1040 sala=" + start.payload.room.id + " battle_id=" + start.payload.room.battle_id + " jugadores=" + pl.Length + " self#" + selfIdx + " stage=" + me.stage.sid + "/" + me.stage.aid + " dif=" + me.stage.CurrentDifficulty
              + " boss=" + (start.payload.event_detail.bossfight != null && start.payload.event_detail.bossfight.boss != null ? start.payload.event_detail.bossfight.boss.title : "?") + " auid=" + self);
            Debug.Log("[BBPC.BossBattle] SIM OUT 1000 game_location 2 (no enviado)");
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            helper = RecoveredVsLoading.Helper(fe, transform, me.stage, 300);
            roles = WorldBossRoles.Begin(fe, pl, me, true); // BossFightManager._LoadPlayerRoleAssets: rol de cada jugador mientras carga la cancion
            State = Stage.Loading; loadStarted = Time.realtimeSinceStartup;
            try { ShowLoadingUi(); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] loading UI: " + e); }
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
            if (rk != null) { RecoveredNameBox.ApplyRank(rank, rk.rank, rk.level, rk.rank_num); if (eff != null && rk.rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(eff, rk.rank); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] RankEffect: " + e.Message); } } }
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
                if (Time.realtimeSinceStartup - t0 > 3f && (fe.Phase == FrontendPhase.MainRoom || fe.Phase == FrontendPhase.Splash)) { Debug.LogWarning("[BBPC.BossBattle] la carga fallo: " + fe.TutorialPreparationError); End(); yield break; }
                if (Time.realtimeSinceStartup - t0 > 240f) { Debug.LogWarning("[BBPC.BossBattle] carga > 240 s: aborto"); End(); yield break; }
                float t = Time.realtimeSinceStartup - loadStarted; int curve = 0; for (int k = 0; k < CurveT.Length; k++) if (CurveT[k] <= t) curve = CurveP[k];
                int real = prepared ? 100 : Math.Min(95, (int)(fe.LoadingProgress * 100f)); int own = Math.Min(curve, real);
                if (prepared && own >= 100) break;
                HideYou();
                if (bf != null && bf.MatchTree30 != null) { SetProgress(1, own); SetOthers(own); if (fe.Loading != null && fe.Loading.Root.activeSelf) fe.Loading.Root.SetActive(false); }
                while (sent < CurveP.Length && CurveP[sent] <= own && CurveP[sent] < 100) { Debug.Log("[BBPC.BossBattle] SIM OUT 1041 loading_progress " + CurveP[sent] + " (no enviado)"); sent++; }
                yield return null;
            }
            AttachSession(); State = Stage.Ready;
            SetProgress(1, 100); SetOthers(100); if (fe.Loading != null) fe.Loading.Root.SetActive(false);
            Debug.Log("[BBPC.BossBattle] SIM OUT 1041 loading_progress 100 (no enviado); cargado en " + (int)((Time.realtimeSinceStartup - loadStarted) * 1000) + " ms");
            yield return new WaitForSecondsRealtime(0.8f);
            var m = Parse(SimText(fe, "bossfight_1042_in.json")); long startTs = ServerNow() + 3000; // el log trae start_ts del servidor original (+3 s sobre el ts del mensaje): en sim se reancla a la hora actual
            Debug.Log("[BBPC.BossBattle] SIM IN 1042 GameWillStart (log: start_ts=" + (m != null && m.payload != null && m.payload.event_detail != null ? m.payload.event_detail.start_ts.ToString() : "?") + "; sim +3000 ms) + SIM OUT 1000 game_location 3 (no enviado)");
            yield return RunMatch(startTs);
        }

        // En BossFight el progreso de los otros 2 llega por IN 1041 de la sala; el log V4_2 solo trae el eco propio (los registros de los otros 2 se bajan por HTTP): en sim siguen el progreso propio.
        private void SetOthers(int own) { for (int i = 0; i < start.payload.room.players.Length; i++) if (i != selfIdx) SetProgress(CellOf(i), own); }

        private IEnumerator RunMatch(long startTs)
        {
            State = Stage.Playing; while (ServerNow() < startTs) yield return null;
            if (bf != null) bf.CloseLoading();
            fe.PlayRoom.StartPreparedPlaybackVs(ServerNow, startTs);
            Debug.Log("[BBPC.BossBattle] partida iniciada");
            // Solo Dev (pruebas): BBPC_BOSS_SIM_SKIP=<s> corta la cancion tras <s> segundos con un resultado sintetico (las capturas no esperan 213 s).
            float skip; if (Debug.isDebugBuild && float.TryParse(Environment.GetEnvironmentVariable("BBPC_BOSS_SIM_SKIP"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out skip) && skip > 0)
            { yield return new WaitForSecondsRealtime(skip); OnEnded(new RecoveredStageResult { perfect = 1262, great = 4, good = 3, miss = 1, nodeCount = comboTotal, progress = 100 }); }
        }

        private void AttachSession()
        {
            var pr = fe.PlayRoom; var s = pr.Session;
            comboTotal = Math.Max(1, s.Summary().nodeCount); fullScore = me.stage.CurrentDifficulty * 1000; ownScore = 0; // VSScoreHelper.GetTotalScore = dificultad*1000
            foreach (var n in s.Notes) if (!n.Human) bossNodes += n.Hold ? 1 + n.Checkpoints.Length : 1;
            var prevJ = s.Judged; s.Judged = (n, q) => { if (prevJ != null) prevJ(n, q); if (n.Human) ownScore += HitVs(q); };
            LoadRecords(); pr.StateChanged += OnPlayState; pr.SetVsMode(true); pr.Session.NoDeath = true; // modos online: sin muerte/Revive (Revive solo en GameStageController, freeplay; Ghidra NMNH/Game/PlayRoom/GameStageController.c)
            var prevE = s.Ended; s.Ended = r => { if (prevE != null) prevE(r); OnEnded(r); };
            var ev = start.payload.event_detail;
            hud = BossFightHud.Create(fe, pr, covers, me.stage, s.FinishDuration, ev.bossfight, start.payload.room.players, selfIdx, roles); roles = null; // el HUD es dueno de los roles
        }

        // Jugadores hit_type 1: registros de GET battle/process/resource/v2 (V4_2 #224 -> Sim\process_resource_v2_bossfight.json), reproducidos a su ts_hit_offset.
        private void LoadRecords()
        {
            var room = start.payload.room.players; scores = new double[room.Length]; rec = new List<KeyValuePair<int, float>>[room.Length]; cursor = new int[room.Length];
            WbProcRes res = null; try { res = SongCatalog.Read<WbProcRes>(System.IO.File.ReadAllText(SimPath("process_resource_v2_bossfight.json"))); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] registros: " + e.Message); }
            double one = (double)fullScore / comboTotal; int n = 0;
            for (int i = 0; i < room.Length; i++)
            {
                WbProcWrap w; if (i == selfIdx || room[i] == null || string.IsNullOrEmpty(room[i].process_id) || res == null || res.processes == null || !res.processes.TryGetValue(room[i].process_id, out w) || w.process == null) continue;
                var l = new List<KeyValuePair<int, float>>();
                if (w.process.actions != null) foreach (var a in w.process.actions) l.Add(new KeyValuePair<int, float>(a.ts_hit_offset, (float)HitVs((HitQuality)a.hit_result)));
                if (w.process.miss_events != null) foreach (var m in w.process.miss_events) l.Add(new KeyValuePair<int, float>(m.ts, (float)-one));
                l.Sort((x, y) => x.Key.CompareTo(y.Key)); rec[i] = l; n++;
            }
            Debug.Log("[BBPC.BossBattle] registros cargados: " + n);
        }

        private double HitVs(HitQuality q) { double one = (double)fullScore / comboTotal; switch (q) { case HitQuality.Perfect: return one; case HitQuality.Great: return one * 0.75; case HitQuality.Good: return one * 0.5; case HitQuality.Miss: return -one; default: return 0; } }

        private void Update()
        {
            if (hud == null || State != Stage.Playing || fe.PlayRoom == null || fe.PlayRoom.Session == null) return;
            var s = fe.PlayRoom.Session; int done = 0; // BossScore = RivalScore (suma del reparto de los nodos CPU del jefe)
            foreach (var n in s.Notes) if (!n.Human && n.Complete) done += n.Hold ? 1 + n.Checkpoints.Length : 1;
            int bossScore = bossNodes > 0 ? (int)((float)fullScore * Math.Min(done, bossNodes) / bossNodes) : 0;
            for (int i = 0; rec != null && i < rec.Length; i++) { var l = rec[i]; if (l == null) continue; while (cursor[i] < l.Count && l[cursor[i]].Key <= s.TimeMs) scores[i] += l[cursor[i]++].Value; }
            if (selfIdx >= 0) scores[selfIdx] = ownScore;
            var ints = new int[scores.Length]; for (int i = 0; i < ints.Length; i++) ints[i] = (int)Math.Round(scores[i]);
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
            double one = (double)fullScore / Math.Max(1, r.nodeCount); double score = one * (r.perfect + 0.75 * r.great + 0.5 * r.good - r.miss); int own = (int)Math.Round(score); int bid = start.payload.room.battle_id;
            Debug.Log("[BBPC.BossBattle] SIM OUT 1130 GameResultReport (no enviado) score=" + own + "/" + fullScore + " P/G/g/M=" + r.perfect + "/" + r.great + "/" + r.good + "/" + r.miss + " battle_id=" + bid);
            yield return new WaitForSecondsRealtime(0.36f); Debug.Log("[BBPC.BossBattle] SIM OUT 1132 {battle_id:" + bid + "} (no enviado)");
            Debug.Log("[BBPC.BossBattle] SIM POST battle/process/report (no enviado)");
            yield return new WaitForSecondsRealtime(1.0f);
            yield return ShowEnd(SimText(fe, "bossfight_1131_in.json"));
        }

        private IEnumerator ShowEnd(string json)
        {
            if (roomEnd != null || ending) yield break; ending = true; reporting = false; if (hud != null) { hud.Dispose(); hud = null; }
            WbEndMsg m = null; try { m = SongCatalog.Read<WbEndMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] 1131 ilegible: " + e.Message); }
            if (m == null || m.payload == null || m.payload.event_detail == null) { Debug.LogWarning("[BBPC.BossBattle] 1131 sin event_detail"); End(); yield break; }
            var end = m.payload.event_detail;
            Debug.Log("[BBPC.BossBattle] SIM IN 1131 scores=" + (end.scores != null ? end.scores.Length : 0) + " rewards=" + (end.rewards != null ? end.rewards.Length : 0) + " result=" + end.result + " + SIM OUT 1000 game_location 4 (no enviado)");
            var ev = start.payload.event_detail; var conds = ev.bossfight != null ? ev.bossfight.win_conditions : null; var boss = ev.bossfight != null ? ev.bossfight.boss : null;
            RecoveredArenaTransition.Play(fe, fe.transform, () => { roomEnd = BossFightRoomEnd.Show(fe, start.payload.room.players, me, me.stage, boss, conds, end, FinishEnd); }, () => { if (roomEnd != null) roomEnd.PlayEffect(); });
        }

        // OK -> GoToNextGame: ArenaTransition -> OUT 1180 {battle_id} (need_ack) -> IN 1180 (sala de espera, battle_id+1) -> Prepare (los 3 jugadores otra vez).
        private void FinishEnd()
        {
            if (roomEnd != null) { roomEnd.Dispose(); roomEnd = null; }
            if (fe.PlayRoom != null && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu();
            int bid = start.payload.room.battle_id; Debug.Log("[BBPC.BossBattle] SIM OUT 1180 {battle_id:" + bid + "} (no enviado)");
            string j = SimText(fe, "bossfight_1180_in.json"); RecoveredBossFight.WsMsg w = null; try { w = SongCatalog.Read<RecoveredBossFight.WsMsg>(j); } catch (Exception e) { Debug.LogWarning("[BBPC.BossBattle] 1180: " + e.Message); }
            var owner = bf; End();
            if (owner != null) owner.ReturnFromBattle(w != null && w.payload != null && w.payload.room != null ? w.payload.room : null);
        }

        private void OnPlayState(RecoveredPlayState st) { if (st == RecoveredPlayState.Closed && State != Stage.Done) End(); }

        public void End()
        {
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
        private WorldBossRoles roles; private RecoveredUiTree tree; private Transform mc; private Slider life, timeBar; private Text timeText; private float durationMs, curTime;
        private int selfIdx = -1, refScore, halfRef, totalScore, winType; private float coefficient; private readonly List<Text> nameTexts = new List<Text>(), scoreTexts = new List<Text>();
        private string[] names; private RectTransform[] heads = new RectTransform[3]; private RectTransform bossHead;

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
            var bh = P("UI/Stage/BossFightLifeBar/Slider/Handle Slide Area/Handle/BossHeadIcon"); if (bh != null) { bossHead = bh as RectTransform; BindHead(bh, covers, stage.progress_icon != null ? stage.progress_icon.light : null); }
            for (int i = 0; i < 3; i++)
            {
                var h = P("UI/Stage/BossFightLifeBar/Slider/Handle Slide Area/Handle/BFHeadIcon" + (i + 1)); if (h == null) continue; heads[i] = h as RectTransform;
                bool has = i < room.Length && room[i] != null && room[i].player != null && room[i].player.user != null; h.gameObject.SetActive(has);
                if (has) { var u = room[i].player.user; var role = u.battle_bfs != null && u.battle_bfs.Length > 0 && u.battle_bfs[0] != null ? u.battle_bfs[0] : u.bf; BindHead(h, covers, role != null ? role.head_icon : null); }
            }
            if (roles != null) roles.AttachHud(mc, new[] { RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:1_71"), RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:2_58"), RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:3_65") }); // PlayerNameRoleComponent.Init: contenedores + NameRankInfo1..3
            { var rr = roles; var pres = P("UI/BossFightEmoticonPresenters"); if (pres != null && rr != null) RecoveredBattleEmoji.Attach(fe, pres, x => rr.InfoOf(x), self >= 0 && self < room.Length && room[self] != null && room[self].player != null && room[self].player.user != null ? room[self].player.user.auid : fe.Services.Identity.Auid, 8, "BBPC.BossHud"); } // BossFightEmoticonPresenters; play_mode 8 como el WS-OUT real de BossFightWebSocket (LOG_NET_udp_V4:2669)
            Debug.Log("[BBPC.BossHud] HUD montado dificultad=" + stage.CurrentDifficulty + " total=" + totalScore + " tipo=" + winType + " coef=" + coefficient + " ref=" + refScore + " duracion=" + dur + " ms");
        }

        private static void BindHead(Transform t, RecoveredCoverCache covers, SongImage img)
        {
            if (t == null) return; if (img == null || !t.TryGetComponent<RawImage>(out var raw)) { t.gameObject.SetActive(false); return; }
            var b = t.GetComponent<RecoveredCoverBinding>() ?? t.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, img, raw, null, true);
        }

        // UpdateLifeBar: entradas (nombre, puntuacion) de los 3 jugadores; riverRaw = bossScore (tipo 1) o bossScore*3; TypeA fija el slider y las posiciones de los iconos (RefreshLife).
        public void Refresh(int bossScore, int[] sc)
        {
            var order = new List<int>(); for (int i = 0; i < sc.Length; i++) order.Add(i);
            order.Sort((a, b) => sc[b] != sc[a] ? sc[b].CompareTo(sc[a]) : (a == selfIdx ? -1 : b == selfIdx ? 1 : b.CompareTo(a))); // celdas 1..3 por puntuacion (empate: propio primero)
            for (int k = 0; k < order.Count && k < nameTexts.Count; k++)
            {
                int pi = order[k]; if (nameTexts[k] != null) nameTexts[k].text = pi == selfIdx ? "YOU" : names[pi]; // PlayerScoreCell.RefreshName(name, self) -> "YOU"
                if (scoreTexts[k] != null) scoreTexts[k].text = sc[pi].ToString();
            }
            if (roles != null) roles.RefreshScore(sc);
            if (life == null) return;
            var entries = new List<KeyValuePair<string, int>>(); for (int i = 0; i < sc.Length; i++) entries.Add(new KeyValuePair<string, int>(names[i].Length > 0 ? names[i] : "p" + i, sc[i]));
            var res = RecoveredBossFightLifeBar.UpdateLifeBar(0, winType, coefficient, refScore, halfRef, bossScore, null, entries, false);
            life.maxValue = res.max; life.value = res.value;
            if (heads[0] != null) SetX(heads[0], 35f); if (heads[1] != null && res.secondX.HasValue) SetX(heads[1], res.secondX.Value); if (heads[2] != null && res.thirdX.HasValue) SetX(heads[2], res.thirdX.Value);
        }

        private static void SetX(RectTransform r, float x) { var p = r.anchoredPosition; r.anchoredPosition = new Vector2(x, p.y); }

        public void SetTime(float ms)
        {
            if (ms < curTime || timeBar == null) return; curTime = ms; if (durationMs <= 0) return; timeBar.value = Mathf.Clamp01(ms / durationMs);
            var left = TimeSpan.FromMilliseconds(Math.Max(0, durationMs - ms)); if (timeText != null) timeText.text = left.Hours < 1 ? left.ToString(@"mm\:ss") : left.ToString(@"hh\:mm\:ss");
        }

        public void Dispose() { if (roles != null) { roles.Dispose(); roles = null; } if (tree != null && tree.Root != null) Destroy(tree.Root); Destroy(this); }
    }
}
