# Completa los ee.json de EntryEffects/<nombre> (Resources del APK) con los ParticleSystem/Renderer que AssetStudio no lee (layout de player != template).
# Uso: python ee_fill_particles.py <data.unity3d> <carpeta EntryEffects>
import sys,os,json,hashlib,UnityPy
env=UnityPy.load(sys.argv[1]); root=sys.argv[2]
objs={(o.assets_file.name,o.path_id):o for o in env.objects}
def mat_export(d,pid):
    key='resources.assets:%d'%pid
    if key in d['_mats']: return key
    o=objs[('resources.assets',pid)]; t=o.read_typetree(); sh=objs.get(('resources.assets',t['m_Shader']['m_PathID'])) 
    shader='?'
    for (fn,i),oo in objs.items():
        pass
    try:
        shobj=o.read().m_Shader.read(); shader=shobj.m_ParsedForm.m_Name if getattr(shobj,'m_ParsedForm',None) and shobj.m_ParsedForm.m_Name else shobj.m_Name
    except Exception as e: print('shader?',e)
    props=t['m_SavedProperties']; cols={k:[v['r'],v['g'],v['b'],v['a']] for k,v in props['m_Colors']}; fl={k:v for k,v in props['m_Floats']}
    texs=[]
    for k,v in props['m_TexEnvs']:
        tp=v['m_Texture']['m_PathID']
        if not tp: continue
        to=objs.get(('resources.assets',tp)) or next((x for (fn,i),x in objs.items() if i==tp),None)
        if to is None or to.type.name!='Texture2D': continue
        img=to.read().image; fn='textures/%s.png'%hashlib.sha256(('r%d'%tp).encode()).hexdigest()[:32]; os.makedirs(os.path.join(d['_dir'],'textures'),exist_ok=True); img.save(os.path.join(d['_dir'],fn))
        texs.append({'prop':k,'file':fn,'scale':[v['m_Scale']['x'],v['m_Scale']['y']],'offset':[v['m_Offset']['x'],v['m_Offset']['y']]})
    d['materials'].append({'id':key,'name':t['m_Name'],'shader':shader,'colors':cols,'floats':fl,'textures':texs}); d['_mats'].add(key); return key
def walk(n,d):
    if 'particlePending' in n:
        pid=n.pop('particlePending'); ps=objs[('resources.assets',pid)].read_typetree()
        n['psId']='resources.assets:%d'%pid
        for e in (ps.get('SubModule') or {}).get('subEmitters',[]) or []:
            em=e.get('emitter') or {}
            if em.get('m_FileID')==0 and em.get('m_PathID'): e['emitterId']='resources.assets:%d'%em['m_PathID']
        n['particleSystem']=ps
    if 'particleRendererPending' in n:
        r=objs[('resources.assets',n.pop('particleRendererPending'))].read_typetree(); n['particleRenderer']=r
        n['particleSorting']={'order':r.get('m_SortingOrder',0),'layer':r.get('m_SortingLayerID',0)}
        if r['m_Materials'] and r['m_Materials'][0]['m_PathID']: n['particleMaterial']=mat_export(d,r['m_Materials'][0]['m_PathID'])
    for c in n['children']: walk(c,d)
for name in sorted(os.listdir(root)):
    p=os.path.join(root,name,'ee.json')
    if not os.path.isfile(p): continue
    d=json.load(open(p,encoding='utf8')); d['_mats']={m['id'] for m in d['materials']}; d['_dir']=os.path.join(root,name)
    for k in ('prefab','prefabLeft'):
        if d.get(k): walk(d[k],d)
    del d['_mats'],d['_dir']; d['particlesFilled']=True
    json.dump(d,open(p,'w',encoding='utf8'),separators=(',',':'))
    print(name,'ok',len(d['materials']),'materials')
