using System;
using System.Collections;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;
using UnityEngine.UI;
using TvRoom = BBPC.UnityRuntime.RecoveredTeamVsMatch.TvRoom;
using TvPlayer = BBPC.UnityRuntime.RecoveredTeamVsMatch.TvPlayer;

namespace BBPC.UnityRuntime
{
    public sealed class TvAct { public int ts, key, ts_hit_offset, ts_hit_end, hit_result, hit_check_count; }
    public sealed class TvMiss { public int ts; }
    public sealed class TvComboEv { public int ts, combo; }
    public sealed class TvProc { public int role; public TvAct[] actions; public TvMiss[] miss_events; public TvComboEv[] combo_events; public WbEmoSend[] emoticon_send_actions; public Dictionary<string, WbEmoInfo> emoticon_info; }
    public sealed class TvProcWrap { public TvProc process; }
    public sealed class TvProcRes { public Dictionary<string, TvProcWrap> processes; }

    // Partida 3v3 SIMULADA (dry-run), tras IN 1042 de la sala simulada (ver RecoveredTeamVsMatch). Secuencia real (LOG_NET_udp_V4_2):
    //   IN 1040 (#2796) -> OUT 1041 loading_progress (propio; eco IN) + GET battle/process/resource/v2 (#2816-#2835: registros de los 5 rivales; 3 reales hit_type 1 con hit_result + combo_events, 2 FAKEU hit_type 0 sin hit_result)
    //   -> IN 1042 {start_ts} (#2912) -> partida (PlayRoom level22 de data.unity3d; sin trafico UDP de partida en el log: los rivales salen de los registros) -> OUT 1130 GameResultReport (#3805) + OUT 1132 x2 (#3809,#3829)
    //   + OUT 1000 game_location 4 (#3839) + POST battle/process/report (#3840) -> IN 1131 (#3834: scores, rewards, likes, result) -> TeamVSRoomEnd -> OK -> POST battle/teamvs/quit (#3860) + GET teamvs/info (#3861) -> Prepare.
    // Nada se envia: todos los OUT son log "SIM OUT ... (no enviado)". Puntuaciones en vivo: propia = juicio real de la sesion; rivales reales = hit_result de sus actions + combo_events no cubiertos por una action (checkpoints de hold, Perfect) - miss;
    // FAKEU = calidad por ventanas de NoteJudgement (75/100/150 ms sobre ts_hit_offset-ts); sus hold checkpoints no estan en el registro (puntuacion en vivo por debajo de la final del 1131). El resultado FINAL sale siempre del 1131 grabado.
    // HUD (pack 7e4a1b0c...94 = level22 MainCanvas de data.unity3d via level_to_pack.py): ScoreGroup (BossScore = faccion 0 izquierda, BFScore = faccion 1 derecha, TeamVSLifeBar.RefreshTextUI), TeamVSLifeBar
    // (UpdateLifeTypeA: max = dificultad*250, valor = (boss - bf) + max/2; con 0 = max 1, valor 0,5), TimeBar. Roles/NPC (TvRoles), PkSliders/IntenseChasing/TeamRace y efecto de entrada YA portados (ver informe teamvs-match partes 11-14). NO portado: DefaultTransformation de NPC, SetSpeedUpActive/SetDecorMirrorWithEffect, IconInfo.xFlip, emoticonos por red, cabezas animadas.
    public sealed class RecoveredTeamVsBattle : MonoBehaviour
    {
        public const string HudPack = "7e4a1b0c2d9f4e8a8c5b3a1d6f0e2c94";
        public static string EndPack { get { return RecoveredTeamVsSeason.EndPack; } }
        public static RecoveredTeamVsBattle Current { get; private set; }
        public bool Loaded { get; private set; }

        private RecoveredFrontend fe; private TvRoom room; private SongMetadata stage; private int season, selfIdx = -1, faction, comboTotal = 1, fullScore = 5000; private string cid;
        private TvHud hud; private TvRoles roles; private RecoveredTeamVsEnd endUi; private bool ending, ended;
        private List<KeyValuePair<int, float>>[] rec; private int[] cursor; private double[] scores; private double ownScore; private RecoveredPkSliders pk; private List<int[]> pkAlly = new List<int[]>(), pkEnemy = new List<int[]>();

        public static string SimPath(string file) { return System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/" + file); }
        private long ServerNow() { var s = fe.Services != null ? fe.Services.CurrentServerTimestamp : null; return s.HasValue ? s.Value : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }

        public static RecoveredTeamVsBattle Create(RecoveredFrontend frontend, TvRoom r, SongMetadata st, int seasonId, string clientId)
        {
            if (Current != null || r == null || r.players == null || st == null) return null;
            var go = new GameObject("BBPC.TeamVsBattle"); go.transform.SetParent(frontend.transform, false);
            var b = go.AddComponent<RecoveredTeamVsBattle>(); b.fe = frontend; b.room = r; b.stage = st; b.season = seasonId; b.cid = clientId;
            for (int i = 0; i < r.players.Length; i++) if (r.players[i] != null && r.players[i].self) { b.selfIdx = i; b.faction = r.players[i].team_vs != null ? r.players[i].team_vs.faction : 0; }
            var gc = st.game_config; if (gc != null && gc.vs_asset != null && !string.IsNullOrEmpty(gc.vs_asset.url)) gc.asset = gc.vs_asset; // GameConfigure.get_CurrentAsset
            RecoveredTeamVsPrepare.SetVisible(false); Current = b; return b;
        }

        // TeamVSGameManager._TryLoadAssetsWithProgress: carga real de la cancion (PrepareRemoteStageFlow); el progreso propio sale de LoadingProgress (OUT 1041 en el original; aqui solo log).
        public IEnumerator Load(Action<int> progress, Action<bool> done)
        {
            RecoveredStageContent.RoomBattleStage = true;
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(new SongItem { stage = stage }, true));
            float t0 = Time.realtimeSinceStartup; int sent = 0; int[] marks = { 5, 10, 15, 25, 50, 60, 70, 80, 90, 100 };
            while (true)
            {
                if (fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared) break;
                if (Time.realtimeSinceStartup - t0 > 3f && (fe.Phase == FrontendPhase.MainRoom || fe.Phase == FrontendPhase.Splash)) { Debug.LogWarning("[BBPC.TeamVsBattle] la carga fallo: " + fe.TutorialPreparationError); done(false); yield break; }
                if (Time.realtimeSinceStartup - t0 > 300f) { Debug.LogWarning("[BBPC.TeamVsBattle] carga > 300 s: aborto"); done(false); yield break; }
                int own = Math.Min(95, (int)(fe.LoadingProgress * 100f)); progress(own);
                if (fe.Loading != null && fe.Loading.Root.activeSelf) fe.Loading.Root.SetActive(false);
                while (sent < marks.Length && marks[sent] <= own) { Debug.Log("[BBPC.TeamVsBattle] SIM OUT 1041 loading_progress " + marks[sent] + " (no enviado)"); sent++; }
                yield return null;
            }
            if (room.pk_phases_v2 != null) yield return RecoveredPkSliders.PreloadBars(room.pk_phases_v2); // TryLoadCommonModeAssets: pk_bar dentro de la carga
            if (room.pk_phases_v2 != null && room.pk_phases_v2.Length > 0) yield return RecoveredLegacyPresentation.PreloadSeasons(FirstRoles()); // theme 6: effect_config de cada jugador
            AttachSession(); Loaded = true; progress(100); if (fe.Loading != null) fe.Loading.Root.SetActive(false);
            Debug.Log("[BBPC.TeamVsBattle] SIM OUT 1041 loading_progress 100 (no enviado); cargado en " + (int)((Time.realtimeSinceStartup - t0) * 1000) + " ms");
            done(true);
        }

        private List<RecoveredServerRole> FirstRoles()
        {
            var l = new List<RecoveredServerRole>(); foreach (var p in room.players) if (p != null && p.player != null && p.player.user != null) { var r = RecoveredVsLoading.RolesOf(new RecoveredBattlePlayer { user = p.player.user, rank_info = p.player.rank_info }); if (r.Count > 0) l.Add(r[0]); }
            return l;
        }

        private void AttachSession()
        {
            var pr = fe.PlayRoom; var s = pr.Session; comboTotal = Math.Max(1, s.Summary().nodeCount); fullScore = stage.CurrentDifficulty * 1000; ownScore = 0; // VSScoreHelper.GetTotalScore = dificultad*1000
            var prevJ = s.Judged; s.Judged = (n, q) => { if (prevJ != null) prevJ(n, q); if (n.Human) { ownScore = Math.Min(fullScore, Math.Max(0.0, ownScore + HitVs(q))); /* tope por golpe, como VSAddPlayerScore 0x2CF8D3C */ if (pk != null && q != HitQuality.Miss) pk.SelfHit(n.Action.ts, (int)q); hud.Beat(faction); if (roles != null) roles.Hit(selfIdx, n.Action.ts, n.Action.key, q == HitQuality.Miss, n.Hold); } };
            pr.InputObserved = (c, t) => { if (roles != null && c.Phase == LaneInputPhase.Began) roles.Tap(selfIdx, c.Key); };
            LoadRecords(); if (shownRival != null) shownRival.Attach(s); pr.StateChanged += OnPlayState; pr.SetVsMode(true); if (pr.Roles != null) pr.Roles.IgnoreAmbients(); if (pr.State == RecoveredPlayState.Prepared) pr.Overlays.Hide(); /* sin icono de inicio: arranca el servidor */
            var prevE = s.Ended; s.Ended = r => { if (prevE != null) prevE(r); OnEnded(r); };
            s.NoDeath = true; // TeamVSPlayRoomPresenter no referencia vida/Revive (Ghidra): sin input no hay muerte ni overlay Revive, la partida corre hasta el final
            hud = TvHud.Create(fe, pr, stage, s.FinishDuration, room, season);
            roles = TvRoles.Begin(fe, room, selfIdx); roles.ComboProvider = ComboSum; if (hud != null && hud.Mc != null) roles.AttachHud(hud.Mc); else Debug.LogWarning("[BBPC.TeamVsRoles] sin HUD: roles no montados");
            // TeamVSPlayRoomPresenter b__93_0: solo las notas de CurrentShowNodeRivalID (ShowTeamNode, SingleHoldBeatmapCell.CheckHideNode 0x2D0CC58) se ven y disparan el efecto de tecla; las de los demas rivales y companeros, no.
            if (hud != null && hud.Mc != null) { var keys = RecoveredRivalKeys.Attach(pr, hud.Mc); s.CpuPoint = (n, q, check) => { if (q != HitQuality.Miss) keys(n.Action.key, false); }; }
            if (hud != null) RecoveredHitTips.Attach(pr, hud.Mc, () => roles != null && roles.EntryActive, true);
            AttachEmoji();
            AttachPk(s);
        }
        // TeamVSEmoticonPresenters: EmojiButton/MuteButton (AppLocation.TeamVS = 9). Rivales simulados solo en Development Build con el sim.
        private void AttachEmoji()
        {
            if (hud == null || hud.Mc == null || roles == null) return;
            var pres = hud.Mc.Find("UI/VSTeamEmoticonPresenters"); var sp = selfIdx >= 0 ? room.players[selfIdx] : null; string me = sp != null && sp.player != null && sp.player.user != null ? sp.player.user.auid : fe.Services.Identity.Auid; var rr = roles;
            var em = RecoveredBattleEmoji.Attach(fe, pres, a => rr.InfoOf(a), me, 9, "BBPC.TeamVsHud"); if (em == null) return; emoji = em; em.BubbleOf = a => rr.BubbleOf(a, hud.Mc); // burbuja de su RoleDecorContainer, con sitio por puesto
            if (Debug.isDebugBuild && RecoveredTeamVsPrepare.SimFile != null)
            {
                var riv = new List<string>(); for (int i = 0; i < room.players.Length; i++) { var p = room.players[i]; if (p != null && !p.self && p.player != null && p.player.user != null && !string.IsNullOrEmpty(p.player.user.auid)) riv.Add(p.player.user.auid); }
                if (riv.Count > 0) { em.SimRivals(riv, 12f, 4f); em.SimRivals(new List<string> { riv[riv.Count - 1] }, 45f, 4f); } // 2 antes y 1 despues del mute del test
            }
        }

        // TeamPkPresenter (PKSliders del HUD level22): fases de pk_phases_v2 del 1040; aliados = faccion propia (no yo), rivales = la otra; puntos GetScore (hit_result 3/4/5 -> 1/2/3, checkpoints de hold = 3).
        private void AttachPk(RecoveredStageSession s)
        {
            if (hud == null || room.pk_phases_v2 == null || room.pk_phases_v2.Length == 0 || hud.PkRoot == null) return;
            int other = 1 - faction; var sn = hud.FactionName(faction); var rn = hud.FactionName(other);
            pk = RecoveredPkSliders.AttachTeam(fe, hud.PkRoot, hud.Tree, hud.PackData, hud.AnimData, room.pk_phases_v2, s.Notes, sn, rn, hud.FactionColor(faction, Color.white), hud.FactionColor(other, Color.white), (faction & 1) == 0 ? 2 : 1,
                TvHud.FactionTexture(faction), TvHud.FactionTexture(other));
            if (pk != null) { pk.SetTeamHits(pkAlly, pkEnemy); if (roles != null) { pk.TeamActors = roles.Actors; pk.TeamRacePk = roles.RacePk; pk.TeamRaceLock = roles.RaceLock; pk.SetLegacySeats(roles.LegacySeats()); } }
            Debug.Log("[BBPC.TeamVsBattle] PK 3v3: " + room.pk_phases_v2.Length + " fases, golpes aliados=" + pkAlly.Count + " rivales=" + pkEnemy.Count + " montado=" + (pk != null));
        }

        private double HitVs(HitQuality q) { double one = (double)fullScore / comboTotal; switch (q) { case HitQuality.Perfect: return one; case HitQuality.Great: return one * 0.75; case HitQuality.Good: return one * 0.5; case HitQuality.Miss: return -one; default: return 0; } }

        // GET battle/process/resource/v2 simulado (Sim/process_resource_v2_teamvs.json): registros de los 5 rivales, reproducidos a su ts_hit_offset.
        private bool[] comboAbs; private List<int[]>[] comboEv; private int[] comboCur, comboVal;
        // BaseNpcPresenter.RefreshAllCombo: suma de combos de los jugadores del lado (aqui: registros; el propio lo suma TvRoles con el combo de la sesion). Solo avanza en el tiempo.
        public int ComboSum(bool ally, float t)
        {
            int sum = 0; if (comboEv == null) return 0;
            for (int i = 0; i < comboEv.Length; i++)
            {
                if (i == selfIdx || comboEv[i] == null || room.players[i] == null || room.players[i].team_vs == null || (room.players[i].team_vs.faction == faction) != ally) continue;
                var ev = comboEv[i]; while (comboCur[i] < ev.Count && ev[comboCur[i]][0] <= t) { comboVal[i] = comboAbs[i] ? ev[comboCur[i]][1] : (ev[comboCur[i]][1] == 1 ? comboVal[i] + 1 : 0); comboCur[i]++; }
                sum += comboVal[i];
            }
            return sum;
        }

        private RecoveredRivalRecord shownRival;
        private void LoadRecords()
        {
            var pl = room.players; scores = new double[pl.Length]; hitsOf = new List<int[]>[pl.Length]; rec = new List<KeyValuePair<int, float>>[pl.Length]; cursor = new int[pl.Length]; comboEv = new List<int[]>[pl.Length]; comboAbs = new bool[pl.Length]; comboCur = new int[pl.Length]; comboVal = new int[pl.Length];
            TvProcRes res = null; try { res = SongCatalog.Read<TvProcRes>(System.IO.File.ReadAllText(SimPath("process_resource_v2_" + RecoveredTeamVsMatch.SimProcess + ".json"))); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVsBattle] registros: " + e.Message); }
            Debug.Log("[BBPC.TeamVsBattle] SIM GET battle/process/resource/v2 (no enviado): registros de " + (res != null && res.processes != null ? res.processes.Count : 0) + " jugadores"); int n = 0;
            for (int i = 0; i < pl.Length; i++)
            {
                TvProcWrap w; if (i == selfIdx || pl[i] == null || pl[i].player == null || pl[i].player.user == null || res == null || res.processes == null || !res.processes.TryGetValue(pl[i].player.user.player_id, out w) || w.process == null) continue;
                bool fake = pl[i].team_vs != null && pl[i].team_vs.hit_type == 0, ally = pl[i].team_vs != null && pl[i].team_vs.faction == faction; var dst = ally ? pkAlly : pkEnemy;
                if (!ally && shownRival == null && w.process.actions != null) // primer rival de la lista que puede mostrar notas (RefreshRivalID 0x2B2739C recorre rivalInfos en orden)
                {
                    shownRival = new RecoveredRivalRecord(); foreach (var a in w.process.actions) shownRival.Add(a.ts, a.key, a.ts_hit_offset, a.ts_hit_end, RecoveredLegacyRules.RecordedHitResult(a.hit_result == 0 ? -1 : a.hit_result, a.ts, a.ts_hit_offset, a.ts_hit_end), fake && a.hit_check_count <= 0 ? RecoveredRivalRecord.All : Math.Max(0, a.hit_check_count));
                    Debug.Log("[BBPC.TeamVsBattle] notas del rival visibles: jugador " + i + ", acciones=" + shownRival.Count);
                }
                var hits = RecordHits(w.process, fake); int side = SideCombos(w.process.role); var l = new List<KeyValuePair<int, float>>(); var ev = new List<int[]>(); int[] tot = new int[6];
                foreach (var h in hits) { l.Add(new KeyValuePair<int, float>(h[0], (float)(HitVs((HitQuality)h[1]) * comboTotal / side))); ev.Add(new[] { h[0], h[1] >= 3 ? 1 : 0 }); if (h[1] >= 3) dst.Add(new[] { h[0], h[1] - 2, h[2] }); tot[h[1]]++; }
                if (w.process.emoticon_send_actions != null && w.process.emoticon_send_actions.Length > 0) { emoRecs.Add(new KeyValuePair<string, TvProc>(pl[i].player.user.auid, w.process)); emoDone.Add(new bool[w.process.emoticon_send_actions.Length]); }
                rec[i] = l; hitsOf[i] = hits; comboEv[i] = ev; n++;
                if (Debug.isDebugBuild) { double sc = 0; foreach (var x in l) sc += x.Value; Debug.Log("[BBPC.TeamVsBattle] registro " + i + (fake ? " (FAKEU)" : "") + (ally ? " aliado" : " rival") + " P/G/g/M=" + tot[5] + "/" + tot[4] + "/" + tot[3] + "/" + tot[2] + " score=" + (int)Math.Round(sc)); }
                if (w.process.combo_events != null && w.process.combo_events.Length > 0) { var ce = new List<int[]>(); foreach (var c in w.process.combo_events) ce.Add(new[] { c.ts, c.combo }); ce.Sort((x, y) => x[0].CompareTo(y[0])); comboEv[i] = ce; comboAbs[i] = true; } // original (VSPlayerHitRecordManager): combo_events {ts,combo} del registro real; solo FAKEU sin combo_events usa el derivado // combo derivado del registro (acierto +1, fallo/miss -> 0); el original usa los combo_events/mensajes globales de cada jugador
            }
            Debug.Log("[BBPC.TeamVsBattle] registros cargados: " + n);
        }

        private List<int[]>[] hitsOf; // {tiempo, hit_result, ts de la nota, tecla, es hold}: los mismos indices que rec
        // Registro -> golpes (tiempo, hit_result, ts de la nota), ordenados. Contrastado con el 1131 real de V4_2 (#3834): los cinco jugadores dan su P/G/g/M y su score exactos.
        // CombineRecordToBeatMap 0x29F5808 + ComputeHitResult 0x29F5C74; hit_check_count ausente en FAKEU = AssignVSData 0x29F5BB0 (todos los checkpoints del hold); los checkpoints valen Perfect y cuentan para la fase de SU nota;
        // las notas de su lado (role = hit_type de la carta) que no estan en el registro fallan a ts+150 (VSCellStateController: tsHitOffset < 0 -> Miss). Los FAKEU no traen miss_events.
        // TeamDataProvider.TeamRefreshVSScoreHelper 0x2700BCC: un VSScoreHelper por jugador con los combos de SU lista (ScoreCalcList). En el 1131 real cada lado reparte sobre los suyos: 1055 (humanos) y 1057 (FAKEU).
        private int SideCombos(int role) { int c = 0; foreach (var nt in fe.PlayRoom.Session.Notes) if (nt.Action.hit_type == role) c += 1 + (nt.CheckpointTimes != null ? nt.CheckpointTimes.Length : 0); return Math.Max(1, c); }
        private List<int[]> RecordHits(TvProc p, bool fake)
        {
            var o = new List<int[]>(); var side = new Dictionary<long, RecoveredStageNote>(); foreach (var nt in fe.PlayRoom.Session.Notes) if (nt.Action.hit_type == p.role) side[((long)nt.Action.ts << 8) | (uint)(nt.Action.key & 255)] = nt;
            if (p.actions != null) foreach (var a in p.actions)
            {
                long id = ((long)a.ts << 8) | (uint)(a.key & 255); RecoveredStageNote nt; if (!side.TryGetValue(id, out nt)) continue; side.Remove(id);
                int q = RecoveredLegacyRules.RecordedHitResult(a.hit_result == 0 ? -1 : a.hit_result, a.ts, a.ts_hit_offset, a.ts_hit_end); if (q < 2 || q > 5) continue;
                o.Add(new[] { q == 2 ? a.ts + 150 : a.ts_hit_offset, q, a.ts, a.key, nt.Hold ? 1 : 0 }); if (q == 2 || !nt.Hold) continue;
                int c = fake && a.hit_check_count <= 0 ? nt.CheckpointTimes.Length : Math.Min(a.hit_check_count, nt.CheckpointTimes.Length);
                for (int k = 0; k < c; k++) o.Add(new[] { Math.Max(nt.CheckpointTimes[k] - 60, a.ts_hit_offset), 5, a.ts, a.key, 1 });
            }
            foreach (var nt in side.Values) o.Add(new[] { nt.Action.ts + 150, 2, nt.Action.ts, nt.Action.key, nt.Hold ? 1 : 0 });
            o.Sort((x, y) => x[0].CompareTo(y[0])); return o;
        }

        // IN 1042 {start_ts}: partida a startTs (servidor); en sim se reancla (+3 s sobre el eco del 1042).
        public void Play()
        {
            long startTs = ServerNow() + 3000;
            Debug.Log("[BBPC.TeamVsBattle] SIM IN 1042 GameWillStart (+3000 ms) + SIM OUT 1000 game_location 3 (no enviado)");
            StartCoroutine(RunMatch(startTs));
        }

        private IEnumerator RunMatch(long startTs)
        {
            long shift = roles != null ? roles.EntryShift() : 0; Debug.Log("[BBPC.TeamVsBattle] EntryEffectTs=" + shift + " ms"); if (shift > 0) StartCoroutine(roles.PlayEntryEffects()); startTs += shift; // cuenta atras y cancion esperan a los efectos de entrada
            while (ServerNow() < startTs || roles != null && roles.EntryActive) yield return null;
            fe.PlayRoom.StartPreparedPlaybackVs(ServerNow, startTs); Debug.Log("[BBPC.TeamVsBattle] partida iniciada");
            float skip; if (Debug.isDebugBuild && float.TryParse(Environment.GetEnvironmentVariable("BBPC_TEAMVS_SIM_SKIP"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out skip) && skip > 0)
            { yield return new WaitForSecondsRealtime(skip); OnEnded(new RecoveredStageResult { perfect = 1022, great = 20, good = 4, miss = 3, nodeCount = comboTotal, progress = 100 }); } // resultado del OUT 1130 grabado (#3805)
        }

        // TeamVSPlayRoomPresenter.CheckEmoticonSimSend 0x2B2081C: por cada jugador con registro, el primer emoticon_send_actions sin mostrar con ts < tiempo de cancion, uno por frame
        private RecoveredBattleEmoji emoji; private readonly List<KeyValuePair<string, TvProc>> emoRecs = new List<KeyValuePair<string, TvProc>>(); private readonly List<bool[]> emoDone = new List<bool[]>();
        private void ReplayEmoticons(float now)
        {
            if (emoji == null) return;
            for (int r = 0; r < emoRecs.Count; r++)
            {
                var p = emoRecs[r].Value; var done = emoDone[r]; int k = 0; while (k < done.Length && (done[k] || p.emoticon_send_actions[k] == null || p.emoticon_send_actions[k].ts >= now)) k++;
                if (k == done.Length) continue; done[k] = true; var eid = p.emoticon_send_actions[k].eid; WbEmoInfo inf;
                if (p.emoticon_info == null || eid == null || !p.emoticon_info.TryGetValue(eid, out inf) || inf == null || inf.asset == null || inf.asset.android == null) continue;
                Debug.Log("[BBPC.TeamVsBattle] emoticono grabado " + eid); emoji.Receive(emoRecs[r].Key, "{\"eid\":\"" + eid + "\",\"asset\":{\"android\":{\"url\":\"" + inf.asset.android.url + "\",\"md5\":\"" + inf.asset.android.md5 + "\"}}}");
            }
        }

        private readonly List<KeyValuePair<int, int>> uiScores = new List<KeyValuePair<int, int>>();
        private void Update()
        {
            if (hud == null || fe.PlayRoom == null || fe.PlayRoom.Session == null || ending) return;
            var s = fe.PlayRoom.Session;
            for (int i = 0; rec != null && i < rec.Length; i++) { var l = rec[i]; if (l == null) continue; while (cursor[i] < l.Count && l[cursor[i]].Key <= s.TimeMs) { int c = cursor[i]++; scores[i] = Math.Min(fullScore, Math.Max(0.0, scores[i] + l[c].Value)); var h = hitsOf[i][c]; hud.Beat(room.players[i] != null && room.players[i].team_vs != null ? room.players[i].team_vs.faction : 0); if (roles != null) roles.Hit(i, h[2], h[3], h[1] == 2, h[4] == 1); } }
            if (selfIdx >= 0) scores[selfIdx] = ownScore;
            double boss = 0, bf = 0; for (int i = 0; i < room.players.Length; i++) { var p = room.players[i]; if (p == null || p.team_vs == null) continue; if (p.team_vs.faction == 0) boss += scores[i]; else bf += scores[i]; }
            if (roles != null) // GetPlayerUIScores: por marcador redondeado (minimo 0, AddPlayerScore) de mayor a menor; a igualdad, el orden de los jugadores de la sala (el desempate por nombre mira BossFightManager, vacio en 3v3)
            {
                uiScores.Clear(); for (int i = 0; i < room.players.Length; i++) { if (room.players[i] == null || room.players[i].team_vs == null) continue; var kv = new KeyValuePair<int, int>(i, RecoveredVsRound.I(Math.Max(0.0, scores[i]))); int at = uiScores.Count; while (at > 0 && uiScores[at - 1].Value < kv.Value) at--; uiScores.Insert(at, kv); }
                roles.RefreshScore(uiScores);
            }
            ReplayEmoticons(s.TimeMs); hud.SetTime(s.TimeMs); hud.Refresh(RecoveredVsRound.I(boss), RecoveredVsRound.I(bf)); if (roles != null) roles.RaceScore(RecoveredVsRound.I(faction == 0 ? boss : bf), RecoveredVsRound.I(faction == 0 ? bf : boss)); if (pk != null) pk.Tick(s.TimeMs);
        }

        private void OnEnded(RecoveredStageResult r)
        {
            if (ending) return; ending = true; if (roles != null) { roles.Dispose(); roles = null; } if (hud != null) { hud.Dispose(); hud = null; } pk = null;
            StartCoroutine(Report(r));
        }

        // OUT 1130 (result{...battle{result,room{room_id,battle_id,duty,faction},...}}) + OUT 1132 x2 + OUT 1000 game_location 4 + POST battle/process/report; luego IN 1131 grabado.
        private IEnumerator Report(RecoveredStageResult r)
        {
            int own = RecoveredVsRound.I(ownScore);
            Debug.Log("[BBPC.TeamVsBattle] SIM OUT 1130 GameResultReport (no enviado) score=" + own + "/" + fullScore + " P/G/g/M=" + r.perfect + "/" + r.great + "/" + r.good + "/" + r.miss + " battle.room{battle_id:1,duty:2,faction:" + faction + "}");
            yield return new WaitForSecondsRealtime(0.4f); Debug.Log("[BBPC.TeamVsBattle] SIM OUT 1132 {battle_id:1} (no enviado)");
            yield return new WaitForSecondsRealtime(2.6f); Debug.Log("[BBPC.TeamVsBattle] SIM OUT 1132 {battle_id:1} (no enviado)");
            Debug.Log("[BBPC.TeamVsBattle] SIM POST battle/process/report (no enviado)");
            yield return new WaitForSecondsRealtime(0.7f);
            TvEndMsg m = null; try { m = SongCatalog.Read<TvEndMsg>(System.IO.File.ReadAllText(SimPath("teamvs_1131_in.json"))); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVsBattle] 1131 ilegible: " + e.Message); }
            if (m == null || m.payload == null || m.payload.event_detail == null) { Debug.LogWarning("[BBPC.TeamVsBattle] 1131 sin event_detail"); End(); yield break; }
            var d = m.payload.event_detail; string sid = null; if (selfIdx >= 0 && room.players[selfIdx].player != null && room.players[selfIdx].player.user != null) sid = room.players[selfIdx].player.user.player_id;
            Debug.Log("[BBPC.TeamVsBattle] SIM IN 1131 scores=" + (d.scores != null ? d.scores.Length : 0) + " rewards=" + (d.rewards != null ? d.rewards.Length : 0) + " result=" + d.result + " + SIM OUT 1000 game_location 4 (no enviado)");
            RecoveredArenaTransition.Play(fe, fe.transform, () => { endUi = RecoveredTeamVsEnd.Show(fe, room.players, sid, faction, season, stage, d, FinishEnd); }, () => { if (endUi != null) endUi.PlayEffect(); });
        }

        // OK -> GoToNextGame: TeamVSNetworkCenter.TryPostExitGameRoomRequest (POST teamvs/quit, V4_2 #3860) + GET teamvs/info (#3861) -> ReturnToPrepare.
        private void FinishEnd()
        {
            if (endUi != null) { endUi.Dispose(); endUi = null; }
            if (fe.PlayRoom != null && fe.PlayRoom.ReturnToMenu != null) fe.PlayRoom.ReturnToMenu();
            Debug.Log("[BBPC.TeamVsBattle] dry-run POST " + RecoveredTeamVsMatch.RouteQuit + " body={\"client_id\":\"" + cid + "\",\"season_id\":" + season + ",\"room_id\":\"SIMROOM\"} (NO enviado); GET teamvs/info (simulador: omitido)");
            var f = fe; End(); if (RecoveredTeamVsPrepare.Current == null) RecoveredTeamVsPrepare.Open(f);
        }

        private void OnPlayState(RecoveredPlayState st) { if (st == RecoveredPlayState.Closed && !ended) End(); }

        public void End()
        {
            if (ended) return; ended = true; RecoveredStageContent.RoomBattleStage = false;
            if (roles != null) { roles.Dispose(); roles = null; }
            if (hud != null) { hud.Dispose(); hud = null; }
            if (endUi != null) { endUi.Dispose(); endUi = null; }
            if (fe != null && fe.PlayRoom != null) { fe.PlayRoom.StateChanged -= OnPlayState; fe.PlayRoom.SetVsMode(false); }
            RecoveredTeamVsPrepare.SetVisible(true); if (Current == this) Current = null; Destroy(gameObject);
        }
    }

    // PlayRoom 3v3 (level22 MainCanvas): ScoreGroup + TeamVSLifeBar + TimeBar. El resto (teclas, notas, red, PK, emoticonos, coin) lo pinta el PlayRoom del port o no esta portado.
    public sealed class TvHud : MonoBehaviour
    {
        private RecoveredUiTree tree; private RecoveredUiData packData; private UcData animData; private Transform mc; private Slider life, timeBar; private Text timeText, bossScore, bfScore; private float durationMs, curTime; private int refScore, half;

        public Transform Mc { get { return mc; } }
        public RecoveredUiTree Tree { get { return tree; } } public RecoveredUiData PackData { get { return packData; } } public UcData AnimData { get { return animData; } }
        public Transform PkRoot { get { return P("UI/Stage/PKSliders"); } }
        public string FactionName(int f) { return tvCfg != null ? FName(tvCfg, f) : ""; } public Color FactionColor(int f, Color def) { return tvCfg != null ? FColor(tvCfg, f, def) : def; }
        private Dictionary<string, object> tvCfg;
        public static Sprite FactionIcon(string name)
        {
            var ep = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredTeamVsBattle.EndPack }); if (ep == null) return null;
            foreach (var a in ep.assets) if (a.type == "Sprite" && a.name == name) return RecoveredUiBuilder.Asset<Sprite>(ep, a.id);
            return null;
        }

        public static Texture FactionTexture(int f) { var sp = FactionIcon(RecoveredTeamVsSeason.Icon(f)); return sp != null ? sp.texture : null; }

        private Transform P(string path) { if (mc == null) return null; var t = mc; foreach (var s in path.Split('/')) { t = t.Find(s); if (t == null) return null; } return t; }

        public static TvHud Create(RecoveredFrontend fe, RecoveredPlayRoom pr, SongMetadata stage, float durationMs, TvRoom room, int season)
        {
            var h = pr.gameObject.AddComponent<TvHud>();
            try { h.Build(fe, pr, stage, durationMs, season); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVsHud] " + e); }
            return h;
        }

        private static Dictionary<string, object> Cfg(RecoveredFrontend fe, int season)
        {
            try { object o; var cfg = fe.Services != null ? fe.Services.DynamicConfiguration : null; if (cfg != null && cfg.Values.TryGetValue("team_vs", out o)) { var d = o as Dictionary<string, object>; object s; if (d != null && d.TryGetValue(season.ToString(), out s)) return s as Dictionary<string, object>; } } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVsHud] team_vs: " + e.Message); }
            return null;
        }
        private static string FName(Dictionary<string, object> tv, int f) { try { var fd = tv["faction"] as Dictionary<string, object>; return (fd[f.ToString()] as Dictionary<string, object>)["name"] as string; } catch { return ""; } }
        private static Color FColor(Dictionary<string, object> tv, int f, Color def) { try { var fd = tv["faction"] as Dictionary<string, object>; Color c; if (ColorUtility.TryParseHtmlString((fd[f.ToString()] as Dictionary<string, object>)["color"] as string, out c)) return c; } catch { } return def; }

        private void Build(RecoveredFrontend fe, RecoveredPlayRoom pr, SongMetadata stage, float dur, int season)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredTeamVsBattle.HudPack }); if (pack == null) { Debug.LogWarning("[BBPC.TeamVsHud] " + RecoveredUiPacks.LastError); return; }
            packData = pack; animData = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(RecoveredTeamVsBattle.HudPack)); // anim.json = level_anim.py level22 (AC_VS_HeadIcon/Slider del PKSliders)
            tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], pr.transform, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find("MainCanvas"); mc = cgo.transform; cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 200;
            var r = (RectTransform)mc; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
            foreach (var n in new[] { "VSTouchEffect", "UI/LagPanel", "UI/TipsMask", "UI/CoinUI", "UI/Stage/HItResult", "UI/Stage/VSNetGroup", "UI/Stage/PKSliders", "UI/Stage/ConditionTextBg", "UI/VSTeamEmoticonPresenters/AssaultProgress", "UI/VSTeamEmoticonPresenters/EmoticonComponent/DialogImage", "UI/TomJerryProgressComponent", "TestDetail", "Notes", "RoomDecors",
                "Keys/KeysContainer/KeyBoard1", "Keys/KeysContainer/KeyBoard2", "Keys/KeysContainer/KeyBoard3", "Keys/KeysContainer/KeyBoard4", "Keys/KeysContainer/Drum1", "Keys/KeysContainer/Drum2", "Keys/KeysContainer/Drum3", "Keys/KeysContainer/Drum4" })
            { var t = P(n); if (t != null) t.gameObject.SetActive(false); }
            // TeamVSEmoticonPresenters.Start (0x2B161A0): muteButton (ojo, MuteButton) + EmoticonComponent.RefreshData(1, "multiplayer_battle_game_room") y SetActive(true): ambos botones se ven siempre en la sala 3v3. Emojis por red (UDP/WS) y silenciar emojis rivales NO portados: solo log.
            foreach (var bn in new[] { "UI/VSTeamEmoticonPresenters/MuteButton", "UI/VSTeamEmoticonPresenters/EmoticonComponent/EmojiButton" }) { var bt = P(bn); var b = bt != null ? bt.GetComponent<Button>() : null; if (b != null) { string nm = bn; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => Debug.Log("[BBPC.TeamVsHud] " + nm + " pulsado (sin accion: emojis/mute de rivales no portados)")); } }
            durationMs = dur; refScore = stage.CurrentDifficulty * 250; half = refScore >> 1; // TeamVSLifeBar.SetDifficulty (diff * 0xFA, half = >>1)
            var tv = Cfg(fe, season); tvCfg = tv;
            var bs = P("UI/Stage/ScoreGroup/BossScore"); var fs = P("UI/Stage/ScoreGroup/BFScore");
            bossScore = bs != null && bs.Find("ScoreNumText") != null ? bs.Find("ScoreNumText").GetComponent<Text>() : null; bfScore = fs != null && fs.Find("ScoreNumText") != null ? fs.Find("ScoreNumText").GetComponent<Text>() : null;
            if (bossScore != null) bossScore.text = "0"; if (bfScore != null) bfScore.text = "0";
            if (tv != null)
            {
                if (bs != null) { var t = bs.Find("ScoreTitleLabel"); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = FName(tv, 0); }
                if (fs != null) { var t = fs.Find("ScoreTitleLabel"); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = FName(tv, 1); }
            }
            else Debug.LogWarning("[BBPC.TeamVsHud] sin team_vs en la config dinamica: nombres de faccion vacios");
            life = P("UI/Stage/TeamVSLifeBar/Slider") != null ? P("UI/Stage/TeamVSLifeBar/Slider").GetComponent<Slider>() : null; if (life != null) { life.maxValue = 1; life.value = 0.5f; }
            // InitSliderBg: colores de faccion (GetIconInfo(isBf).color) en las dos mitades de la barra (izquierda = faccion 0)
            if (tv != null)
            {
                var rl = P("UI/Stage/TeamVSLifeBar/Slider/Fill Area/RiverLife"); var pl = P("UI/Stage/TeamVSLifeBar/Slider/PlayerLife");
                if (rl != null && rl.TryGetComponent<Image>(out var ri)) ri.color = FColor(tv, 0, ri.color); if (pl != null && pl.TryGetComponent<Image>(out var pi)) pi.color = FColor(tv, 1, pi.color);
            }
            // SetLeftHeadIcon / SetRightHeadIcon: iconos de faccion (sprites icon-metalsonic / icon-sonic del bundle S28 teamvs, pack ...93; TomHeadIcon a la izquierda del Handle = faccion 0)
            var ep = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredTeamVsBattle.EndPack });
            Action<string, string> head = (node, sprite) =>
            {
                var h = P("UI/Stage/TeamVSLifeBar/Slider/Handle Slide Area/Handle/" + node); if (h == null || ep == null) return; Texture tex = null;
                foreach (var a in ep.assets) if (a.type == "Sprite" && a.name == sprite) { var sp = RecoveredUiBuilder.Asset<Sprite>(ep, a.id); if (sp != null) tex = sp.texture; break; }
                var raw = h.GetComponent<RawImage>() ?? h.gameObject.AddComponent<RawImage>(); raw.texture = tex; raw.enabled = tex != null; if (tex == null) Debug.LogWarning("[BBPC.TeamVsHud] sin sprite " + sprite);
                var an = h.GetComponent<Animator>(); if (an != null) an.enabled = false;
                if (animData != null && animData.animators != null) foreach (var a in animData.animators) { GameObject go; if (tree.Objects.TryGetValue(a.owner, out go) && go == h.gameObject) { pulses[node == "TomHeadIcon" ? 0 : 1] = RecoveredUiClipPlayer.Attach(go, animData, a, packData); break; } }
            };
            head("TomHeadIcon", RecoveredTeamVsSeason.Icon(0)); head("JerryHeadIcon", RecoveredTeamVsSeason.Icon(1));
            timeBar = P("UI/Stage/TimeBar/ProgressBar") != null ? P("UI/Stage/TimeBar/ProgressBar").GetComponent<Slider>() : null; timeText = P("UI/Stage/TimeBar/TimeText") != null ? P("UI/Stage/TimeBar/TimeText").GetComponent<Text>() : null;
            if (timeBar != null) timeBar.value = 0; if (timeText != null) timeText.text = "00:00";
            Debug.Log("[BBPC.TeamVsHud] HUD montado dificultad=" + stage.CurrentDifficulty + " ref=" + refScore + " duracion=" + dur + " ms nombres=" + (tv != null ? FName(tv, 0) + "/" + FName(tv, 1) : "?"));
        }

        // TeamVSLifeBar.UpdateLife(id) 0x2702A0C: cada accion de un jugador (acierto o fallo; DealEffectAndAction 0x2B256FC y _InitializeViewModel_b__93_0 0x2B280E8) hace latir el icono de su faccion con el trigger "Play".
        private readonly RecoveredUiClipPlayer[] pulses = new RecoveredUiClipPlayer[2];
        public void Beat(int faction) { var p = pulses[faction & 1]; if (p != null) p.PlayState("Play"); }

        // TeamVSLifeBar.UpdateLifeBar -> RefreshTextUI(boss, bf) + UpdateLifeTypeA
        public void Refresh(int boss, int bf)
        {
            if (bossScore != null) bossScore.text = boss.ToString(); if (bfScore != null) bfScore.text = bf.ToString();
            if (life == null) return;
            if (boss + bf == 0 || boss - bf == 0) { life.maxValue = 1; life.value = 0.5f; } else { life.maxValue = refScore; life.value = (boss - bf) + half; }
        }

        public void SetTime(float ms)
        {
            if (ms < curTime || timeBar == null) return; curTime = ms; if (durationMs <= 0) return; timeBar.value = Mathf.Clamp01(ms / durationMs);
            var left = TimeSpan.FromMilliseconds(Math.Max(0, durationMs - ms)); if (timeText != null) timeText.text = left.Hours < 1 ? left.ToString(@"mm\:ss") : left.ToString(@"hh\:mm\:ss");
        }

        public void Dispose() { if (tree != null && tree.Root != null) Destroy(tree.Root); Destroy(this); }
    }
}
