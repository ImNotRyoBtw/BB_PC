using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    // Public artwork needs no account/bootstrap. Offline validation never enables network.
    public sealed class RecoveredCoverCache : MonoBehaviour
    {
        public bool AllowRemote;
        public int NetworkAttempts {get;private set;}
        public int ActiveRequests {get;private set;}
        public string LastError {get;private set;}
        internal string ValidationDirectory;
        private sealed class Entry {public Texture2D texture;public int users;public long used;}
        private readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>();
        private sealed class Job
        {
            public readonly List<Func<bool>> subscribers=new List<Func<bool>>();
            public bool Interested{get{foreach(var cancelled in subscribers)if(!cancelled())return true;return false;}}
        }
        private readonly Dictionary<string,Job> pending=new Dictionary<string,Job>();
        private readonly Dictionary<string,float> retryAfter=new Dictionary<string,float>();
        private long tick;
        // Antes 32 entradas / 2 descargas: con >32 portadas en uso (clasificacion: avatar + marco por fila) Decode devolvia null ("Cover image rejected") y el marco quedaba sin cargar.
        private const int MaxEntries=256,MaxConcurrent=6;
        // Presupuesto de decodificacion de portadas por frame (Texture2D.LoadImage corre en el hilo principal).
        private static int budgetFrame=-1;private static long budgetTicks;
        public bool CanDecode(){if(budgetFrame!=Time.frameCount){budgetFrame=Time.frameCount;budgetTicks=0;}return budgetTicks<8*System.Diagnostics.Stopwatch.Frequency/1000;}
        public bool InMemory(string key)=>entries.ContainsKey(key);
        public static string Key(string url){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(url))).Replace("-","").ToLowerInvariant();}
        public static string PublicUrl(SongImage cover)
        {
            foreach(var value in cover?.urls??new string[0])
            {Uri uri;if(Uri.TryCreate(value,UriKind.Absolute,out uri)&&(uri.Scheme=="https"||uri.Scheme=="http")&&uri.Host=="cdn.makeawesomeapps.com"&&uri.IsDefaultPort&&string.IsNullOrEmpty(uri.UserInfo)&&string.IsNullOrEmpty(uri.Query)&&uri.AbsolutePath.StartsWith("/mtools/beatmusic/",StringComparison.Ordinal)&&uri.AbsolutePath.EndsWith(".png",StringComparison.OrdinalIgnoreCase))return value;}
            return null;
        }
        private string DiskPath(string key)=>Path.Combine(ValidationDirectory??Path.Combine(RecoveredStorage.Root,"BBPC.Covers606"),key+".png");
        public Texture2D Acquire(string key)
        {
            Entry entry;if(entries.TryGetValue(key,out entry)){entry.users++;entry.used=++tick;return entry.texture;}
            string file=Path.Combine(Application.streamingAssetsPath,"Recovered606/Covers",key+".png");if(ValidationDirectory!=null||!File.Exists(file))file=DiskPath(key);
            if(!File.Exists(file))return null;
            try{return Decode(key,File.ReadAllBytes(file));}
            catch(IOException e){LastError=e.GetType().Name;return null;}
            catch(UnauthorizedAccessException e){LastError=e.GetType().Name;return null;}
        }
        private Texture2D Decode(string key,byte[] bytes)
        {
            if(bytes.Length>4*1024*1024)return null;
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,name="Cover-"+key};
            CanDecode();long t0=System.Diagnostics.Stopwatch.GetTimestamp();bool decoded=ImageConversion.LoadImage(texture,bytes,true);budgetTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-t0;RecoveredHitchDiag.Cost("Cover.LoadImage",t0);
            if(!decoded||texture.width>4096||texture.height>4096){DestroyTexture(texture);return null;}
            while(entries.Count>=MaxEntries)
            {
                string oldest=null;long stamp=long.MaxValue;foreach(var pair in entries)if(pair.Value.users==0&&pair.Value.used<stamp){oldest=pair.Key;stamp=pair.Value.used;}
                if(oldest==null){DestroyTexture(texture);return null;}DestroyTexture(entries[oldest].texture);entries.Remove(oldest);
            }
            entries.Add(key,new Entry{texture=texture,users=1,used=++tick});return texture;
        }
        public void Release(string key){Entry e;if(key!=null&&entries.TryGetValue(key,out e)){e.users=Math.Max(0,e.users-1);e.used=++tick;}}
        internal IEnumerator Fetch(string url,Action<Texture2D> completed,Func<bool> cancelled)
        {
            string key=Key(url);float until;
            if(cancelled()||!AllowRemote||retryAfter.TryGetValue(key,out until)&&Time.realtimeSinceStartup<until)yield break;
            while(Application.isPlaying&&!InMemory(key)&&!CanDecode()){if(cancelled())yield break;yield return null;}
            var cached=Acquire(key);if(cached!=null){completed(cached);yield break;}
            Job job;bool added=!pending.TryGetValue(key,out job);if(added){job=new Job();pending.Add(key,job);}
            job.subscribers.Add(cancelled);
            if(added)StartCoroutine(Download(url,key,job));
            try
            {
                while(pending.ContainsKey(key)){if(cancelled())yield break;yield return null;}
                if(cancelled())yield break;
                var texture=Acquire(key);if(texture!=null)completed(texture);
            }
            finally{job.subscribers.Remove(cancelled);}
        }
        private IEnumerator Download(string url,string key,Job job)
        {
            bool active=false;
            try
            {
                while(ActiveRequests>=MaxConcurrent){if(!job.Interested)yield break;yield return null;}
                if(!AllowRemote||!job.Interested)yield break;
                ActiveRequests++;active=true;NetworkAttempts++;
                using(var request=UnityWebRequest.Get(url))
                {
                    request.timeout=15;request.redirectLimit=0;UnityWebRequestAsyncOperation operation=null;
                    try{operation=request.SendWebRequest();}catch(InvalidOperationException e){LastError=e.Message;retryAfter[key]=Time.realtimeSinceStartup+30;}
                    if(operation==null)yield break;
                    while(!operation.isDone){if(!job.Interested){request.Abort();yield break;}if(request.downloadedBytes>4*1024*1024){request.Abort();break;}yield return null;}
                    if(request.result!=UnityWebRequest.Result.Success||request.responseCode!=200||request.downloadedBytes>4*1024*1024){LastError="Cover HTTP "+request.responseCode;Debug.LogWarning("[BBPC.Covers] fallo descarga "+request.result+" http="+request.responseCode+" "+url);retryAfter[key]=Time.realtimeSinceStartup+10;yield break;}
                    var bytes=request.downloadHandler.data;var texture=Decode(key,bytes);
                    if(texture==null){LastError="Cover image rejected";Debug.LogWarning("[BBPC.Covers] imagen rechazada (cache llena o formato) "+url);retryAfter[key]=Time.realtimeSinceStartup+10;yield break;}
                    Release(key);
                    try
                    {
                        string file=DiskPath(key);Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllBytes(file+".tmp",bytes);
                        if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
                    }
                    catch(IOException e){LastError=e.GetType().Name;}
                    catch(UnauthorizedAccessException e){LastError=e.GetType().Name;}
                }
            }
            finally{if(active)ActiveRequests--;pending.Remove(key);}
        }
        private static void DestroyTexture(Texture2D texture){if(Application.isPlaying)UnityEngine.Object.Destroy(texture);else UnityEngine.Object.DestroyImmediate(texture);}
        private void OnDestroy(){foreach(var entry in entries.Values)if(entry.texture!=null)DestroyTexture(entry.texture);entries.Clear();}
    }
    public sealed class RecoveredCoverBinding : MonoBehaviour
    {
        private SongImage descriptor;private bool needsRefresh;private bool preserveLayout;private bool fitParent;
        private Image spriteImage;private Sprite ownedSprite;private bool localSprite,localTexture;
        private Vector2 localTextureBounds,localFallbackSize;
        private Texture localFallbackTexture;
        private RecoveredCoverCache cache;private string key;private int generation;private bool owns;private RawImage image;private GameObject fallback;
        public string BoundKey=>key;
        public float NativeScale; // >0: sizeDelta = tamano nativo de la textura * escala (PkSliders.SetHeadIcon(IconInfo): 0.9)
        public bool Ready=>owns&&image!=null&&image.enabled&&image.gameObject.activeSelf;
        // StoragedSpritesManager.<LoadTexture>b__0 0x2CB6B1C; needBig=false for song cells.
        // Keep even the native wide-image clamp formula, rather than substituting a generic fitter.
        public static Vector2 OriginalCellSize(int width,int height)
        {if(width<=0||height<=0)throw new ArgumentOutOfRangeException("Cover dimensions");float w=(float)width/height*230f,h=230f;if(w>260f){h=260f/w*260f;w=260f;}return new Vector2(w,h);}
        public void Bind(RecoveredCoverCache source,SongImage cover,RawImage target,GameObject placeholder,bool preserveLayout=false,bool fitParent=false)
        {
            this.preserveLayout=preserveLayout;this.fitParent=fitParent;
            needsRefresh=false;localSprite=false;localTexture=false;descriptor=cover;ResetBinding();cache=source;spriteImage=null;if(target!=image)authoredCaptured=false;image=target;if(useAuthoredBox)CaptureAuthored();fallback=placeholder;if(image==null)return;image.enabled=false;if(fallback!=null)fallback.SetActive(true);
            string url=RecoveredCoverCache.PublicUrl(cover);if(url==null)return;key=RecoveredCoverCache.Key(url);
            var texture=(!cache.AllowRemote||!Application.isPlaying||cache.InMemory(key)||cache.CanDecode())?cache.Acquire(key):null;if(texture!=null){Display(texture);return;}
            if(cache.AllowRemote&&Application.isPlaying)
            {
                int version=generation;string boundKey=key;
                cache.StartCoroutine(cache.Fetch(url,result=>{if(this!=null&&version==generation&&isActiveAndEnabled)Display(result);else source.Release(boundKey);},()=>this==null||version!=generation));
            }
        }
        // BoxModel.GetImageType: draw_info.type 2 = Tiled, 1 = Sliced, otro = Simple.
        private static Image.Type BoxImageType(SongImage cover){return cover==null?Image.Type.Simple:cover.drawType==2?Image.Type.Tiled:cover.drawType==1?Image.Type.Sliced:Image.Type.Simple;}
        public bool BindLocalSprite(RecoveredCoverCache source,SongImage cover,Image target)
        {
            needsRefresh=false;localSprite=true;localTexture=false;descriptor=cover;ResetBinding();cache=source;image=null;fallback=null;spriteImage=target;
            if(target==null)return false;
            target.enabled=false;target.sprite=null;
            string url=RecoveredCoverCache.PublicUrl(cover);if(url==null)return false;
            key=RecoveredCoverCache.Key(url);
            var texture=cache.Acquire(key);if(texture==null)return false;
            owns=true;
            // NameBoxHelper.LoadBorderTexture: Sprite.Create(tex,rect,pivot .5,ppu 100,..., border=BoxModel.GetBorderWithDefault) SIEMPRE con borde (cualquier type; Tiled tambien).
            ownedSprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(.5f,.5f),100f,0,SpriteMeshType.FullRect,cover!=null?cover.drawBorder:Vector4.zero);
            target.type=BoxImageType(cover);target.sprite=ownedSprite;target.enabled=true;
            return true;
        }
        // Como BindLocalSprite, pero si no esta en disco/memoria lo descarga (cache de portadas) y lo aplica al llegar.
        public bool BindSprite(RecoveredCoverCache source,SongImage cover,Image target)
        {
            if(BindLocalSprite(source,cover,target))return true;
            string url=RecoveredCoverCache.PublicUrl(cover);if(url==null||target==null||!source.AllowRemote||!Application.isPlaying)return false;
            int version=generation;string boundKey=key;
            source.StartCoroutine(source.Fetch(url,tex=>{if(version==generation&&this!=null&&isActiveAndEnabled){owns=true;ownedSprite=Sprite.Create(tex,new Rect(0,0,tex.width,tex.height),new Vector2(.5f,.5f),100f,0,SpriteMeshType.FullRect,cover!=null?cover.drawBorder:Vector4.zero);target.type=BoxImageType(cover);target.sprite=ownedSprite;target.enabled=true;}else source.Release(boundKey);},()=>version!=generation||this==null));
            return false;
        }
        public bool BindLocalTexture(RecoveredCoverCache source,SongImage cover,RawImage target,Vector2 bounds,Texture placeholder=null,Vector2 placeholderSize=default)
        {
            if(bounds.x<=0||bounds.y<=0)throw new ArgumentOutOfRangeException("bounds");
            needsRefresh=false;localSprite=false;localTexture=true;descriptor=cover;ResetBinding();
            cache=source;spriteImage=null;image=target;fallback=null;localTextureBounds=bounds;
            localFallbackTexture=placeholder;localFallbackSize=placeholderSize;
            if(target==null)return false;target.enabled=false;
            // Keep the optional authored fallback in the binding so lifecycle rebinds restore it.
            if(placeholder!=null)
            {
                target.texture=placeholder;target.rectTransform.sizeDelta=placeholderSize;
                target.enabled=true;target.gameObject.SetActive(true);
            }
            string url=RecoveredCoverCache.PublicUrl(cover);if(url==null)return false;
            key=RecoveredCoverCache.Key(url);var texture=cache.Acquire(key);if(texture==null)return false;
            owns=true;target.texture=texture;
            float height=bounds.y,width=height*texture.width/texture.height;
            if(width>bounds.x){height*=bounds.x/width;width=bounds.x;}
            target.rectTransform.sizeDelta=new Vector2(width,height);
            target.gameObject.SetActive(true);target.enabled=true;return true;
        }
        public Vector2 fitBox;
        // useAuthoredBox: la caja de ajuste es el rect authored del RawImage (p.ej. BFIcon 200x200); se centra en su centro authored aunque el pivote/anclas no sean centrales.
        public bool useAuthoredBox;
        // fitBox = (wi,hi) que pasa el caller original a BFCoverComponent.UpdateRole/UpdateTexture (o BFCoverNetImage 270x260): LoadTexture b__0 hace ajuste UNIFORME dentro de esa caja (nunca estira ni usa el rect authored).
        private bool authoredCaptured;private Vector2 authoredSize,authoredCenter;
        private void CaptureAuthored()
        {
            if(authoredCaptured||image==null)return;authoredCaptured=true;
            var r=image.rectTransform;authoredSize=r.rect.size;authoredCenter=r.anchoredPosition+Vector2.Scale(new Vector2(.5f,.5f)-r.pivot,authoredSize);
        }
        private void Display(Texture2D texture)
        {
            owns=true;image.texture=texture;
            if(fitParent)
            {
                // fitBox != 0 / useAuthoredBox: caja fija centrada en su centro authored (RecordDialog.LoadTexture); si no, rect del padre centrado.
                // Con anclas estiradas sizeDelta se SUMA al padre (banner enorme): se fuerzan anclas/pivote centrales.
                var rt=image.rectTransform;
                if(useAuthoredBox&&!authoredCaptured)CaptureAuthored();
                bool box=fitBox!=Vector2.zero||useAuthoredBox&&authoredSize.x>1f;
                var bounds=fitBox!=Vector2.zero?fitBox:useAuthoredBox&&authoredSize.x>1f?authoredSize:((RectTransform)image.transform.parent).rect.size;
                float scale=Mathf.Min(bounds.x/texture.width,bounds.y/texture.height);
                var size=new Vector2(texture.width*scale,texture.height*scale);
                if(box&&useAuthoredBox&&authoredSize.x>1f)
                {
                    rt.sizeDelta=size;rt.anchoredPosition=authoredCenter-Vector2.Scale(new Vector2(.5f,.5f)-rt.pivot,size);
                }
                else if(box)rt.sizeDelta=size;
                else
                {
                    rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);rt.pivot=new Vector2(.5f,.5f);rt.sizeDelta=size;rt.anchoredPosition=Vector2.zero;
                }
            }
            else if(NativeScale>0f)image.rectTransform.sizeDelta=new Vector2(texture.width*NativeScale,texture.height*NativeScale);
            else if(!preserveLayout)image.rectTransform.sizeDelta=OriginalCellSize(texture.width,texture.height);
            image.gameObject.SetActive(true);image.enabled=true;if(fallback!=null)fallback.SetActive(false);
        }
        private void ResetBinding()
        {
            generation++;if(cache!=null&&owns)cache.Release(key);owns=false;
            if(image!=null){image.enabled=false;image.texture=null;}
            if(spriteImage!=null){spriteImage.enabled=false;spriteImage.sprite=null;}
            if(ownedSprite!=null){if(Application.isPlaying)Destroy(ownedSprite);else DestroyImmediate(ownedSprite);}ownedSprite=null;key=null;
        }
        private void OnEnable(){needsRefresh=cache!=null&&(descriptor!=null||localTexture&&localFallbackTexture!=null);}
        private void LateUpdate(){if(needsRefresh){needsRefresh=false;if(localSprite)BindLocalSprite(cache,descriptor,spriteImage);else if(localTexture)BindLocalTexture(cache,descriptor,image,localTextureBounds,localFallbackTexture,localFallbackSize);else Bind(cache,descriptor,image,fallback,preserveLayout,fitParent);}}
        private void OnDisable(){ResetBinding();}
        private void OnDestroy(){ResetBinding();}
    }
}
