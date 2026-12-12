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
