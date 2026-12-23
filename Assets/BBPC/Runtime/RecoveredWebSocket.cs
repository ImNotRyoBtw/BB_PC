using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // AppWSManager (Ghidra Manager/AppWSManager.c): conexion WS persistente de la app.
    // URL: AppConfigManager.GetWebSocketConfig().url = general_ws_url o ABManager.WebSocketHost()+"/ws/home"
    // (WebSocketHost = config WEBSOCKET_HOST, por defecto wss://api.makeawesomeapps.com).
    // Mensaje: {token,type,auid,ts,client_id,payload}; token="" fuera de salas (GetTokenFromAppLocation, log real "token":"").
    // Hilo propio (ClientWebSocket); el hilo principal procesa la cola en Update.
    public sealed class RecoveredWebSocket : MonoBehaviour
    {
        public const int CloseAppWithAlert = 99, GetClientStatus = 930, ServerPostAppHint = 939, AppHint = 941, PlayerReceiveToSummonWaiting = 973, PlayerReceiveUDPPingRequest = 975, PlayerSendCancelWaitingSummon = 976, PlayerReceiveSwitchToGameWS = 979, PlayerReceiveShutdownGameWS = 981,
            FriendApply = 943, FriendSendGameInvite = 950, FriendReceiveGameInvite = 951, FriendSendGameInviteReply = 952, PrivateMessage = 954, PrivateMessageResponse = 955, PrivateMessageIgnore = 956, CommonAck = 1, SendEmoticon = 3020, RequestAppHint = 940, GuildInviteNotification = 803, GuildApplyApprovedNotification = 807, GlobalLike = 958, GlobalLikeResponse = 959;
        // AppManager.CurrentAppLocation/CurrentGameLocation/GetTokenFromAppLocation: en el log real (invitacion desde la sala) 5/1/token de sala; sin sala el token es vacio.
        public static int AppLocationValue = -1, GameLocationValue = 1; public static string LocationToken = ""; public static bool IsAdShowing;
        // AppManager.ChangeLocation(app, game) -> WSSendClientStatus (930) solo si cambia (AppManager.ChangeAppLocation/ChangeGameLocation: "if same return"). Valores y pantallas: Ghidra AppManager / LoadingPresenter / SceneHelper / GameStageController
        // (menu y pestanas = app Tab* (-1 Main, -2 Adventure, -3 Battle/VS, -4 Shop, -5 Custom) con game 1 Prepare; Freeplay MainFree=1: game 2 Loading, 3 PlayRoom, 4 PlayRoomResult; sala privada app 5 VSPrivateRoom, game 1..4). Log real: 930 -1/1, -3/1, -4/1, 1/3, 5/1..4.
        public static int TabAppLocation = -1;
        public static void SetLocation(int app, int game, string token = null)
        {
            string t = token ?? LocationToken ?? "";
            if (AppLocationValue == app && GameLocationValue == game && (LocationToken ?? "") == t) return;
            AppLocationValue = app; GameLocationValue = game; LocationToken = t;
            Debug.Log("[BBPC.WS] ChangeLocation app=" + app + " game=" + game + (t.Length > 0 ? " token=<" + t.Length + ">" : ""));
            var ws = Instance; if (ws != null && ws.Connected) { ws.SendStatus(); if (app == -3) ws.Send(RequestAppHint, null, false, true); }
            // 940 RequestAppHint: sin clave payload, need_ack false, justo despues del 930 de TabBattle (-3) (V4 #823, #1989, #2547, #2705...); la respuesta es 941 AppHint {pending_friend_ts}.
        }
        // 951 recibida (ya en hilo principal): payload = AppFriendGameInviteModel {player, app_location, game_location, token, guild, refer_type...}.
        public static event Action<string> FriendInviteReceived;
        // 943 recibida (hilo principal): payload AppFriendApplyModel {friend_request}.
        public static event Action<string> FriendApplyReceived;
        // 954/955 recibidas (hilo principal): payload JSON de PrivateMessageModel {source, type, reply_client_id, emoticon, token}.
        public static event Action<string, string> PrivateMessageReceived;
        private readonly ConcurrentDictionary<string, string> pendingAcks = new ConcurrentDictionary<string, string>();
        public static RecoveredWebSocket Instance { get; private set; }
        // 941 AppHint: pending_friend_ts (la vista de Friends puede suscribirse; el port no tiene punto rojo persistente).
        public static event Action<long> PendingFriendTs;
        public static long LastPendingFriendTs { get; private set; }
        // 939 ServerPostAppHint (PeriodicTaskManager 0x3ab: ServerAppHintModel -> signInRedDot/taskRedDot = RedDotInfo(valor, ServerTimestamp)); null = clave ausente. Log real: {"has_pending_periodic_task_reward":true}.
        public static bool? PendingSignInReward { get; private set; }
        public static bool? PendingPeriodicTaskReward { get; private set; }
        public static event Action<bool?, bool?> ServerAppHint;
        // 807 GuildApplyApprovedNotification {player} y 959 GlobalLikeResponse {source,target} (hilo principal; payload JSON). Consumidor: RecoveredWsNotices.
        public static event Action<string> GuildApplyApproved, GlobalLikeReceived, GuildInviteReceived, SummonUdpPing, SummonSwitchWs; public static event Action SummonShutdownWs;
        // Solo pruebas del driver (Dev Build): inyecta un IN como si llegara por el WS de app.
        public static void DriverIn(string json) { var ws = Instance; if (Debug.isDebugBuild && ws != null) ws.HandleIn(json); }
        public static event Action SummonWaiting; // 973: RecoveredSummon muestra SummonInvitationDialog
        // SummonHelper.SendSummonReply (WS 974 PlayerSendSummonReply, need_ack): payload {type: GodReply 1 Accept / 2 Reject / 3 Block}; log real v3_2 #129: {"type":2}
        // UDPPingState (WS 920 PingUpload, need_ack): {udp_info:{ip:[rtt x5]}} (LOG_NET_v2:19359); lo llama RecoveredSummonFlow (hilo de PING).
        public string SendUdpInfo(string bodyJson) { Debug.Log("[BBPC.WS] 920 PingUpload -> " + bodyJson); return Send(920, bodyJson, true); }
        public string SendSummonReply(int reply) { Debug.Log("[BBPC.WS] 974 SummonReply type=" + reply); return Send(974, "{\"type\":" + reply + "}", true); }
        private static bool? BoolField(string json, string key)
        {
            int i = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal); if (i < 0) return null;
            i = json.IndexOf(':', i); if (i < 0) return null; i++; while (i < json.Length && json[i] == ' ') i++;
            if (string.CompareOrdinal(json, i, "true", 0, 4) == 0) return true; if (string.CompareOrdinal(json, i, "false", 0, 5) == 0) return false; return null;
        }
        public bool Connected { get; private set; }

        private RecoveredServiceClient services;
        private readonly ConcurrentQueue<Action> main = new ConcurrentQueue<Action>();
        private Thread thread; private volatile bool stop; private volatile bool closedByServer; private int serverCloses; private volatile bool capped; private volatile string wsQuery; private float nextQuery;
        private ClientWebSocket socket; private readonly object sendLock = new object();
        private string url, auid; private int reconnectMin = 3000, reconnectMax = 0; private long serverId, tsOffset; private int keepAliveMs;

        public static RecoveredWebSocket Attach(RecoveredServiceClient services)
        {
            var go = services.gameObject; var ws = go.GetComponent<RecoveredWebSocket>();
            if (ws == null) ws = go.AddComponent<RecoveredWebSocket>();
            ws.services = services; return ws;
        }
        private void Awake() { Instance = this; }
        private System.Collections.IEnumerator Start()
        {
            while (services == null || services.Identity == null || !services.Identity.HasPair || !services.TimeSynced || services.Configuration == null)
                yield return new WaitForSecondsRealtime(1f);
            auid = services.Identity.Auid; ResolveConfig(); try { wsQuery = services.WebSocketQuery(); } catch { }
            Debug.Log("[BBPC.WS] config url=" + url + " reconnectMin=" + reconnectMin + "ms max=" + reconnectMax + " keepAliveMs=" + keepAliveMs);
            StartThread();
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;
        }
        private void StartThread() { thread = new Thread(Run) { IsBackground = true, Name = "BBPC.WS" }; thread.Start(); }
        // Tope: tras 3 cierres "close by server" seguidos se deja de reconectar hasta el siguiente cambio de escena.
        private void OnSceneChanged(UnityEngine.SceneManagement.Scene a, UnityEngine.SceneManagement.Scene b)
        {
            if (capped && !stop && (thread == null || !thread.IsAlive)) { capped = false; serverCloses = 0; Debug.Log("[BBPC.WS] cambio de escena: reintento tras tope"); StartThread(); }
        }
        private void ResolveConfig()
        {
            var cfg = services.Configuration; object v; string general = null;
            // configs["websocket"] = AppWebSocketConfig {general_interval,gaming_interval,general_tolerance_time,general_ws_url}
            if (cfg.Values.TryGetValue("websocket", out v))
            {
                var map = v as Dictionary<string, object>; object u;
                if (map != null && map.TryGetValue("general_ws_url", out u)) general = u as string;
                if (map != null && map.TryGetValue("general_interval", out u) && u is long) keepAliveMs = (int)(long)u < 1000 ? (int)(long)u * 1000 : (int)(long)u; // AppWebSocket.ctor: KeepAliveIntervalMs = config+0x10
                else if (v is string) { var m = System.Text.RegularExpressions.Regex.Match((string)v, "\"general_ws_url\"\\s*:\\s*\"([^\"]*)\""); if (m.Success) general = m.Groups[1].Value; }
            }
            if (string.IsNullOrEmpty(general))
            {
                string host = null; if (cfg.Values.TryGetValue("WEBSOCKET_HOST", out v)) host = v as string;
                if (string.IsNullOrEmpty(host)) host = "wss://api.makeawesomeapps.com";
                general = host + "/ws/home";
            }
            url = general; int n;
            // Valores de ws_reconnect_* no observados en ningun log: se usan solo si app_config los trae.
            if (cfg.TryInteger("ws_reconnect_min_interval", out n) && n > 0) reconnectMin = n < 100 ? n * 1000 : n;
            if (cfg.TryInteger("ws_reconnect_max_count", out n) && n > 0) reconnectMax = n;
        }
        private void Update()
        {
            // CommonQuery usa SystemInfo/Screen: solo hilo principal; el hilo de red lee la ultima copia.
            if (services != null && Time.unscaledTime >= nextQuery) { nextQuery = Time.unscaledTime + 5f; try { wsQuery = services.WebSocketQuery(); } catch (Exception e) { Debug.LogWarning("[BBPC.WS] query: " + e.Message); } }
            if (services != null && services.CurrentServerTimestamp.HasValue) Interlocked.Exchange(ref tsOffset, services.CurrentServerTimestamp.Value - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            Action a; int guard = 0; while (guard++ < 50 && main.TryDequeue(out a)) { try { a(); } catch (Exception e) { Debug.LogWarning("[BBPC.WS] main: " + e.Message); } }
        }
        private void OnDestroy() { UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged; stop = true; try { if (socket != null) socket.Abort(); } catch { } if (Instance == this) Instance = null; }
        private void OnApplicationQuit() { stop = true; try { if (socket != null) socket.Abort(); } catch { } }

        // ---- hilo de red ----
        private void Run()
        {
            int attempts = 0, wait = reconnectMin;
            while (!stop)
            {
                bool opened = false; string reason = ""; var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    socket = new ClientWebSocket(); if (keepAliveMs > 0) socket.Options.KeepAliveInterval = TimeSpan.FromMilliseconds(keepAliveMs);
                    Debug.Log("[BBPC.WS] conectando " + url);
                    using (var cts = new CancellationTokenSource(15000)) socket.ConnectAsync(new Uri(BuildUrl()), cts.Token).Wait();
                    opened = true; attempts = 0; wait = reconnectMin; Connected = true; Debug.Log("[BBPC.WS] abierto state=" + socket.State);
                    SendStatus(); // WSOnOpen: 930
                    ReceiveLoop();
                    reason = "close status=" + socket.CloseStatus + " desc=" + socket.CloseStatusDescription;
                }
                catch (Exception e)
                {
                    var inner = e is AggregateException && e.InnerException != null ? e.InnerException : e;
                    reason = "error " + inner.GetType().Name + ": " + inner.Message + (inner is WebSocketException ? " (ws=" + ((WebSocketException)inner).WebSocketErrorCode + ")" : "");
                }
                Connected = false; try { socket.Dispose(); } catch { }
                Debug.Log("[BBPC.WS] cerrado tras " + sw.ElapsedMilliseconds + "ms: " + reason + (opened ? "" : " [handshake fallido]"));
                if (stop || closedByServer) break;
                if (opened && reason.StartsWith("close status=NormalClosure") && sw.ElapsedMilliseconds < 10000) serverCloses++; else serverCloses = 0;
                if (serverCloses >= 3) { capped = true; Debug.Log("[BBPC.WS] 3 cierres 'close by server' seguidos: sin reconectar hasta cambiar de escena"); break; }
                attempts++;
                if (reconnectMax > 0 && attempts > reconnectMax) { Debug.Log("[BBPC.WS] reconexion agotada tras " + reconnectMax); break; }
                Debug.Log("[BBPC.WS] reconectando en " + wait + "ms (intento " + attempts + ")");
                for (int t = 0; t < wait && !stop; t += 200) Thread.Sleep(200);
                wait = Math.Min(wait * 2, 60000);
            }
            Debug.Log("[BBPC.WS] hilo terminado");
        }
        // AssembleWebSocketURLStr (Ghidra URLHelper.c:109): la URL lleva CommonParams como query, igual que HTTP.
        private string BuildUrl()
        {
            try { string q = wsQuery; return string.IsNullOrEmpty(q) ? url : url + (url.Contains("?") ? "&" : "?") + q; }
            catch (Exception e) { Debug.LogWarning("[BBPC.WS] sin query comun: " + e.Message); return url; }
        }
        private void ReceiveLoop()
        {
            var buf = new byte[16384];
            while (!stop && socket.State == WebSocketState.Open)
            {
                var ms = new MemoryStream(); WebSocketReceiveResult r;
                do
                {
                    r = socket.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None).Result;
                    if (r.MessageType == WebSocketMessageType.Close) { try { socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(2000); } catch { } return; }
                    ms.Write(buf, 0, r.Count);
                } while (!r.EndOfMessage);
                if (r.MessageType == WebSocketMessageType.Text) HandleIn(Encoding.UTF8.GetString(ms.ToArray()));
            }
        }
        private void SendStatus() { Send(GetClientStatus, StatusPayload()); }
        // CreateClientStatusDict: background, server_id, app_location, game_location, is_ad_showing, token.
        // Log real (LOG_NET_v2-4): {"background":false,"server_id":-1,"app_location":-1,"game_location":1,"is_ad_showing":false} (token solo en sala).
        private string StatusPayload()
        {
            return "{\"background\":false,\"server_id\":" + Interlocked.Read(ref serverId).ToString(CultureInfo.InvariantCulture) + ",\"app_location\":" + AppLocationValue + ",\"game_location\":" + GameLocationValue + ",\"is_ad_showing\":" + (IsAdShowing ? "true" : "false") + ((LocationToken ?? "").Length > 0 ? ",\"token\":\"" + Esc(LocationToken) + "\"" : "") + "}";
        }
        private string Send(int type, string payloadJson, bool needAck = false, bool noPayload = false)
        {
            long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Interlocked.Read(ref tsOffset);
            string cid = Guid.NewGuid().ToString("N");
            string msg = "{\"token\":\"\",\"type\":" + type + ",\"auid\":\"" + Esc(auid) + "\",\"ts\":" + ts.ToString(CultureInfo.InvariantCulture) +
                ",\"client_id\":\"" + cid + "\"" + (noPayload ? "" : ",\"payload\":" + (string.IsNullOrEmpty(payloadJson) ? "{}" : payloadJson)) + (needAck ? ",\"need_ack\":true" : "") + "}";
            try
            {
                var bytes = Encoding.UTF8.GetBytes(msg);
                lock (sendLock) { if (socket == null || socket.State != WebSocketState.Open) { Debug.Log("[BBPC.WS] OUT descartado type=" + type + ": socket no abierto"); return null; } socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(5000); }
                if (needAck) pendingAcks[cid] = "type " + type;
                Debug.Log("[BBPC.WS] OUT type=" + type + " len=" + bytes.Length + " client_id=" + cid + (needAck ? " need_ack" : ""));
                return cid;
            }
            catch (Exception e) { Debug.Log("[BBPC.WS] OUT fallo type=" + type + ": " + e.Message); return null; }
        }
        private static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
        private void HandleIn(string json)
        {
            serverCloses = 0;
            int type = (int)LongField(json, "type");
            Debug.Log("[BBPC.WS] IN type=" + type + " len=" + json.Length); // sin token
            long sid = LongField(json, "server_id"); if (sid != 0) Interlocked.Exchange(ref serverId, sid);
            switch (type)
            {
                case GetClientStatus: Interlocked.Exchange(ref serverId, LongField(json, "server_id") + 1); SendStatus(); break; // WSOnMessagePrepare: responde CreateClientStatusDict con server_id = N+1 (LOG_NET_v4:98/101 IN 0 -> OUT 1, :102/105 IN 1 -> OUT 2 ...; los cambios de ubicacion posteriores reutilizan ese valor)
                case CloseAppWithAlert:
                    closedByServer = true; Debug.Log("[BBPC.WS] 99 CloseAPPWithAlert: cerrando");
                    try { socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(2000); } catch { }
                    stop = true; break;
                case AppHint:
                    long ts = LongField(json, "pending_friend_ts");
                    main.Enqueue(() => { LastPendingFriendTs = ts; Debug.Log("[BBPC.WS] AppHint pending_friend_ts=" + ts); if (PendingFriendTs != null) PendingFriendTs(ts); }); break;
                case ServerPostAppHint:
                    {
                        string pl = PayloadObject(json); bool? si = BoolField(pl, "has_pending_signin_reward"), pt = BoolField(pl, "has_pending_periodic_task_reward");
                        string gpTid = StrField(pl, "gamepad_bundle_tid"); // GamePadAppearanceManager.SubscribeHintEvent (0x2847504)
                        main.Enqueue(() => { if (si.HasValue) PendingSignInReward = si; if (pt.HasValue) PendingPeriodicTaskReward = pt; Debug.Log("[BBPC.WS] 939 AppHint signin=" + si + " periodic_task=" + pt + " gamepad_tid=" + gpTid); if (ServerAppHint != null) ServerAppHint(si, pt); RecoveredGamePadUnlocked.OnAppHint(gpTid); }); break;
                    }
                case PlayerReceiveToSummonWaiting:
                    // AppManager._StartSubscribeWSAppFriendEvents_b__21_2: si CanShowPopup y CurrentAppLocation == -3 (pestana VS) -> DialogTool.CreateSummonInvitationDialog. Summon (invocacion) no esta portado: solo se registra.
                    Debug.Log("[BBPC.WS] 973 PlayerReceiveToSummonWaiting app_location=" + AppLocationValue); main.Enqueue(() => { if (SummonWaiting != null) SummonWaiting(); }); break;
                case PlayerReceiveUDPPingRequest: // UDPPingState (d__7): payload UDPPingModel {udp_servers:[{host,ip,port}]}; el cliente hace PING UDP y responde OUT 920 {udp_info}
                    { string pl = PayloadObject(json); Debug.Log("[BBPC.WS] 975 PlayerReceiveUDPPingRequest"); main.Enqueue(() => { if (SummonUdpPing != null) SummonUdpPing(pl); }); break; }
                case PlayerReceiveSwitchToGameWS: // GlobalWebSocketState b__1_1: SwitchToIntermediateModel {ws_url} -> ModeSpecificWebSocketState (WS de partida)
                    { string pl = PayloadObject(json); Debug.Log("[BBPC.WS] 979 PlayerReceiveSwitchToGameWS"); main.Enqueue(() => { if (SummonSwitchWs != null) SummonSwitchWs(pl); }); break; }
                case PlayerReceiveShutdownGameWS: // ModeSpecificWebSocketState (__c b__? == 0x3d5): cierra el WS de partida
                    Debug.Log("[BBPC.WS] 981 PlayerReceiveShutdownGameWS"); main.Enqueue(() => { if (SummonShutdownWs != null) SummonShutdownWs(); }); break;
                case CommonAck:
                    { // WSSendMessageWithWaitResp espera la respuesta con el mismo client_id (log real: ninguna tras 950/954).
                        string rid = StrField(PayloadObject(json), "client_id") ?? StrField(json, "client_id"), what; pendingAcks.TryRemove(rid ?? "", out what);
                        Debug.Log("[BBPC.WS] CommonAck client_id=" + rid + (what != null ? " de " + what : " (sin envio pendiente)")); break;
                    }
                case FriendApply:
                    { string pl = PayloadObject(json); Debug.Log("[BBPC.WS] 943 solicitud de amistad recibida"); main.Enqueue(() => { if (FriendApplyReceived != null) FriendApplyReceived(pl); }); break; }
                case FriendReceiveGameInvite:
                    { string pl = PayloadObject(json); Debug.Log("[BBPC.WS] 951 invitacion recibida app_location=" + LongField(pl, "app_location") + " game_location=" + LongField(pl, "game_location")); main.Enqueue(() => { if (FriendInviteReceived != null) FriendInviteReceived(pl); }); break; }
                case PrivateMessage: case PrivateMessageResponse:
                    { string pl = PayloadObject(json), t = type.ToString(); Debug.Log("[BBPC.WS] " + type + " mensaje privado recibido eid=" + (StrField(pl, "eid") ?? "?") + " type=" + LongField(pl, "type")); main.Enqueue(() => { if (PrivateMessageReceived != null) PrivateMessageReceived(t, pl); }); break; }
                case GuildApplyApprovedNotification:
                    { string pl = PayloadObject(json); main.Enqueue(() => { if (GuildApplyApproved != null) GuildApplyApproved(pl); }); break; }
                case GlobalLikeResponse:
                    { string pl = PayloadObject(json); main.Enqueue(() => { if (GlobalLikeReceived != null) GlobalLikeReceived(pl); }); break; }
                case GuildInviteNotification:
                    { string pl = PayloadObject(json); Debug.Log("[BBPC.WS] 803 GuildInviteNotification"); main.Enqueue(() => { if (GuildInviteReceived != null) GuildInviteReceived(pl); }); break; }
                case SendEmoticon: Debug.Log("[BBPC.WS] stub 3020 emoticon recibido (no portado)"); break;
            }
        }
        // 950 (FriendManager.WSSendFriendGameInvite, log real LOG_NET:1152): payload {player_id,app_location,game_location,token,refer_type}, need_ack true.
        public string SendFriendGameInvite(string playerId, int referType = 1)
        {
            string pl = "{\"player_id\":\"" + Esc(playerId) + "\",\"app_location\":" + AppLocationValue + ",\"game_location\":" + GameLocationValue + ",\"token\":\"" + Esc(LocationToken) + "\",\"refer_type\":" + referType + "}";
            Debug.Log("[BBPC.WS] 950 -> " + playerId + " app_location=" + AppLocationValue + " game_location=" + GameLocationValue + " token=<" + (LocationToken ?? "").Length + " chars> refer_type=" + referType);
            return Send(FriendSendGameInvite, pl, true);
        }
        // FriendManager.WSSendGuildGameInvite (Ghidra 0x299ED18, dump.cs WSPayloadClientFriendEventModel): mismo mensaje 950 con guild_id y, segun GameStartInfo, world_boss {season_id,id,period_id,play_mode} o team_vs {season_id,period_id,faction}. Solo construye el payload (dry-run: no se envia).
        public string GuildGameInvitePayload(string playerId, string guildId, string worldBossJson, string teamVsJson)
        {
            string pl = "{\"player_id\":\"" + Esc(playerId) + "\",\"app_location\":" + AppLocationValue + ",\"game_location\":" + GameLocationValue + ",\"token\":\"" + Esc(LocationToken) + "\",\"guild_id\":\"" + Esc(guildId) + "\"";
            if (worldBossJson != null) pl += ",\"world_boss\":" + worldBossJson; if (teamVsJson != null) pl += ",\"team_vs\":" + teamVsJson;
            return pl + "}";
        }
        // 952 (WSSendFriendInviteReply): player_id del invitador, guild_id si es de clan, app/game_location propios, refer_type de la invitacion (1 por defecto), reply (1 aceptar, 2 rechazar, 3 ignorar), token de la invitacion.
        public string SendFriendInviteReply(string playerId, string guildId, string token, int referType, int reply)
        {
            string pl = "{\"player_id\":\"" + Esc(playerId) + "\",\"app_location\":" + AppLocationValue + ",\"game_location\":" + GameLocationValue + ",\"token\":\"" + Esc(token) + "\",\"refer_type\":" + (referType <= 0 ? 1 : referType) + ",\"reply\":" + reply + (string.IsNullOrEmpty(guildId) ? "" : ",\"guild_id\":\"" + Esc(guildId) + "\"") + "}";
            Debug.Log("[BBPC.WS] 952 reply=" + reply + " a " + playerId); return Send(FriendSendGameInviteReply, pl, true);
        }
        // 954 (EmotionNotificationManager.SendPrivateMessage, log real LOG_NET:1003): payload {target_id,type:1,emoticon:{...},__season_id__:0}, sin need_ack.
        public string SendPrivateEmoticon(string targetId, string emoticonJson, int seasonId = 0, string replyClientId = null)
        {
            string pl = "{\"target_id\":\"" + Esc(targetId) + "\",\"type\":1," + (string.IsNullOrEmpty(replyClientId) ? "" : "\"reply_client_id\":\"" + Esc(replyClientId) + "\",") + "\"emoticon\":" + emoticonJson + ",\"__season_id__\":" + seasonId + "}";
            Debug.Log("[BBPC.WS] 954 payload=" + pl); return Send(PrivateMessage, pl, false);
        }
        // 958 (EmoticonManager.SendLike 0x2771A10, log real LOG_NET_v2): payload {target_id, token, sub_ids:[...]}, need_ack:false. El servidor difunde el 959 a sub_ids.
        public string SendLike(string payloadJson) { Debug.Log("[BBPC.WS] 958 me gusta"); return Send(958, payloadJson, false); }
        // 956 (EmotionNotificationManager.SendPrivateMessageIgnore, 0x3BC): {target_id, content_type (IgnoreType 2 = mensaje privado), action_type (IgnoreAction 1 = ignorar, 2 = bloquear 15 min)}. refer_type/guild_id no se escriben (el parametro referType del original no se asigna al modelo).
        public string SendPrivateIgnore(string targetId, int contentType, int actionType)
        {
            string pl = "{\"target_id\":\"" + Esc(targetId) + "\",\"content_type\":" + contentType + ",\"action_type\":" + actionType + "}";
            Debug.Log("[BBPC.WS] 956 payload=" + pl); return Send(PrivateMessageIgnore, pl, false);
        }
        public long ServerNowMs() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Interlocked.Read(ref tsOffset); }
        // Objeto "payload" de un mensaje entrante (conteo de llaves respetando cadenas).
        public static string PayloadObject(string json)
        {
            int i = json.IndexOf("\"payload\"", StringComparison.Ordinal); if (i < 0) return "{}";
            i = json.IndexOf('{', i); if (i < 0) return "{}";
            int depth = 0; bool str = false;
            for (int k = i; k < json.Length; k++)
            {
                char c = json[k];
                if (str) { if (c == '\\') k++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true; else if (c == '{') depth++; else if (c == '}' && --depth == 0) return json.Substring(i, k - i + 1);
            }
            return "{}";
        }
        public static string StrField(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value : null;
        }

        public static long LongFieldPublic(string json, string key) { return LongField(json, key); }
        private static long LongField(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?\\d+)"); long v;
            return m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }
    }
}
