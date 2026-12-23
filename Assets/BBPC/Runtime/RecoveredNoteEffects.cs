using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    [Serializable] public sealed class RecoveredEffectKey { public float time; public float[] coeff; }
    [Serializable] public sealed class RecoveredEffectChannel
    {
        public string property,path; public RecoveredEffectKey[] keys; // path != null: binding de un hijo del prefab (ruta relativa, CRC32 en Unity)
        public float Evaluate(float time)
        {
            var key=keys[0];for(int i=1;i<keys.Length&&keys[i].time<=time;i++)key=keys[i];
            float t=Math.Max(0,time-key.time);var c=key.coeff;return ((c[0]*t+c[1])*t+c[2])*t+c[3];
        }
    }
    [Serializable] public sealed class RecoveredEffectClip { public string name,source,raw_sha256;public float duration;public bool loop;public string[] sprites;public RecoveredEffectChannel[] channels; }
    [Serializable] public sealed class RecoveredEffectsConfig { public RecoveredEffectClip[] clips; }
    // Original sharedassets2 clips: streamed cubic coefficients, PPtr sprites, sizes and pivots.
    // No AnimatorController from an Android bundle is loaded into the Windows Player.
    public sealed class RecoveredNoteEffects
    {
        public RecoveredUiData Data {get;private set;}
        public int MusicalEmissions {get;private set;}
        public int HitEmissions {get;private set;}
        public int ActiveMusicals => active.Count;
        public float FirstMusicalY => active.Count==0?0:active[0].image.rectTransform.anchoredPosition.y;
        private readonly RecoveredEffectClip musical;
        private readonly RecoveredEffectClip[] hits=new RecoveredEffectClip[4];
        private readonly RecoveredEffectClip[] loops=new RecoveredEffectClip[4];
        private readonly Image[] drums=new Image[4];private readonly float[] elapsed={-1,-1,-1,-1};
        private readonly RecoveredUiTree view;private readonly Transform container;
        private readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>();
        private sealed class Flying {public RecoveredUiTree tree;public Image image;public float elapsed;}
        private readonly List<Flying> active=new List<Flying>();private readonly Queue<Flying> pool=new Queue<Flying>();
        public RecoveredNoteEffects(RecoveredUiTree playroom)
        {
            view=playroom;container=view.Find("TransientNode").transform;
            Data=JsonUtility.FromJson<RecoveredUiData>(Resources.Load<TextAsset>("Recovered606/note-effects-ui").text);
            var config=JsonUtility.FromJson<RecoveredEffectsConfig>(Resources.Load<TextAsset>("Recovered606/note-effects").text);
            musical=Array.Find(config.clips,c=>c.name=="MusicalNode");
            string[] names={"LeftKey","DownKey","UpKey","RightKey"};
            for(int i=0;i<4;i++){hits[i]=Array.Find(config.clips,c=>c.name==names[i]);drums[i]=view.Find("Drum"+(i+1)).GetComponent<Image>();}
            string[] holdNames={"leftHold","DownHold","UpHold","RightHold"};
            for(int i=0;i<4;i++){loops[i]=Array.Find(config.clips,c=>c.name==holdNames[i]);if(loops[i]==null||!loops[i].loop)throw new InvalidOperationException("Original HoldNode loop missing");}
            foreach(var asset in Data.assets)if(asset.type=="Sprite")sprites.Add(asset.id,RecoveredUiBuilder.Asset<Sprite>(Data,asset.id));
            Clear();
        }
        public void ComboIncreased(RecoveredStageNote note)
        {
            if(!note.Human)return;
            // One emission per accepted score increment, including hold checkpoints; duplicates never reach this callback.
            MusicalEmissions++;
            Flying flying;
            if(pool.Count>0)flying=pool.Dequeue();
            else{var tree=RecoveredUiBuilder.Build(Data,Data.scenes[0],container);flying=new Flying{tree=tree,image=tree.Find("MusicalNode").GetComponent<Image>()};}
            var root=flying.tree.Root.GetComponent<RectTransform>();root.position=view.Find("KeyBoard"+(note.Action.key+1)).transform.position;root.localPosition+=new Vector3(0,100,0);
            flying.elapsed=0;flying.tree.Root.SetActive(true);Sample(flying.image,musical,0);active.Add(flying);
        }
        // Key feedback is independent of judgement: empty-lane presses animate too.
        public void Press(int key)
        {
            if(key<0||key>=4)throw new ArgumentOutOfRangeException(nameof(key));
            HitEmissions++;elapsed[key]=0;Sample(drums[key],hits[key],0);
            if(fxClips[key]!=null){fxElapsed[key]=0;Sample(fx[key],fxClips[key],0);}
        }
        public void SampleHold(Image image,int key,float seconds)
        {
            var clip=loops[key];Sample(image,clip,Math.Max(0,seconds)%clip.duration);
        }
        public void Advance(float seconds)
        {
            if(seconds<0||float.IsNaN(seconds)||float.IsInfinity(seconds))throw new ArgumentOutOfRangeException(nameof(seconds));
            for(int i=0;i<4;i++)if(elapsed[i]>=0){elapsed[i]+=seconds;Sample(drums[i],hits[i],Math.Min(elapsed[i],hits[i].duration));if(elapsed[i]>=hits[i].duration)elapsed[i]=-1;}
            for(int i=0;i<4;i++)if(keyClip[i]!=null){keyElapsed[i]+=seconds;Sample(keyImg[i],keyClip[i],keyClip[i].loop?keyElapsed[i]%keyClip[i].duration:Math.Min(keyElapsed[i],keyClip[i].duration));}
            for(int i=0;i<12;i++)if(fxElapsed[i]>=0)
            {
                fxElapsed[i]+=seconds;var fcl=fxClips[i];
                if(fxElapsed[i]>=fcl.duration&&fxLoopActive[i]&&fcl.loop)fxElapsed[i]%=fcl.duration; // hold: el clip de mantener sigue mientras dure la nota
                Sample(fx[i],fcl,Math.Min(fxElapsed[i],fcl.duration));
                if(fxElapsed[i]>=fcl.duration){fxElapsed[i]=-1;var fc=fx[i].color;fc.a=0;fx[i].color=fc;}
            }
            for(int i=active.Count-1;i>=0;i--){var f=active[i];f.elapsed+=seconds;Sample(f.image,musical,Math.Min(f.elapsed,musical.duration));if(f.elapsed>=musical.duration){f.tree.Root.SetActive(false);pool.Enqueue(f);active.RemoveAt(i);}}
        }
        private void Sample(Image image,RecoveredEffectClip clip,float time)
        {
            var r=image.rectTransform;var size=r.sizeDelta;var pivot=r.pivot;var position=r.anchoredPosition;var scale=r.localScale;var color=image.color;
            Dictionary<string,Image> kidMap=null;kids.TryGetValue(image,out kidMap);
            foreach(var c in clip.channels)
            {
                float value=c.Evaluate(time);
                if(!string.IsNullOrEmpty(c.path)){Image ki;if(kidMap!=null&&kidMap.TryGetValue(c.path,out ki))SampleChild(ki,clip,c.property,value);continue;}
                switch(c.property)
                {
                    case "m_SizeDelta.x":size.x=value;break;case "m_SizeDelta.y":size.y=value;break;
                    case "m_Pivot.x":pivot.x=value;break;case "m_Pivot.y":pivot.y=value;break;
                    case "m_AnchoredPosition.x":position.x=value;break;case "m_AnchoredPosition.y":position.y=value;break;
                    case "m_LocalScale.x":scale.x=value;break;case "m_LocalScale.y":scale.y=value;break;case "m_LocalScale.z":scale.z=value;break;
                    case "m_Color.r":color.r=value;break;case "m_Color.g":color.g=value;break;case "m_Color.b":color.b=value;break;case "m_Color.a":color.a=value;break;
                    case "m_Sprite":{string spriteName=clip.sprites[(int)value];image.sprite=string.IsNullOrEmpty(spriteName)?null:sprites[spriteName];break;}
                    default:throw new NotSupportedException("Unmapped original effect channel: "+c.property);
                }
            }
            r.sizeDelta=size;r.pivot=pivot;r.anchoredPosition=position;r.localScale=scale;image.color=color;
        }
        private readonly Dictionary<Image,Dictionary<string,Image>> kids=new Dictionary<Image,Dictionary<string,Image>>();
        private void SampleChild(Image ki,RecoveredEffectClip clip,string property,float v)
        {
            if(ki==null)return;var r=ki.rectTransform;
            switch(property)
            {
                case "m_SizeDelta.x":r.sizeDelta=new Vector2(v,r.sizeDelta.y);break;case "m_SizeDelta.y":r.sizeDelta=new Vector2(r.sizeDelta.x,v);break;
                case "m_Pivot.x":r.pivot=new Vector2(v,r.pivot.y);break;case "m_Pivot.y":r.pivot=new Vector2(r.pivot.x,v);break;
                case "m_AnchoredPosition.x":r.anchoredPosition=new Vector2(v,r.anchoredPosition.y);break;case "m_AnchoredPosition.y":r.anchoredPosition=new Vector2(r.anchoredPosition.x,v);break;
                case "m_LocalScale.x":r.localScale=new Vector3(v,r.localScale.y,r.localScale.z);break;case "m_LocalScale.y":r.localScale=new Vector3(r.localScale.x,v,r.localScale.z);break;case "m_LocalScale.z":r.localScale=new Vector3(r.localScale.x,r.localScale.y,v);break;
                case "m_Color.r":{var c=ki.color;c.r=v;ki.color=c;break;}case "m_Color.g":{var c=ki.color;c.g=v;ki.color=c;break;}case "m_Color.b":{var c=ki.color;c.b=v;ki.color=c;break;}case "m_Color.a":{var c=ki.color;c.a=v;ki.color=c;break;}
                case "m_Sprite":{string spriteName=clip.sprites[(int)v];ki.sprite=string.IsNullOrEmpty(spriteName)?null:(sprites.TryGetValue(spriteName,out var sp)?sp:null);break;}
                default:if(warnedProps.Add(property))Debug.LogWarning("[BBPC.GamePad] canal de hijo sin mapear: "+property);break;
            }
        }
        private readonly HashSet<string> warnedProps=new HashSet<string>();
        // Crea los descendientes del prefab de una pieza bajo 'owner' (orden preorden: el padre ya existe) y los registra por ruta para los clips.
        private void BuildKids(Image owner,RecoveredGamePad.GpPiece piece,RecoveredGamePad.Skin skin)
        {
            if(piece==null||piece.children==null||piece.children.Length==0)return;
            var map=new Dictionary<string,Image>();var objs=new Dictionary<string,Transform>();kids[owner]=map;
            foreach(var c in piece.children)
            {
                if(c==null||string.IsNullOrEmpty(c.path))continue;
                int cut=c.path.LastIndexOf('/');Transform parent=owner.transform;if(cut>0){Transform pt;if(objs.TryGetValue(c.path.Substring(0,cut),out pt))parent=pt;}
                var go=new GameObject(c.name,typeof(RectTransform));go.layer=owner.gameObject.layer;go.transform.SetParent(parent,false);RecoveredGamePad.ApplyRect((RectTransform)go.transform,c);
                objs[c.path]=go.transform;skinObjects.Add(go);
                var cs=skin.Sprite(c.sprite);
                if(cs!=null||(c.color!=null&&c.color.Length==4))
                {
                    var im=go.AddComponent<Image>();im.raycastTarget=false;im.sprite=cs;if(c.color!=null&&c.color.Length==4)im.color=new Color(c.color[0],c.color[1],c.color[2],c.color[3]);im.enabled=c.enabled!=0;map[c.path]=im;
                }
                go.SetActive(c.active);
            }
        }
        // ---- Skin GamePad (KeysContainer.InitKeyNoteUI 0x2843xxx / InitEffectByConfig 0x2843CDC) ----
        // keyObject sustituye la imagen de la tecla (KeyBoardN), note.hit/hold sustituyen los clips de pulsacion/mantener (Drum/HeadShapeChangeNode) y effect.hit se instancia sobre la tecla.
        // skin==null restaura el aspecto original del port (note-effects.json).
        private RecoveredEffectClip[] defHits,defLoops;private Vector2[][] defDrumRect;private Sprite[] defDrumSprite;private Color[] defDrumColor;
        private readonly Image[] keyImg=new Image[4];private readonly RecoveredEffectClip[] keyClip=new RecoveredEffectClip[4];private readonly float[] keyElapsed=new float[4];
        private readonly List<GameObject> skinObjects=new List<GameObject>();
        // Efectos de tecla (KeyEffectInfo): indice kind*4+carril; kind 0 = hit (LightHit), 1 = hold (LightHold), 2 = transparency (DarkHit, celdas CPU).
        private readonly Image[] fx=new Image[12];private readonly RecoveredEffectClip[] fxClips=new RecoveredEffectClip[12];private readonly float[] fxElapsed={-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1};private readonly bool[] fxLoopActive=new bool[12];
        // SingleHoldBeatmapCell.RefreshCurrentNode 0x2D0BB24: al activarse HeadShapeChangeNode, KeyNoteUIManager.ExtraAniDict[key]: celda del jugador -> LightHold (+0x18), CPU -> DarkHit (+0x20).
        public void HoldBegin(int key,bool human)
        {
            if(key<0||key>=4)return;int i=(human?1:2)*4+key;if(fxClips[i]==null)return;
            fxElapsed[i]=0;fxLoopActive[i]=human;Sample(fx[i],fxClips[i],0);
        }
        // KeyNoteUIManager.PlayExtraEffect(key, light=0, hit=1): DarkHit, un disparo por golpe del rival.
        public void RivalHit(int key){HoldBegin(key,false);}
        public void HoldEnd(int key,bool human)
        {
            if(key<0||key>=4||!human)return;int i=4+key;if(fxClips[i]==null)return;
            fxLoopActive[i]=false;if(fxClips[i].loop&&fxElapsed[i]>=0){fxElapsed[i]=-1;var fc=fx[i].color;fc.a=0;fx[i].color=fc;}
        }
        private static bool ClipOk(RecoveredEffectClip c){return c!=null&&c.channels!=null&&c.channels.Length>0&&c.duration>0;}
        public void ApplySkin(RecoveredGamePad.Skin skin)
        {
            if(defHits==null)
            {
                defHits=(RecoveredEffectClip[])hits.Clone();defLoops=(RecoveredEffectClip[])loops.Clone();defDrumRect=new Vector2[4][];defDrumSprite=new Sprite[4];defDrumColor=new Color[4];
                for(int i=0;i<4;i++){var r=drums[i].rectTransform;defDrumRect[i]=new[]{r.anchorMin,r.anchorMax,r.pivot,r.sizeDelta,r.anchoredPosition,new Vector2(r.localScale.x,r.localScale.y)};defDrumSprite[i]=drums[i].sprite;defDrumColor[i]=drums[i].color;}
            }
            foreach(var o in skinObjects)if(o!=null)UnityEngine.Object.Destroy(o);skinObjects.Clear();kids.Clear();
            for(int i=0;i<4;i++)
            {
                hits[i]=defHits[i];loops[i]=defLoops[i];keyImg[i]=null;keyClip[i]=null;keyElapsed[i]=0;for(int k=0;k<3;k++){fx[k*4+i]=null;fxClips[k*4+i]=null;fxElapsed[k*4+i]=-1;fxLoopActive[k*4+i]=false;}
                var r=drums[i].rectTransform;var d=defDrumRect[i];r.anchorMin=d[0];r.anchorMax=d[1];r.pivot=d[2];r.sizeDelta=d[3];r.anchoredPosition=d[4];r.localScale=new Vector3(d[5].x,d[5].y,r.localScale.z);drums[i].sprite=defDrumSprite[i];drums[i].color=defDrumColor[i];
                view.Find("KeyBoard"+(i+1)).GetComponent<Image>().enabled=true;
            }
            if(skin==null)return;
            foreach(var p in skin.sprites)sprites[p.Key]=p.Value;
            for(int i=0;i<4;i++)
            {
                var nl=skin.NoteLane(i);
                if(nl!=null)
                {
                    // InitKeyNoteUI 0x284437C: keyObject != null -> se desactiva la Image de la tecla y se instancia el prefab como hijo (su Animator arranca en bucle).
                    var key=nl.keyObject;
                    if(key!=null&&key.Valid)
                    {
                        var kb=view.Find("KeyBoard"+(i+1));kb.GetComponent<Image>().enabled=false;
                        var go=new GameObject("SkinKey"+(i+1),typeof(RectTransform),typeof(Image));go.layer=kb.layer;go.transform.SetParent(kb.transform,false);
                        RecoveredGamePad.ApplyRect((RectTransform)go.transform,key);var im=go.GetComponent<Image>();var ks=skin.Sprite(key.sprite);im.sprite=ks;im.enabled=ks!=null;im.raycastTarget=false;if(key.color!=null&&key.color.Length==4)im.color=new Color(key.color[0],key.color[1],key.color[2],key.color[3]);skinObjects.Add(go);
                        BuildKids(im,key,skin);
                        if(ClipOk(key.clip)){keyImg[i]=im;keyClip[i]=key.clip;Sample(im,key.clip,0);}
                    }
                    var h=nl.normal!=null?nl.normal.hit:null;
                    if(h!=null&&h.Valid&&ClipOk(h.clip))
                    {
                        hits[i]=h.clip;RecoveredGamePad.ApplyRect(drums[i].rectTransform,h);BuildKids(drums[i],h,skin);var hs=skin.Sprite(h.sprite);if(hs!=null)drums[i].sprite=hs;if(h.color!=null&&h.color.Length==4)drums[i].color=new Color(h.color[0],h.color[1],h.color[2],h.color[3]);
                    }
                    var hd=nl.normal!=null?nl.normal.hold:null;
                    if(hd!=null&&hd.Valid&&ClipOk(hd.clip))loops[i]=hd.clip;
                }
                var el=skin.EffectLane(i);
                if(el!=null)
                {
                    var pcs=new[]{el.hit,el.hold,el.transparency};
                    for(int k=0;k<3;k++)
                    {
                        var pc=pcs[k];if(pc==null||!pc.Valid||!ClipOk(pc.clip))continue;
                        var go=new GameObject("SkinFx"+k+"_"+(i+1),typeof(RectTransform),typeof(Image));go.layer=drums[i].gameObject.layer;go.transform.SetParent(drums[i].transform.parent,false);
                        go.transform.SetSiblingIndex(drums[i].transform.GetSiblingIndex()+1);
                        var rt=(RectTransform)go.transform;rt.anchorMin=rt.anchorMax=drums[i].rectTransform.anchorMin;rt.anchoredPosition=drums[i].rectTransform.anchoredPosition;
                        var im=go.GetComponent<Image>();im.raycastTarget=false;var s0=skin.Sprite(pc.sprite);if(s0!=null)im.sprite=s0;im.color=new Color(1,1,1,0);
                        if(pc.size!=null&&pc.size.Length==2)rt.sizeDelta=new Vector2(pc.size[0],pc.size[1]);if(pc.pivot!=null&&pc.pivot.Length==2)rt.pivot=new Vector2(pc.pivot[0],pc.pivot[1]);
                        fx[k*4+i]=im;fxClips[k*4+i]=pc.clip;skinObjects.Add(go);BuildKids(im,pc,skin);
                    }
                }
            }
        }
        public void Clear()
        {
            foreach(var f in active){f.tree.Root.SetActive(false);pool.Enqueue(f);}active.Clear();
            for(int i=0;i<4;i++){elapsed[i]=-1;var color=drums[i].color;color.a=0;drums[i].color=color;}
            for(int i=0;i<12;i++){fxElapsed[i]=-1;fxLoopActive[i]=false;if(fx[i]!=null){var fcol=fx[i].color;fcol.a=0;fx[i].color=fcol;}}
            MusicalEmissions=HitEmissions=0;
        }
    }
}
