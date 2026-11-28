using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Video;
namespace BBPC.UnityRuntime
{
    // Original background prefabs with a video (e.g. Twiddle Finger "bg2_video_*"): Canvas(World Space)+RawImage(RenderTexture)+VideoPlayer(URL).
    // BgVideoPlayer.AddVideo(url) reads the mp4 that SimpleAssetBundleManager.GetVideoPath wrote from the TextAsset "<prefab>_video".
    // Windows port: the converter extracts the mp4 and records the canvas/rect data; here a quad with the same world size shows the RenderTexture.
    public sealed class RecoveredBgVideoHost : MonoBehaviour
    {
        public RenderTexture texture;public Material material;public VideoPlayer player;
        void OnDestroy(){try{if(player!=null)player.Stop();}catch{}if(texture!=null){texture.Release();Destroy(texture);}if(material!=null)Destroy(material);}
    }
    public static class RecoveredBgVideo
    {
        public static void Attach(RecoveredRoleSource source,string prefab,GameObject background)
        {
            if(source==null||source.videos==null||background==null||string.IsNullOrEmpty(source.directory))return;
            var info=source.videos.FirstOrDefault(v=>v.prefab==prefab);if(info==null)return;
            string path=Path.Combine(source.directory,info.file.Replace('/',Path.DirectorySeparatorChar));
            if(!File.Exists(path)){Debug.LogWarning("[BBPC.Video] falta el mp4 "+path);return;}
            try
            {
                var go=new GameObject("Video",typeof(MeshFilter),typeof(MeshRenderer));
                var quad=new Mesh{name="VideoQuad",vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(-.5f,.5f,0),new Vector3(.5f,.5f,0)},uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(0,1),new Vector2(1,1)},triangles=new[]{0,2,1,2,3,1}};quad.RecalculateBounds();go.GetComponent<MeshFilter>().sharedMesh=quad;
                go.transform.SetParent(background.transform,false);go.transform.localPosition=Vector3.zero;
                go.transform.localScale=new Vector3(info.size[0]*info.scale[0],info.size[1]*info.scale[1],1);
                var rt=new RenderTexture(info.rtWidth>0?info.rtWidth:1280,info.rtHeight>0?info.rtHeight:720,0,RenderTextureFormat.ARGB32);rt.Create();
                var mat=new Material(Shader.Find("Sprites/Default")){mainTexture=rt};
                var mr=go.GetComponent<MeshRenderer>();mr.sharedMaterial=mat;mr.sortingOrder=info.order;mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;mr.receiveShadows=false;
                var vp=go.AddComponent<VideoPlayer>();vp.playOnAwake=false;vp.source=VideoSource.Url;vp.url=path;vp.renderMode=VideoRenderMode.RenderTexture;vp.targetTexture=rt;
                vp.audioOutputMode=VideoAudioOutputMode.None;vp.isLooping=info.looping;vp.skipOnDrop=true;
                vp.errorReceived+=(p,m)=>Debug.LogWarning("[BBPC.Video] "+prefab+": "+m);
                vp.Play();
                var host=go.AddComponent<RecoveredBgVideoHost>();host.texture=rt;host.material=mat;host.player=vp;
                Debug.Log("[BBPC.Video] "+prefab+" "+info.file+" "+rt.width+"x"+rt.height+" order="+info.order);
            }
            catch(System.Exception e){Debug.LogWarning("[BBPC.Video] "+prefab+": "+e.Message);}
        }
    }
}
