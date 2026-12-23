using System;
using System.IO;
using System.Text;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Collections.Generic;
namespace BBPC.UnityRuntime
{
    // Unmarked public DTOs keep missing fields optional in DataContractJsonSerializer.
    // JSON names come from 6.0.6 JsonProperty attributes, not C# member spelling.
    public sealed class SongCatalog { public SongItem[] items; public SongFilter[] filters;
        internal static T Read<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 16 * 1024 * 1024) throw new FormatException("Empty/oversized catalog");
            try { using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json))) return (T)new DataContractJsonSerializer(typeof(T),new DataContractJsonSerializerSettings{MaxItemsInObjectGraph=2000000,UseSimpleDictionaryFormat=true}).ReadObject(stream); }
            catch (SerializationException e) { throw new FormatException("Invalid catalog JSON", e); }
        }
        public static SongCatalog Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Empty catalog");
            var result = Read<SongCatalog>(json);
            if (result == null || result.items == null) throw new FormatException("Expected SongListRespModel.items");
            Validate(result);
            return result;
        }
        internal static void Validate(SongCatalog catalog)
        {
            if(catalog==null||catalog.items==null)throw new FormatException("Expected SongListRespModel.items");
            var ids=new HashSet<string>();int count=0;
            foreach(var item in Enumerate(catalog.items))
            {
                if(++count>10000||item==null||item.stage==null||string.IsNullOrWhiteSpace(item.stage.sid)||!ids.Add(item.stage.Key))throw new FormatException("Missing/duplicate stage.sid+aid or excessive catalog");
            }
        }
        public static IEnumerable<SongItem> Enumerate(SongItem[] items,int depth=0)
        {
            if(depth>16)throw new FormatException("Catalog variant nesting limit exceeded");
            if(items==null)yield break;
            foreach(var item in items){yield return item;if(item!=null)foreach(var variant in Enumerate(item.more,depth+1))yield return variant;}
        }
    }
    public sealed class CatalogEnvelope { public int status; public int? err_code; public SongCatalog data;
        // Misma respuesta se valida/guarda/recibe: se parsea una vez (en hilo secundario) y las demas llamadas reutilizan el resultado.
        // Hasta 4 respuestas recientes (cache de disco, red, copia releida por Store): con un solo hueco, un hilo evictaba el resultado y el hilo principal reparseaba 4,6 MB (2,9-5 s congelado).
        private static readonly string[] memoJson = new string[4]; private static readonly SongCatalog[] memoResult = new SongCatalog[4]; private static int memoNext; private static readonly object memoLock = new object();
        public static SongCatalog Parse(string json)
        {
            lock (memoLock) { for (int i = 0; i < memoJson.Length; i++) if (memoResult[i] != null && ReferenceEquals(json, memoJson[i])) return memoResult[i]; }
            var sw = System.Diagnostics.Stopwatch.StartNew(); var result = ParseUncached(json);
            UnityEngine.Debug.Log("[BBPC.Boot] CatalogEnvelope.Parse sin memo " + sw.ElapsedMilliseconds + " ms hilo=" + System.Threading.Thread.CurrentThread.ManagedThreadId + " len=" + json.Length);
            lock (memoLock) { memoJson[memoNext] = json; memoResult[memoNext] = result; memoNext = (memoNext + 1) % memoJson.Length; }
            return result;
        }
        private static SongCatalog ParseUncached(string json)
        {
            var envelope = SongCatalog.Read<CatalogEnvelope>(json);
            if (envelope == null || envelope.status != 1 || envelope.err_code.GetValueOrDefault()!=0 || envelope.data == null) throw new FormatException("Catalog envelope rejected");
            // Native model has recursive more[]; JsonUtility materializes it up to its depth limit even when absent.
            // Standard managed JSON reader preserves the existing DTO without that Unity serialization warning.
            SongCatalog.Validate(envelope.data);
            return envelope.data;
        }
    }
    public sealed class SongItem { public SongMetadata stage; public SongItem[] more;public SongRestriction restriction;public SongAchievement achievement; }
    public sealed class SongAchievement { public float? top_progress; } // StageModel.Achievement.TopProgress (0..100): estrellas de la lista
    public sealed class SongRestriction { public int unlock_type,quantity;public bool? unlock_status;public long unlock_ts;public int? unlocked_ex_level; }
    public sealed class SongMetadata
    {
        public string sid, aid, title, artist,version_title,bf_name,boss_name,yid; public int difficulty,difficulty_v2, hp, play_type,genre,asset_flag; public float duration,bpm;
        public long ctime;public int[] genres;public string[] keywords;public bool coverable;
        public SongImage cover;public SongProgressIcons progress_icon;public SongGameConfig game_config;
        public SongSubMark sub_mark;
        public RemoteSongFile beatmap, beatmap_data;
        public string Key => sid+"\u001f"+(aid??"");
        // StageMetaModel.CurrentDifficulty 6.0.6: clamp v2 to 1..8. Never fall back to legacy difficulty.
        public int CurrentDifficulty => Math.Max(1,Math.Min(8,difficulty_v2));
    }
    public sealed class SongImage {public string[] urls;public string uri;public int width,height;
        // BoxModel.draw_info (nameframe): GetImageType()/GetBorderWithDefault(). Los rellena RecoveredServerBox; no se serializan.
        [NonSerialized,System.Runtime.Serialization.IgnoreDataMember] public int drawType;[NonSerialized,System.Runtime.Serialization.IgnoreDataMember] public UnityEngine.Vector4 drawBorder;}
    public sealed class SongProgressIcons {public SongImage light,dark;}
    public sealed class SongSubMark {public int tag,style;public string text;}
    public sealed class SongGameConfig {public string[] bfs,gfs,bosses,bgs,others;public int[] groups;public string bf,gf,boss,bg;public RemoteSongFile asset,vs_asset,vs_end_asset;public SongRaceCoin race_coin;}
    // GameConfigure.RaceCoinModel ([JsonProperty("race_coin")], dump.cs TypeDefIndex 3338-3340): monedas de VS con evento activo. Fever = FirstOrDefault(Fevers) o el campo legacy "fever" (VSRaceCoinModel.get_Fever).
    public sealed class SongNoteConfig {public int ts,key,hit_type;}
    public sealed class SongRaceFever {public string id;public RemoteSongFile beatmap;public int duration;}
    public sealed class SongRaceCoin {public int check_offset;public SongNoteConfig[] note_config;public SongRaceFever fever;public System.Collections.Generic.Dictionary<string,SongRaceFever> fevers;}
    public sealed class RemoteSongFile { public string url, md5; }
    public sealed class SongFilter { public string id, title; public int type, tag, genre; }
    public enum CatalogOrigin { Unavailable, HistoricalTestCapture, Verified606Snapshot, Captured606Partial, ValidatedLocal606, PublicOffline606 }
    public sealed class SongSelection
    {
        private static readonly Dictionary<string,string> localVariants=new Dictionary<string,string>{{"gEYv\u001f9m6w","elastic"},{"lJY\u001fMZm","dunk"}};
        public static void RegisterVerifiedLocal(string sid,string aid,string variant)
        {if(string.IsNullOrWhiteSpace(sid)||string.IsNullOrWhiteSpace(variant))throw new ArgumentException("Verified local binding required");string key=sid+"\u001f"+(aid??"");string previous;if(localVariants.TryGetValue(key,out previous)&&previous!=variant)throw new InvalidOperationException("Ambiguous local stage binding");localVariants[key]=variant;}
        public static string LocalVariant(SongMetadata song)=>song==null?null:song.sid=="beginner_guider"?"normal":localVariants.TryGetValue(song.Key,out var variant)?variant:null;
        public static bool HasVerifiedLocalContent(SongMetadata song)=>LocalVariant(song)!=null;
        public SongMetadata Song { get; private set; }
        public CatalogOrigin Origin { get; private set; }
        public void Select(SongMetadata song, CatalogOrigin origin)
        {
            if (song == null || string.IsNullOrWhiteSpace(song.sid)) throw new ArgumentException("stage.sid required");
            if (origin == CatalogOrigin.Unavailable) throw new InvalidOperationException("Catalog unavailable");
            Song = song; Origin = origin;
        }
        // No network request, decryption guess, paid unlock or Android bundle execution is hidden here.
        public string PreparationBlocker()
        {
            if (Song == null) return "Catálogo 6.0.6 no disponible: no hay canción seleccionada.";
            if(Origin==CatalogOrigin.ValidatedLocal606)return HasVerifiedLocalContent(Song)?"":"Contenido local sin vínculo verificado.";
            if(Origin==CatalogOrigin.PublicOffline606)return "Snapshot público offline: faltan stage/info, recursos verificados y restricciones de la identidad actual.";
            if (Origin == CatalogOrigin.Captured606Partial) return "Captura 6.0.6 truncada: solo campos visibles; audio/chart no recuperados.";
            if (Origin != CatalogOrigin.Verified606Snapshot) return "Captura histórica solo para pruebas; no autoriza una partida 6.0.6.";
            if (Song.beatmap == null || Song.beatmap_data == null) return "Faltan las locaciones originales beatmap / beatmap_data.";
            return "Pendiente: verificar caché, integridad, descifrado, parser, assets y lifecycle de partida. No se ha preparado audio/chart.";
        }
    }
}
