# Reconvierte todos los UiPacks con result.json: python reconvert_all.py <outDir> y copiar outDir/<md5>/* sobre StreamingAssets/Recovered606/UiPacks/<md5>/
import json,os,subprocess,sys,glob,shutil
R='C:/Users/elpri/Downloads/BB_PC/unity/BB_PC/Assets/StreamingAssets/Recovered606/'
EXE=R+'UiConverter/UiPackWorker.exe'
AA=glob.glob('C:/Users/elpri/Downloads/BB_PC/analysis/aa_android/*dialog*.bundle')+glob.glob('C:/Users/elpri/Downloads/BB_PC/analysis/aa_android/toast*.bundle')
OUT=sys.argv[1]
env=dict(os.environ,BBPC_UI_DEPS='C:/Users/elpri/Downloads/BB_PC/analysis/aa_android/toastmessage_assets_all_0a2378bc443c3786e119719266020a93.bundle')
hint={'8cc8a349726c0202456795e8d1797a6f':'lightdialog11','7ecbb6f452d964c9e158ced1f60164cd':'dialog_assets_all_5d6a7e2b','bc8121867d8c438e9e68f6a2b4922cce':'lightdialog12','1c0e8ef7e26673b17204bba4ebd71564':'basedialog'}  # packs cuyo md5 no es el del bundle
for d in sorted(os.listdir(R+'UiPacks')):
    rj=R+'UiPacks/'+d+'/result.json'
    if not os.path.exists(rj): print(d,'SKIP no result.json');continue
    scenes=json.load(open(rj,encoding='utf8')).get('scenes')
    if not scenes: print(d,'SKIP sin scenes (level pack)');continue
    cands=[b for b in AA if d in b]+[b for b in AA if hint.get(d,'@@') in os.path.basename(b)]+[b for b in AA if d not in b]
    ok=None
    for b in cands:
        o=OUT+'/'+d
        shutil.rmtree(o,ignore_errors=True)
        r=subprocess.run([EXE,b,o,d]+scenes,env=env,capture_output=True,text=True)
        if r.returncode==0 and 'OK sprites' in r.stdout: ok=b;break
    print(d,os.path.basename(ok) if ok else 'FAIL',scenes)
