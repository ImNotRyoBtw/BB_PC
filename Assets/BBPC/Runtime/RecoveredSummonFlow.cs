using System;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Flujo del invocado (BeingSummoned) tras aceptar (OUT 974 {type:1}). Evidencia: uploads\logs_frida_v2\LOG_NET_v2.txt:19309-19365 y LOG_NET_v4.txt:26951-27000.
    //   IN 975 {udp_servers:[{host,ip,port} x3]} -> 5 PING UDP por servidor (08 <abs> 20 02 28 <ts> 52 <len> <player_id>, eco identico) -> OUT 920 {udp_info:{ip:[rtt x5]}} (need_ack; IN 1 request_type 920)
    //   -> espera (app_location 11; BeingSummonedPresenter: matchTimeText + cancelButton) -> OUT 976 PlayerSendCancelWaitingSummon (need_ack) si se cancela (BeingSummonedSubState.Cancel, 0x3d0).
    //   IN 979 SwitchToGameWS {ws_url} (GlobalWebSocketState b__1_1 -> ModeSpecificWebSocketState: abre el WS de la partida; sin captura real) / IN 981 ShutdownGameWS (cierra ese WS): solo registro.
    // No portado: BeingSummonedPresenter (escena de espera con matchTimeText/cancelButton: su prefab no esta en ningun pack convertido) ni la partida de dios (979). Red: OUT 920 solo con BBPC_SUMMON_REAL=1 en Dev (como 974).
    public static class RecoveredSummonFlow
    {
        public sealed class Srv { public string host, ip; public int port; }
        public sealed class PingPayload { public Srv[] udp_servers; }
        public sealed class SwitchPayload { public string ws_url; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            RecoveredWebSocket.SummonUdpPing -= OnPing; RecoveredWebSocket.SummonUdpPing += OnPing;
            RecoveredWebSocket.SummonSwitchWs -= OnSwitch; RecoveredWebSocket.SummonSwitchWs += OnSwitch;
            RecoveredWebSocket.SummonShutdownWs -= OnShutdown; RecoveredWebSocket.SummonShutdownWs += OnShutdown;
        }

        private static void OnSwitch(string payload)
        {
            SwitchPayload p = null; try { p = SongCatalog.Read<SwitchPayload>(payload); } catch { }
            Debug.Log("[BBPC.Summon] 979 SwitchToGameWS ws_url=" + (p != null ? p.ws_url : "?") + " (partida de dios no portada: no se conecta)");
        }
        private static void OnShutdown() { Debug.Log("[BBPC.Summon] 981 ShutdownGameWS (sin WS de partida abierto)"); }

        private static void OnPing(string payload)
        {
            PingPayload p = null; try { p = SongCatalog.Read<PingPayload>(payload); } catch (Exception e) { Debug.LogWarning("[BBPC.Summon] 975 ilegible: " + e.Message); }
            if (p == null || p.udp_servers == null || p.udp_servers.Length == 0) { Debug.LogWarning("[BBPC.Summon] 975 sin udp_servers"); return; }
            var fe = UnityEngine.Object.FindObjectOfType<RecoveredFrontend>();
            string pid = fe != null && fe.Account != null && fe.Account.ServerProfile != null && fe.Account.ServerProfile.user != null ? fe.Account.ServerProfile.user.player_id : null;
            if (string.IsNullOrEmpty(pid)) { Debug.LogWarning("[BBPC.Summon] 975: sin player_id propio"); return; }
            var srv = p.udp_servers; var ws = RecoveredWebSocket.Instance; bool real = RecoveredNetPolicy.SendUnverified("BBPC_SUMMON_REAL"); // isDebugBuild: solo hilo principal
            new Thread(() =>
            {
                var sb = new StringBuilder("{"); bool first = true;
                foreach (var s in srv)
                {
                    if (s == null || string.IsNullOrEmpty(s.ip) || s.port <= 0) continue;
                    string rtts = Ping(s, pid, ws);
                    if (!first) sb.Append(','); first = false; sb.Append('"').Append(s.ip).Append("\":").Append(rtts);
                }
                string info = sb.Append('}').ToString();
                Debug.Log("[BBPC.Summon] 975 PING UDP listo udp_info=" + info);
                {
                    string body = "{\"udp_info\":" + info + "}";
                    if (!real || ws == null) Debug.Log("[BBPC.Summon] DRY-RUN: OUT 920 " + body + " no enviado (BBPC_SUMMON_REAL=1 para enviarlo)");
                    else ws.SendUdpInfo(body);
                }
            }) { IsBackground = true, Name = "BBPC.SummonPing" }.Start();
        }

        // 5 PING por servidor (AbsId 1..5, ~33 ms), igual que RecoveredRoomSocket.RunUdp (LOG_NET_v2:318-332). Devuelve "[r1,..,r5]" (0 = sin eco).
        private static string Ping(Srv s, string pid, RecoveredWebSocket ws)
        {
            var rtt = new int[5];
            try
            {
                using (var u = new System.Net.Sockets.UdpClient())
                {
                    u.Connect(s.ip, s.port); u.Client.ReceiveTimeout = 1500;
                    var sent = new long[6]; var pb = Encoding.UTF8.GetBytes(pid);
                    for (int i = 1; i <= 5; i++)
                    {
                        long now = ws != null ? ws.ServerNowMs() : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); sent[i] = System.Diagnostics.Stopwatch.GetTimestamp();
                        var ms = new MemoryStream(); ms.WriteByte(0x08); ms.WriteByte((byte)i); ms.WriteByte(0x20); ms.WriteByte(0x02); ms.WriteByte(0x28);
                        ulong v = (ulong)now; while (v >= 0x80) { ms.WriteByte((byte)(v | 0x80)); v >>= 7; } ms.WriteByte((byte)v);
                        ms.WriteByte(0x52); ms.WriteByte((byte)pb.Length); ms.Write(pb, 0, pb.Length);
                        var b = ms.ToArray(); u.Send(b, b.Length); Thread.Sleep(33);
                    }
                    int got = 0; var ep = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
                    while (got < 5)
                    {
                        byte[] r; try { r = u.Receive(ref ep); } catch (System.Net.Sockets.SocketException) { break; }
                        if (r.Length > 1 && r[0] == 0x08 && r[1] >= 1 && r[1] <= 5 && rtt[r[1] - 1] == 0) { rtt[r[1] - 1] = Math.Max(1, (int)((System.Diagnostics.Stopwatch.GetTimestamp() - sent[r[1]]) * 1000 / System.Diagnostics.Stopwatch.Frequency)); got++; }
                    }
                }
            }
            catch (Exception e) { Debug.Log("[BBPC.Summon] PING " + s.ip + ":" + s.port + " fallo: " + e.Message); }
            return "[" + string.Join(",", Array.ConvertAll(rtt, x => x.ToString())) + "]";
        }
    }
}
