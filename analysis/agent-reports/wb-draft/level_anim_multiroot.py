# Escribe anim.json (mismo formato que UiPackWorker/RecoveredUiClipPlayer) para los Animator de una escena (level) de data.unity3d.
# uso: python -X utf8 -I level_anim.py <levelN> <outDir> <rootName>   (hay que haber corrido level_to_pack.py antes: los owner son 'go<pathid>')
# Port a Python de UiPackWorker.ClipJson/ExportAnimator + AssetStudio StreamedClip.ReadData (Streamed = Hermite, Dense = lineal, Constant = 1 key).
import sys, os, json, struct, math
sys.path.insert(0, r'C:\Users\elpri\Downloads\BB_PC\analysis\typetree_api\scripts')
from common import *
lvl, outd, root = sys.argv[1], sys.argv[2], sys.argv[3]
g = gen('2022.3.62f3')
e = UnityPy.load(R + r'\data\assets\bin\Data\data.unity3d'); e.typetree_generator = g
b = list(e.files.values())[0]; sf = b.files[lvl]; O = dict(sf.objects)
def EXT(fid, pid):
    n = sf.externals[fid - 1].name
    for k, v in b.files.items():
        if k.lower() == n.lower() or k.lower() == n.lower() + '.assets': return v.objects.get(pid)
def res(ptr, home=None):
    if ptr['m_PathID'] == 0: return None
    if ptr['m_FileID'] == 0: return (home.assets_file.objects if home is not None else O).get(ptr['m_PathID'])
    if home is not None:
        n = home.assets_file.externals[ptr['m_FileID'] - 1].name
        for k, v in b.files.items():
            if k.lower() == n.lower() or k.lower() == n.lower() + '.assets': return v.objects.get(ptr['m_PathID'])
    return EXT(ptr['m_FileID'], ptr['m_PathID'])
def crc(s):
    c = 0xffffffff
    for ch in s.encode('utf8'):
        c ^= ch
        for _ in range(8): c = (c >> 1) ^ (0xedb88320 if c & 1 else 0)
    return c ^ 0xffffffff
NAMED = ["m_Color.r","m_Color.g","m_Color.b","m_Color.a","m_Enabled","m_FillAmount","m_Alpha","m_IsActive","m_AnchoredPosition.x","m_AnchoredPosition.y","m_SizeDelta.x","m_SizeDelta.y","m_Pivot.x","m_Pivot.y","m_FlipX","m_FlipY"]
NAMEDH = {crc(n): n for n in NAMED}
def props(t, a, ptr):
    if ptr: return ['m_Sprite']
    if t in (4, 224) and a in (1, 3, 4): s = {1: 'm_LocalPosition', 3: 'm_LocalScale', 4: 'localEulerAnglesRaw'}[a]; return [s + '.x', s + '.y', s + '.z']
    if t in (4, 224) and a == 2: return ['m_LocalRotation.' + c for c in 'xyzw']
    return [NAMEDH[a]] if a in NAMEDH else None
pd_cache = {}
def pd(o):
    k = (o.assets_file.name, o.path_id)
    if k not in pd_cache: pd_cache[k] = o.parse_as_dict()
    return pd_cache[k]
def paths_of(go):
    r = {crc(''): ''}
    def visit(tr, p):
        for c in pd(tr)['m_Children']:
            ct = O[c['m_PathID']]; cg = O[pd(ct)['m_GameObject']['m_PathID']]; n = pd(cg)['m_Name']; pp = n if not p else p + '/' + n; r[crc(pp)] = pp; visit(ct, pp)
    for c in pd(go)['m_Component']:
        co = res(c['component'])
        if co.type.name in ('Transform', 'RectTransform'): visit(co, ''); break
    return r
def streamed(data):
    buf = struct.pack('<%dI' % len(data), *data); pos = 0; frames = []
    while pos < len(buf):
        t, n = struct.unpack_from('<fi', buf, pos); pos += 8; keys = []
        for _ in range(n):
            idx = struct.unpack_from('<i', buf, pos)[0]; co = struct.unpack_from('<4f', buf, pos + 4); pos += 20
            keys.append(dict(index=idx, coeff=co, outSlope=co[2], value=co[3], inSlope=0.0))
        frames.append(dict(time=t, keys=keys))
    def nextin(k, dx, rhs):
        c = k['coeff']
        if c[0] == 0 and c[1] == 0 and c[2] == 0: return math.inf
        dx = max(dx, 0.0001); dy = rhs['value'] - k['value']; length = 1.0 / (dx * dx); d1 = k['outSlope'] * dx; d2 = dy + dy + dy - d1 - d1 - c[1] / length
        return d2 / dx
    for fi in range(2, len(frames) - 1):
        fr = frames[fi]
        for k in fr['keys']:
            for i in range(fi - 1, -1, -1):
                pk = next((x for x in frames[i]['keys'] if x['index'] == k['index']), None)
                if pk is not None: k['inSlope'] = nextin(pk, fr['time'] - frames[i]['time'], k); break
    return frames
def clip_json(co, paths, warns):
    c = pd(co); mc = c['m_MuscleClip']; cl = mc['m_Clip']; cl = cl.get('data', cl); bind = c['m_ClipBindingConstant']
    frames = streamed(cl['m_StreamedClip']['data']); scount = cl['m_StreamedClip']['curveCount'] + cl['m_StreamedClip'].get('discreteCurveCount', 0)
    dc = cl['m_DenseClip']; dense = dc['m_CurveCount']; nf = dc['m_FrameCount']; rate = dc['m_SampleRate']; begin = dc['m_BeginTime']; samples = dc['m_SampleArray']
    const = cl['m_ConstantClip']['data']; tracks = []; sprites = []; cursor = 0
    pptrs = bind['pptrCurveMapping']
    for bd in bind['genericBindings']:
        ph = bd['path']; ptr = bd['isPPtrCurve'] != 0; t = bd['typeID']; a = bd['attribute']
        pr = props(t, a, ptr)
        if pr is None: warns.append('clip %s binding sin mapa type=%d attr=%d' % (c['m_Name'], t, a)); cursor += 1; continue
        if ph not in paths: cursor += len(pr); continue
        path = paths[ph]
        for prop in pr:
            keys = []; linear = False; cur = cursor
            if cursor < scount:
                for fr in frames:
                    tm = fr['time']
                    if math.isinf(tm) or abs(tm) > 1e20: continue
                    for k in fr['keys']:
                        if k['index'] != cur: continue
                        if ptr:
                            sp = res(pptrs[int(k['value'])], co); keys.append((max(0, tm), sp))
                        else:
                            iv, ov = k['inSlope'], k['outSlope']; step = math.isinf(iv) or math.isinf(ov); keys.append((max(0, tm), k['value'], 0.0 if step else iv, 0.0 if step else ov, 1 if step else 0))
            elif cursor < scount + dense:
                if ptr: warns.append('sprite denso ignorado'); cursor += 1; continue
                linear = True; ci = cursor - scount
                for f in range(nf): keys.append((begin + f / rate, samples[f * dense + ci], 0.0, 0.0, 0))
            else:
                v = const[cursor - scount - dense]
                if ptr: sp = res(pptrs[int(v)], co); keys.append((0, sp))
                else: keys.append((0, v, 0.0, 0.0, 0))
            if ptr:
                tl = []; sl = []
                for k in keys: tl.append(k[0]); sl.append(sprite_id(k[1]))
                sprites.append(dict(path=path, type=t, t=tl, s=sl))
            else:
                tracks.append(dict(path=path, type=t, prop=prop, linear=linear, t=[k[0] for k in keys], v=[k[1] for k in keys], i=[k[2] for k in keys], o=[k[3] for k in keys], step=[k[4] for k in keys]))
            cursor += 1
    return dict(name=c['m_Name'], rate=c['m_SampleRate'], start=mc['m_StartTime'], duration=mc['m_StopTime'], loop=bool(mc['m_LoopTime']), tracks=tracks, sprites=sprites, events=len(c.get('m_Events', [])))
import re, hashlib
pack = json.load(open(os.path.join(outd, 'pack.json'), encoding='utf8')); md5 = json.load(open(os.path.join(outd, 'result.json')))['md5']
have = {a['id']: a for a in pack['assets']}
def sprite_id(o):
    if o is None or o.type.name != 'Sprite': return ''
    sp = o.read(); sid = 'Sprite:%s_%d' % (re.sub(r'[^A-Za-z0-9_.-]', '_', sp.m_Name), o.path_id)
    if sid in have: return sid
    fn = 'Sprites/%s__%x.png' % (re.sub(r'[^A-Za-z0-9_.-]', '_', sp.m_Name), o.path_id & 0xffffffffffffffff); fp = os.path.join(outd, fn); sp.image.save(fp)
    data = open(fp, 'rb').read(); r = sp.m_Rect
    a = dict(id=sid, name=sp.m_Name, type='Sprite', path=fn, sha256=hashlib.sha256(data).hexdigest(), resource='file:%s/%s' % (md5, fn), ppu=float(sp.m_PixelsToUnits),
             border=[float(sp.m_Border.x), float(sp.m_Border.y), float(sp.m_Border.z), float(sp.m_Border.w)], pivot=[float(sp.m_Pivot.x), float(sp.m_Pivot.y)], rect=[float(r.x), float(r.y), float(r.width), float(r.height)])
    have[sid] = a; pack['assets'].append(a); return sid
clips = []; animators = []; warns = []; done = set()
rootgos = [[o for o in O.values() if o.type.name == 'GameObject' and pd(o)['m_Name'] == r][0] for r in root.split(',')]
def walk(go):
    gd = pd(go); comps = [res(c['component']) for c in gd['m_Component']]
    for co in comps:
        if co is not None and co.type.name == 'Animator':
            try: export(go, co)
            except Exception as ex:
                import traceback; warns.append('animator %s: %s' % (gd['m_Name'], traceback.format_exc()[-300:]))
    tr = [c for c in comps if c.type.name in ('Transform', 'RectTransform')][0]
    for k in pd(tr)['m_Children']: walk(O[pd(O[k['m_PathID']])['m_GameObject']['m_PathID']])
def export(go, an):
    d = pd(an); ctl = res(d['m_Controller'])
    if ctl is None: return
    cd = pd(ctl); oid = 'go%d' % go.path_id; paths = paths_of(go)
    tos = {p[0]: p[1] for p in cd['m_TOS']}; m = cd['m_Controller']['m_StateMachineArray'][0]; m = m.get('data', m); states = []
    for w in m['m_StateConstantArray']:
        st = w.get('data', w); clipname = ''; bt = st['m_BlendTreeConstantArray']
        if bt:
            nodes = bt[0].get('data', bt[0])['m_NodeArray']; cid = nodes[0].get('data', nodes[0])['m_ClipID']
            co = res(cd['m_AnimationClips'][cid], ctl)
            if co is not None:
                clipname = pd(co)['m_Name']
                if (oid, clipname) not in done: done.add((oid, clipname)); cj = clip_json(co, paths, warns); cj['owner'] = oid; clips.append(cj)
        trs = []
        for tw in st['m_TransitionConstantArray']:
            tr = tw.get('data', tw); trs.append(dict(dest=tr['m_DestinationState'], exitTime=tr['m_ExitTime'], hasExitTime=bool(tr['m_HasExitTime']), conditions=len(tr['m_ConditionConstantArray']), duration=tr['m_TransitionDuration']))
        states.append(dict(name=tos.get(st['m_NameID'], ''), clip=clipname, speed=st['m_Speed'], transitions=trs))
    animators.append(dict(owner=oid, name=pd(go)['m_Name'], controller=cd['m_Name'], defaultState=m['m_DefaultState'], states=states))
[walk(r) for r in rootgos]
json.dump(dict(clips=clips, animators=animators, bgs=[]), open(os.path.join(outd, 'anim.json'), 'w', encoding='utf8'), separators=(',', ':'))
json.dump(pack, open(os.path.join(outd, 'pack.json'), 'w', encoding='utf8'), separators=(',', ':'))
print('anim.json clips', len(clips), 'animators', len(animators))
for w in warns[:40]: print('WARN', w.replace(chr(10), ' | ')[-260:])
