using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // OnlineVSTimeSyncer (6.0.6): reloj de las partidas online. _SyncTime_d__33 0x26F937C: 5 mensajes 910 cada 100 ms; por eco, delta = ts del servidor - (envio + recepcion) / 2 (0x26FA4D4, se empareja por client_id);
    // se descartan los que pasan del timeout (sync_timeout del servidor, 1000 ms si falta: AttemptSyncTime 0x29D0B94) y, si quedan mas de 3, el maximo y el minimo; SyncDeltaTime = media. Si no llega ninguno conserva el delta anterior.
    // GetSyncTime 0x26EB634 = reloj local + SyncDeltaTime. La captura real lo confirma: extra.sync_time va 41-66 ms por delante del ts del mensaje, que usa el delta HTTP (LOG_NET_v2 #401/#749/#1010).
    public sealed class RecoveredWsTimeSync
    {
        private readonly ConcurrentDictionary<string, long> sent = new ConcurrentDictionary<string, long>();
        private readonly System.Collections.Generic.List<long> deltas = new System.Collections.Generic.List<long>();
        private readonly object runLock = new object(); private long delta; private volatile bool synced;
        public int TimeoutMs = 1000;
        public bool Synced { get { return synced; } }
        private static long Local() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        public long Now(long fallback) { return synced ? Local() + Interlocked.Read(ref delta) : fallback; }
        // Hilo de red. send(client_id) manda un 910.
        public void Run(Action<string> send, Func<bool> stop)
        {
            lock (runLock)
            {
                sent.Clear(); lock (deltas) deltas.Clear();
                for (int i = 0; i < 5 && !stop(); i++) { string id = Guid.NewGuid().ToString("N"); sent[id] = Local(); send(id); Thread.Sleep(100); }
                for (int t = 0; t < TimeoutMs && !stop(); t += 20) { lock (deltas) if (deltas.Count >= 5) break; Thread.Sleep(20); }
                lock (deltas)
                {
                    int n = deltas.Count; if (n == 0) { Debug.Log("[BBPC.TimeSync] sin eco 910: conserva " + (synced ? "el delta anterior" : "el reloj HTTP")); return; }
                    deltas.Sort(); if (n > 3) { deltas.RemoveAt(n - 1); deltas.RemoveAt(0); }
                    long sum = 0; foreach (long d in deltas) sum += d;
                    Interlocked.Exchange(ref delta, sum / deltas.Count); synced = true;
                    Debug.Log("[BBPC.TimeSync] ecos=" + n + "/5 delta=" + (sum / deltas.Count) + " ms");
                }
            }
        }
        public void OnEcho(string json, long serverTs)
        {
            long now = Local(), t0; var m = System.Text.RegularExpressions.Regex.Match(json, "\"client_id\"\\s*:\\s*\"([^\"]*)\"");
            if (serverTs > 0 && m.Success && sent.TryRemove(m.Groups[1].Value, out t0) && now - t0 <= TimeoutMs) lock (deltas) deltas.Add(serverTs - (t0 + now) / 2);
        }
    }

    // OnlineVSWebSocket (sala privada): segunda conexion WS, aparte de /ws/home (RecoveredWebSocket). Evidencia: Frida LOG_NET.txt:1139-1239 (analysis\agent-reports\explor-ws.md "LOG_NET (Frida 2-dic)" punto 4).
    // URL = socket_info.ws_url (create/join) + query comun + "&room_id=<id>&battle_id=<n>". Mensaje de sala: {client_id,token:<room id>,auid,ts,type,payload,need_ack:false}.
    // Secuencia observada: IN 1010 (PlayerJoin, trae room.players) -> OUT 910 SyncTime x5 {battle_id,status:0} (~100 ms) -> OUT 1140 PlayerEnterPrepare
    // {battle_id,extra:{sync_time,sync_time_success},status:0} UNA vez; IN 930 {server_id:N} -> OUT 930 {background,server_id:N+1,app_location:5,game_location:1,is_ad_showing,token:<room id>}.
    // 1102/1103 (RoomDecorating/Decorated) son de la edicion de decoracion (boton Custom Room): no se envian aqui.
    public sealed class RecoveredRoomSocket : MonoBehaviour
    {
        private const string AllowedPrefix = "wss://api.makeawesomeapps.com/";
        private static bool Allowed(string u) { return !string.IsNullOrEmpty(u) && (u.StartsWith(AllowedPrefix, StringComparison.Ordinal) || (Debug.isDebugBuild && RecoveredVsMatch.SimWs && u.StartsWith("ws://127.0.0.1:", StringComparison.Ordinal))); } // el WS local solo para `vsmatch simws`
        private RecoveredServiceClient services;
        private readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
        private Thread rx, tx; private volatile bool stop; private volatile string query;
        private ClientWebSocket socket; private readonly object sendLock = new object();
        private string url, room, auid; private int battleId; private long tsOffset; private float nextQuery;
        private int received;
        public string PlayerId { get { return playerId; } }
        public bool Connected { get; private set; }
        // True si el WS de sala se cerro (servidor o red) sin que el cliente llamara a Close(): el original lo trata como sala perdida.
        public bool ClosedByRemote { get; private set; }
        private string udpHost; private int udpPort; private string playerId; private int syncEchoes;
        public string UdpInfoJson { get; private set; } // {"ip":[rtt x5]} para OUT 1036 status 2 (LOG_NET_v2:603)
        // Mensajes IN (JSON crudo) en el hilo principal.
        public event Action<string> Received;

        public static RecoveredRoomSocket Open(RecoveredServiceClient services, string wsUrl, string roomId, int battleId, string udpHost = null, int udpPort = 0)
        {
            if (string.IsNullOrEmpty(wsUrl) || !wsUrl.StartsWith(AllowedPrefix, StringComparison.Ordinal)) { Debug.LogWarning("[BBPC.RoomWS] ws_url no permitida: " + wsUrl); return null; }
            var go = new GameObject("BBPC.RoomSocket"); DontDestroyOnLoad(go);
            var s = go.AddComponent<RecoveredRoomSocket>();
            s.keepAliveMs = ReadGamingInterval(services); s.udpHost = udpHost; s.udpPort = udpPort; s.services = services; s.room = roomId; s.battleId = battleId; s.auid = services.Identity.Auid; s.query = services.WebSocketQuery();
            s.baseUrl = wsUrl + (string.IsNullOrEmpty(s.query) ? "" : (wsUrl.Contains("?") ? "&" : "?") + s.query); s.url = s.baseUrl + "&room_id=" + Uri.EscapeDataString(roomId) + "&battle_id=" + battleId;
            s.legacy = RecoveredLegacyRecorder.Begin(services); s.rx = new Thread(s.RunRx) { IsBackground = true, Name = "BBPC.RoomWS" }; s.rx.Start();
            return s;
        }

        // WS de matchmaking 1v1 (battle/match/v2.data.ws_url = .../ws/room?ws_id&type=match&room_type=match; Logs_frida_v3 LOG_NET_uddp.txt:462-493): sin room_id/battle_id; el cliente hace PING UDP a udp_servers[0],
        // manda OUT 920 PingUpload {udp_info,match_elapsed} y responde 930 con app_location 4. IN 1210 = TransferToSimulation, IN 1040/1042 = partida online real; el servidor cierra el WS tras el 1210.
        private bool matchMode; private RecoveredLegacyRecorder legacy; private System.Diagnostics.Stopwatch matchClock;
        public static RecoveredRoomSocket OpenMatch(RecoveredServiceClient services, string wsUrl, string udpHost, int udpPort, string playerId, System.Diagnostics.Stopwatch clock)
        {
            if (!Allowed(wsUrl)) { Debug.LogWarning("[BBPC.RoomWS] ws_url de match no permitida: " + wsUrl); return null; }
            var go = new GameObject("BBPC.MatchSocket"); DontDestroyOnLoad(go);
            var s = go.AddComponent<RecoveredRoomSocket>(); s.matchMode = true; s.matchClock = clock;
            s.keepAliveMs = ReadGamingInterval(services); s.udpHost = udpHost; s.udpPort = udpPort; s.playerId = playerId; s.services = services; s.room = ""; s.battleId = 0; s.auid = services.Identity.Auid; s.query = services.WebSocketQuery();
            s.url = wsUrl + (string.IsNullOrEmpty(s.query) ? "" : (wsUrl.Contains("?") ? "&" : "?") + s.query);
            s.legacy = RecoveredLegacyRecorder.Begin(services); s.rx = new Thread(s.RunRx) { IsBackground = true, Name = "BBPC.MatchWS" }; s.rx.Start();
            new Thread(s.RunMatchPing) { IsBackground = true, Name = "BBPC.MatchPing" }.Start();
            return s;
        }
        private volatile bool pingUploaded;
        private void RunMatchPing()
        {
            if (!string.IsNullOrEmpty(udpHost) && udpPort > 0 && !string.IsNullOrEmpty(playerId)) RunUdp();
            for (int i = 0; i < 100 && !Connected && !stop; i++) Thread.Sleep(50);
            if (stop) return;
            // SendTransferPingResultToSever 0x26DBFC0: repite el 920 cada 1000 ms hasta el IN 920 (PingUploadFinish, manager+0xE9).
            while (!stop && !pingUploaded) { Send(920, "{\"udp_info\":" + (string.IsNullOrEmpty(UdpInfoJson) ? "{}" : UdpInfoJson) + ",\"match_elapsed\":" + matchClock.ElapsedMilliseconds + "}"); for (int i = 0; i < 20 && !stop && !pingUploaded; i++) Thread.Sleep(50); }
        }

        // Tras el 1131 ya no hace falta reconectar.
        public void StopReconnect() { transferred = true; }

        public void Close()
        {
            stop = true; Connected = false;
            try { if (socket != null && socket.State == WebSocketState.Open) lock (sendLock) socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(1500); } catch { }
            try { if (socket != null) socket.Abort(); } catch { }
            Debug.Log("[BBPC.RoomWS] cerrado por el cliente");
            Destroy(gameObject);
        }

        private void Update()
        {
            if (services != null && Time.unscaledTime >= nextQuery) { nextQuery = Time.unscaledTime + 5f; try { query = services.WebSocketQuery(); } catch { } }
            if (services != null && services.CurrentServerTimestamp.HasValue) Interlocked.Exchange(ref tsOffset, services.CurrentServerTimestamp.Value - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            string m; int guard = 0;
            while (guard++ < 50 && inbox.TryDequeue(out m)) { try { if (Received != null) Received(m); } catch (Exception e) { Debug.LogWarning("[BBPC.RoomWS] main: " + e.Message); } }
        }
        private void OnDestroy() { stop = true; try { if (socket != null) socket.Abort(); } catch { } }
        private void OnApplicationQuit() { stop = true; try { if (socket != null) socket.Abort(); } catch { } }

        // OnlineVSWebSocket en matchmaking: un cierre antes del 1040/1210 reconecta (max 60 veces, cada 1000 ms, 3000 ms por intento) sin repetir el 920 si ya tuvo eco; despues del 1210 el cierre se ignora.
        private volatile bool transferred;
        private void RunRx()
        {
            if (!matchMode)
            {
                // BaseWebSocket.Socket_OnClose 0x2709574 y _Reconnect_d__52 0x2709AE0: si la primera conexion falla, sala perdida; si se corta ya abierta, reintenta en el acto y luego cada 1000 ms (60 veces, 3000 ms por intento), con room_id/battle_id actuales (WSOnReconnecting).
                bool opened = RunOnce(url, 15000);
                for (int i = 1; opened && i <= 60 && !stop && !transferred && !refused; i++)
                {
                    if (i > 1) Sleep(1000); if (stop || transferred) break; Debug.Log("[BBPC.RoomWS] sala: reconexion " + i); rejoining = true;
                    if (RunOnce(baseUrl + "&room_id=" + Uri.EscapeDataString(room) + "&battle_id=" + battleId, 3000)) i = 0;
                }
                if (!stop) ClosedByRemote = true; return;
            }
            for (int i = 0; i <= 60 && !stop && !transferred; i++) { if (i > 0) { Sleep(1000); if (stop || transferred) break; Debug.Log("[BBPC.RoomWS] match: reconexion " + i); } RunOnce(url + "&match_elapsed=" + matchClock.ElapsedMilliseconds, i == 0 ? 15000 : 3000); }
            if (!stop) ClosedByRemote = true; // reintentos agotados (WSState 0)
        }
        private volatile bool rejoining, refused; private string baseUrl;
        private bool RunOnce(string url, int connectMs)
        {
            bool opened = false; string reason = ""; var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                socket = new ClientWebSocket();
                // OnlineVSWebSocket.ctor (Ghidra OnlineVSWebSocket.c:70, VA 0x270BAD0): KeepAliveIntervalMs = AppWebSocketConfig+0x14 (gaming_interval); AppWebSocket usa +0x10 (general_interval). BaseWebSocket lo aplica como ClientWebSocket.Options.KeepAliveInterval (ping WS).
                // Sin esto el WS de sala no manda pings y el servidor lo cierra a ~16,7 s (3 pruebas: 16766/16717/16786 ms).
                int kaMs = KeepAliveMs(); if (kaMs > 0) socket.Options.KeepAliveInterval = TimeSpan.FromMilliseconds(kaMs);
                Debug.Log("[BBPC.RoomWS] KeepAliveInterval=" + kaMs + "ms (gaming_interval)");
                Debug.Log("[BBPC.RoomWS] conectando " + url.Substring(0, url.IndexOf('?') > 0 ? url.IndexOf('?') : url.Length) + " (ws_id " + (url.Contains("ws_id=") ? "ok" : "?") + ")");
                using (var cts = new CancellationTokenSource(connectMs)) socket.ConnectAsync(new Uri(url), cts.Token).Wait();
                Connected = opened = true; Debug.Log("[BBPC.RoomWS] abierto state=" + socket.State);
                var buf = new byte[32768];
                while (!stop && socket.State == WebSocketState.Open)
                {
                    var ms = new MemoryStream(); WebSocketReceiveResult r;
                    do
                    {
                        r = socket.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None).Result;
                        if (r.MessageType == WebSocketMessageType.Close) { try { socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(2000); } catch { } goto done; }
                        ms.Write(buf, 0, r.Count);
                    } while (!r.EndOfMessage);
                    if (r.MessageType == WebSocketMessageType.Text) HandleIn(Encoding.UTF8.GetString(ms.ToArray()));
                }
            done:
                reason = "close status=" + socket.CloseStatus + " desc=" + socket.CloseStatusDescription;
            }
            catch (Exception e)
            {
                var inner = e is AggregateException && e.InnerException != null ? e.InnerException : e;
                reason = "error " + inner.GetType().Name + ": " + inner.Message + (inner is WebSocketException ? " (ws=" + ((WebSocketException)inner).WebSocketErrorCode + ")" : "");
            }
            Connected = false;
            Debug.Log("[BBPC.RoomWS] cerrado tras " + sw.ElapsedMilliseconds + "ms: " + reason); return opened;
        }

        private int keepAliveMs = -1;
        private int KeepAliveMs() { return keepAliveMs; }
        // Se lee en el hilo principal (Open) para no tocar la configuracion desde el hilo de red.
        private static int ReadGamingInterval(RecoveredServiceClient services)
        {
            try
            {
                object v; var cfg = services.Configuration; if (cfg == null || !cfg.Values.TryGetValue("websocket", out v)) return 0;
                var map = v as System.Collections.Generic.Dictionary<string, object>; object u;
                if (map != null && map.TryGetValue("gaming_interval", out u) && u is long) { long n = (long)u; return (int)(n < 1000 ? n * 1000 : n); }
                if (v is string) { var m = System.Text.RegularExpressions.Regex.Match((string)v, "\"gaming_interval\"\\s*:\\s*(\\d+)"); if (m.Success) { long n = long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); return (int)(n < 1000 ? n * 1000 : n); } }
            }
            catch { }
            return 0;
        }

        private void HandleIn(string json)
        {
            int type = (int)LongField(json, "type"); received++;
            Debug.Log("[BBPC.RoomWS] IN type=" + type + " len=" + json.Length);
            inbox.Enqueue(json); if (legacy != null) legacy.AddWs(type, json);
            if (type == 910) { Interlocked.Increment(ref syncEchoes); TimeSync.OnEcho(json, LongField(json, "ts")); }
            // WSOnMessagePrepare 930: el servidor manda {server_id:N} cada 5 s y el cliente responde server_id N+1 (LOG_NET_v2:407/409, :506/508, :517/519...). Con un server_id fijo el servidor cierra el WS (~15 s).
            if (type == 920 || type == 1040 || type == 1210) pingUploaded = true; if (type == 1210) transferred = true; // con 1040 el WS sigue vivo y la partida se juega sobre el: un cierre reconecta igual que en la busqueda
            if (type == 930) Send(930, "{\"background\":false,\"server_id\":" + (LongField(json, "server_id") + 1) + ",\"app_location\":" + RecoveredWebSocket.AppLocationValue + ",\"game_location\":" + RecoveredWebSocket.GameLocationValue + ",\"is_ad_showing\":false,\"token\":\"" + Esc(room) + "\"}");
            if (received == 1 && tx == null && !matchMode)
            {
                // El primer IN es el 1010 propio: su player_id (raiz del mensaje) es el del jugador local, necesario para los PING UDP.
                var pm = System.Text.RegularExpressions.Regex.Match(json, "\"player_id\"\\s*:\\s*\"([^\"]*)\""); if (pm.Success) playerId = pm.Groups[1].Value;
                tx = new Thread(RunTx) { IsBackground = true, Name = "BBPC.RoomWS.Tx" }; tx.Start();
                if (!string.IsNullOrEmpty(udpHost) && udpPort > 0 && !string.IsNullOrEmpty(playerId)) new Thread(RunUdp) { IsBackground = true, Name = "BBPC.RoomUDP" }.Start();
            }
        }

        // OnlineVSUDPClient.Connect: al entrar a la sala el cliente abre UDP al host (udp_host:udp_port) y manda 5 PING (AbsId 1..5, ~33 ms) y el servidor los devuelve identicos
        // (LOG_NET_v2:318-332). Wire protobuf: 08 <abs> 20 02(Type PING) 28 <ts ms varint> 52 <len> <playerId>. Los RTT forman udp_info {ip:[ms x5]} (OUT 1036 status 2, v2:603).
        private void RunUdp()
        {
            try
            {
                using (var u = new System.Net.Sockets.UdpClient())
                {
                    u.Connect(udpHost, udpPort); u.Client.ReceiveTimeout = 1500;
                    string ip = ((System.Net.IPEndPoint)u.Client.RemoteEndPoint).Address.ToString();
                    var sent = new long[6]; var rtt = new int[5]; var pid = Encoding.UTF8.GetBytes(playerId);
                    for (int i = 1; i <= 5 && !stop; i++)
                    {
                        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Interlocked.Read(ref tsOffset); sent[i] = System.Diagnostics.Stopwatch.GetTimestamp();
                        var ms = new MemoryStream(); ms.WriteByte(0x08); ms.WriteByte((byte)i); ms.WriteByte(0x20); ms.WriteByte(0x02); ms.WriteByte(0x28);
                        ulong v = (ulong)now; while (v >= 0x80) { ms.WriteByte((byte)(v | 0x80)); v >>= 7; } ms.WriteByte((byte)v);
                        ms.WriteByte(0x52); ms.WriteByte((byte)pid.Length); ms.Write(pid, 0, pid.Length);
                        var b = ms.ToArray(); u.Send(b, b.Length);
                        Sleep(33);
                    }
                    int got = 0; var ep = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
                    while (got < 5 && !stop)
                    {
                        byte[] r; try { r = u.Receive(ref ep); } catch (System.Net.Sockets.SocketException) { break; }
                        if (r.Length > 1 && r[0] == 0x08 && r[1] >= 1 && r[1] <= 5 && rtt[r[1] - 1] == 0) { rtt[r[1] - 1] = (int)((System.Diagnostics.Stopwatch.GetTimestamp() - sent[r[1]]) * 1000 / System.Diagnostics.Stopwatch.Frequency); got++; }
                    }
                    UdpInfoJson = "{\"" + ip + "\":[" + string.Join(",", Array.ConvertAll(rtt, x => x.ToString())) + "]}";
                    Debug.Log("[BBPC.RoomUDP] " + udpHost + ":" + udpPort + " ecos=" + got + "/5 udp_info=" + UdpInfoJson);
                }
            }
            catch (Exception e) { Debug.Log("[BBPC.RoomUDP] fallo: " + e.Message); }
        }

        // Tras el primer IN: ~1 s, 5 x 910 (SyncTime, 100 ms), ~1 s y UN solo 1140 (LOG_NET_v2:373-401; en toda la captura solo hay 1 OUT 1140 en ws#2). sync_time_success = el servidor devolvio los ecos 910.
        private void RunTx()
        {
            Sleep(1000);
            RunSync();
            Sleep(500);
            if (stop || socket == null || socket.State != WebSocketState.Open) return;
            long ts = TimeSync.Now(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Interlocked.Read(ref tsOffset));
            Send(1140, "{\"battle_id\":" + battleId + ",\"extra\":{\"sync_time\":" + ts.ToString(CultureInfo.InvariantCulture) + ",\"sync_time_success\":" + (Interlocked.CompareExchange(ref syncEchoes, 0, 0) >= 3 ? "true" : "false") + "},\"status\":0}");
        }
        public readonly RecoveredWsTimeSync TimeSync = new RecoveredWsTimeSync();
        private void RunSync() { TimeSync.Run(id => Send(910, "{\"battle_id\":" + battleId + ",\"status\":0}", false, id), () => stop); }
        // WebSocketHelper.AttemptSyncTime: el original vuelve a sincronizar al empezar la carga de cada batalla (_TryLoadAssetsWithProgress_d__199 0x26DE098; LOG_NET_v2 l.763+).
        public void SyncTime(int battle) { battleId = battle; new Thread(RunSync) { IsBackground = true, Name = "BBPC.RoomWS.Sync" }.Start(); }
        private void Sleep(int ms) { for (int t = 0; t < ms && !stop; t += 50) Thread.Sleep(50); }

        // OUT 1000 PlayerGameLocationChange (BossFight V4_2 #1167/#1209/#1315/#2440/#2530): dict de estado de AppManager {background,server_id:-1,app_location,game_location,is_ad_showing,token:<sala>}, need_ack false.
        // BossFight (V4_2 #1209..#2469): tras IN 1040 todos los OUT (1000/1041/930/1130/1132/1180) llevan token = sala de BATALLA (room.id del 1040); con IN 1180 vuelve la sala de espera.
        public void SetRoomToken(string roomId) { if (!string.IsNullOrEmpty(roomId)) room = roomId; }
        public string RoomToken { get { return room; } }
        public void SendLocation(int app, int game)
        {
            Send(1000, "{\"background\":false,\"server_id\":-1,\"app_location\":" + app + ",\"game_location\":" + game + ",\"is_ad_showing\":false,\"token\":\"" + Esc(room) + "\"}");
        }

        // needAck = true para los mensajes de sala con respuesta IN 1 {event_detail:{request_type}} (1032 RoomHostMatch, 1034 RoomMatchCancel, 1180: V4_2 #1160/#2523/#2469).
        public void Send(int type, string payload, string clientId) { Send(type, payload, false, clientId); } // reenvios del mismo mensaje: conservan el client_id (LOG_NET_v2:18339/18363)
        public void Send(int type, string payload, bool needAck = false, string clientId = null)
        {
            long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Interlocked.Read(ref tsOffset);
            string msg = "{\"client_id\":\"" + (clientId ?? Guid.NewGuid().ToString("N")) + "\",\"token\":\"" + Esc(room) + "\",\"auid\":\"" + Esc(auid) + "\",\"ts\":" + ts.ToString(CultureInfo.InvariantCulture) + ",\"type\":" + type + ",\"payload\":" + payload + ",\"need_ack\":" + (needAck ? "true" : "false") + "}";
            try
            {
                var bytes = Encoding.UTF8.GetBytes(msg);
                lock (sendLock) { if (socket == null || socket.State != WebSocketState.Open) { Debug.Log("[BBPC.RoomWS] OUT descartado type=" + type + ": WS de sala no abierto"); return; } socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(5000); }
                Debug.Log("[BBPC.RoomWS] OUT type=" + type + " len=" + bytes.Length);
            }
            catch (Exception e) { Debug.Log("[BBPC.RoomWS] OUT fallo type=" + type + ": " + e.Message); }
        }
        private static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
        private static long LongField(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?\\d+)"); long v;
            return m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }
    }
}
