using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // OnlineVSUDPClient (Ghidra _global\OnlineVSUDPClient.c: Connect:436, SendKeepAlivePacket:653, Send:726, ReceiveMessage:1036) para la batalla de sala privada 1v1.
    // El servidor es event_detail.udp_server (ip:port) del 1040 IN; token = room.utoken; player_id = el del jugador local (raiz del 1010 IN).
    // Comportamiento tomado de LOG_NET_v2 (UDP-WIRE-OUT/IN, decodificado con analysis\agent-reports\udp_dec.py):
    //  - Parametros por defecto {mtu 548, redundancy 1, min_duration 10, expire 300, heartbeat 100, ping_interval 5000, ping_batch 5, ack_number 30}; el servidor contesta a cada KEEP_ALIVE con un paquete solo-Parameter
    //    ({...heartbeat 1000, ping_interval 10000, ack_number 50}) que se adopta y cuyo retardo es el ping (Stats.Ping y NET_INFO).
    //  - KEEP_ALIVE (tipo 0) cada Parameter.Heartbeat ms, una sola vez, con Parameter + Stats. NET_INFO (tipo 6) cada ping_config.interval (1000 ms) enviado DOS veces (abs_id consecutivos).
    //  - HIT_ACTIONS (tipo 1) por evento, separados >= Parameter.MinDuration (10 ms); cada paquete lleva los Redundancy BattleMessage anteriores + el nuevo y se envia DOS veces. Un solo contador abs_id para todo.
    // NO verificado (sin Ghidra de AbsPlayRoomUDPManager<T>): el origen de RecentActionDelay (omitido), la duplicacion exacta, la regla de NetMessage.State (3 muestras seguidas >= umbral, inferida del log),
    // los paquetes crudos de 64 B (~3/s, no se envian) y los SyncEvent de fases PK (no se envian).
    public sealed class RecoveredRoomUdp : MonoBehaviour
    {
        private sealed class Rx { public RoomUdpPacket P; public long Ticks; }
        private UdpClient client; private Thread rx; private volatile bool stop;
        private readonly ConcurrentQueue<Rx> inbox = new ConcurrentQueue<Rx>();
        private Func<long> serverNow; private string token, playerId, remote;
        private RoomUdpParameter param = new RoomUdpParameter { Mtu = 548, Redundancy = 1, MinDuration = 10, ExpireThreshold = 300, Heartbeat = 100, PingInterval = 5000, PingBatch = 5, AckNumber = 30 };
        private int absId, msgId, netInfoMs = 1000, highLatency = 100, ping, highCount; private float nextKa, nextNet;
        private long lastKaTicks; private float lastHitSend = -1f;
        private readonly object hitLock = new object();
        private readonly List<RoomUdpHitAction> pending = new List<RoomUdpHitAction>(); private long pendingSince;
        private readonly List<RoomUdpBattleMessage> recent = new List<RoomUdpBattleMessage>();
        private readonly Dictionary<string, int> lastMsgByPlayer = new Dictionary<string, int>();
        private int sentPackets, recvPackets, rivalPackets; private float nextLog;
        public bool Connected { get; private set; }
        // Estado del rival reconstruido de sus HIT_ACTIONS (campos 7 score, 9 combo, 6 hit_result; solo las acciones con Type 1 son juicios de nota).
        public string RivalPlayerId { get; private set; }
        public int RivalScore, RivalCombo, RivalPerfect, RivalGreat, RivalGood, RivalMiss, RivalActions;
        public int Ping { get { return ping; } }
        // NetState (LatencyWatcher): 0 normal, 1 latencia alta (NET_INFO State propio / del rival), -1 desconectado (no portado: sin deteccion de rival caido).
        public int SelfNetState { get; private set; }
        public int RivalNetState { get; private set; }
        // Pulsacion del rival: OnlineVSPlayRoomPresenter.DealRemoteHitActions (type 0 = toque vacio -> VSPlayRivalKeyClickEffect(key,true)) y DealHitNoteAction (nota con hit_result 3/4/5 -> (key,false)). Se invoca en el hilo principal.
        public Action<int, bool> RivalKey;
        public Action<int, int> RivalPhase; // (phase_score, ts) de cada hit action rival con phase_score >= 0 (RefreshRivalPkScore); se invoca en el hilo de red

        // Solo Development Build (paso "vssim" del driver): sin socket; los paquetes del rival se inyectan en el mismo buzon que usa el hilo de recepcion.
        public bool Sim { get; private set; }
        private int simMsgId;
        public static RecoveredRoomUdp OpenSim(string playerId)
        {
            var go = new GameObject("BBPC.RoomUdp.Sim"); DontDestroyOnLoad(go);
            var u = go.AddComponent<RecoveredRoomUdp>(); u.Sim = true; u.Connected = true; u.playerId = playerId; u.serverNow = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); return u;
        }
        public void InjectRival(string rivalPlayerId, RoomUdpHitAction a)
        {
            var p = new RoomUdpPacket { AbsId = ++absId, Type = RoomUdpPacket.HitActions, PlayerId = rivalPlayerId };
            var m = new RoomUdpBattleMessage { Id = ++simMsgId }; m.Actions.Add(a); p.BattleMessages.Add(m); inbox.Enqueue(new Rx { P = p, Ticks = Stopwatch.GetTimestamp() });
        }
        public void InjectRivalNet(string rivalPlayerId, int state)
        {
            inbox.Enqueue(new Rx { P = new RoomUdpPacket { AbsId = ++absId, Type = RoomUdpPacket.NetInfo, PlayerId = rivalPlayerId, NetMessage = new RoomUdpNetMessage { State = state, Ping = 0 } }, Ticks = Stopwatch.GetTimestamp() });
        }

        public static RecoveredRoomUdp Open(Func<long> serverNow, string host, int port, string token, string playerId, int netInfoIntervalMs, int highLatencyThreshold)
        {
            var go = new GameObject("BBPC.RoomUdp"); DontDestroyOnLoad(go);
            var u = go.AddComponent<RecoveredRoomUdp>();
            u.serverNow = serverNow; u.token = token; u.playerId = playerId; u.remote = host + ":" + port;
            if (netInfoIntervalMs > 0) u.netInfoMs = netInfoIntervalMs; if (highLatencyThreshold > 0) u.highLatency = highLatencyThreshold;
            try
            {
                u.client = new UdpClient(); u.client.Connect(host, port); u.client.Client.ReceiveTimeout = 500;
                u.Connected = true; u.rx = new Thread(u.RunRx) { IsBackground = true, Name = "BBPC.RoomUdp.Rx" }; u.rx.Start();
                Debug.Log("[BBPC.RoomUdp] conectado " + u.remote + " token=" + token + " player=" + playerId);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.RoomUdp] no conecta " + u.remote + ": " + e.Message); }
            return u;
        }

        public void Close()
        {
            stop = true; Connected = false;
            try { if (client != null) client.Close(); } catch { }
            Debug.Log("[BBPC.RoomUdp] cerrado enviados=" + sentPackets + " recibidos=" + recvPackets + " rival=" + rivalPackets + " rivalScore=" + RivalScore);
            Destroy(gameObject);
        }
        private void OnDestroy() { stop = true; try { if (client != null) client.Close(); } catch { } }

        private void RunRx()
        {
            var ep = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
            while (!stop)
            {
                try
                {
                    var b = client.Receive(ref ep); long ticks = Stopwatch.GetTimestamp();
                    inbox.Enqueue(new Rx { P = RoomUdpPacket.Parse(b), Ticks = ticks });
                }
                catch (SocketException) { }
                catch (FormatException) { }
                catch (ObjectDisposedException) { return; }
                catch (Exception e) { if (!stop) Debug.Log("[BBPC.RoomUdp] rx: " + e.Message); }
            }
        }

        // Accion local para el rival (el original la crea al pulsar / juzgar una nota). El envio lo agrupa Update respetando MinDuration.
        public void AddAction(RoomUdpHitAction a) { lock (hitLock) { if (pending.Count == 0) pendingSince = Stopwatch.GetTimestamp(); pending.Add(a); } }

        private void Update()
        {
            if (!Connected) return;
            Rx r; int guard = 0;
            while (guard++ < 200 && inbox.TryDequeue(out r)) OnPacket(r.P, r.Ticks);
            if (Sim) return;
            float t = Time.unscaledTime;
            if (t >= nextKa) { SendKeepAlive(); nextKa = t + Mathf.Max(0.05f, param.Heartbeat / 1000f); }
            if (t >= nextNet) { SendNetInfo(); nextNet = t + netInfoMs / 1000f; }
            if (t - lastHitSend >= param.MinDuration / 1000f) SendHits(t);
            if (t >= nextLog) { nextLog = t + 5f; Debug.Log("[BBPC.RoomUdp] ping=" + ping + "ms enviados=" + sentPackets + " recibidos=" + recvPackets + " rival(" + RivalPlayerId + ") score=" + RivalScore + " combo=" + RivalCombo + " P/G/g/M=" + RivalPerfect + "/" + RivalGreat + "/" + RivalGood + "/" + RivalMiss); }
        }

        private RoomUdpPacket NewPacket(int type) { return new RoomUdpPacket { AbsId = ++absId, Token = token, Type = type, Ts = serverNow(), PlayerId = playerId }; }
        private void Send(RoomUdpPacket p)
        {
            try { var b = p.Serialize(); client.Send(b, b.Length); sentPackets++; } catch (Exception e) { if (!stop) Debug.Log("[BBPC.RoomUdp] tx: " + e.Message); }
        }
        private void SendKeepAlive()
        {
            var p = NewPacket(RoomUdpPacket.KeepAlive); p.Parameter = param; p.Stats = new RoomUdpStats { Ping = ping };
            lastKaTicks = Stopwatch.GetTimestamp(); Send(p);
        }
        private void SendNetInfo()
        {
            highCount = ping >= highLatency ? highCount + 1 : 0;
            var n = new RoomUdpNetMessage { State = highCount >= 3 ? 1 : 0, Ping = ping }; SelfNetState = n.State;
            for (int i = 0; i < 2; i++) { var p = NewPacket(RoomUdpPacket.NetInfo); p.NetMessage = n; if (i == 1) p.Ts = lastNetTs; lastNetTs = p.Ts; Send(p); }
        }
        private long lastNetTs;
        private void SendHits(float t)
        {
            List<RoomUdpHitAction> take; long since;
            lock (hitLock) { if (pending.Count == 0) return; take = new List<RoomUdpHitAction>(pending); pending.Clear(); since = pendingSince; }
            var msg = new RoomUdpBattleMessage { Id = ++msgId, Actions = take };
            var p0 = NewPacket(RoomUdpPacket.HitActions);
            int keep = Math.Max(0, Math.Min(param.Redundancy, recent.Count));
            for (int i = recent.Count - keep; i < recent.Count; i++) p0.BattleMessages.Add(recent[i]);
            p0.BattleMessages.Add(msg); p0.SendDelay = (int)((Stopwatch.GetTimestamp() - since) * 1000 / Stopwatch.Frequency);
            recent.Add(msg); while (recent.Count > 8) recent.RemoveAt(0);
            Send(p0);
            var p1 = NewPacket(RoomUdpPacket.HitActions); p1.Ts = p0.Ts; p1.BattleMessages = p0.BattleMessages; p1.SendDelay = p0.SendDelay; Send(p1); // 2.a copia (abs_id consecutivo, mismo ts y cuerpo)
            lastHitSend = t;
        }

        private void OnPacket(RoomUdpPacket p, long ticks)
        {
            recvPackets++;
            if (p.Type == RoomUdpPacket.KeepAlive && p.Parameter != null && string.IsNullOrEmpty(p.PlayerId))
            {
                // Eco del servidor al KEEP_ALIVE: adopta los parametros y mide el RTT contra el ultimo KEEP_ALIVE enviado.
                var np = p.Parameter; if (np.Heartbeat > 0) param = np;
                if (lastKaTicks != 0) ping = (int)((ticks - lastKaTicks) * 1000 / Stopwatch.Frequency);
                return;
            }
            if (p.PlayerId == playerId) return;
            if (p.Type == RoomUdpPacket.HitActions)
            {
                rivalPackets++; RivalPlayerId = p.PlayerId; int last; lastMsgByPlayer.TryGetValue(p.PlayerId ?? "", out last);
                foreach (var m in p.BattleMessages)
                {
                    if (m.Id <= last) continue; last = m.Id;
                    foreach (var a in m.Actions)
                    {
                        RivalActions++; RivalScore = a.Score; RivalCombo = a.Combo; if (a.Type == 1 && a.PhaseScore >= 0 && RivalPhase != null) RivalPhase(a.PhaseScore, a.Ts);
                        if (RivalKey != null) { if (a.Type == 0) RivalKey(a.Key, true); else if (a.HitResult >= 3 && a.HitResult <= 5) RivalKey(a.Key, false); }
                        if (a.Type == 1) { if (a.HitResult == 5) RivalPerfect++; else if (a.HitResult == 4) RivalGreat++; else if (a.HitResult == 3) RivalGood++; else if (a.HitResult == 2) RivalMiss++; }
                    }
                }
                lastMsgByPlayer[p.PlayerId ?? ""] = last;
            }
            else if (p.Type == RoomUdpPacket.NetInfo && p.NetMessage != null) { RivalNetState = p.NetMessage.State; if (rivalPackets == 0 || p.NetMessage.State != 0) Debug.Log("[BBPC.RoomUdp] NET_INFO rival state=" + p.NetMessage.State + " ping=" + p.NetMessage.Ping); }
            else if (p.Type == RoomUdpPacket.GlobalMessageSync)
            {
                foreach (var g in p.GlobalMessages) { var s = "GLOBAL_MESSAGE id=" + g.Id + " type=" + g.Type; foreach (var k in g.PkResults) s += " " + k.PlayerId + "=" + k.Score; Debug.Log("[BBPC.RoomUdp] " + s + " (sin HUD de fases PK en el port)"); }
            }
        }
    }
}
