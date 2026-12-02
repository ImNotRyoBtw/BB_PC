import re,sys,collections
def varint(b,i):
    r=0;s=0
    while True:
        c=b[i];i+=1;r|=(c&0x7f)<<s;s+=7
        if c<0x80: return r,i
def pb(b):
    i=0;out={}
    try:
        while i<len(b):
            k,i=varint(b,i);f,w=k>>3,k&7
            if w==0: v,i=varint(b,i)
            elif w==2:
                n,i=varint(b,i);v=b[i:i+n];i+=n
            else: return out,False
            out.setdefault(f,[]).append(v)
    except Exception: return out,False
    return out,True
stats=collections.Counter(); ex={}
ms_first={}
for fn in sys.argv[1:]:
  for line in open(fn,encoding="utf-8",errors="replace"):
    m=re.search(r'\[UDP-WIRE-(OUT|IN)\].*? (?:\(len=\d+\) )?HEX ([0-9a-f]+)\s*$',line)
    if not m: continue
    d,h=m.group(1),bytes.fromhex(m.group(2))
    ts=re.search(r'\+(\d+)ms',line); t=int(ts.group(1)) if ts else 0
    if h[:2]==b'\x08\x00' and len(h)==12 or h.startswith(bytes.fromhex('08004eae')):
        stats[(d,'raw-12B-keepalive?')]+=1; ex.setdefault((d,'raw'),line[:200]); continue
    p,ok=pb(h)
    if not ok or 2 not in p: stats[(d,'nonproto')]+=1; ex.setdefault((d,'np'),h[:20].hex()); continue
    typ=p.get(4,[0])[0]
    key=(d,'type=%d'%typ, 'bm' if 8 in p else '', 'par' if 6 in p else '', 'stats' if 7 in p else '')
    stats[key]+=1
    ex.setdefault(key,line[:220])
    if typ==0 or 9 in p: pass
for k,v in sorted(stats.items(),key=lambda x:-x[1]): print(v,k)
print("---examples")
for k,v in ex.items():
    if k[1].startswith('type') or k[1]=='raw': print(k, v[:200])
