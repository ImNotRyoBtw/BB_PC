# Convierte raices de una escena (level) de data.unity3d a un pack RecoveredUiData (pack.json + Sprites/*.png), mismo formato que UiPackWorker.
# Las escenas del player no traen typetree de MonoBehaviour: se usa TypeTreeGenerator (analysis\typetree_api).
# uso: python -I level_to_pack.py <levelN> <outDir> <md5> <rootName> [rootName ...]
import sys, os, json, hashlib, re
sys.path.insert(0, r'C:\Users\elpri\Downloads\BB_PC\analysis\typetree_api\scripts')
from common import *
lvl, outd, md5 = sys.argv[1], sys.argv[2], sys.argv[3]; roots = sys.argv[4:]
os.makedirs(os.path.join(outd, 'Sprites'), exist_ok=True)
g = gen('2022.3.62f3')
e = UnityPy.load(R + r'\data\assets\bin\Data\data.unity3d'); e.typetree_generator = g
b = list(e.files.values())[0]; sf = b.files[lvl]; O = dict(sf.objects)
FONTS = {'chatlong-zrro3': 'Recovered606/Fonts/resources.assets_912', 'FORTE': 'Recovered606/Fonts/resources.assets_913', 'CLASH FONT_CN_REGULAR FINAL': 'Recovered606/Fonts/resources.assets_914', 'BAUHS93': 'Recovered606/Fonts/sharedassets1.assets_9', '28 DAYS LATER': 'Recovered606/Fonts/sharedassets2.assets_146', 'ARLRDBD': 'Recovered606/Fonts/sharedassets3.assets_407'}
def EXT(fid, pid):
    n = sf.externals[fid - 1].name
    for k, v in b.files.items():
        if k.lower() == n.lower() or k.lower() == n.lower() + '.assets': return v.objects.get(pid)
    return None
cache = {}
def pd(o):
    if o.path_id not in cache: cache[o.path_id] = o.parse_as_dict()
    return cache[o.path_id]
def res(ptr):
    if not ptr or ptr['m_PathID'] == 0: return None
    return O.get(ptr['m_PathID']) if ptr['m_FileID'] == 0 else EXT(ptr['m_FileID'], ptr['m_PathID'])
def cname(o):
    if o.type.name != 'MonoBehaviour': return o.type.name
    import struct  # m_Script va en el offset 16 de los datos crudos (leer el typetree completo de scripts del juego puede dar segfault)
    fid, pid = struct.unpack_from('<iq', o.get_raw_data(), 16)
    x = EXT(fid, pid) if fid else O.get(pid); return x.read().m_ClassName
UICLS = ('Image','Text','Button','UIShadow','LocalizedText','HorizontalLayoutGroup','VerticalLayoutGroup','GridLayoutGroup','Mask','ContentSizeFitter','LayoutElement','ScrollRect','CanvasScaler','GraphicRaycaster','Slider','RawImage')
assets = {}; warns = []
def xy(v, k='xy'): return [float(v[c]) for c in ('x', 'y', 'z', 'w')[:len(k)]] if k != 'rgba' else [float(v[c]) for c in 'rgba']
def sprite_ref(ptr):
    o = res(ptr)
    if o is None or o.type.name != 'Sprite': return ''
    s = o.read(); sid = 'Sprite:%s_%d' % (re.sub(r'[^A-Za-z0-9_.-]', '_', s.m_Name), o.path_id)
    if sid in assets: return sid
    fn = 'Sprites/%s__%x.png' % (re.sub(r'[^A-Za-z0-9_.-]', '_', s.m_Name), o.path_id & 0xffffffffffffffff)
    p = os.path.join(outd, fn); im = s.image
    rr = s.m_Rect; W, H = int(round(rr.width)), int(round(rr.height))
    if im.size != (W, H):  # sprite empaquetado/recortado: restaurar el padding (textureRectOffset) como hace Image.GetDrawingDimensions
        from PIL import Image as _I
        off = s.m_RD.textureRectOffset; c = _I.new('RGBA', (W, H), (0, 0, 0, 0)); c.paste(im.convert('RGBA'), (int(round(off.x)), H - int(round(off.y)) - im.size[1])); im = c
    im.save(p)
    data = open(p, 'rb').read(); r = s.m_Rect
    assets[sid] = dict(id=sid, name=s.m_Name, type='Sprite', path=fn, sha256=hashlib.sha256(data).hexdigest(), resource='file:%s/%s' % (md5, fn), ppu=float(s.m_PixelsToUnits),
                       border=[float(s.m_Border.x), float(s.m_Border.y), float(s.m_Border.z), float(s.m_Border.w)], pivot=[float(s.m_Pivot.x), float(s.m_Pivot.y)], rect=[float(r.x), float(r.y), float(r.width), float(r.height)])
    return sid
def font_ref(ptr):
    o = res(ptr)
    if o is None:
        # Fuente integrada de Unity (unity default resources, Arial pathID 10102): RecoveredUiBuilder.Asset la resuelve; '' dejaba el Text sin fuente (invisible).
        return 'unity default resources:10102' if ptr['m_FileID'] != 0 and ptr['m_PathID'] == 10102 else ''
    n = o.read().m_Name
    if n not in FONTS: warns.append('font ' + n); return ''
    fid = 'Font:' + re.sub(r'[^A-Za-z0-9_.-]', '_', n); assets.setdefault(fid, dict(id=fid, name=n, type='Font', resource=FONTS[n])); return fid
def tref(ptr):
    o = res(ptr); return 't%d' % o.path_id if o is not None else ''
def fl(v): return bool(v)
def col(c): return xy(c, 'rgba') if c else [1, 1, 1, 1]
def convert(go_o, parent_tid, lst):
    gd = pd(go_o); comps = [res(c['component']) for c in gd['m_Component']]; comps = [c for c in comps if c is not None]
    tr = [c for c in comps if c.type.name in ('Transform', 'RectTransform')][0]; td = pd(tr); rect = tr.type.name == 'RectTransform'
    it = dict(id='go%d' % go_o.path_id, name=gd['m_Name'], active=fl(gd['m_IsActive']), transformId='t%d' % tr.path_id, parent=parent_tid)
    kids = [res(c) for c in td['m_Children']]; it['children'] = ['t%d' % k.path_id for k in kids]
    it['position'] = xy(td['m_LocalPosition'], 'xyz'); it['rotation'] = xy(td['m_LocalRotation'], 'xyzw'); it['scale'] = xy(td['m_LocalScale'], 'xyz')
    it['rect'] = (xy(td['m_AnchorMin']) + xy(td['m_AnchorMax']) + xy(td['m_AnchoredPosition']) + xy(td['m_SizeDelta']) + xy(td['m_Pivot'])) if rect else []
    it.update(canvas=False, button=False, mask=False, maskGraphic=False, sourceHash='')
    scripts = []; shadows = []; loc = None; text = None
    for c in comps:
        t = c.type.name
        if t in ('Transform', 'RectTransform', 'CanvasRenderer', 'CanvasGroup'): continue
        if t == 'Canvas':
            d = pd(c); it['canvas'] = True; scripts.append('Canvas')
            it['canvasSettings'] = dict(enabled=fl(d['m_Enabled']), mode=d['m_RenderMode'], sortingOrder=d['m_SortingOrder'], targetDisplay=0, overrideSorting=fl(d['m_OverrideSorting'])); continue
        if t == 'SpriteRenderer':  # mismo registro que UiPackWorker (item.renderer): RecoveredUiBuilder crea el SpriteRenderer y RecoveredUiClipPlayer anima transform/sprite
            d = pd(c); scripts.append(t)
            it['renderer'] = dict(sprite=sprite_ref(d['m_Sprite']), color=col(d['m_Color']), flipX=fl(d['m_FlipX']), flipY=fl(d['m_FlipY']), enabled=fl(d['m_Enabled']), sortingOrder=d['m_SortingOrder'], drawMode=d['m_DrawMode'], size=xy(d['m_Size']))
            continue
        if t != 'MonoBehaviour': scripts.append(t); continue
        cls = cname(c)
        if cls not in UICLS: scripts.append(cls); continue  # scripts del juego: su typetree no hace falta (y algunos no se pueden leer)
        md = pd(c)
        if cls == 'Image':
            scripts.append('UnityEngine.UI.Image')
            it['image'] = dict(sprite=sprite_ref(md['m_Sprite']), color=col(md['m_Color']), enabled=fl(md['m_Enabled']), raycast=fl(md['m_RaycastTarget']), preserve=fl(md['m_PreserveAspect']), clockwise=fl(md['m_FillClockwise']),
                               fillCenter=fl(md['m_FillCenter']), useSpriteMesh=fl(md.get('m_UseSpriteMesh', 0)), type=md['m_Type'], fillMethod=md['m_FillMethod'], fillOrigin=md['m_FillOrigin'], fill=float(md['m_FillAmount']), ppuMultiplier=float(md.get('m_PixelsPerUnitMultiplier', 1)))
        elif cls == 'Text':
            scripts.append('UnityEngine.UI.Text'); fd = md['m_FontData']
            text = dict(enabled=fl(md['m_Enabled']), value=md['m_Text'], font=font_ref(fd['m_Font']), size=fd['m_FontSize'], style=fd['m_FontStyle'], alignment=fd['m_Alignment'], bestFit=fl(fd['m_BestFit']), minSize=fd['m_MinSize'], maxSize=fd['m_MaxSize'],
                        rich=fl(fd['m_RichText']), lineSpacing=float(fd['m_LineSpacing']), horizontal=fd['m_HorizontalOverflow'], vertical=fd['m_VerticalOverflow'], color=col(md['m_Color']), raycast=fl(md['m_RaycastTarget'])); it['text'] = text
        elif cls == 'Button':
            scripts.append('UnityEngine.UI.Button'); it['button'] = True; cb = md['m_Colors']; ss = md['m_SpriteState']
            it['buttonTransition'] = dict(mode=md['m_Transition'], colors=dict(normal=col(cb['m_NormalColor']), highlighted=col(cb['m_HighlightedColor']), pressed=col(cb['m_PressedColor']), selected=col(cb['m_SelectedColor']), disabled=col(cb['m_DisabledColor']),
                                          multiplier=float(cb['m_ColorMultiplier']), fade=float(cb['m_FadeDuration'])),
                                          sprites=dict(highlighted=sprite_ref(ss['m_HighlightedSprite']), pressed=sprite_ref(ss['m_PressedSprite']), selected=sprite_ref(ss['m_SelectedSprite']), disabled=sprite_ref(ss['m_DisabledSprite'])))
            tg = res(md['m_TargetGraphic'])
            if tg is not None and tg.type.name == 'MonoBehaviour' and pd(tg)['m_GameObject']['m_PathID'] != go_o.path_id: it['buttonTarget'] = 'go%d' % pd(tg)['m_GameObject']['m_PathID']
        elif cls == 'UIShadow':
            scripts.append('Coffee.UIEffects.UIShadow')
            shadows.append(dict(enabled=fl(md['m_Enabled']), style=md['m_Style'], color=col(md['m_EffectColor']), distance=xy(md['m_EffectDistance']), useGraphicAlpha=fl(md['m_UseGraphicAlpha']), blur=float(md.get('m_BlurFactor', 1))))
        elif cls == 'LocalizedText': loc = md.get('key'); scripts.append('Universal.Modules.Base.LocalizedText')
        elif cls in ('HorizontalLayoutGroup', 'VerticalLayoutGroup', 'GridLayoutGroup'):
            scripts.append('UnityEngine.UI.' + cls); p = md['m_Padding']; grid = cls == 'GridLayoutGroup'
            it['layout'] = dict(enabled=fl(md['m_Enabled']), kind=2 if grid else (0 if cls[0] == 'H' else 1), alignment=md['m_ChildAlignment'], startCorner=md['m_StartCorner'] if grid else 0, startAxis=md['m_StartAxis'] if grid else 0,
                                constraint=md['m_Constraint'] if grid else 0, constraintCount=md['m_ConstraintCount'] if grid else 0, padding=[p['m_Left'], p['m_Right'], p['m_Top'], p['m_Bottom']],
                                spacing=xy(md['m_Spacing']) if grid else [float(md['m_Spacing']), 0.0], cellSize=xy(md['m_CellSize']) if grid else [0, 0],
                                flags=[False]*7 if grid else [fl(md.get(k, 0)) for k in ('m_ChildForceExpandWidth', 'm_ChildForceExpandHeight', 'm_ChildControlWidth', 'm_ChildControlHeight', 'm_ChildScaleWidth', 'm_ChildScaleHeight', 'm_ReverseArrangement')])
        elif cls == 'Mask': scripts.append('UnityEngine.UI.Mask'); it['mask'] = fl(md['m_Enabled']); it['maskGraphic'] = fl(md['m_ShowMaskGraphic'])
        elif cls == 'ContentSizeFitter': scripts.append('UnityEngine.UI.ContentSizeFitter'); it['fit'] = [md['m_HorizontalFit'], md['m_VerticalFit']]
        elif cls == 'LayoutElement':
            scripts.append('UnityEngine.UI.LayoutElement')
            it['layoutElement'] = dict(enabled=fl(md['m_Enabled']), ignore=fl(md['m_IgnoreLayout']), priority=md['m_LayoutPriority'], sizes=[float(md[k]) for k in ('m_MinWidth', 'm_MinHeight', 'm_PreferredWidth', 'm_PreferredHeight', 'm_FlexibleWidth', 'm_FlexibleHeight')])
        elif cls == 'ScrollRect':
            scripts.append('UnityEngine.UI.ScrollRect')
            it['scroll'] = dict(content=tref(md['m_Content']), viewport=tref(md['m_Viewport']), horizontal=fl(md['m_Horizontal']), vertical=fl(md['m_Vertical']), inertia=fl(md['m_Inertia']), movement=md['m_MovementType'],
                                elasticity=float(md['m_Elasticity']), deceleration=float(md['m_DecelerationRate']), sensitivity=float(md['m_ScrollSensitivity']))
        elif cls == 'CanvasScaler':
            scripts.append('UnityEngine.UI.CanvasScaler'); it['scaler'] = dict(mode=md['m_UiScaleMode'], resolution=xy(md['m_ReferenceResolution']), match=float(md['m_MatchWidthOrHeight']), ppu=float(md['m_ReferencePixelsPerUnit']))
        elif cls == 'Slider':
            scripts.append('UnityEngine.UI.Slider')
            it['slider'] = dict(fillRect=tref(md['m_FillRect']), handleRect=tref(md['m_HandleRect']), min=float(md['m_MinValue']), max=float(md['m_MaxValue']), value=float(md['m_Value']), wholeNumbers=fl(md['m_WholeNumbers']), interactable=fl(md['m_Interactable']), direction=md['m_Direction'])
        elif cls == 'RawImage':
            scripts.append('UnityEngine.UI.RawImage'); uv = md['m_UVRect']
            it['rawImage'] = dict(pending='', texture='', enabled=fl(md['m_Enabled']), color=col(md['m_Color']), raycast=fl(md['m_RaycastTarget']), uv=[float(uv['x']), float(uv['y']), float(uv['width']), float(uv['height'])])
        elif cls == 'GraphicRaycaster': scripts.append('UnityEngine.UI.GraphicRaycaster')
        else: scripts.append(cls)
    if text is not None: text['key'] = loc
    if shadows: it['shadows'] = shadows
    it['scripts'] = scripts; lst.append(it)
    for k in kids: convert(O[pd(k)['m_GameObject']['m_PathID']], it['transformId'], lst)
scenes = []
for name in roots:
    for o in O.values():
        if o.type.name == 'GameObject' and pd(o)['m_Name'] == name:
            lst = []; convert(o, '', lst); scenes.append(dict(name=name, objects=lst)); print('scene', name, len(lst)); break
    else: raise SystemExit('root no encontrada: ' + name)
json.dump(dict(sourceVersion='6.0.6', scenes=scenes, assets=list(assets.values())), open(os.path.join(outd, 'pack.json'), 'w', encoding='utf8'), separators=(',', ':'))
open(os.path.join(outd, 'pad.v4'), 'w').write('1')
json.dump(dict(md5=md5, level=lvl, scenes=roots, sprites=len([a for a in assets.values() if a['type'] == 'Sprite']), warnings=warns), open(os.path.join(outd, 'result.json'), 'w'), indent=1)
print('OK sprites', len(assets), 'warnings', warns)
