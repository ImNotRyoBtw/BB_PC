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
    // MathUtils.RoundToInt 0x26B4ADC (6.0.6): Math.Round(x, 0, AwayFromZero). Lo usan el marcador, HitAction.Score (GetCurrentScore 0x26F01DC), VSMatchResult y el informe de la partida; Mathf.RoundToInt y Math.Round(x) redondean .5 al par.
    internal static class RecoveredVsRound { public static int I(double v) { return (int)Math.Round((double)(float)v, 0, MidpointRounding.AwayFromZero); } }

    // OnlineVSUDPClient (Ghidra _global\OnlineVSUDPClient.c: Connect:436, SendKeepAlivePacket:653, Send:726, ReceiveMessage:1036) para la batalla de sala privada 1v1.
    // El servidor es event_detail.udp_server (ip:port) del 1040 IN; token = room.utoken; player_id = el del jugador local (raiz del 1010 IN).
    // Comportamiento tomado de LOG_NET_v2 (UDP-WIRE-OUT/IN, decodificado con analysis\agent-reports\udp_dec.py):
    //  - Parametros por defecto {mtu 548, redundancy 1, min_duration 10, expire 300, heartbeat 100, ping_interval 5000, ping_batch 5, ack_number 30}; el servidor contesta a cada KEEP_ALIVE con un paquete solo-Parameter
    //    ({...heartbeat 1000, ping_interval 10000, ack_number 50}) que se adopta y cuyo retardo es el ping (Stats.Ping y NET_INFO).
    //  - KEEP_ALIVE (tipo 0) cada Parameter.Heartbeat ms, una sola vez, con Parameter + Stats. NET_INFO (tipo 6) cada ping_config.interval (1000 ms) enviado DOS veces (abs_id consecutivos).
    //  - HIT_ACTIONS (tipo 1) por evento, separados >= Parameter.MinDuration (10 ms); cada paquete lleva los Redundancy BattleMessage anteriores + el nuevo y se envia DOS veces. Un solo contador abs_id para todo.
    //  - Reglas de AbsPlayRoomUDPManager<T> leidas en la 6.1: token distinto = paquete descartado (OnReceiveUDPPacket 0x3476DC8), como mucho UN mensaje anterior de redundancia (SendBattleMessages 0x3478348), por encima de Mtu se quita el
    //    mensaje mas antiguo (ResizeUDPPacket 0x34790DC), socket caido = 1 s y reconexion (ReconnectIfNeed 0x2727D08), NET_INFO State = media de los 3 ultimos ping por encima del umbral (0x2CB25FC).
    // Diferencias: el ping de NET_INFO del original es ICMP, aqui es el RTT del KEEP_ALIVE; no se envian los paquetes de 64 B de ICMP ni AckTotal/AckIds/Details (LOG_NET_v2 tampoco los trae en 1v1).
    public sealed class RecoveredRoomUdp : MonoBehaviour
    {
        private sealed class Rx { public RoomUdpPacket P; public long Ticks; }
        private UdpClient client; private Thread rx; private volatile bool stop;
        private readonly ConcurrentQueue<Rx> inbox = new ConcurrentQueue<Rx>();
        private Func<long> serverNow; private string token, playerId, remote;
        private RoomUdpParameter param = new RoomUdpParameter { Mtu = 548, Redundancy = 1, MinDuration = 10, ExpireThreshold = 300, Heartbeat = 100, PingInterval = 5000, PingBatch = 5, AckNumber = 30 };
        private int absId, msgId, netInfoMs = 1000, highLatency = 100, ping; private float nextKa, nextNet;
        private long lastKaTicks; private float lastHitSend = -1f;
        private readonly object hitLock = new object();
        private readonly List<RoomUdpHitAction> pending = new List<RoomUdpHitAction>(); private long pendingSince;
        private readonly List<RoomUdpBattleMessage> recent = new List<RoomUdpBattleMessage>();
        private readonly RoomUdpReceiver rival = new RoomUdpReceiver(); private readonly List<int> lags = new List<int>(), pings = new List<int>();
        private int sentPackets, recvPackets, rivalPackets; private float nextLog;
        public bool Connected { get; private set; }
        // Estado del rival reconstruido de sus HIT_ACTIONS (campos 7 score, 9 combo, 6 hit_result; solo las acciones con Type 1 son juicios de nota).
        public string RivalPlayerId { get; private set; }
        public int RivalScore, RivalCombo, RivalPerfect, RivalGreat, RivalGood, RivalMiss, RivalActions;
        public int Ping { get { return ping; } }
        // NetState (LatencyWatcher): 0 normal, 1 latencia alta (NET_INFO State propio / del rival). -1 (rival fuera de la sala) lo pone RecoveredVsHud.SetRivalLeft con el IN 1050/1060.
        public int SelfNetState { get; private set; }
        public int RivalNetState { get { return rivalState != 0 ? rivalState : rivalSilent ? 1 : 0; } }
        // LatencyWatcher.UpdateOtherNetState 0x2C7A23C: sin NET_INFO del rival durante mas de other_high_latency_threshold (ahora - ultima recepcion - ping propio) -> latencia alta. Solo con el socket real.
        public int RivalSilentMs = 3000; private int rivalState, rivalNetAbs; private long rivalNetTicks; private bool rivalSilent;
        // Tiempo de la cancion en ms (null: aun no hay sesion). Con el se aplica la caducidad de 300 ms de DealRemoteHitActions 0x2D36600; solo con el socket real: los registros grabados se reproducen enteros.
        public Func<float> PlayTime; public int Expired { get; private set; }
        public bool Live { get { return !Sim; } }
        // Pulsacion del rival: OnlineVSPlayRoomPresenter.DealRemoteHitActions (type 0 = toque vacio -> VSPlayRivalKeyClickEffect(key,true)) y DealHitNoteAction (nota con hit_result 3/4/5 -> (key,false)). Se invoca en el hilo principal.
        public Action<int, bool> RivalKey;
        public Action<int, int> RivalPhase; // (phase_score, ts) de cada hit action rival con phase_score >= 0 (RefreshRivalPkScore)
        public Action<RoomUdpHitAction> RivalNote; // DealHitNoteAction 0x2D3BDCC: golpe de nota no caducado
        public Action<RoomUdpHitAction> RivalLast; // lastHitAction de la tanda (aunque este caducada): UpdateLag, PlayRoleHitAnim, marcador, UpdateRivalRoleIfNeed y DealLagForHideNote
        public Action<RoomUdpGlobalMessage> Global; // GLOBAL_MESSAGE del servidor, una vez por id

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
            if (Debug.isDebugBuild && RecoveredVsMatch.SimWs && host != "127.0.0.1") { Debug.LogWarning("[BBPC.RoomUdp] simws: solo 127.0.0.1"); return u; } // el par local de pruebas no sale nunca a la red
            try
            {
                u.host = host; u.port = port; u.client = u.NewClient();
                u.Connected = true; u.rx = new Thread(u.RunRx) { IsBackground = true, Name = "BBPC.RoomUdp.Rx" }; u.rx.Start();
                Debug.Log("[BBPC.RoomUdp] conectado " + u.remote + " token=" + (token ?? "").Length + " car. player=" + (playerId ?? "").Length + " car.");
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

        private string host; private int port, reconnects;
        private UdpClient NewClient() { var c = new UdpClient(); c.Connect(host, port); c.Client.ReceiveTimeout = 500; return c; }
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
                catch (SocketException e) { if (e.SocketErrorCode != SocketError.TimedOut) Reconnect(e.SocketErrorCode.ToString()); } // TimedOut = ReceiveTimeout sin datos, no es una caida
                catch (FormatException) { }
                catch (ObjectDisposedException) { Reconnect("socket cerrado"); }
                catch (Exception e) { if (!stop) Debug.Log("[BBPC.RoomUdp] rx: " + e.Message); }
            }
        }

        // OnlineVSUDPClient.ReconnectIfNeed 0x2727D08: cierra, espera 1 s y abre otro socket; los contadores siguen.
        private void Reconnect(string why)
        {
            if (stop) return; try { client.Close(); } catch { }
            for (int i = 0; i < 20 && !stop; i++) Thread.Sleep(50); if (stop) return;
            try { client = NewClient(); if (stop) client.Close(); if (++reconnects <= 3 || reconnects % 30 == 0) Debug.Log("[BBPC.RoomUdp] socket reabierto (" + reconnects + ") tras " + why); } catch (Exception e) { if (reconnects++ < 3) Debug.Log("[BBPC.RoomUdp] no reabre: " + e.Message); }
        }

        // Accion local para el rival (el original la crea al pulsar / juzgar una nota). El envio lo agrupa Update respetando MinDuration.
        // El golpe sustituye al toque aun no enviado de la misma tecla y el mismo instante (LOG_NET_v2: los que difieren en 1 ms van los dos, l.4676).
        public void AddAction(RoomUdpHitAction a)
        {
            lock (hitLock)
            {
                if (pending.Count == 0) pendingSince = Stopwatch.GetTimestamp();
                else if (a.Type == 1) { int i = pending.FindIndex(x => x.Type == 0 && x.Key == a.Key && x.TsHitOffset == a.TsHitOffset); if (i >= 0) { pending[i] = a; return; } }
                pending.Add(a);
            }
        }
        // SYNC (SendPkScore 0x2817950, SendFinishSyncMessage): mensaje propio dentro de un HIT_ACTIONS, con el mismo contador de Id, sin redundancia ni send_delay y enviado dos veces (LOG_NET_v2:4683/4686); el siguiente HIT lo repite como mensaje anterior (4695).
        public void SendSync(int type, int phase, List<RoomUdpPkResult> results)
        {
            if (!Connected || Sim) return; if (type == RoomUdpSyncEvent.Finish) SendHits(Time.unscaledTime);
            var e = new RoomUdpSyncEvent { Type = type, Phase = phase }; if (results != null) e.PkResults = results;
            var m = new RoomUdpBattleMessage { Id = ++msgId }; m.Syncs.Add(e); Remember(m);
            var p = NewPacket(RoomUdpPacket.HitActions); p.BattleMessages.Add(m); SendTwice(p);
            Debug.Log("[BBPC.RoomUdp] OUT SYNC tipo=" + type + " fase=" + phase + " resultados=" + e.PkResults.Count);
        }
        private void Remember(RoomUdpBattleMessage m) { recent.Clear(); recent.Add(m); } // solo se repite el ultimo

        private void Update()
        {
            if (!Connected) return;
            Rx r; int guard = 0;
            while (guard++ < 200 && inbox.TryDequeue(out r)) OnPacket(r.P, r.Ticks);
            DealRival();
            if (Sim) return;
            rivalSilent = rivalNetTicks == 0 || (Stopwatch.GetTimestamp() - rivalNetTicks) * 1000 / Stopwatch.Frequency - ping > RivalSilentMs; // resta el ping propio (LastPingTime +0x50); sin ningun NET_INFO la ultima recepcion es 0
            float t = Time.unscaledTime;
            if (t >= nextKa) { SendKeepAlive(); nextKa = t + Mathf.Max(0.05f, param.Heartbeat / 1000f); }
            if (t >= nextNet) { SendNetInfo(); nextNet = t + netInfoMs / 1000f; }
            if (t - lastHitSend >= param.MinDuration / 1000f) SendHits(t);
            if (t >= nextLog) { nextLog = t + 5f; Debug.Log("[BBPC.RoomUdp] ping=" + ping + "ms enviados=" + sentPackets + " recibidos=" + recvPackets + " rival(" + RivalPlayerId + ") score=" + RivalScore + " combo=" + RivalCombo + " P/G/g/M=" + RivalPerfect + "/" + RivalGreat + "/" + RivalGood + "/" + RivalMiss + " caducados=" + Expired + " tarde=" + rival.Late + " repetidos=" + rival.Duplicates); }
        }

        // OnlineVSPlayRoomPresenter.DealRemoteHitActions 0x2D36600, una vez por fotograma: primero cada accion (salvo las caducadas, que se saltan enteras) y despues el estado, solo con la ultima.
        private void DealRival()
        {
            bool timed = Live && PlayTime != null; long now = timed ? (long)PlayTime() : 0;
            foreach (var a in rival.Actions)
            {
                RivalActions++;
                if (timed && RoomUdpReceiver.Expired(a, now)) { Expired++; continue; }
                if (a.Type == 0) { if (RivalKey != null) RivalKey(a.Key, true); continue; }
                if (a.HitResult == 5) RivalPerfect++; else if (a.HitResult == 4) RivalGreat++; else if (a.HitResult == 3) RivalGood++; else if (a.HitResult == 2) RivalMiss++;
                if (a.PhaseScore >= 0 && RivalPhase != null) RivalPhase(a.PhaseScore, a.Ts);
                if (RivalKey != null && a.HitResult >= 3 && a.HitResult <= 5) RivalKey(a.Key, false);
                if (RivalNote != null) RivalNote(a);
            }
            rival.Actions.Clear(); if (!rival.LastFresh) return; rival.LastFresh = false; var l = rival.Last; RivalScore = l.Score; RivalCombo = l.Combo;
            if (timed) { lags.Add((int)(now - l.TsHitOffset)); if (lags.Count > 200) lags.RemoveRange(0, 100); }
            if (RivalLast != null) RivalLast(l);
        }
        // OnlineVSUDPLagLogger.GetLastLagAverage 0x2BF328C(AckNumber): media entera de los ultimos retrasos (cancion - ts_hit_offset de la ultima accion).
        private int LagAverage() { int n = Math.Min(param.AckNumber, lags.Count), sum = 0; if (n <= 0) return 0; for (int i = lags.Count - n; i < lags.Count; i++) sum += lags[i]; return sum / n; }
        // Con el rival fuera (SetRivalLeft) sus notas las juzga el port y el marcador sigue desde el ultimo valor recibido.
        public void LocalRivalMiss(double one) { localRival = (localRival < 0 ? RivalScore : localRival) - one; if (localRival < 0) localRival = 0; RivalScore = RecoveredVsRound.I(localRival); RivalCombo = 0; RivalMiss++; }
        private double localRival = -1;

        private RoomUdpPacket NewPacket(int type) { return new RoomUdpPacket { AbsId = ++absId, Token = token, Type = type, Ts = serverNow(), PlayerId = playerId }; }
        private void Send(RoomUdpPacket p)
        {
            try { var b = p.Serialize(); client.Send(b, b.Length); sentPackets++; } catch (Exception e) { if (!stop) Debug.Log("[BBPC.RoomUdp] tx: " + e.Message); }
        }
        private void SendKeepAlive()
        {
            var p = NewPacket(RoomUdpPacket.KeepAlive); p.Parameter = param; p.Stats = new RoomUdpStats { Ping = ping, RecentActionDelay = LagAverage() };
            lastKaTicks = Stopwatch.GetTimestamp(); Send(p);
        }
        private void SendNetInfo()
        {
            pings.Add(ping); if (pings.Count > 3) pings.RemoveAt(0); int avg = 0; foreach (int v in pings) avg += v; avg /= pings.Count;
            var n = new RoomUdpNetMessage { State = avg > highLatency ? 1 : 0, Ping = ping }; SelfNetState = n.State;
            for (int i = 0; i < 2; i++) { var p = NewPacket(RoomUdpPacket.NetInfo); p.NetMessage = n; if (i == 1) p.Ts = lastNetTs; lastNetTs = p.Ts; Send(p); }
        }
        private long lastNetTs;
        private void SendHits(float t)
        {
            List<RoomUdpHitAction> take; long since;
            lock (hitLock) { if (pending.Count == 0) return; take = new List<RoomUdpHitAction>(pending); pending.Clear(); since = pendingSince; }
            var msg = new RoomUdpBattleMessage { Id = ++msgId, Actions = take };
            var p0 = NewPacket(RoomUdpPacket.HitActions);
            if (param.Redundancy > 0) p0.BattleMessages.AddRange(recent);
            p0.BattleMessages.Add(msg); p0.SendDelay = (int)((Stopwatch.GetTimestamp() - since) * 1000 / Stopwatch.Frequency);
            Remember(msg); SendTwice(p0); lastHitSend = t;
        }
        private void SendTwice(RoomUdpPacket p0)
        {
            while (p0.BattleMessages.Count > 1 && p0.Serialize().Length > param.Mtu) p0.BattleMessages.RemoveAt(0);
            Send(p0);
            var p1 = NewPacket(RoomUdpPacket.HitActions); p1.Ts = p0.Ts; p1.BattleMessages = p0.BattleMessages; p1.SendDelay = p0.SendDelay; Send(p1); // 2.a copia (abs_id consecutivo, mismo ts y cuerpo)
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
            if (Live && p.Token != token) return;
            if (p.Type == RoomUdpPacket.GlobalMessageSync) { foreach (var g in p.GlobalMessages) if (rival.NewGlobal(g)) { Debug.Log("[BBPC.RoomUdp] GLOBAL_MESSAGE id=" + g.Id + " type=" + g.Type + " fase=" + g.PhaseId + " resultados=" + g.PkResults.Count); if (Global != null) Global(g); } return; }
            if (p.PlayerId == playerId) return;
            if (p.Type == RoomUdpPacket.HitActions) { rivalPackets++; RivalPlayerId = p.PlayerId; foreach (var m in p.BattleMessages) if (m.Id != 0) rival.Add(p.PlayerId, m); }
            else if (p.Type == RoomUdpPacket.NetInfo && p.NetMessage != null)
            {
                if (p.AbsId <= rivalNetAbs) return; rivalNetAbs = p.AbsId; rivalNetTicks = ticks; // DealNetInfoMessages 0x2C79FD8: solo el AbsId mayor
                if (rivalState != p.NetMessage.State) Debug.Log("[BBPC.RoomUdp] NET_INFO rival state=" + p.NetMessage.State + " ping=" + p.NetMessage.Ping); rivalState = p.NetMessage.State;
            }
        }
    }
}
