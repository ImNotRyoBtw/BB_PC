using System;
using System.Collections;
using System.IO;
using UnityEngine;
using System.Collections.Generic;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // BossFight (modo cooperativo, 3 jugadores vs jefe). Fase 1: BossFightButtonEventHandler -> OnlineGameHelper.CreateOnlineGame(GameStartInfo.BossFight.Room)
    // -> BossFightManager.TryHostGameRoomAsync (POST bossfight/create {client_id,season_id}) -> TryInitBossFightRoomFromServerResponse (WSConnect room_id+battle_id, WSConfirm)
    // -> Transition (ArenaTransition) -> escena BossFightPrepare (= level13 de data.unity3d, pack b055f16b... generado con tools\uipack\level_to_pack.py).
    // Salir: ReturnButton -> POST bossfight/quit {client_id,season_id,room_id,is_invite:false}. Respuestas reales grabadas en _mcp_data\server_replies\.
    public sealed class RecoveredBossFight : MonoBehaviour
    {
        public const string Pack = "b055f16b7a01c3d9e2840f5a6b7c8d9e";
        public const string RouteCreate = "/beatmusic/battle/bossfight/create", RouteInfo = "/beatmusic/battle/bossfight/info", RouteJoin = "/beatmusic/battle/bossfight/join",
            RouteQuit = "/beatmusic/battle/bossfight/quit", RouteReward = "/beatmusic/battle/reward"; // V4_2 #2478: type 4 va por battle/reward (no existe bossfight/reward)
        public const string LoadPack = "b055f16c1d2e3a4b5c6d7e8f9a0b1c2d"; // BossFightLoading (level14/31): Canvas10 + Canvas30 (CancelObject)
        public const string RouteGodSlayingCreate = "/beatmusic/battle/godslaying/create";
        // Respuesta real grabada de godslaying/create (V4:1466, sanitizada; _mcp_data\server_replies\v4_godslaying_create.json). Se usa SOLO en dry-run (por defecto): no se envia el POST y la sala se monta con la respuesta grabada, sin WS/UDP.
        private const string RecordedGodSlayingCreate = "{\"status\":1,\"data\":{\"room\":{\"id\":\"gsJ4R6AH\",\"battle_id\":1,\"utoken\":\"gsJ4R6AH_1\",\"version\":0},\"ws_url\":\"wss://api.makeawesomeapps.com/ws/godslaying?ws_id=gsJ4R6AH\",\"udp_servers\":[{\"host\":\"la1.udp.makeawesomeapps.com\",\"ip\":\"165.154.135.58\",\"port\":5566}],\"udp_timeout\":500,\"sync_timeout\":3000}}";
        private bool godSlaying, godDry; private string guildId, joinRoom;
        // Aceptar 951 (app_location 7): BossFightManager.TryPostJoinGameRoomRequest = POST bossfight/join {client_id,season_id,room_id}; respuesta = BossFightRoomModel igual que create. Solo con BBPC_BOSS_MATCH_REAL=1.
        public static void OpenJoin(RecoveredFrontend frontend, string roomToken)
        {
            if (Current != null) { Debug.Log("[BBPC.Boss] join ignorado: ya hay sala"); return; }
            var go = new GameObject("BBPC.BossFight"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredBossFight>(); c.fe = frontend; c.joinRoom = roomToken; Current = c; c.StartCoroutine(c.Create());
        }
        private const int LoadOrder10 = 300, LoadOrder30 = 310, AppLoc = 7; // AppLocation.VSBossFight = 7 (dump.cs; V4_2 #1160)
        private const int SceneOrder = 40, HudOrder = 46;
        public static RecoveredBossFight Current { get; private set; }
        // Lista blanca de escrituras del modo (la usa RecoveredServiceClient.PostJson junto a RecoveredReadContracts.IsAllowedWrite).
        public static bool IsAllowed(string route) { return route == RouteCreate || route == RouteJoin || route == RouteInfo || route == RouteQuit || route == RouteGodSlayingCreate || route == RecoveredFriendsDialog.RouteGodSlayingQuit; } // godslaying/quit: lista blanca, pero solo se envia con RecoveredNetPolicy (dry-run por defecto)

        [Serializable] public class Img { public string[] urls; public string uri; }
        [Serializable] public class Anim { public string url; public string md5; }
        [Serializable] public class Boss { public string rid; public int type; public int rarity; public int rarity_v2; public string title; public Img icon, head_icon, head_icon_dark; public Anim animation; }
        [Serializable] public class Info { public Boss[] bosses; public string description; public long refresh_ts; }
        [Serializable] public class Room { public string id; public int battle_id; public string utoken; public int version; }
        [Serializable] public class Udp { public string host, ip; public int port; }
        [Serializable] public class Data { public Room room; public string ws_url; public Info boss_fight; public Udp[] udp_servers; public int udp_timeout, sync_timeout; }
        [Serializable] public class Env { public int status, err_code; public string message; public Data data; }

        // IN 1010 (PlayerJoin) / estados de sala: payload.room.players = 3 ranuras (null = vacia). Log real: server_replies\bossfight_ws_real.log.
        public class SlotPlayer { public RecoveredServerUser user; public int relation; public RecoveredBattleRank rank_info; }
        public class SlotBoss { public int duty, status, online, hit_type, latency_type, faction; }
        public class Slot { public SlotPlayer player; public SlotBoss boss_fight; }
        public class WsRoom { public string id; public int battle_id, version; public Slot[] players; }
        public class WsEvent { public int request_type, status; }
        public class WsPayload { public WsRoom room; public WsEvent event_detail; }
        public class WsMsg { public int type; public string token, auid, player_id; public WsPayload payload; }

        private Action onCreated; private RecoveredFrontend fe; private RecoveredUiTree scene, bg, hud; private RecoveredRoomSocket sock; private Env env; private bool leaving; private Slot[] lastPlayers; private RecoveredCoverCache covers; private readonly List<GameObject>[] actors = { new List<GameObject>(), new List<GameObject>(), new List<GameObject>(), new List<GameObject>() }; private readonly int[] roleGen = new int[4]; private readonly string[] roleSig = new string[4]; // idx 3 = MiddleCell de la pantalla de busqueda
        private RecoveredUiTree matchTree10, matchTree30; private Text matchTime; private float matchStart; private bool matchOpen, matchReal, cancelling; private int battleId;
        private Transform Parent { get { return fe.Navigation.Pages[MainPage.Versus].Root.transform; } }

        // Clic en BossFightButton (SeasonPanel).
        public static void Open(RecoveredFrontend frontend, Action onCreated = null)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.BossFight"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredBossFight>(); c.fe = frontend; c.onCreated = onCreated; Current = c; c.StartCoroutine(c.Create());
        }

        // GameStartInfo.BossFight.GuildGodSlayingRoom (CreateGuildGameRoomDialog "Slay God"): BossFightManager.TryHostGuildGodSlayingGameRoomAsync (Ghidra 0x2980DF4) = PrepareRequestGameRoomInfo + TryPostCreateGuildGodSlayingGameRoomRequest
        // (POST godslaying/create {client_id, season_id, guild_id}) y la MISMA escena BossFightPrepare (BossFightPreparePresenter); WS /ws/godslaying; salida = godslaying/quit (ExitGameRoomIfPossible).
        public static void OpenGuildGodSlaying(RecoveredFrontend frontend, string guild, Action onCreated = null)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.BossFight"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredBossFight>(); c.fe = frontend; c.onCreated = onCreated; c.godSlaying = true; c.guildId = guild; Current = c; c.StartCoroutine(c.Create());
        }

        private IEnumerator Create()
        {
            var s = fe.Services;
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + (s.Season != null ? s.Season.season_id : 0) + "}";
            string resp = null;
            string simDir = Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_BOSS_SIM") == "1" ? Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim") : null; // solo Dev: sala simulada con la respuesta grabada (sin POST ni WS)
            if (godSlaying)
            {
                body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + (s.Season != null ? s.Season.season_id : 0) + ",\"guild_id\":" + RecoveredRenameDialog.Quote(guildId) + "}";
                godDry = !RecoveredNetPolicy.SendUnverified("BBPC_GODSLAYING_REAL");
                if (godDry) { Debug.Log("[BBPC.GuildRoom] POST " + RouteGodSlayingCreate + " (dry-run, NO enviado; sala con la respuesta grabada V4:1466) body=" + body); resp = RecordedGodSlayingCreate; }
                else { Debug.Log("[BBPC.GuildRoom] POST " + RouteGodSlayingCreate + " (REAL, BBPC_GODSLAYING_REAL) body=" + body); yield return s.PostBossAction(RouteGodSlayingCreate, body, v => resp = v); }
            }
            else
            if (joinRoom != null)
            {
                body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + (s.Season != null ? s.Season.season_id : 0) + ",\"room_id\":" + RecoveredRenameDialog.Quote(joinRoom) + "}";
                Debug.Log("[BBPC.Boss] POST " + RouteJoin + " (REAL, BBPC_BOSS_MATCH_REAL) body=" + body);
                yield return s.PostBossAction(RouteJoin, body, v => resp = v);
            }
            else
            if (!string.IsNullOrEmpty(simDir)) resp = File.ReadAllText(Path.Combine(simDir, "bossfight_create_real.json")); else
            yield return s.PostBossAction(RouteCreate, body, v => resp = v);
            createResp = resp;
            try { if (resp != null) env = JsonUtility.FromJson<Env>(resp); } catch (Exception e) { Debug.LogWarning("[BBPC.Boss] respuesta ilegible: " + e.Message); }
            if (resp != null) { try { File.WriteAllText(Path.Combine(Application.persistentDataPath, "bossfight_create.json"), resp); } catch { } }
            if (env == null || env.status != 1 || env.err_code != 0 || env.data == null || env.data.room == null || string.IsNullOrEmpty(env.data.room.id))
            {
                Debug.LogWarning("[BBPC.Boss] create fallo err_code=" + (env == null ? -1 : env.err_code));
                RecoveredTipsDialog.ShowServerError(fe, Parent, env != null ? env.message : null); Destroy(gameObject); yield break; // ServerException(err_code, message) -> ExceptionHelper.CreateAlertDialog(message); sin respuesta/ilegible -> vs_network_error
            }
            battleId = env.data.room.battle_id;
            if (!string.IsNullOrEmpty(simDir) && lastPlayers == null) lastPlayers = RecoveredBossFightBattle.SimPrepareSlots(fe); // sala simulada: los 3 jugadores del IN 1040 grabado (sanitizados)
            Debug.Log("[BBPC.Boss] sala " + env.data.room.id + " battle_id=" + env.data.room.battle_id + " bosses=" + (env.data.boss_fight != null && env.data.boss_fight.bosses != null ? env.data.boss_fight.bosses.Length : 0));
            if (string.IsNullOrEmpty(simDir) && !godDry) RecoveredWebSocket.SetLocation(godSlaying ? 12 : AppLoc, 1, env.data.room.id); // AppLocation 12 = godslaying (GuildJoinGame case 12)
            if (onCreated != null) { try { onCreated(); } catch (Exception ex) { Debug.LogWarning("[BBPC.Boss] onCreated: " + ex.Message); } } // CreateWithInvitationHandler: tras crear la sala, GetInviteRequest -> WSSendFriendGameInvite
            var u = env.data.udp_servers != null && env.data.udp_servers.Length > 0 ? env.data.udp_servers[0] : null;
            if (string.IsNullOrEmpty(simDir) && !godDry) { sock = RecoveredRoomSocket.Open(s, env.data.ws_url, env.data.room.id, env.data.room.battle_id, u != null ? u.ip : null, u != null ? u.port : 0);
            if (sock != null) sock.Received += OnWs; }
            RecoveredArenaTransition.Play(fe, Parent, () => { try { OpenPrepare(); } catch (Exception ex) { Debug.LogWarning("[BBPC.Boss] Prepare fallo: " + ex); StartCoroutine(Leave()); } });
        }

        // Mensajes IN del WS de modo: se registran completos (evidencia para el parseo por tipo; no hay log real del original para bossfight).
        private void OnWs(string m)
        {
            Debug.Log("[BBPC.Boss] WS IN " + (m != null && m.Length > 300 ? m.Substring(0, 300) : m));
            WsMsg w = null; try { w = SongCatalog.Read<WsMsg>(m); } catch (Exception e) { Debug.LogWarning("[BBPC.Boss] WS ilegible: " + e.Message); }
            if (w != null && w.payload != null && w.payload.room != null && w.payload.room.players != null && (env == null || w.payload.room.id == env.data.room.id)) { lastPlayers = w.payload.room.players; if (hud != null) ShowSlots(lastPlayers); }
            try { File.AppendAllText(Path.Combine(Application.persistentDataPath, "bossfight_ws.log"), m + "\n"); } catch { }
            if (w == null || env == null) return;
            if (w.type == 1070 || w.type == 1011) { DismissRoom(w.type == 1070 ? "vs_room_has_left" : "vs_game_Interrupted_title", w.type == 1070 ? "Room owner has left" : "Game Disconnected"); return; } // BossFightWSMessageHandler.HandleWSEvent 0x2C12F60 (0x42e / 0x3f3): StopCurrentTransition + DismissGameRoom(I18N)
            if (w.type == 1111 && RecoveredBossFightBattle.Current == null) { Debug.Log("[BBPC.Boss] IN 1111 CommonNotify en Prepare (CurrentLocation==1): el original retorna sin hacer nada"); return; }
            // IN 1036 (cambio de estado de un jugador): el payload NO trae la lista de jugadores (run2 bossfight_ws.log), solo event_detail.status + auid/player_id del emisor.
            // BossFightManager actualiza el estado de ese jugador en su diccionario (DictionaryReplaceEvent -> Prepare refresca estado/botones; 0x40c en Start b__19_3).
            if (w.type == 1036 && w.payload != null && w.payload.event_detail != null && w.payload.room != null && w.payload.room.id == env.data.room.id && lastPlayers != null)
            {
                bool hit = false;
                foreach (var sl in lastPlayers) { var u = sl != null && sl.player != null ? sl.player.user : null; if (u == null || sl.boss_fight == null) continue; if ((!string.IsNullOrEmpty(w.auid) && u.auid == w.auid) || (!string.IsNullOrEmpty(w.player_id) && u.player_id == w.player_id)) { sl.boss_fight.status = w.payload.event_detail.status; hit = true; } }
                Debug.Log("[BBPC.Boss] IN 1036 status=" + w.payload.event_detail.status + " de " + w.player_id + (hit ? "" : " (jugador no encontrado en la sala)"));
                if (hit && hud != null) ShowSlots(lastPlayers);
            }
            // battle_id de la sala de espera (1010/1032/1034/1180 llevan room.battle_id; tras una partida sube a 2: V4_2 #2470). Los IN con otro token (sala de batalla b4MKNYC) no cuentan.
            if (w.payload != null && w.payload.room != null && w.payload.room.id == env.data.room.id && w.payload.room.battle_id > 0) battleId = w.payload.room.battle_id;
            int rq = w.type == 1 && w.payload != null && w.payload.event_detail != null ? w.payload.event_detail.request_type : 0;
            if (rq == 1032 && matchOpen && matchTree10 == null) OnMatchAck();
            else if (rq == 1034 && cancelling) OnCancelAck();
            else if (w.type == 1040)
            {
                // IN 1040 = sala de batalla encontrada (V4_2 #1204). Real solo con BBPC_BOSS_MATCH_REAL=1 (matchReal): carga 1041, 1042, partida (sin UDP de golpes), 1130/1132/1131, 1180.
                // Invitado (entro con OpenJoin = bossfight/join real): el host dispara 1032 y el invitado recibe el 1040 sin haber pulsado Battle; monta la pantalla de carga como lo hace el host tras el ack del 1032.
                bool guestReal = joinRoom != null && sock != null && !matchOpen;
                if (!matchReal && !guestReal) Debug.LogWarning("[BBPC.Boss] IN 1040 recibido con el flag apagado (no deberia pasar): ignorado");
                else if (cancelling) Debug.LogWarning("[BBPC.Boss] IN 1040 durante la cancelacion: ignorado");
                else if (RecoveredBossFightBattle.Current == null)
                {
                    if (guestReal) { matchOpen = true; matchReal = true; Debug.Log("[BBPC.Boss] invitado: IN 1040 del host -> carga de la partida"); try { ShowMatching(); } catch (Exception e) { Debug.LogWarning("[BBPC.Boss] pantalla de carga (invitado) fallo: " + e); CloseMatching(); } }
                    RecoveredBossFightBattle.RealStart(fe, this, sock, m);
                }
            }
            else if (w.type == 1180 && awaitNext) { awaitNext = false; nextRoom = w.payload != null ? w.payload.room : null; gotNext = true; }
            else if (RecoveredBossFightBattle.Current != null) RecoveredBossFightBattle.Current.OnWs(w.type, rq, m);
        }

        // BossFightWSMessageHandler.DismissGameRoom(message) (0x2C13854): ChangeLocation(-1), CreateAlertDialog(message) sin callback, BossFightManager.ExitGameRoom (cierra el WS) y ArenaTransition -> pestana principal.
        // La alerta cuelga de fe.transform (no de la sala): sigue visible sobre la pestana tras destruir la sala.
        private bool dismissed;
        internal void DismissRoom(string key, string fallback) { DismissRoomText(RecoveredLocalization.Text(key, fallback)); }
        internal void SocketLost() { DismissRoomText(null); } // dialogo de partida interrumpida ya mostrado (OnlineVsDialogHelper): sale de la sala
        internal void DismissRoomText(string msg)
        {
            if (dismissed) return; dismissed = true; var f = fe; var self0 = this;
            Debug.LogWarning("[BBPC.Boss] DismissGameRoom: " + msg); if (RecoveredBossFightBattle.Current != null) RecoveredBossFightBattle.Current.RoomGone();
            if (sock != null) { sock.Close(); sock = null; }
            RecoveredWebSocket.SetLocation(RecoveredWebSocket.TabAppLocation, 1, "");
            if (msg != null) RecoveredTipsDialog.Show(f, f.transform, msg, null, null, false, 2200);
            RecoveredArenaTransition.Play(f, f.transform, () => { if (self0 != null) Destroy(self0.gameObject); });
        }

        // ---- Partida real (RecoveredBossFightBattle.real): salida/errores. El WS de sala usa token = sala de batalla durante la partida y vuelve al de espera con IN 1180 (V4_2 #2470).
        private bool awaitNext, gotNext; private WsRoom nextRoom;
        internal void RealAbort()
        {
            if (sock != null && env != null) { sock.SetRoomToken(env.data.room.id); RecoveredWebSocket.SetLocation(AppLoc, 1, env.data.room.id); sock.SendLocation(AppLoc, 1); }
            ReturnFromBattle(null);
        }
        // GoToNextGame real: OUT 1180 {battle_id} need_ack con token de batalla -> IN 1180 (sala de espera, battle_id+1) -> Prepare.
        internal void RealNext(int battleRoomBattleId) { StartCoroutine(RealNextRoutine(battleRoomBattleId)); }
        private IEnumerator RealNextRoutine(int bid)
        {
            awaitNext = true; gotNext = false; nextRoom = null;
            if (sock != null) { Debug.Log("[BBPC.Boss] REAL OUT 1180 {battle_id:" + bid + "} need_ack"); sock.Send(1180, "{\"battle_id\":" + bid + "}", true); }
            float t0 = Time.realtimeSinceStartup; while (!gotNext && Time.realtimeSinceStartup - t0 < 10f && sock != null && !sock.ClosedByRemote) yield return null;
            awaitNext = false;
            if (!gotNext) Debug.LogWarning("[BBPC.Boss] sin IN 1180 en 10 s: vuelvo a Prepare igualmente");
            if (sock != null && env != null) { sock.SetRoomToken(nextRoom != null && !string.IsNullOrEmpty(nextRoom.id) ? nextRoom.id : env.data.room.id); RecoveredWebSocket.SetLocation(AppLoc, 1, env.data.room.id); sock.SendLocation(AppLoc, 1); }
            ReturnFromBattle(nextRoom);
        }

        private RecoveredUiTree Build(string sceneName, int order) { return Build(Pack, sceneName, order); }
        private RecoveredUiTree Build(string packMd5, string sceneName, int order, Transform par = null)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = packMd5 });
            if (pack == null) throw new InvalidOperationException("pack BossFightPrepare ausente: " + RecoveredUiPacks.LastError);
            var sc = Array.Find(pack.scenes, x => x.name == sceneName);
            if (sc == null) throw new InvalidOperationException("escena " + sceneName + " ausente");
            var tree = RecoveredUiBuilder.Build(pack, sc, par != null ? par : Parent, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find(sceneName);
            if (cgo != null)
            {
                cgo.transform.SetParent(tree.Root.transform, false);
                if (cgo.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = order; }
                var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            }
            return tree;
        }

        // HolidaySpriteReplacer del prefab BossFightPrepare (mapeo del typetree): 1 BgImage, 2 Stage, 3 NameImage, 4 BgLightImage <- bossfight_top_bg/bottom_bg/center_bar/light_effect del background_pack del evento.
        private IEnumerator HolidaySpritesRoutine()
        {
            Dictionary<string, Sprite> sp = null; yield return RecoveredHolidaySprites.Load(fe, r => sp = r);
            if (sp == null || this == null || leaving) yield break;
            RecoveredHolidaySprites.Replace(sp, "bossfight_top_bg", Find(bg, "BgImage")); RecoveredHolidaySprites.Replace(sp, "bossfight_bottom_bg", Find(bg, "Stage"));
            RecoveredHolidaySprites.Replace(sp, "bossfight_center_bar", Find(bg, "NameImage")); RecoveredHolidaySprites.Replace(sp, "bossfight_light_effect", Find(scene, "BgLightImage"));
        }

        private void OpenPrepare()
        {
            scene = Build("Main Canvas", SceneOrder); bg = Build("BG Canvas", SceneOrder + 1); hud = Build("UI Canvas", HudOrder);
            // level13 Main Camera: SolidColor (0,0,0). Aqui la sala cuelga de la pagina VS: sin este fondo el panel se transparentaba por los huecos de bg_qian.
            var cam = new GameObject("BBPC.CameraClear", typeof(RectTransform), typeof(Image)); var cr = (RectTransform)cam.transform; cr.SetParent(scene.Find("Main Canvas").transform, false); cr.SetAsFirstSibling();
            cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one; cr.offsetMin = cr.offsetMax = Vector2.zero; cam.layer = cr.parent.gameObject.layer; cam.GetComponent<Image>().color = Color.black;
            Wire(hud, "ReturnButton", AskLeave); // BossFightPreparePresenter.__c -> OnlineVsDialogHelper.ExitInquiry: dialogo vs_ask_exit_room (ok/cancel); ok = ExitGameRoomIfPossible
            Wire(hud, "ReadyButton", () => { Debug.Log("[BBPC.Boss] guest_click_get_ready"); PressStatus(2); });
            Wire(hud, "CancelButton", () => { Debug.Log("[BBPC.Boss] guest_click_cancel_ready"); PressStatus(1); });
            Wire(hud, "BattleButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); StartMatch(); });
            Wire(hud, "ExplainButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); ShowWeeklyBosses(); }); // BosssfightModeInfoPresenter.<Awake>b__7_0: SE_Tap + WeeklyBossesDialog.RefreshData(bosses)
            WireRoomButtons();
            if (!weeklyShown) ShowWeeklyBosses(); // Start: si !HintTagHelper.IsWeeklyBossesShowed -> ShowWeeklyBossesDialog (flag estatico en memoria, HintTagHelper+0x61)
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            foreach (var n in new[] { "LoadingIndicator", "SpriteLoadingIndicator" }) { HideAll(scene, n); HideAll(hud, n); }
            HideVsPanelCanvases();
            Debug.Log("[BBPC.Boss] Prepare abierto");
            StartCoroutine(HolidaySpritesRoutine());
            StartCoroutine(CollectionRoutine());
            StartCoroutine(BossDisplayRoutine());
            if (lastPlayers != null) ShowSlots(lastPlayers); else if (godSlaying) ShowSlots(new Slot[3]); // sala de clan en dry-run: sin IN 1010 (no hay WS) las 3 ranuras vacias con su "+" (Clan Call)
        }

        // BosssfightModeInfoPresenter (Ghidra): RefreshCollectionText -> coleccion del jefe (GET role/collection {season_id, collection_id = season.bossfight_collection_id}; respuesta real LOG_NET_v3 #37 en server_replies/role_collection_bossfight_s28_LOG_NET_v3.json):
        // max = n de entradas, owned = entradas con count>0; BossClearButton.RefreshCollectionButton(max, owned): texto + " <color=#FFD015>owned/max</color>". receiveModels = entradas con reward.status==1 (0 bloqueado, 2 recibido en lo grabado);
        // GetRewardIfNeed -> GetReward(receiveModels[0]) = BossFightManager.GetReward {client_id, season_id, type=4 (RequireRewardType.BossFight), receive_id} (POST bossfight/reward, DRY-RUN: sin respuesta grabada) -> BossRewardDialog.Refresh(rewards[0], model.role).
        // NO portado: BossDisplayCell (rotacion de jefes con RoleDecorContainer), seasonalSelector, AssaultPresenter, WeeklyBossesDialog, dialogo remoto S28BossClearDialogRemote del CollectButton.
        public class ColRecv { public string receive_id; public RecoveredTaskReward reward; public int status; }
        public class ColItem { public int type, count; public string desc, open_url; public RecoveredServerRole role; public ColRecv reward; }
        public class ColData { public ColItem[] roles; } public class ColEnv { public int status; public ColData data; }
        // HolidayEventBossClearButton (Ghidra 0x294A640 Init / GetDescription / EventHandler): boton Holiday solo si boss_fight_entry.extra_collection_id (BossFightEntryModel+0x30) y collection_info.<id> existe en la dynamic config
        // (si no: SetActive(false)); NetImage = entry_cover, texto = description + " owned/max"; click -> GetBossClearDialog (remote_prefab de collection_info.<id>) = mismo dialogo de coleccion que el del jefe (GET role/collection {season_id, collection_id=<id>}).
        private IEnumerator HolidayCollectionRoutine()
        {
            var s = fe.Services; string hid = null;
            if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_BOSS_SIM") == "1" && (s.Season == null || string.IsNullOrEmpty(s.Season.raw))) hid = "halloween_2026"; // Dev: season rechazada (S29); valor grabado
            if (s.Season != null && !string.IsNullOrEmpty(s.Season.raw)) { try { object o; if (RecoveredConfiguration.Parse(s.Season.raw).Values.TryGetValue("boss_fight_entry", out o)) { var d = o as Dictionary<string, object>; if (d != null && d.TryGetValue("extra_collection_id", out o)) hid = o as string; } } catch (Exception) { } }
            var hol = Find(hud, "Holiday"); var hb = hol != null ? hol.transform.Find("CollectButton") : null; if (hb == null) yield break;
            var dyn = s.DynamicConfiguration != null ? s.DynamicConfiguration.Values : null; Dictionary<string, object> info = null;
            { object o; var ci = dyn != null && dyn.TryGetValue("collection_info", out o) ? o as Dictionary<string, object> : null; if (ci != null && !string.IsNullOrEmpty(hid) && ci.TryGetValue(hid, out o)) info = o as Dictionary<string, object>; }
            if (info == null) { hb.gameObject.SetActive(false); yield break; }
            var li = hb.Find("LoadingIndicator"); if (li != null) li.gameObject.SetActive(false);
            { object o; var ec = info.TryGetValue("entry_cover", out o) ? o as Dictionary<string, object> : null; var urls = ec != null && ec.TryGetValue("urls", out o) ? o as List<object> : null;
              if (urls != null && urls.Count > 0 && hb.TryGetComponent<RawImage>(out var raw)) { var si = new SongImage { urls = new[] { urls[0] as string } }; if (ec.TryGetValue("uri", out o)) si.uri = o as string; RecoveredVisibleBind.Defer(hb.gameObject, covers, si, raw); } }
            string desc = ""; { object o; if (info.TryGetValue("description", out o)) desc = o as string ?? ""; }
            string body = null; var sim = Debug.isDebugBuild ? (Environment.GetEnvironmentVariable("BBPC_BOSS_SIM") == "1" ? Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim") : Environment.GetEnvironmentVariable("BBPC_SIM_DIR")) : null;
            var simFile = !string.IsNullOrEmpty(sim) && hid == "halloween_2026" ? Path.Combine(sim, "role_collection_halloween2026_LogReal606.json") : null;
            if (simFile != null && File.Exists(simFile)) body = File.ReadAllText(simFile);
            else yield return s.FetchObserved(RecoveredReadContracts.RoleCollection, v => body = v, new Dictionary<string, string> { { "season_id", s.Season.season_id.ToString() }, { "collection_id", hid } });
            ColEnv ce = null; if (body != null) { try { ce = SongCatalog.Read<ColEnv>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.Boss] coleccion holiday ilegible: " + e.Message); } }
            int max = 0, owned = 0; ColItem[] items = new ColItem[0];
            if (ce != null && ce.data != null && ce.data.roles != null) { items = ce.data.roles; max = items.Length; foreach (var it in items) if (it != null && it.count > 0) owned++; }
            var tx = hb.GetComponentInChildren<Text>(true); if (tx != null) tx.text = desc + " <color=#FFD015>" + (max > 0 ? owned + "/" + max : "") + "</color>";
            if (hb.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { if (!clearOpen) StartCoroutine(OpenBossClear(items, hid, owned, max, "HolidayBossClearCell")); }); }
            Debug.Log("[BBPC.Boss] coleccion holiday " + hid + ": " + owned + "/" + max);
        }
        private IEnumerator CollectionRoutine()
        {
            yield return SeasonalPanelRoutine();
            StartCoroutine(HolidayCollectionRoutine());
            var s = fe.Services; string cid = null;
            if (s.Season != null && !string.IsNullOrEmpty(s.Season.raw)) { try { object o; if (RecoveredConfiguration.Parse(s.Season.raw).Values.TryGetValue("bossfight_collection_id", out o)) cid = o as string; } catch (Exception) { } }
            string body = null; var sim = Debug.isDebugBuild ? (Environment.GetEnvironmentVariable("BBPC_BOSS_SIM") == "1" ? Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim") : Environment.GetEnvironmentVariable("BBPC_SIM_DIR")) : null;
            if (!string.IsNullOrEmpty(sim) && File.Exists(Path.Combine(sim, "role_collection_bossfight_s28_LOG_NET_v3.json"))) body = File.ReadAllText(Path.Combine(sim, "role_collection_bossfight_s28_LOG_NET_v3.json"));
            else if (!string.IsNullOrEmpty(cid)) yield return s.FetchObserved(RecoveredReadContracts.RoleCollection, v => body = v, new Dictionary<string, string> { { "season_id", s.Season.season_id.ToString() }, { "collection_id", cid } });
            if (body == null || hud == null) yield break;
            ColEnv ce = null; try { ce = SongCatalog.Read<ColEnv>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.Boss] coleccion ilegible: " + e.Message); }
            if (ce == null || ce.data == null || ce.data.roles == null) yield break;
            int max = ce.data.roles.Length, owned = 0; var receive = new List<ColItem>();
            foreach (var it in ce.data.roles) { if (it == null) continue; if (it.count > 0) owned++; if (it.reward != null && it.reward.status == 1) receive.Add(it); }
            if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_SIM_COLLECT_CLAIM") == "1" && receive.Count == 0) foreach (var it in ce.data.roles) if (it != null && it.reward != null && it.reward.reward != null) { receive.Add(it); break; } // solo Dev: forzar una entrada reclamable
            // Seasonal/S25/CollectButton = bossClearButton del panel estacional elegido (Init: season actual o, si no existe, la clave minima = S25); el CollectButton de Holiday (eventBossClearButton) usa otra coleccion, no grabada.
            GameObject cb = bossClearBtn;
            var tx = cb != null ? cb.GetComponentInChildren<Text>(true) : null;
            if (tx != null) { string desc = (tx.text ?? "").Split('\n')[0]; tx.text = desc + " <color=#FFD015>" + (max > 0 ? owned + "/" + max : "") + "</color>"; } // RefreshCollectionButton: GetDescription() + " <color=#FFD015>owned/max</color>"
            if (cb != null && cb.TryGetComponent<Button>(out var cbb)) { var itemsC = ce.data.roles; cbb.interactable = true; cbb.transition = Selectable.Transition.None; cbb.onClick.RemoveAllListeners(); cbb.onClick.AddListener(() => { if (!clearOpen) StartCoroutine(OpenBossClear(itemsC, cid, owned, max)); }); }
            Debug.Log("[BBPC.Boss] coleccion " + cid + ": " + owned + "/" + max + " reclamables=" + receive.Count);
            if (receive.Count == 0) yield break; // CheckAssaultUnLockIfNeed (sin portar)
            var m = receive[0];
            string rb = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + s.Season.season_id + ",\"type\":4,\"receive_id\":\"" + m.reward.receive_id + "\"}";
            // V4_2 #2478/#2486: POST /beatmusic/battle/reward {client_id,season_id,type:4,receive_id} -> {"status":1,"data":{"rewards":[{"type":1,"quantity":400}]}} (sale ~1,3 s tras volver a la sala, sin pulsar nada; el dialogo se abre con la respuesta).
            // Build normal = REAL (body verificado, accion automatica del original: GetRewardIfNeed); con -bbpc-driver dry-run salvo BBPC_BOSS_REWARD_REAL=1 en Dev.
            if (RecoveredNetPolicy.SendVerified("BBPC_BOSS_REWARD_REAL"))
            {
                string rr = null; yield return s.PostVsPass(RouteReward, rb, v => rr = v); // registra "[BBPC.VsPass] POST ... body=" antes de enviar
                Debug.Log("[BBPC.Boss] reward -> " + (rr == null ? "null" : rr.Length > 200 ? rr.Substring(0, 200) : rr));
                if (rr == null || rr.IndexOf("\"status\":1", StringComparison.Ordinal) < 0) yield break;
            }
            else Debug.Log("[BBPC.Boss] POST " + RouteReward + " (dry-run, NO enviado) body=" + rb);
            RecoveredBossReward.Show(fe, m.role, m.reward.reward);
        }

        // BossFightPrepareRoomSeasonalPanelSelector.Init: se desactivan TODOS los paneles estacionales y queda uno: el prefab override de la season (S<id>_BOSSFIGHT_Remote del bundle main de season_hotfix_bundle), o si no hay,
        // el panel de la season actual o el de clave minima (S25). HolidayEventBossClearButton.Init: el boton Holiday solo si boss_fight_entry.extra_collection_id es valido (IsExtraCollectionValid), si no se desactiva.
        private GameObject bossClearBtn; private bool clearOpen; private string createResp; private static bool weeklyShown; private static readonly HashSet<string> failedBosses = new HashSet<string>(); private RecoveredUiTree weeklyTree;
        private IEnumerator SeasonalPanelRoutine()
        {
            var s = fe.Services; var seasonal = Find(hud, "Seasonal"); int sid = s.Season != null ? s.Season.season_id : 0;
            if (seasonal != null) foreach (Transform c in seasonal.transform) c.gameObject.SetActive(false);
            bool extra = Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_BOSS_SIM") == "1" && (s.Season == null || string.IsNullOrEmpty(s.Season.raw)); /* Dev: season rechazada por el servidor (S29) -> extra_collection_id grabado (LogReal606) */ if (s.Season != null && !string.IsNullOrEmpty(s.Season.raw)) { try { var bfe = RecoveredConfiguration.Parse(s.Season.raw).Values; object o; if (bfe.TryGetValue("boss_fight_entry", out o)) { var d = o as Dictionary<string, object>; object x; if (d != null && d.TryGetValue("extra_collection_id", out x) && x is string && ((string)x).Length > 0) extra = true; } } catch (Exception) { } }
            var hol = Find(hud, "Holiday"); if (hol != null) hol.SetActive(extra);
            var hf = s.SeasonHotfix; string name = "S" + sid + "_BOSSFIGHT_Remote";
            if (seasonal != null && hf != null && hf.Main != null && hf.Main.Valid)
            {
                var rf = new RemoteSongFile { url = hf.Main.url, md5 = hf.Main.md5 };
                yield return RecoveredUiPacks.Ensure(rf, new[] { name });
                var data = RecoveredUiPacks.Load(rf); var sc = data != null ? Array.Find(data.scenes, x => x.name == name) : null;
                if (sc != null && hud != null)
                {
                    var t = RecoveredUiBuilder.Build(data, sc, seasonal.transform, fe.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(t, sc.name, seasonal.transform); t.Root.SetActive(true);
                    bossClearBtn = t.Find("CollectButton"); Debug.Log("[BBPC.Boss] panel estacional override " + name + " CollectButton=" + (bossClearBtn != null));
                }
            }
            if (bossClearBtn == null && seasonal != null)
            {   // sin override: panel de la season o clave minima
                Transform pick = null; int min = int.MaxValue; foreach (Transform c in seasonal.transform) { int k; if (c.name.Length > 1 && c.name[0] == 'S' && int.TryParse(c.name.Substring(1), out k)) { if (k == sid) { pick = c; break; } if (k < min) { min = k; pick = c; } } }
                if (pick != null) { pick.gameObject.SetActive(true); var cbt = pick.Find("CollectButton"); bossClearBtn = cbt != null ? cbt.gameObject : null; }
            }
        }

        // BossClearButton.GetEventHandler -> ShowRemoteBossClearDialogAsync: prefab remoto dynamic config collection_info.<bossfight_collection_id>.remote_prefab (S28BossClearDialogRemote + BossClearCellRemote).
        // CellObjects/<rid>: sprite _s (derrotado, X roja) si count>0, si no _w (inferido de los sprites del bundle; sin Ghidra del generico BossClearDialog<T>). BossClearCell.Init: BFCover = jefe, BossNameText = titulo, KillTimesImage activo si count>0 + TimesText,
        // ownedObject si reward.status==2, RewardDisplayCell = reward (BF). OwnedText = owned/max.
        private IEnumerator OpenBossClear(ColItem[] items, string cid, int owned, int max, string cellName = "BossClearCellRemote") // el bundle Halloween26BossClearDialog trae HolidayBossClearCell (typetree), no BossClearCellRemote
        {
            clearOpen = true;
            var dyn = fe.Services.DynamicConfiguration != null ? fe.Services.DynamicConfiguration.Values : null; Dictionary<string, object> info = null, rp = null;
            { object o; var ci = dyn != null && dyn.TryGetValue("collection_info", out o) ? o as Dictionary<string, object> : null; if (ci != null && cid != null && ci.TryGetValue(cid, out o)) info = o as Dictionary<string, object>; }
            if (info != null) { object o; if (info.TryGetValue("remote_prefab", out o)) rp = o as Dictionary<string, object>; }
            Dictionary<string, object> an = null; string sceneName = null, md5 = null, url = null;
            if (rp != null) { object o; if (rp.TryGetValue("android", out o)) an = o as Dictionary<string, object>; if (rp.TryGetValue("name", out o)) sceneName = o as string; if (an != null) { if (an.TryGetValue("md5", out o)) md5 = o as string; if (an.TryGetValue("url", out o)) url = o as string; } }
            if (md5 == null || sceneName == null) { Debug.LogWarning("[BBPC.Boss] BossClear: sin remote_prefab en collection_info." + cid); clearOpen = false; yield break; }
            yield return RecoveredUiPacks.Ensure(new RemoteSongFile { md5 = md5, url = url }, new[] { sceneName, cellName });
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = md5 }); if (pack == null) { Debug.LogWarning("[BBPC.Boss] BossClear pack: " + RecoveredUiPacks.LastError); clearOpen = false; yield break; }
            var tree = RecoveredRenameDialog.Build(fe, md5, sceneName, 2000); if (tree == null) { clearOpen = false; yield break; }
            var li = tree.Find("LoadingIndicator"); if (li != null) li.SetActive(false);
            var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); var rarity = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : null;
            RecoveredRenameDialog.SetText(tree.Find("OwnedText") != null ? tree.Find("OwnedText").transform : null, owned + "/" + max);
            var counts = new Dictionary<string, int>(); foreach (var it in items) if (it != null && it.role != null) counts[it.role.rid] = it.count;
            foreach (var go in tree.Objects.Values)
            {
                if (go == null || go.transform.parent == null || go.transform.parent.name != "CellObjects" || !go.TryGetComponent<Image>(out var im)) continue;
                int c; bool dead = counts.TryGetValue(go.name, out c) && c > 0; Sprite sp = null; string want = go.name + (dead ? "_s" : "_w");
                foreach (var a in pack.assets) if (a.type == "Sprite" && a.name == want) { sp = RecoveredUiBuilder.Asset<Sprite>(pack, a.id); break; }
                if (sp != null) im.sprite = sp;
            }
            RecoveredRenameDialog.Wire(tree.Find("CloseButton"), () => { RecoveredRenameDialog.Close(tree); clearOpen = false; });
            var content = tree.Find("Content"); var cs = Array.Find(pack.scenes, x => x.name == cellName); var cov = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); int n = 0;
            if (content != null && cs != null)
            {
                foreach (var it in items)
                {
                    if (it == null || it.role == null) continue;
                    var cell = RecoveredUiBuilder.Build(pack, cs, content.transform, fe.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(cell, cs.name, content.transform); cell.Root.SetActive(true);
                    var le = cell.Root.GetComponent<LayoutElement>() ?? cell.Root.AddComponent<LayoutElement>(); le.ignoreLayout = true;
                    var crt = (RectTransform)cell.Root.transform; crt.anchorMin = crt.anchorMax = new Vector2(0f, 1f); crt.pivot = new Vector2(0f, 1f); crt.sizeDelta = new Vector2(740f, 151f); crt.localScale = Vector3.one; crt.anchoredPosition = new Vector2(30f, -30f - n * (151f + 35f));
                    FillClearCell(fe, cell, it, cov, rarity); n++;
                }
                var rt = (RectTransform)content.transform; rt.sizeDelta = new Vector2(rt.sizeDelta.x, 30f + n * (151f + 35f));
            }
            Debug.Log("[BBPC.Boss] BossClearDialog abierto " + sceneName + " celdas=" + n + " " + owned + "/" + max);
        }
        private static void FillClearCell(RecoveredFrontend fe, RecoveredUiTree cell, ColItem it, RecoveredCoverCache cov, RecoveredUiData rarity)
        {
            Transform bossCover = null, rewardCover = null;
            foreach (var t in cell.Root.GetComponentsInChildren<Transform>(true)) if (t.name == "BFCover") { if (t.parent != null && t.parent.name == "RewardDisplayCell") rewardCover = t; else if (bossCover == null) bossCover = t; }
            if (bossCover != null) CoverFill(bossCover, it.role, cov, rarity);
            var bn = cell.Find("BossNameText"); if (bn != null && bn.TryGetComponent<Text>(out var bnt)) bnt.text = it.role.title ?? "";
            var kt = cell.Find("KillTimesImage"); if (kt != null) kt.SetActive(it.count > 0); var tt = cell.Find("TimesText"); if (tt != null && tt.TryGetComponent<Text>(out var ttx)) ttx.text = it.count.ToString();
            bool got = it.reward != null && it.reward.status == 2; foreach (var n in new[] { "OwnedImage", "GetImage" }) { var o = cell.Find(n); if (o != null) o.SetActive(n == "OwnedImage" && got); }
            if (it.reward != null && it.reward.reward != null)
            {   // RewardDisplayCell.RefreshUI: rol (BFCover + nombre) o, para gemas/otros, la vista por tipo (DiamondSpriteHelper.GetDiamondSpriteByQuantity: RecoveredRewardDisplay -> RecoveredGetRewardView)
                var rd = cell.Find("RewardDisplayCell"); var rw = it.reward.reward;
                if (rw.role != null)
                {
                    var rc = rewardCover != null ? rewardCover : (rd != null ? rd.transform.Find("BFCover") : null);
                    if (rc != null) CoverFill(rc, rw.role, cov, rarity);
                    var nt = rd != null ? rd.transform.Find("NameText") : null; if (nt != null && nt.TryGetComponent<Text>(out var ntx)) ntx.text = rw.role.title ?? "";
                }
                else if (rd != null)
                {
                    foreach (Transform ch in rd.transform) ch.gameObject.SetActive(false);
                    var g = RecoveredRewardDisplay.Create(fe, rd.transform, rw, 120f); if (g != null) { var gr = (RectTransform)g.transform; gr.anchorMin = gr.anchorMax = new Vector2(0.5f, 0.5f); gr.anchoredPosition = Vector2.zero; }
                }
            }
        }
        private static void CoverFill(Transform cover, RecoveredServerRole role, RecoveredCoverCache cov, RecoveredUiData rarity)
        {
            cover.gameObject.SetActive(true); var ri = cover.Find("RarityIcon"); if (rarity != null) RecoveredRarity.Apply(rarity, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, role, true);
            var icon = cover.Find("BFIcon"); if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && role.icon != null) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, cov, role.icon, raw); }
            var up = cover.Find("UpgradeIcon"); if (up != null) up.gameObject.SetActive(false);
        }

        // WeeklyBossesDialog (lightdialog30 439ebcf0..., escenas WeeklyBossesDialog + WeeklyBossCell): Awake Tracker battle_mode/boss_fight_home/show_boss_introduction; RefreshData(bosses): una WeeklyBossCell por jefe (Init: BFCover del rol + BossNameText = titulo). Titulo = LocalizedText weekly_boss.
        private const string WeeklyMd5 = "439ebcf050dec7202c385b05eda78191";
        private void ShowWeeklyBosses()
        {
            if (weeklyTree != null || createResp == null) return;
            RecoveredBossReward.BossInfoEnv e = null; try { e = SongCatalog.Read<RecoveredBossReward.BossInfoEnv>(createResp); } catch (Exception ex) { Debug.LogWarning("[BBPC.Boss] weekly bosses: " + ex.Message); }
            if (e == null || e.data == null || e.data.boss_fight == null || e.data.boss_fight.bosses == null) return;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = WeeklyMd5 }); if (pack == null) { Debug.LogWarning("[BBPC.Boss] WeeklyBossesDialog: " + RecoveredUiPacks.LastError); return; }
            var tree = RecoveredRenameDialog.Build(fe, WeeklyMd5, "WeeklyBossesDialog", 2000); if (tree == null) return; weeklyTree = tree; weeklyShown = true;
            Debug.Log("[BBPC.Boss] Tracker battle_mode/boss_fight_home/show_boss_introduction");
            RecoveredRenameDialog.SetText(tree.Find("TitleText") != null ? tree.Find("TitleText").transform : null, RecoveredLocalization.Text("weekly_boss", "Bosses This Week"));
            RecoveredRenameDialog.Wire(tree.Find("CloseButton"), () => { RecoveredRenameDialog.Close(tree); weeklyTree = null; });
            var content = tree.Find("Content"); var cs = Array.Find(pack.scenes, x => x.name == "WeeklyBossCell");
            var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); var rarity = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : null; var cov = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); int n = 0;
            if (content != null && cs != null)
                foreach (var b in e.data.boss_fight.bosses)
                {
                    if (b == null) continue;
                    var cell = RecoveredUiBuilder.Build(pack, cs, content.transform, fe.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(cell, cs.name, content.transform); cell.Root.SetActive(true);
                    // Content = VerticalLayoutGroup (padding 40/0/90/90, spacing 175) + ContentSizeFitter del prefab: las celdas las coloca el layout (WeeklyBossesDialog.RefreshData solo las instancia bajo Content); sin ignoreLayout ni posiciones manuales.
                    var cv = cell.Find("BFCover"); if (cv != null) CoverFill(cv.transform, b, cov, rarity);
                    var bn = cell.Find("BossNameText"); if (bn != null && bn.TryGetComponent<Text>(out var bnt)) bnt.text = b.title ?? ""; n++;
                }
            Debug.Log("[BBPC.Boss] WeeklyBossesDialog abierto jefes=" + n);
        }

        // BossDisplayCell (Ghidra _global/BossDisplayCell.c): RefreshData(bosses) -> RotateDisplay: cada 5 s (TimeSpan 5.0) maskObject apagado, RefreshBossCell(rotateRoles[i]) = RoleDecorContainer.LoadRoleWithDecor(rol) + bossNameText = titulo.
        // Port: BossTransform/RoleDecorContainer de Main Canvas; el rol del jefe (bundle android_boss_*, raiz bf_play) con RecoveredDynamicRoles.PrepareRole/InstantiateRole + RecoveredRolePlayer, como los roles de los jugadores.
        private IEnumerator BossDisplayRoutine()
        {
            if (createResp == null || scene == null) yield break;
            RecoveredBossReward.BossInfoEnv e = null; try { e = SongCatalog.Read<RecoveredBossReward.BossInfoEnv>(createResp); } catch (Exception) { }
            var bosses = e != null && e.data != null && e.data.boss_fight != null ? e.data.boss_fight.bosses : null; if (bosses == null || bosses.Length == 0) yield break;
            Transform cont = null; foreach (var t in scene.Root.GetComponentsInChildren<Transform>(true)) if (t.name == "RoleDecorContainer" && t.parent != null && t.parent.name == "BossTransform") { cont = t; break; }
            if (cont == null) { Debug.LogWarning("[BBPC.Boss] BossDisplayCell: sin BossTransform/RoleDecorContainer"); yield break; }
            var sg = cont.GetComponent<SortingGroup>() ?? cont.gameObject.AddComponent<SortingGroup>(); sg.sortingOrder = SceneOrder + 2;
            var nameTx = Find(bg, "BossNameText"); var nameText = nameTx != null ? nameTx.GetComponent<Text>() : null;
            int i = 0; GameObject actor = null;
            while (this != null && !leaving)
            {
                var role = bosses[i % bosses.Length]; i++;
                if (failedBosses.Contains(role.rid)) { if (failedBosses.Count >= bosses.Length) yield break; continue; } // un jefe que no convierte se salta en la rotacion (no se reintenta)
                if (nameText != null) nameText.text = role.title ?? "";
                if (actor != null) { Destroy(actor); actor = null; }
                if (role.animation != null && !string.IsNullOrEmpty(role.animation.md5))
                {
                    string err = null; yield return RecoveredDynamicRoles.PrepareRole(role.rid, role.animation.url, role.animation.md5, null, x => err = x, () => this == null || leaving, "BF");
                    if (this == null || leaving) yield break;
                    if (err != null) { failedBosses.Add(role.rid); Debug.LogWarning("[BBPC.Boss] jefe " + role.rid + " no cargado: " + err); }
                    else
                    {
                        actor = RecoveredDynamicRoles.InstantiateRole(role.animation.md5, "bf_play", cont);
                        if (actor != null) { SetLayer(actor, cont.gameObject.layer); var rp = RecoveredRolePlayer.Attach(actor); RecoveredIdleReplay.Attach(actor, rp); Debug.Log("[BBPC.Boss] BossDisplayCell " + role.rid); }
                    }
                }
                float until = Time.unscaledTime + 5f; while (Time.unscaledTime < until && this != null && !leaving) yield return null;
            }
            if (actor != null) Destroy(actor);
        }

        private static void HideAll(RecoveredUiTree t, string name) { foreach (var go in t.Objects.Values) if (go != null && go.name == name) go.SetActive(false); }

        // FightPlayerInfo (celdas Cell1..3 / PlayerInfoN): NameBoxComponent, StateText, YouImage, InviteButton (solo ranura vacia), RoleQueue.
        // Estado: lider (duty 1) = bossfight_host; invitado = GetStateText(status) (FightPlayerInfo.RefreshState 0x2C336F4, igual que sala privada).
        private void ShowSlots(Slot[] slots)
        {
            string self = fe.Services.Identity.Auid;
            for (int i = 0; i < 3; i++)
            {
                var s = i < slots.Length ? slots[i] : null;
                bool has = s != null && s.player != null && s.player.user != null && !string.IsNullOrEmpty(s.player.user.auid);
                var info = Find(hud, "PlayerInfo" + (i + 1)); if (info == null) continue;
                var box = info.transform.Find("InfoCell/RoleInfo/NameTextBgImage/NameBoxComponent");
                if (box != null) { box.gameObject.SetActive(has); if (has) { var u = s.player.user; RecoveredNameBox.Bind(box, covers, u.name_box, u.screen_name, u.guild != null && !string.IsNullOrEmpty(u.guild.guild_name) ? u.guild.guild_name : null, false); } }
                if (box != null) { var fo = box.Find("FriendOrEmoji"); if (fo != null) { bool me = has && s.player.user.auid == self; fo.gameObject.SetActive(has); var fb = fo.Find("FriendButton"); if (fb != null) { fb.gameObject.SetActive(!me); if (!me && has) PaintFriend(fb, s.player.relation == 1); } var em = fo.Find("EmoticonComponent"); if (em != null) em.gameObject.SetActive(false); } } // FriendOrEmojiComponent.RefreshMode: el propio no muestra FriendButton (emoji propio: pendiente)
                { // PlayerInfoCell.Refresh: RankImageComponent/RankEffectController solo con jugador; ranura vacia = sin iconos de rango (el prefab los trae activos por defecto)
                    var ri = info.transform.Find("InfoCell/RoleInfo/NameTextBgImage/RankImageComponent"); var re = info.transform.Find("InfoCell/RoleInfo/NameTextBgImage/RankEffectController"); // jerarquia real del prefab (inspect): ambos cuelgan de NameTextBgImage
                    var rk = has ? s.player.rank_info : null; if (ri != null) ri.gameObject.SetActive(rk != null); if (re != null) re.gameObject.SetActive(rk != null);
                    if (rk != null) { RecoveredNameBox.ApplyRank(ri, rk.rank, rk.level, rk.rank_num); if (re != null && rk.rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(re, rk.rank, 80f); } catch (Exception ex) { Debug.LogWarning("[BBPC.Boss] RankEffect: " + ex.Message); } } }
                }
                var you = info.transform.Find("InfoCell/RoleInfo/YouImage"); if (you != null) you.gameObject.SetActive(has && s.player.user.auid == self);
                var inv = info.transform.Find("InviteButton"); if (inv != null) { inv.gameObject.SetActive(!has);
                    // BossFightPreparePresenter (Ghidra 0x..4757): en sala de clan el "+" abre DialogTool.ShowGuildGameInvitationDialog (Clan Call). Sala normal: Awake b__15_0 = Tracker click_invite_friend -> GuildManager.InitGuildInfoWithUserRetry -> ShowInvite -> GameInvitationDialog (con clan) o CreateFriendsDialog; el 950 queda en dry-run (InviteSendDry) hasta verificarlo con BossFight.
                    if (inv.TryGetComponent<Button>(out var ib)) { ib.interactable = true; ib.transition = Selectable.Transition.None; ib.onClick.RemoveAllListeners(); ib.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); var fdc = FindObjectOfType<RecoveredFriendsDialog>(); if (fdc == null) { Debug.LogWarning("[BBPC.Boss] Invite: sin RecoveredFriendsDialog"); return; } if (godSlaying) fdc.OpenClanCall(); else { bool invDry = !RecoveredNetPolicy.SendUnverified("BBPC_BOSS_MATCH_REAL"); Debug.Log("[BBPC.Boss] Tracker battle_mode/boss_fight_home/click_invite_friend -> GameInvitationDialog (950 " + (invDry ? "en dry-run" : "REAL") + ")"); fdc.OpenGameInvitation(invDry); } }); } }
                var st = info.transform.Find("StateText");
                if (st != null && st.TryGetComponent<Text>(out var tx))
                {
                    st.gameObject.SetActive(true); // FightPlayerInfo.InitData (Ghidra 0x2C335D0): RefreshState(0) = "Awaits" tambien en ranura vacia (foto real)
                    int stt = has && s.boss_fight != null ? s.boss_fight.status : 0; bool leader = has && s.boss_fight != null && s.boss_fight.duty == 1;
                    if (leader) tx.text = stt == 3 ? RecoveredLocalization.Text("vs_player_editing", "Editing") : RecoveredLocalization.Text("bossfight_host", "Team Leader");
                    else { tx.text = stt == 0 ? RecoveredLocalization.Text("vs_online_awaits", "Awaits") : stt == 2 ? RecoveredLocalization.Text("vs_online_ready", "Ready") : stt == 3 ? RecoveredLocalization.Text("vs_player_editing", "Editing") : RecoveredLocalization.Text("vs_online_not_ready", "Not Ready"); tx.color = stt == 2 ? new Color(0.02f, 0.84f, 0.11f, 1f) : Color.black; }
                }
                RefreshRoles(i, has ? s.player.user : null, info.transform.Find("InfoCell/RoleQueue"));
            }
            RefreshButtons(slots);
        }

        // FriendOrEmojiComponent.RefreshRelation (Ghidra 0x2D88950): Relation.Friend (1, viene en players[].player.relation del servidor) -> Button.enabled=false + sprite[0] (haoyou); sin relacion -> sprite[1] (jiahaoyou).
        private void PaintFriend(Transform fb, bool friend)
        {
            if (fb.TryGetComponent<Button>(out var b)) b.enabled = !friend;
            if (!fb.TryGetComponent<Image>(out var im)) return;
            var sp = RecoveredUiPacks.Find(RecoveredUiPacks.Load(new RemoteSongFile { md5 = friend ? RecoveredPrivateRoom.RoomPack : Pack }), friend ? "haoyou" : "jiahaoyou"); if (sp != null) im.sprite = sp; else Debug.LogWarning("[BBPC.Boss] sprite amigo ausente");
        }

        // BossFightManager.MinPlayers (static int en .cctor, Ghidra 0x2979A04) = 3.
        private const int MinPlayers = 3; private Sprite battleOnSprite; private bool selfHost, selfReadyNow; private int userCount; private Coroutine statusWait;
        // SetLoading 0x26C8464 (SendPrepare 0x26C9FB4 / SendPrepareCancel 0x26CA4FC): el boton pulsado se bloquea y cambia el texto por su LoadingIndicator hasta que contesta la sala.
        private void PressStatus(int status)
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap"); SendStatus(status); if (sock == null) return; if (statusWait != null) StopCoroutine(statusWait); StatusLoading(false);
            var b = Find(hud, status == 2 ? "ReadyButton" : "CancelButton"); if (b == null) return; if (b.TryGetComponent<Button>(out var bt)) bt.enabled = false; var li = b.transform.Find("LoadingIndicator"); if (li != null) li.gameObject.SetActive(true);
            var tx = b.transform.Find("ReadyText"); if (tx != null && tx.TryGetComponent<Text>(out var t)) t.enabled = false; statusWait = StartCoroutine(StatusTimeout());
        }
        private IEnumerator StatusTimeout() { yield return new WaitForSecondsRealtime(5f); statusWait = null; StatusLoading(false); if (lastPlayers != null) RefreshButtons(lastPlayers); }
        private void StatusLoading(bool on)
        {
            foreach (var n in new[] { "ReadyButton", "CancelButton" })
            {
                var b = Find(hud, n); if (b == null) continue; if (b.TryGetComponent<Button>(out var bt)) bt.enabled = !on; var li = b.transform.Find("LoadingIndicator"); if (li != null) li.gameObject.SetActive(on);
                var tx = b.transform.Find("ReadyText"); if (tx != null && tx.TryGetComponent<Text>(out var t)) t.enabled = !on;
            }
        }

        // BossFightPreparePresenter.RefreshButton() + RefreshButton(host, ready) (Ghidra 0x26C866C / 0x26C8CAC): host = duty 1 del jugador propio.
        // battleButton activo si host; readyButton si !host; waitText si host && !ready; host: battleButton.enabled=ready; invitado: ready.enabled=!selfReady, cancel activo si selfReady, texto vs_online_ready/vs_online_is_ready.
        // ready = ningun jugador sin status 2 y >= MinPlayers. Falta: stateSprite del boton.
        private void RefreshButtons(Slot[] slots)
        {
            string self = fe.Services.Identity.Auid; bool host = false, selfReady = false; int count = 0; var waiting = new List<string>();
            foreach (var s in slots)
            {
                if (s == null || s.player == null || s.player.user == null || string.IsNullOrEmpty(s.player.user.auid)) continue;
                count++; int st = s.boss_fight != null ? s.boss_fight.status : 0;
                if (s.player.user.auid == self) { host = s.boss_fight != null && s.boss_fight.duty == 1; selfReady = st == 2; }
                if (st != 2) waiting.Add(s.player.user.screen_name ?? "");
            }
            selfHost = host; selfReadyNow = selfReady; userCount = count; if (statusWait != null) { StopCoroutine(statusWait); statusWait = null; } StatusLoading(false);
            bool needMin = godSlaying; // RefreshButton (Ghidra 0x26C866C): el minimo (BossFightManager.MinPlayers) solo se aplica con GameStartInfo.BossFight.GuildGodSlayingRoom; en sala normal se puede ir solo (ready = nadie sin status 2)
            bool ready = waiting.Count < 1 && (!needMin || count >= MinPlayers);
            var rb = Find(hud, "ReadyBattleButton");
            var bat = Find(hud, "BattleButton"); var rdy = Find(hud, "ReadyButton"); var cancel = Find(hud, "CancelButton"); var wait = Find(hud, "WaitText"); var relic = Find(hud, "RelicUsageButton");
            if (bat != null) bat.SetActive(host); if (rdy != null) rdy.SetActive(!host); if (wait != null) wait.SetActive(host && !ready); if (relic != null) { if (host) RecoveredRelicUsage.BindBossFight(fe, relic.transform); else relic.SetActive(false); } // RelicUsageButton.Refresh(BossFightEntry.SummonEntry)
            if (host)
            {
                if (bat != null)
                {
                    if (bat.TryGetComponent<Button>(out var bb)) bb.enabled = ready;
                    // RefreshButton(host, ready) (Ghidra 0x26C8CAC): battleButton.image.sprite = stateSprite[ready ? 0 : 1] (mismo par que BattleStatePresenter: anniukaishi / anniuhui gris).
                    if (bat.TryGetComponent<Image>(out var bi))
                    {
                        if (battleOnSprite == null && bi.sprite != null) battleOnSprite = bi.sprite;
                        var sp = ready ? battleOnSprite : RecoveredUiPacks.Find(RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredPrivateRoom.RoomPack }), "anniuhui"); if (sp != null) bi.sprite = sp;
                    }
                }
                if (wait != null && wait.TryGetComponent<Text>(out var wt))
                    wt.text = waiting.Count > 0 ? RecoveredLocalization.Text("vs_online_waiting_ready", "Waiting for _$$_").Replace("_$$_", string.Join(", ", waiting.ToArray()))
                        : needMin && count < MinPlayers ? RecoveredLocalization.Text("vs_room_require_players", "Requires _$$_ players").Replace("_$$_", (MinPlayers - count).ToString()) : RecoveredLocalization.Text("vs_online_ready", "Ready");
            }
            else if (rdy != null)
            {
                if (rdy.TryGetComponent<Button>(out var rbn)) rbn.enabled = !selfReady; if (rdy.TryGetComponent<Image>(out var rim)) rim.enabled = !selfReady;
                if (cancel != null) cancel.SetActive(selfReady);
                var rt = Find(hud, "ReadyText"); if (rt != null && rt.TryGetComponent<Text>(out var rtx)) rtx.text = RecoveredLocalization.Text(selfReady ? "vs_online_is_ready" : "vs_online_ready", selfReady ? "Ready!" : "I'm Ready!");
            }
            if (rb != null) rb.SetActive(true);
        }

        private void SendStatus(int status)
        {
            if (sock == null || env == null) return; var info = sock.UdpInfoJson;
            Debug.Log("[BBPC.Boss] OUT 1036 status " + status);
            sock.Send(1036, "{\"battle_id\":" + env.data.room.battle_id + ",\"status\":" + status + (string.IsNullOrEmpty(info) ? "" : ",\"udp_info\":" + info) + "}");
        }
        // BossFightPreparePresenter.StartMatch -> SendStartMatch (WS 1032 RoomHostMatch, need_ack): payload = dict de estado AppManager {background,server_id:-1,app_location:7,game_location:1,is_ad_showing,token:<sala>} + udp_info
        // + "relics" (solo si >0; RecoveredRelicUsage.BossUseRelicCount, V4_2 #2509/#2540: "relics":3|10 tras udp_info) + battle_id (V4_2 #1160, #2509). IN 1032 {match_ts} + IN 1 ack request_type 1032 -> OUT 1000 game_location 5 + pantalla de busqueda (#1161-#1167).
        // Politica (12-dic, coordinador): la partida BossFight (IN 1040..1131) NO esta portada -> 1032 real dejaria al usuario emparejado con jugadores reales sin poder jugar. Siempre dry-run con ack simulado salvo BBPC_BOSS_MATCH_REAL=1 (Dev). Pasar a SendVerified cuando la partida este portada.
        private void StartMatch()
        {
            if (env == null || matchOpen || (sock == null && !Debug.isDebugBuild)) return; var info = sock != null ? sock.UdpInfoJson : null; // sock == null = sala simulada (BBPC_BOSS_SIM, solo Dev)
            string pl = "{\"background\":false,\"server_id\":-1,\"app_location\":" + AppLoc + ",\"game_location\":1,\"is_ad_showing\":false,\"token\":\"" + env.data.room.id + "\"" + (string.IsNullOrEmpty(info) ? "" : ",\"udp_info\":" + info) + (RecoveredRelicUsage.BossUseRelicCount > 0 ? ",\"relics\":" + RecoveredRelicUsage.BossUseRelicCount : "") + ",\"battle_id\":" + battleId + "}";
            matchOpen = true; matchReal = sock != null && RecoveredNetPolicy.SendUnverified("BBPC_BOSS_MATCH_REAL");
            Debug.Log("[BBPC.Boss] POST-WS 1032 RoomHostMatch host_click_start need_ack " + (matchReal ? "REAL" : "dry-run (NO enviado)") + " payload=" + pl);
            if (matchReal) sock.Send(1032, pl, true); else StartCoroutine(SimAck());
        }
        private IEnumerator SimAck() { yield return new WaitForSecondsRealtime(0.4f); if (this != null) { if (cancelling) OnCancelAck(); else OnMatchAck(); } }

        // Pasos del driver (solo Development Build): bossmatch = clic en Battle, bosscancel = clic en Cancelar.
        public void DriverMatch() { if (Debug.isDebugBuild) StartMatch(); }
        public void DriverRelic(string what)
        {
            if (!Debug.isDebugBuild) return; string nm = what == "use10" ? "Use10" : "RelicUsageButton"; Button hit = null;
            foreach (var b in FindObjectsOfType<Button>(true)) if (b.name == nm) { hit = b; break; }
            if (hit == null && nm == "RelicUsageButton") { var rb = Find(hud, nm); if (rb != null) hit = rb.GetComponent<Button>() ?? rb.GetComponentInChildren<Button>(true); }
            if (hit != null) { hit.onClick.Invoke(); Debug.Log("[BBPC.Boss] driver relic " + nm); } else Debug.Log("[BBPC.Boss] driver relic: " + nm + " no encontrado");
        }
        public void DriverGuest() { if (Debug.isDebugBuild && env != null) joinRoom = env.data.room.id; } // solo Dev: simula haber entrado por bossfight/join (prueba del IN 1040 de invitado)
        public void DriverWs(string file) { if (!Debug.isDebugBuild || env == null) return; foreach (var ln in File.ReadAllLines(file)) if (ln.Trim().Length > 2) OnWs(ln.Replace("ROOMID", env.data.room.id)); } // solo Dev: reinyecta mensajes IN grabados (ROOMID = sala actual)
        public void DriverCancel() { if (Debug.isDebugBuild) OnCancel(); }

        private void OnMatchAck()
        {
            RecoveredWebSocket.SetLocation(AppLoc, 5, env.data.room.id); if (matchReal && sock != null) sock.SendLocation(AppLoc, 5);
            try { ShowMatching(); } catch (Exception e) { Debug.LogWarning("[BBPC.Boss] pantalla de busqueda fallo: " + e); CloseMatching(); }
            if (sock == null && Debug.isDebugBuild && matchTree10 != null) RecoveredBossFightBattle.SimStart(fe, this, battleId); // sala simulada: IN 1040..1180 grabados (RecoveredBossFightBattle)
        }

        // Acceso de RecoveredBossFightBattle a la pantalla BossFightLoading (level14) montada por la busqueda: la partida la reutiliza como pantalla de carga.
        internal RecoveredUiTree MatchTree10 { get { return matchTree10; } }
        internal RecoveredUiTree MatchTree30 { get { return matchTree30; } }
        internal void CloseLoading() { CloseMatching(); }

        // Vuelta de la partida (IN 1180, V4_2 #2470: sala de espera con battle_id+1 y los 3 jugadores): Prepare se vuelve a mostrar y su Start refresca la coleccion (recompensa de jefe -> BossRewardDialog).
        internal void ReturnFromBattle(WsRoom room)
        {
            CloseMatching(); matchOpen = false; cancelling = false;
            var vp = fe.Navigation.Pages[MainPage.Versus].Root; if (!vp.activeInHierarchy) { RecoveredSeasonPanel.QuietOpen = true; try { fe.Navigation.Select(MainPage.Versus); } finally { RecoveredSeasonPanel.QuietOpen = false; } } // ReturnToMenu deja la pagina Freeplay: Prepare vive en la pagina Versus
            if (room != null) { if (room.battle_id > 0) battleId = room.battle_id; if (room.players != null) { lastPlayers = room.players; if (hud != null) ShowSlots(lastPlayers); } }
            Debug.Log("[BBPC.Boss] vuelta a Prepare tras la partida battle_id=" + battleId);
            StartCoroutine(CollectionRoutine());
        }

        // BossFightLoadingPresenter (Ghidra 0x2BFAD20 CancelMatch; pack b055f16c level14/31): estado Matching = Canvas10 por defecto + CancelObject activo (MatchText vs_matching, TimeText mm:ss, CancelButton).
        // El rol propio va en PlayerInfoCell/MiddleCell/RoleQueue. No portado: animator raiz (sin anim.json en el pack: clips Matching/Loading), banda "Using 10 G to summon GOD" (SummonText, solo con relics), BossInfoCell, ReturnButton por timeout.
        private void ShowMatching()
        {
            if (matchTree10 != null) return;
            matchTree10 = Build(LoadPack, "Canvas10", LoadOrder10, fe.transform); matchTree30 = Build(LoadPack, "Canvas30", LoadOrder30, fe.transform); // bajo el frontend (como VsLoading): la pagina Versus se oculta al entrar en PlayRoom y la carga de la partida no se veia
            var co = Find(matchTree30, "CancelObject"); if (co != null) { co.SetActive(true); var tt = co.transform.Find("TimeText"); matchTime = tt != null ? tt.GetComponent<Text>() : null; }
            matchPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = LoadPack }); matchAnim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(LoadPack));
            AttachAnims(matchTree10, matchAnim, matchPack); AttachAnims(matchTree30, matchAnim, matchPack); ApplyRootClip("Matching", 99f); // Animator raiz "Loading" (go5 de level14): estado Matching
            matchStart = Time.realtimeSinceStartup; Wire(matchTree30, "CancelButton", OnCancel);
            foreach (var n in new[] { "LoadingIndicator" }) { var li = Find(matchTree30, n); if (li != null) li.SetActive(false); }
            var mq = matchTree10.Find("MiddleCell"); mq = mq != null ? mq.transform.Find("RoleQueue") != null ? mq.transform.Find("RoleQueue").gameObject : null : null;
            RecoveredServerUser me = null; if (lastPlayers != null) foreach (var sl in lastPlayers) if (sl != null && sl.player != null && sl.player.user != null && sl.player.user.auid == fe.Services.Identity.Auid) me = sl.player.user;
            var yi0 = matchTree10.Find("PlayerInfoCell"); yi0 = yi0 != null ? yi0.transform.Find("YouImage") != null ? yi0.transform.Find("YouImage").gameObject : null : null; if (yi0 != null) yi0.SetActive(false); // se coloca sobre el rol propio al cargarlo
            if (mq != null && me != null) RefreshRoles(3, me, mq.transform);
            Debug.Log("[BBPC.Boss] pantalla de busqueda montada (TimeText=" + (matchTime != null) + " MiddleRoleQueue=" + (mq != null) + ")");
        }

        private UcData matchAnim; private RecoveredUiData matchPack;
        // Animators de los prefabs (anim.json del pack, generado con wb-draft/level_anim_multiroot.py level14 Loading,GodLoadBossFightPanel): "?" Question, glitch Aura/Omega, Appear de las celdas, balls, VS2...
        internal static void AttachAnims(RecoveredUiTree tree, UcData anim, RecoveredUiData pack)
        {
            if (tree == null || anim == null || anim.animators == null) return;
            foreach (var a in anim.animators) { GameObject go; if (tree.Objects.TryGetValue(a.owner, out go)) RecoveredUiClipPlayer.Attach(go, anim, a, pack); }
        }
        // Animator raiz "Loading" (level14 go5, Matching -> Loading): solo conmuta m_IsActive de Canvas10/Canvas30 (rutas relativas a esa raiz). Aplica las claves <= t.
        internal void ApplyRootClip(string clipName, float t)
        {
            if (matchAnim == null || matchAnim.clips == null) return;
            foreach (var c in matchAnim.clips)
            {
                if (c.name != clipName || c.owner != "go5" || c.tracks == null) continue;
                foreach (var tr in c.tracks)
                {
                    if (tr.prop != "m_IsActive" || tr.t == null) continue; int k = -1; for (int i = 0; i < tr.t.Length; i++) if (tr.t[i] <= t) k = i; if (k < 0) continue;
                    int sl = tr.path.IndexOf('/'); string cv = sl < 0 ? tr.path : tr.path.Substring(0, sl); var tree = cv == "Canvas10" ? matchTree10 : cv == "Canvas30" ? matchTree30 : null; var cg = tree != null ? tree.Find(cv) : null; if (cg == null) continue;
                    var tg = sl < 0 ? cg.transform : cg.transform.Find(tr.path.Substring(sl + 1)); if (tg != null) tg.gameObject.SetActive(tr.v[k] > 0.5f);
                }
            }
        }
        // Trigger del Animator raiz: Matching -> Loading (2,6 s de claves m_IsActive).
        internal IEnumerator PlayRootClip(string clipName)
        {
            float dur = 0f; if (matchAnim != null) foreach (var c in matchAnim.clips) if (c.name == clipName && c.owner == "go5") dur = Mathf.Max(dur, c.duration);
            for (float t0 = Time.realtimeSinceStartup, t = 0; t < dur + 0.05f; t = Time.realtimeSinceStartup - t0) { if (matchTree10 == null || matchTree30 == null) yield break; ApplyRootClip(clipName, t); yield return null; }
            if (matchTree10 != null && matchTree30 != null) ApplyRootClip(clipName, dur + 1f);
        }

        private void Update() { if (matchTime != null && !cancelling) matchTime.text = TimeSpan.FromSeconds(Time.realtimeSinceStartup - matchStart).ToString(@"mm\:ss"); }

        // CancelMatch: SE_Tap, CancelButton.enabled=false, su Text oculto, LoadingIndicator, SendCancelMatch (WS 1034 {battle_id:<n>} need_ack; #2523/#2554 con battle_id 2) -> IN 1034 (room.version) + IN 1 ack ->
        // CancelObject inactivo + ReturnToPrepare (OUT 1000 game_location 1, #2530). El WS de BossFight sigue abierto (en TeamVS lo cierra el servidor).
        private void OnCancel()
        {
            if (cancelling || matchTree30 == null) return; cancelling = true; RecoveredSoundManager.PlayOneShot("SE_Tap");
            var cb = Find(matchTree30, "CancelButton");
            if (cb != null) { if (cb.TryGetComponent<Button>(out var b)) b.enabled = false; var t = cb.GetComponentInChildren<Text>(true); if (t != null) t.gameObject.SetActive(false); var li = cb.transform.Find("LoadingIndicator"); if (li != null) li.gameObject.SetActive(true); }
            string pl = "{\"battle_id\":" + battleId + "}";
            Debug.Log("[BBPC.Boss] WS OUT 1034 RoomMatchCancel need_ack " + (matchReal ? "REAL" : "dry-run (NO enviado)") + " payload=" + pl);
            if (matchReal && sock != null) sock.Send(1034, pl, true); else StartCoroutine(SimAck());
        }
        private void OnCancelAck()
        {
            if (!cancelling) return; cancelling = false;
            var cb = RecoveredBossFightBattle.Current; if (cb != null && cb.State == RecoveredBossFightBattle.Stage.Idle) cb.End(); // cancelar antes de IN 1040 aborta la partida simulada
            RecoveredWebSocket.SetLocation(AppLoc, 1, env.data.room.id); if (matchReal && sock != null) sock.SendLocation(AppLoc, 1);
            matchOpen = false; CloseMatching(); Debug.Log("[BBPC.Boss] busqueda cancelada, vuelta a Prepare battle_id=" + battleId);
        }
        private void CloseMatching()
        {
            roleGen[3]++; roleSig[3] = null; foreach (var a in actors[3]) if (a != null) Destroy(a); actors[3].Clear(); matchTime = null;
            foreach (var t in new[] { matchTree10, matchTree30 }) if (t != null && t.Root != null) { t.Root.SetActive(false); Destroy(t.Root); }
            matchTree10 = matchTree30 = null; cancelling = false;
        }

        private static GameObject Find(RecoveredUiTree t, string name) { return t == null ? null : t.Find(name); }

        private void RefreshRoles(int idx, RecoveredServerUser u, Transform queue)
        {
            string sig = null; var rids = new List<RecoveredServerRole>();
            if (u != null)
            {
                if (u.battle_bfs != null) for (int bi = 0; bi < u.battle_bfs.Length && rids.Count < 3; bi++) { var r = u.battle_bfs[bi]; if (r != null && !string.IsNullOrEmpty(r.rid)) rids.Add(r); else if (bi == 0) rids.Add(null); }
                if (rids.Count == 0) rids.Add(u.bf != null && !string.IsNullOrEmpty(u.bf.rid) ? u.bf : null);
                var sb = new System.Text.StringBuilder(u.auid); foreach (var r in rids) sb.Append('|').Append(r != null ? r.rid + (r.animation != null ? r.animation.md5 : "") : "-"); sig = sb.ToString();
            }
            if (sig == roleSig[idx] || queue == null) return;
            roleSig[idx] = sig; roleGen[idx]++;
            foreach (var a in actors[idx]) if (a != null) Destroy(a);
            actors[idx].Clear();
            foreach (Transform t in queue) if (t.name == "Single" || t.name == "Couple" || t.name == "Triple") t.gameObject.SetActive(false);
            if (u != null) StartCoroutine(LoadRoles(idx, queue, rids, roleGen[idx]));
        }

        // Misma construccion de RoleQueue que la sala privada (Single/Couple/Triple segun battle_bfs, rol dinamico por animation.md5 o BF_Default).
        private IEnumerator LoadRoles(int idx, Transform queue, List<RecoveredServerRole> roles, int gen)
        {
            int n = Math.Min(roles.Count, 3); string gname = n == 1 ? "Single" : n == 2 ? "Couple" : "Triple"; Transform group = null;
            foreach (Transform t in queue) if (t.name == "Single" || t.name == "Couple" || t.name == "Triple") { bool on = t.name == gname; t.gameObject.SetActive(on); if (on) group = t; }
            if (group == null) yield break;
            string[] names = n == 1 ? new[] { "SingleMiddle" } : n == 2 ? new[] { "CoupleLeft", "CoupleRight" } : new[] { "TripleMiddle", "TripleLeft", "TripleRight" };
            int[] orders = n == 1 ? new[] { 5 } : n == 2 ? new[] { 5, 4 } : new[] { 5, 4, 3 };
            var req = Resources.LoadAsync<GameObject>(RecoveredRoleAssets.PrefabResource(RecoveredSkinPreview.DefaultBfBundle, "BF_Default")); yield return req;
            for (int i = 0; i < n && gen == roleGen[idx]; i++)
            {
                var slot = group.Find(names[i]); if (slot == null) continue;
                slot.localScale = Vector3.one * 145f;
                var sg = slot.GetComponent<SortingGroup>() ?? slot.gameObject.AddComponent<SortingGroup>(); sg.sortingOrder = (idx == 3 ? LoadOrder10 : HudOrder) + orders[i];
                var role = roles[i]; GameObject actor = null;
                for (int ci = slot.childCount - 1; ci >= 0; ci--) { var ch = slot.GetChild(ci); if (ch.GetComponentInChildren<SpriteRenderer>(true) != null && !actors[idx].Contains(ch.gameObject)) Destroy(ch.gameObject); } // un solo rol por ranura: limpia restos de una carga anterior (skins dobles en Prepare)
                if (role != null && role.animation != null && !string.IsNullOrEmpty(role.animation.md5) && role.rid != "__DEFAULT_BF__")
                {
                    string err = null; yield return RecoveredDynamicRoles.PrepareRole(role.rid, role.animation.url, role.animation.md5, null, e => err = e, () => this == null || gen != roleGen[idx], "BF");
                    if (gen != roleGen[idx]) yield break;
                    if (err != null) { Debug.LogWarning("[BBPC.Boss] rol " + role.rid + " no cargado: " + err); continue; }
                    actor = RecoveredDynamicRoles.InstantiateRole(role.animation.md5, "bf_play", slot);
                    if (actor == null) { Debug.LogWarning("[BBPC.Boss] rol " + role.rid + " sin prefab bf_play"); continue; }
                    SetLayer(actor, slot.gameObject.layer); var rp = RecoveredRolePlayer.Attach(actor); RecoveredIdleReplay.Attach(actor, rp);
                }
                else
                {
                    var prefab = req.asset as GameObject; if (prefab == null) { Debug.LogWarning("[BBPC.Boss] sin prefab BF_Default"); continue; }
                    actor = Instantiate(prefab, slot, false); SetLayer(actor, slot.gameObject.layer); actor.AddComponent<RecoveredVsHome.IdleKeeper>();
                }
                actors[idx].Add(actor); yield return null;
            }
            if (idx == 3 && gen == roleGen[idx] && actors[idx].Count > 0 && actors[idx][0] != null) { yield return null; yield return null; PlaceYou(queue, actors[idx][0], actors[idx].Count); }
        }
        // PlayerInfoCell.RefreshIsYou (0x2C04...): isYou.position = (x del GetTagObject = 1er BoyAnimator del RoleQueue, techo del primer SpriteRenderer + 0,35 u); ortho/5 como RecoveredVsLoading.PlaceYou.
        private void PlaceYou(Transform queue, GameObject tag, int count)
        {
            if (tag.name.Contains("_ugoku") && tag.transform.childCount > 0) tag = tag.transform.GetChild(0).gameObject;
            var info = queue.parent != null ? queue.parent.parent : null; var you = info != null ? info.Find("YouImage") : null; var sr = tag.GetComponentInChildren<SpriteRenderer>(); if (you == null || sr == null) return;
            var b = sr.bounds; var tp = tag.transform.position; float k = fe.PortraitCamera.orthographicSize / 5f; you.gameObject.SetActive(true);
            you.position = new Vector3(tp.x, b.center.y + b.extents.y + 0.35f * k, tp.z); Debug.Log("[BBPC.Boss] YouImage colocado sobre el rol propio " + you.position);
            // RefreshIsYou 0x2A5494: si GetTagObject().count == 2 (dos BoyAnimator) -> anchoredPosition = (0, y) (desensamblado: fmov s0,wzr; y intacta)
            if (count == 2 && you is RectTransform yr) { var ap = yr.anchoredPosition; yr.anchoredPosition = new Vector2(0f, ap.y); Debug.Log("[BBPC.Boss] YouImage count==2: anchoredPosition.x = 0"); }
        }
        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform t in go.transform) SetLayer(t.gameObject, layer); }

        private static void Wire(RecoveredUiTree t, string name, Action a)
        {
            var go = t != null ? t.Find(name) : null;
            if (go != null && go.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); }
            else Debug.LogWarning("[BBPC.Boss] boton ausente: " + name);
        }

        // En el original BossFightPrepare es una escena aparte: el panel VS (boton 3v3, mi rango...) no se ve. Aqui Prepare cuelga de la pagina VS; los Canvas del panel con sorting >= escena que no son nuestros se desactivan mientras dura la sala.
        private readonly List<Canvas> hiddenVs = new List<Canvas>();
        private void HideVsPanelCanvases()
        {
            foreach (var cv in Parent.GetComponentsInChildren<Canvas>(true))
            {
                if (!cv.enabled || !cv.overrideSorting || cv.sortingOrder < SceneOrder) continue;
                bool ours = false; foreach (var t in new[] { scene, bg, hud, matchTree10, matchTree30 }) if (t != null && t.Root != null && cv.transform.IsChildOf(t.Root.transform)) ours = true;
                if (ours) continue;
                Debug.Log("[BBPC.Boss] canvas del panel VS oculto: " + cv.transform.name + " order=" + cv.sortingOrder); cv.enabled = false; hiddenVs.Add(cv);
            }
        }
        // ---- botones de la sala (PersonalEditorButtons + Assault + salir) ----
        private RecoveredBattleTeamDialog teamDlg; private RecoveredUiTree exitTree;
        private void WireRoomButtons()
        {
            // PersonalEditorButtons: TeamButton = StartEditor (status 3 al abrir, FinishEditor host ? 2 : 1 al cerrar) + BattleBFTeamEditDialog (el mismo del panel VS); EntryEffectButton = EntryEffectShopDialog; EditEmojiButton = EditEmoticonDialog.
            Wire(hud, "TeamButton", () =>
            {
                if (teamDlg == null) { teamDlg = gameObject.AddComponent<RecoveredBattleTeamDialog>(); teamDlg.Initialize(fe); teamDlg.OrderOffset = 40; }
                Debug.Log("[BBPC.Boss] Edit Team (BattleBFTeamEditDialog)"); teamDlg.Open(); if (teamDlg.IsOpen) { SendStatus(3); StartCoroutine(WatchTeamClose()); }
            });
            Wire(hud, "EntryEffectButton", () => { Debug.Log("[BBPC.Boss] Entry Effect (EntryEffectShopDialog)"); RecoveredEntryEffectDialog.Open(fe); });
            Wire(hud, "EditEmojiButton", () => { var pr = FindObjectOfType<RecoveredPrivateRoom>(); if (pr != null) { Debug.Log("[BBPC.Boss] Edit Emoji (EditEmoticonDialog)"); pr.OpenEmojiEditorFromHome(); } else Debug.LogWarning("[BBPC.Boss] EditEmoji: sin RecoveredPrivateRoom"); });
            // BossAssaultPresenter.Refresh (Ghidra 0x2C1C910): assaultButton activo solo si BossFightRoundModel.BossAssault (JSON boss_fight.boss_assault) != null (el servidor lo envia al vencer a todos los jefes); si no, oculto.
            bool assault = createResp != null && System.Text.RegularExpressions.Regex.IsMatch(createResp, @"""boss_assault""\s*:\s*\{");
            var ab = Find(bg, "AssultButton"); if (ab != null) { ab.SetActive(assault); Debug.Log("[BBPC.Boss] AssultButton " + (assault ? "visible (boss_assault presente)" : "oculto (sin boss_assault)")); }
            if (assault) Wire(bg, "AssultButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Debug.Log("[BBPC.Boss] Tracker battle_mode/boss_fight_home/click_boss_assault -> BossAssaultDialog"); OpenAssault(false); });
        }
        // BossAssaultDialog (RecoveredBossAssault). dev=true solo desde el driver (abre aunque la respuesta no traiga boss_assault).
        private void OpenAssault(bool dev)
        {
            int users = 0; if (lastPlayers != null) foreach (var sl in lastPlayers) if (sl != null && sl.player != null && sl.player.user != null && !string.IsNullOrEmpty(sl.player.user.auid)) users++; // BossFightManager.+0x38 Dictionary<string, BattleRoomUserGameModelV2> (jugadores de la sala)
            string self = fe.Account != null && fe.Account.Profile != null ? fe.Account.Profile.screen_name : null; // UserProfileManager.profile.name
            RecoveredBossAssault.Open(fe, createResp, dev && fe.Services.Season != null ? fe.Services.Season.raw : null, self, users, null);
        }
        public void DriverAssault() { if (Debug.isDebugBuild) OpenAssault(true); }
        private IEnumerator WatchTeamClose()
        {
            yield return null; while (teamDlg != null && teamDlg.IsOpen && !leaving) yield return null;
            if (!leaving) { bool host = false; string self = fe.Services.Identity.Auid; if (lastPlayers != null) foreach (var sl in lastPlayers) if (sl != null && sl.player != null && sl.player.user != null && sl.player.user.auid == self) host = sl.boss_fight != null && sl.boss_fight.duty == 1; SendStatus(host ? 2 : 1); }
        }
        // BossFightPreparePresenter.<Awake>b__15_3 0x26C98C0 (el anfitrion solo ve la pregunta simple; con mas jugadores, la de disolver la sala)
        private void AskLeave()
        {
            if (leaving || (exitTree != null && exitTree.Root != null && exitTree.Root.activeSelf)) return;
            exitTree = RecoveredOnlineAlert.AskLeaveRoom(fe, selfHost, userCount > 1, selfReadyNow, () => StartCoroutine(Leave()));
        }

        public IEnumerator Leave()
        {
            if (leaving || env == null) yield break; leaving = true;
            if (godSlaying)
            { // ExitGameRoomIfPossible: sala GuildGodSlayingRoom -> POST godslaying/quit (dry-run salvo BBPC_GODSLAYING_REAL); luego PushGuildGame -> de vuelta al dialogo de clan (VSPanelTryPopGuildGame)
                var fdq = FindObjectOfType<RecoveredFriendsDialog>(); string rid = env.data.room.id;
                if (fdq != null) yield return fdq.GuildGodSlayingQuit(rid);
                Destroy(gameObject); RecoveredFriendsDialog.PushGuildGame(); if (fdq != null) fdq.VSPanelTryPopGuildGame(); yield break;
            }
            var s = fe.Services; string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + (s.Season != null ? s.Season.season_id : 0) + ",\"room_id\":\"" + env.data.room.id + "\",\"is_invite\":false}";
            string resp = null; yield return s.PostBossAction(RouteQuit, body, v => resp = v);
            Debug.Log("[BBPC.Boss] quit -> " + (resp == null ? "null" : resp.Length > 200 ? resp.Substring(0, 200) : resp));
            try { File.WriteAllText(Path.Combine(Application.persistentDataPath, "bossfight_quit.json"), resp ?? ""); } catch { }
            var self0 = this; RecoveredArenaTransition.Play(fe, fe.transform, () => { if (self0 != null) Destroy(self0.gameObject); }); // DisconnectAndReturnTab/ShowMainBattleTab (Ghidra BossFightManager 0x2975214): ArenaTransition al salir de BossFight
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null; if (sock != null) sock.Close();
            foreach (var hc in hiddenVs) if (hc != null) hc.enabled = true;
            foreach (var t in new[] { scene, bg, hud, matchTree10, matchTree30, exitTree }) if (t != null && t.Root != null) { t.Root.SetActive(false); Destroy(t.Root); }
        }
    }
}
