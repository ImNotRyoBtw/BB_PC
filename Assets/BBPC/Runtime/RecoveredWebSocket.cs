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
        public const int CloseAppWithAlert = 99, GetClientStatus = 930, AppHint = 941,
            FriendReceiveGameInvite = 951, SendEmoticon = 3020;
        public static RecoveredWebSocket Instance { get; private set; }
        // 941 AppHint: pending_friend_ts (la vista de Friends puede suscribirse; el port no tiene punto rojo persistente).
        public static event Action<long> PendingFriendTs;
        public static long LastPendingFriendTs { get; private set; }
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
        // app_location=-1 (TabMain) / game_location=0: valor de la pantalla principal; no hay log real del payload.
        private string StatusPayload()
        {
            return "{\"background\":false,\"server_id\":" + Interlocked.Read(ref serverId).ToString(CultureInfo.InvariantCulture) + ",\"app_location\":-1,\"game_location\":0,\"is_ad_showing\":false,\"token\":\"\"}";
        }
        private void Send(int type, string payloadJson)
        {
            long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Interlocked.Read(ref tsOffset);
            string msg = "{\"token\":\"\",\"type\":" + type + ",\"auid\":\"" + Esc(auid) + "\",\"ts\":" + ts.ToString(CultureInfo.InvariantCulture) +
                ",\"client_id\":\"" + Guid.NewGuid().ToString("N") + "\",\"payload\":" + (string.IsNullOrEmpty(payloadJson) ? "{}" : payloadJson) + "}";
            try
            {
                var bytes = Encoding.UTF8.GetBytes(msg);
                lock (sendLock) { if (socket == null || socket.State != WebSocketState.Open) return; socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(5000); }
                Debug.Log("[BBPC.WS] OUT type=" + type + " len=" + bytes.Length);
            }
            catch (Exception e) { Debug.Log("[BBPC.WS] OUT fallo type=" + type + ": " + e.Message); }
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
                case GetClientStatus: SendStatus(); break; // WSOnMessagePrepare: responde CreateClientStatusDict
                case CloseAppWithAlert:
                    closedByServer = true; Debug.Log("[BBPC.WS] 99 CloseAPPWithAlert: cerrando");
                    try { socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(2000); } catch { }
                    stop = true; break;
                case AppHint:
                    long ts = LongField(json, "pending_friend_ts");
                    main.Enqueue(() => { LastPendingFriendTs = ts; Debug.Log("[BBPC.WS] AppHint pending_friend_ts=" + ts); if (PendingFriendTs != null) PendingFriendTs(ts); }); break;
                case FriendReceiveGameInvite: Debug.Log("[BBPC.WS] stub 951 invitacion recibida (no portado)"); break;
                case SendEmoticon: Debug.Log("[BBPC.WS] stub 3020 emoticon recibido (no portado)"); break;
            }
        }
        // Stubs (no portado todavia): invitaciones 950/952 y emoticon 3020. Solo log, no envian.
        public void SendFriendGameInvite(string playerId) { Debug.Log("[BBPC.WS] stub 950 invitar a " + playerId + " (no portado)"); }
        public void SendFriendInviteReply(string inviteId, int reply) { Debug.Log("[BBPC.WS] stub 952 respuesta " + reply + " (no portado)"); }
        public void SendEmoticonMessage(string emoticonId) { Debug.Log("[BBPC.WS] stub 3020 emoticon " + emoticonId + " (no portado)"); }

        private static long LongField(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?\\d+)"); long v;
            return m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }
    }
}
