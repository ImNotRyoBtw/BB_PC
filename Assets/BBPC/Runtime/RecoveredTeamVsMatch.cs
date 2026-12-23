using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Matchmaking 3v3 (TeamVS): botones Fight for First / Random / Fight for Second de TeamVSPreparePresenter -> TeamVSGameManager.TryHostMatchAsync ->
    // TeamVSHelper.CreateGameMatch (POST /beatmusic/battle/teamvs/match {client_id,season_id,period_id}; LOG_NET_udp_V4_2 #2596) -> UDP ping (5 x 21 B) -> WS ws_url ->
    // 5 x 910 SyncTime -> OUT 1032 RoomHostMatch {..., udp_info, team_vs:{period_id,faction 0|1|-1}, battle_id:null} need_ack -> IN 1 (ack) -> OUT 1000 game_location 5 ... IN 1040 (sala) -> carga -> 1041/1042.
    // Pantalla: S28_TEAMVS_LOADING_Remote (TeamVSLoadingPresenter; pack 7e4a1b0c...92 con UiPackWorker). Estado inicial = clip "Matching" del Animator raiz Loading (anim.json), cronometro mm:ss
    // (Update: TimeSpan.FromMilliseconds(matchDuration + ahora - matchTs).ToString("mm:ss")), CancelButton: SE_Tap, boton desactivado, Text oculto, LoadingIndicator, WS 1034 RoomMatchCancel {battle_id:0} need_ack
    // (GameModeWSMessageSender.SendCancelMatch; ack IN type 1 request_type 1034; el servidor cierra el WS) y GET teamvs/info (LOG V4_2 #2649-2657 y #2719-2723).
    // Discrepancia con el encargo: cancelar NO llama a teamvs/quit; el quit (TeamVSNetworkCenter.TryPostExitGameRoomRequest, V4_2 #3860) solo sale de una sala ya formada, tras el resultado.
    // DRY-RUN SIEMPRE (matchmaking real = juntar a 5 personas reales; ni match, ni UDP, ni WS se envian): la respuesta del match sale de Sim/teamvs_match.json (grabada) y la secuencia se registra en el log.
    // Sala simulada (Sim/teamvs_room_1040.json = IN 1040 de V4_2 #2796 sanitizado): llega tras SimRoomDelay s (driver `teamvs sim`); Animator raiz Matching -> Loading (clip Loading, anim.json), 6 celdas LoadingPlayerInfo0..5
    // (celda = 2*position + faction: izquierda faction 0, derecha faction 1; TeamVSPlayerInfoGroup.GetCandidateCell(key) = playerInfoCells[key]), VSSongCell con la cancion del process (v55), progreso propio = curva OUT/IN 1041 de V4_2 (#2819-#2906),
    // IN 1042 (start_ts) a +10,0 s de la sala; despues la partida (replays process de otros jugadores + 930/1131) NO esta portada: salida dry-run con POST teamvs/quit {client_id,season_id,room_id} (V4_2 #3860) + GET teamvs/info.
    // Timeout (StartMatchWithTimeout, AppConfig teamvs_load_duration, 120 s por defecto): oculta CancelButton y TimeText, DisconnectAndReturnTab y dialogo de error "StartMatch Timeout"; ReturnButton NO se activa aqui (InitUI lo apaga y solo lo gestiona AddListener).
    // relicPart (PlayRoom.S18Effect.RelicPart, "using_relic_to_summon") se actualiza solo si el 1032 lleva "relics" (IRelicUsable.GetUseRelicCount); en este flujo no hay summon -> oculta, y su prefab no esta en el pack S28.
    // NO portado: otros jugadores reales (su 1041 no aparece en el log: sus celdas siguen la curva propia), godLoadPanel, partida.
    public sealed class RecoveredTeamVsMatch : MonoBehaviour
    {
        public static string Pack { get { return RecoveredTeamVsSeason.LoadingPack; } } public static string Scene { get { return RecoveredTeamVsSeason.LoadingScene; } }
        public const string RouteMatch = "/beatmusic/battle/teamvs/match", RouteQuit = "/beatmusic/battle/teamvs/quit";
        public class Udp { public string host, ip; public int port; }
        public class MatchData { public string ws_url; public Udp[] udp_servers; public int udp_timeout, sync_timeout, progress_report_interval; }
        public class MatchEnv { public int status, err_code; public string message; public MatchData data; }
        public class TvInner { public RecoveredServerUser user; public RecoveredBattleRank rank_info; }
        public class TvTeam { public int faction, position, duty, hit_type; }
        public class TvPlayer { public bool self; public TvInner player; public TvTeam team_vs; }
        public class TvNpc { public string npc_id; public RemoteSongFile animation; }
        public class TvNpcBehavior { public int[] upgrade_combos; public int sarcasm_combo, sing_combo, follow_combo; }
        public class TvSwitchBg { public RemoteSongFile resource; public string name; public int type; }
        public class TvSwitch { public long ts; public TvSwitchBg next_bg; }
        public class TvRoom { public RecoveredVs1210Pk[] pk_phases_v2; public string sid, aid; public TvPlayer[] players; public SongMetadata stage; public TvNpc[] npcs; public TvNpcBehavior npc_behavior; public TvSwitch[] switches; }
        private sealed class Cell { public Transform root, queue, loading, indicator, nameBox, rankEffect, rankImage; public Image progress, parentImg, coverImg; public Text nameText; public bool has; }

        // Desarrollo: segundos hasta que el simulador entrega la sala (IN 1040); <0 = no llega (se queda emparejando hasta cancelar/timeout). Driver: `teamvs sim`.
        public static string SimRoom = "teamvs_room_1040", SimProcess = "teamvs"; // Development: sala y registros de Sim/ (driver teamvs sim|sim29|sim29pk)
        public static float SimRoomDelay = -1f;
        private const float TimeoutSeconds = 120f, ReferencedSize = 113.52f; // AppConfig teamvs_load_duration por defecto; PlayerInfoCell.referencedSize
        // Curva de loading_progress propio (V4_2: OUT 1041, t relativo a IN 1040 #2796 = +0 ms): (segundos, %)
        private static readonly float[] CurveT = { 3.095f, 3.233f, 3.461f, 3.862f, 3.971f, 4.035f, 4.103f, 4.164f, 4.214f, 5.858f, 5.909f, 6.362f, 6.406f, 8.753f };
        private static readonly int[] CurveP = { 5, 10, 15, 20, 25, 30, 35, 55, 60, 65, 70, 85, 95, 100 };
        private const float StartAt = 10.0f; // IN 1042 (#2912, +10,025 s)

        public static RecoveredTeamVsMatch Current { get; private set; }
        private RecoveredFrontend fe; private RecoveredUiTree tree; private Text timeText; private float start; private bool matching = true, cancelling, finished, loadingShown;
        private string periodId; private int faction; private RecoveredUiClipPlayer rootPlayer; private UcData anim; private RecoveredUiData pack; private Transform top;
        private readonly Dictionary<string, bool> initial = new Dictionary<string, bool>(); private readonly Dictionary<GameObject, bool> prefabActive = new Dictionary<GameObject, bool>(); private readonly Cell[] cells = new Cell[6]; private RecoveredVsLoading helper; private RecoveredCoverCache covers; private SongMetadata stage;

        // faction: 0 = Fight for First, 1 = Fight for Second, -1 = Random (valores de team_vs.faction en el 1032 real).
        public static void Begin(RecoveredFrontend frontend, string period, int faction)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.TeamVsMatch"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredTeamVsMatch>(); c.fe = frontend; c.periodId = period ?? ""; c.faction = faction; Current = c;
            c.StartCoroutine(c.Run());
        }

        private IEnumerator Run()
        {
            var s = fe.Services; int sid = s.Season != null ? s.Season.season_id : 0; string cid = RecoveredReadContracts.NewClientId();
            string body = "{\"client_id\":\"" + cid + "\",\"season_id\":" + sid + ",\"period_id\":\"" + periodId + "\"}";
            Debug.Log("[BBPC.TeamVs] Tracker battle_mode/multiplayer_battle_home/click_match_" + faction);
            Debug.Log("[BBPC.TeamVs] POST " + RouteMatch + " (dry-run, NO enviado; BBPC_TEAMVS_REAL no existe: matchmaking real no portado) body=" + body);
            try { Build(); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVs] pantalla de emparejamiento fallo: " + e); Close(); yield break; }
            MatchEnv env = null; string sim = Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/teamvs_match.json");
            try { if (File.Exists(sim)) env = SongCatalog.Read<MatchEnv>(File.ReadAllText(sim)); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVs] respuesta grabada ilegible: " + e.Message); }
            var u = env != null && env.data != null && env.data.udp_servers != null && env.data.udp_servers.Length > 0 ? env.data.udp_servers[0] : null;
            Debug.Log("[BBPC.TeamVs] respuesta grabada (V4_2 #2597) ws_url=" + (env != null && env.data != null ? "/ws/teamvs?ws_id=..." : "?") + " udp=" + (u != null ? u.host + ":" + u.port : "?"));
            yield return null; yield return null; LogMatchText();
            Debug.Log("[BBPC.TeamVs] dry-run UDP ping: 5 x 21 B a " + (u != null ? u.ip + ":" + u.port : "?") + " (no enviado)");
            Debug.Log("[BBPC.TeamVs] dry-run WS connect + 5 x 910 SyncTime (no conectado)");
            Debug.Log("[BBPC.TeamVs] dry-run WS OUT 1032 RoomHostMatch need_ack payload={\"background\":false,\"server_id\":-1,\"app_location\":9,\"game_location\":1,\"is_ad_showing\":false,\"udp_info\":{\"" + (u != null ? u.ip : "") + "\":[0,0,0,0,0]},\"team_vs\":{\"period_id\":\"" + periodId + "\",\"faction\":" + faction + "},\"battle_id\":null} (sin relics: relicPart oculto)");
            Debug.Log("[BBPC.TeamVs] dry-run WS IN 1 ack(1032); OUT 1000 game_location=5; en espera de IN 1040 (sala)");
            StartCoroutine(Timeout());
            if (SimRoomDelay < 0f) { Debug.Log("[BBPC.TeamVs] sin sala simulada (SimRoomDelay<0): la sala no llega"); yield break; }
            yield return new WaitForSecondsRealtime(SimRoomDelay); if (finished || cancelling) yield break;
            TvRoom room = null; string rf = Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/" + SimRoom + ".json");
            try { room = SongCatalog.Read<TvRoom>(File.ReadAllText(rf)); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVs] sala simulada ilegible: " + e.Message); }
            if (room == null || room.players == null) { Debug.LogWarning("[BBPC.TeamVs] sin sala simulada: se queda emparejando"); yield break; }
            yield return RunRoom(room, cid, sid);
        }

        // StartMatchWithTimeout: si StartMatch no termina en teamvs_load_duration (120 s): CancelButton y TimeText ocultos, DisconnectAndReturnTab y ShowFailDialog(TimeoutException "StartMatch Timeout").
        private IEnumerator Timeout()
        {
            yield return new WaitForSecondsRealtime(TimeoutSeconds); if (finished || cancelling) yield break;
            finished = true; matching = false;
            var cb = top != null ? top.Find("Canvas30/CancelObject/CancelButton") : null; if (cb != null) cb.gameObject.SetActive(false); if (timeText != null) timeText.gameObject.SetActive(false);
            Debug.LogWarning("[BBPC.TeamVs] StartMatch Timeout (" + TimeoutSeconds + " s): DisconnectAndReturnTab (dry-run) + dialogo de error");
            Close();
            var holder = new GameObject("BBPC.TeamVsAlert", typeof(RectTransform)); holder.transform.SetParent(fe.transform, false);
            var d = RecoveredErrorDialog.Show(fe, holder.transform, null, "StartMatch Timeout", () => UnityEngine.Object.Destroy(holder), "ok");
            if (d == null) UnityEngine.Object.Destroy(holder); else { var cv = d.GetComponentInChildren<Canvas>(true); if (cv != null) cv.sortingOrder = 1100; }
        }

        private IEnumerator RunRoom(TvRoom room, string cid, int sid)
        {
            Debug.Log("[BBPC.TeamVs] dry-run WS IN 1040 (sala simulada V4_2 #2796): " + room.players.Length + " jugadores, mode_info.team_vs.faction=" + faction + " sid=" + room.sid);
            Debug.Log("[BBPC.TeamVs] Tracker battle_mode/matching_page/match_success");
            matching = false; var t0 = Time.realtimeSinceStartup;
            try { BeginLoading(room); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVs] carga simulada fallo: " + e); }
            Debug.Log("[BBPC.TeamVs] dry-run GET battle/process/resource/v2 + CDN de roles (no enviado); carga real de la cancion, progreso propio = LoadingProgress (OUT 1041 solo log)");
            var battle = RecoveredTeamVsBattle.Create(fe, room, stage, sid, cid); bool ok = false, got = false;
            if (battle == null) { Debug.LogWarning("[BBPC.TeamVs] sin partida simulada (stage nulo o ya hay una): se cierra"); finished = true; Close(); yield break; }
            yield return battle.Load(p => SetProgress(p), v => { ok = v; got = true; });
            if (!got || finished || !ok) { battle.End(); finished = true; Close(); yield break; }
            DumpCells();
            Debug.Log("[BBPC.TeamVs] dry-run WS OUT 1041 loading_progress=100 need_ack; IN 1041 echo; IN 1042 {start_ts, is_centralized:false}");
            finished = true; // StartMatch termino: el timeout deja de aplicar
            yield return new WaitForSecondsRealtime(0.8f);
            Close(); battle.Play(); // la pantalla de carga se cierra al empezar la partida (TeamVSGameManager: Loading -> PlayRoom)
        }

        private void Build()
        {
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == Scene) : null;
            if (sc == null) throw new InvalidOperationException("pack TeamVS loading ausente: " + RecoveredUiPacks.LastError);
            anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack));
            tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera);
            if (anim != null && anim.animators != null) foreach (var a in anim.animators)
            {
                GameObject go; if (!tree.Objects.TryGetValue(a.owner, out go) || go == null) continue;
                if (go.name == "BorderImage" && go.transform.parent != null && go.transform.parent.name == "VSSongCell") continue; // controller del borde dependiente de la dificultad (DifficultyStyle): queda el sprite del estilo
                var pl = RecoveredUiClipPlayer.Attach(go, anim, a, pack); if (a.controller == "Loading") rootPlayer = pl;
            }
            var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
            RecoveredShopDialogs.Layer(root, 1000);
            top = tree.Find(Scene).transform;
            // Layer aplana todos los canvas al mismo orden; se restaura el orden relativo del prefab (ScrollerCanvas 25 > Canvas10 21; Canvas30 35; LoadingIndicator 24, Rank 23) sumando la base 1000
            foreach (var it in sc.objects) { GameObject g; if (it.canvas && it.canvasSettings != null && tree.Objects.TryGetValue(it.id, out g) && g != null && g.TryGetComponent<Canvas>(out var cv)) cv.sortingOrder = 1000 + it.canvasSettings.sortingOrder; }
            // Los Canvas se subieron +1000 pero los SortingGroup del prefab (celda: Parent 22 > Canvas10 21, BFCover 15 dentro) no: el rol (SpriteRenderer) quedaba debajo del Canvas10 y solo se veia el cuadro blanco de BFCover. Se suma la misma base al SortingGroup raiz de cada grupo.
            foreach (var sg in tree.Root.GetComponentsInChildren<SortingGroup>(true)) if (sg.transform.parent == null || sg.transform.parent.GetComponentInParent<SortingGroup>(true) == null) sg.sortingOrder += 1000;
            foreach (var it in sc.objects) { GameObject g; if (tree.Objects.TryGetValue(it.id, out g) && g != null) prefabActive[g] = it.active; }
            ApplyMatching();
            // MatchLine usa el material UI-Add del bundle (shader UI/Additive: Blend One One; typetree: unico Image con material propio); los frames PNG son blanco sobre negro opaco
            var ml = top.Find("ScrollerCanvas/MatchLine"); var sh = Shader.Find("BBPC/UIAdditive");
            if (ml != null && sh != null && ml.TryGetComponent<Image>(out var mli)) mli.material = new Material(sh); else Debug.LogWarning("[BBPC.TeamVs] MatchLine: sin shader BBPC/UIAdditive");
            var tt = top.Find("Canvas30/CancelObject/TimeText"); timeText = tt != null ? tt.GetComponent<Text>() : null; start = Time.realtimeSinceStartup;
            RecoveredShopDialogs.Wire(top.Find("Canvas30/CancelObject/CancelButton"), OnCancel);
            var rb = top.Find("Canvas30/ReturnButton"); if (rb != null) rb.gameObject.SetActive(false); // InitUI
            Debug.Log("[BBPC.TeamVs] Tracker battle_mode/matching_page/enter; pantalla de emparejamiento montada (TimeText=" + (timeText != null) + ")");
        }

        // Diagnostico: ancho del rect de MatchText (local, tras la escala 0,8 de CancelObject) frente al ancho que pide el texto, y ancho/alto del canvas (RecoveredCanvasScaler, ref 828x1792 match=1).
        private void LogMatchText()
        {
            var mt = top != null ? top.Find("Canvas30/CancelObject/MatchText") : null; var t = mt != null ? mt.GetComponent<Text>() : null; var cv = top != null ? top.Find("Canvas30") as RectTransform : null; if (t == null) return;
            var rt = (RectTransform)mt; var gs = t.GetGenerationSettings(new Vector2(100000f, rt.rect.height));
            Debug.Log("[BBPC.TeamVs] MatchText rect=" + rt.rect.width.ToString("0") + "x" + rt.rect.height.ToString("0") + " preferredW(1 linea)=" + t.cachedTextGeneratorForLayout.GetPreferredWidth(t.text, gs) / t.pixelsPerUnit + " canvasRect=" + (cv != null ? cv.rect.width.ToString("0") + "x" + cv.rect.height.ToString("0") : "?") + " scaleCancelObj=" + (mt.parent != null ? mt.parent.localScale.x.ToString("0.##") : "?") + " font=" + (t.font != null ? t.font.name : "null") + " size=" + t.fontSize + " texto=" + t.text);
        }

        // Estado inicial del Animator raiz "Loading": clip Matching (claves m_IsActive en t=0 sobre rutas relativas a la raiz del prefab). Se guarda el valor previo del prefab de cada ruta.
        private void ApplyMatching()
        {
            if (anim == null || anim.clips == null) return;
            foreach (var c in anim.clips)
            {
                if (c.name != "Matching" || c.tracks == null) continue;
                foreach (var tr in c.tracks)
                {
                    if (tr.prop != "m_IsActive" || tr.v == null || tr.v.Length == 0) continue;
                    var tg = top.Find(tr.path); if (tg == null) continue; bool pa; initial[tr.path] = prefabActive.TryGetValue(tg.gameObject, out pa) ? pa : tg.gameObject.activeSelf; // valor del prefab (el builder activa los objetos al final) tg.gameObject.SetActive(tr.v[0] > 0.5f);
                }
            }
        }

        // Transicion Matching -> Loading (condicion del Animator): lo que solo animaba Matching vuelve al valor del prefab; el clip Loading (rootPlayer) hace el resto.
        private void BeginLoading(TvRoom room)
        {
            if (loadingShown) return; loadingShown = true;
            foreach (var kv in initial)
            {
                bool inLoading = false; foreach (var lc in anim.clips) if (lc.name == "Loading" && lc.tracks != null) foreach (var lt in lc.tracks) if (lt.path == kv.Key && lt.prop == "m_IsActive") inLoading = true;
                if (inLoading) continue; var tg = top.Find(kv.Key); if (tg != null) tg.gameObject.SetActive(kv.Value);
            }
            if (rootPlayer != null) rootPlayer.PlayState("Loading"); else Debug.LogWarning("[BBPC.TeamVs] sin animator raiz Loading");
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            stage = room.stage; // stage propio del IN 1040 (TeamVSDataProvider: titulo/artista/portada de la sala, no del catalogo)
            if (stage == null && fe.Services.Catalog != null && fe.Services.Catalog.items != null) foreach (var it in SongCatalog.Enumerate(fe.Services.Catalog.items)) if (it.stage != null && it.stage.sid == room.sid && (string.IsNullOrEmpty(room.aid) || it.stage.aid == room.aid)) { stage = it.stage; break; }
            helper = RecoveredVsLoading.Helper(fe, transform, stage, 1021);
            FillSong();
            var pig = top.Find("Canvas10/PlayerInfo/PlayerInfoGroup");
            for (int i = 0; i < cells.Length && pig != null; i++)
            {
                var r = pig.Find("LoadingPlayerInfo" + i); if (r == null) continue;
                var c = new Cell { root = r, queue = r.Find("Parent/BFCover/RoleQueue"), loading = r.Find("Parent/Loading"), indicator = r.Find("Parent/BFCover/LoadingIndicator"), nameBox = r.Find("Parent/NameBoxComponent"), rankEffect = r.Find("Parent/Rank/RankEffectController"), rankImage = r.Find("Parent/Rank/RankImageComponent") };
                c.progress = c.loading != null && c.loading.Find("Progress") != null ? c.loading.Find("Progress").GetComponent<Image>() : null;
                var pt = r.Find("Parent"); c.parentImg = pt != null ? pt.GetComponent<Image>() : null; var bf = r.Find("Parent/BFCover"); c.coverImg = bf != null ? bf.GetComponent<Image>() : null;
                var nt = r.Find("Parent/NameBoxComponent/NameParent/NameText"); c.nameText = nt != null ? nt.GetComponent<Text>() : null; cells[i] = c;
                if (c.loading != null) c.loading.gameObject.SetActive(false); // Awake: SetSliderValue(null)
            }
            foreach (var p in room.players) { if (p == null || p.team_vs == null) continue; int k = 2 * p.team_vs.position + (p.team_vs.faction == 0 ? 0 : 1); if (k >= 0 && k < cells.Length && cells[k] != null) Refresh(cells[k], p); }
            RecoveredSoundManager.StopBGM(); // Start: StopBGM
            Debug.Log("[BBPC.TeamVs] loading: cancion=" + (stage != null ? stage.title : "?(" + room.sid + ")") + " celdas=" + room.players.Length);
        }

        // VSSongCell.RefreshData (igual que OnlineVSLoadEffect): titulo, artista, dificultad, estilo de borde y portada.
        private void FillSong()
        {
            var t = top.Find("Canvas10/VSSongCell"); if (t == null || stage == null) return;
            Action<string, string> txt = (n, v) => { var c = t.Find(n); if (c != null && c.TryGetComponent<Text>(out var x)) x.text = v ?? ""; };
            txt("SongText", stage.title); txt("ArtistText", stage.artist);
            var d = t.Find("DifficultyText"); if (d != null && d.TryGetComponent<Text>(out var dt)) { d.gameObject.SetActive(true); RecoveredDifficultyStyles.ApplyLabel(dt, stage.CurrentDifficulty); }
            var bd = t.Find("BorderImage"); RecoveredDifficultyStyle ds;
            if (bd != null && bd.TryGetComponent<Image>(out var bi) && RecoveredDifficultyStyles.TryGet(stage.CurrentDifficulty, out ds)) { var spr = RecoveredUiBuilder.Asset<Sprite>(RecoveredDifficultyStyles.Data, ds.resourceId); if (spr != null) bi.sprite = spr; }
            var cover = t.Find("CoverIcon"); if (cover == null || stage.cover == null) return;
            var b = cover.GetComponent<RecoveredCoverBinding>() ?? cover.gameObject.AddComponent<RecoveredCoverBinding>(); cover.gameObject.SetActive(true);
            if (cover.TryGetComponent<RawImage>(out var ri)) b.Bind(covers, stage.cover, ri, null); else if (cover.TryGetComponent<Image>(out var ci)) b.BindSprite(covers, stage.cover, ci);
        }

        // PlayerInfoCell.RefreshUserData
        private void Refresh(Cell c, TvPlayer p)
        {
            var inner = p.player; bool has = inner != null && inner.user != null && inner.rank_info != null; c.has = has; if (!has) return;
            var u = inner.user; var rk = inner.rank_info;
            string guild = u.guild != null ? u.guild.guild_name : null;
            RecoveredNameBox.Bind(c.nameBox, covers, u.name_box, u.screen_name, guild, false);
            if (c.nameText != null) c.nameText.color = p.self ? new Color(0f, 1f, 0f, 1f) : Color.white;
            int shown = RecoveredParticleBuilder.ForcedRank(rk.rank); // BBPC_FORCE_RANK (solo Development Build): 800+ para ver GodImage y sus rayos en la sala simulada
            RecoveredNameBox.ApplyRank(c.rankImage, shown, rk.level, rk.rank_num);
            if (c.rankEffect != null && shown > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(c.rankEffect, shown, 80f); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVs] RankEffect: " + e.Message); } }
            helper.StartCoroutine(RolesFlow(c, new RecoveredBattlePlayer { user = u, rank_info = rk }));
        }

        private IEnumerator RolesFlow(Cell c, RecoveredBattlePlayer bp)
        {
            var rl = RecoveredVsLoading.RolesOf(bp); if (rl.Count > 1) rl = rl.GetRange(0, 1); /* TeamVSLoadingPresenter.LoadRolesData -> VSRoleAsset.LoadFirstPrefabs: solo el primer rol (VSTeamRolesManager.LoadRolesFirstPrefabAsync(model[0])) */ float tr = Time.realtimeSinceStartup; Debug.Log("[BBPC.TeamVs] roles " + bp.user.screen_name + ": " + rl.Count + " rid0=" + (rl.Count > 0 && rl[0] != null ? rl[0].rid : "null"));
            yield return helper.LoadRoles(c.queue, rl, null);
            Debug.Log("[BBPC.TeamVs] roles " + bp.user.screen_name + " listos en " + (Time.realtimeSinceStartup - tr).ToString("0.0") + " s; actores=" + (c.queue != null ? c.queue.GetComponentsInChildren<SpriteRenderer>().Length : -1));
            if (this == null || c.queue == null) yield break;
            if (c.indicator != null) c.indicator.gameObject.SetActive(false); // SetRoles: loadingIndicator off
            yield return null; yield return null; FitRole(c);
        }

        // PlayerInfoCell.SetRoles: el primer rol se escala a referencedSize (px de canvas) y se compensa la posicion con extents.y*(1-escala).
        private void FitRole(Cell c)
        {
            Transform group = null; foreach (Transform t in c.queue) if ((t.name == "Single" || t.name == "Couple" || t.name == "Triple") && t.gameObject.activeSelf) group = t;
            if (group == null || group.childCount == 0) return;
            var slot0 = group.Find(group.name == "Single" ? "SingleMiddle" : group.name == "Couple" ? "CoupleLeft" : "TripleMiddle"); if (slot0 == null || slot0.childCount == 0) return; var actor = slot0.GetChild(0);
            var srs = actor.GetComponentsInChildren<SpriteRenderer>(); if (srs.Length == 0) return;
            var bounds = srs[0].bounds; foreach (var sr in srs) bounds.Encapsulate(sr.bounds);
            var cam = fe.PortraitCamera; var cv = c.root.GetComponentInParent<Canvas>(); if (cam == null || cv == null) return;
            var a = cam.WorldToScreenPoint(bounds.center - bounds.extents); var b = cam.WorldToScreenPoint(bounds.center + bounds.extents);
            float size = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y)); if (size <= 0.01f) return;
            float fit = cv.rootCanvas.scaleFactor * ReferencedSize / size; string slots = ""; foreach (Transform sl in group) { var cr = sl.GetComponentsInChildren<SpriteRenderer>(); slots += sl.name + "(x=" + sl.localPosition.x.ToString("0.#") + ",n=" + sl.childCount + ",sr=" + cr.Length + ") "; }
            Debug.Log("[BBPC.TeamVs] FitRole " + c.root.name + " grupo=" + group.name + " " + slots + "px0=" + size.ToString("0.#") + " s=" + fit.ToString("0.###") + " canvasScale=" + cv.rootCanvas.scaleFactor + " actor=" + actor.name);
            // Diagnostico Couple/Triple: grupo (escala/pos) + por slot (pos local, escala mundo, hijo: pos local y centro de pantalla de sus sprites) frente al marco BFCover (centro/ancho en pantalla).
            var cov = group.parent != null ? group.parent.parent : null; if (cov != null && cov is RectTransform) { var cc = new Vector3[4]; ((RectTransform)cov).GetWorldCorners(cc); var ca = cam.WorldToScreenPoint(cc[0]); var cb = cam.WorldToScreenPoint(cc[2]); slots += "| marco=" + cov.name + " x[" + ca.x.ToString("0") + "," + cb.x.ToString("0") + "] "; }
            slots += "| grupo lp=" + group.localPosition + " ls=" + group.localScale + " "; foreach (Transform sl in group) { var cr = sl.GetComponentsInChildren<SpriteRenderer>(); if (cr.Length == 0) continue; var bb = cr[0].bounds; foreach (var q in cr) bb.Encapsulate(q.bounds); var sa = cam.WorldToScreenPoint(bb.min); var sb = cam.WorldToScreenPoint(bb.max); slots += sl.name + "{lp=" + sl.localPosition + " lossy=" + sl.lossyScale.x.ToString("0.###") + " px[" + sa.x.ToString("0") + "," + sb.x.ToString("0") + "]} "; }
            Debug.Log("[BBPC.TeamVs] FitRoleDiag " + c.root.name + " " + slots);
            RecoveredWorldBossRoomEnd.ApplyFit(actor, fit, bounds.extents.y);
        }

        private void DumpCells()
        {
            for (int i = 0; i < cells.Length; i++)
            {
                var c = cells[i]; if (c == null) { Debug.Log("[BBPC.TeamVs] celda " + i + " no encontrada"); continue; }
                if (i == 0 || i == 1) { var sr0 = c.queue != null ? c.queue.GetComponentInChildren<SpriteRenderer>() : null; string cvs = ""; for (var a2 = c.queue; a2 != null; a2 = a2.parent) { var cc = a2.GetComponent<Canvas>(); if (cc != null) cvs += a2.name + "(order=" + cc.sortingOrder + ",override=" + cc.overrideSorting + ",mode=" + cc.renderMode + ") "; var sg = a2.GetComponent<SortingGroup>(); if (sg != null) cvs += a2.name + "[SG=" + sg.sortingOrder + "] "; }
                    Debug.Log("[BBPC.TeamVs] celda " + i + " rol: sr=" + (sr0 != null) + (sr0 != null ? " srOrder=" + sr0.sortingOrder + " layer=" + sr0.gameObject.layer + " layerName=" + sr0.sortingLayerName + " bounds=" + sr0.bounds.center + "/" + sr0.bounds.size + " camLayerMask=" + (fe.PortraitCamera.cullingMask & (1 << sr0.gameObject.layer)) + " vp=" + fe.PortraitCamera.WorldToViewportPoint(sr0.bounds.center) : "") + " canvases: " + cvs + " cellRootLayer=" + c.root.gameObject.layer); }
                string off = ""; for (var a = c.root; a != null; a = a.parent) if (!a.gameObject.activeSelf) off += a.name + ",";
                var pt = c.root.Find("Parent"); var rt = pt as RectTransform; var rr = c.root as RectTransform;
                Debug.Log("[BBPC.TeamVs] celda " + i + " has=" + c.has + " rootActive=" + c.root.gameObject.activeInHierarchy + " inactivos=" + off + " rootRect=" + (rr != null ? rr.rect.ToString() + " pos=" + rr.anchoredPosition : "-") + " parentActive=" + (pt != null && pt.gameObject.activeSelf) + " parentPos=" + (rt != null ? rt.anchoredPosition.ToString() + " rect=" + rt.rect : "-") + " scale=" + (pt != null ? pt.lossyScale.x.ToString("0.###") : "-"));
            }
        }

        private void SetProgress(int pct)
        {
            foreach (var c in cells) { if (c == null || !c.has) continue; if (c.loading != null) c.loading.gameObject.SetActive(true); if (c.progress != null) c.progress.fillAmount = Mathf.Clamp(pct, 0, 100) / 100f; }
        }

        private void Update()
        {
            if (!matching || timeText == null) return; // mm:ss desde el inicio del emparejamiento
            timeText.text = TimeSpan.FromSeconds(Time.realtimeSinceStartup - start).ToString(@"mm\:ss");
        }

        // TeamVSLoadingPresenter.CancelMatch (Ghidra 0x2B48DB4): SE_Tap, boton desactivado, Text oculto, indicador, SendCancelMatch (WS 1034 {battle_id:0}), volver a Prepare + GET teamvs/info.
        private void OnCancel()
        {
            if (cancelling || finished) return; cancelling = true;
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            Debug.Log("[BBPC.TeamVs] Tracker battle_mode/matching_page/click_cancel");
            var cb = top.Find("Canvas30/CancelObject/CancelButton");
            if (cb != null) { if (cb.TryGetComponent<Button>(out var b)) b.enabled = false; var t = cb.GetComponentInChildren<Text>(true); if (t != null) t.gameObject.SetActive(false); var li = cb.Find("LoadingIndicator"); if (li != null) li.gameObject.SetActive(true); }
            StartCoroutine(CancelFlow());
        }

        private IEnumerator CancelFlow()
        {
            Debug.Log("[BBPC.TeamVs] dry-run WS OUT 1034 RoomMatchCancel need_ack payload={\"battle_id\":0} (no enviado); IN 1 ack(1034); WS cerrado por el servidor");
            yield return new WaitForSecondsRealtime(0.5f); // ack ~0,2 s en el log real (#2649 -> #2654)
            matching = false;
            if (RecoveredTeamVsPrepare.SimFile == null) { string b = null; yield return fe.Services.FetchObserved(RecoveredReadContracts.TeamVsInfo, v => b = v, new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() } }); Debug.Log("[BBPC.TeamVs] GET teamvs/info tras cancelar (" + (b != null ? b.Length : 0) + " B)"); }
            else Debug.Log("[BBPC.TeamVs] GET teamvs/info tras cancelar (simulador: omitido)");
            Close();
        }

        private void Close() { finished = true; if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); } if (Current == this) Current = null; Destroy(gameObject); }
        private void OnDestroy() { if (Current == this) Current = null; if (tree != null && tree.Root != null) Destroy(tree.Root); }
    }
}
