"""Protobuf y tramas WS minimas para vs_human_sim.py."""
import struct
def frame(b, op=1):
    n = len(b); return bytes([0x80 | op]) + (bytes([n]) if n < 126 else b'\x7e' + struct.pack('>H', n) if n < 65536 else b'\x7f' + struct.pack('>Q', n)) + b
def need(c, n):
    b = b''
    while len(b) < n:
        d = c.recv(n - len(b))
        if not d: raise ConnectionError('EOF')
        b += d
    return b
def vi(b, i):
    r = s = 0
    while True:
        c = b[i]; i += 1; r |= (c & 127) << s; s += 7
        if c < 128: return (r - (1 << 64) if r >> 63 else r), i
def pb(b):
    i = 0; o = []
    while i < len(b):
        k, i = vi(b, i); w = k & 7
        if w == 0: v, i = vi(b, i)
        elif w == 2:
            n, i = vi(b, i); v = b[i:i + n]; i += n
            if len(v) != n: raise ValueError
        else: raise ValueError
        o.append((k >> 3, v))
    return o
def ev(v):
    v &= (1 << 64) - 1; o = bytearray()
    while v > 127: o.append(v & 127 | 128); v >>= 7
    return bytes(o + bytes([v]))
def enc(fields):
    o = b''
    for f, v in fields:
        if isinstance(v, str): v = v.encode()
        o += ev(f << 3 | 2) + ev(len(v)) + v if isinstance(v, bytes) else ev(f << 3) + ev(v)
    return o
