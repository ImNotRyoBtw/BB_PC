using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BBPC.UnityRuntime
{
    // Protobuf manual de NMNH.UDP (dump.cs:170797.., Ghidra NMNH\UDP\*.c). Sin dependencias de UnityEngine para poder probarlo offline (mcs).
    // Reglas observadas en los paquetes reales (LOG_NET_v2 UDP-WIRE-OUT): campos en orden ascendente, escalares a 0/null omitidos,
    // submensajes no nulos siempre escritos (Stats vacio = 3a 00), int32 negativo como varint de 10 bytes (phase_score=-1).
    public sealed class RoomUdpParameter { public int Mtu, Redundancy, MinDuration, ExpireThreshold, Heartbeat, PingInterval, PingBatch, AckNumber; }
    public sealed class RoomUdpStats { public int AckTotal, Ping, PingLoss, RecentActionDelay; public int[] AckIds; }
    public sealed class RoomUdpNetMessage { public int State, Ping; }
    public sealed class RoomUdpPkResult { public string PlayerId; public int Score; }
    public sealed class RoomUdpGlobalMessage { public int Id, Type, PhaseId; /* phase_id = campo 10 (dump 6.1 GlobalMessage) */ public List<RoomUdpPkResult> PkResults = new List<RoomUdpPkResult>(); }
    public sealed class RoomUdpHitAction { public int Type, Key, Ts, TsHitOffset, HitCheckPoint, HitResult, Score, RoleIndex, Combo, NoteType, PhaseScore; }
    // SyncEvent (BattleMessage campo 4). Type 1 = fin de la partida (SendFinishSyncMessage; LOG_NET_v2:18316), 2 = puntos de una fase PK (SendPkScore 0x2817950; LOG_NET_v2:4683).
    public sealed class RoomUdpSyncEvent { public const int Finish = 1, PkScore = 2; public int Type, Phase; public List<RoomUdpPkResult> PkResults = new List<RoomUdpPkResult>(); }
    public sealed class RoomUdpBattleMessage { public int Id; public List<RoomUdpHitAction> Actions = new List<RoomUdpHitAction>(); public List<RoomUdpSyncEvent> Syncs = new List<RoomUdpSyncEvent>(); }

    // Recepcion de AbsPlayRoomUDPManager (6.1): DealReceiveData 0x3476DC8 valida el token; DealReceiveBattleMessages 0x34770E4 guarda por jugador los Id ya vistos (acepta mensajes desordenados y descarta los repetidos por la
    // redundancia y el doble envio) y la ultima accion es la del mensaje de mayor Id. GLOBAL se deduplica por id. Sin UnityEngine para probarla offline (tools/legacy/RoomUdpCheck.cs).
    public sealed class RoomUdpReceiver
    {
        private readonly HashSet<string> seen = new HashSet<string>(); private readonly HashSet<int> globals = new HashSet<int>();
        private int lastId;
        public readonly List<RoomUdpHitAction> Actions = new List<RoomUdpHitAction>(); // sin consumir, en orden de llegada
        public RoomUdpHitAction Last; public bool LastFresh; // lastHitAction y si cambio desde el ultimo Take
        public int Duplicates, Late;
        public void Add(string player, RoomUdpBattleMessage m)
        {
            if (!seen.Add((player ?? "") + "/" + m.Id)) { Duplicates++; return; }
            if (m.Id < lastId) Late++;
            Actions.AddRange(m.Actions);
            if (m.Id >= lastId) { lastId = m.Id; if (m.Actions.Count > 0) { Last = m.Actions[m.Actions.Count - 1]; LastFresh = true; } }
        }
        public bool NewGlobal(RoomUdpGlobalMessage g) { return globals.Add(g.Id); }
        // DealRemoteHitActions 0x2D36600: con mas de 300 ms de retraso se salta el efecto; el toque se mide con TsHitOffset y el golpe con el ts de la nota.
        public const int ExpireMs = 300;
        public static bool Expired(RoomUdpHitAction a, long playTime) { return playTime - (a.Type == 0 ? a.TsHitOffset : a.Ts) > ExpireMs; }
    }

    public sealed class RoomUdpPacket
    {
        public const int KeepAlive = 0, HitActions = 1, Ping = 2, ScoreSync = 3, CoinSync = 4, GlobalMessageSync = 5, NetInfo = 6;
        public int AbsId, Type, SendDelay; public string Token, Auid, PlayerId; public long Ts;
        public RoomUdpParameter Parameter; public RoomUdpStats Stats; public RoomUdpNetMessage NetMessage;
        public List<RoomUdpBattleMessage> BattleMessages = new List<RoomUdpBattleMessage>();
        public List<RoomUdpGlobalMessage> GlobalMessages = new List<RoomUdpGlobalMessage>();

        // ---------- escritura ----------
        public byte[] Serialize()
        {
            var w = new W();
            w.Int(1, AbsId); w.Str(2, Token); w.Str(3, Auid); w.Int(4, Type); w.Long(5, Ts);
            if (Parameter != null) w.Msg(6, WParameter(Parameter));
            if (Stats != null) w.Msg(7, WStats(Stats));
            foreach (var m in BattleMessages) w.Msg(8, WBattle(m));
            w.Int(9, SendDelay); w.Str(10, PlayerId);
            foreach (var g in GlobalMessages) w.Msg(13, WGlobal(g));
            if (NetMessage != null) { var n = new W(); n.Int(1, NetMessage.State); n.Int(2, NetMessage.Ping); w.Msg(14, n.Bytes()); }
            return w.Bytes();
        }
        private static byte[] WParameter(RoomUdpParameter p) { var w = new W(); w.Int(1, p.Mtu); w.Int(2, p.Redundancy); w.Int(3, p.MinDuration); w.Int(4, p.ExpireThreshold); w.Int(5, p.Heartbeat); w.Int(6, p.PingInterval); w.Int(7, p.PingBatch); w.Int(8, p.AckNumber); return w.Bytes(); }
        private static byte[] WStats(RoomUdpStats s)
        {
            var w = new W(); w.Int(1, s.AckTotal);
            if (s.AckIds != null && s.AckIds.Length > 0) { var ids = new W(); foreach (int i in s.AckIds) ids.Varint((ulong)(long)i); w.Msg(2, ids.Bytes()); } // IsPacked
            w.Int(3, s.Ping); w.Int(4, s.PingLoss); w.Int(5, s.RecentActionDelay); return w.Bytes();
        }
        private static byte[] WBattle(RoomUdpBattleMessage m)
        {
            var w = new W(); w.Int(1, m.Id);
            foreach (var a in m.Actions)
            {
                var h = new W(); h.Int(1, a.Type); h.Int(2, a.Key); h.Int(3, a.Ts); h.Int(4, a.TsHitOffset); h.Int(5, a.HitCheckPoint); h.Int(6, a.HitResult); h.Int(7, a.Score); h.Int(8, a.RoleIndex); h.Int(9, a.Combo); h.Int(10, a.NoteType); h.Int(11, a.PhaseScore);
                w.Msg(2, h.Bytes());
            }
            foreach (var e in m.Syncs) { var h = new W(); h.Int(1, e.Type); h.Int(2, e.Phase); foreach (var k in e.PkResults) h.Msg(3, WPk(k)); w.Msg(4, h.Bytes()); }
            return w.Bytes();
        }
        private static byte[] WPk(RoomUdpPkResult p) { var r = new W(); r.Str(1, p.PlayerId); r.Int(2, p.Score); return r.Bytes(); }
        private static RoomUdpPkResult PPk(R s) { var k = new RoomUdpPkResult(); int ff, ww; while (s.Next(out ff, out ww)) { if (ff == 1 && ww == 2) k.PlayerId = s.S(); else if (ff == 2 && ww == 0) k.Score = (int)s.V(); else s.Skip(ww); } return k; }
        private static byte[] WGlobal(RoomUdpGlobalMessage g)
        {
            var w = new W(); w.Int(1, g.Id); w.Int(2, g.Type); w.Int(10, g.PhaseId);
            foreach (var p in g.PkResults) w.Msg(11, WPk(p));
            return w.Bytes();
        }

        // ---------- lectura (campos desconocidos se saltan) ----------
        public static RoomUdpPacket Parse(byte[] b)
        {
            var p = new RoomUdpPacket(); var r = new R(b, 0, b.Length); int f, wt;
            while (r.Next(out f, out wt))
            {
                switch (f)
                {
                    case 1: p.AbsId = (int)r.V(); break;
                    case 2: p.Token = r.S(); break;
                    case 3: p.Auid = r.S(); break;
                    case 4: p.Type = (int)r.V(); break;
                    case 5: p.Ts = (long)r.V(); break;
                    case 6: p.Parameter = PParameter(r.Sub()); break;
                    case 7: p.Stats = PStats(r.Sub()); break;
                    case 8: p.BattleMessages.Add(PBattle(r.Sub())); break;
                    case 9: p.SendDelay = (int)r.V(); break;
                    case 10: p.PlayerId = r.S(); break;
                    case 13: p.GlobalMessages.Add(PGlobal(r.Sub())); break;
                    case 14: { var s = r.Sub(); var n = new RoomUdpNetMessage(); int ff, ww; while (s.Next(out ff, out ww)) { if (ff == 1) n.State = (int)s.V(); else if (ff == 2) n.Ping = (int)s.V(); else s.Skip(ww); } p.NetMessage = n; break; }
                    default: r.Skip(wt); break;
                }
            }
            return p;
        }
        private static RoomUdpParameter PParameter(R r)
        {
            var p = new RoomUdpParameter(); int f, wt;
            while (r.Next(out f, out wt)) { int v = wt == 0 ? (int)r.V() : 0; if (wt != 0) { r.Skip(wt); continue; } switch (f) { case 1: p.Mtu = v; break; case 2: p.Redundancy = v; break; case 3: p.MinDuration = v; break; case 4: p.ExpireThreshold = v; break; case 5: p.Heartbeat = v; break; case 6: p.PingInterval = v; break; case 7: p.PingBatch = v; break; case 8: p.AckNumber = v; break; } }
            return p;
        }
        private static RoomUdpStats PStats(R r)
        {
            var s = new RoomUdpStats(); int f, wt;
            while (r.Next(out f, out wt))
            {
                if (f == 2 && wt == 2) { var ids = new List<int>(); var sub = r.Sub(); while (!sub.End) ids.Add((int)sub.V()); s.AckIds = ids.ToArray(); continue; }
                if (wt != 0) { r.Skip(wt); continue; }
                int v = (int)r.V(); switch (f) { case 1: s.AckTotal = v; break; case 3: s.Ping = v; break; case 4: s.PingLoss = v; break; case 5: s.RecentActionDelay = v; break; }
            }
            return s;
        }
        private static RoomUdpBattleMessage PBattle(R r)
        {
            var m = new RoomUdpBattleMessage(); int f, wt;
            while (r.Next(out f, out wt))
            {
                if (f == 1 && wt == 0) m.Id = (int)r.V();
                else if (f == 2 && wt == 2)
                {
                    var h = r.Sub(); var a = new RoomUdpHitAction(); int hf, hw;
                    while (h.Next(out hf, out hw))
                    {
                        if (hw != 0) { h.Skip(hw); continue; }
                        int v = (int)h.V();
                        switch (hf) { case 1: a.Type = v; break; case 2: a.Key = v; break; case 3: a.Ts = v; break; case 4: a.TsHitOffset = v; break; case 5: a.HitCheckPoint = v; break; case 6: a.HitResult = v; break; case 7: a.Score = v; break; case 8: a.RoleIndex = v; break; case 9: a.Combo = v; break; case 10: a.NoteType = v; break; case 11: a.PhaseScore = v; break; }
                    }
                    m.Actions.Add(a);
                }
                else if (f == 4 && wt == 2)
                {
                    var h = r.Sub(); var e = new RoomUdpSyncEvent(); int hf, hw;
                    while (h.Next(out hf, out hw)) { if (hf == 1 && hw == 0) e.Type = (int)h.V(); else if (hf == 2 && hw == 0) e.Phase = (int)h.V(); else if (hf == 3 && hw == 2) e.PkResults.Add(PPk(h.Sub())); else h.Skip(hw); }
                    m.Syncs.Add(e);
                }
                else r.Skip(wt); // events(3): el port no los usa en 1v1
            }
            return m;
        }
        private static RoomUdpGlobalMessage PGlobal(R r)
        {
            var g = new RoomUdpGlobalMessage(); int f, wt;
            while (r.Next(out f, out wt))
            {
                if (f == 1 && wt == 0) g.Id = (int)r.V(); else if (f == 2 && wt == 0) g.Type = (int)r.V(); else if (f == 10 && wt == 0) g.PhaseId = (int)r.V();
                else if (f == 11 && wt == 2) g.PkResults.Add(PPk(r.Sub()));
                else r.Skip(wt);
            }
            return g;
        }

        private sealed class W
        {
            private readonly MemoryStream ms = new MemoryStream();
            public byte[] Bytes() { return ms.ToArray(); }
            public void Varint(ulong v) { while (v >= 0x80) { ms.WriteByte((byte)(v | 0x80)); v >>= 7; } ms.WriteByte((byte)v); }
            private void Tag(int f, int wt) { Varint((ulong)((f << 3) | wt)); }
            public void Int(int f, int v) { if (v == 0) return; Tag(f, 0); Varint((ulong)(long)v); } // negativo = 10 bytes (int32 protobuf)
            public void Long(int f, long v) { if (v == 0) return; Tag(f, 0); Varint((ulong)v); }
            public void Str(int f, string s) { if (string.IsNullOrEmpty(s)) return; var b = Encoding.UTF8.GetBytes(s); Tag(f, 2); Varint((ulong)b.Length); ms.Write(b, 0, b.Length); }
            public void Msg(int f, byte[] b) { Tag(f, 2); Varint((ulong)b.Length); ms.Write(b, 0, b.Length); }
        }
        private sealed class R
        {
            private readonly byte[] b; private int i; private readonly int end;
            public R(byte[] buf, int start, int stop) { b = buf; i = start; end = stop; }
            public bool End { get { return i >= end; } }
            public bool Next(out int f, out int wt) { f = 0; wt = 0; if (i >= end) return false; ulong k = V(); f = (int)(k >> 3); wt = (int)(k & 7); return true; }
            public ulong V() { ulong r = 0; int s = 0; while (true) { if (i >= end) throw new FormatException("varint truncado"); byte c = b[i++]; r |= (ulong)(c & 0x7f) << s; s += 7; if (c < 0x80) return r; if (s > 70) throw new FormatException("varint largo"); } }
            public R Sub() { int n = (int)V(); if (n < 0 || i + n > end) throw new FormatException("longitud invalida"); var r = new R(b, i, i + n); i += n; return r; }
            public string S() { var s = Sub(); return Encoding.UTF8.GetString(b, s.i, s.end - s.i); }
            public void Skip(int wt) { if (wt == 0) V(); else if (wt == 2) Sub(); else if (wt == 5) i += 4; else if (wt == 1) i += 8; else throw new FormatException("wire type " + wt); }
        }
    }
}
