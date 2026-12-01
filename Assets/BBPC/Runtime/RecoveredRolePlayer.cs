using System.Linq;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    // Drives the RecoveredSpriteAnimator(s) of a role instance created with RecoveredDynamicRoles.InstantiateRole (UI screens have no PlayRoom presenter to sample them).
    // Idle = the controller's "idle" state if it exists, otherwise its native default state (same rule as RecoveredSpriteAnimator.DefaultState; exact original idle name still unverified).
    // Uses unscaled time so skin previews keep animating while a dialog pauses the game.
    public sealed class RecoveredRolePlayer : MonoBehaviour
    {
        private RecoveredSpriteAnimator[] animators=new RecoveredSpriteAnimator[0];private float[] starts=new float[0];
        public static RecoveredRolePlayer Attach(GameObject root,bool playIdle=true)
        {
            if(root==null)return null;
            var player=root.GetComponent<RecoveredRolePlayer>();if(player==null)player=root.AddComponent<RecoveredRolePlayer>();
            player.animators=root.GetComponentsInChildren<RecoveredSpriteAnimator>(true);player.starts=new float[player.animators.Length];
            if(playIdle)player.PlayIdle();return player;
        }
        public bool Play(string state)
        {
            bool any=false;
            for(int i=0;i<animators.Length;i++)if(animators[i].HasState(state)&&animators[i].Play(state)){starts[i]=Time.unscaledTime;animators[i].Sample(0);any=true;}
            return any;
        }
        // replay=true (RecoveredIdleReplay, BoyAnimator.PlayIdleIfNeed): only animators with an "idle" state are relaunched; a looping animator without idle (e.g. sonic_fly on the root of "_ugoku" prefabs)
        // keeps running, otherwise it restarted every 0.5 s and the role bobbed at 2 Hz instead of its 3 s cycle.
        public void PlayIdle(bool replay=false)
        {
            for(int i=0;i<animators.Length;i++){if(replay&&animators[i].Loop&&!animators[i].HasState("idle"))continue;string state=animators[i].DefaultState;if(state!=null&&animators[i].Play(state)){starts[i]=Time.unscaledTime;animators[i].Sample(0);}}
        }
        private float traceT0=-1;private int traceStep;private static readonly bool trace=System.Environment.GetEnvironmentVariable("BBPC_ROLE_TRACE")=="1";
        private void Update()
        {
            for(int i=0;i<animators.Length;i++)animators[i].Sample(Time.unscaledTime-starts[i]);
            if(!trace)return;if(traceT0<0)traceT0=Time.unscaledTime;float e=Time.unscaledTime-traceT0;
            if(traceStep<7&&e>=traceStep*1f){traceStep++;Bounds b=default;bool has=false;foreach(var r in GetComponentsInChildren<SpriteRenderer>(false)){if(r.sprite==null||!r.enabled)continue;if(!has){b=r.bounds;has=true;}else b.Encapsulate(r.bounds);}
                Debug.Log("[BBPC.RoleTrace] "+name+" t="+e.ToString("0.0")+" pos="+transform.localPosition.ToString("0.000")+" scale="+transform.localScale.ToString("0.000")+" bounds="+(has?b.center.ToString("0.000")+" size="+b.size.ToString("0.000"):"none")+" anims="+animators.Length);}
        }
        // World height of the visible sprites (0 when nothing is drawn yet).
        public float SpriteHeight()
        {
            Bounds bounds=default;bool has=false;
            foreach(var r in GetComponentsInChildren<SpriteRenderer>(false)){if(r.sprite==null||!r.enabled)continue;if(!has){bounds=r.bounds;has=true;}else bounds.Encapsulate(r.bounds);}
            return has?bounds.size.y:0f;
        }
        // Uniformly scales the role so its sprites are 'targetHeight' tall (RoleQueue.NormalizeHeight 0x2AF9020 equivalent; the original constant is unconfirmed, so the caller passes it).
        public bool FitHeight(float targetHeight)
        {
            float height=SpriteHeight();if(height<=0.0001f||targetHeight<=0)return false;
            transform.localScale*=targetHeight/height;return true;
        }
    }
}
