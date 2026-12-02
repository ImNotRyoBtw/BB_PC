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
    // OnlineVSWebSocket (sala privada): segunda conexion WS, aparte de /ws/home (RecoveredWebSocket). Evidencia: Frida LOG_NET.txt:1139-1239 (analysis\agent-reports\explor-ws.md "LOG_NET (Frida 2-dic)" punto 4).
    // URL = socket_info.ws_url (create/join) + query comun + "&room_id=<id>&battle_id=<n>". Mensaje de sala: {client_id,token:<room id>,auid,ts,type,payload,need_ack:false}.
    // Secuencia observada: IN 1010 (PlayerJoin, trae room.players) -> OUT 910 SyncTime x5 {battle_id,status:0} (~100 ms) -> OUT 1140 PlayerEnterPrepare
    // {battle_id,extra:{sync_time,sync_time_success:false},status:0} cada ~2.5 s; IN 930 -> OUT 930 {background,server_id:1,app_location:5,game_location:1,is_ad_showing,token:<room id>}.
    // 1102/1103 (RoomDecorating/Decorated) son de la edicion de decoracion (boton Custom Room): no se envian aqui.
    public sealed class RecoveredRoomSocket : MonoBehaviour
    {
        private const string AllowedPrefix = "wss://api.makeawesomeapps.com/";
        private RecoveredServiceClient services;
        private readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
        private Thread rx, tx; private volatile bool stop; private volatile string query;
        private ClientWebSocket socket; private readonly object sendLock = new object();
        private string url, room, auid; private int battleId; private long tsOffset; private float nextQuery;
        private int received;
        public bool Connected { get; private set; }
        // Mensajes IN (JSON crudo) en el hilo principal.
        public event Action<string> Received;

        public static RecoveredRoomSocket Open(RecoveredServiceClient services, string wsUrl, string roomId, int battleId)
        {
            if (string.IsNullOrEmpty(wsUrl) || !wsUrl.StartsWith(AllowedPrefix, StringComparison.Ordinal)) { Debug.LogWarning("[BBPC.RoomWS] ws_url no permitida: " + wsUrl); return null; }
            var go = new GameObject("BBPC.RoomSocket"); DontDestroyOnLoad(go);
            var s = go.AddComponent<RecoveredRoomSocket>();
            s.services = services; s.room = roomId; s.battleId = battleId; s.auid = services.Identity.Auid; s.query = services.WebSocketQuery();
            s.url = wsUrl + (string.IsNullOrEmpty(s.query) ? "" : (wsUrl.Contains("?") ? "&" : "?") + s.query) + "&room_id=" + Uri.EscapeDataString(roomId) + "&battle_id=" + battleId;
            s.rx = new Thread(s.RunRx) { IsBackground = true, Name = "BBPC.RoomWS" }; s.rx.Start();
            return s;
        }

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

        private void RunRx()
        {
            string reason = ""; var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                socket = new ClientWebSocket();
                Debug.Log("[BBPC.RoomWS] conectando " + url.Substring(0, url.IndexOf('?') > 0 ? url.IndexOf('?') : url.Length) + " (ws_id " + (url.Contains("ws_id=") ? "ok" : "?") + ")");
                using (var cts = new CancellationTokenSource(15000)) socket.ConnectAsync(new Uri(url), cts.Token).Wait();
                Connected = true; Debug.Log("[BBPC.RoomWS] abierto state=" + socket.State);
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
            Debug.Log("[BBPC.RoomWS] cerrado tras " + sw.ElapsedMilliseconds + "ms: " + reason);
        }

        private void HandleIn(string json)
        {
            int type = (int)LongField(json, "type"); received++;
            Debug.Log("[BBPC.RoomWS] IN type=" + type + " len=" + json.Length);
            inbox.Enqueue(json);
            if (type == 930) Send(930, "{\"background\":false,\"server_id\":1,\"app_location\":" + RecoveredWebSocket.AppLocationValue + ",\"game_location\":" + RecoveredWebSocket.GameLocationValue + ",\"is_ad_showing\":false,\"token\":\"" + Esc(room) + "\"}");
            if (received == 1 && tx == null) { tx = new Thread(RunTx) { IsBackground = true, Name = "BBPC.RoomWS.Tx" }; tx.Start(); }
        }

        // Tras el primer IN: ~1 s, 5 x 910 (SyncTime, 100 ms) y luego 1140 cada 2.5 s (LOG_NET.txt:1156-1226).
        private void RunTx()
        {
            Sleep(1000);
            for (int i = 0; i < 5 && !stop; i++) { Send(910, "{\"battle_id\":" + battleId + ",\"status\":0}"); Sleep(100); }
            Sleep(1000);
            while (!stop && socket != null && socket.State == WebSocketState.Open)
            {
                long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Interlocked.Read(ref tsOffset);
                Send(1140, "{\"battle_id\":" + battleId + ",\"extra\":{\"sync_time\":" + ts.ToString(CultureInfo.InvariantCulture) + ",\"sync_time_success\":false},\"status\":0}");
                Sleep(2500);
            }
        }
        private void Sleep(int ms) { for (int t = 0; t < ms && !stop; t += 50) Thread.Sleep(50); }

        public void Send(int type, string payload)
        {
            long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Interlocked.Read(ref tsOffset);
            string msg = "{\"client_id\":\"" + Guid.NewGuid().ToString("N") + "\",\"token\":\"" + Esc(room) + "\",\"auid\":\"" + Esc(auid) + "\",\"ts\":" + ts.ToString(CultureInfo.InvariantCulture) + ",\"type\":" + type + ",\"payload\":" + payload + ",\"need_ack\":false}";
            try
            {
                var bytes = Encoding.UTF8.GetBytes(msg);
                lock (sendLock) { if (socket == null || socket.State != WebSocketState.Open) return; socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(5000); }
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
