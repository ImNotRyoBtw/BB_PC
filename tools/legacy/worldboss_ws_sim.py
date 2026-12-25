"""WS local de World Boss (driver: `wbws ws://127.0.0.1:8772/ws`): reproduce el 1040 y el 1131 grabados alrededor de lo que manda el port. No usa la red externa.
Uso: python worldboss_ws_sim.py [segundos de vida] [corte: s tras el 1042, 0 = nunca] [muere: 1 = no acepta la reconexion]
Imprime cada mensaje del cliente que no sea 910/930."""
import base64, hashlib, json, os, re, socket, struct, sys, threading, time
from match_ws_sim_util import frame, need
S = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'StreamingAssets', 'Recovered606', 'Sim')
load = lambda n: open(os.path.join(S, n), encoding='utf-8').read()
life, cut, die = [float(x) for x in (sys.argv[1:] + ['600', '0', '0'][len(sys.argv) - 1:])]
T0 = time.time(); st = {'v': 0, 'polls': 0, 'n': 0, 'cut': False}
def log(*a): print('%7.0f ms' % ((time.time() - T0) * 1000), *a, flush=True)
now = lambda: int(time.time() * 1000)
def client(c, k):
    h = b''
    while b'\r\n\r\n' not in h: h += c.recv(4096)
    t = h.decode('latin1'); log('conexion', k, re.findall(r'(?:room_id|battle_id)=[^& ]*', t.split('\r\n')[0]))
    key = re.search(r'Sec-WebSocket-Key: *(\S+)', t, re.I).group(1); acc = base64.b64encode(hashlib.sha1((key + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11').encode()).digest()).decode()
    c.sendall(('HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: %s\r\n\r\n' % acc).encode()); lock = threading.Lock()
    def send(o):
        with lock: c.sendall(frame((o if isinstance(o, str) else json.dumps(o, separators=(',', ':'))).encode()))
    room = lambda: {'id': 'wgFJ6KXC', 'battle_id': 1, 'utoken': 'wgFJ6KXC_1', 'version': st['v']}
    def later(s, f): threading.Timer(s, lambda: safe(f)).start()
    def safe(f):
        try: f()
        except OSError as e: log('envio', e)
    def beat():
        i = 0
        while True:
            time.sleep(5); i += 2
            try: send({'type': 930, 'ts': now(), 'payload': {'server_id': i}, 'server_id': i})
            except OSError: return
    threading.Thread(target=beat, daemon=True).start()
    def drop(): st['cut'] = True; log('corto la conexion'); c.setsockopt(socket.SOL_SOCKET, socket.SO_LINGER, struct.pack('hh', 1, 0)); c.close()
    try:
        while True:
            a, b = need(c, 2); n = b & 127
            if n == 126: n = struct.unpack('>H', need(c, 2))[0]
            elif n == 127: n = struct.unpack('>Q', need(c, 8))[0]
            m = need(c, 4); d = bytes(x ^ m[i & 3] for i, x in enumerate(need(c, n))); op = a & 15
            if op == 8: log('cierre del cliente'); break
            if op == 9:
                with lock: c.sendall(frame(d, 10))
            if op != 1: continue
            j = json.loads(d); ty = j.get('type'); p = j.get('payload') or {}; cid = j.get('client_id')
            if ty == 910: send({'type': 910, 'ts': now(), 'client_id': cid}); continue
            if ty == 930: continue
            log('IN', ty, 'token=' + str(j.get('token')), 'ack=' + str(j.get('need_ack')), json.dumps(p)[:260])
            if j.get('need_ack'): send({'type': 1, 'ts': now(), 'client_id': cid, 'payload': {'event_detail': {'request_type': ty}}})
            if ty == 1032: later(6, lambda: (send(load('ws_1040_in_worldboss.json').replace('a00000000000000001', j['auid'])), log('OUT 1040')))
            elif ty == 1034: send({'type': 1034, 'ts': now(), 'payload': {}})
            elif ty == 1041:
                st['v'] += 1; send({'type': 1041, 'ts': now(), 'auid': j['auid'], 'client_id': cid, 'payload': {'event_detail': {'loading_progress': p.get('loading_progress')}, 'room': room()}})
                if p.get('loading_progress') == 100:
                    send({'type': 1042, 'ts': now(), 'payload': {'event_detail': {'start_ts': now() + 3000}, 'room': room()}}); log('OUT 1042')
                    if cut: later(cut, drop)
            elif ty == 1132:
                st['polls'] += 1
                if st['polls'] == 2: send(load('ws_1131_in_worldboss.json').replace('a00000000000000001', j['auid'])); log('OUT 1131')
    except (OSError, ConnectionError) as e: log('fin conexion', k, e)
s = socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); s.bind(('127.0.0.1', 8772)); s.listen(8); s.settimeout(1); log('escuchando')
while time.time() - T0 < life:
    if die and st['cut']: s.close(); log('sin servidor'); time.sleep(max(0, life - time.time() + T0)); break
    try: c, _ = s.accept()
    except socket.timeout: continue
    c.settimeout(None); st['n'] += 1; threading.Thread(target=client, args=(c, st['n']), daemon=True).start()
