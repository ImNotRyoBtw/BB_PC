"""Partida 1v1 contra una persona, toda en 127.0.0.1 (driver: `vsmatch simws <clave>`). Servidor WS + UDP y el rival de LOG_NET_v2 (sus golpes reales, nota a nota).
Uso: python vs_human_sim.py <ws_1040_in_vs_asset.json> <LOG_NET_v2.txt> <carta wab_8rZ.json.gz> [loss=10] [leave=ms] [wsdrop=ms] [silent=ms] [pk=200,400,303,100] [seconds=600]
  loss: % de datagramas perdidos en cada sentido, mas repetidos y desorden   leave: el rival abandona (IN 1050)   wsdrop: corta el WS una vez   silent: el rival deja de mandar NET_INFO 6 s
  pk: puntos que el servidor da al rival en cada fase (SYNC y GLOBAL), distintos de los que suman sus golpes: el port tiene que decidir con ellos
Los dos jugadores llevan 3 roles (el 2.o, el BF por defecto). El 1130 y el 1132 se responden al tercer intento y el 1130 del rival llega antes que el propio.
Comprueba lo que manda el port con las reglas del original (DealHitActionToHoldNote, RoleIndex, SYNC de PK). No imprime identidades ni usa la red externa."""
import base64, copy, gzip, hashlib, json, random, re, socket, struct, sys, threading, time
sys.path.insert(0, __file__.rsplit('\\', 1)[0].rsplit('/', 1)[0])
from match_ws_sim_util import frame, need, vi, pb, enc
opt = dict(a.split('=') for a in sys.argv[4:]); LOSS = int(opt.get('loss', 0)); LEAVE = int(opt.get('leave', 0)); WSDROP = int(opt.get('wsdrop', 0)); SILENT = int(opt.get('silent', 0)); T0 = time.time(); rnd = random.Random(3)
OFF = [None]
ms = lambda: int(time.time() * 1000) + (OFF[0] or 0) # hora de servidor que usa el port (se toma de su primer paquete)
def log(*a): print('%7.0f' % ((time.time() - T0) * 1000), *a, flush=True)
SELF, RIVAL, TOKEN = 'sim-self-1', 'sim-rival', 'sim-token'
base = json.load(open(sys.argv[1], encoding='utf8')); chart = json.loads(gzip.open(sys.argv[3]).read()); room = base['payload']['room']; ev = base['payload']['event_detail']; phases = [p['phase'] for p in ev['pk_phases_v2']]
flags = {(a['ts'], a['key']): a for a in chart['actions'] if a.get('action_flag') == 1}

# ---- rival: mensajes IN del log con sus identidades cambiadas ----
script = []; seen = set(); idx = 0
for l in open(sys.argv[2], encoding='utf8', errors='replace'):
    m = re.search(r'\[UDP-WIRE-IN\].*?HEX ([0-9a-f]+)\s*$', l)
    if not m: continue
    try: p = pb(bytes.fromhex(m.group(1)))
    except Exception: continue
    if dict((f, v) for f, v in p if f == 4).get(4) != 1: continue
    for f, v in p:
        if f != 8: continue
        b = pb(v); mid = dict(b)[1]
        if mid in seen: continue
        seen.add(mid); acts = [dict(pb(x)) for g, x in b if g == 2]; syncs = [pb(x) for g, x in b if g == 4]
        for a in acts:
            if idx: a[8] = idx
            if a.get(1) == 1 and a.get(6, 0) != 2 and not a.get(5) and (a.get(3, 0), a.get(2, 0)) in flags: idx = (idx + 1) % 3
        if acts: script.append((max(a.get(4, 0) for a in acts) + 60, mid, acts, None))
        for s in syncs:
            d = dict(s); r = [dict(pb(x)) for g, x in s if g == 3]; script.append((phases[d.get(2, 0)]['end'] + 300 if d.get(1) == 2 else 10 ** 9, mid, [], (d.get(1), d.get(2, 0), [k.get(2, 0) for k in r])))
if 'pk' in opt:
    P = [int(x) for x in opt['pk'].split(',')]; script = [(t, m, x, (y[0], y[1], [P[y[1]]] + y[2][1:]) if y and y[0] == 2 else y) for t, m, x, y in script]
script.sort(key=lambda x: (x[0], x[1])); log('rival: %d mensajes, %d acciones, cambios de rol hasta el indice %d' % (len(script), sum(len(x[2]) for x in script), idx))
act = lambda a: enc([(k, a[k]) for k in sorted(a) if a[k]])
def battle(mid, acts, sync):
    b = [(1, mid)] + [(2, act(a)) for a in acts]
    if sync: b.append((4, enc([(1, sync[0])] + ([(2, sync[1])] if sync[1] else []) + [(3, enc([(1, p)] + ([(2, s)] if s else []))) for p, s in zip((RIVAL, SELF), sync[2])])))
    return enc(b)

class G: song0 = None; est = None; addr = None; gone = False; got = {}; raw = []; abs = 0; syncs = {}; finish = 0; sent1130 = []; sent1132 = []; conns = 0; ws = None; auid = ''; dropped = 0; over = False; result = None; net = 0; ka = 0; started = False
def song(): z = G.song0 if G.song0 is not None else G.est; return -10 ** 6 if z is None else ms() - z

U = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); U.bind(('127.0.0.1', 8772))
def out(b, twice=True):
    for _ in range(2 if twice else 1):
        if rnd.randrange(100) < LOSS: G.dropped += 1; continue
        if LOSS and rnd.randrange(100) < 20: threading.Timer(rnd.uniform(.01, .09), lambda b=b: U.sendto(b, G.addr)).start()
        else: U.sendto(b, G.addr)
def pkt(t, body, pid=RIVAL): G.abs += 1; return enc([(1, G.abs), (2, TOKEN)] + ([(4, t)] if t else []) + [(5, ms())] + body + ([(10, pid)] if pid else []))
def rx():
    while True:
        try: b, a = U.recvfrom(4096)
        except OSError: continue
        G.addr = a; p = pb(b); d = dict(p); t = d.get(4, 0)
        if OFF[0] is None: OFF[0] = d.get(5, 0) - int(time.time() * 1000); log('reloj del port: %+d ms respecto al PC' % OFF[0])
        if d.get(2) != TOKEN.encode() or d.get(10) != SELF.encode(): log('FALLO token o player_id'); continue
        if t == 0: G.ka += 1; out(enc([(2, TOKEN), (5, ms()), (6, enc([(1, 548), (2, 1), (3, 10), (4, 300), (5, 1000), (6, 10000), (7, 5), (8, 50)]))]), False); continue
        if t == 6: G.net += 1; continue
        if t != 1 or rnd.randrange(100) < LOSS: continue
        G.raw.append(len(b))
        for f, v in p:
            if f != 8: continue
            m = pb(v); mid = dict(m)[1]
            if mid in G.got: continue
            acts = [dict(pb(x)) for g, x in m if g == 2]; G.got[mid] = (song(), acts)
            for x in acts:
                z = ms() - x.get(4, 0)
                if G.song0 is None or z < G.song0 or opt.get('follow'): G.song0 = z  # follow=1: el rival sigue el reloj de cancion del port (si el PC va cargado el audio se retrasa)
            for g, x in m:
                if g != 4: continue
                s = pb(x); e = dict(s); r = [(dict(pb(y)).get(1, b'').decode(), dict(pb(y)).get(2, 0)) for h, y in s if h == 3]
                if e.get(1) == 1: G.finish += 1; log('SYNC fin'); say(1130, {'room': {'id': TOKEN}}, 'a-rival'); continue
                ph = e.get(2, 0); G.syncs[ph] = r; log('SYNC PK fase %d a fin%+d ms' % (ph, song() - phases[ph]['end']), [('propio' if p == SELF else 'rival' if p == RIVAL else '?', s) for p, s in r])
                threading.Timer(.15, globalmsg).start()
def globalmsg():
    mine = {s[3][1]: s[3][2][0] for s in script if s[3] and s[3][0] == 2}; body = []
    for i, ph in enumerate(sorted(G.syncs)): body.append((13, enc([(1, i + 1), (2, 3)] + ([(10, ph)] if ph else []) + [(11, enc([(1, p), (2, s)])) for p, s in ((SELF, dict(G.syncs[ph])[SELF]), (RIVAL, mine[ph]))])))
    out(enc([(2, TOKEN), (4, 5), (5, ms())] + body)); log('GLOBAL', {ph: (dict(G.syncs[ph])[SELF], mine[ph]) for ph in G.syncs})
def player():
    i = 0; prev = None; nxt = 0; quiet = False
    while not G.over:
        time.sleep(.004)
        if not G.started or G.addr is None: continue
        t = song()
        if LEAVE and t > LEAVE and not G.gone: G.gone = True; log('el rival abandona: IN 1050 en t=%d, puntuacion enviada %s' % (t, G.last)); say(1050, {'room': {'id': TOKEN, 'players': [G.players[0]]}}, 'a-rival')
        if G.gone: continue
        if WSDROP and t > WSDROP and G.conns == 1 and G.ws: log('corto el WS en t=%d' % t); w = G.ws; G.ws = None; w.close()
        if time.time() > nxt and not (SILENT and SILENT < t < SILENT + 6000): nxt = time.time() + 1; out(pkt(6, [(14, enc([(2, 60)]))]))
        while i < len(script) and script[i][0] <= t:
            _, mid, acts, sync = script[i]; i += 1; b = (8, battle(mid, acts, sync))
            if acts: G.last = acts[-1].get(7, 0)
            out(pkt(1, ([prev] if prev else []) + [b, (9, 1)])); prev = b
G.last = 0; G.stop = 10 ** 9

# ---- WS ----
def say(t, payload, auid=None):
    w = G.ws
    if w:
        try: w.sendall(frame(json.dumps({'client_id': '0', 'token': TOKEN, 'type': t, 'auid': auid or G.auid, 'player_id': SELF, 'ts': ms(), 'payload': payload, 'server_id': 10}).encode()))
        except OSError: G.ws = None if G.ws is w else G.ws
def begin():
    time.sleep(2); m = copy.deepcopy(base); r = m['payload']['room']; r['id'] = r['utoken'] = TOKEN; e = m['payload']['event_detail']; e['udp_server'] = {'host': '127.0.0.1', 'ip': '127.0.0.1', 'port': 8772}; e['ping_config'].update(ip='127.0.0.1')
    for p, pid, au in zip(r['players'], (SELF, RIVAL), (G.auid, 'a-rival')):
        u = p['user']; u['player_id'] = pid; u['auid'] = au; u['battle_bfs'] = [u['battle_bfs'][0], {'rid': '__DEFAULT_BF__'}, u['bf']]
    G.players = r['players']; G.bpm = r['players'][0]['stage_info']['stage']['bpm']; log('OUT 1040'); say(1040, m['payload'])
def client(c, k):
    h = b''
    while b'\r\n\r\n' not in h: h += c.recv(4096)
    key = re.search(r'Sec-WebSocket-Key: *(\S+)', h.decode('latin1'), re.I).group(1); acc = base64.b64encode(hashlib.sha1((key + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11').encode()).digest()).decode()
    c.sendall(('HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: %s\r\n\r\n' % acc).encode()); G.ws = c; log('conexion WS', k)
    try:
        while True:
            a, b = need(c, 2); n = b & 127
            if n == 126: n = struct.unpack('>H', need(c, 2))[0]
            elif n == 127: n = struct.unpack('>Q', need(c, 8))[0]
            m = need(c, 4); d = bytes(x ^ m[i & 3] for i, x in enumerate(need(c, n))); op = a & 15
            if op == 8: log('el port cierra el WS'); break
            if op == 9: c.sendall(frame(d, 10))
            if op != 1: continue
            j = json.loads(d); t = j['type']; p = j.get('payload') or {}; G.auid = j.get('auid') or G.auid
            if t == 920:
                say(920, {})
                if not G.started and not hasattr(G, 'players'): threading.Thread(target=begin, daemon=True).start(); G.players = []
            elif t == 1041:
                if p.get('loading_progress') == 100 and not G.started:
                    G.players[1]['loading_progress'] = 100; say(1041, {'room': {'players': G.players}}, 'a-rival'); st = ms() + 3000; G.est = st + int(4 * 60000 / G.bpm) + 1016; G.started = True; log('port cargado -> OUT 1042'); say(1042, {'event_detail': {'start_ts': st, 'is_centralized': True}})
            elif t == 1130:
                G.sent1130.append((ms(), j['client_id'], json.dumps(p, sort_keys=True))); G.result = p['result']; log('IN 1130 n.o', len(G.sent1130))
                if len(G.sent1130) >= 3: say(1130, {'room': {'id': TOKEN}})
            elif t == 1132:
                G.sent1132.append((ms(), j['client_id'])); log('IN 1132 n.o', len(G.sent1132))
                if len(G.sent1132) == 3:
                    r = G.result; b = r['battle']; ps = copy.deepcopy(G.players); ps[0]['result'] = r; ps[1]['result'] = {'score': b['rival_score'], 'perfect': b['rival_perfect'], 'great': b['rival_great'], 'good': b['rival_good'], 'miss': b['rival_miss'], 'battle': {'result': 2 - b['result'], 'rival_score': r['score']}}
                    say(1131, {'room': {'id': TOKEN, 'players': ps}, 'event_detail': {}}); log('OUT 1131'); threading.Timer(4, summary).start()
            elif t not in (930, 910, 1150, 1160): log('IN', t, sorted(p))
    except (OSError, ConnectionError) as e: log('fin conexion', k)
def summary():
    if G.over: return
    G.over = True; G.stop = time.time() - T0 + 25; log('==== comprobaciones'); fails = 0
    def check(w, ok, more=''):
        nonlocal fails; fails += not ok; print('ok    ' if ok else 'FALLO ', w, more, flush=True)
    A = [a for mid in sorted(G.got) for a in G.got[mid][1]]; H = [a for a in A if a.get(1) == 1]; notes = {}
    for a in H: notes.setdefault((a.get(3, 0), a.get(2, 0)), []).append(a)
    ids = sorted(G.got); check('llegan todos los mensajes del port', ids == list(range(ids[0], ids[-1] + 1)), '%d mensajes, %d acciones, %d datagramas perdidos a la vuelta' % (len(ids), len(A), G.dropped))
    # DealHitActionToHoldNote: 0 = cabeza, n = checkpoint n-1. El hold del rival solo cierra si llegan 1..n seguidos.
    holds = {(a['ts'], a['key']) for a in chart['actions'] if a['hit_type'] == 1 and a['action_type'] == 2}; ok = bad = 0
    for k in holds & set(notes):
        c = [a.get(5, 0) for a in notes[k] if a.get(6) != 2]
        if c and c == list(range(len(c))) and len(c) > 1: ok += 1
        elif c: bad += 1
    check('holds: cabeza 0 y checkpoints 1..n', bad == 0 and ok > 0, '%d holds bien, %d mal; %d golpes con checkpoint' % (ok, bad, sum(1 for a in H if a.get(5))))
    i = 0; wrong = 0; ch = 0
    for a in A:
        if a.get(8, 0) != i: wrong += 1
        if a.get(1) == 1 and a.get(6, 0) != 2 and not a.get(5) and (a.get(3, 0), a.get(2, 0)) in flags and flags[(a.get(3, 0), a.get(2, 0))]['hit_type'] == 1: i = (i + 1) % 3; ch += 1
    check('RoleIndex: indice anterior en la nota SwitchBF y el nuevo despues', wrong == 0 and ch > 0, '%d cambios, %d acciones con otro indice' % (ch, wrong))
    if not LEAVE:
        inph = lambda ts: next((i for i, p in enumerate(phases) if p['start'] <= ts <= p['end']), -1); tot = {}
        for a in H:
            p = inph(a.get(3, 0)); tot[p] = max(tot.get(p, -9), a.get(11, 0))
        check('PhaseScore -1 fuera de fase', tot.get(-1) == -1); check('SYNC de las 4 fases con el total propio', all(dict(G.syncs.get(p, [])).get(SELF) == tot.get(p) for p in range(4)), str({p: G.syncs.get(p) and G.syncs[p][0][1] for p in range(4)}))
        mine = {s[3][1]: s[3][2][0] for s in script if s[3] and s[3][0] == 2}; pk = [x['result'] for x in G.result['battle'].get('pk_results', [])]; want = [2 if tot[p] > mine[p] else 1 if tot[p] == mine[p] else 0 for p in range(4)]
        check('pk_results del 1130 = decision con los valores del servidor', pk == want, '%s / %s' % (pk, want)); check('puntuacion del rival', G.result['battle']['rival_score'] == G.last, '%s / %s' % (G.result['battle']['rival_score'], G.last))
    else: print('      rival tras abandonar: puntuacion %s (ultima enviada %s), miss %s; propia %s, progreso %s' % (G.result['battle']['rival_score'], G.last, G.result['battle']['rival_miss'], G.result['score'], G.result['progress']))
    late = {}
    for t, x in G.got.values():
        if x and t > 0: k = t // 20000 * 20; late[k] = min(late.get(k, 10 ** 9), t - x[-1].get(4, 0))
    print('      retraso del reloj de cancion del port por tramos (s: ms)', late)
    b = G.result['battle']; print('      rival en el 1130: P/G/g/M %s/%s/%s/%s' % (b['rival_perfect'], b['rival_great'], b['rival_good'], b['rival_miss']))
    gaps = lambda l: [y[0] - x[0] for x, y in zip(l, l[1:])]; g = gaps(G.sent1130) + gaps(G.sent1132)
    check('1130 y 1132 cada segundo hasta la respuesta', len(G.sent1130) == 3 and len(G.sent1132) == 3 and all(950 < x < 1200 for x in g), str(g)); check('mismo client_id y cuerpo en los reenvios', len({x[1:] for x in G.sent1130}) == 1 and len({x[1] for x in G.sent1132}) == 1 and G.sent1130[0][1] != G.sent1132[0][1])
    check('SYNC de fin una vez', G.finish == 1); check('datagramas <= 548', max(G.raw) <= 548, 'maximo %d' % max(G.raw)); print('      toques sueltos %d, golpes %d, NET_INFO %d, KEEP_ALIVE %d' % (len(A) - len(H), len(H), G.net, G.ka)); print('sin fallos' if not fails else '%d FALLOS' % fails, flush=True)
def ping():
    u = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); u.bind(('127.0.0.1', 8771))
    while True:
        try: b, a = u.recvfrom(2048); u.sendto(b, a)
        except OSError: pass
def keep():
    while True: time.sleep(5); say(930, {'server_id': 10})
for f in (rx, player, ping, keep): threading.Thread(target=f, daemon=True).start()
s = socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); s.bind(('127.0.0.1', 8771)); s.listen(8); s.settimeout(1); log('escuchando', opt); end = float(opt.get('seconds', 600))
while time.time() - T0 < end and time.time() - T0 < G.stop:
    try: c, _ = s.accept()
    except socket.timeout: continue
    c.settimeout(None); G.conns += 1; threading.Thread(target=client, args=(c, G.conns), daemon=True).start()
if not G.over and G.result: summary()
elif not G.over: log('la partida no llego al 1130')
