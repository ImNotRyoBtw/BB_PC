# Anade particles.json + ptextures/ a un pack de level_to_pack.py (los ParticleSystem de una escena de data.unity3d), mismo formato que UiPackWorker.PartComponent.
# uso: python -I level_particles.py <levelN> <packDir> [Escena=archivo ...]   (packs mezcla, p.ej. b055f18a: Canvas=level18 PlayerResultCell=sharedassets18.assets: clave "Escena/goN" porque los ids se repiten entre escenas)
#      (los nodos son los "go<pathid>" del pack.json con script ParticleSystem)
import sys, os, json, re
sys.path.insert(0, r'C:\Users\elpri\Downloads\BB_PC\analysis\typetree_api\scripts')
from common import *
lvl, outd = sys.argv[1], sys.argv[2]; smap = dict(a.split('=', 1) for a in sys.argv[3:])
g = gen('2022.3.62f3'); e = UnityPy.load(R + r'\data\assets\bin\Data\data.unity3d'); e.typetree_generator = g
b = list(e.files.values())[0]; sf = b.files[lvl]
def EXT(f, fid, pid):
    n = f.externals[fid - 1].name
    for k, v in b.files.items():
        if k.lower() == n.lower() or k.lower() == n.lower() + '.assets' or k.lower().endswith('/' + n.lower()): return v.objects.get(pid)
    return None
def res(ptr, f=None):
    f = f or sf  # f = SerializedFile dueno del PPtr (fileID 0 = ese archivo; los materiales viven en sharedassets*)
    if not ptr or ptr['m_PathID'] == 0: return None
    return f.objects.get(ptr['m_PathID']) if ptr['m_FileID'] == 0 else EXT(f, ptr['m_FileID'], ptr['m_PathID'])
pack = json.load(open(os.path.join(outd, 'pack.json'), encoding='utf8'))
mats = {}; texf = {}
def ptex(o):
    if o.path_id in texf: return texf[o.path_id]
    t = o.read(); f = 'ptextures/%s__%x.png' % (re.sub(r'[^A-Za-z0-9_.-]', '_', t.m_Name), o.path_id)
    os.makedirs(os.path.join(outd, 'ptextures'), exist_ok=True); t.image.save(os.path.join(outd, f)); texf[o.path_id] = f; return f
def rgba(c): return [c['r'], c['g'], c['b'], c['a']]
def pmat(ptr):
    o = res(ptr)
    if o is None or o.type.name != 'Material': return None
    mid = '%s:%d' % (lvl, o.path_id) if ptr['m_FileID'] == 0 else 'ext%d:%d' % (ptr['m_FileID'], o.path_id)
    if mid in mats: return mid
    m = o.parse_as_dict(); shader = '?'; mf = o.assets_file; so = res(m['m_Shader'], mf)
    if so is not None and so.type.name == 'Shader':
        try:
            s = so.read(); pf = getattr(s, 'm_ParsedForm', None); shader = (pf.m_Name if pf is not None and pf.m_Name else s.m_Name) or '?'
        except Exception as ex: print('shader', ex)
    sp = m['m_SavedProperties']; texs = []
    for k, v in sp['m_TexEnvs']:
        to = res(v['m_Texture'], mf)
        if to is None or to.type.name != 'Texture2D': continue
        texs.append(dict(prop=k, file=ptex(to), scale=[v['m_Scale']['x'], v['m_Scale']['y']], offset=[v['m_Offset']['x'], v['m_Offset']['y']]))
    mats[mid] = dict(id=mid, name=m['m_Name'], shader=shader, shaderPid=m['m_Shader']['m_PathID'], colors={k: rgba(v) for k, v in sp['m_Colors']}, floats={k: v for k, v in sp['m_Floats']}, textures=texs)
    return mid
nodes = {}
for sc in pack['scenes']:
    if smap and sc['name'] not in smap: continue
    lvl = smap.get(sc['name'], lvl); sf = b.files[lvl]  # lvl = archivo del que salen los GameObjects de esta escena (tambien prefija psId/materiales)
    ids = [int(i['id'][2:]) for i in sc['objects'] if 'ParticleSystem' in i.get('scripts', [])]
    for pid in ids:
        go = sf.objects[pid]; gd = go.parse_as_dict(); n = {'name': gd['m_Name']}
        for c in gd['m_Component']:
            co = res(c['component'])
            if co is None: continue
            if co.type.name == 'ParticleSystem':
                ps = co.parse_as_dict(); n['particleSystem'] = ps; n['psId'] = '%s:%d' % (lvl, co.path_id)
                for ev in (ps.get('SubModule') or {}).get('subEmitters', []) or []:
                    em = ev['emitter']
                    if em['m_FileID'] == 0 and em['m_PathID'] != 0: ev['emitterId'] = '%s:%d' % (lvl, em['m_PathID'])
            elif co.type.name == 'ParticleSystemRenderer':
                d = co.parse_as_dict(); mm = d['m_Mesh']; mm['pid'] = mm['m_PathID']
                n['particleRenderer'] = d; ms = d['m_Materials']
                n['particleMaterial'] = pmat(ms[0]) if ms else None; n['particleTrailMaterial'] = pmat(ms[1]) if len(ms) > 1 else None
                n['particleSorting'] = {'order': d['m_SortingOrder'], 'layer': d['m_SortingLayerID']}
        nodes[('%s/go%d' % (sc['name'], pid)) if smap else 'go%d' % pid] = n
json.dump(dict(version=1, nodes=nodes, materials=list(mats.values())), open(os.path.join(outd, 'particles.json'), 'w', encoding='utf8'), separators=(',', ':'), default=str)
open(os.path.join(outd, 'particles.v1'), 'w').write('1'); open(os.path.join(outd, 'ptex.v1'), 'w').write('1')
print('nodes', len(nodes), 'mats', len(mats), 'tex', len(texf), {m['shader'] for m in mats.values()})
