using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    // Windows-only asset adapter. The sidecar reads serialized data; it does not load Android code.
    public static class RecoveredDynamicRoles
    {
        private sealed class Pack {public RecoveredRoleSource source;public RecoveredCoverCache icons;public Texture2D dark,light;public readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>();public readonly List<Texture2D> textures=new List<Texture2D>();public readonly Dictionary<string,Texture2D> textureFiles=new Dictionary<string,Texture2D>();}
        public sealed class Job {public string bundle;public SongItem item;public Dictionary<string,string> fallbacks;public float cameraSize;public bool optionalRoots;}
        public sealed class Defaults {public Dictionary<string,string> resources;public float cameraSize;}
        public sealed class FileEntry {public string path,sha256;}
        public sealed class Files {public FileEntry[] files;}
        // DCS treats [Serializable] fields as required in the Unity Player. Error/success envelopes differ.
        public sealed class Receipt {public bool success;public string error,sourceSha256;}
        public static Receipt ReadReceipt(string json)=>SongCatalog.Read<Receipt>(json);
        private static readonly Dictionary<string,Pack> stages=new Dictionary<string,Pack>();
        private static readonly Dictionary<string,Pack> bundles=new Dictionary<string,Pack>();
        public static RecoveredRoleSource ForStage(string sid,string aid)=>stages.TryGetValue(sid+"\u001f"+(aid??""),out var pack)?pack.source:null;
        public static bool Contains(string md5)=>bundles.ContainsKey(md5);
        public static Texture2D ProgressTexture(string md5,bool light)=>bundles.TryGetValue(md5,out var pack)?light?pack.light:pack.dark:null;
        public static bool HasPrefab(string md5,string name)=>bundles.TryGetValue(md5,out var pack)&&pack.source.prefabs.Any(p=>p.name==name);
        public static string Json<T>(T value)
        {using(var stream=new MemoryStream()){new DataContractJsonSerializer(typeof(T),new DataContractJsonSerializerSettings{UseSimpleDictionaryFormat=true,MaxItemsInObjectGraph=2000000}).WriteObject(stream,value);return Encoding.UTF8.GetString(stream.ToArray());}}
        public static string PackKey(SongItem item,string filesHash)=>RecoveredContentBytes.Hash(Encoding.UTF8.GetBytes("Windows2022.3.62f3/adapter2\n"+Json(item.stage.game_config)+"\n"+item.stage.game_config.asset.md5+"\n"+filesHash)).Substring(0,32);
        public static string SafePath(string root,string relative)
        {
            string prefix=Path.GetFullPath(root)+Path.DirectorySeparatorChar,path=Path.GetFullPath(Path.Combine(root,relative));
            if(Path.IsPathRooted(relative)||!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Converted path escapes cache");return path;
        }
        private static volatile bool converterVerified;
        private static volatile bool serializerWarm;
        // DataContractJsonSerializer<RecoveredRoleSource> builds its type graph on first use (~seconds); doing it while the worker runs hides that cost behind the conversion.
        private static void WarmSourceSerializer()
        {
            if(serializerWarm||Environment.GetEnvironmentVariable("BBPC_LOAD")=="seq")return;serializerWarm=true;
            Task.Run(()=>{try{RecoveredRoleAssets.ReadSource("{\"version\":\"warm\",\"assets\":[{\"id\":\"w\",\"vertices\":[[0,0]],\"triangles\":[0]}]}");}catch(Exception){}});
        }
        // Worker phases -> 0..1: load .00-.05, visit .05-.15, sprites (atlas decode + sprite export) .15-.70, atlas PNG encode tail .70-.97, json .97-1.
        public static volatile float WorkerProgress;
        private static void ParseWorkerProgress(string line)
        {
            try
            {
                var p=line.Split(' ');if(p.Length<3)return;var dt=p[1].Split('/');int d=int.Parse(dt[0]),t=Math.Max(1,int.Parse(dt[1]));float f=Math.Min(1f,(float)d/t),v;
                switch(p[2]){case "load":v=.05f;break;case "visit":v=.15f;break;case "sprites":v=.15f+.55f*f;break;case "atlases":v=.70f+.27f*f;break;case "json":v=.97f;break;case "done":v=1f;break;default:return;}
                if(v>WorkerProgress)WorkerProgress=v;
            }catch{}
        }
        private static RecoveredRoleSource Convert(string converter,string directory,Job job,CancellationToken cancellation)
        {
            // Pinned local tools and schema are included in the build fingerprint. No downloaded executable.
            var swP=Stopwatch.StartNew();bool ranWorker=false;
            var files=SongCatalog.Read<Files>(File.ReadAllText(Path.Combine(converter,"files.json")));
            // Carga (BBPC_LOAD=seq = comportamiento anterior): los ficheros del conversor son de solo lectura dentro de la build; se comprueban una vez por sesion.
            bool seq=Environment.GetEnvironmentVariable("BBPC_LOAD")=="seq";
            if(seq||!converterVerified)
            {int vi=0;foreach(var entry in files.files){if(RecoveredContentBytes.Hash(File.ReadAllBytes(SafePath(converter,entry.path)))!=entry.sha256)throw new InvalidDataException("Stage converter file integrity failed");vi++;float vp=.03f*vi/Math.Max(1,files.files.Length);if(vp>WorkerProgress)WorkerProgress=vp;}converterVerified=true;}
            UnityEngine.Debug.Log("[BBPC.Load] convert.verifyConverterFiles "+swP.ElapsedMilliseconds+" ms");swP.Restart();
            Directory.CreateDirectory(directory);string sourcePath=Path.Combine(directory,"source.json"),receiptPath=Path.Combine(directory,"result.json");
            if(!File.Exists(receiptPath)||!File.Exists(sourcePath)||!ReadReceipt(File.ReadAllText(receiptPath)).success)
            {
                ranWorker=true;WarmSourceSerializer();string jobPath=Path.Combine(directory,"job.json");File.WriteAllText(jobPath,Json(job));
                string exe=Path.Combine(converter,"StagePackWorker.exe"),schema=Path.Combine(converter,"schema.bundle");
                foreach(string value in new[]{jobPath,directory,schema})if(value.Contains("\""))throw new InvalidDataException("Invalid converter argument");
                var start=new ProcessStartInfo(exe,"\""+jobPath+"\" \""+directory+"\" \""+schema+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=converter,RedirectStandardError=true,RedirectStandardOutput=true};
                using(var process=Process.Start(start))
                {
                    if(LowPriority)try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(Exception){} // ya termino
                    // Real worker progress: lines "PROGRESS <done>/<total> <phase>" on stdout -> WorkerProgress 0..1 (monotonic), read by PrepareCore for the progress bar.
                    var outText=new StringBuilder();
                    process.OutputDataReceived+=(sender,ev)=>{if(ev.Data==null)return;lock(outText)outText.AppendLine(ev.Data);if(ev.Data.StartsWith("PROGRESS "))ParseWorkerProgress(ev.Data);};
                    process.BeginOutputReadLine();var stderr=process.StandardError.ReadToEndAsync();
                    var watch=Stopwatch.StartNew();
                    while(!process.WaitForExit(100))
                    {
                        if(cancellation.IsCancellationRequested){KillWorker(process);throw new OperationCanceledException(cancellation);}
                        if(watch.Elapsed.TotalSeconds>180){KillWorker(process);throw new TimeoutException("Owned stage converter exceeded 180 seconds");}
                    }
                    process.WaitForExit();stderr.Wait();string stdoutText;lock(outText)stdoutText=outText.ToString();File.WriteAllText(Path.Combine(directory,"conversion.log"),stdoutText+stderr.Result);
                    if(process.ExitCode!=0)throw new NotSupportedException(File.Exists(receiptPath)?ReadReceipt(File.ReadAllText(receiptPath)).error:"Stage converter failed without receipt");
                }
            }
            UnityEngine.Debug.Log("[BBPC.Load] convert.worker "+swP.ElapsedMilliseconds+" ms ran="+ranWorker);swP.Restart();
            RecoveredStageParticles.EnsureExport(converter,directory);
            UnityEngine.Debug.Log("[BBPC.Load] convert.particleWorker "+swP.ElapsedMilliseconds+" ms");swP.Restart();
            var receipt=ReadReceipt(File.ReadAllText(receiptPath));byte[] bytes=File.ReadAllBytes(sourcePath);
            if(!receipt.success||RecoveredContentBytes.Hash(bytes)!=receipt.sourceSha256)throw new InvalidDataException("Converted manifest integrity failed");
            var source=RecoveredRoleAssets.ReadSource(Encoding.UTF8.GetString(bytes));
            if(source.version!="6.0.6"||source.converterVersion!=2||source.stage.bundleMd5!=job.item.stage.game_config.asset.md5)throw new InvalidDataException("Converted asset identity/version mismatch");
            var cfg=job.item.stage.game_config;
            if(!source.stage.bfs.SequenceEqual(cfg.bfs)||!source.stage.gfs.SequenceEqual(cfg.gfs)||!source.stage.bosses.SequenceEqual(cfg.bosses)||!source.stage.bgs.SequenceEqual(cfg.bgs))throw new InvalidDataException("Converted actor configuration mismatch");
            UnityEngine.Debug.Log("[BBPC.Load] convert.readSource "+swP.ElapsedMilliseconds+" ms ("+bytes.Length/1024+" KB)");swP.Restart();
            // Recien convertido por el worker propio (PNG escritos y hasheados desde memoria hace instantes, source.json ya verificado): no se vuelven a leer ~100 MB. En caché: hash en 2 hilos.
            var groups=source.assets.GroupBy(sprite=>sprite.resource).ToList();
            foreach(var texture in groups)if(texture.Select(sprite=>sprite.sha256).Distinct().Count()!=1)throw new InvalidDataException("Converted sprite/atlas integrity failed");
            if(seq||!ranWorker)
            {
                bool bad=false;
                Parallel.ForEach(groups,new ParallelOptions{MaxDegreeOfParallelism=seq?1:2},texture=>{if(!bad&&RecoveredContentBytes.Hash(File.ReadAllBytes(SafePath(directory,texture.Key)))!=texture.First().sha256)bad=true;});
                if(bad)throw new InvalidDataException("Converted sprite/atlas integrity failed");
            }
            UnityEngine.Debug.Log("[BBPC.Load] convert.textureIntegrity "+swP.ElapsedMilliseconds+" ms");
            // The art cache is shared by identical bundle/config across variants, never their access grants.
            source.stage.sid=job.item.stage.sid;source.stage.aid=job.item.stage.aid;source.directory=directory;
            // Sello para RecoveredCachePrune: hash de files.json con el que este pack es vigente.
            try{string fh=RecoveredContentBytes.Hash(File.ReadAllBytes(Path.Combine(converter,"files.json"))),sp=Path.Combine(directory,"files.hash");if(!File.Exists(sp)||File.ReadAllText(sp)!=fh)File.WriteAllText(sp,fh);}catch(Exception){}
            return source;
        }
        // PrefabsList.SavePrefab 0x2E21BF0: a role name that is not in the stage bundle is looked up in Resources "RolePrefabs/{BF,GF,BOSS,BG}/<name>"; if that is also absent the
        // original does NOT fail: BOSS -> RolePrefabs/BOSS/BOSS_selfmade, GF -> GF_selfmade, BF -> BF_selfmade (BG keeps a null prefab). The worker throws
        // "Original root unavailable: NAME" for such names, so the missing name is mapped to the type's *_selfmade fallback and the conversion is repeated.
        private static RecoveredRoleSource ConvertWithFallbacks(string converter,string directory,Job job,CancellationToken cancellation)
        {
            var cfg=job.item.stage.game_config;
            for(int attempt=0;;attempt++)
            {
                try{return Convert(converter,directory,job,cancellation);}
                catch(Exception e) when(attempt<24)
                {
                    var m=System.Text.RegularExpressions.Regex.Match(e.Message??"","Original root unavailable: (\\S+)");if(!m.Success)throw;
                    string name=m.Groups[1].Value.Trim().TrimEnd('.',',',';');if(job.fallbacks.ContainsKey(name))throw;
                    string type=cfg.bosses!=null&&cfg.bosses.Contains(name)?"BOSS":cfg.gfs!=null&&cfg.gfs.Contains(name)?"GF":cfg.bfs!=null&&cfg.bfs.Contains(name)?"BF":cfg.bgs!=null&&cfg.bgs.Contains(name)?"bg":null;
                    string key=type==null?null:(type=="bg"?"bg_selfmade":type+"_selfmade");
                    if(key==null||!job.fallbacks.TryGetValue(key,out var path))throw;
                    job.fallbacks[name]=path;UnityEngine.Debug.Log("[BBPC.Roles] "+name+" no está en el bundle ni en RolePrefabs: se usa "+key+" como el original (PrefabsList.SavePrefab)");
                    var receipt=Path.Combine(directory,"result.json");try{if(File.Exists(receipt))File.Delete(receipt);}catch{}
                }
            }
        }
        public static IEnumerator Prepare(SongItem item,string bundle,Action<string> failed,Action<float> progress,Func<bool> cancelled,bool allowNetwork)=>PrepareCore(item,bundle,failed,progress,cancelled,allowNetwork,false);
        // asRole: the pack is a standalone BF/GF skin bundle (see PrepareRole). It is cached in 'roles' and never evicts the selected stage pack.
        private static IEnumerator PrepareCore(SongItem item,string bundle,Action<string> failed,Action<float> progress,Func<bool> cancelled,bool allowNetwork,bool asRole)
        {
            string converter=Path.Combine(Application.streamingAssetsPath,"Recovered606/StageConverter");
            if(!File.Exists(Path.Combine(converter,"StagePackWorker.exe"))){failed("Conversor Windows no incluido en esta build");yield break;}
            string key=PackKey(item,RecoveredContentBytes.Hash(File.ReadAllBytes(Path.Combine(converter,"files.json"))));
            RecoveredCachePrune.Start(converter,key);
            string directory=Path.Combine(RecoveredStorage.Root,"BBPC.Content606/packs-v2",key);
            // Native camera fallback and original default actors already validated in Dunk/PlayRoom.
            var defaults=SongCatalog.Read<Defaults>(File.ReadAllText(Path.Combine(converter,"defaults.json")));
            var job=new Job{bundle=bundle,item=item,cameraSize=defaults.cameraSize,fallbacks=new Dictionary<string,string>()};
            foreach(var entry in defaults.resources)
            {var load=Resources.LoadAsync<GameObject>(entry.Value);yield return load;if(cancelled())yield break;if(load.asset!=null)job.fallbacks.Add(entry.Key,entry.Value);}
            var swConv=Stopwatch.StartNew();
            var cancellation=new CancellationTokenSource();var task=Task.Run(()=>asRole?ConvertRole(converter,directory,job,cancellation.Token):ConvertWithFallbacks(converter,directory,job,cancellation.Token));
            // Observe completion even if the selected screen is cancelled; do not leave an unobserved fault.
            if(!asRole)WorkerProgress=0f;
            while(!task.IsCompleted){if(cancelled())cancellation.Cancel();if(!asRole)progress(WorkerProgress*.6f);yield return null;}
            cancellation.Dispose();
            UnityEngine.Debug.Log("[BBPC.Pack] conversion "+swConv.ElapsedMilliseconds+" ms key="+key);
            if(task.IsFaulted)
            {
                var error=task.Exception.GetBaseException();
                // Cancelar es parte del uso normal (salir de una pagina, elegir otra celda): Task.Run deja la OperationCanceledException como fallo y salia en rojo en la consola.
                if(error is OperationCanceledException&&cancellation.IsCancellationRequested){UnityEngine.Debug.Log("[BBPC.Pack] conversion cancelada key="+key);if(!cancelled())failed("Conversión Windows cancelada");yield break;}
                DebugException(error);if(!cancelled())failed("Conversión Windows: "+error.GetType().Name+": "+error.Message);yield break;}
            if(cancelled())yield break;
            var pack=new Pack{source=task.Result};string errorText=null;
            // Hitch fix (carga-20261208): the PNG files are read AND decoded on a worker thread (RecoveredPngRaw; was ImageConversion.LoadImage = 125-500 ms per atlas on the main thread);
            // the main thread only uploads the raw RGBA (LoadRawTextureData+Apply). Unsupported PNG flavours fall back to LoadImage. The loop yields only after a ~8 ms frame budget.
            var order=new List<string>();var pngs=new Dictionary<string,PngJob>();
            foreach(var a0 in pack.source.assets){if(a0.resource==null||pngs.ContainsKey(a0.resource))continue;string rp=null;try{rp=SafePath(directory,a0.resource);}catch{}if(rp==null)continue;pngs[a0.resource]=new PngJob{path=rp};order.Add(a0.resource);}
            var gate=new int[3];// [0]=textures consumed, [1]=stop flag, [2]=next texture index to decode. Decode threads run at most 3 textures ahead (bounded memory); 2 threads (BBPC_LOAD=seq: 1, as before).
            int decThreads=Environment.GetEnvironmentVariable("BBPC_LOAD")=="seq"?1:Math.Max(1,Math.Min(2,Environment.ProcessorCount));
            for(int th=0;th<decThreads;th++)
            Task.Run(()=>{while(true){int k=Interlocked.Increment(ref gate[2])-1;if(k>=order.Count)return;while(Volatile.Read(ref gate[0])+(decThreads==1?2:3)<=k&&Volatile.Read(ref gate[1])==0)Thread.Sleep(4);if(Volatile.Read(ref gate[1])!=0)return;var pj=pngs[order[k]];try{pj.file=File.ReadAllBytes(pj.path);pj.rgba=RecoveredPngRaw.Decode(pj.file,out pj.w,out pj.h);}catch{pj.rgba=null;}pj.done=true;}});
            long sliceStart=RecoveredHitchDiag.Mark();int pngChecks=0,waitFrames=0;long tkRaw=0,tkApply=0,tkCreate=0,tkGeom=0,tkWait=0,tkNew=0;var swLoop=Stopwatch.StartNew();
            try
            {
            for(int i=0;i<pack.source.assets.Length;i++)
            {
                if(cancelled()){Release(pack);yield break;}
                var asset=pack.source.assets[i];
                PngJob job2=null;
                if(!pack.textureFiles.ContainsKey(asset.resource)&&pngs.TryGetValue(asset.resource,out job2)){long tw=RecoveredHitchDiag.Mark();while(!job2.done){if(cancelled()){Release(pack);yield break;}waitFrames++;yield return null;}tkWait+=RecoveredHitchDiag.Mark()-tw;sliceStart=RecoveredHitchDiag.Mark();}
                try
                {
                    if(!pack.textureFiles.TryGetValue(asset.resource,out var texture))
                    {
                        long tDecode=RecoveredHitchDiag.Mark();
                        if(job2!=null&&job2.rgba!=null)
                        {
                            long k0=RecoveredHitchDiag.Mark();texture=new Texture2D(job2.w,job2.h,TextureFormat.RGBA32,false){name=asset.id,wrapMode=TextureWrapMode.Clamp};pack.textures.Add(texture);tkNew+=RecoveredHitchDiag.Mark()-k0;k0=RecoveredHitchDiag.Mark();
                            texture.LoadRawTextureData(job2.rgba);tkRaw+=RecoveredHitchDiag.Mark()-k0;
                            if(pngChecks<3&&Environment.GetEnvironmentVariable("BBPC_PNGCHECK")=="1")
                            {// A/B against Unity's own decoder (diagnostic only)
                                pngChecks++;var t2=new Texture2D(2,2,TextureFormat.RGBA32,false);t2.LoadImage(job2.file,false);var px=t2.GetPixels32();int bad=0;
                                if(t2.width!=job2.w||t2.height!=job2.h)bad=-1;else for(int q=0;q<px.Length;q++){int o=q*4;if(px[q].r!=job2.rgba[o]||px[q].g!=job2.rgba[o+1]||px[q].b!=job2.rgba[o+2]||px[q].a!=job2.rgba[o+3])bad++;}
                                UnityEngine.Debug.Log("[BBPC.PngCheck] "+asset.resource+" "+job2.w+"x"+job2.h+" pixelesDistintos="+bad);UnityEngine.Object.Destroy(t2);
                            }
                            {long k1=RecoveredHitchDiag.Mark();texture.Apply(false,true);tkApply+=RecoveredHitchDiag.Mark()-k1;}
                        }
                        else
                        {
                            texture=new Texture2D(2,2,TextureFormat.RGBA32,false){name=asset.id,wrapMode=TextureWrapMode.Clamp};pack.textures.Add(texture);
                            if(!ImageConversion.LoadImage(texture,job2!=null&&job2.file!=null?job2.file:File.ReadAllBytes(SafePath(directory,asset.resource)),true))throw new InvalidDataException("Original sprite PNG failed to decode");
                        }
                        RecoveredHitchDiag.Cost("PackPng "+asset.resource,tDecode);
                        if(job2!=null){RecoveredPngRaw.Recycle(job2.rgba);job2.rgba=null;job2.file=null;Interlocked.Increment(ref gate[0]);}
                        pack.textureFiles.Add(asset.resource,texture);
                    }
                    var rect=asset.rect==null?new Rect(0,0,texture.width,texture.height):new Rect(asset.rect[0],asset.rect[1],asset.rect[2],asset.rect[3]);
                    // Float noise such as 807.0001 over an 807 px texture: Sprite.Create refuses it, the original rect is clipped to the texture.
                    rect=Rect.MinMaxRect(Mathf.Max(0,rect.xMin),Mathf.Max(0,rect.yMin),Mathf.Min(texture.width,rect.xMax),Mathf.Min(texture.height,rect.yMax));
                    var border=asset.border!=null&&asset.border.Length==4?new Vector4(asset.border[0],asset.border[1],asset.border[2],asset.border[3]):Vector4.zero;
                    long k2=RecoveredHitchDiag.Mark();var sprite=Sprite.Create(texture,rect,new Vector2(asset.pivot[0],asset.pivot[1]),asset.ppu,0,SpriteMeshType.FullRect,border);tkCreate+=RecoveredHitchDiag.Mark()-k2;k2=RecoveredHitchDiag.Mark();
                    // The worker writes sprite mesh vertices in world units relative to the pivot (Sprite.vertices); OverrideGeometry wants Sprite Rect space
                    // (pixels, origin = rect bottom-left). Passing them raw made Unity reject every polygon ("vertices outside of the Sprite rectangle").
                    if(asset.vertices!=null){// sprite.rect (not the requested rect): Sprite.Create clips rects that leave the texture, and the pivot is relative to the clipped rect.
                    var real=sprite.rect;var pivotPixels=new Vector2(asset.pivot[0]*real.width,asset.pivot[1]*real.height);var points=asset.vertices.Select(v=>new Vector2(v[0]*asset.ppu+pivotPixels.x,v[1]*asset.ppu+pivotPixels.y)).ToArray();
                    // Rounding at the rect border is tolerated (snapped); anything further than 1 px is reported with the sprite id.
                    float overshoot=0;for(int p=0;p<points.Length;p++){var q=new Vector2(Mathf.Clamp(points[p].x,0,real.width),Mathf.Clamp(points[p].y,0,real.height));overshoot=Mathf.Max(overshoot,Vector2.Distance(q,points[p]));points[p]=q;}
                    if(overshoot>1f)UnityEngine.Debug.LogWarning("[BBPC.Geometry] "+asset.id+": mesh vertices exceed the sprite rect by "+overshoot.ToString("0.0")+" px (rect "+real.width+"x"+real.height+" requested "+rect.width+"x"+rect.height+", pivot "+asset.pivot[0]+","+asset.pivot[1]+")");
                    sprite.OverrideGeometry(points,asset.triangles);}tkGeom+=RecoveredHitchDiag.Mark()-k2;
                    sprite.name=asset.id;pack.sprites.Add(asset.id,sprite);
                }
                catch(Exception e){errorText=e.GetType().Name+": "+e.Message;}
                if(errorText!=null){Release(pack);failed(errorText);yield break;}
                progress(.6f+.4f*(i+1f)/pack.source.assets.Length);
                if(RecoveredHitchDiag.Mark()-sliceStart>8*System.Diagnostics.Stopwatch.Frequency/1000){RecoveredHitchDiag.Cost("PackSlice",sliceStart);yield return null;sliceStart=RecoveredHitchDiag.Mark();}
            }
            }
            finally{Volatile.Write(ref gate[1],1);}
            UnityEngine.Debug.Log("[BBPC.Load] pack.textureLoop "+swLoop.ElapsedMilliseconds+" ms assets="+pack.source.assets.Length+" textures="+order.Count+" waitFramesPng="+waitFrames+" | ms: waitPng="+tkWait*1000/System.Diagnostics.Stopwatch.Frequency+" newTex="+tkNew*1000/System.Diagnostics.Stopwatch.Frequency+" loadRaw="+tkRaw*1000/System.Diagnostics.Stopwatch.Frequency+" apply="+tkApply*1000/System.Diagnostics.Stopwatch.Frequency+" spriteCreate="+tkCreate*1000/System.Diagnostics.Stopwatch.Frequency+" overrideGeom="+tkGeom*1000/System.Diagnostics.Stopwatch.Frequency+" | decodeThreads(sum): inflate="+RecoveredPngRaw.ticksInflate*1000/System.Diagnostics.Stopwatch.Frequency+" unfilter+copy="+RecoveredPngRaw.ticksUnfilter*1000/System.Diagnostics.Stopwatch.Frequency);swLoop.Restart();
            var icons=new GameObject("Original stage progress artwork");pack.icons=icons.AddComponent<RecoveredCoverCache>();pack.icons.AllowRemote=allowNetwork;
            foreach(bool light in asRole?new bool[0]:new[]{false,true})
            {
                var descriptor=light?item.stage.progress_icon?.light:item.stage.progress_icon?.dark;string url=RecoveredCoverCache.PublicUrl(descriptor);if(url==null)continue;
                var image=pack.icons.Acquire(RecoveredCoverCache.Key(url));
                if(image==null&&allowNetwork)yield return pack.icons.Fetch(url,value=>image=value,cancelled);
                if(cancelled()){Release(pack);yield break;}if(light)pack.light=image;else pack.dark=image;
            }
            UnityEngine.Debug.Log("[BBPC.Load] pack.progressIcons "+swLoop.ElapsedMilliseconds+" ms");
            if(asRole){AddRole(pack);yield break;}
            // Keep only the selected dynamic pack. Previous PlayRoom has closed before a new JUGAR.
            foreach(var old in stages.Values.Distinct())Release(old);stages.Clear();bundles.Clear();
            stages.Add(item.stage.Key,pack);bundles.Add(pack.source.stage.bundleMd5,pack);
        }
        // ---------------------------------------------------------------------------------------------------------------------
        // BF/GF skin bundles on demand (original: OwnRolesManager.LoadPrefabAsync 0x277F744 -> SimpleAssetBundleManager.Download 0x2641C58, md5-checked disk cache).
        // PrepareRole = download (0..50 %, real HTTP progress, md5-verified, atomic cache write) + StagePackWorker conversion + sprite build (50..100 %).
        // Idempotent per md5 (ready packs return at once; concurrent calls share one conversion). Cancellation kills the converter; a pack only counts as converted
        // once result.json says success, so a cancelled run never leaves a usable-but-corrupt pack. Role packs live in an LRU (24) separate from the selected stage pack.
        private static readonly Dictionary<string,Pack> roles=new Dictionary<string,Pack>();
        private static readonly List<string> roleOrder=new List<string>();
        private static readonly HashSet<string> rolesPreparing=new HashSet<string>();
        private static readonly HashSet<string> rolesAbandoned=new HashSet<string>(StringComparer.Ordinal);
        private const int RoleCacheLimit=36;// 1v1: 2 jugadores x 3 roles x (rol + 3 decoraciones) = 24, mas los fondos/NPC de la partida
        // Prefabs looked up in a role bundle (Ghidra report skins-carga-demanda): BF skins bf_play/bf_play_ugoku/bf_play_giant/bf_death, GF skins gf_play. Absent ones are dropped, not faked.
        private static readonly string[] RoleBfPrefabs={"bf_play","bf_play_ugoku","bf_play_giant","bf_death"};
        private static readonly string[] RoleGfPrefabs={"gf_play"};
        // NPC de 3v3 (npcs[] del IN 1040; AssetBundle: npc_*/config.asset, lv1, lv2, lv3 y vehicle_motion solo en Sonic). type="NPC" en PrepareRole.
        private static readonly string[] NpcPrefabs={"lv1","lv2","lv3","vehicle_motion"};
        private static void AddRole(Pack pack)
        {
            string md5=pack.source.stage.bundleMd5;
            if(roles.TryGetValue(md5,out var old)){roles.Remove(md5);roleOrder.Remove(md5);Release(old);}
            roles[md5]=pack;roleOrder.Add(md5);
            while(roleOrder.Count>RoleCacheLimit){string first=roleOrder[0];roleOrder.RemoveAt(0);if(roles.TryGetValue(first,out var evicted)){roles.Remove(first);Release(evicted);}}
        }
        public static bool IsRoleReady(string md5)=>!string.IsNullOrEmpty(md5)&&roles.ContainsKey(md5.ToLowerInvariant());
        public static bool HasRolePrefab(string md5,string prefabName)=>!string.IsNullOrEmpty(md5)&&roles.TryGetValue(md5.ToLowerInvariant(),out var pack)&&pack.source.prefabs.Any(p=>p.name==prefabName);
        public static string[] RolePrefabNames(string md5)=>!string.IsNullOrEmpty(md5)&&roles.TryGetValue(md5.ToLowerInvariant(),out var pack)?pack.source.prefabs.Select(p=>p.name).ToArray():new string[0];
        // type: "BF" or "GF" restricts the lookup (saves one converter retry); null looks for both families.
        // Conversion con la cancion en marcha (decoraciones del 1v1): que no le quite CPU al juego.
        public static volatile bool LowPriority;
        public static IEnumerator PrepareRole(string rid,string url,string md5,Action<float> progress,Action<string> error,Func<bool> cancelled,string type=null,bool allowNetwork=true)
        {
            progress=progress??(x=>{});error=error??(e=>{});cancelled=cancelled??(()=>false);
            if(string.IsNullOrEmpty(md5)||string.IsNullOrEmpty(url)){error("Role url/md5 missing");yield break;}
            md5=md5.ToLowerInvariant();
            if(roles.ContainsKey(md5)){progress(1f);yield break;}
            if(rolesPreparing.Contains(md5))
            {
                while(rolesPreparing.Contains(md5)){if(cancelled())yield break;yield return null;}
                if(roles.ContainsKey(md5)){progress(1f);yield break;}
                if(!rolesAbandoned.Remove(md5)){error("Role preparation failed");yield break;}
                // quien la preparaba la cancelo (p. ej. otra celda de la ruleta): la retoma el que esperaba
            }
            rolesPreparing.Add(md5);
            try
            {
                byte[] bundle=null;string err=null;
                yield return RecoveredStageContent.Fetch(new RemoteSongFile{url=url,md5=md5},64*1024*1024,b=>bundle=b,e=>err=e,cancelled,allowNetwork,x=>progress(x*.5f));
                if(cancelled())yield break;if(err!=null){error(err);yield break;}
                string path=Path.Combine(RecoveredStorage.Root,"BBPC.Content606/transport",md5);
                if(!File.Exists(path)){var store=Task.Run(()=>RecoveredStageContent.Write(path,bundle));while(!store.IsCompleted)yield return null;if(store.IsFaulted){error(store.Exception.GetBaseException().Message);yield break;}if(cancelled())yield break;}
                bundle=null;progress(.5f);
                string kind=(type??"").ToUpperInvariant();
                var cfg=new SongGameConfig{bfs=(type??"").StartsWith("PREFAB:")?type.Substring(7).Split(','):kind=="NPC"?(string[])NpcPrefabs.Clone():kind=="GF"?new string[0]:(string[])RoleBfPrefabs.Clone(),gfs=kind=="BF"||kind=="NPC"?new string[0]:(string[])RoleGfPrefabs.Clone(),bosses=new string[0],bgs=new string[0],others=new string[0],groups=new int[0],asset=new RemoteSongFile{url=url,md5=md5}};
                var item=new SongItem{stage=new SongMetadata{sid="role:"+(rid??md5),aid="",game_config=cfg}};
                yield return PrepareCore(item,path,e=>err=e,x=>progress(.5f+x*.5f),cancelled,allowNetwork,true);
                if(cancelled())yield break;if(err!=null){error(err);yield break;}
                if(!roles.ContainsKey(md5)){error("Role conversion produced no pack");yield break;}
                progress(1f);
            }
            finally{rolesPreparing.Remove(md5);if(!roles.ContainsKey(md5)&&cancelled())rolesAbandoned.Add(md5);else rolesAbandoned.Remove(md5);}
        }
        // Like ConvertWithFallbacks but a role bundle simply may not contain some of the candidate prefabs: the worker names the first missing root, it is removed and the conversion repeated.
        private static RecoveredRoleSource ConvertRole(string converter,string directory,Job job,CancellationToken cancellation)
        {
            var cfg=job.item.stage.game_config;job.optionalRoots=true;// absent candidate prefabs are skipped by the worker in ONE pass (was one converter run per missing prefab)
            string sourcePath=Path.Combine(directory,"source.json"),receiptPath=Path.Combine(directory,"result.json");
            if(File.Exists(sourcePath)&&File.Exists(receiptPath))
            {try{var cached=RecoveredRoleAssets.ReadSource(File.ReadAllText(sourcePath));cfg.bfs=cached.stage.bfs??new string[0];cfg.gfs=cached.stage.gfs??new string[0];cfg.bosses=cached.stage.bosses??new string[0];cfg.bgs=cached.stage.bgs??new string[0];cfg.others=cached.stage.others??new string[0];}catch(Exception){}}
            for(int attempt=0;;attempt++)
            {
                try{return Convert(converter,directory,job,cancellation);}
                catch(Exception e) when(attempt<8)
                {
                    var m=System.Text.RegularExpressions.Regex.Match(e.Message??"","Original root unavailable: (\\S+)");if(!m.Success)throw;
                    string name=m.Groups[1].Value.Trim().TrimEnd('.',',',';');
                    int before=cfg.bfs.Length+cfg.gfs.Length;cfg.bfs=cfg.bfs.Where(n=>n!=name).ToArray();cfg.gfs=cfg.gfs.Where(n=>n!=name).ToArray();
                    if(cfg.bfs.Length+cfg.gfs.Length==before||cfg.bfs.Length+cfg.gfs.Length==0)throw;
                    try{if(File.Exists(receiptPath))File.Delete(receiptPath);}catch(Exception){}
                }
            }
        }
        // Creates a fresh instance of a prefab of a prepared role (null when the role or the prefab is absent). Use RecoveredRolePlayer.Attach to animate it.
        public static GameObject InstantiateRole(string md5,string prefabName,Transform parent)
        {
            if(string.IsNullOrEmpty(md5))return null;md5=md5.ToLowerInvariant();
            if(!roles.TryGetValue(md5,out var pack))return null;
            var prefab=pack.source.prefabs.FirstOrDefault(p=>p.name==prefabName);
            // OwnRolesManager._LoadPrefabAsync_d__85 (Ghidra): bf_play / bf_play_giant absent in the bundle -> bf_play_ugoku / bf_play_giant_ugoku.
            if(prefab==null&&(prefabName=="bf_play"||prefabName=="bf_play_giant"))prefab=pack.source.prefabs.FirstOrDefault(p=>p.name==prefabName+"_ugoku");
            if(prefab==null)return null;
            roleOrder.Remove(md5);roleOrder.Add(md5);
            return Node(prefab.root,pack,parent);
        }
        private static void Release(Pack pack){foreach(var sprite in pack.sprites.Values)UnityEngine.Object.Destroy(sprite);foreach(var texture in pack.textures)UnityEngine.Object.Destroy(texture);if(pack.icons!=null)UnityEngine.Object.Destroy(pack.icons.gameObject);}
        // Cancelar justo cuando el conversor acaba: Kill lanza Win32Exception/InvalidOperationException (proceso ya terminado) y tapaba el OperationCanceledException. Se espera a que suelte los ficheros del pack.
        private static void KillWorker(Process process)
        {
            try{if(!process.HasExited)process.Kill();}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
            try{process.WaitForExit(2000);}catch(Exception){}
        }
        private static void DebugException(Exception error){UnityEngine.Debug.LogException(error);}
        public static GameObject Instantiate(string md5,string name,Transform parent)
        {
            var pack=bundles[md5];var prefab=pack.source.prefabs.Single(p=>p.name==name);
            if(!string.IsNullOrEmpty(prefab.resource))
            {var resource=Resources.Load<GameObject>(prefab.resource);if(resource==null)throw new InvalidDataException("Original fallback prefab absent");return UnityEngine.Object.Instantiate(resource,parent,false);}
            var root=Node(prefab.root,pack,parent);return root;
        }
        private static GameObject Node(RecoveredRoleNode node,Pack pack,Transform parent)
        {
            var go=new GameObject(node.name);go.transform.SetParent(parent,false);go.transform.localPosition=new Vector3(node.position[0],node.position[1],node.position[2]);go.transform.localRotation=new Quaternion(node.rotation[0],node.rotation[1],node.rotation[2],node.rotation[3]);go.transform.localScale=new Vector3(node.scale[0],node.scale[1],node.scale[2]);
            if(node.hasRenderer){var r=node.renderer;var sr=go.AddComponent<SpriteRenderer>();if(!string.IsNullOrEmpty(r.sprite))sr.sprite=pack.sprites[r.sprite];sr.color=new Color(r.color[0],r.color[1],r.color[2],r.color[3]);sr.flipX=r.flipX;sr.flipY=r.flipY;sr.enabled=r.enabled;sr.sortingLayerID=r.sortingLayer;sr.sortingOrder=r.sortingOrder;RecoveredStageMaterial.Apply(sr,r.material);
                // SpriteDrawMode Simple=0/Sliced=1/Tiled=2 with the authored size (SpriteRenderer.m_Size / m_SpriteTileMode).
                if(r.drawMode>0&&r.size!=null&&r.size.Length==2){sr.drawMode=(SpriteDrawMode)r.drawMode;sr.size=new Vector2(r.size[0],r.size[1]);if(r.drawMode==2)sr.tileMode=(SpriteTileMode)r.tileMode;}}
            RecoveredStageParticles.Attach(go,node.id,pack.source.directory); // ParticleSystem del prefab (StageParticleWorker): RecoveredStageParticles
            if(node.bossExtra!=null){var config=go.AddComponent<RecoveredBossExtraConfig>();config.orderInLayer=node.bossExtra.orderInLayer;config.enabled=node.bossExtra.enabled;}
            foreach(var child in node.children)Node(child,pack,go.transform);
            if(!string.IsNullOrEmpty(node.controller)){var animation=go.AddComponent<RecoveredSpriteAnimator>();animation.Initialize(pack.source,node.controller,pack.sprites);animation.KeepStateOnDisable=node.keepAnimatorState;if(node.hasAnimatorSettings)animation.enabled=node.animatorEnabled;
                // Extra Animator layers (converter exports them as "<id>#L<n>", e.g. the legs layer of bossfight skins): one more animator per layer on the same object, all layers play in parallel as in Unity.
                foreach(var layer in pack.source.controllers.Where(c=>c.id.StartsWith(node.controller+"#L",StringComparison.Ordinal))){var extra=go.AddComponent<RecoveredSpriteAnimator>();extra.Initialize(pack.source,layer.id,pack.sprites);extra.KeepStateOnDisable=node.keepAnimatorState;if(node.hasAnimatorSettings)extra.enabled=node.animatorEnabled;}}
            go.SetActive(node.active);return go;
        }
    }
    // Verified data-only 6.0.6 component (TypeDef1288); native ctor defaults10.
    // Normal prefabs retain their serialized renderer orders. RoleDecorContainer consumers may read this metadata;
    // this is not a shooting callback and must not override every child layer arbitrarily.
    public sealed class RecoveredBossExtraConfig : MonoBehaviour {public int orderInLayer=10;}
    internal sealed class PngJob{public string path;public byte[] file,rgba;public int w,h;public volatile bool done;}
    // Managed PNG decoder for worker threads: 8-bit gray/gray+alpha/RGB/RGBA/palette, non-interlaced, no tRNS on gray/RGB (anything else returns null -> caller uses ImageConversion.LoadImage).
    // Output = Unity RGBA32 raw layout (rows bottom-up), identical pixels to LoadImage (verifiable with BBPC_PNGCHECK=1).
    internal static class RecoveredPngRaw
    {
        private static int BE(byte[] f,int o){return (f[o]<<24)|(f[o+1]<<16)|(f[o+2]<<8)|f[o+3];}
        // Streaming RGBA8: inflates row by row (no 64 MB intermediate), unfilters against the previous row (zero row for y=0, which makes every filter match the PNG spec's first-row rules)
        // and writes straight into the vertically flipped output, which comes from a small pool (LOH churn of 2x64 MB per atlas was a large part of the cost). Identical bytes to the general path.
        private static readonly List<byte[]> pool=new List<byte[]>();
        public static long ticksInflate,ticksUnfilter;
        public static void Recycle(byte[] b){if(b==null)return;lock(pool){if(pool.Count<4)pool.Add(b);}}
        private static byte[] Rent(int len){lock(pool){for(int i=0;i<pool.Count;i++)if(pool[i].Length==len){var b=pool[i];pool.RemoveAt(i);return b;}}return new byte[len];}
        private static uint AddB(uint a,uint b){return ((a&0x7F7F7F7Fu)+(b&0x7F7F7F7Fu))^((a^b)&0x80808080u);}// 4 byte-lanes mod 256
        private static uint PaethPx(uint c0,uint l,uint u,uint ul)
        {
            uint r=0;
            for(int s=0;s<32;s+=8)
            {
                int a=(int)((l>>s)&255),b=(int)((u>>s)&255),c=(int)((ul>>s)&255),pp=a+b-c,pa=Math.Abs(pp-a),pb=Math.Abs(pp-b),pc=Math.Abs(pp-c);
                int pred=(pa<=pb&&pa<=pc)?a:(pb<=pc?b:c);r|=(((c0>>s)+(uint)pred)&255u)<<s;
            }
            return r;
        }
        // Pixel-wise (uint = 1 RGBA pixel, byte lanes via SWAR) instead of byte-wise: the byte loop was ~40 MB/s on Mono and the decode bottleneck of the whole load.
        private static byte[] DecodeRgba(MemoryStream idat,int w,int h)
        {
            int stride=w*4,rowLen=stride+1;var rowB=new byte[rowLen];var cur=new uint[w];var prev=new uint[w];var o2=Rent(checked(stride*h));idat.Position=2;long tI=0,tU=0;
            using(var z=new System.IO.Compression.DeflateStream(idat,System.IO.Compression.CompressionMode.Decompress))
            for(int y=0;y<h;y++)
            {
                long t0=Stopwatch.GetTimestamp();int got=0;while(got<rowLen){int n=z.Read(rowB,got,rowLen-got);if(n<=0){Recycle(o2);return null;}got+=n;}
                long t1=Stopwatch.GetTimestamp();tI+=t1-t0;
                int ft=rowB[0],x;Buffer.BlockCopy(rowB,1,cur,0,stride);uint left=0;
                switch(ft)
                {
                    case 0:break;
                    case 1:for(x=0;x<w;x++){left=AddB(cur[x],left);cur[x]=left;}break;
                    case 2:for(x=0;x<w;x++)cur[x]=AddB(cur[x],prev[x]);break;
                    case 3:for(x=0;x<w;x++){uint u=prev[x];left=AddB(cur[x],(left&u)+(((left^u)>>1)&0x7F7F7F7Fu));cur[x]=left;}break;
                    case 4:{uint ul=0;for(x=0;x<w;x++){uint u=prev[x];left=PaethPx(cur[x],left,u,ul);cur[x]=left;ul=u;}break;}
                    default:Recycle(o2);return null;
                }
                Buffer.BlockCopy(cur,0,o2,(h-1-y)*stride,stride);
                var tmp=prev;prev=cur;cur=tmp;tU+=Stopwatch.GetTimestamp()-t1;
            }
            Interlocked.Add(ref ticksInflate,tI);Interlocked.Add(ref ticksUnfilter,tU);return o2;
        }
        public static byte[] Decode(byte[] f,out int w,out int h)
        {
            w=h=0;if(f==null||f.Length<33||f[0]!=0x89||f[1]!=0x50||f[2]!=0x4E||f[3]!=0x47)return null;
            int pos=8,depth=0,ctype=-1,inter=0;byte[] plte=null,trns=null;var idat=new MemoryStream();
            while(pos+12<=f.Length)
            {
                int len=BE(f,pos);if(len<0||(long)pos+12+len>f.Length)return null;string t=Encoding.ASCII.GetString(f,pos+4,4);int d=pos+8;
                if(t=="IHDR"){w=BE(f,d);h=BE(f,d+4);depth=f[d+8];ctype=f[d+9];inter=f[d+12];}
                else if(t=="PLTE"){plte=new byte[len];Buffer.BlockCopy(f,d,plte,0,len);}
                else if(t=="tRNS"){trns=new byte[len];Buffer.BlockCopy(f,d,trns,0,len);}
                else if(t=="IDAT")idat.Write(f,d,len);
                else if(t=="IEND")break;
                pos+=12+len;
            }
            if(depth!=8||inter!=0||w<=0||h<=0||(long)w*h>64L*1024*1024)return null;
            int bpp=ctype==6?4:ctype==2?3:ctype==0?1:ctype==4?2:ctype==3?1:0;if(bpp==0)return null;
            if((ctype==0||ctype==2)&&trns!=null)return null;if(ctype==3&&plte==null)return null;
            int stride=w*bpp,rowLen=stride+1;long need=(long)h*rowLen;if(need>int.MaxValue)return null;
            if(ctype==6&&Environment.GetEnvironmentVariable("BBPC_LOAD")!="seq")return DecodeRgba(idat,w,h);
            var raw=new byte[need];idat.Position=2;
            using(var z=new System.IO.Compression.DeflateStream(idat,System.IO.Compression.CompressionMode.Decompress))
            {int got=0;while(got<raw.Length){int n=z.Read(raw,got,raw.Length-got);if(n<=0)return null;got+=n;}}
            // Unfilter: one tight loop per filter type (the old per-byte switch cost ~3x); same arithmetic, identical bytes.
            for(int y=0;y<h;y++)
            {
                int ro=y*rowLen+1,ft=raw[ro-1],po=ro-rowLen,i;
                switch(ft)
                {
                    case 0:break;
                    case 1:for(i=bpp;i<stride;i++)raw[ro+i]=(byte)(raw[ro+i]+raw[ro+i-bpp]);break;
                    case 2:if(y>0)for(i=0;i<stride;i++)raw[ro+i]=(byte)(raw[ro+i]+raw[po+i]);break;
                    case 3:
                        if(y==0){for(i=bpp;i<stride;i++)raw[ro+i]=(byte)(raw[ro+i]+(raw[ro+i-bpp]>>1));}
                        else{for(i=0;i<bpp&&i<stride;i++)raw[ro+i]=(byte)(raw[ro+i]+(raw[po+i]>>1));for(i=bpp;i<stride;i++)raw[ro+i]=(byte)(raw[ro+i]+((raw[ro+i-bpp]+raw[po+i])>>1));}
                        break;
                    case 4:
                        if(y==0){for(i=bpp;i<stride;i++)raw[ro+i]=(byte)(raw[ro+i]+raw[ro+i-bpp]);}
                        else
                        {
                            for(i=0;i<bpp&&i<stride;i++)raw[ro+i]=(byte)(raw[ro+i]+raw[po+i]);
                            for(i=bpp;i<stride;i++)
                            {
                                int a=raw[ro+i-bpp],b=raw[po+i],c=raw[po+i-bpp],pp=a+b-c,pa=Math.Abs(pp-a),pb=Math.Abs(pp-b),pc=Math.Abs(pp-c);
                                raw[ro+i]=(byte)(raw[ro+i]+((pa<=pb&&pa<=pc)?a:(pb<=pc?b:c)));
                            }
                        }
                        break;
                    default:return null;
                }
            }
            var o2=new byte[(long)w*h*4];
            for(int y=0;y<h;y++)
            {
                int src=y*rowLen+1,dst=(h-1-y)*w*4;
                switch(ctype)
                {
                    case 6:Buffer.BlockCopy(raw,src,o2,dst,w*4);break;
                    case 2:for(int x=0;x<w;x++,dst+=4,src+=3){o2[dst]=raw[src];o2[dst+1]=raw[src+1];o2[dst+2]=raw[src+2];o2[dst+3]=255;}break;
                    case 0:for(int x=0;x<w;x++,dst+=4,src++){o2[dst]=o2[dst+1]=o2[dst+2]=raw[src];o2[dst+3]=255;}break;
                    case 4:for(int x=0;x<w;x++,dst+=4,src+=2){o2[dst]=o2[dst+1]=o2[dst+2]=raw[src];o2[dst+3]=raw[src+1];}break;
                    default:for(int x=0;x<w;x++,dst+=4){int ix=raw[src++];if(ix*3+2>=plte.Length)return null;o2[dst]=plte[ix*3];o2[dst+1]=plte[ix*3+1];o2[dst+2]=plte[ix*3+2];o2[dst+3]=(trns!=null&&ix<trns.Length)?trns[ix]:(byte)255;}break;
                }
            }
            return o2;
        }
    }
    // Samples the recovered paths and original curves explicitly; no fabricated state transitions.
    public sealed class RecoveredSpriteAnimator : MonoBehaviour
    {
        private RecoveredRoleSource source;private RecoveredRoleController controller;private Dictionary<string,Sprite> sprites;
        private RecoveredRoleState state;private RecoveredRoleClip clip;private float transitionOffset;private readonly Dictionary<Transform,Vector3[]> defaults=new Dictionary<Transform,Vector3[]>();private readonly Dictionary<Transform,int> animatedMask=new Dictionary<Transform,int>();
        // A controller with no states or an out-of-range default (e.g. 4mvr/lnMO, 8Lkr/r1DD role prefabs) is inert in Unity: Animator.Play on an absent state is a silent no-op.
        public string DefaultState=>controller.states.Any(s=>s.name=="idle")?"idle":NativeDefaultState;
        public string NativeDefaultState=>controller.defaultState>=0&&controller.defaultState<controller.states.Length?controller.states[controller.defaultState].name:null;
        public bool KeepStateOnDisable {get;set;}
        public bool HasState(string name)=>controller.states.Any(s=>s.name==name);
        public bool Loop=>clip!=null&&clip.loop;public float Length=>state==null||clip==null?0:clip.duration/Mathf.Abs(state.speed);
        public Sprite CurrentSprite=>GetComponentsInChildren<SpriteRenderer>(true).Select(r=>r.sprite).FirstOrDefault(s=>s!=null);public int missingStates;
        public void Initialize(RecoveredRoleSource data,string id,Dictionary<string,Sprite> images)
        {
            source=data;controller=data.controllers.Single(c=>c.id==id);sprites=images;
            // Only transforms whose curves this controller animates are reset on Play: restoring the whole subtree clobbered the external scale/position of the role (FitHeight, placement).
            var clipIds=new HashSet<string>(controller.states.Where(s=>!string.IsNullOrEmpty(s.clip)).Select(s=>s.clip));
            foreach(var c in data.clips)if(clipIds.Contains(c.id))foreach(var f in c.floats??new RecoveredRoleFloat[0])
            {
                if(f.target!="Transform")continue;var t=string.IsNullOrEmpty(f.path)?transform:transform.Find(f.path);
                if(t==null)continue;if(!defaults.ContainsKey(t)){defaults[t]=new[]{t.localPosition,t.localScale,t.localEulerAngles};animatedMask[t]=0;}
                animatedMask[t]|=f.property.StartsWith("m_LocalPosition",StringComparison.Ordinal)?1:f.property.StartsWith("m_LocalScale",StringComparison.Ordinal)?2:4;
            }
        }
        public bool Play(string name)
        {
            var next=controller.states.SingleOrDefault(s=>s.name==name);
            // Unity Animator.Play on an absent state is a silent no-op, not an exception.
            if(next==null){missingStates++;return false;}
            state=next;transitionOffset=0;
            if(state.mirror||state.speed<=0)throw new NotSupportedException("Mirrored/reversed animation state requires adapter");clip=string.IsNullOrEmpty(state.clip)?null:source.clips.Single(c=>c.id==state.clip);
            foreach(var pair in defaults){int m=animatedMask[pair.Key];if((m&1)!=0)pair.Key.localPosition=pair.Value[0];if((m&2)!=0)pair.Key.localScale=pair.Value[1];if((m&4)!=0)pair.Key.localEulerAngles=pair.Value[2];}Sample(0);return true;
        }
        private Transform Target(string path)=>string.IsNullOrEmpty(path)?transform:transform.Find(path)??throw new InvalidDataException("Original animation path missing: "+path);
        private void SpriteTrack(string path,RecoveredRoleKey[] keys,float time)
        {if(keys==null||keys.Length==0)return;int i=0;while(i+1<keys.Length&&keys[i+1].time<=time)i++;Target(path).GetComponent<SpriteRenderer>().sprite=string.IsNullOrEmpty(keys[i].sprite)?null:sprites[keys[i].sprite];/* null sprite keyframe = renderer shows nothing, as in Unity */}
        public void Sample(float elapsed)
        {
            if(clip==null)return;
            for(int n=0;n<16&&state.transitions!=null&&state.transitions.Length>0;n++)
            {
                var next=state.transitions[0];float length=clip.duration/state.speed*next.exitTime;if(length<=0||elapsed-transitionOffset<length)break;
                float offset=transitionOffset+length;Play(controller.states[next.destination].name);transitionOffset=offset;
            }
            float time=Mathf.Max(0,(elapsed-transitionOffset)*state.speed);time=clip.loop&&clip.duration>0?time%clip.duration:Mathf.Min(time,clip.duration);
            SpriteTrack("",clip.keys,time);foreach(var track in clip.tracks??new RecoveredRoleTrack[0])SpriteTrack(track.path,track.keys,time);
            foreach(var curve in clip.floats??new RecoveredRoleFloat[0])
            {
                float value=Evaluate(curve.keys,time);var target=Target(curve.path);string property=curve.property;
                if(curve.target=="GameObject"){target.gameObject.SetActive(value>=.5f);continue;}
                if(curve.target=="Transform")
                {
                    int axis="xyzw".IndexOf(property[property.Length-1]);
                    if(property.StartsWith("m_LocalRotation",StringComparison.Ordinal)){var rotation=target.localRotation;rotation[axis]=value;if(axis==3){float n=Mathf.Sqrt(rotation.x*rotation.x+rotation.y*rotation.y+rotation.z*rotation.z+rotation.w*rotation.w);if(n>1e-6f)rotation=new Quaternion(rotation.x/n,rotation.y/n,rotation.z/n,rotation.w/n);}target.localRotation=rotation;continue;}
                    Vector3 vector=property.StartsWith("m_LocalPosition",StringComparison.Ordinal)?target.localPosition:property.StartsWith("m_LocalScale",StringComparison.Ordinal)?target.localScale:target.localEulerAngles;vector[axis]=value;
                    if(property.StartsWith("m_LocalPosition",StringComparison.Ordinal))target.localPosition=vector;else if(property.StartsWith("m_LocalScale",StringComparison.Ordinal))target.localScale=vector;else target.localEulerAngles=vector;
                }
                else {var sr=target.GetComponent<SpriteRenderer>();if(property=="m_Enabled")sr.enabled=value>=.5f;else if(property=="m_FlipX")sr.flipX=value>=.5f;else if(property=="m_FlipY")sr.flipY=value>=.5f;else if(property=="m_SortingOrder")sr.sortingOrder=Mathf.RoundToInt(value);else{var color=sr.color;color["rgba".IndexOf(property[property.Length-1])]=value;sr.color=color;}}
            }
        }
        public static float Evaluate(RecoveredRoleFloatKey[] keys,float time)
        {
            if(keys==null||keys.Length==0)throw new InvalidDataException("Empty recovered animation curve");int i=0;while(i+1<keys.Length&&keys[i+1].time<=time)i++;if(i+1==keys.Length||time<=keys[i].time)return keys[i].value;
            var a=keys[i];var b=keys[i+1];if(a.infiniteOut||b.infiniteIn||float.IsInfinity(a.outSlope)||float.IsInfinity(b.inSlope))return a.value;float dt=b.time-a.time,t=(time-a.time)/dt,t2=t*t,t3=t2*t;
            return (2*t3-3*t2+1)*a.value+(t3-2*t2+t)*dt*a.outSlope+(-2*t3+3*t2)*b.value+(t3-t2)*dt*b.inSlope;
        }
    }
}
