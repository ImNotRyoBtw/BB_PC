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
        public void Initialize() { if(Source!=null)return; Source=gameObject.AddComponent<AudioSource>();Source.playOnAwake=false;Source.loop=false;Clock=UnityAudioClock.CreateForWindowsPlayback(State,SyncNow); }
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
        // live = 1v1 contra humano, 3v3, BossFight y WorldBoss: AudioPlayer en modo RealTime (.ctor con OnlineVSTimeSyncer 0x2CDEC40, PlayingTimestamp 0x2CDEDC4) = hora de servidor - VSMatchStartTime. dspTime NO sirve ahi:
        // con la CPU al 100 % el mezclador se queda sin tiempo, dspTime avanza menos que el reloj real (19 s en 160 s) y la partida entera se retrasa respecto al rival. Rival grabado y freeplay siguen en Mode 0.
        // La hora de servidor se toma una vez y avanza con un reloj monotono: un ajuste de hora a mitad de partida no mueve la cancion.
        private long syncBase;private readonly System.Diagnostics.Stopwatch syncWatch=new System.Diagnostics.Stopwatch();
        private long SyncNow()=>syncBase+syncWatch.ElapsedMilliseconds;
        private double dspBase;private int realigned;private double lastRealign=-10;
        // Si aun no llega: PlayScheduled(dsp + (start-now)/1000); si ya paso: seek (now-start)/1000 acotado a la duracion y Play.
        public void PlayVs(long vsMatchStartMs, long serverNowMs, bool live=false)
        {
            if(Source.clip==null) throw new InvalidOperationException("Audio not prepared");if(Playing)return;
            Playing=true;
            syncBase=serverNowMs;syncWatch.Restart();dspBase=AudioSettings.dspTime-(serverNowMs-vsMatchStartMs)/1000.0;realigned=0;lastRealign=-10;
            State.Mode=live?1:0;State.VsMatchStartTime=vsMatchStartMs;Source.pitch=1f;
            if(Debug.isDebugBuild&&transform.Find("MixerStall")==null&&Environment.GetEnvironmentVariable("BBPC_SIM_AUDIOSTALL")!=null){var sg=new GameObject("MixerStall");sg.transform.SetParent(transform,false);sg.AddComponent<AudioSource>().Play();sg.AddComponent<MixerStall>().Range(Environment.GetEnvironmentVariable("BBPC_SIM_AUDIOSTALL"),()=>(SyncNow()-State.VsMatchStartTime)/1000.0);}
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
            if(State.Mode==1){Playing=true;pausing=false;SeekToClock(SyncNow());return;} // VSPlay de nuevo al volver (OnPause 0x2D378B8)
            if(State.PlayedDuration<0){double wait=-State.PlayedDuration;State.PlayedDuration=0;State.DspStartTime=AudioSettings.dspTime+wait;State.TimeStartTime=(double)Clock.GetTime();Source.Stop();Source.PlayScheduled(State.DspStartTime);Playing=true;pausing=false;return;}
            Playing=true;State.DspStartTime=AudioSettings.dspTime;State.TimeStartTime=(double)Clock.GetTime();
            float target=Source.time;
            if((target<=0 && State.PlayedDuration>0) || target>=Source.clip.length)target=Source.clip.length-0.1f;
            Source.time=target;State.PlayedDuration=(double)target;
            if(pausing)Source.UnPause();else Source.Play();pausing=false;MarkResume();
        }
        public void StopPlayback() { Source.Stop();Playing=false;State.DspStartTime=-1;State.TimeStartTime=-1;State.PlayedDuration=0;State.Mode=0;State.VsMatchStartTime=0;syncWatch.Reset();Source.pitch=1f; }
        // Solo pruebas (Development Build): BBPC_SIM_AUDIOSTALL=desde-hasta (s de partida) deja al mezclador sin tiempo, como la CPU al 100 %, sin cargar la maquina.
        private sealed class MixerStall : MonoBehaviour
        {
            private double from,to;private volatile bool stall;private Func<double> clock;
            public void Range(string v,Func<double> now){var a=v.Split('-');from=double.Parse(a[0],System.Globalization.CultureInfo.InvariantCulture);to=double.Parse(a[1],System.Globalization.CultureInfo.InvariantCulture);clock=now;}
            private void Update(){if(clock!=null){double t=clock();stall=t>=from&&t<to;}}
            private void OnAudioFilterRead(float[] data,int channels){if(stall)System.Threading.Thread.Sleep(60);}
        }
        // Rama "ya paso" de VSPlay 0x2CE85C0: time = (ahora - inicio)/1000 acotado a la cancion, y Play.
        private void SeekToClock(long now)
        {
            float t=Mathf.Clamp((now-State.VsMatchStartTime)/1000f,0f,Source.clip.length-0.05f);if(!Source.isPlaying)Source.Stop();
            Source.time=t;State.PlayedDuration=(double)t;State.DspStartTime=AudioSettings.dspTime;State.TimeStartTime=(double)Clock.GetTime();if(!Source.isPlaying)Source.Play();
        }
        // Adaptacion de Windows: el original solo recoloca el audio al empezar y al volver de segundo plano. Aqui el audio se queda atras cuando el mezclador pierde bloques, asi que se recoloca con la misma formula
        // si se aleja mas de 150 ms del reloj de la partida, como mucho una vez por segundo. Por debajo de eso, la deriva normal entre el reloj de la tarjeta de sonido y el del PC (~0,5 ms por segundo medidos)
        // se absorbe con la velocidad del audio, 0,5 % como mucho (8 centesimas de semitono), sin saltos.
        private const double RealignSeconds=0.15;
        private void Realign()
        {
            double clock=Clock.PlayingTimestamp()/1000.0;if(clock<=0||clock>Source.clip.length-0.5||syncWatch.Elapsed.TotalSeconds-lastRealign<1)return;
            bool waiting=AudioSettings.dspTime<State.DspStartTime;double src=waiting?0:(double)Source.timeSamples/Source.clip.frequency;if(Math.Abs(src-clock)<=RealignSeconds){if(!waiting)Source.pitch=1f+Mathf.Clamp((float)(clock-src-0.01)*0.25f,-0.005f,0.005f);return;} // 10 ms = medio bloque del mezclador (timeSamples avanza por bloques)
            Source.pitch=1f;
            lastRealign=syncWatch.Elapsed.TotalSeconds;realigned++;if(waiting)Source.Stop();SeekToClock(SyncNow());
            Debug.Log("[BBPC.Sync] audio recolocado #"+realigned+" desfase="+((src-clock)*1000).ToString("F0")+" ms en "+clock.ToString("F2")+" s"+(waiting?" (aun sin empezar)":""));
        }
        // Diagnostico de sync: desfase entre la posicion real del AudioSource y el reloj del juego (PlayedDuration + dsp - DspStartTime), cada 2 s y 1 s tras reanudar.
        private float nextSyncLog,resumeLogAt=-1;
        private void Update()
        {
            if(Playing&&State.Mode==1&&Source!=null&&Source.clip!=null)Realign();
            if(!Playing||Source==null||Source.clip==null||State.DspStartTime<0||AudioSettings.dspTime<State.DspStartTime)return;
            if(Time.unscaledTime<nextSyncLog&&!(resumeLogAt>0&&Time.unscaledTime>=resumeLogAt))return;
            nextSyncLog=Time.unscaledTime+2f;resumeLogAt=-1;
            double clock=State.Mode==1?Clock.PlayingTimestamp()/1000.0:State.PlayedDuration+AudioSettings.dspTime-State.DspStartTime,src=(double)Source.timeSamples/Source.clip.frequency;
            Debug.Log("[BBPC.Sync] drift="+((src-clock)*1000).ToString("F1")+" ms src="+src.ToString("F3")+" clock="+clock.ToString("F3")+" loadType="+Source.clip.loadType+(syncWatch.IsRunning?" modo="+State.Mode+" servidor="+((SyncNow()-State.VsMatchStartTime)/1000.0).ToString("F3")+" atraso_dsp="+((SyncNow()-State.VsMatchStartTime)-(AudioSettings.dspTime-dspBase)*1000).ToString("F0")+" ms recolocado="+realigned:""));
        }
        private void MarkResume(){resumeLogAt=Time.unscaledTime+1f;}
        private void OnApplicationFocus(bool focus) { if(!focus && Playing && PauseOnFocusLoss)Pause(); }
    }
}
