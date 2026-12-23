using System;
using System.Collections.Generic;
using System.IO;
using System.Collections;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Converted UI asset-bundle packs, keyed by the md5 the server sends (shop payload: cover_res_pack / resource_pack {url, md5}).
    // The game downloads the bundle by url+md5 and loads a prefab from it (SimpleAssetBundleManager). An Android bundle cannot be loaded by a
    // Windows Player (scripts/shaders/texture formats), so, like the role packs, it is converted once into plain data:
    //   <pack>/pack.json   RecoveredUiData (scenes + assets, sprite resources "file:<md5>/Sprites/x.png")
    //   <pack>/Sprites/*.png
    // Search order: <persistent>/BBPC.Content606/ui-v1/<md5>/ (produced by Tools/ui_pack_convert.py), then StreamingAssets/Recovered606/UiPacks/<md5>/.
    // Sprites are integrity-checked against the sha256 stored in pack.json. A missing pack returns null and a reason, never invented art.
    public static class RecoveredUiPacks
    {
        private static readonly Dictionary<string, RecoveredUiData> packs = new Dictionary<string, RecoveredUiData>();
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        public static string LastError { get; private set; }
        private static readonly Dictionary<string, string> ensureErrors = new Dictionary<string, string>(); // motivo del ultimo Ensure fallido por md5: Load borraba LastError y solo quedaba "sin convertir"

        private static IEnumerable<string> Roots()
        {
            yield return Path.Combine(Application.persistentDataPath, "BBPC.Content606", "ui-v1");
            yield return Path.Combine(Application.streamingAssetsPath, "Recovered606", "UiPacks");
        }

        // Claves (md5) de los packs ya convertidos en disco (para precalentar sus fuentes).
        public static List<string> AllPackKeys()
        {
            var r = new List<string>();
            foreach (var root in Roots()) { try { if (Directory.Exists(root)) foreach (var d in Directory.GetDirectories(root)) if (File.Exists(Path.Combine(d, "pack.json"))) { string k = Path.GetFileName(d).ToLowerInvariant(); if (!r.Contains(k)) r.Add(k); } } catch (Exception) { } }
            return r;
        }

        private static bool ValidMd5(string md5)
        {
            if (string.IsNullOrEmpty(md5) || md5.Length < 8 || md5.Length > 64) return false;
            foreach (char c in md5) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        public static string FindDirectory(string md5)
        {
            if (!ValidMd5(md5)) return null;
            foreach (var root in Roots()) { var dir = Path.Combine(root, md5.ToLowerInvariant()); if (File.Exists(Path.Combine(dir, "pack.json"))) return dir; }
            return null;
        }

        // Conversion bajo demanda (packs de tienda rotativos: cover_res_pack de Legacy/Themed). Descarga url, valida md5, UiPackWorker.exe sin raices
        // (raices = prefabs sin padre del bundle) y publica en ui-v1. Idempotente; si falla deja LastError y el llamador queda como antes.
        private static readonly HashSet<string> inFlight = new HashSet<string>(), failedStale = new HashSet<string>();

        // Pack persistente hecho por un worker anterior: hay que regenerarlo. NO se borra aqui: solo se sustituye si la conversion nueva sale bien (Publish).
        // Marcas: pad.v5 (fuentes), particles.v1 (ParticleSystem exportados), ptex.v1 (texturas ETC2 de particulas), pmeshes/ (mallas, render mode Mesh), crunch.v1 (texturas crunched 64/65).
        public static bool Stale(string dir)
        {
            if (dir == null || !dir.StartsWith(Application.persistentDataPath, StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                Func<string, bool> has = f => File.Exists(Path.Combine(dir, f));
                if (!has("pad.v5")) return true;
                if (!has("particles.v1")) { if (File.ReadAllText(Path.Combine(dir, "pack.json")).Contains("\"ParticleSystem\"")) return true; File.WriteAllText(Path.Combine(dir, "particles.v1"), "none"); }
                if (!has("scaler.v1")) { if (File.ReadAllText(Path.Combine(dir, "pack.json")).Contains("RectTransformSpriteScaler")) return true; File.WriteAllText(Path.Combine(dir, "scaler.v1"), "none"); } // sin los datos de RectTransformSpriteScaler
                if (has("particles.json") && !has("ptex.v1")) return true;
                if (has("particles.json") && !Directory.Exists(Path.Combine(dir, "pmeshes")) && File.ReadAllText(Path.Combine(dir, "particles.json")).Contains("\"m_RenderMode\":4")) return true;
                if (!has("srmat.v1") && has("result.json") && File.ReadAllText(Path.Combine(dir, "result.json")).Contains("\"bg:")) return true; // fondo con SpriteRenderers sin su material exportado
                return !has("crunch.v1") && has("result.json") && File.ReadAllText(Path.Combine(dir, "result.json")).Contains("Texture decode failed");
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.UiPacks] marcas: " + e.Message); return false; }
        }

        // stage -> final sin quedarse sin pack: el anterior se aparta, y si el segundo movimiento falla se restaura. Vale desde un hilo.
        public static void Publish(string stage, string final)
        {
            if (!Directory.Exists(final)) { Directory.Move(stage, final); return; }
            string old = final + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".old";
            if (Directory.Exists(old)) Directory.Delete(old, true);
            Directory.Move(final, old);
            try { Directory.Move(stage, final); } catch (Exception) { Directory.Move(old, final); throw; }
            try { Directory.Delete(old, true); } catch (Exception e) { Debug.LogWarning("[BBPC.UiPacks] resto " + old + ": " + e.Message); }
        }
        // Pack persistente convertido antes con menos raices (p.ej. dialogo de evento sin HolidaySignInCell): result.json lista las escenas.
        private static bool MissingRoots(string dir, string[] roots)
        {
            if (roots == null || !dir.StartsWith(Application.persistentDataPath, StringComparison.OrdinalIgnoreCase)) return false;
            try { string f = Path.Combine(dir, "result.json"), t = File.Exists(f) ? File.ReadAllText(f) : ""; foreach (var r in roots) if (!t.Contains("\"" + r + "\"")) return true; return false; } catch (Exception) { return false; }
        }
        // allRoots: un pack al que le falte alguna de las raices pedidas se regenera.
        public static IEnumerator Ensure(RemoteSongFile pack, string[] roots = null, bool allRoots = false)
        {
            if (pack == null || !ValidMd5(pack.md5) || string.IsNullOrEmpty(pack.url)) yield break;
            string md5 = pack.md5.ToLowerInvariant();
            string current = FindDirectory(md5); Func<string, bool> old = dir => Stale(dir) || (allRoots && MissingRoots(dir, roots)); bool stale = current != null && old(current);
            if (current != null && !stale) yield break;
            if (stale)
            {   // El pack de StreamingAssets ya al dia sustituye al persistente viejo sin descargar.
                string shipped = Path.Combine(Application.streamingAssetsPath, "Recovered606", "UiPacks", md5);
                if (current.StartsWith(Application.persistentDataPath, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(shipped, "pack.json")))
                { try { Directory.Delete(current, true); Forget(md5); yield break; } catch (Exception e) { Debug.LogWarning("[BBPC.UiPacks] pack antiguo: " + e.Message); } }
                if (failedStale.Contains(md5 + pack.url)) yield break; // ya fallo en esta sesion: se sigue usando el pack viejo
            }
            while (inFlight.Contains(md5)) yield return null;
            if (FindDirectory(md5) != null && !stale) yield break;
            if (stale) { current = FindDirectory(md5); if (current != null && !old(current)) yield break; } // lo regenero quien iba delante
            inFlight.Add(md5);
            try
            {
                byte[] bytes = null; string failure = null;
                using (var request = UnityWebRequest.Get(pack.url))
                {
                    request.timeout = 60;
                    var op = request.SendWebRequest(); while (!op.isDone) yield return null;
                    if (request.result != UnityWebRequest.Result.Success || (request.responseCode != 200 && !(Debug.isDebugBuild && pack.url.StartsWith("file:")))) failure = "descarga HTTP " + request.responseCode + " " + request.error; else bytes = request.downloadHandler.data;
                }
                if (failure == null)
                {
                    string root = Path.Combine(Application.persistentDataPath, "BBPC.Content606", "ui-v1"), converter = Path.Combine(Application.streamingAssetsPath, "Recovered606", "UiConverter");
                    var task = Task.Run(() => ConvertBundle(root, converter, md5, bytes, roots, stale));
                    while (!task.IsCompleted) yield return null;
                    failure = task.IsFaulted ? task.Exception.GetBaseException().Message : task.Result;
                }
                Debug.Log("[BBPC.UiPacks] " + md5 + " " + (failure ?? "convertido"));
                if (failure == null) ensureErrors.Remove(md5); else ensureErrors[md5] = failure;
                if (failure != null) { LastError = "Pack " + md5 + ": " + failure; if (stale) { failedStale.Add(md5 + pack.url); Debug.LogWarning("[BBPC.UiPacks] " + md5 + " regeneracion fallida, se conserva el pack anterior"); } }
                else Forget(md5);
            }
            finally { inFlight.Remove(md5); }
        }

        private static string ConvertBundle(string root, string converter, string md5, byte[] bytes, string[] roots = null, bool replace = false)
        {
            if (RecoveredContentBytes.Hash(bytes, true) != md5) return "MD5 del bundle no coincide";
            string uniq = System.Diagnostics.Process.GetCurrentProcess().Id.ToString(), stage = Path.Combine(root, md5 + "." + uniq + ".tmp"), final = Path.Combine(root, md5), bundle = Path.Combine(root, md5 + "." + uniq + ".bundle"); // nombres por proceso: dos BB_PC.exe a la vez no se pisan el stage
            Directory.CreateDirectory(root); if (Directory.Exists(stage)) Directory.Delete(stage, true);
            File.WriteAllBytes(bundle, bytes);
            try { return RunWorker(root, converter, md5, bundle, stage, final, roots, replace); }
            finally { try { File.Delete(bundle); if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch (Exception) { } } // conversion fallida: sin restos .tmp
        }

        // Conversion de un bundle LOCAL del APK (Addressables): la clave del pack es el hash del nombre del bundle (no su md5); el bundle original no se borra y su toastmessage hermano aporta los MonoScript.
        // root/converter se pasan ya calculados: se llama desde un hilo (Application.*Path solo vale en el principal).
        public static string ConvertLocal(string bundlePath, string key, string[] roots, string root, string converter)
        {
            string uniq = System.Diagnostics.Process.GetCurrentProcess().Id.ToString();
            Directory.CreateDirectory(root); string stage = Path.Combine(root, key + "." + uniq + ".tmp"); if (Directory.Exists(stage)) Directory.Delete(stage, true);
            return RunWorker(root, converter, key, bundlePath, stage, Path.Combine(root, key), roots, true); // el llamador solo convierte si falta o esta viejo
        }

        private static string RunWorker(string root, string converter, string md5, string bundle, string stage, string final, string[] roots, bool replace)
        {
            string exe = Path.Combine(converter, "UiPackWorker.exe"); if (!File.Exists(exe)) return "falta UiPackWorker.exe";
            {
                var start = new ProcessStartInfo(exe, "\"" + bundle + "\" \"" + stage + "\" " + md5 + (roots != null ? " " + string.Join(" ", roots) : "")) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = converter, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var process = Process.Start(start))
                {
                    var err = process.StandardError.ReadToEndAsync(); process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(120000)) { try { process.Kill(); } catch (Exception) { } return "timeout del conversor"; }
                    if (process.ExitCode != 0 || !File.Exists(Path.Combine(stage, "pack.json"))) { string e = err.Result; return "conversor fallo (" + process.ExitCode + ") " + (e.Length > 300 ? e.Substring(0, 300) : e); }
                }
                if (!replace && File.Exists(Path.Combine(final, "pack.json"))) { Directory.Delete(stage, true); return null; } // otro proceso ya publico el pack: no se borra bajo sus pies
                Publish(stage, final); return null;
            }
        }

        public static string UiRoot() { return Path.Combine(Application.persistentDataPath, "BBPC.Content606", "ui-v1"); }
        public static string ConverterDir() { return Path.Combine(Application.streamingAssetsPath, "Recovered606", "UiConverter"); }
        public static void Forget(string md5) { packs.Remove(md5.ToLowerInvariant()); }

        public static RecoveredUiData Load(RemoteSongFile pack)
        {
            LastError = null;
            if (pack == null || !ValidMd5(pack.md5)) { LastError = "Pack sin md5 válido"; return null; }
            string key = pack.md5.ToLowerInvariant();
            if (packs.TryGetValue(key, out var cached)) return cached;
            var dir = FindDirectory(key);
            if (dir == null) { LastError = "Pack " + key + (ensureErrors.TryGetValue(key, out var why) ? ": " + why : " sin convertir (Tools/ui_pack_convert.py)"); return null; }
            try
            {
                long tk = RecoveredHitchDiag.Mark();
                var data = JsonUtility.FromJson<RecoveredUiData>(File.ReadAllText(Path.Combine(dir, "pack.json")));
                RecoveredHitchDiag.Cost("UiPack.Load json", tk);
                if (data == null || data.scenes == null || data.scenes.Length == 0 || data.sourceVersion != "6.0.6") { LastError = "pack.json inválido"; return null; }
                data.directory = dir; packs[key] = data; return data;
            }
            catch (Exception e) { LastError = "pack.json ilegible: " + e.Message; return null; }
        }

        // RawImage.m_Texture exportada por UiPackWorker (assets type Texture2D, resource "file:<md5>/Textures/x.png").
        public static Texture2D LoadTexture(UiAsset asset)
        {
            string relative = asset.resource.Substring(5); int slash = relative.IndexOf('/');
            if (slash <= 0) throw new InvalidDataException("Bad pack resource: " + asset.resource);
            string dir = FindDirectory(relative.Substring(0, slash)); if (dir == null) throw new FileNotFoundException("Pack missing: " + asset.resource);
            byte[] bytes = File.ReadAllBytes(RecoveredDynamicRoles.SafePath(dir, relative.Substring(slash + 1)));
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            if (!texture.LoadImage(bytes)) throw new InvalidDataException("Pack texture decode failed: " + asset.name);
            return texture;
        }
        // Bytes ya leidos y verificados (sha256) en un hilo por Prewarm; LoadSprite solo decodifica.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> prefetched = new System.Collections.Concurrent.ConcurrentDictionary<string, byte[]>();
        // Carga los sprites del pack sin congelar: IO + sha256 en hilo, decodificacion en el hilo principal con ~6 ms por frame.
        public static System.Collections.IEnumerator Prewarm(RecoveredUiData data)
        {
            if (data == null || data.assets == null) yield break;
            var todo = new List<UiAsset>();
            foreach (var a in data.assets) if (a.type == "Sprite" && !string.IsNullOrEmpty(a.resource) && a.resource.StartsWith("file:", StringComparison.Ordinal) && !sprites.ContainsKey(a.id + "|" + a.resource)) todo.Add(a);
            if (todo.Count == 0) yield break;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var dirs = new Dictionary<string, string>();
            foreach (var a in todo) { string rel0 = a.resource.Substring(5); int s0 = rel0.IndexOf('/'); if (s0 > 0) { string k0 = rel0.Substring(0, s0); if (!dirs.ContainsKey(k0)) dirs[k0] = FindDirectory(k0); } }
            var io = System.Threading.Tasks.Task.Run(() =>
            {
                foreach (var a in todo)
                {
                    try
                    {
                        string rel = a.resource.Substring(5); int sl = rel.IndexOf('/'); if (sl <= 0) continue;
                        string dir; if (!dirs.TryGetValue(rel.Substring(0, sl), out dir) || dir == null) continue;
                        byte[] b = File.ReadAllBytes(RecoveredDynamicRoles.SafePath(dir, rel.Substring(sl + 1)));
                        if (!string.IsNullOrEmpty(a.sha256) && RecoveredContentBytes.Hash(b) != a.sha256) continue;
                        prefetched[a.id + "|" + a.resource] = b;
                    }
                    catch (Exception) { }
                }
            });
            while (!io.IsCompleted) yield return null;
            long ioEnd = System.Diagnostics.Stopwatch.GetTimestamp(); long slice = ioEnd; double decodeMs = 0;
            foreach (var a in todo)
            {
                try { LoadSprite(a); } catch (Exception e) { UnityEngine.Debug.LogWarning("[BBPC.UiPack] prewarm " + a.name + ": " + e.Message); }
                if ((System.Diagnostics.Stopwatch.GetTimestamp() - slice) * 1000.0 / System.Diagnostics.Stopwatch.Frequency > 6) { yield return null; slice = System.Diagnostics.Stopwatch.GetTimestamp(); }
            }
            prefetched.Clear();
            UnityEngine.Debug.Log("[BBPC.UiPack] prewarm " + todo.Count + " sprites: io(hilo) " + ((ioEnd - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency).ToString("F0") + " ms, total " + ((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency).ToString("F0") + " ms");
        }
        public static Sprite LoadSprite(UiAsset asset)
        {
            // resource = "file:<md5>/Sprites/<name>.png"
            if (sprites.TryGetValue(asset.id + "|" + asset.resource, out var hit)) return hit;
            long tk = RecoveredHitchDiag.Mark();
            string relative = asset.resource.Substring(5);
            int slash = relative.IndexOf('/');
            if (slash <= 0) throw new InvalidDataException("Bad pack resource: " + asset.resource);
            string dir = FindDirectory(relative.Substring(0, slash));
            if (dir == null) throw new FileNotFoundException("Pack missing: " + asset.resource);
            string path = RecoveredDynamicRoles.SafePath(dir, relative.Substring(slash + 1));
            byte[] bytes;
            if (!prefetched.TryRemove(asset.id + "|" + asset.resource, out bytes))
            {
                bytes = File.ReadAllBytes(path);
                if (!string.IsNullOrEmpty(asset.sha256) && RecoveredContentBytes.Hash(bytes) != asset.sha256) throw new InvalidDataException("Pack sprite integrity failed: " + asset.name);
            }
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            if (!texture.LoadImage(bytes, true)) throw new InvalidDataException("Pack sprite undecodable: " + asset.name);
            var pivot = asset.pivot != null && asset.pivot.Length == 2 ? new Vector2(asset.pivot[0], asset.pivot[1]) : new Vector2(.5f, .5f);
            var b = asset.border != null && asset.border.Length == 4 ? new Vector4(asset.border[0], asset.border[1], asset.border[2], asset.border[3]) : Vector4.zero;
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), pivot, asset.ppu > 0 ? asset.ppu : 100f, 0, SpriteMeshType.FullRect, b);
            sprite.name = asset.name;
            sprites[asset.id + "|" + asset.resource] = sprite;
            RecoveredHitchDiag.Cost("UiPack.LoadSprite", tk);
            return sprite;
        }

        // Sprites de un campo de MonoBehaviour del prefab original (sin nombres a mano): objectName = nombre del GameObject (null = cualquiera), component = clase ("Pages...BuddyListCellDisplay" o ".X" sin namespace), field = campo ("bgSprites", dicts como "x.m_values.y"). Entradas null del original salen como null.
        public static Sprite[] FieldSprites(RecoveredUiData data, string objectName, string component, string field)
        {
            if (data == null || data.scenes == null) return null;
            foreach (var scene in data.scenes) foreach (var o in scene.objects)
            {
                if (o.mbSprites == null || (objectName != null && o.name != objectName)) continue;
                foreach (var m in o.mbSprites)
                {
                    if (m.field != field || !(m.component == component || m.component.EndsWith("." + component))) continue;
                    var r = new Sprite[m.ids.Length];
                    for (int i = 0; i < r.Length; i++) r[i] = string.IsNullOrEmpty(m.ids[i]) ? null : RecoveredUiBuilder.Asset<Sprite>(data, m.ids[i]);
                    return r;
                }
            }
            return null;
        }

        public static Sprite Find(RecoveredUiData data, string name)
        {
            foreach (var a in data.assets) if (a.type == "Sprite" && a.name == name) return RecoveredUiBuilder.Asset<Sprite>(data, a.id);
            return null;
        }
    }
}
