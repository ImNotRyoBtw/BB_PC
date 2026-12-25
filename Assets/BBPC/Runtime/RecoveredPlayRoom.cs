using System;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    [Serializable] public sealed class RecoveredNoteBindings { public string[] heads,trails,tails,judgements,digits,digitObjects;public string combo; }
    public enum RecoveredPlayState { Closed,Prepared,Countdown,Playing,Paused,Dead,Results }
    public sealed class RecoveredPlayRoom : MonoBehaviour
    {
        public RecoveredUiTree View {get;private set;}
        public RecoveredUiData Data {get;private set;}
        public RecoveredUiData GameplayData => gameplay;
        public RecoveredAudioPlayback Audio {get;private set;}
        public WindowsLaneInput InputSource {get;private set;}
        public PreparedTutorial Content {get;private set;}
        public RecoveredStageSession Session {get;private set;}
        public RecoveredStageResult Result {get;private set;}
        public string RoundId {get;private set;}
        public bool UsedLocalRevive {get;private set;}
        public Func<bool> IsVip;private int vipRevives;
        public bool BotplayEnabled {get;set;}
        public bool UsedBotplay {get;private set;}
        private RecoveredStageReplay botplay;
        public int StageDifficulty {get;private set;}
        public Text ResultDifficultyText=>resultHeader.Find("DifficultyImg").GetComponentInChildren<Text>(true);
        public RecoveredUiTree ResultView {get;private set;}
        // The result-room header subtree (ResultHead) carries the observed reward widgets:
        // GetDiamonds, SlidingRewardBar, GetMoreButton. The Windows result panel drives them.
        public RecoveredUiTree ResultHeader => resultHeader;
        public Action ReturnToMenu,ResultsShown;
        // Offline deterministic replay only. Hardware input keeps the live audio clock.
        public Action<float> BeforeSessionUpdate;
        // Observador de entrada (batalla de sala: la pulsacion cruda se manda al rival por UDP).
        public Action<LaneContact,float> InputObserved;
        public Action<RecoveredPlayState> StateChanged;
        public RecoveredPlayState State {get;private set;}
        public RecoveredStageOverlays Overlays {get;private set;}
        public RecoveredCountdown Countdown {get;private set;}
        public RecoveredNoteEffects Effects {get;private set;}
        public RecoveredJudgementFeedback Feedback {get;private set;}
        public RecoveredRolePresentation Roles {get;private set;}
        public int? NextSandboxExtra;
        private double lastCountdownTime;
        private bool resuming;
        private void SetState(RecoveredPlayState state){State=state;StateChanged?.Invoke(state);}
        public bool IsLocalSandbox => Session!=null&&Session.Health.Sandbox;
        public Action<string> Replay;
        public int LastInputKey {get;private set;}=-1;
        public LaneInputPhase LastInputPhase {get;private set;}
        public int CreatedViews {get;private set;}
        private RecoveredUiData gameplay;
        private readonly HashSet<RecoveredStageNote> holdFx=new HashSet<RecoveredStageNote>();private RecoveredNoteBindings bindings;private RecoveredGamePad.Skin skin;
        private bool started;private RecoveredUiTree resultHeader;private UnityEngine.UI.Text localSummary;
        private readonly List<Coroutine> resultStarPulses=new List<Coroutine>();
        private readonly Dictionary<RecoveredStageNote,RecoveredUiTree> live=new Dictionary<RecoveredStageNote,RecoveredUiTree>();
        private readonly Queue<RecoveredUiTree> taps=new Queue<RecoveredUiTree>(),holds=new Queue<RecoveredUiTree>();
        private static readonly float[] lanes={-302,-100,100,302};
        public void Initialize(Camera camera)
        {
            if(View!=null)return;
            Data=JsonUtility.FromJson<RecoveredUiData>(Resources.Load<TextAsset>("Recovered606/playroom").text);
            gameplay=JsonUtility.FromJson<RecoveredUiData>(Resources.Load<TextAsset>("Recovered606/gameplay").text);
            bindings=JsonUtility.FromJson<RecoveredNoteBindings>(Resources.Load<TextAsset>("Recovered606/note-bindings").text);
            View=RecoveredUiBuilder.Build(Data,Data.scenes[0],transform,camera);
            ResultView=RecoveredUiBuilder.Build(gameplay,Array.Find(gameplay.scenes,x=>x.name=="ResultRoom"),transform,camera);
            var content=ResultView.Find("Content").GetComponent<RectTransform>();
            resultHeader=RecoveredUiBuilder.Build(gameplay,Array.Find(gameplay.scenes,x=>x.name=="ResultHead"),content,camera);
            var header=resultHeader.Find("ResultHeadView").GetComponent<RectTransform>();
            // EnhancedScroller's original cell is placed in the recovered ScrollRect, with its own authored height.
            content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);content.sizeDelta=new Vector2(0,header.sizeDelta.y);content.anchoredPosition=Vector2.zero;
            header.anchorMin=header.anchorMax=new Vector2(.5f,1);header.pivot=new Vector2(.5f,1);header.anchoredPosition=Vector2.zero;
            foreach(var name in new[]{"RecordImg","GetDiaImage"})Hide(resultHeader,name);
            foreach(var name in new[]{"PageUpButton"})Hide(ResultView,name);
            var summaryObject=new GameObject("WindowsLocalSummary",typeof(RectTransform),typeof(Text));summaryObject.transform.SetParent(ResultView.Find("DownUI").transform,false);localSummary=summaryObject.GetComponent<Text>();localSummary.font=ResultDifficultyText.font;localSummary.fontSize=24;localSummary.color=new Color(.8f,.8f,.8f,1);localSummary.alignment=TextAnchor.MiddleCenter;localSummary.raycastTarget=false;localSummary.resizeTextForBestFit=true;localSummary.resizeTextMinSize=16;localSummary.resizeTextMaxSize=24;
            var sr=summaryObject.GetComponent<RectTransform>();sr.anchorMin=sr.anchorMax=new Vector2(.5f,0);sr.pivot=new Vector2(.5f,0);sr.anchoredPosition=new Vector2(0,160);sr.sizeDelta=new Vector2(740,48);
            Wire(ResultView,"HomeButton",()=>ReturnToMenu?.Invoke());Wire(ResultView,"ReplayButton",()=>{if(Content!=null)Replay?.Invoke(Content.Definition.variant);});
            Roles=new RecoveredRolePresentation(View,camera);
            Effects=new RecoveredNoteEffects(View);Feedback=new RecoveredJudgementFeedback(View,gameplay,bindings);
            Audio=gameObject.AddComponent<RecoveredAudioPlayback>();Audio.Initialize();
            var effectSource=gameObject.AddComponent<AudioSource>();effectSource.playOnAwake=false;
            Overlays=new RecoveredStageOverlays(View,ResultView,camera,effectSource);Overlays.Pause=Pause;Overlays.Resume=()=>{if(State==RecoveredPlayState.Prepared)StartPreparedPlayback();else Resume();};Overlays.Retry=()=>{if(Content!=null){RecoveredWebSocket.SetLocation(1,2,"");/* GameStageController.ProcessRestartHandler (0x2D1E1E8): ChangeLocation(MainFree, Loading) */Replay?.Invoke(Content.Definition.variant);}};Overlays.Exit=()=>ReturnToMenu?.Invoke();Overlays.Abort=()=>{if(State==RecoveredPlayState.Dead)ShowResult(Session.Summary());};
            // Revive del original (GameStageController): VIP (<=3/partida, ReviveTimesCount), usos gratis locales (STARTER_PACK_REVIVE_TIMES) o anuncio (no existe en PC: boton sin accion).
            Overlays.IsVip=()=>IsVip!=null&&IsVip();Overlays.VipAvailable=()=>IsVip!=null&&IsVip()&&vipRevives<3;
            Overlays.FreeTimes=()=>PlayerPrefs.GetInt("STARTER_PACK_REVIVE_TIMES",0);
            Overlays.Revived=mode=>{
                if(State!=RecoveredPlayState.Dead)return;
                if(mode==0)UsedLocalRevive=true; // revive gratis de validacion: nunca reporta
                else if(mode==2)vipRevives++;
                else PlayerPrefs.SetInt("STARTER_PACK_REVIVE_TIMES",Math.Max(0,PlayerPrefs.GetInt("STARTER_PACK_REVIVE_TIMES",0)-1)); // FreeReviveTimesContinueButtonClicked 0x2D1CFB0: descuento local
                Session.ReviveLocally();Text(View,"HPCountLabel",Session.Score.Blood+"/"+Session.Score.CurrentMaxBlood);
                // Original: Increase + SetStage(1) + ShowPauseNode; sigue en pausa hasta que el jugador pulsa continuar (luego 3-2-1).
                Overlays.ShowPaused(true);SetState(RecoveredPlayState.Paused);
            };
            InputSource=gameObject.AddComponent<WindowsLaneInput>();InputSource.ViewportCamera=camera;InputSource.ReadPlayingTime=()=>Audio.Clock.PlayingTime();
            InputSource.Sample=contact=>
            {
                SampleInput(contact,Audio.Clock.PlayingTime());
            };
            foreach(var name in new[]{"StartButton","FPS"})Hide(View,name);
            Hide(View,"ResultImage");Hide(View,"ResultNodes");
            foreach(var pair in View.Objects)if(pair.Value.TryGetComponent<Button>(out var button))button.interactable=false;
            View.Root.SetActive(false);ResultView.Root.SetActive(false);
        }
        // Partida VS de sala: el HUD de freeplay (Health/Score/Time) se sustituye por el de OnlineVSPlayRoom (RecoveredVsHud) y no se muestra la pantalla de resultados de freeplay.
        public bool VsMode {get;private set;}
        public void SetVsMode(bool on){VsMode=on;if(on&&Roles!=null)Roles.PlayType=0;if(Audio!=null)Audio.PauseOnFocusLoss=!on; /* partidas online (sala privada, 3v3, BossFight, WorldBoss, Trial): no se pausan al minimizar; freeplay si */if(Overlays!=null)Overlays.NoPause=on;if(InputSource!=null)InputSource.KeepReadingOnFocus=on;if(on&&State==RecoveredPlayState.Prepared&&Overlays!=null)Overlays.Hide();/* el icono de inicio es del startButton de freeplay (level2:70): en todos los modos online arranca el servidor */if(!on){HideRivalNotes=RemoteRivalAnim=null;hiddenCpu.Clear();}foreach(var n in new[]{"Health","Score","Time"}){var g=View.Find(n);if(g!=null)g.SetActive(!on);}}
        private static void Hide(RecoveredUiTree tree,string name){var go=tree.Find(name);if(go!=null)go.SetActive(false);}
        public void SampleInput(LaneContact contact,float time)
        {
            LastInputKey=contact.Key;LastInputPhase=contact.Phase;
            if(State!=RecoveredPlayState.Playing||!Audio.Playing||Session==null)return;
            bool began=contact.Phase==LaneInputPhase.Began;int key=contact.Key;InputObserved?.Invoke(contact,time);Session.Input(contact,time);
            // Efecto de tecla: TouchingSingleHitKeyState.DidEnter 0x2D35024 en cada nota simple acertada (tambien con el dedo ya apoyado) y TouchingValid 0x2D3519C al pulsar en vacio; TouchingLineHit (cabeza de hold, 0x2D34EA4) no lo reproduce, solo el bucle del hold.
            if(Session!=null&&(Session.InputHit==1||(began&&Session.InputHit!=2)))Effects.Press(key);
            Roles.InputSampled(contact);
        }
        private static void Wire(RecoveredUiTree tree,string name,Action action){var b=tree.Find(name)?.GetComponent<Button>();if(b!=null){b.interactable=true;b.onClick.AddListener(()=>action());}}
        private static void Text(RecoveredUiTree tree,string name,string value){var text=tree.Find(name)?.GetComponent<Text>();if(text!=null)text.text=value;}
        public RecoveredRoleDecors.OwnBf OwnBf; // BF equipado de la cancion en curso; PrepareRemoteStageCore lo pone antes de Open
        public bool StageProgressIcons=true; // PlayRoomTime.Start 0x2CFEA2C: los iconos de progreso propios de la cancion solo con MatchUserTs (user_ts impar); si no, los cascos por defecto.
        private Texture2D StageIcon(bool light)=>StageProgressIcons?Roles.ProgressTexture(light):null;
        public int? CustomTips; // asset_flag de la cancion para el aviso Custom BF/GF; null = sin aviso (tutorial). Lo consume Open.
        public RecoveredRoleDecors.OwnBf OwnGf; // GF equipada, igual
        public void Open(PreparedTutorial content)
        {
            if(content==null||View==null)throw new InvalidOperationException("PlayRoom not prepared");
            long kOpen=RecoveredHitchDiag.Mark(),kS=kOpen;RecoveredSoundManager.StopBGM(); // LoadingPresenter.StopBGM (0x2C73230)
            BeforeSessionUpdate=null;Content=content;Result=null;RoundId=Guid.NewGuid().ToString("D");UsedLocalRevive=false;vipRevives=0;
            StageDifficulty=content.Definition.variant=="elastic"?SongCatalog.Read<SongMetadata>(Resources.Load<TextAsset>("LocalStages606/stage").text).CurrentDifficulty:Math.Max(1,Math.Min(8,content.Definition.difficulty));ResultView.Root.SetActive(false);View.Root.SetActive(true);
            float duration=content.Definition.declaredDurationMs>0?content.Definition.declaredDurationMs:content.Chart.total_time>0?content.Chart.total_time:(long)(content.Audio.length*1000f);
            var health=NextSandboxExtra.HasValue?RecoveredHealth.LocalSandbox(content.Definition.hp,NextSandboxExtra.Value):RecoveredHealth.Stage(content.Definition.hp);NextSandboxExtra=null;
            RecoveredHitchDiag.Cost("PlayRoom.Open.setup(stage.json,views)",kS);kS=RecoveredHitchDiag.Mark();
            Session=new RecoveredStageSession(content.Chart,duration,content.Definition.playType,health);RecoveredHitchDiag.Cost("PlayRoom.Open.new Session",kS);kS=RecoveredHitchDiag.Mark();
            UsedBotplay=BotplayEnabled;
            botplay=BotplayEnabled?new RecoveredStageReplay(Session,new PersistentLaneInput(),SampleInput):null;
            Session.Spawn=Spawn;Session.Position=Position;Session.Recycle=Recycle;Session.Judged=Judged;Session.Ended=ShowResult;Session.Died=ShowDeath;Session.ComboIncreased=Effects.ComboIncreased;Effects.Clear();skin=RecoveredGamePad.Current;Effects.ApplySkin(skin);Feedback.Reset();
            kS=RecoveredHitchDiag.Mark();Roles.Open(content.Definition.sid,content.Definition.aid,content.Chart.bpm);Roles.SetOwnBf(OwnBf);Roles.SetOwnGf(OwnGf);Roles.PlayType=VsMode?0:content.Definition.playType;Overlays.Prompt=content.Definition.playType==1||content.Definition.playType==2;Session.Ambient=Roles.Apply;RecoveredHitchDiag.Cost("PlayRoom.Open.Roles.Open",kS);kS=RecoveredHitchDiag.Mark();
            PrewarmNoteViews();RecoveredHitchDiag.Cost("PlayRoom.Open.PrewarmNoteViews",kS);kS=RecoveredHitchDiag.Mark();Session.ComponentsUpdate(0);Session.LateUpdate(0);Roles.Sample(0);RecoveredHitchDiag.Cost("PlayRoom.Open.firstUpdate+Roles.Sample",kS);kS=RecoveredHitchDiag.Mark();
            Text(View,"ScoreNumLabel","0");var scoreLabel=View.Find("ScoreNumLabel").GetComponent<Text>();if(scoreLabel.preferredHeight>scoreLabel.rectTransform.rect.height)scoreLabel.verticalOverflow=VerticalWrapMode.Overflow; // Windows reimported font metrics; keep original font, size and anchors.
            Text(View,"HPCountLabel",Session.Score.Blood+"/"+Session.Score.CurrentMaxBlood);View.Find("HPCountLabel")?.SetActive(true);
            Feedback.Reset();Hide(View,"DebugSpeedSlider");Hide(View,"TouchTracks");Hide(View,"FPS");Audio.Prepare(content.Audio);started=false;InputSource.Reading=false;Overlays.SetCustomTips(VsMode?null:CustomTips);CustomTips=null;Overlays.ShowStart();ResetProgress();SetState(RecoveredPlayState.Prepared);
            RecoveredHitchDiag.Cost("PlayRoom.Open.tail(labels,ShowStart)",kS);RecoveredHitchDiag.Cost("PlayRoom.Open TOTAL",kOpen);
        }
        // Partida online (OnlineVSPlayRoomPresenter.UpdateCurrentReadyCountdown/CheckGameSyncStart): cuenta atras = (reloj servidor - CurrentCountDownStartTs)/periodo (CountdownMax 4, TotalDuration = periodo<<2, PlayRoomCenter 0x2CDxxxx),
        // audio en CurrentMatchStartTs = start_ts + TotalDuration + 16 (OnlineVSGameManager.CalculateTs sin entry effect) + PLAYER_PREHEAT_TIME 1 s (AudioPlayer.SetOnlineVSStartTime).
        private Func<long> vsNow; private long vsStartTs; private bool vsLive; private const float PlayRoomConstantsPreheatSeconds=1f;
        public void StartPreparedPlaybackVs(Func<long> serverNow,long startTs,bool live=true){vsNow=serverNow;vsStartTs=startTs;vsLive=live;/* live=false: rival grabado (VSPlayRoomPresenter usa Play, reloj local) */StartPreparedPlayback();}
        public void StartPreparedPlayback(){if(Content==null||Session==null)throw new InvalidOperationException("No prepared stage");if(State==RecoveredPlayState.Prepared){BeginCountdown(false);}}
        private void BeginCountdown(bool resume)
        {
            resuming=resume;started=true;InputSource.Reading=false;Countdown=new RecoveredCountdown(Content.Chart.bpm);
            Countdown.Changed=remaining=>{if(remaining>0)Overlays.ShowCountdown(remaining);};
            Countdown.Finished=()=>{Overlays.HideCountdown();if(resuming)Audio.Resume();else if(vsNow!=null)Audio.PlayVs(vsStartTs+4L*Countdown.IntervalMs+16+(long)(PlayRoomConstantsPreheatSeconds*1000f),vsNow(),vsLive);else Audio.Play();InputSource.Reading=true;Overlays.Playing();SetState(RecoveredPlayState.Playing);};
            lastCountdownTime=Time.realtimeSinceStartupAsDouble;Overlays.ShowCountdown(4);SetState(RecoveredPlayState.Countdown);
        }
        public void Pause()
        {
            if(VsMode)return; // online no se puede pausar (original)
            if(State!=RecoveredPlayState.Playing&&State!=RecoveredPlayState.Countdown)return;
            InputSource.Reading=false;Audio.Pause();
            if(Countdown!=null)Countdown.Paused=true;Overlays.HideCountdown();Overlays.ShowPaused(true);SetState(RecoveredPlayState.Paused);
        }
        public void Resume(){if(State==RecoveredPlayState.Paused)BeginCountdown(Audio.PreparedPlaybackStarted);}
        private void ShowDeath(RecoveredStageResult result)
        {
            InputSource.Reading=false;Audio.Pause();InputSource.CancelContacts();Overlays.ShowDeath();SetState(RecoveredPlayState.Dead);
        }
        private void ResetProgress()
        {
            var dark=StageIcon(false)??RecoveredUiBuilder.Asset<Texture2D>(Overlays.Data,"resources.assets:248");
            foreach(var name in new[]{"FirstImg","SecondImg","ThirdImg"}){var image=View.Find(name)?.GetComponent<RawImage>();if(image!=null)image.texture=dark;}
            var slider=View.Find("ProgressBar")?.GetComponent<Slider>();if(slider!=null)slider.value=0;
            // PlayRoomTime.Start 0x2CFEA2C: icono de inicio = SceneConfig.darkBfIcon con su tamano nativo; RefreshProgress 0x2CFEEEC lo enciende (lightBfIcon) en cuanto avanza la cancion.
            StartIcon(false);
        }
        private void StartIcon(bool light)
        {
            var image=View.Find("ProgressIdentifing")?.transform.Find("Start")?.GetComponent<Image>();var sprite=RecoveredUiConfig.Png(light?"bf_light":"bf_dark");if(image==null||sprite==null||image.sprite==sprite)return;
            image.sprite=sprite;if(!light)image.SetNativeSize();
        }
        private void RefreshProgress()
        {
            var slider=View.Find("ProgressBar")?.GetComponent<Slider>();if(slider!=null&&slider.value<Session.Progress)slider.value=Session.Progress;if(Session.Progress>0)StartIcon(true);
            int icon=RecoveredProgress.Icon((double)Session.Progress);if(icon>0){var image=View.Find(icon==1?"FirstImg":icon==2?"SecondImg":"ThirdImg")?.GetComponent<RawImage>();if(image!=null)image.texture=StageIcon(true)??RecoveredUiBuilder.Asset<Texture2D>(Overlays.Data,"sharedassets2.assets:63");}
        }
        private void PrewarmNoteViews()
        {
            foreach(var asset in gameplay.assets)
            {
                if(asset.type=="Sprite")Resources.Load<Sprite>(asset.resource);
                else if(asset.type=="Font"){var font=Resources.Load<Font>(asset.resource);if(font!=null&&font.dynamic)font.RequestCharactersInTexture("0123456789 /",50,FontStyle.Normal);}
            }
            foreach(bool hold in new[]{false,true})for(int i=0;i<8;i++)
            {
                var tree=RecoveredUiBuilder.Build(gameplay,Array.Find(gameplay.scenes,x=>x.name==(hold?"HoldCell":"HitCell")),View.Find("PlayerCellNodesContainer").transform);
                tree.Root.SetActive(false);(hold?holds:taps).Enqueue(tree);CreatedViews++;
            }
        }
        private static readonly string[] RivalHeads={"boss_left_arrow","boss_down_arrow","boss_up_arrow","boss_right_arrow"};
        private static Sprite RivalSprite(string name){var s=Resources.Load<Sprite>("Recovered606/Rival/"+name);if(s==null)Debug.LogWarning("[BBPC.Notes] falta el sprite rival "+name);return s;}
        private void Spawn(RecoveredStageNote n)
        {
            var pool=n.Hold?holds:taps;RecoveredUiTree tree;
            if(pool.Count>0){tree=pool.Dequeue();tree.Root.SetActive(true);}
            else{tree=RecoveredUiBuilder.Build(gameplay,Array.Find(gameplay.scenes,x=>x.name==(n.Hold?"HoldCell":"HitCell")),View.Find(n.Human?"PlayerCellNodesContainer":"RivalCellNodesContainer").transform);CreatedViews++;}
            // GameStageController.AddBeatmapObj 0x2D1948C: contenedor segun el tipo de celda (tambien las reutilizadas), escala 1 y SetAsFirstSibling: la nota mas proxima a la tecla se dibuja encima de las siguientes.
            {var holder=View.Find(n.Human?"PlayerCellNodesContainer":"RivalCellNodesContainer").transform;var t=tree.Root.transform;if(t.parent!=holder)t.SetParent(holder,false);t.localScale=Vector3.one;t.SetAsFirstSibling();}
            live.Add(n,tree);if(!n.Human&&HideRivalNotes!=null&&HideRivalNotes())hiddenCpu.Add(n);
            // BaseBeatmapCell.RefreshUISprite -> KeyNoteUIManager.GetUISprite(key,type,light=isPlayerCell 0x28427F8): CPU cells (CellType 2/3) read KeyNoteInfo.transparency
            // (boss_*_arrow head, boss_trail line, boss_trail_end tail; resources.assets 5873) instead of KeyNoteInfo.normal. The CPU lane never judges those notes.
            var rival=!n.Human;
            // Skin GamePad (KeyNoteUIManager.GetUISprite): jugador = normal, CPU = transparency; sin skin o sin sprite -> aspecto original del port.
            Sprite skinHead=null,skinLine=null,skinTail=null;int skinType=-1;bool useSkin=skin!=null&&skin.Notes(n.Action.key,rival,out skinHead,out skinLine,out skinTail,out skinType);
            tree.Find("HeadNode").GetComponent<Image>().sprite=useSkin&&skinHead!=null?skinHead:rival?RivalSprite(RivalHeads[n.Action.key]):RecoveredUiBuilder.Asset<Sprite>(gameplay,bindings.heads[n.Action.key]);
            // KeyBoardNoteConfig.headNoteSize (+0x20): SingleHitBeatmapCell.Refresh 0x2D0B070 y SingleHoldBeatmapCell.Refresh 0x2D0C55C lo aplican siempre a headNodeImage.sizeDelta, aunque la skin no traiga sprite.
            var hns=skin!=null&&skin.note!=null?skin.note.headNoteSize:null;
            if(hns!=null&&hns.Length==2&&hns[0]>0&&hns[1]>0)((RectTransform)tree.Find("HeadNode").transform).sizeDelta=new Vector2(hns[0],hns[1]);
            tree.Find("HeadNode").SetActive(true);
            if(n.Hold)
            {
                Hide(tree,"HeadShapeChangeNode");Hide(tree,"ShapeChangeLine");Hide(tree,"Line");
                tree.Find("TailNode").GetComponent<Image>().sprite=useSkin&&skinTail!=null?skinTail:rival?RivalSprite("boss_trail_end"):RecoveredUiBuilder.Asset<Sprite>(gameplay,bindings.tails[n.Action.key]);
                var lineImage=tree.Find("Line2D").GetComponent<Image>();lineImage.sprite=useSkin&&skinLine!=null?skinLine:rival?RivalSprite("boss_trail"):RecoveredUiBuilder.Asset<Sprite>(gameplay,bindings.trails[n.Action.key]);
                if(useSkin&&skinLine!=null&&skinType>=0)lineImage.type=(Image.Type)skinType; // KeyNoteInfo.imgType (GetUISprite devuelve (Sprite, Image.Type))
            }
            if(n.Hold)MaskRivalLine(n,tree,rival);
            NoteSpawned?.Invoke(n,tree); // RefreshHeadSpriteToCoin (RecoveredRaceCoin)
        }
        public Action<RecoveredStageNote,RecoveredUiTree> NoteSpawned;
        // VS 1v1 en vivo. HideRivalNotes: BaseBeatmapCellModel.VSHideContent, leido al crear cada celda CPU (CellLiveController 0x2E01DEC <- OnlineVSHelper, UpdateRivalNotesNeedHide 0x2D37658). RemoteRivalAnim: el rol del rival lo anima su ultima accion UDP (PlayRoleHitAnim), no la celda.
        // CPUSingleHoldCell: MaskHeadNode (flecha de 150x150, mask_material 42: solo stencil) antes de Line2D (masked_material 43): la linea no se transparenta a traves de la flecha del rival.
        private static Material maskHead,maskedLine;
        private void MaskRivalLine(RecoveredStageNote n,RecoveredUiTree tree,bool rival)
        {
            var line=tree.Find("Line2D").GetComponent<Image>();var mt=line.transform.parent.Find("MaskHeadNode");
            if(!rival){line.material=null;if(mt!=null)mt.gameObject.SetActive(false);return;}
            if(maskHead==null)
            {
                maskHead=new Material(Graphic.defaultGraphicMaterial){name="mask_material"};maskHead.SetFloat("_Stencil",1);maskHead.SetFloat("_StencilComp",8);maskHead.SetFloat("_StencilOp",2);maskHead.SetFloat("_ColorMask",0);maskHead.SetFloat("_UseUIAlphaClip",1);maskHead.EnableKeyword("UNITY_UI_ALPHACLIP");
                maskedLine=new Material(Graphic.defaultGraphicMaterial){name="masked_material"};maskedLine.SetFloat("_Stencil",2);maskedLine.SetFloat("_StencilComp",3);maskedLine.SetFloat("_StencilOp",0);maskedLine.SetFloat("_StencilReadMask",1);maskedLine.SetFloat("_StencilWriteMask",0);
            }
            if(mt==null)
            {
                var go=new GameObject("MaskHeadNode",typeof(RectTransform),typeof(Image));go.layer=line.gameObject.layer;mt=go.transform;mt.SetParent(line.transform.parent,false);mt.SetSiblingIndex(line.transform.GetSiblingIndex());
                var r=(RectTransform)mt;r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);r.sizeDelta=new Vector2(150,150);var im=go.GetComponent<Image>();im.raycastTarget=false;im.material=maskHead;
            }
            mt.gameObject.SetActive(true);mt.GetComponent<Image>().sprite=RecoveredUiBuilder.Asset<Sprite>(gameplay,bindings.heads[n.Action.key]);line.material=maskedLine;
        }
        public Func<bool> HideRivalNotes,RemoteRivalAnim;private readonly HashSet<RecoveredStageNote> hiddenCpu=new HashSet<RecoveredStageNote>();
        private void Position(RecoveredStageNote n)
        {
            if(!live.TryGetValue(n,out var tree))return;
            var root=tree.Find(n.Hold?"SingleHoldCell":"SingleHitCell").GetComponent<RectTransform>();root.anchoredPosition=new Vector2(lanes[n.Action.key],n.Y);
            var head=tree.Find("HeadNode").GetComponent<RectTransform>();head.anchoredPosition=Vector2.zero;
            bool finishing=false;
            if(n.Hold)
            {
                // b__33_0 0x2D0D2CC: con resultado valido y todos los puntos con resultado la celda sigue en estado 1 y DealDrawing 0x2D0BE00 dibuja el tramo que queda hasta que la cola llega a la tecla.
                finishing=n.Human&&n.Head==HitQuality.Perfect&&n.Hit==HitQuality.Perfect&&!n.Recycled&&n.Y+Session.Speed*n.Action.duration>-373&&Array.TrueForAll(n.Checkpoints,c=>c.HasValue);
                bool holding=n.Head==HitQuality.Perfect&&(!n.Complete||finishing);
                float length=Session.Speed*n.Action.duration,held=holding?-373-n.Y:0;
                // RefreshCurrentNode 0x2D0BB24 replaces HeadNode with the original looping node.
                // The scored head must not remain as a frozen arrow at the receptor.
                head.gameObject.SetActive(!holding);
                // CPUSingleHoldCell (resources.assets 5928): su HeadShapeChangeNode lleva el Animator apagado y empty_image, asi que en el hold del rival no se ve ningun bucle; solo la linea acortandose.
                if(holding){if(holdFx.Add(n))Effects.HoldBegin(n.Action.key,n.Human);}else if(holdFx.Remove(n))Effects.HoldEnd(n.Action.key,n.Human);
                var changed=tree.Find("HeadShapeChangeNode").GetComponent<Image>();bool loop=holding&&n.Human;changed.gameObject.SetActive(loop);
                if(loop){changed.rectTransform.localPosition=new Vector3(0,held,0);Effects.SampleHold(changed,n.Action.key,(Session.TimeMs-n.HeadTimeMs)/1000f);}
                var tail=tree.Find("TailNode").GetComponent<RectTransform>();tail.localPosition=new Vector3(0,length+(holding?0:25),0);
                var body=tree.Find("Line2D").GetComponent<RectTransform>();// DealDrawing 0x2D0C0CC/0x2D0C4CC uses localPosition; original Line2D rotates 180 degrees around Z.
                // anchoredPosition would introduce -50 from its bottom anchor in the 100px root.
                body.localPosition=new Vector3(0,length-(holding?25:0),0);body.sizeDelta=new Vector2(body.sizeDelta.x,Math.Max(0,length-held-(holding?25:0)));
            }
            // Nota fallada (tambien las del rival): SingleHitBeatmapCell b__8_0 0x2D0BAE4 sale con Miss y SingleHoldBeatmapCell b__33_1 0x2D0D350 con cabeza no valida, asi que la nota sigue bajando entera hasta reciclarse. Hold soltado antes: celda oculta (b__33_0 0x2D0D2CC, estado 2).
            bool missed=n.Hit==HitQuality.Miss&&(n.Human||n.Head==HitQuality.Miss);
            root.gameObject.SetActive((!n.Complete||missed||finishing)&&!(hiddenCpu.Count>0&&hiddenCpu.Contains(n)));
        }
        private void Recycle(RecoveredStageNote n)
        {if(holdFx.Remove(n))Effects.HoldEnd(n.Action.key,n.Human);if(live.TryGetValue(n,out var tree)){tree.Root.SetActive(false);(n.Hold?holds:taps).Enqueue(tree);live.Remove(n);}}
        private void Judged(RecoveredStageNote n,HitQuality quality)
        {
            Text(View,"ScoreNumLabel",Session.Score.Score.ToString());Text(View,"HPCountLabel",Session.Score.Blood+"/"+Session.Score.CurrentMaxBlood);
            // DealRecord cases 2/3 (CPU cells) change no score/combo, so no judgement popup is shown for them; role animations still run (RefreshWith).
            if(n.Human)Feedback.Show(quality,Session.Score.CurrentCombo);
            if(n.Human||RemoteRivalAnim==null||!RemoteRivalAnim())Roles.Judged(n,quality,Session.TimeMs);
        }
        private void ShowResult(RecoveredStageResult result)
        {
            Overlays.Hide();SetState(RecoveredPlayState.Results);
            result.sid=Content.Definition.sid;result.aid=Content.Definition.aid;result.roundId=RoundId;result.playType=Content.Definition.playType;Result=result;
            InputSource.Reading=false;Audio.StopPlayback();InputSource.CancelContacts();View.Root.SetActive(false);
            RecoveredDifficultyStyles.ApplyLabel(ResultDifficultyText,StageDifficulty);
            Text(resultHeader,"SongNameText",Content.Definition.title);Text(resultHeader,"ArtistText",Content.Definition.artist);
            Text(resultHeader,"ScoreText",result.score.ToString());Text(resultHeader,"PerfectScoreText",result.perfect.ToString());Text(resultHeader,"GreatScoreText",result.great.ToString());Text(resultHeader,"GoodScoreText",result.good.ToString());
            // ResultHead (CellViewResultHeader) no tiene campo cover: solo ResultTextPresenter pone el texto; la cover de SceneConfig.result es de RoomEnd/VS/Trial (antes duplicaba "SICK!!" bajo el texto).
            BindResultProgressIndicators(result);
            resultHeader.Find("ComboImg").SetActive(result.allCombo);resultHeader.Find("RecordImg").SetActive(false); // CellViewResultHeader.Refresh 0x285B674: FULL COMBO = sin fallos (allCombo); NEW RECORD lo enciende la respuesta del reporte (NewRecordProperty)
            localSummary.text="LOCAL  •  MISS "+result.miss+"  •  HP "+result.blood;localSummary.enabled=false; // texto invento del port (no existe en el original); solapaba la lista de recomendaciones
            if(!VsMode)ResultView.Root.SetActive(true);ResultsShown?.Invoke();
        }
        private void BindResultProgressIndicators(RecoveredStageResult result)
        {
            foreach(var pulse in resultStarPulses)if(pulse!=null)StopCoroutine(pulse);
            resultStarPulses.Clear();
            var data=gameplay;
            var light=RecoveredUiBuilder.Asset<Texture2D>(data,"sharedassets2.assets:63");
            var dark=RecoveredUiBuilder.Asset<Texture2D>(data,"resources.assets:248");
            var ids=new[]{"sharedassets4.assets:139","sharedassets4.assets:128","sharedassets4.assets:125"};
            int lit=(int)((float)result.progress/100f*3f);
            for(int i=0;i<ids.Length;i++)
            {
                var raw=resultHeader.Objects.TryGetValue(ids[i],out var star)?star.GetComponent<RawImage>():null;
                if(raw==null)throw new InvalidOperationException("Original result progress indicator missing: "+ids[i]);
                raw.texture=StageIcon(i<lit)??(i<lit?light:dark); /* ChangeStar 0x285BB18: iconos propios de la cancion con MatchUserTs */raw.gameObject.SetActive(true);
                if(i<lit)resultStarPulses.Add(StartCoroutine(PulseResultIndicator(raw.rectTransform)));
                else raw.rectTransform.localScale=Vector3.one;
            }
        }
        private System.Collections.IEnumerator PulseResultIndicator(RectTransform target)
        {
            while(target!=null)
            {
                yield return ScaleResultIndicator(target,Vector3.one,new Vector3(1.05f,1.05f,1f),.15f);
                yield return ScaleResultIndicator(target,new Vector3(1.05f,1.05f,1f),new Vector3(.95f,.95f,1f),.30f);
                yield return ScaleResultIndicator(target,new Vector3(.95f,.95f,1f),Vector3.one,.15f);
            }
        }
        private static System.Collections.IEnumerator ScaleResultIndicator(RectTransform target,Vector3 from,Vector3 to,float duration)
        {
            float elapsed=0;
            while(elapsed<duration&&target!=null)
            {
                elapsed+=Time.deltaTime;
                target.localScale=Vector3.LerpUnclamped(from,to,Mathf.Clamp01(elapsed/duration));
                yield return null;
            }
            if(target!=null)target.localScale=to;
        }
        public void Close()
        {
            foreach(var pulse in resultStarPulses)if(pulse!=null)StopCoroutine(pulse);resultStarPulses.Clear();
            Roles.Clear();BeforeSessionUpdate=null;InputSource.Reading=false;Audio.StopPlayback();InputSource.CancelContacts();Overlays.Hide();Effects.Clear();Feedback.Reset();Countdown=null;vsNow=null;SetState(RecoveredPlayState.Closed);View.Root.SetActive(false);ResultView.Root.SetActive(false);
            foreach(var pair in live)Destroy(pair.Value.Root);live.Clear();while(taps.Count>0)Destroy(taps.Dequeue().Root);while(holds.Count>0)Destroy(holds.Dequeue().Root);
            if(Content!=null)Destroy(Content.Audio);Content=null;Session=null;started=false;
        }
        private void Update()
        {
            if(Content==null||!View.Root.activeInHierarchy)return;
            if(!started){if(InputSource.ReadHardware&&UnityEngine.Input.GetKeyDown(KeyCode.Escape))ReturnToMenu?.Invoke();return;}
            if(State==RecoveredPlayState.Dead)Overlays.AdvanceDeath();
            if(State==RecoveredPlayState.Countdown){double now=Time.realtimeSinceStartupAsDouble;if(vsNow!=null&&!resuming)Countdown.Advance(Math.Max(0,(vsNow()-vsStartTs)-Countdown.Elapsed));else Countdown.Advance((now-lastCountdownTime)*1000);lastCountdownTime=now;}
            if(State==RecoveredPlayState.Playing&&Audio.Playing){Effects.Advance(Time.deltaTime);Feedback.Advance(Time.deltaTime);float now=Audio.Clock.PlayingTime();botplay?.AdvanceTo(now);BeforeSessionUpdate?.Invoke(now);Session.ComponentsUpdate(now);RefreshProgress();}
            if(InputSource.ReadHardware&&UnityEngine.Input.GetKeyDown(KeyCode.Space)){if(State==RecoveredPlayState.Paused)Resume();else Pause();}
            if(InputSource.ReadHardware&&UnityEngine.Input.GetKeyDown(KeyCode.Escape)){if(State==RecoveredPlayState.Playing||State==RecoveredPlayState.Countdown)Pause();else{Close();ReturnToMenu?.Invoke();}}
        }
        private void OnApplicationFocus(bool focus){if(!focus&&Audio!=null&&Audio.PauseOnFocusLoss)Pause();}
        private void OnApplicationPause(bool paused){if(paused&&Audio!=null&&Audio.PauseOnFocusLoss)Pause();}
        // AppManager.ChangeLocation: Freeplay = MainFree(1) con GameLocation PlayRoom(3) al jugar y PlayRoomResult(4) en resultados (GameStageController/SceneHelper); al cerrar vuelve a la pestana (game 1).
        private RecoveredPlayState lastLoc;
        private void TrackLocation(){if(State==lastLoc)return;lastLoc=State;if(State==RecoveredPlayState.Closed)RecoveredWebSocket.SetLocation(RecoveredWebSocket.TabAppLocation,1,"");else RecoveredWebSocket.SetLocation(1,State==RecoveredPlayState.Results?4:3,"");}
        private void LateUpdate(){TrackLocation();if(Session!=null&&State==RecoveredPlayState.Playing&&Audio.Playing){float now=Audio.Clock.PlayingTime();Session.LateUpdate(now);Roles.Sample(now);}else if(VsMode&&Session!=null&&(State==RecoveredPlayState.Prepared||State==RecoveredPlayState.Countdown&&!resuming))Roles.SampleWaiting(Time.deltaTime);/* solo online: en la partida normal y en aventura todo esta quieto hasta que arranca la cancion (timeScale 0 hasta DoThingsAfterCountDown 0x2CF584C; visto en la 6.1 real, comparacion-6.1-20261225.md). En online los Animator de los roles ya corren antes de empezar (timeScale 1; solo GamePauseState 0x2CF52C0 lo pone a 0). online: la espera del inicio se dibuja en vivo; sin esto quedaba la imagen de Open() con el BF/Boss del stage y no se veian los roles ni los EntryEffect */}
        private void OnDestroy(){Roles?.Dispose();}
    }
}
