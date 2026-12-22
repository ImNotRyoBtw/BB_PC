using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Resolucion de claves Addressables del original (prefab por clave/nombre -> bundle + dependencias -> pack convertido).
    // Hallazgo (Ghidra + settings.json del APK + LogReal606): el original NO tiene catalogo remoto ni CDN de Addressables. settings.json solo declara
    // el catalogo local assets/aa/catalog.json (Addressables 1.22.3, sin hash/url remotos) y el log real solo muestra AssetBundle.LoadFromFileAsync de
    // jar:...base.apk!/assets/aa/Android/*.bundle. Los bundles por URL+md5 (cover_res_pack...) son otra via (SimpleAssetBundleManager -> RecoveredUiPacks.Ensure).
    // Por eso: indice local (StreamingAssets/Recovered606/Addressables/index.json, generado por Tools/uipack/aa_index.py) -> bundle del APK
    // (extraido bajo demanda del .apk/.xapk) -> UiPackWorker (roots = todos los prefabs del bundle) -> pack en ui-v1 con clave = hash del nombre del bundle.
    // Orden de busqueda del bundle: ui-v1 ya convertido; <persistent>/BBPC.Content606/aa-v1/<bundle>; env BBPC_AA_DIR; APK (env BBPC_APK, o aa-v1/*.apk|*.xapk).
    public static class RecoveredAddressables
    {
        [Serializable] public class AaEntry { public string key, name, bundle, hash; public string[] deps; }
        [Serializable] private class AaIndex { public string version; public AaEntry[] assets; }

        private static AaEntry[] entries;
        private static readonly HashSet<string> inFlight = new HashSet<string>();
        static readonly HashSet<string> regenFailed = new HashSet<string>();
        public static string LastError { get; private set; }

        private static string CacheDir { get { return Path.Combine(Application.persistentDataPath, "BBPC.Content606", "aa-v1"); } }

        private static AaEntry[] Entries()
        {
            if (entries != null) return entries;
            try { entries = JsonUtility.FromJson<AaIndex>(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Recovered606", "Addressables", "index.json"))).assets; }
            catch (Exception e) { LastError = "indice Addressables ilegible: " + e.Message; entries = new AaEntry[0]; }
            return entries;
        }

        // key = ruta completa ("Assets/Prefabs/.../X.prefab") o nombre ("X"); solo prefabs.
        public static AaEntry Resolve(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (var e in Entries()) if (e.key.EndsWith(".prefab", StringComparison.Ordinal) && (string.Equals(e.key, key, StringComparison.OrdinalIgnoreCase) || string.Equals(e.name, key, StringComparison.OrdinalIgnoreCase))) return e;
            return null;
        }

        private static string[] RootsOf(AaEntry e)
        {
            var r = new List<string>();
            foreach (var x in Entries()) if (x.hash == e.hash && x.key.EndsWith(".prefab", StringComparison.Ordinal) && !r.Contains(x.name)) r.Add(x.name);
            return r.ToArray();
        }

        private static string FindSource(string bundleFile, string cacheDir, string streamDir)
        {
            string p = Path.Combine(cacheDir, bundleFile); if (File.Exists(p)) return p;
            p = Path.Combine(streamDir, bundleFile); if (File.Exists(p)) return p;
            string env = Environment.GetEnvironmentVariable("BBPC_AA_DIR"); if (!string.IsNullOrEmpty(env)) { p = Path.Combine(env, bundleFile); if (File.Exists(p)) return p; }
            var apks = new List<string>(); string ea = Environment.GetEnvironmentVariable("BBPC_APK"); if (!string.IsNullOrEmpty(ea)) apks.Add(ea);
            try { if (Directory.Exists(cacheDir)) { apks.AddRange(Directory.GetFiles(cacheDir, "*.apk")); apks.AddRange(Directory.GetFiles(cacheDir, "*.xapk")); } } catch (Exception) { }
            foreach (var apk in apks)
            {
                try
                {
                    if (!File.Exists(apk)) continue;
                    Directory.CreateDirectory(cacheDir);
                    using (var outer = ZipFile.OpenRead(apk))
                    {
                        var ze = outer.GetEntry("assets/aa/Android/" + bundleFile);
                        if (ze == null) { foreach (var inner in outer.Entries) if (inner.Name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) && !inner.Name.StartsWith("config.", StringComparison.OrdinalIgnoreCase)) { string tmp = Path.Combine(cacheDir, "base.apk"); if (!File.Exists(tmp)) inner.ExtractToFile(tmp, true); using (var a2 = ZipFile.OpenRead(tmp)) { var z2 = a2.GetEntry("assets/aa/Android/" + bundleFile); if (z2 != null) { z2.ExtractToFile(Path.Combine(cacheDir, bundleFile), true); return Path.Combine(cacheDir, bundleFile); } } } continue; }
                        ze.ExtractToFile(Path.Combine(cacheDir, bundleFile), true); return Path.Combine(cacheDir, bundleFile);
                    }
                }
                catch (Exception ex) { Debug.LogWarning("[BBPC.Addressables] " + apk + ": " + ex.Message); }
            }
            return null;
        }

        // Garantiza el pack convertido del bundle que contiene 'key'. done(pack, scene) con scene = prefab de la clave (null + LastError si falla).
        public static IEnumerator Ensure(string key, Action<RecoveredUiData, UiScene> done)
        {
            LastError = null; RecoveredUiData pack = null; UiScene scene = null;
            var e = Resolve(key);
            if (e == null) LastError = "clave Addressables '" + key + "' no esta en el catalogo local 6.0.6 (no es un prefab Addressable: escena de data.unity3d, ScriptableObject o asset por URL+md5)";
            else
            {
                // Pack ya convertido (p.ej. por reconvert_all solo con parte de las raices): si no trae el prefab, se reconvierte entero en ui-v1.
                bool need = RecoveredUiPacks.FindDirectory(e.hash) == null;
                if (!need) { var have = RecoveredUiPacks.Load(new RemoteSongFile { md5 = e.hash }); if (have == null || Array.Find(have.scenes, s => s.name == e.name) == null) { need = true; RecoveredUiPacks.Forget(e.hash); } } // el viejo no se borra: ConvertLocal lo sustituye solo si convierte bien
                bool regen = !need && RecoveredUiPacks.Stale(RecoveredUiPacks.FindDirectory(e.hash)) && !regenFailed.Contains(e.hash); need |= regen;
                if (need)
                {
                    while (inFlight.Contains(e.hash)) yield return null;
                    inFlight.Add(e.hash);
                    string failure = null; string cacheDir = CacheDir, streamDir = Path.Combine(Application.streamingAssetsPath, "Recovered606", "Addressables", "Android"), uiRoot = RecoveredUiPacks.UiRoot(), conv = RecoveredUiPacks.ConverterDir();
                    var roots = RootsOf(e);
                    var task = Task.Run(() =>
                    {
                        string src = FindSource(e.bundle, cacheDir, streamDir); if (src == null) return "bundle " + e.bundle + " no encontrado (StreamingAssets/Recovered606/Addressables/Android, BBPC_AA_DIR, BBPC_APK o aa-v1/*.apk)";
                        foreach (var d in e.deps) if (d.StartsWith("toastmessage_", StringComparison.Ordinal)) { string ds = FindSource(d, cacheDir, streamDir); if (ds == null) return "dependencia " + d + " no encontrada"; if (Path.GetDirectoryName(ds) != Path.GetDirectoryName(src)) File.Copy(ds, Path.Combine(Path.GetDirectoryName(src), d), true); }
                        string r1 = RecoveredUiPacks.ConvertLocal(src, e.hash, roots, uiRoot, conv);
                        if (r1 != null && roots.Length > 1) { Debug.LogWarning("[BBPC.Addressables] " + e.bundle + " con todas las raices: " + r1 + "; reintento solo con " + e.name); r1 = RecoveredUiPacks.ConvertLocal(src, e.hash, new[] { e.name }, uiRoot, conv); } // un prefab del bundle que tumba el worker (p.ej. BattleBFTeamEditDialog) no bloquea al resto
                        return r1;
                    });
                    while (!task.IsCompleted) yield return null;
                    failure = task.IsFaulted ? task.Exception.GetBaseException().Message : task.Result;
                    inFlight.Remove(e.hash);
                    Debug.Log("[BBPC.Addressables] " + e.name + " (" + e.bundle + ") " + (failure ?? "convertido"));
                    if (failure == null) RecoveredUiPacks.Forget(e.hash);
                    else if (regen) { regenFailed.Add(e.hash); Debug.LogWarning("[BBPC.Addressables] " + e.name + ": se conserva el pack anterior"); }
                    else LastError = failure;
                }
                if (LastError == null)
                {
                    pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = e.hash });
                    if (pack == null) LastError = RecoveredUiPacks.LastError;
                    else { scene = Array.Find(pack.scenes, s => s.name == e.name); if (scene == null) LastError = "el pack " + e.hash + " no contiene el prefab " + e.name; }
                }
            }
            if (LastError != null) Debug.LogWarning("[BBPC.Addressables] " + key + ": " + LastError);
            else Debug.Log("[BBPC.Addressables] " + key + " -> pack " + e.hash + " escena " + scene.name);
            done(pack, scene);
        }
    }
}
