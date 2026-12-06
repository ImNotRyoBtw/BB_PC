import json,sys
d=json.load(open(sys.argv[1])); si=int(sys.argv[2]); md=int(sys.argv[3])
objs=d['scenes'][si]['objects']; byt={o['transformId']:o for o in objs}
skip={'RoleQueue','RankEffectController','NameBoxComponent','RankImageComponent'}
def show(o,dep):
    ex=[x.split('.')[-1] for x in o.get('scripts',[]) if x.split('.')[-1] not in('Image','Text','UIShadow','CanvasScaler','GraphicRaycaster','SortingGroup')]
    kinds=[k for k in('text','slider','animator') if o.get(k)]
    print('  '*dep+o['name']+('' if o['active'] else '(off)')+' '+','.join(ex)+' '+('T' if o.get('text') else ''))
    if o['name'] in skip: return
    for c in o['children']:
        if c in byt and dep<md: show(byt[c],dep+1)
for r in [o for o in objs if not o['parent']]: show(r,0)
