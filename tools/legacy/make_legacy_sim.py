# Genera la SIMULACION de VS 1v1 con dos fases PK de Legacy II (S29): Sim/ws_1210_s29pk{a,b,c}.json + process_resource_v2_s29pk{a,b,c}.json.
# NO es una captura: parte del 1210 real sanitizado (ws_1210_s29.json, sin fases PK) y le anade pk_phases_v2 con los md5 reales de los cuatro bundles de S29
# (cache del movil, analysis/phone-6.1-20261222). Las URL son ficticias (el JSON real de las fases no se ha visto): el contenido va empaquetado en
# StreamingAssets/Recovered606/{Legacy,PkBars}/<md5>, asi que no se descargan. Los golpes del rival dentro de las fases tambien se cambian para decidir quien gana.
#   a: propio a la izquierda (play_type 2), pierde la primera (madness, como el video) y gana la segunda (corrosion); los dos con skin de S29 -> tambien Background.
#   b: propio a la derecha (play_type 1) con skin de S28 (sin Background al ganar): gana la primera (corrosion) y pierde la segunda (madness) antes de que acabe el estado de la primera.
#   c: como a, pero el rival gana las dos (como el video vs1_1): la segunda victima es la misma y aun lleva el estado de la primera.
# 3v3 (teamvs_room_s29pk.json + process_resource_v2_teamvs_s29pk.json, driver "teamvs sim29pk"): parte del 1040 real de S28 sanitizado (teamvs_room_1040.json). Que 3v3 use los mismos bundles que 1v1
#   en S29 es una SUPOSICION: solo se ha visto en S28 (ciudad y naturaleza, mismas URL en los dos modos). Propio = BF position 0 (derecha). Tres fases: pierde (madness), gana (corrosion) y gana (madness)
#   con el estado de la segunda aun puesto. Con skin de S29: propio (position 0) y un rival (position 2) -> tambien Background. RecordHits descarta acciones sin nota: se quitan las del bando que no debe puntuar.
# Uso: python tools/legacy/make_legacy_sim.py ; driver: "vsmatch sim s29pka".
import copy, json, os
SIM = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'StreamingAssets', 'Recovered606', 'Sim')
CDN = 'http://cdn.makeawesomeapps.com/SIMULACION/'
CORR = dict(win='2f5263cad59ad7fa4614adbdf951fa15', bar='0ad5db482eb0508172a665320fbd9d0e', name='corrosion')
MAD = dict(win='edf783980fffa3c826dc64944910722b', bar='df04f0875d0035506a7ce746f2ffa313', name='madness')

def load(n):
    with open(os.path.join(SIM, n), encoding='utf8') as f: return json.load(f)

def roles(x, out):  # descriptores de rol reales de las respuestas guardadas
    if isinstance(x, dict):
        an = x.get('animation')
        if x.get('rid') and x.get('head_icon') and isinstance(an, dict) and an.get('md5'): out.setdefault(x['rid'], x)
        for v in x.values(): roles(v, out)
    elif isinstance(x, list):
        for v in x: roles(v, out)

def phase(kind, a, b, t): return {'phase': {'type': t, 'start': a, 'end': b}, 'resolution_strategy': 0, 'pk_bar': {'url': CDN + 'pk_bar_' + kind['name'], 'md5': kind['bar']},
                                  'resolutions': [{'win_animation': {'url': CDN + 'win_animation_' + kind['name'], 'md5': kind['win']}}]}

def build(key, play, own, rival, plan):
    ws = copy.deepcopy(load('ws_1210_s29.json')); pr = copy.deepcopy(load('process_resource_v2_s29.json')); m = ws['payload']['event_detail']['match']
    ws['_simulacion'] = 'Generado por tools/legacy/make_legacy_sim.py: fases PK, skins, lado y golpes simulados; no es una captura'
    m['play_type'] = m['stage']['play_type'] = play; m['player_info']['battle_bfs'] = [own, None, None]; m['rival_info_v2']['user']['bf'] = rival; m['rival_info_v2']['user'].pop('battle_bfs', None)
    m['pk_phases_v2'] = [phase(k, a, b, t) for k, a, b, t, _ in plan]
    proc = list((pr.get('data') or pr)['processes'].values())[0]['process']; acts = []
    for x in proc['actions']:
        w = next((p for p in plan if p[1] <= x['ts'] <= p[2]), None)
        if w is None: acts.append(x)
        elif w[4] == 'rival':  # el rival acierta y ademas suma golpes sin nota (solo puntuacion)
            acts += [x, dict(x, ts=x['ts'] + 1, hit_result=5, hit_check_count=5)]
        # gana el propio: el rival no acierta nada en la fase
    proc['actions'] = acts
    for n, j in (('ws_1210_%s.json' % key, ws), ('process_resource_v2_%s.json' % key, pr)):
        with open(os.path.join(SIM, n), 'w', encoding='utf8', newline='\n') as f: json.dump(j, f, ensure_ascii=False, separators=(',', ':'))
    print(key, len(acts), 'golpes')

R = {}
for n in sorted(os.listdir(SIM)):
    if n.endswith('.json') and 's29pk' not in n: roles(load(n), R)
own28 = load('ws_1210_s29.json')['payload']['event_detail']['match']['player_info']['battle_bfs'][0]
build('s29pka', 2, R['bf_s29_dsidetricky'], R['bf_s29_glitchedpatrick'], [(MAD, 33000, 41000, 2, 'rival'), (CORR, 50000, 60000, 2, 'propio')])
build('s29pkb', 1, own28, R['bf_s29_dsidetricky'], [(CORR, 33000, 41000, 1, 'propio'), (MAD, 50000, 60000, 1, 'rival')])
build('s29pkc', 2, R['bf_s29_dsidetricky'], R['bf_s29_glitchedpatrick'], [(MAD, 33000, 41000, 2, 'rival'), (CORR, 50000, 60000, 2, 'rival')])

def build_team(plan, skins):
    room = copy.deepcopy(load('teamvs_room_1040.json')); pr = copy.deepcopy(load('process_resource_v2_teamvs.json')); own = next(p['team_vs']['faction'] for p in room['players'] if p['self'])
    room['_simulacion'] = 'Generado por tools/legacy/make_legacy_sim.py: fases PK de S29, skins y golpes simulados sobre el 1040 real de S28; no es una captura'
    room['pk_phases_v2'] = [phase(k, a, b, t) for k, a, b, t, _ in plan]; procs = (pr.get('data') or pr)['processes']
    for p in room['players']:
        u = p['player']['user']; pid = u['player_id']; ally = p['team_vs']['faction'] == own
        if pid in skins: u['battle_bfs'] = [skins[pid]]
        if pid not in procs: continue
        x = procs[pid]['process']; n = len(x['actions'])
        x['actions'] = [a for a in x['actions'] if not any(s <= a['ts'] <= e and (w == 'rival') == ally for _, s, e, _, w in plan)]; print(pid, 'aliado' if ally else 'rival', n, '->', len(x['actions']))
    for n, j in (('teamvs_room_s29pk.json', room), ('process_resource_v2_teamvs_s29pk.json', pr)):
        with open(os.path.join(SIM, n), 'w', encoding='utf8', newline='\n') as f: json.dump(j, f, ensure_ascii=False, separators=(',', ':'))

build_team([(MAD, 33000, 41000, 2, 'rival'), (CORR, 50000, 58000, 1, 'propio'), (MAD, 66000, 74000, 2, 'propio')], {'SIM5': R['bf_s29_dsidetricky'], 'SIM3': R['bf_s29_glitchedpatrick']})
