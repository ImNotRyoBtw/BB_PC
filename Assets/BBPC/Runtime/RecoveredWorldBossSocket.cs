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
    // WS de modo (BossFightWebSocket / WorldBossManager._WSConnect). Distinto de RecoveredRoomSocket (sala): aqui el WS se abre ANTES de que exista sala
    // (LOG_NET_v4:50-100): connect, 5 x 910 (SyncTime), OUT 1032 RoomHostMatch, IN 1 (ack), OUT 1000 (game_location), 930 {server_id:N} -> N+1 cada 5 s.
    // URL: ws_url (con ws_id) + query comun, SIN room_id/battle_id (RoomSocket los anade para sala). Token de mensaje "" hasta el 1040 (room.id).
    public sealed class RecoveredWorldBossSocket : MonoBehaviour
    {
        private const string AllowedPrefix = "wss://api.makeawesomeapps.com/";
        private RecoveredServiceClient services;
        private readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
        private Thread rx; private volatile bool stop; private ClientWebSocket socket; private readonly object sendLock = new object();
        private string url, auid; private long tsOffset; private int keepAliveMs;
        public string Token = ""; public int AppLocation = 8, GameLocation = 1;
        public bool Connected { get; private set; }
        public bool ClosedByRemote { get; private set; }
        public event Action<string> Received; // JSON crudo, hilo principal
        public string LogPath; public bool Local { get; private set; }

        public static RecoveredWorldBossSocket Open(RecoveredServiceClient services, string wsUrl, string logName)
        {
            bool local = Debug.isDebugBuild && wsUrl != null && wsUrl.StartsWith("ws://127.0.0.1:", StringComparison.Ordinal); // tools/legacy/worldboss_ws_sim.py
            if (string.IsNullOrEmpty(wsUrl) || !local && !wsUrl.StartsWith(AllowedPrefix, StringComparison.Ordinal)) { Debug.LogWarning("[BBPC.WB.WS] ws_url no permitida: " + wsUrl); return null; }
            var go = new GameObject("BBPC.WorldBossSocket"); DontDestroyOnLoad(go);
            var s = go.AddComponent<RecoveredWorldBossSocket>(); s.services = services; s.Local = local; s.auid = services.Identity.Auid; s.LogPath = Path.Combine(Application.persistentDataPath, logName);
            string q = services.WebSocketQuery(); s.url = wsUrl + (string.IsNullOrEmpty(q) ? "" : (wsUrl.Contains("?") ? "&" : "?") + q);
            s.keepAliveMs = ReadGamingInterval(services);
            s.rx = new Thread(s.Run) { IsBackground = true, Name = "BBPC.WBWS" }; s.rx.Start();
            return s;
        }

        public void Close()
        {
            stop = true; Connected = false;
            try { if (socket != null && socket.State == WebSocketState.Open) lock (sendLock) socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(1500); } catch { }
            try { if (socket != null) socket.Abort(); } catch { }
            Debug.Log("[BBPC.WB.WS] cerrado por el cliente"); Destroy(gameObject);
        }

        private void Update()
        {
            if (services != null && services.CurrentServerTimestamp.HasValue) Interlocked.Exchange(ref tsOffset, services.CurrentServerTimestamp.Value - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            string m; int guard = 0;
            while (guard++ < 50 && inbox.TryDequeue(out m)) { try { if (Received != null) Received(m); } catch (Exception e) { Debug.LogWarning("[BBPC.WB.WS] main: " + e); } }
        }
        private void OnDestroy() { stop = true; try { if (socket != null) socket.Abort(); } catch { } }
        private void OnApplicationQuit() { stop = true; try { if (socket != null) socket.Abort(); } catch { } }

        // Igual que RecoveredRoomSocket.RunRx (BaseWebSocket._Reconnect_d__52 0x2709AE0). WorldBossManager.WSOnReconnecting 0x29A5B44: room_id y battle_id de la sala, sin battle_id en la preparacion (game_location 1).
        public int BattleId;
        public void SendLocation(int game) { GameLocation = game; Send(1000, "{\"background\":false,\"server_id\":-1,\"app_location\":" + AppLocation + ",\"game_location\":" + game + ",\"is_ad_showing\":false" + (string.IsNullOrEmpty(Token) ? "" : ",\"token\":\"" + Esc(Token) + "\"") + "}"); } // LOG_NET_v4:130/359/24483
        private void Run()
        {
            bool opened = RunOnce(url, 15000);
            for (int i = 1; opened && i <= 60 && !stop; i++)
            {
                if (i > 1) for (int t = 0; t < 1000 && !stop; t += 50) Thread.Sleep(50); if (stop) break; Debug.Log("[BBPC.WB.WS] reconexion " + i);
                string room = Token; if (RunOnce(url + (string.IsNullOrEmpty(room) ? "" : "&room_id=" + Uri.EscapeDataString(room) + (AppLocation == 8 && GameLocation == 1 ? "" : "&battle_id=" + BattleId)), 3000)) i = 0;
            }
            if (!stop) ClosedByRemote = true;
        }
        private bool RunOnce(string url, int connectMs)
        {
            bool opened = false; string reason = ""; var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                socket = new ClientWebSocket(); if (keepAliveMs > 0) socket.Options.KeepAliveInterval = TimeSpan.FromMilliseconds(keepAliveMs);
                using (var cts = new CancellationTokenSource(connectMs)) socket.ConnectAsync(new Uri(url), cts.Token).Wait();
                Connected = opened = true; Debug.Log("[BBPC.WB.WS] abierto");
                new Thread(Sync) { IsBackground = true }.Start();
                var buf = new byte[65536];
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
            done: reason = "close status=" + socket.CloseStatus + " desc=" + socket.CloseStatusDescription;
            }
            catch (Exception e) { var inner = e is AggregateException && e.InnerException != null ? e.InnerException : e; reason = "error " + inner.GetType().Name + ": " + inner.Message; }
            Connected = false; Debug.Log("[BBPC.WB.WS] cerrado tras " + sw.ElapsedMilliseconds + "ms: " + reason); return opened;
        }

        // 5 x 910 a 100 ms (LOG_NET_v4:69-82: payload ausente, need_ack false).
        public readonly RecoveredWsTimeSync TimeSync = new RecoveredWsTimeSync(); // reloj de la partida (OnlineVSTimeSyncer)
        private void Sync() { TimeSync.Run(id => SendRaw(910, null, false, null, id), () => stop); }

        private void HandleIn(string json)
        {
            int type = (int)LongField(json, "type");
            try { File.AppendAllText(LogPath, json + "\n"); } catch { }
            if (type == 910) TimeSync.OnEcho(json, LongField(json, "ts"));
            inbox.Enqueue(json);
            // WSOnMessagePrepare 930: {server_id:N} -> responder N+1 (mismo contrato que la sala).
            if (type == 930) SendRaw(930, "{\"background\":false,\"server_id\":" + (LongField(json, "server_id") + 1) + ",\"app_location\":" + AppLocation + ",\"game_location\":" + GameLocation + ",\"is_ad_showing\":false" + (string.IsNullOrEmpty(Token) ? "" : ",\"token\":\"" + Esc(Token) + "\"") + "}", false, null);
        }

        public void Send(int type, string payload, bool needAck = false) { SendRaw(type, payload, needAck, string.IsNullOrEmpty(Token) ? null : Token); }

        private void SendRaw(int type, string payload, bool needAck, string token, string clientId = null)
        {
            long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Interlocked.Read(ref tsOffset);
            var sb = new StringBuilder("{\"client_id\":\"" + (clientId ?? Guid.NewGuid().ToString("N")) + "\"");
            if (token != null) sb.Append(",\"token\":\"").Append(Esc(token)).Append('"');
            sb.Append(",\"auid\":\"").Append(Esc(auid)).Append("\",\"ts\":").Append(ts.ToString(CultureInfo.InvariantCulture)).Append(",\"type\":").Append(type);
            if (payload != null) sb.Append(",\"payload\":").Append(payload);
            sb.Append(",\"need_ack\":").Append(needAck ? "true" : "false").Append('}');
            try
            {
                var bytes = Encoding.UTF8.GetBytes(sb.ToString());
                lock (sendLock) { if (socket == null || socket.State != WebSocketState.Open) { Debug.Log("[BBPC.WB.WS] OUT descartado type=" + type); return; } socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(5000); }
                if (type != 910 && type != 930) Debug.Log("[BBPC.WB.WS] OUT type=" + type + " " + (sb.Length > 300 ? sb.ToString(0, 300) : sb.ToString()));
            }
            catch (Exception e) { Debug.Log("[BBPC.WB.WS] OUT fallo type=" + type + ": " + e.Message); }
        }

        // PING UDP (OnlineVSUDPClient / PingHelper): 5 paquetes protobuf 08 <abs> 20 02 28 <ts> 52 <len> <playerId>; devuelve {"ip":[rtt x5]} (udp_info de 1032). Igual que la sala (LOG_NET_v4:47-64).
        public static string UdpPing(string host, int port, string playerId, long tsOffsetMs)
        {
            try
            {
                using (var u = new System.Net.Sockets.UdpClient())
                {
                    u.Connect(host, port); u.Client.ReceiveTimeout = 1500;
                    string ip = ((System.Net.IPEndPoint)u.Client.RemoteEndPoint).Address.ToString();
                    var sent = new long[6]; var rtt = new int[5]; var pid = Encoding.UTF8.GetBytes(playerId ?? "");
                    for (int i = 1; i <= 5; i++)
                    {
                        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + tsOffsetMs; sent[i] = System.Diagnostics.Stopwatch.GetTimestamp();
                        var ms = new MemoryStream(); ms.WriteByte(0x08); ms.WriteByte((byte)i); ms.WriteByte(0x20); ms.WriteByte(0x02); ms.WriteByte(0x28);
                        ulong v = (ulong)now; while (v >= 0x80) { ms.WriteByte((byte)(v | 0x80)); v >>= 7; } ms.WriteByte((byte)v);
                        ms.WriteByte(0x52); ms.WriteByte((byte)pid.Length); ms.Write(pid, 0, pid.Length);
                        var b = ms.ToArray(); u.Send(b, b.Length); Thread.Sleep(33);
                    }
                    int got = 0; var ep = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
                    while (got < 5)
                    {
                        byte[] r; try { r = u.Receive(ref ep); } catch (System.Net.Sockets.SocketException) { break; }
                        if (r.Length > 1 && r[0] == 0x08 && r[1] >= 1 && r[1] <= 5 && rtt[r[1] - 1] == 0) { rtt[r[1] - 1] = Math.Max(1, (int)((System.Diagnostics.Stopwatch.GetTimestamp() - sent[r[1]]) * 1000 / System.Diagnostics.Stopwatch.Frequency)); got++; }
                    }
                    Debug.Log("[BBPC.WB.UDP] " + host + ":" + port + " ecos=" + got + "/5");
                    return "{\"" + ip + "\":[" + string.Join(",", Array.ConvertAll(rtt, x => x.ToString())) + "]}";
                }
            }
            catch (Exception e) { Debug.Log("[BBPC.WB.UDP] fallo: " + e.Message); return null; }
        }

        private static int ReadGamingInterval(RecoveredServiceClient services)
        {
            try
            {
                object v; var cfg = services.Configuration; if (cfg == null || !cfg.Values.TryGetValue("websocket", out v)) return 0;
                var map = v as System.Collections.Generic.Dictionary<string, object>; object u;
                if (map != null && map.TryGetValue("gaming_interval", out u) && u is long) { long n = (long)u; return (int)(n < 1000 ? n * 1000 : n); }
            }
            catch { }
            return 0;
        }
        private static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
        private static long LongField(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?\\d+)"); long v;
            return m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }
    }
}
