using System;
using System.Collections.Generic;
using System.Linq;
using BBPC.Gameplay;
using UnityEngine;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    // Windows rendering adapter for original prefabs/clips; session remains the only judgement/timeline owner.
    public sealed class RecoveredRolePresentation : IDisposable
    {
        internal sealed class Actor
        {
            public GameObject root;public Animator animator;public RecoveredSpriteAnimator dynamicAnimator;public string state="idle";public float started,nextIdle;public int requests,frames;public Sprite previous;public bool girlDance,nextLeft;public int location;
            public RecoveredSpriteAnimator[] passive=new RecoveredSpriteAnimator[0];public float[] passiveTimes=new float[0];public bool[] passiveActive=new bool[0];public float passiveLast;
            public string IdleState=>dynamicAnimator!=null?dynamicAnimator.DefaultState:"idle";
            public Sprite Sprite=>dynamicAnimator!=null?dynamicAnimator.CurrentSprite:animator?.GetComponent<SpriteRenderer>()?.sprite;
            public void Play(string name,float time){if(dynamicAnimator!=null){if(dynamicAnimator.Play(name)){state=name;started=time;}requests++;return;}if(animator==null)return;int hash=Animator.StringToHash("Base Layer."+name);if(!animator.HasState(0,hash)){requests++;return;/* Unity Animator.Play on an absent state only warns; it is a no-op, not an exception (stage aZ4/zKB role prefabs without 'idle') */}state=name;started=time;animator.Play(hash,0,0);animator.Update(0);requests++;}
            public void Sample(float time,float interval,bool idle)
            {
                if(animator==null&&dynamicAnimator==null)return;
                var info=animator==null?default(AnimatorStateInfo):animator.GetCurrentAnimatorStateInfo(0);float length=dynamicAnimator!=null?dynamicAnimator.Length:info.length;float elapsed=Mathf.Max(0,time-started);float normalized=length>0?elapsed/length:0;
                if(dynamicAnimator!=null)dynamicAnimator.Sample(elapsed);else{animator.Play(Animator.StringToHash("Base Layer."+state),0,normalized);animator.Update(0);}
                if(idle&&(girlDance||dynamicAnimator==null||dynamicAnimator.HasState("idle"))&&time>=nextIdle)
                {
                    nextIdle=girlDance?nextIdle+interval:time+interval;
                    // GirlAnimator 0x2855E40 alternates the two triggers. The original GF_Default
                    // has no Idle trigger and useMove=false, so it does not wait for clip completion.
                    if(girlDance){Play(nextLeft?"IdleLeft":"IdleRight",time);nextLeft=!nextLeft;}
                    else if((state!=IdleState||!(dynamicAnimator!=null?dynamicAnimator.Loop:info.loop))&&normalized>=1)Play(IdleState,time);
                }
                float delta=Mathf.Max(0,time-passiveLast);passiveLast=time;
                for(int i=0;i<passive.Length;i++)
                {
                    bool active=passive[i].isActiveAndEnabled;
                    if(active)
                    {
                        if(!passiveActive[i]&&!passive[i].KeepStateOnDisable){passiveTimes[i]=0;passive[i].Play(passive[i].NativeDefaultState);}
                        else passiveTimes[i]+=delta;
                        passive[i].Sample(passiveTimes[i]);
                    }
                    passiveActive[i]=active;
                }
                var sprite=Sprite;if(sprite!=previous){previous=sprite;frames++;}
            }
        }
        private readonly Transform parent;private readonly Camera ui;private readonly RawImage image;private readonly GameObject world;private readonly Camera camera;private readonly RenderTexture texture;
        private readonly Actor[] actors=new Actor[3];private readonly List<Actor> decorations=new List<Actor>();
        // GameRoleAnimationPresenter.otherAnimators (+0x70): one entry (possibly null) per ambient other_index slot.
        private readonly List<Actor> others=new List<Actor>();
        public int OtherCount=>others.Count(a=>a!=null);public string OtherNames=>string.Join(",",others.Select(a=>a?.root.name??"-"));public int OtherRequests=>others.Sum(a=>a?.requests??0);
        // PrefabsList.Init 0x2D211D0: group g takes groups[g] consecutive names of game_config.others (OtherPrefabsList = List<List<GameObject>>).
        // TryInstantiateOthers 0x2D13484: destroys the previous others, then for slot i picks OtherPrefabsList[i][others[i]]; a missing group/index leaves a null entry.
        private void TryInstantiateOthers(int[] indices)
        {
            foreach(var old in others)if(old!=null){old.root.SetActive(false);DestroyOwned(old.root);}
            others.Clear();
            for(int i=0;i<indices.Length;i++)
            {
                Actor actor=null;
                string name=null;int offset=0;
                if(stage.groups!=null&&stage.others!=null&&i<stage.groups.Length)
                {
                    for(int g=0;g<i;g++)offset+=stage.groups[g];
                    int index=indices[i];
                    if(index>=0&&index<stage.groups[i]&&offset+index<stage.others.Length)name=stage.others[offset+index];
                }
                if(!string.IsNullOrEmpty(name)&&name!="NoAnimation")
                {
                    var go=RecoveredRoleAssets.Instantiate(stage.bundleMd5,name,world.transform);
                    if(go!=null)
                    {
                        Layer(go);
                        // "_ugoku" prefabs keep their Animator on child 0 (the original adds OtherAnimator there).
                        var holder=name.Contains("_ugoku")&&go.transform.childCount>0?go.transform.GetChild(0).gameObject:go;
                        var dyn=holder.GetComponentInChildren<RecoveredSpriteAnimator>(true)??go.GetComponentInChildren<RecoveredSpriteAnimator>(true);
                        var carrier=go.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r=>r!=null&&r.enabled);var owned=carrier!=null?carrier.GetComponent<RecoveredSpriteAnimator>():null;if(owned!=null)dyn=owned;
                        var native=dyn==null?holder.GetComponentInChildren<Animator>():null;
                        if(dyn!=null||native!=null)
                        {
                            var passive=go.GetComponentsInChildren<RecoveredSpriteAnimator>(true).Where(a=>a!=dyn).ToArray();foreach(var child in passive)child.Play(child.NativeDefaultState);
                            actor=new Actor{root=go,animator=native,dynamicAnimator=dyn,nextIdle=time+idleInterval,passive=passive,passiveTimes=new float[passive.Length],passiveActive=passive.Select(a=>a.isActiveAndEnabled).ToArray(),passiveLast=time};
                            if(dyn!=null)actor.Play(actor.IdleState,time);
                        }
                    }
                }
                others.Add(actor);
            }
            RoleChanges++;
            Debug.Log("[BBPC.Others] t="+time.ToString("0.00")+" other_index=["+string.Join(",",indices)+"] groups=["+(stage.groups==null?"":string.Join(",",stage.groups))+"] -> "+OtherNames);
        }
        // OtherAnimator.SetAnimatorInfo 0x285665C: hit result 2 (miss) selects the *Fail trigger, otherwise *Success, by the note key. Trigger names are leftSuccess/leftFail...;
        // the recovered controllers expose them as state names, so the exact trigger name is tried first, then the snake_case form the BF/boss controllers use.
        private void RefreshOthers(RecoveredStageNote note,HitQuality quality)
        {
            var types=note.OtherTypes;if(types==null)return;
            string key=new[]{"left","down","up","right"}[note.Action.key];bool fail=quality==HitQuality.Miss;
            for(int i=0;i<types.Length&&i<others.Count;i++)
            {
                if(types[i]!=1||others[i]==null)continue;var actor=others[i];
                if(actor.dynamicAnimator==null)continue;
                string exact=key+(fail?"Fail":"Success"),snake=key+(fail?"_fail":"_success");
                if(actor.dynamicAnimator.HasState(exact))actor.Play(exact,time);else if(actor.dynamicAnimator.HasState(snake))actor.Play(snake,time);else actor.requests++;
            }
        }
        private RecoveredRoleSource source;private RecoveredRoleStage stage;private GameObject background;private float time,bpm,idleInterval,cameraStart,cameraDuration;private Vector3 cameraFrom,cameraTo;
        private bool touching,noResult=true;private int currentHoldValue=-1,holdCount;
        private float cameraSizeFrom,cameraSizeTo;
        public int HoldRefreshSkipped {get;private set;}
        public int MissingStates => actors.Sum(a=>a?.dynamicAnimator?.missingStates??0);
        public string BfSprite=>actors[0]?.Sprite?.name;
        public string BossSprite=>actors[1]?.Sprite?.name;
        public int BfIndex {get;private set;}=-1;public int BossIndex {get;private set;}=-1;public int BackgroundIndex {get;private set;}=-1;
        public int CameraChanges {get;private set;}public int RoleChanges {get;private set;}public int BfRequests=>actors[0]?.requests??0;public int BossRequests=>actors[1]?.requests??0;public int BfFrames=>actors[0]?.frames??0;public int BossFrames=>actors[1]?.frames??0;
        // BBPC (VSRacePresenter.Awake 0x280DB6C, S22): Camera.set_orthographicSize(6.5) sobre las camaras de la escena VS; el tamano base queda fijado (sin tween activo).
        public void SetCameraSize(float size){if(stage==null)return;camera.orthographicSize=size;if(cameraDuration<=0)cameraSizeFrom=cameraSizeTo=size;}
        public bool Available=>stage!=null;public string BundleMd5=>stage?.bundleMd5;public string BfName=>actors[0]?.root.name;public string BossName=>actors[1]?.root.name;
        public GameObject BfRoot=>actors[0]?.root;public GameObject BossRoot=>actors[1]?.root;public string BfState=>actors[0]?.state;public string BossState=>actors[1]?.state;public Camera SceneCamera=>camera;
        public string GfName=>actors[2]?.root.name;public string GfState=>actors[2]?.state;public int GfRequests=>actors[2]?.requests??0;public int GfFrames=>actors[2]?.frames??0;
        public Texture2D ProgressTexture(bool light)
        {
            if(stage!=null&&RecoveredDynamicRoles.Contains(stage.bundleMd5))return RecoveredDynamicRoles.ProgressTexture(stage.bundleMd5,light);
            string resource=stage==null?null:light?stage.progressLightResource:stage.progressDarkResource;
            return string.IsNullOrEmpty(resource)?null:Resources.Load<Texture2D>(resource);
        }
        public RecoveredRolePresentation(RecoveredUiTree view,Camera ui)
        {
            this.ui=ui;ui.cullingMask&=~(1<<30);parent=view.Root.transform;
            world=new GameObject("Recovered original scene");world.transform.SetParent(parent,false);
            var cam=new GameObject("Original PlayRoom camera",typeof(Camera));cam.transform.SetParent(world.transform,false);camera=cam.GetComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<30;camera.transform.localPosition=new Vector3(0,0,-10);
            texture=new RenderTexture(828,1792,24,RenderTextureFormat.ARGB32){name="Original PlayRoom portrait"};texture.Create();camera.targetTexture=texture;
            var go=new GameObject("Original scene composite",typeof(RectTransform),typeof(RawImage));go.transform.SetParent(view.Find("Canvas").transform,false);go.transform.SetAsFirstSibling();image=go.GetComponent<RawImage>();image.texture=texture;image.raycastTarget=false;var rt=(RectTransform)go.transform;rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;rt.sizeDelta=Vector2.zero;image.enabled=false;
        }
        public void Open(string sid,string aid,float stageBpm)
        {
            Clear();source=RecoveredRoleAssets.ForStage(sid,aid);if(source==null)return;var config=source.stage;
            stage=config;bpm=stageBpm;time=0;camera.orthographicSize=stage.cameraSize;camera.transform.localPosition=new Vector3(0,0,-10);cameraFrom=cameraTo=camera.transform.localPosition;
            if(stage.cameraPositions!=null){if(stage.cameraSizes==null||stage.cameraSizes.Length!=stage.cameraPositions.Length||stage.cameraSizes.Length==0)throw new InvalidOperationException("Original camera configuration mismatch");camera.transform.localPosition=new Vector3(stage.cameraPositions[0][0],stage.cameraPositions[0][1],-10);camera.orthographicSize=stage.cameraSizes[0];cameraFrom=cameraTo=camera.transform.localPosition;}
            cameraSizeFrom=cameraSizeTo=camera.orthographicSize;cameraDuration=0;
            // SetBpm 0x2D10F9C: smallest beat multiple with duration * minPercentage >= .5 for BPM > 120.
            idleInterval=60/bpm;if(bpm>120)while(idleInterval*.99f<.5f)idleInterval+=60/bpm;
            ChangeActor(0,stage.bfs,0);ChangeActor(1,stage.bosses,0);ChangeActor(2,stage.gfs,0);ChangeBackground(0);image.enabled=true;Sample(0);
        }
        private static void Layer(GameObject go){go.layer=30;foreach(Transform child in go.transform)Layer(child.gameObject);}
        private void ChangeActor(int slot,string[] names,int index)
        {
            if(index<0||names==null||index>=names.Length)return;
            if(slot==0&&own!=null&&InstallOwnBf()){BfIndex=index;return;}
            var old=actors[slot];if(old!=null){old.root.SetActive(false);DestroyOwned(old.root);actors[slot]=null;}
            var go=RecoveredRoleAssets.Instantiate(stage.bundleMd5,names[index],world.transform);InstallActor(slot,go);
            if(slot==0)BfIndex=index;else if(slot==1)BossIndex=index;RoleChanges++;
        }
        // Trial (TrialAnimationPresenter/RestoreEmptyHit, Ghidra): el boss (rol del maker) NO se anima por las notas (VSRefresh solo toca boyAnimator); solo por free_moves[key] = BossAnimator.<Dir>Success (0 left,1 down,2 up,3 right).
        public bool BossManual;
        public void PlayBossKey(int key,float timestamp){if(key<0||key>3||vsSlots==null)return;PlayVs(true,key,false,timestamp/1000f);} // BossAnimator.PlayAnimByKey 0x2883E70 usa los triggers ya intercambiados por SetHorizontalKeyRevers
        // ---- VS 1v1 (VSRoleAnimationPresenter). Los bf/boss del bundle del stage NO se usan: PrefabsList.Init recibe null y las listas son los roles de los jugadores (InitPrefabList 0x2D68364).
        // level11: Roles/{BF,Boss} (moveTransform de la carrera) > RoleDecorContainer (SortingGroup 3) > Role, todo en (0,0) escala 1. RoleDecorBasePart.ReplaceContentFromPrefab 0x2632958 = Instantiate(prefab, Role, false): el rol conserva
        // SU posicion/escala (x ~ +1,3..1,5, lado derecho; los *_ugoku la llevan en el hijo) y el del Boss pasa a la izquierda porque SetRoleMirror(true) 0x2D6A9D4 pone Role.localScale.x = -|x|.
        public sealed class VsSlot{public bool boss,mirror;public Transform root,container,content,role,effects,decors;internal readonly List<Actor> parts=new List<Actor>();}
        private VsSlot[] vsSlots;private int vsGf;
        public Transform SceneRoot=>world.transform;
        public VsSlot Slot(bool boss)=>vsSlots==null?null:vsSlots[boss?1:0];
        // Trial (level36, TrialAnimationPresenter.bfContainer/bossContainer) usa los mismos RoleDecorContainer: InstantiateBossByIndex 0x2ACD618 = UpdateRoleFromPrefab + SetRoleMirror(true).
        public void BeginVsRoles()
        {
            if(stage==null||vsSlots!=null)return;vsSlots=new VsSlot[2];vsGf=0;
            ClearOwnBf();
            for(int i=0;i<2;i++)
            {
                var s=vsSlots[i]=NewSlot(i==1);s.decors.gameObject.SetActive(false);if(i==1)s.role.localScale=s.decors.localScale=new Vector3(-1,1,1);
                var old=actors[i];if(old==null)continue;old.root.SetActive(false);DestroyOwned(old.root);actors[i]=null;
            }
        }
        private VsSlot NewSlot(bool boss)
        {
            var s=new VsSlot{boss=boss};s.root=Child(world.transform,boss?"Boss":"BF");s.container=Child(s.root,"RoleDecorContainer");s.container.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>().sortingOrder=3;
            s.content=Child(s.container,"Content");s.role=Child(s.content,"Role");s.effects=Child(s.root,"UnderAttack");s.decors=Child(s.content,"Decors");return s;
        }
        // ---- Cancion normal: GameRoleAnimationPresenter.InstantiateBfByIndex 0x2D0EC3C. Con asset_flag SupportCustomBF y un BF equipado que no es el de por defecto, el BF es SIEMPRE el equipado (en cada bf_index)
        // y lleva sus decoraciones. level24: Roles/BF/RoleDecorContainerBF, SortingGroup 3. SetDecorAnimEnabled(false) apaga el Animator de cada decoracion: se quedan quietas en el sprite del prefab.
        private VsSlot ownSlot;private RecoveredRoleDecors.OwnBf own;
        public void SetOwnBf(RecoveredRoleDecors.OwnBf bf){if(stage==null||vsSlots!=null||bf==null)return;own=bf;InstallOwnBf();}
        private bool InstallOwnBf()
        {
            if(ownSlot==null)ownSlot=NewSlot(false);
            var go=RecoveredDynamicRoles.InstantiateRole(own.md5,"bf_play",ownSlot.role);if(go==null){Debug.LogWarning("[BBPC.OwnBf] "+own.rid+" sin prefab bf_play: BF de la cancion");ClearOwnBf();return false;}
            var old=actors[0];if(old!=null){old.root.SetActive(false);DestroyOwned(old.root);actors[0]=null;}
            InstallActor(0,go);AddDecors(ownSlot,actors[0],own.decors,false);RoleChanges++;return true;
        }
        private void ClearOwnBf(){own=null;if(ownSlot==null)return;ownSlot.parts.Clear();ownSlot.root.gameObject.SetActive(false);DestroyOwned(ownSlot.root.gameObject);ownSlot=null;}
        private static Transform Child(Transform parent,string name){var go=new GameObject(name);go.layer=30;go.transform.SetParent(parent,false);return go.transform;}
        // InstantiateBfByIndex / InstantiateBossByIndex: sin prefab -> Resources RolePrefabs/BF/BF_Default.
        public bool SetVsRole(bool boss,string md5)
        {
            var s=Slot(boss);if(s==null)return false;int slot=boss?1:0;var go=string.IsNullOrEmpty(md5)?null:RecoveredDynamicRoles.InstantiateRole(md5,"bf_play",s.role);bool own=go!=null;
            if(go==null){var pf=Resources.Load<GameObject>(RecoveredRoleAssets.PrefabResource(RecoveredSkinPreview.DefaultBfBundle,"BF_Default"));if(pf!=null)go=UnityEngine.Object.Instantiate(pf,s.role,false);}
            if(go==null)return false;var old=actors[slot];if(old!=null){old.root.SetActive(false);DestroyOwned(old.root);actors[slot]=null;}
            InstallActor(slot,go);if(s.mirror)Flip(go);RoleChanges++;return own;
        }
        // ---- Decoraciones del rol (VSRoleAnimationPresenter.UpdateDecorAsset 0x2D69F2C -> RoleDecorContainer.UpdateDecorFromPrefabWithAnchors 0x2D6CA14). level11/level36: Content > {Role, Decors > CenterTop (2), LeftBottom (7), RightBottom (9)}, todo en 0 y escala 1.
        // Decors se espeja con el rol (SetDecorMirror 0x2D6AB2C) y en la carrera lleva la misma escala/posicion (RaceComponent.resetTrans[1]); en el cruce de carriles solo gira el rol. VSRoleAnimationPresenter.Start 0x2D691FC las deja apagadas; SetCanvasEnable(true) las enciende.
        public void SetVsDecors(bool boss,List<RecoveredRoleDecors.Part> parts)
        {
            var s=Slot(boss);if(s!=null)AddDecors(s,actors[boss?1:0],parts,true);
        }
        private void AddDecors(VsSlot s,Actor owner,List<RecoveredRoleDecors.Part> parts,bool animated)
        {
            foreach(var a in s.parts){a.root.SetActive(false);DestroyOwned(a.root);}s.parts.Clear();
            if(parts==null||owner==null)return;var center=Pivot(owner.root).localPosition;
            foreach(var p in parts)
            {
                var go=RecoveredDynamicRoles.InstantiateRole(p.md5,p.prefab,s.decors);if(go==null){Debug.LogWarning("[BBPC.Decor] sin prefab "+p.prefab+" en "+p.id);continue;}
                Layer(go);go.transform.localPosition=new Vector3(center.x+p.anchor.x,center.y+p.anchor.y,0); // UpdateLocalPosition 0x26348FC: escribe la posicion del propio objeto
                var sr=go.GetComponentInChildren<SpriteRenderer>();if(sr!=null)sr.sortingOrder=p.order; // UpdateSpriteRenderer 0x263461C
                if(!animated){s.parts.Add(new Actor{root=go,location=p.location});continue;}
                // PlayIdleIfNeed 0x2634B34, al ritmo del idle del rol: decoracion (PlayWithBpm) relanza Idle al terminar el clip; GF -> GirlAnimator alterna IdleLeft/IdleRight.
                var an=go.GetComponentInChildren<RecoveredSpriteAnimator>(true);var part=new Actor{root=go,location=p.location,dynamicAnimator=an,nextIdle=time+idleInterval,girlDance=an!=null&&p.girl&&an.HasState("IdleLeft")&&an.HasState("IdleRight")&&!an.HasState("idle"),passiveLast=time};
                part.Play(part.girlDance?"IdleLeft":part.IdleState,time);s.parts.Add(part);
            }
        }
        public void ShowVsDecors(bool on){if(vsSlots==null)return;foreach(var s in vsSlots)if(s.decors.gameObject.activeSelf!=on)s.decors.gameObject.SetActive(on);}
        // RoleDecorBasePart.FindAnimationPivotTransform 0x2632B38: *_ugoku -> primer hijo.
        public static Transform Pivot(GameObject role)=>role.name.Contains("_ugoku")&&role.transform.childCount>0?role.transform.GetChild(0):role.transform;
        private static void Flip(GameObject role){var t=Pivot(role);var v=t.localScale;v.x=-v.x;t.localScale=v;}
        // BoyAnimator.SwitchSpriteRender(mirror) 0x28552BC al cruzarse en la carrera.
        public void SetVsMirror(bool status){if(vsSlots==null)return;for(int i=0;i<2;i++)if(vsSlots[i].mirror!=status){vsSlots[i].mirror=status;if(actors[i]!=null)Flip(actors[i].root);}}
        // RaceComponent.SetScaleAndPosition 0x280E388 (temporada de carrera): Role y los nodos de efectos.
        public void SetVsRace(Vector2 position,float scale){if(vsSlots==null)return;foreach(var s in vsSlots){float x=s.boss?-1f:1f;s.role.localPosition=s.decors.localPosition=s.effects.localPosition=new Vector3(position.x*x,position.y,0);s.role.localScale=s.decors.localScale=new Vector3(scale*x,scale,scale);s.effects.localScale=Vector3.one*scale;}}
        // Efectos sobre un rol: fuera del nodo Role (que esta escalado/espejado).
        public static Transform EffectParent(GameObject role){for(var t=role.transform.parent;t!=null;t=t.parent)if(t.name=="RoleDecorContainer")return t.parent;return role.transform.parent!=null?role.transform.parent:role.transform;}
        // RoleDecorBasePart.GetVSInfoPosition(top) 0x2632BD0: x del pivote, borde superior del sprite.
        public bool VsInfoPosition(bool boss,out Vector3 position)
        {
            position=Vector3.zero;var a=actors[boss?1:0];if(vsSlots==null||a==null)return false;var p=Pivot(a.root);var r=p.GetComponentInChildren<SpriteRenderer>();if(r==null)return false;
            position=new Vector3(p.position.x,r.bounds.max.y,0);
            // VSBattlerInfoText.ResetPosition 0x2A1FA64: con decoracion en CenterTop (HaveValidTopDecor) la altura es la del borde superior de esa decoracion. Se calcula con el sprite: Decors puede seguir apagado.
            var top=Slot(boss).parts.Find(x=>x.location==2);var ts=top!=null&&top.root!=null?top.root.GetComponentInChildren<SpriteRenderer>(true):null;
            if(ts!=null&&ts.sprite!=null){var b=ts.sprite.bounds;var m=ts.transform.localToWorldMatrix;position.y=Mathf.Max(m.MultiplyPoint3x4(new Vector3(b.center.x,b.max.y,0)).y,m.MultiplyPoint3x4(new Vector3(b.center.x,b.min.y,0)).y);}
            return true;
        }
        // RoleDecorMirrorPresenter.SetDecorMirrorWithEffect / SetRoleMirror: el Boss (Role en espejo) y el BF tras cruzarse usan las animaciones izquierda/derecha intercambiadas (SetHorizontalKeyRevers).
        private void PlayVs(bool boss,int key,bool miss,float at)
        {
            var s=Slot(boss);if(s.boss!=s.mirror&&(key==0||key==3))key=3-key;actors[boss?1:0]?.Play(new[]{"left","down","up","right"}[key]+(miss?"_fail":"_success"),at);
        }
        // El rol recien puesto hace la animacion del golpe (TrySwitchRole va antes que RefreshWith).
        public void PlayVsHit(bool boss,int key,bool miss=false){if(vsSlots!=null&&key>=0&&key<4)PlayVs(boss,key,miss,time);}
        private void InstallActor(int slot,GameObject go)
        {
            if(go!=null)
            {
                Layer(go);var animator=go.GetComponentInChildren<Animator>();var dynamicAnimator=go.GetComponentInChildren<RecoveredSpriteAnimator>(true);
                // The rendered character may sit on a child of a wrapper rig (Peace's boss is a
                // floating "fly" wrapper whose child carries the sprite and the reaction
                // controller set). Dispatch role animations to the animator that owns the
                // rendered sprite so the reaction states reach the character; the wrapper's
                // own animator stays sampled as a passive controller.
                var carrier=go.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r=>r!=null&&r.enabled);
                var owned=carrier!=null?carrier.GetComponent<RecoveredSpriteAnimator>():null;
                if(owned!=null)dynamicAnimator=owned;
                // A role prefab whose Animator has no controller (e.g. bf_start, gf_undertale_star_thunder) is a static sprite in Unity: BoyAnimator/GirlAnimator/BossAnimator
                // calls on an Animator without controller do nothing, so it is shown still instead of failing the stage.
                if(animator!=null&&animator.runtimeAnimatorController==null&&dynamicAnimator==null)animator=null;
                if(animator!=null)animator.Update(0);
                // GirlAnimator alternates the two idle triggers. Detect the recovered controller family,
                // rather than restricting the behavior to the single shared GF_Default prefab name.
                bool dance=slot==2&&(animator==null&&dynamicAnimator==null?false:dynamicAnimator!=null?dynamicAnimator.HasState("IdleLeft")&&dynamicAnimator.HasState("IdleRight")&&!dynamicAnimator.HasState("idle"):
                    animator.HasState(0,Animator.StringToHash("Base Layer.IdleLeft"))&&animator.HasState(0,Animator.StringToHash("Base Layer.IdleRight")));
                var passive=go.GetComponentsInChildren<RecoveredSpriteAnimator>(true).Where(a=>a!=dynamicAnimator).ToArray();
                foreach(var child in passive)child.Play(child.NativeDefaultState);
                actors[slot]=new Actor{root=go,animator=animator,dynamicAnimator=dynamicAnimator,nextIdle=time+(dance?60/bpm:idleInterval),girlDance=dance,nextLeft=false,passive=passive,passiveTimes=new float[passive.Length],passiveActive=passive.Select(a=>a.isActiveAndEnabled).ToArray(),passiveLast=time};
                actors[slot].Play(dance?"IdleLeft":actors[slot].IdleState,time);
            }
        }
        private void ChangeBackground(int index)
        {
            if(index<0||stage.bgs==null||index>=stage.bgs.Length)return;
            decorations.Clear();if(background!=null){background.SetActive(false);DestroyOwned(background);}
            background=RecoveredRoleAssets.Instantiate(stage.bundleMd5,stage.bgs[index],world.transform);BackgroundIndex=index;RoleChanges++;
            if(background!=null)RecoveredBgVideo.Attach(source,stage.bgs[index],background);
            if(background!=null){Layer(background);foreach(var animator in background.GetComponentsInChildren<Animator>()){animator.Update(0);var name=animator.GetCurrentAnimatorStateInfo(0);var controller=Array.Find(source.controllers,c=>c.states.Length==1&&animator.runtimeAnimatorController.name.StartsWith("controller-")&&animator.HasState(0,Animator.StringToHash("Base Layer."+c.states[0].name)));if(controller==null)continue;/* animator without a recovered controller (fallback prefab): it stays as authored, static */var actor=new Actor{root=animator.gameObject,animator=animator};actor.Play(controller.states[0].name,time);decorations.Add(actor);}}
            if(background!=null)foreach(var animator in background.GetComponentsInChildren<RecoveredSpriteAnimator>(true)){var actor=new Actor{root=animator.gameObject,dynamicAnimator=animator};actor.Play(animator.DefaultState,time);decorations.Add(actor);}
        }
        // 3v3 (IN 1040 switches[].next_bg): el fondo viene de OTRO bundle (resource md5/url, prefab = name) ya preparado con RecoveredDynamicRoles.PrepareRole(...,"PREFAB:<name>").
        public bool SwitchBackground(string md5,string prefab)
        {
            var go=CreateBackground(md5,prefab);if(go==null)return false;ShowBackground(go);return true;
        }
        public GameObject CreateBackground(string md5,string prefab){var go=RecoveredDynamicRoles.InstantiateRole(md5,prefab,world.transform);if(go!=null){Layer(go);go.SetActive(false);}return go;}
        public void ShowBackground(GameObject go)
        {
            if(go==null)return;decorations.Clear();if(background!=null&&background!=go){background.SetActive(false);DestroyOwned(background);}
            background=go;go.SetActive(true);RoleChanges++;
            foreach(var animator in go.GetComponentsInChildren<RecoveredSpriteAnimator>(true)){var actor=new Actor{root=animator.gameObject,dynamicAnimator=animator};actor.Play(animator.DefaultState,time);decorations.Add(actor);}
        }
        public void Apply(RecoveredAmbient ambient)
        {
            if(stage==null)return;time=Mathf.Max(time,ambient.ts/1000f);
            // ChangeCameraOrRoles 0x2D17640 L2845: roles are instantiated only when bf, gf AND boss indices are all >=0.
            // VS (VSPlayRoomPresenter.ChangeCameraOrRoles): solo camara, TryInstantiateGf y TryInstantiateBg; los indices bf/boss del ambient no tocan los roles de los jugadores.
            if(vsSlots!=null){if(ambient.gf_index>=0&&ambient.gf_index!=vsGf){vsGf=ambient.gf_index;ChangeActor(2,stage.gfs,ambient.gf_index);}}
            else if(ambient.bf_index>=0&&ambient.gf_index>=0&&ambient.boss_index>=0)
            {
                ChangeActor(0,stage.bfs,ambient.bf_index);
                ChangeActor(1,stage.bosses,ambient.boss_index);
                ChangeActor(2,stage.gfs,ambient.gf_index);
            }
            if(ambient.background_index>=0)ChangeBackground(ambient.background_index);
            if(ambient.other_index!=null)TryInstantiateOthers(ambient.other_index);
            int index=ambient.camera_turn_type;
            if(index>=0&&(stage.cameraPositions!=null?index<stage.cameraPositions.Length:index<=2))
            {
                cameraFrom=camera.transform.localPosition;cameraSizeFrom=camera.orthographicSize;cameraStart=ambient.ts/1000f;
                if(stage.cameraPositions!=null){cameraTo=new Vector3(stage.cameraPositions[index][0],stage.cameraPositions[index][1],-10);cameraSizeTo=stage.cameraSizes[index];cameraDuration=ambient.camera_move_time/1000f;}
                else{cameraTo=new Vector3(index==1?-1:index==2?1:0,0,-10);cameraSizeTo=camera.orthographicSize;cameraDuration=.5f;}
                if(cameraDuration<=0){camera.transform.localPosition=cameraTo;camera.orthographicSize=cameraSizeTo;}
                CameraChanges++;
            } // InitConfig/InitCameraByConfig/ChangeCamera ELF 0x2D0DCDC / 0x2D0E1B4 / 0x2D0E400.
        }
        public void Judged(RecoveredStageNote note,HitQuality quality,float timestamp)
        {
            if(stage==null)return;
            // RefreshWith ELF 0x2D116A4: human holds alternate refreshes while isTouch is set.
            // This gates presentation only; all accepted head/checkpoint/results still reach the ledger and HUD.
            if(!note.Hold){noResult=true;currentHoldValue=-1;}
            else if(note.Human)
            {
                if(!touching){noResult=true;currentHoldValue=-1;}
                if(noResult){noResult=false;holdCount=0;currentHoldValue=note.Action.key;}
                if(currentHoldValue!=note.Action.key&&currentHoldValue!=-1){HoldRefreshSkipped++;return;}
                if((holdCount&1)!=0){holdCount++;HoldRefreshSkipped++;return;}
                holdCount=1;
            }
            if(vsSlots!=null){time=timestamp/1000f;if(!(BossManual&&note.Action.hit_type!=2))PlayVs(note.Action.hit_type!=2,note.Action.key,quality==HitQuality.Miss,time);return;} // VSRefresh 0x2D6C070: el lado de la nota, no el role_animation_type del ambient
            time=timestamp/1000f;int role=note.RoleAnimation;string direction=new[]{"left","down","up","right"}[note.Action.key];string state=direction+(quality==HitQuality.Miss?"_fail":"_success");
            if(role==0||role==2||role==6||role==7)actors[0]?.Play(state,time);
            if(!BossManual&&(role==0||role==1||role==5||role==7))actors[1]?.Play(state,time);
            if(role==4||role==5||role==6||role==7)actors[2]?.Play(state,time);
            RefreshOthers(note,quality);
        }
        // Original finger handlers set isTouch AFTER dispatching JudgeTouchInfos (0x2D23624/0x2D23C8C).
        // Keep their latch semantics, including release order; keyboard and mouse use the same path.
        public void InputSampled(LaneContact contact)
        {if(contact.Ended)touching=false;else if(contact.Phase==LaneInputPhase.Began)touching=true;}
        // La camara del stage se dibuja aqui mismo: lo que dependa del sprite de este fotograma (RoleEntryAnim.LateUpdate -> DealTransfer) tiene que escribirse antes, no en un LateUpdate posterior.
        internal event System.Action BeforeRender;
        public void Sample(float timestamp,bool render=true)
        {
            if(stage==null)return;time=Mathf.Max(0,timestamp/1000f);
            foreach(var actor in actors)actor?.Sample(time,actor.girlDance?60/bpm:idleInterval,true);foreach(var actor in decorations)actor.Sample(time,idleInterval,false);foreach(var actor in others)actor?.Sample(time,idleInterval,true);if(vsSlots!=null)foreach(var s in vsSlots)if(s.decors.gameObject.activeSelf)foreach(var part in s.parts)part.Sample(time,idleInterval,true);
            if(cameraDuration>0){float t=Mathf.Clamp01((time-cameraStart)/cameraDuration);camera.transform.localPosition=Vector3.LerpUnclamped(cameraFrom,cameraTo,t*(2-t));camera.orthographicSize=Mathf.LerpUnclamped(cameraSizeFrom,cameraSizeTo,t*(2-t));if(t>=1)cameraDuration=0;} // BBPC: GameCameraPresenter.ChangeCamera es un DOMove/DOOrthoSize de un solo disparo (0x2D0E400): al terminar no sigue escribiendo el tamano (antes pisaba el pulso de IntenseChasing).
            camera.scene=ui.scene;if(render){BeforeRender?.Invoke();camera.Render();}
        }
        private static void DestroyOwned(UnityEngine.Object instance)
        {if(instance==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(instance);else UnityEngine.Object.DestroyImmediate(instance);}
        public void Clear()
        {
            for(int i=0;i<actors.Length;i++){if(actors[i]!=null){actors[i].root.SetActive(false);DestroyOwned(actors[i].root);}actors[i]=null;}
            foreach(var old in others)if(old!=null){old.root.SetActive(false);DestroyOwned(old.root);}others.Clear();
            if(vsSlots!=null){foreach(var s in vsSlots){s.parts.Clear();if(s.root!=null)DestroyOwned(s.root.gameObject);}vsSlots=null;}
            ClearOwnBf();
            if(background!=null){background.SetActive(false);DestroyOwned(background);}decorations.Clear();background=null;stage=null;image.enabled=false;BfIndex=BossIndex=BackgroundIndex=-1;CameraChanges=RoleChanges=0;
            touching=false;noResult=true;currentHoldValue=-1;holdCount=0;HoldRefreshSkipped=0;
        }
        public void Dispose(){Clear();DestroyOwned(world);DestroyOwned(image.gameObject);texture.Release();DestroyOwned(texture);}
    }
}
