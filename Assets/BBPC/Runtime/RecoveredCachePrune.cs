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
                        foreach (var d in Directory.GetDirectories(packs))
                        {
                            string name = Path.GetFileName(d);
                            if (name == currentKey || name.EndsWith(".tmp")) { kept++; continue; }
                            string jp = Path.Combine(d, "job.json"); string expect = null;
                            try { if (File.Exists(jp)) { var job = SongCatalog.Read<RecoveredDynamicRoles.Job>(File.ReadAllText(jp)); if (job?.item?.stage?.game_config?.asset != null) expect = RecoveredDynamicRoles.PackKey(job.item, filesHash); } } catch (Exception) { }
                            if (expect == null) { unknown++; continue; }
                            if (expect == name) { kept++; continue; }
                            bytes += Delete(d, dry); n++;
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
        static long Delete(string dir, bool dry)
        {
            long b = 0;
            try { foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)) b += f.Length; } catch (Exception) { }
            if (!dry) try { Directory.Delete(dir, true); } catch (Exception) { }
            return b;
        }
    }
}
