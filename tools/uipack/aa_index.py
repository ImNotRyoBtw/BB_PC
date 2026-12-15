# Genera StreamingAssets/Recovered606/Addressables/index.json desde assets/aa/catalog.json del APK 6.0.6 (catalogo LOCAL: el juego original no tiene catalogo remoto).
# Uso: python aa_index.py <catalog.json> <out index.json>
import json,base64,struct,sys,re
c=json.load(open(sys.argv[1],encoding='utf8'))
kd=base64.b64decode(c['m_KeyDataString']);bd=base64.b64decode(c['m_BucketDataString']);ed=base64.b64decode(c['m_EntryDataString'])
ids=c['m_InternalIds'];prov=[p.split('.')[-1] for p in c['m_ProviderIds']]
n=struct.unpack_from('<i',bd,0)[0];off=4;keys=[];buckets=[]
for i in range(n):
    ko,cnt=struct.unpack_from('<ii',bd,off);off+=8
    ents=list(struct.unpack_from('<%di'%cnt,bd,off));off+=4*cnt
    t=kd[ko]
    if t in(0,1): l=struct.unpack_from('<i',kd,ko+1)[0];k=kd[ko+5:ko+5+l].decode('ascii' if t==0 else 'utf-16le')
    else: k=None
    keys.append(k);buckets.append(ents)
E=[struct.unpack_from('<7i',ed,4+28*i) for i in range(struct.unpack_from('<i',ed,0)[0])]
def rel(s): return s.replace('{UnityEngine.AddressableAssets.Addressables.RuntimePath}/','')
def bundles(e):
    d=E[e][2]
    return [] if d<0 else [rel(ids[E[x][0]]).split('/')[-1] for x in buckets[d]]
out=[]
for e,a in enumerate(E):
    if prov[a[1]]!='BundledAssetProvider': continue
    path=rel(ids[a[0]]);bl=bundles(e)
    if not bl: continue
    name=path.split('/')[-1]
    m=re.search(r'([0-9a-f]{32})\.bundle',bl[0])
    out.append({'key':path,'name':name.rsplit('.',1)[0],'bundle':bl[0],'hash':m.group(1) if m else '','deps':bl[1:]})
json.dump({'version':'6.0.6','assets':out},open(sys.argv[2],'w'),separators=(',',':'))
print(len(out),'assets')
