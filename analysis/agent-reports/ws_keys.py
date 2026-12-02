import json,re,sys
def keys(o,d=0,p=""):
    out=[]
    if isinstance(o,dict):
        for k,v in o.items():
            t=type(v).__name__
            sv=""
            if not isinstance(v,(dict,list)): sv="="+str(v)[:40]
            out.append(f"{p}{k}:{t}{sv}")
            if d<3 and isinstance(v,(dict,list)) and k not in ("stage_content","stage_data"):
                out+=keys(v,d+1,p+"  ")
    elif isinstance(o,list) and o:
        out.append(f"{p}[{len(o)}] first:{type(o[0]).__name__}")
        if isinstance(o[0],(dict,list)) and d<3: out+=keys(o[0],d+1,p+"  ")
    return out
seen=set()
for fn in sys.argv[1:]:
    for ln,line in enumerate(open(fn,encoding="utf-8",errors="replace"),1):
        m=re.search(r'\[(WS-OUT|WS-IN)\].*?(\{"(client_id|token).*)',line)
        if not m: continue
        s=m.group(2)
        try: o=json.loads(s)
        except Exception: continue
        t=o.get("type")
        key=(m.group(1),t)
        if key in seen: continue
        seen.add(key)
        print(f"== {fn.split(chr(92))[-1]}:{ln} {m.group(1)} type={t} top={list(o.keys())}")
        if t in (1036,1040,1041,1042,1130,1131,1210,1120,1070,1060,1050,1220,1221,1111,1133,1132,910,930) or m.group(1)=="WS-OUT":
            for l in keys(o.get("payload",{}))[:45]: print("   ",l)
