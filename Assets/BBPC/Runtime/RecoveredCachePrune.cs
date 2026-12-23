using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Limpieza de cachés obsoletas (11-dic). Cada cambio del worker cambia files.json y por tanto la clave de packs-v2 (RecoveredDynamicRoles.PackKey);
    // los packs antiguos ya no se usan nunca. Una vez por sesión, en segundo plano:
    //  - packs-v2/<key>: se recalcula la clave con el job.json guardado (mismo item) y el files.json vigente; si no coincide con el nombre de la carpeta y
    //    la carpeta no es la que se está convirtiendo, se borra. Si job.json no se puede leer, no se toca.
    //  - entry-effects/<md5>-vN con N menor que la versión vigente (RecoveredEntryEffectPlayer, v4).
    // BBPC_PRUNE_DRYRUN=1: solo registra. Nada fuera de esas dos carpetas.
    public static class RecoveredCachePrune
    {
        static bool started;
        public const int EntryEffectVersion = 4;
        public static void Start(string converter, string currentKey)
        {
            if (started) return; started = true;
            string root = RecoveredStorage.Root; bool dry = Environment.GetEnvironmentVariable("BBPC_PRUNE_DRYRUN") == "1";
            Task.Run(() =>
            {
                try
                {
                    var th = System.Threading.Thread.CurrentThread; th.Priority = System.Threading.ThreadPriority.Lowest;
                    var sw = Stopwatch.StartNew(); long bytes = 0; int n = 0, kept = 0, unknown = 0;
                    string filesHash = RecoveredContentBytes.Hash(File.ReadAllBytes(Path.Combine(converter, "files.json")));
                    string packs = Path.Combine(root, "BBPC.Content606", "packs-v2");
                    if (Directory.Exists(packs))
                    {
                        // Packs con sello files.hash: se borran solo si su hash != files.json vigente. Packs antiguos sin sello: se recalcula la clave desde job.json,
                        // pero solo si la clave recalculada del pack actual reproduce su propio nombre (si no, la ida y vuelta del JSON no es fiable y no se toca ninguno).
                        int legacyOk = -1;
                        foreach (var d in Directory.GetDirectories(packs))
                        {
                            string name = Path.GetFileName(d);
                            if (name == currentKey || name.EndsWith(".tmp")) { kept++; continue; }
                            string sp = Path.Combine(d, "files.hash");
                            if (File.Exists(sp))
                            {
                                string h = null; try { h = File.ReadAllText(sp); } catch (Exception) { }
                                if (h == null) { unknown++; continue; }
                                if (h == filesHash) { kept++; continue; }
                                bytes += Delete(d, dry); n++; continue;
                            }
                            if (legacyOk < 0) legacyOk = Recompute(Path.Combine(packs, currentKey), filesHash) == currentKey ? 1 : 0;
                            if (legacyOk == 0) { unknown++; continue; }
                            string expect = Recompute(d, filesHash);
                            if (expect == null) { unknown++; continue; }
                            if (expect == name) { kept++; continue; }
                            bytes += Delete(d, dry); n++;
                        }
                        if (legacyOk == 0) UnityEngine.Debug.Log("[BBPC.Prune] packs sin sello: la clave recalculada del pack actual no reproduce su nombre; no se tocan");
                    }
                    string ee = Path.Combine(root, "BBPC.Content606", "entry-effects"); var rx = new Regex("^[0-9a-f]{32}-v(\\d+)$");
                    if (Directory.Exists(ee))
                        foreach (var d in Directory.GetDirectories(ee))
                        { var m = rx.Match(Path.GetFileName(d)); if (m.Success && int.Parse(m.Groups[1].Value) < EntryEffectVersion) { bytes += Delete(d, dry); n++; } }
                    UnityEngine.Debug.Log("[BBPC.Prune] " + (dry ? "(dry) " : "") + "borradas " + n + " carpetas obsoletas, " + (bytes >> 20) + " MB; vigentes " + kept + ", sin job.json legible " + unknown + "; " + sw.ElapsedMilliseconds + " ms");
                }
                catch (Exception e) { UnityEngine.Debug.Log("[BBPC.Prune] error " + e.Message); }
            });
        }
        // Poco espacio en disco (LoadingPresenter al cargar una cancion -> SimpleAssetBundleManager.TryClean y NMNH.Game.CacheManager.TryClean 0x2C9698C).
        // Valores por defecto de AssetCacheConfig: il_clean_space=true, il_clean_file_count=false, il_clean_csmb=300 (MB), il_clean_asset_min=8. Con ellos solo actua si
        // libre < 300 MB y conserva los 8 bundles (y 8*2 canciones) con acceso mas reciente. DIFERENCIAS: las claves il_clean_* del servidor no se leen; el port guarda todos los
        // bundles en transport/ (nombre = md5 del contenido, no de la URL) y tiene packs-v2 (conversion, sin equivalente original): se conservan tambien los 8 mas recientes.
        // El acceso se toma como max(acceso, escritura): Windows puede no actualizar la fecha de acceso. BBPC_FORCE_FREE_MB fuerza el espacio libre; BBPC_PRUNE_DRYRUN=1 solo registra.
        public const int LowSpaceMb = 300, KeepAssets = 8;
        static int lowRunning;
        static readonly Regex Md5Name = new Regex("^[0-9a-f]{32}(\\.mp3)?$");
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool GetDiskFreeSpaceEx(string dir, out ulong available, out ulong total, out ulong free);
        // exclude: md5 que la carga en curso va a usar (no se borran aunque sean antiguos).
        public static void CleanLowSpace(string root, params string[] exclude)
        {
            if (System.Threading.Interlocked.Exchange(ref lowRunning, 1) == 1) return;
            try
            {
                string content = Path.Combine(root, "BBPC.Content606"); if (!Directory.Exists(content)) return;
                long mb; string force = Environment.GetEnvironmentVariable("BBPC_FORCE_FREE_MB");
                if (!long.TryParse(force, out mb)) { ulong a, t, f; if (!GetDiskFreeSpaceEx(content, out a, out t, out f)) return; mb = (long)(a >> 20); }
                if (mb >= LowSpaceMb) return;
                bool dry = Environment.GetEnvironmentVariable("BBPC_PRUNE_DRYRUN") == "1"; int n = 0; long bytes = 0;
                n += Oldest(new DirectoryInfo(Path.Combine(content, "transport")), false, KeepAssets, exclude, dry, ref bytes);
                n += Oldest(new DirectoryInfo(content), false, KeepAssets * 2, exclude, dry, ref bytes);
                n += Oldest(new DirectoryInfo(Path.Combine(content, "packs-v2")), true, KeepAssets, exclude, dry, ref bytes);
                UnityEngine.Debug.Log("[BBPC.Prune] " + (dry ? "(dry) " : "") + "poco espacio (" + mb + " MB < " + LowSpaceMb + "): borrados " + n + " elementos antiguos, " + (bytes >> 20) + " MB");
            }
            catch (Exception e) { UnityEngine.Debug.Log("[BBPC.Prune] poco espacio: error " + e.Message); }
            finally { System.Threading.Interlocked.Exchange(ref lowRunning, 0); }
        }
        static int Oldest(DirectoryInfo dir, bool folders, int keep, string[] exclude, bool dry, ref long bytes)
        {
            if (!dir.Exists) return 0;
            var list = new System.Collections.Generic.List<FileSystemInfo>();
            foreach (var i in folders ? (FileSystemInfo[])dir.GetDirectories() : dir.GetFiles()) if (Md5Name.IsMatch(i.Name)) list.Add(i);
            list.Sort((x, y) => Used(y).CompareTo(Used(x)));
            int n = 0;
            for (int i = keep; i < list.Count; i++)
            {
                string id = Path.GetFileNameWithoutExtension(list[i].Name);
                if (exclude != null && Array.Exists(exclude, e => e != null && string.Equals(e, id, StringComparison.OrdinalIgnoreCase))) continue;
                if (folders) bytes += Delete(list[i].FullName, dry);
                else { long len = ((FileInfo)list[i]).Length; if (!dry) try { File.Delete(list[i].FullName); } catch (Exception) { continue; } bytes += len; }
                n++;
            }
            return n;
        }
        static DateTime Used(FileSystemInfo i) => i.LastAccessTimeUtc > i.LastWriteTimeUtc ? i.LastAccessTimeUtc : i.LastWriteTimeUtc;
        static string Recompute(string dir, string filesHash)
        {
            try
            {
                string jp = Path.Combine(dir, "job.json"); if (!File.Exists(jp)) return null;
                var job = SongCatalog.Read<RecoveredDynamicRoles.Job>(File.ReadAllText(jp));
                return job?.item?.stage?.game_config?.asset != null ? RecoveredDynamicRoles.PackKey(job.item, filesHash) : null;
            }
            catch (Exception) { return null; }
        }
        static long Delete(string dir, bool dry)
        {
            long b = 0;
            try { foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)) b += f.Length; } catch (Exception) { }
            if (!dry) try { Directory.Delete(dir, true); } catch (Exception) { }
            return b;
        }
    }
}
