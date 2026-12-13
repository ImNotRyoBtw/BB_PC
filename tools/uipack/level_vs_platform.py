# Pack de las plataformas voladoras del PlayRoom VS (level11 de data.unity3d: Roles/BF|Boss/RoleDecorContainer/RoleGodMode/Content/Vehicle).
# Solo lee el original (typetree). Salida = pack RecoveredUiData (pack.json con scenes BF y Boss, Sprites/, anim.json con los Animator de ejector).
# Prerrequisito: level_to_pack.py level11 <tmp> <md5> Roles  y  level_anim.py level11 <tmp> Roles  (dan ids go<pathid> y anim.json completo).
# uso: python -X utf8 -I level_vs_platform.py <tmpDirConLevel2Pack> <outDir> <md5>
import sys, os, json, hashlib, re
sys.path.insert(0, r'C:\Users\elpri\Downloads\BB_PC\analysis\typetree_api\scripts')
from common import *
tmp, outd, md5 = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(os.path.join(outd, 'Sprites'), exist_ok=True)
g = gen('2022.3.62f3')
e = UnityPy.load(R + r'\data\assets\bin\Data\data.unity3d'); e.typetree_generator = g
b = list(e.files.values())[0]; sf = b.files['level11']; O = dict(sf.objects)
def EXT(fid, pid):
    n = sf.externals[fid - 1].name
    for k, v in b.files.items():
        if k.lower() == n.lower() or k.lower() == n.lower() + '.assets': return v.objects.get(pid)
cache = {}
def pd(o):
    if o.path_id not in cache: cache[o.path_id] = o.parse_as_dict()
    return cache[o.path_id]
def res(ptr):
    if not ptr or ptr['m_PathID'] == 0: return None
    return O.get(ptr['m_PathID']) if ptr['m_FileID'] == 0 else EXT(ptr['m_FileID'], ptr['m_PathID'])
assets = {}
def sprite_ref(ptr):
    o = res(ptr)
    if o is None or o.type.name != 'Sprite': return ''
    s = o.read(); sid = 'Sprite:%s_%d' % (re.sub(r'[^A-Za-z0-9_.-]', '_', s.m_Name), o.path_id)
    if sid in assets: return sid
    fn = 'Sprites/%s__%x.png' % (re.sub(r'[^A-Za-z0-9_.-]', '_', s.m_Name), o.path_id & 0xffffffffffffffff)
    p = os.path.join(outd, fn); im = s.image
    rr = s.m_Rect; W, H = int(round(rr.width)), int(round(rr.height))
    if im.size != (W, H):
        from PIL import Image as _I
        off = s.m_RD.textureRectOffset; c = _I.new('RGBA', (W, H), (0, 0, 0, 0)); c.paste(im.convert('RGBA'), (int(round(off.x)), H - int(round(off.y)) - im.size[1])); im = c
    im.save(p); data = open(p, 'rb').read(); r = s.m_Rect
    assets[sid] = dict(id=sid, name=s.m_Name, type='Sprite', path=fn, sha256=hashlib.sha256(data).hexdigest(), resource='file:%s/%s' % (md5, fn), ppu=float(s.m_PixelsToUnits),
                       border=[float(s.m_Border.x), float(s.m_Border.y), float(s.m_Border.z), float(s.m_Border.w)], pivot=[float(s.m_Pivot.x), float(s.m_Pivot.y)], rect=[float(r.x), float(r.y), float(r.width), float(r.height)])
    return sid
base = json.load(open(os.path.join(tmp, 'pack.json')))
anim = json.load(open(os.path.join(tmp, 'anim.json')))
objs = {o['transformId']: o for o in base['scenes'][0]['objects']}
byid = {o['id']: o for o in base['scenes'][0]['objects']}
SKIP = ('JiaSu1', 'boostaura', 'Wheel1', 'Wheel2')  # sin llamadores en VS / sin runtime de particulas / ruedas inactivas sin uso (skateboardObjDict solo en el ctor)
def pid_of(oid): return int(oid[2:])
def renderer_of(oid):
    go = O[pid_of(oid)]
    for c in pd(go)['m_Component']:
        o = O.get(c['component']['m_PathID'])
        if o is not None and o.type.name == 'SpriteRenderer':
            d = pd(o); col = d['m_Color']
            return dict(sprite=sprite_ref(d['m_Sprite']), color=[col['r'], col['g'], col['b'], col['a']], flipX=bool(d['m_FlipX']), flipY=bool(d['m_FlipY']), enabled=bool(d['m_Enabled']), sortingOrder=int(d['m_SortingOrder']), drawMode=int(d['m_DrawMode']), size=[d['m_Size']['x'], d['m_Size']['y']])
    return None
def mb_of(oid):
    go = O[pid_of(oid)]
    for c in pd(go)['m_Component']:
        o = O.get(c['component']['m_PathID'])
        if o is not None and o.type.name == 'MonoBehaviour':
            try:
                import struct
                fid, pid = struct.unpack_from('<iq', o.get_raw_data(), 16); x = EXT(fid, pid) if fid else O.get(pid)
                if x.read().m_ClassName != 'RoleDecorMirrorPresenter': continue
            except Exception: continue
            d = pd(o); sd = d['skateboardDict']
            keys = sd['m_keys']; vals = sd['m_values']
            return [dict(rank=int(k), sprite=sprite_ref(v['bodySprite'])) for k, v in zip(keys, vals)]
    return None
scenes = []; keep = set(); owners = set()
for side in ('Boss', 'BF'):
    # Vehicle del lado: el pack base tiene dos "Vehicle" (go335 = Boss, scale x negativa; go334 = BF)
    veh = [o for o in base['scenes'][0]['objects'] if o['name'] == 'Vehicle']
    v = [o for o in veh if (o['scale'][0] < 0) == (side == 'Boss')][0]
    out = []
    def walk(o, parent):
        if o['name'] in SKIP: return
        n = dict(id=o['id'], name=o['name'], transformId=o['transformId'], parent=parent, children=[], active=o['active'], position=o['position'], rotation=o['rotation'], scale=o['scale'], scripts=o.get('scripts', []))
        r = renderer_of(o['id']) if 'SpriteRenderer' in o.get('scripts', []) else None
        if r is not None: n['renderer'] = r
        if o['name'] == 'Vehicle':
            dd = mb_of(o['id'])  # skateboardDict: claves (Ranks) y bodySprite en el mismo orden (formato mbSprites de UiPackWorker)
            n['mbSprites'] = [dict(component='.RoleDecorMirrorPresenter', field='skateboardDict.m_keys', sprites=[str(x['rank']) for x in dd], ids=[]),
                              dict(component='.RoleDecorMirrorPresenter', field='skateboardDict.m_values.bodySprite', sprites=[assets[x['sprite']]['name'] for x in dd], ids=[x['sprite'] for x in dd])]
        out.append(n); keep.add(o['id'])
        for c in o['children']:
            ch = objs[c]
            if ch['name'] in SKIP: continue
            n['children'].append(c); walk(ch, o['transformId'])
    # Content (Animator RoleDecor: bob y 0 -> 0,3 -> 0 en 2 s; habilitado por SetAnimator(true) cuando hay plataforma) es el padre del Role y del Vehicle: se conserva como raiz
    cid = 'go211' if side == 'Boss' else 'go212'; c = byid[cid]
    cn = dict(id=c['id'], name='Content', transformId=c['transformId'], parent='', children=[v['transformId']], active=True, position=c['position'], rotation=c['rotation'], scale=c['scale'], scripts=[])
    out.append(cn); keep.add(cid)
    walk(v, c['transformId'])
    scenes.append(dict(name=side, objects=out))
# anim.json: solo animators cuyo owner esta en keep; clips por (name, owner)
an = [a for a in anim['animators'] if a['owner'] in keep]
cl = [c for c in anim['clips'] if c.get('owner') in keep]
# los sprites de los clips deben existir como assets del pack (ids de level_to_pack): copiarlos
for c in cl:
    for s in c.get('sprites', []):
        for sid in s['s']:
            if sid not in assets:
                a = [x for x in base['assets'] if x['id'] == sid][0]
                fn = a['path']; src = os.path.join(tmp, fn); dst = os.path.join(outd, fn)
                open(dst, 'wb').write(open(src, 'rb').read()); a = dict(a); a['resource'] = 'file:%s/%s' % (md5, fn); assets[sid] = a
json.dump(dict(sourceVersion='6.0.6', scenes=scenes, assets=list(assets.values())), open(os.path.join(outd, 'pack.json'), 'w', encoding='utf8'), separators=(',', ':'))
json.dump(dict(clips=cl, animators=an, bgs=[]), open(os.path.join(outd, 'anim.json'), 'w', encoding='utf8'), separators=(',', ':'))
open(os.path.join(outd, 'pad.v5'), 'w').write('1')
print('OK objs', sum(len(s['objects']) for s in scenes), 'assets', len(assets), 'animators', len(an), 'clips', len(cl))
