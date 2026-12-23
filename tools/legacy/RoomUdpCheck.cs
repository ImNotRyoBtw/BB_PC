// Comprobacion sin Unity de RecoveredRoomUdpProto.cs contra los paquetes reales. Uso: RoomUdpCheck.exe <LOG_NET_v2.txt> (el log no esta en el repo y aqui solo se imprimen cuentas).
// Compilar: mcs/csc RoomUdpCheck.cs ..\..\Assets\BBPC\Runtime\RecoveredRoomUdpProto.cs
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text.RegularExpressions; using BBPC.UnityRuntime;
static class RoomUdpCheck
{
    static byte[] B(string h) { var r = new byte[h.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = Convert.ToByte(h.Substring(i * 2, 2), 16); return r; }
    static bool Same(byte[] a, byte[] b) { return a.Length == b.Length && a.SequenceEqual(b); }
    static int fails; static void Check(string what, bool ok, string more) { if (!ok) fails++; Console.WriteLine((ok ? "ok    " : "FALLO ") + what + "  " + more); }
    sealed class Raw { public int line; public bool outgoing; public byte[] b; public RoomUdpPacket p; }
    static int Main(string[] a)
    {
        var rx = new Regex(@"\[UDP-WIRE-(OUT|IN)\].*?HEX ([0-9a-f]+)\s*$"); var all = new List<Raw>(); int line = 0, same = 0, diff = 0; var byType = new SortedDictionary<string, int>();
        foreach (var l in File.ReadLines(a[0]))
        {
            line++; var m = rx.Match(l); if (!m.Success || (m.Groups[1].Value == "OUT" && !l.Contains("(send)"))) continue; var b = B(m.Groups[2].Value); if (b.Length < 8 || b[0] == 0 || b.Skip(8).Take(8).All(x => x == 0x58)) continue; // ICMP
            RoomUdpPacket p; try { p = RoomUdpPacket.Parse(b); } catch (FormatException) { continue; }
            if (Same(p.Serialize(), b)) { same++; string k = m.Groups[1].Value + " tipo " + p.Type; int c; byType.TryGetValue(k, out c); byType[k] = c + 1; } else if (diff++ < 5) Console.WriteLine("  distinto l." + line + " tipo " + p.Type);
            all.Add(new Raw { line = line, outgoing = m.Groups[1].Value == "OUT", b = b, p = p });
        }
        Check("leer y volver a escribir cada paquete da los mismos bytes", diff == 0 && same > 1000, same + " iguales, " + diff + " distintos");
        foreach (var kv in byType) Console.WriteLine("        " + kv.Key + ": " + kv.Value);
        // SYNC construido campo a campo como RecoveredRoomUdp.SendSync, con la identidad del paquete real
        int syncs = 0; bool ok = true;
        foreach (var r in all.Where(x => x.outgoing && x.p.BattleMessages.Count == 1 && x.p.BattleMessages[0].Syncs.Count == 1))
        {
            var e0 = r.p.BattleMessages[0].Syncs[0]; var e = new RoomUdpSyncEvent { Type = e0.Type, Phase = e0.Phase }; foreach (var k in e0.PkResults) e.PkResults.Add(new RoomUdpPkResult { PlayerId = k.PlayerId, Score = k.Score });
            var m = new RoomUdpBattleMessage { Id = r.p.BattleMessages[0].Id }; m.Syncs.Add(e);
            var p = new RoomUdpPacket { AbsId = r.p.AbsId, Token = r.p.Token, Type = RoomUdpPacket.HitActions, Ts = r.p.Ts, PlayerId = r.p.PlayerId }; p.BattleMessages.Add(m); syncs++; ok &= Same(p.Serialize(), r.b) && (e.Type != RoomUdpSyncEvent.PkScore || e.PkResults[0].PlayerId == r.p.PlayerId);
        }
        Check("SYNC como lo escribe el port = SYNC real", ok && syncs >= 10, syncs + " paquetes (el propio va primero)");
        // Golpes con checkpoint: 0 en cabeza y Miss, 1..n en los checkpoints de cada nota
        var chk = new Dictionary<string, List<int>>(); int withChk = 0; var seenOut = new HashSet<int>();
        foreach (var r in all.Where(x => x.outgoing)) foreach (var m in r.p.BattleMessages) if (seenOut.Add(m.Id)) foreach (var h in m.Actions) if (h.Type == 1 && h.HitResult != 2) { string k = h.Ts + "/" + h.Key; List<int> q; if (!chk.TryGetValue(k, out q)) chk[k] = q = new List<int>(); q.Add(h.HitCheckPoint); if (h.HitCheckPoint > 0) withChk++; }
        Check("HitCheckPoint real = 0,1,2..n por nota", chk.Values.All(q => q.Select((v, i) => v == i).All(x => x)), chk.Count + " notas, " + withChk + " checkpoints");
        // Recepcion con los mensajes del rival: en orden, con perdida + repeticion + desorden
        var ins = all.Where(x => !x.outgoing && x.p.Type == RoomUdpPacket.HitActions).ToList(); var clean = Feed(ins); int total = clean.Item1;
        var rnd = new Random(7); var bad = new List<Raw>(); foreach (var r in ins) { if (rnd.Next(100) < 10) continue; bad.Add(r); if (rnd.Next(100) < 10) bad.Add(r); }
        for (int i = 0; i + 4 < bad.Count; i += 3) if (rnd.Next(100) < 30) { var t = bad[i]; bad[i] = bad[i + 4]; bad[i + 4] = t; }
        var got = Feed(bad); Check("10 % de perdida, repetidos y desorden", got.Item1 == total && got.Item2 == clean.Item2, got.Item1 + "/" + total + " acciones, ultima puntuacion " + got.Item2 + "/" + clean.Item2 + ", fuera de orden " + got.Item3);
        var rcv = new RoomUdpReceiver(); Func<int, int, RoomUdpBattleMessage> M = (id, sc) => { var m = new RoomUdpBattleMessage { Id = id }; m.Actions.Add(new RoomUdpHitAction { Type = 1, Score = sc }); return m; };
        rcv.Add("r", M(5, 50)); rcv.Add("r", M(4, 40)); rcv.Add("r", M(5, 50)); Check("mensaje atrasado: se acepta y el estado sigue siendo el del Id mayor", rcv.Actions.Count == 2 && rcv.Last.Score == 50, "");
        var hit = new RoomUdpHitAction { Type = 1, Ts = 1000, TsHitOffset = 1100 }; var key = new RoomUdpHitAction { Type = 0, TsHitOffset = 1100 };
        Check("caducidad: golpe por ts, toque por ts_hit_offset, estricto > 300", !RoomUdpReceiver.Expired(hit, 1300) && RoomUdpReceiver.Expired(hit, 1301) && !RoomUdpReceiver.Expired(key, 1400) && RoomUdpReceiver.Expired(key, 1401), "");
        var g = all.Where(x => x.p.GlobalMessages.Count > 0).Select(x => x.p).ToList(); var gr = new RoomUdpReceiver(); var phases = new List<int>(); foreach (var p in g) foreach (var x in p.GlobalMessages) if (gr.NewGlobal(x)) phases.Add(x.PhaseId);
        Check("GLOBAL: una vez por fase", phases.SequenceEqual(new[] { 0, 1, 2, 3 }), g.Count + " paquetes -> fases " + string.Join(",", phases)); Console.WriteLine(fails == 0 ? "sin fallos" : fails + " fallos"); return fails;
    }
    static Tuple<int, int, int> Feed(List<Raw> l) { var r = new RoomUdpReceiver(); foreach (var x in l) foreach (var m in x.p.BattleMessages) r.Add(x.p.PlayerId, m); return Tuple.Create(r.Actions.Count, r.Last.Score, r.Late); }
}
