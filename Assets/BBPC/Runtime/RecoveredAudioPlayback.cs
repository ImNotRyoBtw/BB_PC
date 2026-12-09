using System;
using BBPC.Gameplay;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    public sealed class RecoveredAudioPlayback : MonoBehaviour
    {
        public readonly AudioClockState State=new AudioClockState();
        public RecoveredAudioClock Clock { get; private set; }
        public AudioSource Source { get; private set; }
        public bool Playing { get; private set; }
        public bool PauseOnFocusLoss=true;
        public bool PreparedPlaybackStarted => preheated;
        private bool preheated,pausing;
        private void Awake() { Initialize(); }
        public void Initialize() { if(Source!=null)return; Source=gameObject.AddComponent<AudioSource>();Source.playOnAwake=false;Source.loop=false;Clock=UnityAudioClock.CreateForWindowsPlayback(State); }
        public void Prepare(AudioClip clip)
        {
            if(clip==null) throw new ArgumentNullException(nameof(clip));
            Source.Stop();Source.clip=clip;Playing=false;pausing=false;preheated=false;
            State.Mode=0;State.DspStartTime=-1;State.TimeStartTime=-1;State.PlayedDuration=0;
        }
        public void Play()
        {
            if(Source.clip==null) throw new InvalidOperationException("Audio not prepared");if(Playing)return;
            Playing=true;
            if(!preheated)
            {
                // PreheatPlay 0x2CE7DF8 and PlayRoomConstants..cctor 0x2CE9490: scheduled +1 second.
                State.TimeStartTime=(double)Clock.GetTime();State.DspStartTime=AudioSettings.dspTime+1.0;Source.PlayScheduled(State.DspStartTime);preheated=true;
            }
            else { State.DspStartTime=AudioSettings.dspTime;State.TimeStartTime=(double)Clock.GetTime();Source.Play(); }
        }
        // AudioPlayer.VSPlay 0x2CE85C0 (partida online): audio en VSMatchStartTime (= CurrentMatchStartTs + PLAYER_PREHEAT_TIME*1000) segun el reloj de servidor.
        // Si aun no llega: PlayScheduled(dsp + (start-now)/1000); si ya paso: seek (now-start)/1000 acotado a la duracion y Play.
        public void PlayVs(long vsMatchStartMs, long serverNowMs)
        {
            if(Source.clip==null) throw new InvalidOperationException("Audio not prepared");if(Playing)return;
            Playing=true;
            if(serverNowMs<vsMatchStartMs){State.TimeStartTime=(double)Clock.GetTime();State.DspStartTime=AudioSettings.dspTime+(vsMatchStartMs-serverNowMs)/1000.0;Source.PlayScheduled(State.DspStartTime);preheated=true;}
            else{float t=Mathf.Clamp((serverNowMs-vsMatchStartMs)/1000f,0f,Source.clip.length);Source.time=t;State.PlayedDuration=(double)t;State.DspStartTime=AudioSettings.dspTime;State.TimeStartTime=(double)Clock.GetTime();Source.Play();preheated=true;}
        }
        public void Pause()
        {
            if(!Playing)return;
            State.PlayedDuration+=AudioSettings.dspTime-State.DspStartTime;State.DspStartTime=-1;State.TimeStartTime=-1;
            Source.Pause();Playing=false;pausing=true; // Native normal Pause 0x2CE81F0.
        }
        public void Resume()
        {
            if(Playing || Source.clip==null)return;
            if(State.PlayedDuration<0){double wait=-State.PlayedDuration;State.PlayedDuration=0;State.DspStartTime=AudioSettings.dspTime+wait;State.TimeStartTime=(double)Clock.GetTime();Source.Stop();Source.PlayScheduled(State.DspStartTime);Playing=true;pausing=false;return;}
            Playing=true;State.DspStartTime=AudioSettings.dspTime;State.TimeStartTime=(double)Clock.GetTime();
            float target=Source.time;
            if((target<=0 && State.PlayedDuration>0) || target>=Source.clip.length)target=Source.clip.length-0.1f;
            Source.time=target;State.PlayedDuration=(double)target;
            if(pausing)Source.UnPause();else Source.Play();pausing=false;MarkResume();
        }
        public void StopPlayback() { Source.Stop();Playing=false;State.DspStartTime=-1;State.TimeStartTime=-1;State.PlayedDuration=0; }
        // Diagnostico de sync: desfase entre la posicion real del AudioSource y el reloj del juego (PlayedDuration + dsp - DspStartTime), cada 2 s y 1 s tras reanudar.
        private float nextSyncLog,resumeLogAt=-1;
        private void Update()
        {
            if(!Playing||Source==null||Source.clip==null||State.DspStartTime<0||AudioSettings.dspTime<State.DspStartTime)return;
            if(Time.unscaledTime<nextSyncLog&&!(resumeLogAt>0&&Time.unscaledTime>=resumeLogAt))return;
            nextSyncLog=Time.unscaledTime+2f;resumeLogAt=-1;
            double clock=State.PlayedDuration+AudioSettings.dspTime-State.DspStartTime,src=(double)Source.timeSamples/Source.clip.frequency;
            Debug.Log("[BBPC.Sync] drift="+((src-clock)*1000).ToString("F1")+" ms src="+src.ToString("F3")+" clock="+clock.ToString("F3")+" loadType="+Source.clip.loadType);
        }
        private void MarkResume(){resumeLogAt=Time.unscaledTime+1f;}
        private void OnApplicationFocus(bool focus) { if(!focus && Playing && PauseOnFocusLoss)Pause(); }
    }
}
