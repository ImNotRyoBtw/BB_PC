using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Original SettingsDialog.<>c.<Awake>b__1_0 (0x29038BC) y SetPanelDialog.OnCleanCacheClicked (0x2902D08):
    // LoadingDialog + hilo: File.Delete de TODOS los ficheros (recursivo) de Application.persistentDataPath.
    // Sin confirmacion/texto/reinicio en el original. Port: mismo barrido pero solo sobre cachés regenerables;
    // se conservan BBPC.Audit, BBPC.Logs, Player*.log y nnwc_stages* (catálogo). PlayerPrefs (registro) no se toca.
    public static class RecoveredClearCache
    {
        static readonly string[] Dirs = { "BBPC.Content606", "BBPC.Covers606", "LocalReports" };
        static readonly Regex ReadCache = new Regex("^[0-9a-f]{64}(-tag)?\\.json(\\.tmp)?$");
        public static bool DryRun => Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_CLEARCACHE_DRYRUN") == "1";

        // Hilo de fondo: root se lee antes en el hilo principal.
        public static void Run(string root, bool dry, out long files, out long bytes)
        {
            files = 0; bytes = 0;
            var list = new List<string>();
            foreach (var d in Dirs) { var p = Path.Combine(root, d); if (Directory.Exists(p)) list.Add(p); }
            long f = 0, b = 0;
            foreach (var d in list)
                try { foreach (var file in Directory.EnumerateFiles(d, "*.*", SearchOption.AllDirectories)) Del(file, dry, ref f, ref b); } catch (Exception e) { Debug.Log("[BBPC.ClearCache] " + d + ": " + e.Message); }
            try { foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.TopDirectoryOnly)) if (ReadCache.IsMatch(Path.GetFileName(file))) Del(file, dry, ref f, ref b); } catch (Exception e) { Debug.Log("[BBPC.ClearCache] raiz: " + e.Message); }
            if (!dry)
                foreach (var d in list)
                    try { var sub = new List<string>(Directory.EnumerateDirectories(d, "*", SearchOption.AllDirectories)); sub.Sort((x, y) => y.Length.CompareTo(x.Length)); foreach (var s in sub) try { Directory.Delete(s); } catch { } } catch { }
            files = f; bytes = b;
        }

        static void Del(string file, bool dry, ref long f, ref long b)
        {
            try
            {
                long len = new FileInfo(file).Length;
                if (!dry) File.Delete(file);
                f++; b += len;
            }
            catch (Exception) { /* en uso: se conserva */ }
        }

        public static string Mb(long bytes) => bytes >= (1L << 30) ? (bytes / (double)(1L << 30)).ToString("0.0") + " GB" : (bytes / (double)(1L << 20)).ToString("0") + " MB";
    }
}
