using System;
using BBPC.Gameplay;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    public sealed class WindowsLaneInput : MonoBehaviour
    {
        public readonly PersistentLaneInput State=new PersistentLaneInput();
        public Action<LaneContact> Sample;
        public Func<float> ReadPlayingTime;
        public Camera ViewportCamera;
        public bool Reading;
        // Automated replays use Sample directly. Do not mix desktop typing with their oracle.
        public bool ReadHardware=true;
        public int Samples { get; private set; }
        private static readonly KeyCode[] keys={KeyCode.D,KeyCode.F,KeyCode.J,KeyCode.K};
        private void Emit(LaneContact contact) { Samples++;Sample?.Invoke(contact); }
        private void Update()
        {
            if(!Reading || !ReadHardware || ReadPlayingTime==null || ViewportCamera==null)return;
            float now=ReadPlayingTime();
            for(int key=0;key<4;key++)
            {
                SampleSlot(key,key,Input.GetKey(keys[key]),Input.GetKeyDown(keys[key]),false,now);
            }
            Rect rect=ViewportCamera.pixelRect;Vector2 point=Input.mousePosition;
            bool inside=rect.Contains(point);
            int lane=Mathf.Clamp((int)((point.x-rect.x)/rect.width*4),0,3);
            // PlayRoomLeanTouches.JudgeTouchInfos 0x2D2368C: al pasar el dedo a otro carril se suelta el anterior y empieza un toque nuevo en el siguiente (y suma un clic, 0x2D1A05C).
            SampleSlot(4,lane,Input.GetMouseButton(0)&&inside,(Input.GetMouseButtonDown(0)&&inside)||(State.HasSlot(4)&&lane!=mouseLane),!inside,now);
            mouseLane=lane;
        }
        private int mouseLane;
        // OnFingerDown/OnFingerUp del original no pierden pulsaciones mas cortas que un fotograma ni soltar y volver a pulsar dentro del mismo: GetKeyDown abre siempre un toque nuevo.
        private void SampleSlot(int slot,int lane,bool held,bool down,bool canceled,float now)
        {
            if(State.HasSlot(slot)&&(down||!held))Emit(State.End(slot,canceled));
            if(held||down)Emit(State.HasSlot(slot)?State.Continue(slot,lane):State.Begin(slot,lane,now));
            if(!held&&State.HasSlot(slot))Emit(State.End(slot,canceled));
        }
        public void CancelContacts()
        { for(int slot=0;slot<5;slot++)if(State.HasSlot(slot))Emit(State.End(slot,true)); }
        public bool KeepReadingOnFocus; private bool lostWhileReading;
        private void OnApplicationFocus(bool focus) { Debug.Log("[BBPC.Input] focus=" + focus + " Reading=" + Reading + " lost=" + lostWhileReading + " keep=" + KeepReadingOnFocus); if(!focus){if(Reading)lostWhileReading=true;Reading=false;CancelContacts();} else {if(lostWhileReading&&KeepReadingOnFocus)Reading=true;lostWhileReading=false;} } // online: no hay pausa, al volver el foco se reanuda la lectura (si no, los clics quedaban muertos); un 2o evento focus=false (Unity lo repite al minimizar) no debe borrar lostWhileReading // Controller freezes the session; contacts are sampled on explicit resume.
        private void OnDisable() { CancelContacts(); }
    }
}
