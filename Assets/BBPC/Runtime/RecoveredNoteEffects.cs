using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    [Serializable] public sealed class RecoveredEffectKey { public float time; public float[] coeff; }
    [Serializable] public sealed class RecoveredEffectChannel
    {
        public string property; public RecoveredEffectKey[] keys;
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
            for(int i=0;i<4;i++)if(fxElapsed[i]>=0){fxElapsed[i]+=seconds;Sample(fx[i],fxClips[i],Math.Min(fxElapsed[i],fxClips[i].duration));if(fxElapsed[i]>=fxClips[i].duration){fxElapsed[i]=-1;var fc=fx[i].color;fc.a=0;fx[i].color=fc;}}
            for(int i=active.Count-1;i>=0;i--){var f=active[i];f.elapsed+=seconds;Sample(f.image,musical,Math.Min(f.elapsed,musical.duration));if(f.elapsed>=musical.duration){f.tree.Root.SetActive(false);pool.Enqueue(f);active.RemoveAt(i);}}
        }
        private void Sample(Image image,RecoveredEffectClip clip,float time)
        {
            var r=image.rectTransform;var size=r.sizeDelta;var pivot=r.pivot;var position=r.anchoredPosition;var scale=r.localScale;var color=image.color;
            foreach(var c in clip.channels)
            {
                float value=c.Evaluate(time);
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
        // ---- Skin GamePad (KeysContainer.InitKeyNoteUI 0x2843xxx / InitEffectByConfig 0x2843CDC) ----
        // keyObject sustituye la imagen de la tecla (KeyBoardN), note.hit/hold sustituyen los clips de pulsacion/mantener (Drum/HeadShapeChangeNode) y effect.hit se instancia sobre la tecla.
        // skin==null restaura el aspecto original del port (note-effects.json).
        private RecoveredEffectClip[] defHits,defLoops;private Vector2[][] defDrumRect;private Sprite[] defDrumSprite;private Color[] defDrumColor;
        private readonly List<GameObject> skinObjects=new List<GameObject>();
        private readonly Image[] fx=new Image[4];private readonly RecoveredEffectClip[] fxClips=new RecoveredEffectClip[4];private readonly float[] fxElapsed={-1,-1,-1,-1};
        private static bool ClipOk(RecoveredEffectClip c){return c!=null&&c.channels!=null&&c.channels.Length>0&&c.duration>0;}
        public void ApplySkin(RecoveredGamePad.Skin skin)
        {
            if(defHits==null)
            {
                defHits=(RecoveredEffectClip[])hits.Clone();defLoops=(RecoveredEffectClip[])loops.Clone();defDrumRect=new Vector2[4][];defDrumSprite=new Sprite[4];defDrumColor=new Color[4];
                for(int i=0;i<4;i++){var r=drums[i].rectTransform;defDrumRect[i]=new[]{r.anchorMin,r.anchorMax,r.pivot,r.sizeDelta,r.anchoredPosition,new Vector2(r.localScale.x,r.localScale.y)};defDrumSprite[i]=drums[i].sprite;defDrumColor[i]=drums[i].color;}
            }
            foreach(var o in skinObjects)if(o!=null)UnityEngine.Object.Destroy(o);skinObjects.Clear();
            for(int i=0;i<4;i++)
            {
                hits[i]=defHits[i];loops[i]=defLoops[i];fx[i]=null;fxClips[i]=null;fxElapsed[i]=-1;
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
                    var key=nl.keyObject;var ks=key!=null&&key.Valid?skin.Sprite(key.sprite):null;
                    if(ks!=null)
                    {
                        var kb=view.Find("KeyBoard"+(i+1));kb.GetComponent<Image>().enabled=false;
                        var go=new GameObject("SkinKey"+(i+1),typeof(RectTransform),typeof(Image));go.layer=kb.layer;go.transform.SetParent(kb.transform,false);
                        RecoveredGamePad.ApplyRect((RectTransform)go.transform,key);var im=go.GetComponent<Image>();im.sprite=ks;im.raycastTarget=false;if(key.color!=null&&key.color.Length==4)im.color=new Color(key.color[0],key.color[1],key.color[2],key.color[3]);skinObjects.Add(go);
                    }
                    var h=nl.normal!=null?nl.normal.hit:null;
                    if(h!=null&&h.Valid&&ClipOk(h.clip))
                    {
                        hits[i]=h.clip;RecoveredGamePad.ApplyRect(drums[i].rectTransform,h);var hs=skin.Sprite(h.sprite);if(hs!=null)drums[i].sprite=hs;if(h.color!=null&&h.color.Length==4)drums[i].color=new Color(h.color[0],h.color[1],h.color[2],h.color[3]);
                    }
                    var hd=nl.normal!=null?nl.normal.hold:null;
                    if(hd!=null&&hd.Valid&&ClipOk(hd.clip))loops[i]=hd.clip;
                }
                var el=skin.EffectLane(i);
                if(el!=null&&el.hit!=null&&el.hit.Valid&&ClipOk(el.hit.clip))
                {
                    var go=new GameObject("SkinHit"+(i+1),typeof(RectTransform),typeof(Image));go.layer=drums[i].gameObject.layer;go.transform.SetParent(drums[i].transform.parent,false);
                    go.transform.SetSiblingIndex(drums[i].transform.GetSiblingIndex()+1);
                    var rt=(RectTransform)go.transform;rt.anchorMin=rt.anchorMax=drums[i].rectTransform.anchorMin;rt.anchoredPosition=drums[i].rectTransform.anchoredPosition;
                    var im=go.GetComponent<Image>();im.raycastTarget=false;var s0=skin.Sprite(el.hit.sprite);if(s0!=null)im.sprite=s0;im.color=new Color(1,1,1,0);
                    if(el.hit.size!=null&&el.hit.size.Length==2)rt.sizeDelta=new Vector2(el.hit.size[0],el.hit.size[1]);if(el.hit.pivot!=null&&el.hit.pivot.Length==2)rt.pivot=new Vector2(el.hit.pivot[0],el.hit.pivot[1]);
                    fx[i]=im;fxClips[i]=el.hit.clip;skinObjects.Add(go);
                }
            }
        }
        public void Clear()
        {
            foreach(var f in active){f.tree.Root.SetActive(false);pool.Enqueue(f);}active.Clear();
            for(int i=0;i<4;i++){elapsed[i]=-1;fxElapsed[i]=-1;var color=drums[i].color;color.a=0;drums[i].color=color;if(fx[i]!=null){var fcol=fx[i].color;fcol.a=0;fx[i].color=fcol;}}
            MusicalEmissions=HitEmissions=0;
        }
    }
}
