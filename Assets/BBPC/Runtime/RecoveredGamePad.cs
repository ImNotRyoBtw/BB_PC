using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Skins de notas "GamePad" (PlayRoom.Appearance.*). Evidencia: analysis\agent-reports\gamepad-skins.md (VAs de Ghidra).
    //  - GET /beatmusic/gamepad/list (GamePadAppearanceManager.GetInfoAsync 0x2846414) -> bundles[{type,preview,open_url,task{tid,target,finish,status,desc,rewards[{type 17,arrow{arr_id,animation{md5,url}},click_effect{ceff_id,animation}}]}}].
    //  - Seleccion actual = user.arrow / user.click_effect del perfil (UserModel.Arrow/ClickEffect); GamePadResourceManager.LoadConfig 0x284AEC0 descarga animation.url (md5) como
    //    KeyBoardNoteConfig (android_keyboard_note_*) y KeyBoardEffectConfig (android_keyboard_effect_*). "__DEFAULT__" = Resources UIEffect/keyboard_*_default = camino original del port (sin cambios).
    //  - Conversion: GamePadWorker.exe (tools\freeplay\GamePadWorker.cs, AssetStudio) -> gamepad.json + sprites/*.png en BBPC.Content606/gamepad/<md5>-v1.
    //  - Aplicacion: KeysContainer.InitKeyNoteByConfig/InitEffectByConfig/InitKeyNoteUI (RecoveredNoteEffects.ApplySkin + RecoveredPlayRoom.Spawn).
    public static class RecoveredGamePad
    {
        public const string DefaultId = "__DEFAULT__";
        // ---- modelo de gamepad/list ----
        [Serializable] public sealed class AssetRef { public string url, md5; public RemoteSongFile ToRemote() { return new RemoteSongFile { url = url, md5 = md5 }; } }
        [Serializable] public sealed class PreviewRef { public string[] urls; public string uri; public SongImage ToImage() { return new SongImage { urls = urls, uri = uri }; } }
        [Serializable] public sealed class ArrowModel { public string arr_id; public AssetRef animation; }
        [Serializable] public sealed class ClickEffectModel { public string ceff_id; public AssetRef animation; }
        [Serializable] public sealed class RewardModel { public int type; public ArrowModel arrow; public ClickEffectModel click_effect; }
        [Serializable] public sealed class TaskModel { public string tid, desc; public int type, target, finish, status; public bool need_progress; public long progression_expiration; public RewardModel[] rewards; }
        [Serializable] public sealed class BundleModel { public int type; public string open_url; public PreviewRef preview; public TaskModel task; }
        [Serializable] public sealed class ListData { public BundleModel[] bundles; }
        [Serializable] public sealed class ListEnvelope { public int status; public ListData data; }
        // GamePadBundleViewModel: IsUnlocked = task==null || task.status==2 (0x2949C8C); Current = task.finish; Total = task.target.
        public static bool IsUnlocked(BundleModel b) { return b.task == null || b.task.status == 2; }
        public static RewardModel ValidReward(BundleModel b)
        {
            if (b.task == null || b.task.rewards == null) return null;
            foreach (var r in b.task.rewards) if (r != null && r.type == 17 && r.arrow != null && r.click_effect != null) return r;
            return null;
        }

        // ---- datos convertidos ----
        [Serializable] public sealed class GpSprite { public string id, name, file; public int w, h; public float[] pivot, border; public float ppu; }
        // Hijo del prefab de una pieza (descendientes UI con ruta relativa "A/B"): los clips con bindings de hijos (GamePadWorker v2) los animan por path.
        [Serializable] public sealed class GpChild { public string name, path, sprite; public bool active; public float[] aMin, aMax, pos, size, pivot, scale, color; public int imageType, enabled; }
        [Serializable] public sealed class GpPiece { public string name, sprite; public float[] aMin, aMax, pos, size, pivot, scale, color; public int imageType; public RecoveredEffectClip clip; public GpChild[] children; public bool Valid { get { return !string.IsNullOrEmpty(name); } } }
        [Serializable] public sealed class GpSub { public string head, line, tail; public float[] effect; public GpPiece hit, hold; }
        [Serializable] public sealed class GpNoteLane { public int key, imgType; public GpPiece keyObject; public GpSub normal, transparency; }
        [Serializable] public sealed class GpEffectLane { public int key; public GpPiece hit, hold, transparency; }
        [Serializable] public sealed class GpNoteFile { public string kind; public float[] headNoteSize; public GpNoteLane[] lanes; public GpSprite[] sprites; }
        [Serializable] public sealed class GpEffectFile { public string kind; public GpEffectLane[] lanes; public GpSprite[] sprites; }

        public sealed class Skin
        {
            public string arrId, ceffId;
            public GpNoteFile note; public GpEffectFile effect;
            public readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
            public Sprite Sprite(string id) { Sprite s; return !string.IsNullOrEmpty(id) && sprites.TryGetValue(id, out s) ? s : null; }
            public GpNoteLane NoteLane(int key) { if (note == null || note.lanes == null) return null; foreach (var l in note.lanes) if (l != null && l.key == key) return l; return null; }
            public GpEffectLane EffectLane(int key) { if (effect == null || effect.lanes == null) return null; foreach (var l in effect.lanes) if (l != null && l.key == key) return l; return null; }
            // KeyNoteUIManager.GetUISprite(key, type, light): light=celda del jugador -> normal; CPU (rival) -> transparency.
            public bool Notes(int key, bool rival, out Sprite head, out Sprite line, out Sprite tail, out int imgType)
            {
                head = line = tail = null; imgType = -1;
                var l = NoteLane(key); if (l == null) return false;
                var sub = rival ? l.transparency : l.normal; if (sub == null) return false;
                head = Sprite(sub.head); line = Sprite(sub.line); tail = Sprite(sub.tail); imgType = l.imgType;
                return head != null || line != null || tail != null;
            }
        }

        public static Skin Current { get; private set; }
        public static string CurrentArrowId { get; private set; } = DefaultId;
        public static string CurrentClickEffectId { get; private set; } = DefaultId;
        public static ListEnvelope LastList { get; private set; }
        private static readonly Dictionary<string, GpNoteFile> noteCache = new Dictionary<string, GpNoteFile>();
        private static readonly Dictionary<string, GpEffectFile> effectCache = new Dictionary<string, GpEffectFile>();
        private static readonly Dictionary<string, Dictionary<string, Sprite>> spriteCache = new Dictionary<string, Dictionary<string, Sprite>>();
        private static readonly HashSet<string> failed = new HashSet<string>();
        private static bool loading;

        public static ListEnvelope ParseList(string body)
        {
            try { var env = JsonUtility.FromJson<ListEnvelope>(body); if (env != null && env.status == 1 && env.data != null && env.data.bundles != null) { LastList = env; return env; } }
            catch (Exception e) { Debug.LogWarning("[BBPC.GamePad] gamepad/list parse: " + e.Message); }
            return null;
        }

        // GetInfoAsync: GET /beatmusic/gamepad/list (ruta de lectura permitida).
        public static IEnumerator FetchList(RecoveredFrontend fe, Action<ListEnvelope> done)
        {
            string body = null;
            if (fe != null && fe.Services != null) yield return fe.Services.FetchObserved(RecoveredReadContracts.GamepadList, v => body = v);
            var env = body != null ? ParseList(body) : null;
            Debug.Log("[BBPC.GamePad] GET gamepad/list -> " + (env != null ? env.data.bundles.Length + " bundles" : "sin respuesta"));
            done(env);
        }

        // LoadConfig(UserModel): seleccion actual del perfil (user.arrow / user.click_effect). Sin animacion o id por defecto -> aspecto por defecto.
        public static IEnumerator LoadSelected(RecoveredFrontend fe)
        {
            if (loading) yield break;
            string forced = Debug.isDebugBuild ? Environment.GetEnvironmentVariable("BBPC_GAMEPAD_FORCE") : null;
            if (!string.IsNullOrEmpty(forced)) { yield return ForceById(fe, forced); yield break; }
            var user = fe != null && fe.Services != null && fe.Services.Account.ServerProfile != null ? fe.Services.Account.ServerProfile.user : null;
            if (user == null || user.arrow == null || user.click_effect == null) { SetDefault(); yield break; }
            yield return Load(user.arrow.arr_id, user.arrow.animation, user.click_effect.ceff_id, user.click_effect.animation);
        }

        // Solo bajo driver/Development: fuerza una skin del list por arr_id (o "default").
        public static IEnumerator ForceById(RecoveredFrontend fe, string arrId)
        {
            if (arrId == "default" || arrId == DefaultId) { Forced = true; SetDefault(); Debug.Log("[BBPC.GamePad] forzada skin por defecto"); yield break; }
            ListEnvelope env = LastList;
            if (env == null) yield return FetchList(fe, e => env = e);
            if (env == null) { Debug.LogWarning("[BBPC.GamePad] forzar " + arrId + ": sin gamepad/list"); yield break; }
            foreach (var b in env.data.bundles)
            {
                var r = ValidReward(b);
                if (r != null && r.arrow.arr_id == arrId) { Debug.Log("[BBPC.GamePad] forzada skin " + arrId + " (solo pruebas)"); yield return LoadLocal(r.arrow.arr_id, r.arrow.animation != null ? r.arrow.animation.ToRemote() : null, r.click_effect.ceff_id, r.click_effect.animation != null ? r.click_effect.animation.ToRemote() : null); yield break; }
            }
            Debug.LogWarning("[BBPC.GamePad] forzar: arr_id " + arrId + " no esta en el list");
        }

        // Seleccion forzada/en memoria (driver, dry-run): el refresco del perfil no la pisa.
        public static bool Forced { get; private set; }
        public static IEnumerator LoadLocal(string arrId, RemoteSongFile noteAsset, string ceffId, RemoteSongFile effectAsset) { Forced = true; yield return Load(arrId, noteAsset, ceffId, effectAsset); }
        // Perfil refrescado (AccountChanged): si cambio user.arrow, recarga (UserModel -> TryUpdateSelected -> LoadConfig).
        public static void OnAccountChanged(RecoveredFrontend fe)
        {
            if (Forced || loading || fe == null || !Application.isPlaying) return;
            var u = fe.Services != null && fe.Services.Account.ServerProfile != null ? fe.Services.Account.ServerProfile.user : null;
            string id = u != null && u.arrow != null && !string.IsNullOrEmpty(u.arrow.arr_id) ? u.arrow.arr_id : DefaultId;
            if (id != CurrentArrowId) fe.StartCoroutine(LoadSelected(fe));
        }

        public static void SetDefault() { Current = null; CurrentArrowId = DefaultId; CurrentClickEffectId = DefaultId; }

        public static IEnumerator Load(string arrId, RemoteSongFile noteAsset, string ceffId, RemoteSongFile effectAsset)
        {
            if (string.IsNullOrEmpty(arrId) || arrId == DefaultId) { SetDefault(); yield break; }
            loading = true;
            var skin = new Skin { arrId = arrId, ceffId = string.IsNullOrEmpty(ceffId) ? DefaultId : ceffId };
            bool ok = true;
            if (noteAsset != null && !string.IsNullOrEmpty(noteAsset.md5))
            {
                GpNoteFile nf = null; Dictionary<string, Sprite> sp = null;
                yield return Prepare<GpNoteFile>(noteAsset, noteCache, (f, s) => { nf = f; sp = s; });
                if (nf == null) ok = false; else { skin.note = nf; foreach (var p in sp) skin.sprites[p.Key] = p.Value; }
            }
            if (ok && skin.ceffId != DefaultId && effectAsset != null && !string.IsNullOrEmpty(effectAsset.md5))
            {
                GpEffectFile ef = null; Dictionary<string, Sprite> sp = null;
                yield return Prepare<GpEffectFile>(effectAsset, effectCache, (f, s) => { ef = f; sp = s; });
                if (ef == null) Debug.LogWarning("[BBPC.GamePad] efecto de pulsacion " + skin.ceffId + " no disponible: solo skin de notas");
                else { skin.effect = ef; foreach (var p in sp) skin.sprites[p.Key] = p.Value; }
            }
            loading = false;
            if (!ok || skin.note == null) { Debug.LogWarning("[BBPC.GamePad] skin " + arrId + " no disponible: aspecto por defecto"); SetDefault(); yield break; }
            ReleaseUnused((noteAsset != null && noteAsset.md5 != null ? noteAsset.md5.ToLowerInvariant() : ""), (effectAsset != null && effectAsset.md5 != null ? effectAsset.md5.ToLowerInvariant() : ""));
            Current = skin; CurrentArrowId = skin.arrId; CurrentClickEffectId = skin.ceffId;
            Debug.Log("[BBPC.GamePad] skin activa arr_id=" + skin.arrId + " ceff_id=" + skin.ceffId + " sprites=" + skin.sprites.Count + " efecto=" + (skin.effect != null));
        }

        // Descarga (md5) + conversion GamePadWorker + carga de sprites. T = GpNoteFile o GpEffectFile.
        private static IEnumerator Prepare<T>(RemoteSongFile asset, Dictionary<string, T> cache, Action<T, Dictionary<string, Sprite>> done) where T : class
        {
            string md5 = asset.md5.ToLowerInvariant(); T hit;
            if (cache.TryGetValue(md5, out hit)) { done(hit, spriteCache[md5]); yield break; }
            if (failed.Contains(md5) || string.IsNullOrEmpty(asset.url)) { done(null, null); yield break; }
            string converter = Path.Combine(Application.streamingAssetsPath, "Recovered606/StageConverter"), exe = Path.Combine(converter, "GamePadWorker.exe");
            string transport = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/transport"), bundle = Path.Combine(transport, md5);
            string dir = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/gamepad/" + md5 + "-v2");
            if (!File.Exists(Path.Combine(dir, "gamepad.json")))
            {
                try { string old = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/gamepad/" + md5 + "-v1"); if (Directory.Exists(old)) Directory.Delete(old, true); } catch (Exception) { }
                if (!File.Exists(exe)) { failed.Add(md5); Debug.LogWarning("[BBPC.GamePad] GamePadWorker.exe no incluido en esta build"); done(null, null); yield break; }
                if (!(File.Exists(bundle) && RecoveredContentBytes.Hash(File.ReadAllBytes(bundle), true) == md5))
                {
                    using (var req = UnityWebRequest.Get(asset.url))
                    {
                        req.timeout = 30; var op = req.SendWebRequest(); while (!op.isDone) yield return null;
                        if (req.result != UnityWebRequest.Result.Success || req.responseCode != 200 || RecoveredContentBytes.Hash(req.downloadHandler.data, true) != md5) { failed.Add(md5); Debug.LogWarning("[BBPC.GamePad] descarga " + asset.url + ": http=" + req.responseCode + " " + req.error); done(null, null); yield break; }
                        Directory.CreateDirectory(transport); string tmp = bundle + ".part"; File.WriteAllBytes(tmp, req.downloadHandler.data); if (File.Exists(bundle)) File.Delete(bundle); File.Move(tmp, bundle);
                    }
                }
                string err = null;
                var task = Task.Run(() => { try { Run(converter, exe, bundle, md5, dir); } catch (Exception e) { err = e.GetType().Name + ": " + e.Message; } });
                while (!task.IsCompleted) yield return null;
                if (err != null) { failed.Add(md5); Debug.LogWarning("[BBPC.GamePad] conversion " + md5 + ": " + err); done(null, null); yield break; }
            }
            T file = null; var sprites = new Dictionary<string, Sprite>(); string why = null;
            try
            {
                string json = File.ReadAllText(Path.Combine(dir, "gamepad.json"));
                file = JsonUtility.FromJson<T>(json);
                GpSprite[] list = file is GpNoteFile ? (file as GpNoteFile).sprites : (file as GpEffectFile).sprites;
                foreach (var s in list)
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                    if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(Path.Combine(dir, s.file)), true)) throw new InvalidDataException("PNG " + s.file);
                    var pv = new Vector2(s.pivot[0], s.pivot[1]); var bd = new Vector4(s.border[0], s.border[1], s.border[2], s.border[3]);
                    sprites[s.id] = UnityEngine.Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pv, s.ppu <= 0 ? 100f : s.ppu, 0, SpriteMeshType.FullRect, bd);
                }
            }
            catch (Exception e) { why = e.Message; file = null; DestroySprites(sprites); }
            if (file == null) { failed.Add(md5); Debug.LogWarning("[BBPC.GamePad] carga " + md5 + ": " + why); done(null, null); yield break; }
            cache[md5] = file; spriteCache[md5] = sprites;
            done(file, sprites);
        }

        private static void DestroySprites(Dictionary<string, Sprite> d)
        {
            foreach (var sp in d.Values) if (sp != null) { if (sp.texture != null) UnityEngine.Object.Destroy(sp.texture); UnityEngine.Object.Destroy(sp); }
            d.Clear();
        }
        // Libera texturas/sprites de skins que ya no estan en uso (la cache por md5 solo conserva la seleccion actual).
        private static void ReleaseUnused(params string[] keep)
        {
            var drop = new List<string>();
            foreach (var k in spriteCache.Keys) if (Array.IndexOf(keep, k) < 0) drop.Add(k);
            foreach (var k in drop) { DestroySprites(spriteCache[k]); spriteCache.Remove(k); noteCache.Remove(k); effectCache.Remove(k); }
        }

        private static void Run(string converter, string exe, string bundle, string md5, string dir)
        {
            Directory.CreateDirectory(dir);
            string job = Path.Combine(dir, "job.json");
            File.WriteAllText(job, "{\"bundle\":\"" + bundle.Replace("\\", "/") + "\",\"md5\":\"" + md5 + "\"}");
            var start = new ProcessStartInfo(exe, "\"" + job + "\" \"" + dir + "\" \"" + Path.Combine(converter, "schema.bundle") + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = converter, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var p = Process.Start(start))
            {
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(90000)) { p.Kill(); throw new TimeoutException("GamePadWorker > 90 s"); }
                Task.WaitAll(o, e);
                if (p.ExitCode != 0) throw new InvalidDataException(File.Exists(Path.Combine(dir, "result.json")) ? File.ReadAllText(Path.Combine(dir, "result.json")) : "exit " + p.ExitCode);
            }
        }

        public static void ApplyRect(RectTransform rt, GpChild p) { ApplyRect(rt, p.aMin, p.aMax, p.pivot, p.size, p.pos, p.scale); }
        public static void ApplyRect(RectTransform rt, GpPiece p) { ApplyRect(rt, p.aMin, p.aMax, p.pivot, p.size, p.pos, p.scale); }
        private static void ApplyRect(RectTransform rt, float[] aMin, float[] aMax, float[] pivot, float[] size, float[] pos, float[] scale)
        {
            if (aMin != null && aMin.Length == 2) rt.anchorMin = new Vector2(aMin[0], aMin[1]);
            if (aMax != null && aMax.Length == 2) rt.anchorMax = new Vector2(aMax[0], aMax[1]);
            if (pivot != null && pivot.Length == 2) rt.pivot = new Vector2(pivot[0], pivot[1]);
            if (size != null && size.Length == 2) rt.sizeDelta = new Vector2(size[0], size[1]);
            if (pos != null && pos.Length == 2) rt.anchoredPosition = new Vector2(pos[0], pos[1]);
            if (scale != null && scale.Length >= 2) rt.localScale = new Vector3(scale[0], scale[1], 1f);
        }

        // ---- seleccion: POST /beatmusic/gamepad/config {type:3, arr_id, ceff_id} (GamePadApperanceInfos.PostUpdateSelected 0x2849CBC) ----
        public static string ConfigBody(string arrId, string ceffId)
        {
            return "{\"type\":3,\"arr_id\":\"" + (arrId ?? DefaultId) + "\",\"ceff_id\":\"" + (ceffId ?? DefaultId) + "\"}";
        }
    }
}
