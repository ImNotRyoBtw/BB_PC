using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
namespace BBPC.UnityRuntime
{
    // General SID/AID pipeline. A verified Windows role pack is mandatory; Android bundles are not executed.
    public static class RecoveredStageContent
    {
        [Serializable] public sealed class Registry {public string[] manifests;}
        private static Dictionary<string,TutorialDefinition> definitions;
        public static void EnsureLocalBindings()
        {
            if(definitions!=null)return;definitions=new Dictionary<string,TutorialDefinition>();
            var config=Resources.Load<TextAsset>("LocalStages606/registry");if(config==null)throw new InvalidDataException("Verified local content registry missing");
            foreach(var path in JsonUtility.FromJson<Registry>(config.text).manifests)
            {
                var asset=Resources.Load<TextAsset>(path);if(asset==null)throw new InvalidDataException("Verified local manifest missing");
                var manifest=JsonUtility.FromJson<TutorialManifest>(asset.text);if(manifest.version!="6.0.6"||manifest.items==null)throw new InvalidDataException("Invalid local stage manifest");
                foreach(var item in manifest.items){definitions.Add(item.variant,item);SongSelection.RegisterVerifiedLocal(item.sid,item.aid,item.variant);}
            }
        }
        public static TutorialDefinition LocalDefinition(string variant)
        {EnsureLocalBindings();TutorialDefinition definition;if(!definitions.TryGetValue(variant,out definition))throw new ArgumentException("Unknown verified local stage variant");return definition;}
        // Sala/VS online: la cancion la elige el servidor (1040 stage_info); el original no pide desbloqueo.
        public static bool RoomBattleStage;
        public static string PreparationBlocker(SongItem item)
        {
            if(item?.stage==null)return "stage/info no disponible";
            if(!RoomBattleStage&&item.restriction?.unlock_status!=true)return "Etapa sin acceso remoto confirmado; no se simula recompensa publicitaria.";
            {var c=item.stage.game_config;if(c!=null&&c.asset==null&&Same(c.bfs,new[]{"BF_Default"})&&Same(c.gfs,new[]{"GF_Default"})&&Same(c.bosses,new[]{"Hex_all"})&&Same(c.bgs,new[]{"bg_Hex"})&&RecoveredRoleAssets.ForStage("lJY","MZm")!=null)RecoveredRoleAssets.AliasStage(item.stage.sid,item.stage.aid,"lJY","MZm");}
            if(!RecoveredReadContracts.ValidRemoteFile(item.stage.beatmap)||!RecoveredReadContracts.ValidRemoteFile(item.stage.beatmap_data))return "Faltan descriptores BPM/BPMD válidos";
            long kb=RecoveredHitchDiag.Mark();var source=RecoveredRoleAssets.ForStage(item.stage.sid,item.stage.aid);RecoveredHitchDiag.Cost("Blocker.ForStage",kb);
            if(source==null)return RecoveredReadContracts.ValidRemoteFile(item.stage.game_config?.asset)&&File.Exists(Path.Combine(Application.streamingAssetsPath,"Recovered606/StageConverter/StagePackWorker.exe"))?"":"Falta descriptor/conversor Windows de los actores/escenario: "+string.Join(", ",(item.stage.game_config?.bosses??new string[0]).Concat(item.stage.game_config?.bgs??new string[0]));
            var cfg=item.stage.game_config;
            if(cfg?.asset!=null&&!string.Equals(cfg.asset.md5,source.stage.bundleMd5,StringComparison.OrdinalIgnoreCase))return "El pack Windows no corresponde al MD5 del asset original";
            if(cfg==null||!Same(cfg.bfs,source.stage.bfs)||!Same(cfg.gfs,source.stage.gfs)||!Same(cfg.bosses,source.stage.bosses)||!Same(cfg.bgs,source.stage.bgs))return "El pack Windows no corresponde a game_config";
            kb=RecoveredHitchDiag.Mark();
            foreach(var name in source.stage.bfs.Concat(source.stage.gfs).Concat(source.stage.bosses).Concat(source.stage.bgs))
                if(name!="NoAnimation"&&!RecoveredDynamicRoles.HasPrefab(source.stage.bundleMd5,name)&&Resources.Load<GameObject>(RecoveredRoleAssets.PrefabResource(source.stage.bundleMd5,name))==null)return "Prefab Windows no disponible: "+name;
            RecoveredHitchDiag.Cost("Blocker.PrefabChecks(HasPrefab/Resources.Load)",kb);
            return "";
        }
        private static bool Same(string[] left,string[] right)=>(left??new string[0]).SequenceEqual(right??new string[0]);
        // stage/info occasionally omits asset. Reuse only the same catalog variant and exact actor arrays.
        public static void CompleteAssetDescriptor(SongItem item,SongCatalog catalog)
        {
            var cfg=item?.stage?.game_config;if(cfg==null||cfg.asset!=null||catalog?.items==null)return;
            var original=SongCatalog.Enumerate(catalog.items).SingleOrDefault(x=>x?.stage?.Key==item.stage.Key)?.stage?.game_config;
            if(original==null||!RecoveredReadContracts.ValidRemoteFile(original.asset)||!Same(cfg.bfs,original.bfs)||!Same(cfg.gfs,original.gfs)||!Same(cfg.bosses,original.bosses)||!Same(cfg.bgs,original.bgs)||!Same(cfg.others,original.others)||(cfg.groups??new int[0]).SequenceEqual(original.groups??new int[0])==false)return;
            cfg.asset=new RemoteSongFile{url=original.asset.url,md5=original.asset.md5};
        }
        // Explicit index of songs whose content is already on this disk, so the catalog can mark them
        // offline-ready and the transport is not downloaded twice. Written under BBPC.Content606.
        [Serializable] public sealed class CachedSong {public string sid,aid,variant,beatmapMd5,beatmapDataMd5,assetMd5;public long cachedAtMs;}
        [Serializable] public sealed class CachedSongIndex {public CachedSong[] items;}
        private static string SongIndexPath=>Path.Combine(RecoveredStorage.Root,"BBPC.Content606/transport","songs.json");
        private static CachedSongIndex ReadSongIndex()
        {
            try
            {
                var path=SongIndexPath;if(!File.Exists(path))return null;
                var index=JsonUtility.FromJson<CachedSongIndex>(File.ReadAllText(path));
                return index!=null&&index.items!=null?index:null;
            }
            catch(FormatException){return null;}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        }
        public static CachedSong[] CachedSongs(){var index=ReadSongIndex();return index==null?new CachedSong[0]:index.items;}
        // Recorded only after the decoded content reached this disk. A failed download never enters the index.
        public static void RecordCachedSong(SongItem item,string variant)
        {
            var stage=item?.stage;if(stage==null||string.IsNullOrEmpty(stage.sid))return;
            var index=ReadSongIndex();var items=new List<CachedSong>(index?.items??new CachedSong[0]);
            items.RemoveAll(c=>c!=null&&c.sid==stage.sid&&(c.aid??"")==(stage.aid??""));
            items.Add(new CachedSong{sid=stage.sid,aid=stage.aid,variant=variant,beatmapMd5=stage.beatmap?.md5,beatmapDataMd5=stage.beatmap_data?.md5,assetMd5=stage.game_config?.asset?.md5,cachedAtMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()});
            try{Write(SongIndexPath,Encoding.UTF8.GetBytes(JsonUtility.ToJson(new CachedSongIndex{items=items.ToArray()})));}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        // True only when every required descriptor already has its verified bytes on this disk.
        public static bool IsContentCached(SongMetadata song)
        {
            if(song==null||string.IsNullOrEmpty(song.sid))return false;
            var index=ReadSongIndex();if(index==null)return false;
            foreach(var cached in index.items)
            {
                if(cached==null||cached.sid!=song.sid||(cached.aid??"")!=(song.aid??""))continue;
                if(!TransportPresent(cached.beatmapMd5)||!TransportPresent(cached.beatmapDataMd5))return false;
                if(!string.IsNullOrEmpty(cached.assetMd5)&&!TransportPresent(cached.assetMd5))return false;
                return File.Exists(Path.Combine(RecoveredStorage.Root,"BBPC.Content606",(cached.beatmapDataMd5??"").ToLowerInvariant()+".mp3"));
            }
            return false;
        }
        private static bool TransportPresent(string md5)
        {
            if(string.IsNullOrEmpty(md5))return false;
            return File.Exists(Path.Combine(RecoveredStorage.Root,"BBPC.Content606/transport",md5.ToLowerInvariant()));
        }
        // Diagnostic wrapper: one log file per preparation (RecoveredSongLog). Begin at start, Phase from the phase callback,
        // End on ready / failed / cancelled (the inner coroutine ends without either callback) / exception.
        public static IEnumerator Prepare(SongItem item,Action<PreparedTutorial> ready,Action<string> failed,Action<float> progress,Func<bool> cancelled,bool allowNetwork=true,Action<string> phase=null)
        {
            RecoveredSongLog.Begin(item?.stage?.Key);
            bool done=false;
            Action<PreparedTutorial> onReady=p=>{if(!done){done=true;RecoveredSongLog.End(true,null);}ready(p);};
            Action<string> onFailed=e=>{if(!done){done=true;RecoveredSongLog.End(false,e);}failed(e);};
            Action<string> onPhase=p=>{RecoveredSongLog.Phase(p);phase?.Invoke(p);};
            var inner=PrepareCore(item,onReady,onFailed,progress,cancelled,allowNetwork,onPhase);
            while(true)
            {
                bool more;
                try{more=inner.MoveNext();}
                catch(Exception e){if(!done){done=true;RecoveredSongLog.End(false,e.GetType().Name+": "+e.Message);}throw;}
                if(!more)break;
                yield return inner.Current;
            }
            if(!done){done=true;RecoveredSongLog.End(false,"cancelado");}
        }
        private static IEnumerator PrepareCore(SongItem item,Action<PreparedTutorial> ready,Action<string> failed,Action<float> progress,Func<bool> cancelled,bool allowNetwork,Action<string> phase)
        {
            long kpb=RecoveredHitchDiag.Mark();string blocker=PreparationBlocker(item);RecoveredHitchDiag.Cost("Prepare.PreparationBlocker#1",kpb);if(blocker!=""){failed(blocker);yield break;}
            long kf=RecoveredHitchDiag.Mark();bool noPack=RecoveredRoleAssets.ForStage(item.stage.sid,item.stage.aid)==null;RecoveredHitchDiag.Cost("Prepare.RoleAssets.ForStage",kf);
            var swL=System.Diagnostics.Stopwatch.StartNew();
            // Carga solapada (BBPC_LOAD=seq restaura el orden antiguo): chart + audio + decodificacion corren a la vez que la descarga/conversion del bundle (solo yield null, se avanzan desde el bucle).
            bool overlap=Environment.GetEnvironmentVariable("BBPC_LOAD")!="seq";
            {
                // LoadingPresenter: TryClean antes de cargar (solo borra si quedan < 300 MB libres). Se espera a que acabe para no borrar algo que esta carga ya haya comprobado.
                string cleanRoot=RecoveredStorage.Root,keepAudio=item.stage.beatmap_data.md5,keepAsset=item.stage.game_config?.asset?.md5;
                var clean=System.Threading.Tasks.Task.Run(()=>RecoveredCachePrune.CleanLowSpace(cleanRoot,keepAudio,keepAsset));
                while(!clean.IsCompleted)yield return null;
            }
            string path=Path.Combine(RecoveredStorage.Root,"BBPC.Content606",item.stage.beatmap_data.md5.ToLowerInvariant()+".mp3");
            string variant="remote:"+item.stage.Key, sid=item.stage.sid,aid=item.stage.aid,title=item.stage.title,artist=item.stage.artist;
            int hp=item.stage.hp,difficulty=item.stage.CurrentDifficulty,playType=item.stage.play_type,declaredDurationMs=(int)item.stage.duration;
            string error=null;DecodedStage decoded=null;
            var side=ChartAudioDecode(item,variant,sid,aid,title,artist,hp,difficulty,playType,declaredDurationMs,path,cancelled,allowNetwork,e=>error=e,d=>decoded=d);
            bool sideDone=false;
            // Si chart/audio fallan mientras se descarga/convierte el bundle, se aborta ya (el error no espera al final de la conversion).
            Func<bool> abort=()=>cancelled()||error!=null;
            if(noPack)
            {
                byte[] bundle=null;string packError=null;
                phase?.Invoke("BundleTransport");swL.Restart();
                var fetchBundle=Fetch(item.stage.game_config.asset,64*1024*1024,b=>bundle=b,e=>packError=e,abort,allowNetwork,x=>progress(x*.04f));// descarga real: 0..4 %
                while(true){if(!fetchBundle.MoveNext())break;if(overlap&&!sideDone)sideDone=!side.MoveNext();yield return fetchBundle.Current;}
                if(cancelled())yield break;if(error!=null){failed(error);yield break;}if(packError!=null){failed(packError);yield break;}
                string pathBundle=Path.Combine(RecoveredStorage.Root,"BBPC.Content606/transport",item.stage.game_config.asset.md5.ToLowerInvariant());
                Debug.Log("[BBPC.Load] bundle.fetch "+swL.ElapsedMilliseconds+" ms bytes="+bundle.Length);swL.Restart();
                var store=Task.Run(()=>Write(pathBundle,bundle));while(!store.IsCompleted){if(overlap&&!sideDone)sideDone=!side.MoveNext();yield return null;}
                if(store.IsFaulted){failed(store.Exception.GetBaseException().Message);yield break;}if(cancelled())yield break;if(error!=null){failed(error);yield break;}
                Debug.Log("[BBPC.Load] bundle.write "+swL.ElapsedMilliseconds+" ms");swL.Restart();
                phase?.Invoke("ConverterAndActorAssets");var prep=RecoveredDynamicRoles.Prepare(item,pathBundle,e=>packError=e,x=>progress(.04f+x*.26f),abort,allowNetwork);// preparacion de texturas (progreso real): 4..30 %
                while(true){if(!prep.MoveNext())break;if(overlap&&!sideDone)sideDone=!side.MoveNext();yield return prep.Current;}
                Debug.Log("[BBPC.Load] pack.prepareTotal "+swL.ElapsedMilliseconds+" ms (sideDone="+sideDone+")");
                if(cancelled())yield break;if(error!=null){failed(error);yield break;}if(packError!=null){failed(packError);yield break;}
                if(RecoveredRoleAssets.ForStage(item.stage.sid,item.stage.aid)==null){failed("Conversión sin pack validado");yield break;}
                blocker=PreparationBlocker(item);if(blocker!=""){failed(blocker);yield break;}
            }
            swL.Restart();progress(.3f);phase?.Invoke("ChartAudioTransport");
            while(!sideDone){sideDone=!side.MoveNext();if(!sideDone)yield return null;}
            Debug.Log("[BBPC.Load] chart+audio.join "+swL.ElapsedMilliseconds+" ms");swL.Restart();
            if(cancelled())yield break;
            if(error!=null){failed(error);yield break;}progress(.8f);
            long kr=RecoveredHitchDiag.Mark();RecordCachedSong(item,variant);RecoveredHitchDiag.Cost("Prepare.RecordCachedSong",kr);
            RecoveredBeatmap chart=decoded.Chart;
            TutorialDefinition definition=decoded.Definition;
            progress(.9f);
            if(cancelled())yield break;
            phase?.Invoke("UnityAudio");yield return RecoveredTutorialContent.PrepareAudio(definition,chart,path,ready,failed,x=>progress(.9f+x*.1f));Debug.Log("[BBPC.Load] audio.unityClip "+swL.ElapsedMilliseconds+" ms");
        }
        
        // Solo hace yield null (Fetch y el bucle de decodificacion), por eso se puede avanzar a mano junto a otra corrutina.
        private static IEnumerator ChartAudioDecode(SongItem item,string variant,string sid,string aid,string title,string artist,int hp,int difficulty,int playType,int declaredDurationMs,string path,Func<bool> cancelled,bool allowNetwork,Action<string> fail,Action<DecodedStage> done)
        {
            var sw=System.Diagnostics.Stopwatch.StartNew();byte[] chartBytes=null,audioBytes=null;string error=null;
            var f1=Fetch(item.stage.beatmap,2*1024*1024,b=>chartBytes=b,e=>error=e,cancelled,allowNetwork);while(f1.MoveNext())yield return null;if(cancelled())yield break;
            if(error!=null){fail(error);yield break;}
            Debug.Log("[BBPC.Load] chart.fetch "+sw.ElapsedMilliseconds+" ms");sw.Restart();
            var f2=Fetch(item.stage.beatmap_data,24*1024*1024,b=>audioBytes=b,e=>error=e,cancelled,allowNetwork);while(f2.MoveNext())yield return null;if(cancelled())yield break;
            if(error!=null){fail(error);yield break;}
            Debug.Log("[BBPC.Load] audio.fetch "+sw.ElapsedMilliseconds+" ms");sw.Restart();
            var beatmapLocation=item.stage.beatmap;var audioLocation=item.stage.beatmap_data;
            Task<DecodedStage> decode=Task.Run(() => DecodeAndStore(beatmapLocation,chartBytes,audioLocation,audioBytes,path,variant,sid,aid,title,artist,hp,difficulty,playType,declaredDurationMs));
            while(!decode.IsCompleted)yield return null;
            if(decode.IsFaulted||decode.IsCanceled)
            {
                var fault=decode.Exception?.GetBaseException();
                if(fault!=null)Debug.LogException(fault);
                fail(fault==null?"Content preparation cancelled":"Chart/audio: "+fault.GetType().Name+": "+fault.Message);yield break;
            }
            Debug.Log("[BBPC.Load] chart+audio.decode "+sw.ElapsedMilliseconds+" ms");
            done(decode.Result);
        }
        private sealed class DecodedStage {public TutorialDefinition Definition;public RecoveredBeatmap Chart;}
        // No Unity API on this worker: only cryptography, managed JSON and disk I/O.
        private static DecodedStage DecodeAndStore(RemoteSongFile beatmap,byte[] beatmapBytes,RemoteSongFile audioLocation,byte[] audioBytes,string path,
            string variant,string sid,string aid,string title,string artist,int hp,int difficulty,int playType,int durationMs)
        {
            byte[] jsonBytes=RecoveredContentBytes.Decode(beatmap,beatmapBytes);
            byte[] mp3Bytes=RecoveredContentBytes.Decode(audioLocation,audioBytes);
            var chart=RecoveredBeatmap.Parse(new UTF8Encoding(false,false).GetString(jsonBytes)) /* DecryptorUtils.c:62 Encoding.Default: tolerant UTF8 (invalid bytes -> U+FFFD), not strict */;
            // PlayRoomCenter/GameStageController::PlayFinishDuration 0x2CDF708/0x2D18368: stage duration if >0, else beatmap total_time if >0, else the audio length (AudioPlayer::Duration).
            // The original never rejects a chart whose last note passes that duration (StageJsonParser 0x2CC8168 and GameStageDataProvider::Refresh 0x2D06F00 do no such check; docs/agent-reports/T2).
            if(durationMs<=0&&chart.total_time>0)durationMs=chart.total_time;
            if(durationMs<=0)throw new InvalidDataException("No stage duration and no total_time in the beatmap (original would fall back to the audio length)");
            Write(path,mp3Bytes);
            return new DecodedStage{
                Chart=chart,
                Definition=new TutorialDefinition{variant=variant,sid=sid,aid=aid,title=title,artist=artist,hp=hp,difficulty=difficulty,
                    playType=playType,declaredDurationMs=durationMs,actions=chart.actions.Length,
                    chartSha256=RecoveredContentBytes.Hash(jsonBytes),audioSha256=RecoveredContentBytes.Hash(mp3Bytes)}
            };
        }
        internal static void Write(string path,byte[] bytes)
        {Directory.CreateDirectory(Path.GetDirectoryName(path));string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllBytes(temp,bytes);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}}
        internal static IEnumerator Fetch(RemoteSongFile location,int limit,Action<byte[]> ready,Action<string> failed,Func<bool> cancelled,bool allowNetwork,Action<float> progress=null)
        {
            string key=location.md5.ToLowerInvariant();string disk=Path.Combine(RecoveredStorage.Root,"BBPC.Content606/transport",key);
            string bundled=Path.Combine(Application.streamingAssetsPath,"Recovered606/Transport",key);
            foreach(var file in new[]{bundled,disk})
            {
                if(!File.Exists(file))continue;
                var load=Task.Run(()=>{if(new FileInfo(file).Length>limit)return null;var value=File.ReadAllBytes(file);return RecoveredContentBytes.Hash(value,true)==key?value:null;});
                while(!load.IsCompleted)yield return null;
                if(load.IsFaulted){failed(load.Exception.GetBaseException().GetType().Name);yield break;}if(cancelled())yield break;
                if(load.Result!=null){ready(load.Result);yield break;}
                // Corrupt cache never becomes accepted content or skips transport validation.
            }
            if(!allowNetwork){failed("Verified transport cache missing (offline)");yield break;}
            // A truncated transfer is retried once. The cache is never poisoned: bytes are written only
            // after the MD5 matches the descriptor the server gave us.
            for(int attempt=1;attempt<=2;attempt++)
            {
                using(var request=UnityWebRequest.Get(location.url))
                {
                    request.timeout=30;request.redirectLimit=0;UnityWebRequestAsyncOperation operation=null;string startError=null;
                    try{operation=request.SendWebRequest();}catch(InvalidOperationException e){startError=e.Message;}
                    if(startError!=null){failed(startError);yield break;}
                    while(!operation.isDone){if(cancelled()){request.Abort();yield break;}if(request.downloadedBytes>(ulong)limit){request.Abort();break;}progress?.Invoke(request.downloadProgress);yield return null;}
                    if(request.result!=UnityWebRequest.Result.Success||request.responseCode!=200||request.downloadedBytes>(ulong)limit)
                    {
                        if(attempt<2)continue;
                        failed("Content HTTP "+request.responseCode);yield break;
                    }
                    byte[] bytes=request.downloadHandler.data;string storeError=null;
                    var store=Task.Run(()=>{if(RecoveredContentBytes.Hash(bytes,true)!=key)throw new InvalidDataException("Transport MD5 mismatch");Write(disk,bytes);});
                    while(!store.IsCompleted)yield return null;
                    if(store.IsFaulted)storeError=store.Exception.GetBaseException().Message;
                    if(cancelled())yield break;
                    if(storeError==null){ready(bytes);yield break;}
                    if(attempt<2&&storeError.IndexOf("Transport MD5 mismatch",StringComparison.Ordinal)>=0)continue;
                    failed(storeError);yield break;
                }
            }
            failed("Content transfer failed");
        }
    }
}
