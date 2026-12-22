using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Grabacion PASIVA de las partidas de la temporada Legacy (season_theme 6): los WS entrantes de sala/match y las respuestas HTTP de la partida se guardan saneados en
    // persistentDataPath\server_replies\legacy_s<temporada>_<tipo>_<fecha>_<n>.json. No envia nada, solo escribe si el servidor dice theme 6 y se detiene al llegar a los topes (los primeros ejemplos bastan; nunca borra).
    // Saneado: auids -> a00000000000000001, 2... (el propio es el 1), tokens/ids de cliente/nombres -> "<redacted>". pk_phases_v2, npcs, win_animation y pk_bar quedan intactos.
    public sealed class RecoveredLegacyRecorder
    {
        private const int MaxPerType = 12, MaxTotal = 80, MaxChars = 4 * 1024 * 1024;
        private static readonly HashSet<int> Skipped = new HashSet<int> { 1, 910, 930, 1041 }; // acks, hora, latido y progreso de carga
        private static readonly Regex Secret = new Regex("(\"(?:[a-z_]*token|client_id|udid|ws_url|ws_id|player_id|screen_name|nick_?name|user_name|clan_name|guild_name|guild_id|avatar(?:_url)?|signature|email|user_id|uid|open_id|ip|from|to)\"\\s*:\\s*)(?:\"(?:[^\"\\\\]|\\\\.)*\"|\\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex Auid = new Regex("\\ba\\d{14,20}\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex AuidField = new Regex("(\"[a-z_]*auid\"\\s*:\\s*\")([^\"]+)\"", RegexOptions.Compiled | RegexOptions.CultureInvariant); // el rival de un 1210 llega con auid = su player_id (formato corto)
        private static int serial;

        private readonly string folder, prefix; private readonly Dictionary<string, string> auids = new Dictionary<string, string>(); private readonly Dictionary<string, int> perType = new Dictionary<string, int>(); private int total;
        private RecoveredLegacyRecorder(string folder, string prefix, string ownAuid) { this.folder = folder; this.prefix = prefix; if (!string.IsNullOrEmpty(ownAuid)) Alias(ownAuid); }

        public static bool IsLegacyMix(RecoveredFrontend fe) { return fe != null && fe.Services != null && RecoveredLegacyRules.IsLegacyMixSeason(fe.Services.SeasonRawJson); }

        // Hilo principal, una vez por conexion o partida. null = la temporada no es Legacy (los llamadores no hacen nada). sim: comprobacion del driver, con otro prefijo para no mezclarla con datos reales.
        public static RecoveredLegacyRecorder Begin(RecoveredServiceClient services, bool sim = false)
        {
            if (services == null || !RecoveredLegacyRules.IsLegacyMixSeason(services.SeasonRawJson)) return null;
            try
            {
                string dir = Path.Combine(Application.persistentDataPath, "server_replies"); Directory.CreateDirectory(dir);
                var r = new RecoveredLegacyRecorder(dir, (sim ? "legacysim_s" : "legacy_s") + (services.Season != null ? services.Season.season_id : 0) + "_", services.Identity != null ? services.Identity.Auid : null);
                foreach (var f in Directory.GetFiles(dir, r.prefix + "*.json"))
                {
                    var name = Path.GetFileNameWithoutExtension(f).Substring(r.prefix.Length); int cut = name.LastIndexOf('_'); if (cut > 0) cut = name.LastIndexOf('_', cut - 1); if (cut > 0) cut = name.LastIndexOf('_', cut - 1); // <tipo>_<yyyyMMdd>_<HHmmss>_<n>
                    if (cut > 0) { string t = name.Substring(0, cut); int c; r.perType.TryGetValue(t, out c); r.perType[t] = c + 1; r.total++; }
                }
                return r;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Legacy] grabacion no disponible: " + e.Message); return null; }
        }

        public void AddWs(int type, string json) { if (!Skipped.Contains(type)) Write("ws" + type, json); } // llamado desde el hilo de red: el juego no espera al disco
        public void AddHttp(string name, string json) { ThreadPool.QueueUserWorkItem(_ => Write(name, json)); }

        private void Write(string type, string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json) || json.Length > MaxChars) return;
                lock (perType)
                {
                    int c; perType.TryGetValue(type, out c); if (c >= MaxPerType || total >= MaxTotal) return; perType[type] = c + 1; total++;
                    string path = Path.Combine(folder, prefix + type + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Interlocked.Increment(ref serial) + ".json");
                    File.WriteAllText(path, Sanitize(json)); Debug.Log("[BBPC.Legacy] grabado " + Path.GetFileName(path));
                }
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Legacy] grabacion " + type + ": " + e.Message); }
        }

        private string Alias(string auid) { string a; if (!auids.TryGetValue(auid, out a)) auids[auid] = a = "a" + (auids.Count + 1).ToString("D17"); return a; }
        private string Sanitize(string json) { return Auid.Replace(AuidField.Replace(Secret.Replace(json, m => m.Groups[1].Value + (m.Value[m.Value.Length - 1] == '"' ? "\"<redacted>\"" : "0")), m => m.Groups[1].Value + Alias(m.Groups[2].Value) + "\""), m => m.Value.StartsWith("a000000", StringComparison.Ordinal) ? m.Value : Alias(m.Value)); }
    }
}
