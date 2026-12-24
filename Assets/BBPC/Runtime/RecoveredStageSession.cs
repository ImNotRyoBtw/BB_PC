using System;
using System.Collections.Generic;
using BBPC.Gameplay;
namespace BBPC.UnityRuntime
{
    public sealed class RecoveredStageNote
    {
        public readonly RecoveredBeatmapAction Action;
        public readonly CellKind Kind;
        public readonly int RoleAnimation;
        // BaseBeatmapCellModel.InitUserInfo.OtherTypes (+0x8): the latest non-null ambient other_type (GameStageDataProvider.Refresh 0x2D06F00). 1 = that extra actor animates with this note.
        public int[] OtherTypes;
        public readonly int[] CheckpointTimes;
        public readonly HitResult?[] Checkpoints;
        public HitQuality Head=HitQuality.None,Hit=HitQuality.None;
        public LaneContact Contact;
        public bool Spawned,Recycled;
        public float Y;
        public float HeadTimeMs;
        public int CpuChecks; // checkpoints ya pasados por la celda CPU
        public RecoveredStageNote(RecoveredBeatmapAction action,CellKind kind,int role)
        { Action=action;Kind=kind;RoleAnimation=role;CheckpointTimes=action.Kind==CellKind.SingleHold?HoldCheckpointSchedule.Create(action.ts,action.duration,action.Bpm):Array.Empty<int>();Checkpoints=new HitResult?[CheckpointTimes.Length]; }
        public bool Hold => Action.Kind==CellKind.SingleHold;
        public bool Human => NoteJudgement.IsPlayerHitNote(Kind);
        public bool Complete => Hit!=HitQuality.None;
        public ResultCounts Counts => Hold?ResultCounts.Hold(Head,Checkpoints):ResultCounts.Tap(Hit);
    }
    [Serializable] public sealed class RecoveredStageResult
    {
        public int perfect,great,good,miss,blood,score,maxCombo,nodeCount,maxScore,progress,clickCount;
        public bool allCombo;
        // OBSERVED (user LogReport.txt vs LogAll.txt 2026-10-31): the report body "role" field is the
        // stage PlayType name, not the equipped BF role. StageMetaModel.PlayType { Normal=0, Bf=1 }.
        public int playType;
        public string sid,aid,roundId;
    }
    // Reconstructed normal pipeline. Native addresses and Windows-only boundaries are recorded in docs/p3-gameplay.md.
    public sealed class RecoveredStageSession
    {
        public readonly RecoveredBeatmap Chart;
        public readonly List<RecoveredStageNote> Notes=new List<RecoveredStageNote>();
        public readonly NormalScoreState Score=new NormalScoreState();
        public readonly NormalScoreLedger Ledger;
        public readonly List<string> Records=new List<string>();
        public readonly float Speed,FinishDuration;
        public int SpawnIndex,SpawnedCount,RecycledCount,RecordCallbacks,AmbientCursor,CameraEvents,BgmStartEvents,BgmEndEvents,AnimationBfRequests,AnimationBossRequests,AnimationGfRequests,InputSamples,ClickCount;
        public bool Finished;
        public bool Dead { get; private set; }
        public readonly RecoveredHealth Health;
        public void ReviveLocally()
        {
            if(!Dead||Finished)throw new InvalidOperationException("Revive requires a dead active session");
            // GameStageViewModel.Increase 0x2CF7508(CurrentMaxBlood): solo llena la vida. latelyDeadTimestamp se conserva: durante 3000 ms de cancion tras la muerte cada fallo vuelve a llenarla (DealMissNode 0x2CF7CD4).
            Score.Blood=Score.CurrentMaxBlood;Dead=false;
        }
        public Action<RecoveredStageResult> Died; public bool NoDeath; // partidas VS online: VSDealRecord (0x2CF855C) no toca la vida
        public float TimeMs,Progress;
        public Action<RecoveredStageNote> Spawn,Position,Recycle,ComboIncreased;
        public Action<RecoveredStageNote,HitQuality> Judged;
        public Action<RecoveredAmbient> Ambient;
        public Action<RecoveredStageResult> Ended;
        // VS 1v1 en vivo: VSCellStateController 0x2A20480 decide la celda CPU con lo recibido del rival (vsTsHitOffset/vsHitResult). None = aun nada, Perfect = acertada (en un hold, sujeta hasta la cola), Miss = fallada o soltada. null = resto de modos.
        public Func<RecoveredStageNote,float,HitQuality> CpuJudge;
        // Un aviso por resultado de la celda CPU (cabeza o nota simple: checkpoint=false; cada checkpoint: true), como los DealRecord de VSCellStateController 0x2A213C4. CpuChecks = cuantos checkpoints pasa (null = todos).
        public Action<RecoveredStageNote,HitQuality,bool> CpuPoint;public Func<RecoveredStageNote,int> CpuChecks;
        public int InputHit; // resultado del ultimo Input: 0 nada, 1 nota simple acertada, 2 cabeza de hold acertada
        public float JudgeMs; // PlayingTime del juicio en curso (toque o fotograma)
        // OnlineVSPlayRoomPresenter.ProcessToNext 0x2D3B528 antes de tiempo (QuitAction b__182_0 0x2D3D398 en matchmaking): termina con lo jugado hasta ahora.
        public void EndNow(){if(Finished)return;Finished=true;Ended?.Invoke(Summary());}
        private readonly Dictionary<LaneContact,RecoveredStageNote> contacts=new Dictionary<LaneContact,RecoveredStageNote>();
        private readonly RecoveredAmbient[] temporal;
        public RecoveredStageSession(RecoveredBeatmap chart,float duration,int playType=0,RecoveredHealth health=null)
        {
            Health=health??RecoveredHealth.Stage(1);Health.Initialize(Score);
            Chart=chart??throw new ArgumentNullException(nameof(chart));
            if(duration<=0||float.IsNaN(duration)||float.IsInfinity(duration))throw new ArgumentOutOfRangeException(nameof(duration));
            if(playType<0||playType>2)throw new NotSupportedException("Unrecovered play type");
            Speed=chart.speed>0?chart.speed:1f;FinishDuration=duration;Ledger=new NormalScoreLedger(Score);
            // GameStageDataProvider.Refresh 0x2D06F00 (GameStageDataProvider.c:403 `if (-1 < ambient.ts)`): only ambients with ts>=0 enter the working list.
            temporal=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(chart.ambients,x=>x.ts>=0));
            // The original does not validate order: spawn/ambient use forward cursors over the list as given (GameStageController ChangeCameraOrRoles takes the first ambient only), so the port keeps list order too.
            int cursor=0,role=3;int[] otherTypes=null;
            // Initial scan (GameStageDataProvider.c:192-231): walks ambients while ts<actions[0].ts and stops at the first valid role (applied; later ones are applied by the main loop, so the final role matches 'last valid <= ts').
            // If it reaches an ambient with ts>=actions[0].ts first (index m), role=3 and m's own role is never applied (main loop only applies ambient iVar2+1 onward).
            int skipIdx=-1;if(chart.actions.Length>0){for(int m=0;m<temporal.Length;m++){int rr=temporal[m].role_animation_type;if(temporal[m].ts>=chart.actions[0].ts){skipIdx=m;break;}if(rr>=0&&rr<=7)break;}}
            foreach(var action in chart.actions)
            {
                // NoteActionFlag { Normal=0, SwitchBF=1, Fire=2, Shield=4 }. Ghidra: SwitchBF (1) is only read by the VS presenters (CoinFrenzy/OnlineVS/VSRoleAnimation),
                // GameStageController never reads actionFlag, so a solo stage ignores it. Fire/Shield need the WorldBossRPG/RoleChallenge managers (IsFireNode 0x2CC7ACC,
                // IsShieldNode 0x2CC7BB8) and stay unsupported here.
                if(action.action_flag!=0&&action.action_flag!=1)throw new NotSupportedException("Action flag "+action.action_flag+" (Fire/Shield) needs the RPG/RoleChallenge controller");
                // Refresh 0x2D06F00 carries the most recent valid role to each action. Ambient-only entries do not create cells.
                while(cursor<temporal.Length&&temporal[cursor].ts<=action.ts)
                { var ambient=temporal[cursor++];int value=ambient.role_animation_type;
                  // GameStageDataProvider.c:172,238-240,299-306: when ambient[0].ts >= actions[0].ts the initial role is 3 and ambient[0]'s role is not applied (only its other_type).
                  bool skipRole=cursor-1==skipIdx;
                  if(!skipRole&&value>=0&&value<=7)role=value;// Refresh 0x2D06F00 reads other_type of ambient i only while i<count-1 (its loop breaks on count-1<=i before reading); the last ambient's other_type is only read by the initial scan (ts<first action ts).
                  if(ambient.other_type!=null&&(cursor<temporal.Length||ambient.ts<chart.actions[0].ts))otherTypes=ambient.other_type; }
                var note=new RecoveredStageNote(action,CellType(action,playType),role);note.OtherTypes=otherTypes;Notes.Add(note);
            }
        }
        public static CellKind CellType(RecoveredBeatmapAction action,int playType)
        {
            // GenCellType 0x2D06BAC: ALL remains raw0; it is not duplicated or changed into BF.
            // BeatmapActionModel.GetHitType 0x2CC7D20: values outside HitType {ALL=0,BOSS=1,BF=2} read as 0. PlayRoomCenter+0x7C is the PlayType (GameType) itself.
            int hit=action.hit_type>=0&&action.hit_type<=2?action.hit_type:0;
            bool cpu=(playType==1&&hit==1)||(playType==2&&hit==2);
            return (CellKind)((action.Kind==CellKind.SingleHold?1:0)+(cpu?2:0));
        }
        public float PositionY(float timestamp,float time) => Math.Min(1050f,-373f+Speed*(timestamp-time));
        public void ComponentsUpdate(float time)
        {
            if(Finished||Dead)return;
            if(float.IsNaN(time)||float.IsInfinity(time))throw new ArgumentOutOfRangeException(nameof(time),"Non-finite playing time");
            TimeMs=JudgeMs=time;Progress=Math.Max(Progress,Math.Max(0,Math.Min(1.1f,time/FinishDuration))); // RefreshProgress 0x2CF76B0: tope 1.1 (el cliente real informa 101/102 al terminar)
            // ComponentsUpdate 0x2D15DBC: Live -> Position -> State -> Finish.
            while(SpawnIndex<Notes.Count&&Notes[SpawnIndex].Action.ts<=time+1423f/Speed)
            { var n=Notes[SpawnIndex++];n.Spawned=true;SpawnedCount++;Spawn?.Invoke(n); }
            foreach(var n in Notes)if(n.Spawned&&!n.Recycled){n.Y=PositionY(n.Action.ts,time);Position?.Invoke(n);}
            foreach(var n in Notes)
            {
                if(!n.Spawned||n.Complete)continue;
                if(!n.Human&&CpuJudge!=null)
                {
                    var q=CpuJudge(n,time);if(q==HitQuality.None)continue;
                    if(q!=HitQuality.Miss&&n.Hold){CpuHold(n,time);if(time<n.Action.ts+n.Action.duration)continue;}
                    bool first=n.Head==HitQuality.None;if(first)n.Head=q;n.Hit=q;if(first)CpuRecord(n,q);continue;
                }
                if(!n.Human&&time>n.Action.ts)
                {
                    // GameStageViewModel.DealRecord 0x2CF76D0 cases 2/3 (CPUSingleHit/CPUSingleHold): the record only marks the cell result (5) and its id; no score, combo or blood.
                    // CellStateController 0x2D060D8: the CPU hold gets HeadHitResult=5 and its only notification as soon as PlayingTime > ts; the cell stays held until its tail passes.
                    if(n.Hold){CpuHold(n,time);if(time>=n.Action.ts+n.Action.duration)n.Hit=HitQuality.Perfect;continue;}
                    n.Head=HitQuality.Perfect;n.Hit=HitQuality.Perfect;CpuRecord(n,HitQuality.Perfect);continue;
                }
                if(Expire(n,time)&&Dead)break;
            }
            // CellStateController 0x2E06800: recycle once PlayingTime > BaseBeatmapCell.RecycleTime. Hit 0x2CFA360 = ts + NodeEndDeltaTime + 16 (duration is NOT read: a tap with duration>0 recycles like any tap);
            // Hold 0x2CFB470 = ts + duration + NodeEndDeltaTime. NodeEndDeltaTime 0x2D0E904 = (int)((-373+1100)/StageSpeed). This does not add ledger results.
            int endDelta=(int)((-373f+1100f)/Speed);
            // RecycleCellIfNeed 0x2D0667C no exige resultado: la nota humana se recicla igual (las CPU en vivo esperan los datos del rival). Estado 5 (InnerInvokeRefresh 0x2CFAD98): hold sin cabeza -> Miss, y con cabeza Miss vuelve a registrarse.
            foreach(var n in Notes)if(n.Spawned&&!n.Recycled&&(n.Complete||n.Human)&&time>(float)(n.Action.ts+endDelta+(n.Hold?n.Action.duration:16)))
            { if(n.Human&&n.Hold&&n.Head==HitQuality.None&&!Dead){n.Head=n.Hit=HitQuality.Miss;Record(n);}n.Recycled=true;RecycledCount++;Recycle?.Invoke(n); }
            if(!Dead&&time>FinishDuration+1500f) { Finished=true;UnityEngine.Debug.Log("[BBPC.Stage] fin spawned="+SpawnedCount+"/"+Notes.Count+" recycled="+RecycledCount+" ambient="+AmbientCursor+"/"+temporal.Length+" cam="+CameraEvents+" bgmStart="+BgmStartEvents+" bgmEnd="+BgmEndEvents);Ended?.Invoke(Summary()); }
        }
        // CellStateController.RefreshMissStateIfNeed 0x2D060D8: cabeza y resultado vacios y tiempo > ts+150 -> Miss.
        private bool Expire(RecoveredStageNote n,float time)
        {
            if(!n.Human||n.Complete||n.Head!=HitQuality.None||!NoteJudgement.MissDeadlinePassed(n.Action.ts,time))return false;
            n.Head=n.Hit=HitQuality.Miss;Record(n);return true;
        }
        public void LateUpdate(float time)
        {
            if(time<0||Dead)return;
            // Separate from judgement-driven RefreshWith; no invented dispatch based on ambient_type.
            // GameStageController.ChangeCameraOrRoles 0x2D17640: PlayingTime must be >0, and ONE ambient is consumed per LateUpdate, only when PlayingTime > ts (strict).
            if(AmbientCursor<temporal.Length&&time>0f&&time>temporal[AmbientCursor].ts)
            {
                var a=temporal[AmbientCursor++];if(a.camera_turn_type>=0&&a.camera_turn_type<=2)CameraEvents++;
                if(a.bgm_time_line_type==0)BgmStartEvents++;if(a.bgm_time_line_type==1)BgmEndEvents++;
                // GameStageController::ChangeCameraOrRoles 0x2D17640 (L2839-2861): camera/roles/background/others are skipped when BGMTimeLineType==End (docs/agent-reports/T5).
                if(a.bgm_time_line_type!=1)Ambient?.Invoke(a);
            }
        }
        public void Input(LaneContact contact,float time)
        {
            InputHit=0;if(contact==null)throw new ArgumentNullException(nameof(contact));if(Finished||Dead)return;JudgeMs=time;InputSamples++;
            if(contact.Phase==LaneInputPhase.Began)ClickCount++;
            // GameStageController.Update 0x2D15D28: ComponentsUpdate (vencimientos) y despues RefreshKeyStatusMachines (toques). Sin esto, un hold vencido con un dedo en otro carril se cerraba como Miss sin cobrarse.
            TimeMs=Math.Max(TimeMs,time);foreach(var n in Notes)if(n.Spawned&&Expire(n,time)&&Dead)return;
            contacts.TryGetValue(contact,out var bound);
            foreach(var n in Notes)
            {
                if(!n.Spawned||n.Recycled||!n.Human||n.Complete||(bound!=null&&!ReferenceEquals(bound,n)))continue;
                if(!n.Hold)
                {
                    if(contact.Ended)continue;
                    var d=NoteJudgement.Tap(n.Action.ts,time,contact.Key,n.Action.key);
                    if(d.State==DetectionState.Effected){contacts[contact]=n;n.Hit=d.Result.Value.Quality;InputHit=1;Record(n);break;}
                    if(d.State==DetectionState.Miss)break;continue;
                }
                if(n.Head==HitQuality.None&&contact.Key==n.Action.key&&!contact.Ended)
                {
                    var d=NoteJudgement.HoldHead(n.Action.ts,time,contact.Key,n.Action.key);
                    if(d.State==DetectionState.Effecting){contacts[contact]=n;n.Contact=contact;n.Head=d.Result.Value.Quality;n.HeadTimeMs=time;InputHit=2;Record(n);break;}
                    if(d.State==DetectionState.Miss)break;
                }
                bool same=ReferenceEquals(n.Contact,contact);int checkpoint=-1;
                if(n.Head!=HitQuality.None&&same&&contact.Key==n.Action.key)
                    for(int i=0;i<n.Checkpoints.Length;i++)if(!n.Checkpoints[i].HasValue&&NoteJudgement.CheckpointContains(n.CheckpointTimes[i],time)){checkpoint=i;break;}
                if(checkpoint>=0)
                {
                    n.Checkpoints[checkpoint]=new HitResult(HitQuality.Perfect,time);
                    bool all=true;foreach(var result in n.Checkpoints)if(!result.HasValue)all=false;
                    if(contact.Ended||all)
                    {
                        int count=n.Checkpoints.Length;bool valid=count<3||(n.Checkpoints[count-3].HasValue&&ResultCounts.IsValid(n.Checkpoints[count-3].Value.Quality));
                        n.Hit=NoteJudgement.QualityAfterCheckpoint(count,valid);
                    }
                    Record(n); // HoldDetection 0x2CFFAF0: un solo registro por deteccion, con el resultado final ya puesto (si cierra en Miss no suma antes el checkpoint)
                    break;
                }
                if(NoteJudgement.ShouldEndHold(n.Action.ts,n.Action.duration,time,n.Head,same,contact.Ended,contact.Key,contact.Key,n.Action.key))
                { n.Hit=NoteJudgement.QualityOnHoldTermination(n.Head);Record(n);break; }
            }
            if(contact.Ended)contacts.Remove(contact);
        }
        private void CpuHold(RecoveredStageNote n,float time)
        {
            if(n.Head==HitQuality.None){n.Head=HitQuality.Perfect;n.HeadTimeMs=time;CpuRecord(n,HitQuality.Perfect);}
            if(CpuPoint==null&&CpuChecks==null)return;
            int max=CpuChecks!=null?CpuChecks(n):n.CheckpointTimes.Length;
            while(n.CpuChecks<max&&time>=n.CheckpointTimes[n.CpuChecks]-60){n.CpuChecks++;CpuPoint?.Invoke(n,HitQuality.Perfect,true);} // HoldIntermediateCheckDelta
        }
        private void CpuRecord(RecoveredStageNote n,HitQuality q){Record(n,q);CpuPoint?.Invoke(n,q,false);}
        private void Record(RecoveredStageNote note,HitQuality cpu=HitQuality.None)
        {
            var record=new NormalRecord(note,note.Action.NodeId,note.Kind,note.Counts,note.Hit,note.Head);
            int previousCombo=Score.CurrentCombo;
            var outcome=Ledger.Record(record,()=>TimeMs);RecordCallbacks++;
            if(!outcome.Accepted)return;
            if(note.Human&&!recordedNotes.Contains(note))recordedNotes.Add(note); // recordedCellModels: orden de registro
            Records.Add(note.Action.NodeId+":"+note.Counts.Present+":"+note.Head+":"+note.Hit+":"+Score.Score);
            // RefreshWith is requested only after accepted record; actual actor linkage remains external.
            int role=note.RoleAnimation;
            if(role==0||role==2||role==6||role==7)AnimationBfRequests++;
            if(role==0||role==1||role==5||role==7)AnimationBossRequests++;
            if(role==4||role==5||role==6||role==7)AnimationGfRequests++;
            if(Score.CurrentCombo>previousCombo)ComboIncreased?.Invoke(note);
            Judged?.Invoke(note,cpu!=HitQuality.None?cpu:outcome.NotificationQuality); // el registro CPU siempre queda en Perfect; el resultado real (Miss del rival) va aparte
            if(Score.Blood<=0&&!Dead&&!NoDeath){Dead=true;Died?.Invoke(Summary());}
        }
        private readonly System.Collections.Generic.List<RecoveredStageNote> recordedNotes=new System.Collections.Generic.List<RecoveredStageNote>();
        public RecoveredStageResult Summary()
        {
            var r=new RecoveredStageResult{score=Score.Score,blood=Score.Blood,maxCombo=Score.MaxCombo,progress=(int)(Progress*100f),clickCount=ClickCount};
            foreach(var n in Notes)if(n.Human)
            {
                r.nodeCount+=n.Hold?1+n.Checkpoints.Length:1;
            }
            // GetResultSummary 0x2CF7FA0: solo modelos registrados, y corta en el primero sin resultado (hold aun sujeto, p.ej. al morir).
            foreach(var n in recordedNotes)
            {
                if(n.Hit==HitQuality.None)break;
                if(n.Hold){if(n.Hit==HitQuality.Miss)r.miss++;if(ResultCounts.IsValid(n.Head))r.perfect++;foreach(var c in n.Checkpoints)if(c.HasValue&&ResultCounts.IsValid(c.Value.Quality))r.perfect++;}
                else Count(r,n.Hit);
            }
            r.maxScore=r.nodeCount*NoteJudgement.HitScore(HitQuality.Perfect);r.allCombo=r.miss==0;return r;
        }
        private static void Count(RecoveredStageResult r,HitQuality quality)
        { if(quality==HitQuality.Perfect)r.perfect++;else if(quality==HitQuality.Great)r.great++;else if(quality==HitQuality.Good)r.good++;else if(quality==HitQuality.Miss)r.miss++; }
    }
}
