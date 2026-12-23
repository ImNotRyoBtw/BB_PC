"""WS + UDP locales para la rama WS del matchmaking 1v1 (driver: `vsmatch simws <clave>`; Sim/match_v2_ws.json apunta aqui).
Uso: python match_ws_sim.py <ws_1210_x.json> [normal|close|silent] [segundos]
  normal: eco 920, IN 930 a 5 s y el 1210 grabado a 5,5 s (tiempos de los logs)    close: corta la 1a conexion a los 2 s    silent: nunca manda el 1210
Imprime cada mensaje que manda el cliente (solo type y ms). No usa la red externa."""
import base64, hashlib, json, re, socket, struct, sys, threading, time
msg1210 = open(sys.argv[1], encoding='utf-8').read(); mode = sys.argv[2] if len(sys.argv) > 2 else 'normal'; life = float(sys.argv[3]) if len(sys.argv) > 3 else 300
T0 = time.time(); conns = 0
def log(*a): print('%7.0f ms' % ((time.time() - T0) * 1000), *a, flush=True)
def udp():
    u = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); u.bind(('127.0.0.1', 8771))
    while True:
        try: b, a = u.recvfrom(2048); u.sendto(b, a)
        except OSError: pass
def frame(b, op=1):
    n = len(b); return bytes([0x80 | op]) + (bytes([n]) if n < 126 else b'\x7e' + struct.pack('>H', n) if n < 65536 else b'\x7f' + struct.pack('>Q', n)) + b
def need(c, n):
    b = b''
    while len(b) < n:
        d = c.recv(n - len(b))
        if not d: raise ConnectionError('EOF')
        b += d
    return b
def client(c, k):
    h = b''
    while b'\r\n\r\n' not in h: h += c.recv(4096)
    t = h.decode('latin1'); el = re.search(r'match_elapsed=(\d+)', t); log('conexion', k, 'match_elapsed=' + (el.group(1) if el else 'AUSENTE'))
    key = re.search(r'Sec-WebSocket-Key: *(\S+)', t, re.I).group(1); acc = base64.b64encode(hashlib.sha1((key + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11').encode()).digest()).decode()
    c.sendall(('HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: %s\r\n\r\n' % acc).encode()); lock = threading.Lock(); alive = [True]; sent = [0]
    def send(s):
        with lock: c.sendall(frame(s.encode()))
    def script():
        try:
            if mode == 'close' and k == 1: time.sleep(2); log('corto la conexion 1'); alive[0] = False; c.shutdown(socket.SHUT_RDWR); c.close(); return
            time.sleep(5); send('{"type":930,"payload":{"server_id":10},"server_id":10}')
            if mode != 'silent': time.sleep(.5); sent[0] = time.time(); send(json.dumps(json.loads(msg1210))); log('OUT 1210')
        except OSError as e: log('script', e)
    threading.Thread(target=script, daemon=True).start()
    try:
        while True:
            a, b = need(c, 2); n = b & 127
            if n == 126: n = struct.unpack('>H', need(c, 2))[0]
            elif n == 127: n = struct.unpack('>Q', need(c, 8))[0]
            m = need(c, 4); d = bytes(x ^ m[i & 3] for i, x in enumerate(need(c, n))); op = a & 15
            if op == 8: log('cierre del cliente' + (' %d ms despues del 1210' % ((time.time() - sent[0]) * 1000) if sent[0] else ' sin 1210')); break
            if op == 9:
                with lock: c.sendall(frame(d, 10))
            if op != 1: continue
            j = json.loads(d); p = j.get('payload') or {}; log('IN type', j.get('type'), 'match_elapsed=%s udp=%s' % (p.get('match_elapsed'), bool(p.get('udp_info'))) if j.get('type') == 920 else '')
            if j.get('type') == 920: send('{"type":920,"payload":{}}')
    except (OSError, ConnectionError) as e: log('fin conexion', k, e)
threading.Thread(target=udp, daemon=True).start()
s = socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); s.bind(('127.0.0.1', 8771)); s.listen(8); s.settimeout(1); log('escuchando', mode)
while time.time() - T0 < life:
    try: c, _ = s.accept()
    except socket.timeout: continue
    c.settimeout(None); conns += 1; threading.Thread(target=client, args=(c, conns), daemon=True).start()
