using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Matchmaking 1v1 del BattleButton de VS (VSNormalPanel.<Start>b__14_1: Tracker battle_mode/home/click_battle -> OnlineGameHelper.CreateOnlineGameImpl(GameStartInfo.Versus.Match) -> Create1v1MatchGame
    // -> VSGameManager.SetStartMatchInfo + ChangeAppLocation(4) + SceneHelper.ShowVSLoadingRoom). Flujo real (Logs_frida_v3 LOG_NET_uddp.txt:460-520):
    //   GET battle/match/v2?season_id&stoken= -> {type,ws_url,udp_hosts,udp_timeout,sync_timeout,udp_servers[]} -> WS ws_url (PING UDP + OUT 920 + 930) -> IN 1210 TransferToSimulation (rival = registro grabado)
    //   -> WS cerrado por el servidor -> POST battle/match/action {client_id,type:1,action_type:2,match_id} -> {} -> GET battle/process/resource/v2?season_id&process_ids=<match_id> -> carga + partida
    //   -> POST battle/report + battle/process/report (NO portados: process/report va cifrado/comprimido; la partida muestra el resultado local).
    // IN 1040/1042 (rival humano): secuencia de Ghidra (UpdateTransferBySimulationState 0x26D6D50, _TryTransferBySimulation_d__205 0x26E3214); sin log real de un 1040 de match. NO portado: pantalla de "matching" del VSLoading original (escena aparte) y el boton de cancelar.
    // Dev Build: requiere BBPC_VS_REAL=1 para tocar el servidor (la accion es real); `vsmatch sim` del driver reproduce lo grabado sin red.
    public sealed class RecoveredVsMatch : MonoBehaviour
    {
        public const string RouteMatch = "/beatmusic/battle/match/v2", RouteAction = "/beatmusic/battle/match/action";
        public static bool IsAllowed(string route) { return route == RouteAction || route == "/beatmusic/battle/report" || route == "/beatmusic/battle/process/report"; }
        public static RecoveredVsMatch Current; public static bool SimMode; public static string SimKey = "1"; // ws_1210_<k>.json + process_resource_v2_<k>.json
        public static void SaveReport(string name, string text) { Save(name, text); }
        public static byte[] Gzip(string text) { using (var ms = new MemoryStream()) { using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Compress)) { var b = System.Text.Encoding.UTF8.GetBytes(text); gz.Write(b, 0, b.Length); } return ms.ToArray(); } }
        // Sin [Serializable]: DataContractJsonSerializer exigiria todos los campos y una respuesta sin err_code/message/udp_timeout salia "ilegible" (match real de 22-dic).
        public class MatchData { public int type, udp_timeout, sync_timeout; public string ws_url, match_id; public RecoveredBattleUdpServer[] udp_servers; }
        public class MatchEnv { public int status, err_code; public string message; public MatchData data; }

        // Objeto "data" de la respuesta, tal cual (los DTO del 1210 leen el mismo VSMatchInfoModel).
        private static string DataOf(string json)
        {
            int i = json.IndexOf("\"data\"", StringComparison.Ordinal); i = i < 0 ? -1 : json.IndexOf('{', i); if (i < 0) return "null"; int depth = 0; bool text = false;
            for (int j = i; j < json.Length; j++) { char c = json[j]; if (text) { if (c == '\\') j++; else if (c == '"') text = false; } else if (c == '"') text = true; else if (c == '{') depth++; else if (c == '}' && --depth == 0) return json.Substring(i, j - i + 1); }
            return "null";
        }

        private RecoveredFrontend fe; private RecoveredRoomSocket sock; private string got1210, got1040; private bool done;

        public static void Open(RecoveredFrontend frontend, string simDir = null)
        {
            if (Current != null) return;
            if (simDir == null && Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_VS_REAL") != "1") { Debug.Log("[BBPC.VsMatch] Dev Build sin BBPC_VS_REAL=1: no se toca el servidor"); return; }
            var go = new GameObject("BBPC.VsMatch"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredVsMatch>(); c.fe = frontend; Current = c; c.StartCoroutine(c.Flow(simDir));
        }
        // VSLoadingPresenter.CancelMatch -> SendCancelMatchActionRequest (Ghidra): POST match/action {client_id, type, action_type, match_id}; VSMatchState MatchStart(0)/WSMatchTransfer(2) -> action_type 1 (Cancel);
        // Matched_Old/WSMatched_Non_RealTime/WillEnterVSPanel/EnterVSPanel (1,4,5,6) -> 3 (InvalidEnd); 3 y 7 no envian. Aqui: antes del 1210 = 0/2 (Cancel), despues = InvalidEnd. La pantalla de matching (boton Cancel) NO esta portada: se llama desde el driver (`vscancel`).
        public static void Cancel() { if (Current != null) Current.CancelNow(); }
        private void CancelNow()
        {
            if (done) return; string mid = null; if (got1210 != null) { try { mid = SongCatalog.Read<RecoveredVs1210Msg>(got1210).payload.event_detail.match.match_id; } catch { } }
            int at = got1210 == null ? 1 : 3;
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"type\":1,\"action_type\":" + at + ",\"match_id\":" + (mid == null ? "null" : "\"" + mid + "\"") + "}";
            if (SimMode || (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_VS_REAL") != "1")) { Debug.Log("[BBPC.VsMatch] Cancel DRY-RUN body=" + body); Destroy(gameObject); return; }
            StartCoroutine(PostCancel(body));
        }
        private IEnumerator PostCancel(string body) { string r = null; yield return fe.Services.PostVsMatch(RouteAction, body, v => r = v); Destroy(gameObject); }
        private void OnDestroy() { if (Current == this) Current = null; if (sock != null) { try { sock.Close(); } catch { } } }
        private void Fail(string message) { Debug.LogWarning("[BBPC.VsMatch] fallo: " + message); if (RecoveredVsMatching.Current != null) RecoveredVsMatching.Current.Dispose(); Destroy(gameObject); }
        internal static void Save(string name, string text) { try { var d = Path.Combine(Application.persistentDataPath, "server_replies"); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, name), text); } catch { } }

        // AppConfigManager.VSMatchTimeoutDuration 0x2CA88DC: config "vs_match_duration" en segundos (180 en todas las respuestas grabadas).
        private static float MatchTimeout(RecoveredServiceClient s)
        {
            object v; try { if (s.Configuration != null && s.Configuration.Values.TryGetValue("vs_match_duration", out v) && v != null) { float f = Convert.ToSingle(v, System.Globalization.CultureInfo.InvariantCulture); if (f > 0) return f; } } catch (Exception) { }
            return 180f;
        }
        private IEnumerator Flow(string simDir)
        {
            var s = fe.Services; string json1210 = null, procJson = null;
            Debug.Log("[BBPC.VsMatch] Tracker battle_mode/home/click_battle");
            RecoveredVsMatching.Show(fe, () => { if (!done) CancelNow(); });
            SimMode = simDir != null;
            if (simDir != null)
            {
                string k = SimKey; try { json1210 = File.ReadAllText(Path.Combine(simDir, "ws_1210_" + k + ".json")); procJson = File.ReadAllText(Path.Combine(simDir, "process_resource_v2_" + k + ".json")); } catch (Exception e) { Fail(e.Message); yield break; }
                Debug.Log("[BBPC.VsMatch] SIM: 1210 y process/resource/v2 grabados (sin red)"); { var lr = RecoveredLegacyRecorder.Begin(s, true); if (lr != null) { lr.AddWs(1210, json1210); lr.AddHttp("process_resource", procJson); } } yield return new WaitForSecondsRealtime(9f); // solo sim: tiempo para ver la pantalla de matching
            }
            else
            {
                string resp = null; var q = new System.Collections.Generic.Dictionary<string, string> { { "season_id", (s.Season != null ? s.Season.season_id : 0).ToString() }, { "stoken", "" } };
                string again = Debug.isDebugBuild ? Environment.GetEnvironmentVariable("BBPC_VS_RESUME") : null; // prueba: seguir un emparejamiento type 0 ya concedido en vez de pedir otro
                if (!string.IsNullOrEmpty(again)) resp = File.ReadAllText(again); else yield return s.FetchObserved(RecoveredReadContracts.VsMatchV2, v => resp = v, q);
                if (resp == null) { RecoveredTipsDialog.ShowServerError(fe, fe.Navigation.Pages[MainPage.Versus].Root.transform, null); Fail("match/v2 sin respuesta"); yield break; }
                Save("match_v2.json", resp); MatchEnv env = null; try { env = SongCatalog.Read<MatchEnv>(resp); } catch (Exception e) { Debug.LogWarning("[BBPC.VsMatch] match/v2 ilegible: " + e.Message); }
                { var lm = RecoveredLegacyRecorder.Begin(s); if (lm != null) lm.AddHttp("match_v2", resp); }
                // VSMatchType (dump 6.1): Simulation 0 / Online 1. DealMatchInfo (0x2A117A4): type 1 -> TryTransferToOnline (WS); type 0 -> el rival (ficticio en rangos bajos) ya viene en data y se carga su registro por match_id, igual que tras un 1210.
                if (env != null && env.data != null && env.data.type == 0 && !string.IsNullOrEmpty(env.data.match_id)) got1210 = "{\"type\":1210,\"payload\":{\"event_detail\":{\"match\":" + DataOf(resp) + "}}}";
                else {
                if (env == null || env.data == null || string.IsNullOrEmpty(env.data.ws_url)) { Fail("match/v2 sin ws_url"); yield break; }
                RecoveredWebSocket.SetLocation(4, 1); // Create1v1MatchGame: ChangeAppLocation(4)
                var us = env.data.udp_servers != null && env.data.udp_servers.Length > 0 ? env.data.udp_servers[0] : null;
                string pid = fe.Account != null && fe.Account.ServerProfile != null && fe.Account.ServerProfile.user != null ? fe.Account.ServerProfile.user.player_id : null;
                sock = RecoveredRoomSocket.OpenMatch(s, env.data.ws_url, us != null ? (!string.IsNullOrEmpty(us.ip) ? us.ip : us.host) : null, us != null ? us.port : 0, pid);
                if (sock == null) { Fail("WS de match no abierto"); yield break; }
                sock.Received += m => { int t = (int)RecoveredWebSocket.LongFieldPublic(m, "type"); if (t == 1210) got1210 = m; else if (t == 1040) got1040 = m; };
                float t0 = Time.realtimeSinceStartup;
                while (got1210 == null && got1040 == null && Time.realtimeSinceStartup - t0 < MatchTimeout(s) && sock != null && !(sock.ClosedByRemote)) yield return null;
                if (got1210 == null && got1040 != null)
                {
                    Debug.Log("[BBPC.VsMatch] IN 1040: rival humano -> revelacion y carga en la misma escena VSLoading");
                    var rb = RecoveredRoomBattle.StartMatch1040(fe, sock, got1040); if (rb == null) { Fail("1040 de match incompleto"); yield break; }
                    done = true; sock.Received += m => { if (rb != null) rb.OnWs((int)RecoveredWebSocket.LongFieldPublic(m, "type"), m); };
                    while (rb != null) yield return null;
                    Destroy(gameObject); yield break;
                }
                }
                if (got1210 == null) { Fail("sin 1210 (timeout/cierre)"); yield break; }
                json1210 = got1210; Save("ws_1210.json", json1210);
                var mm = SongCatalog.Read<RecoveredVs1210Msg>(json1210).payload.event_detail.match;
                string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"type\":1,\"action_type\":2,\"match_id\":\"" + mm.match_id + "\"}";
                string act = null; yield return s.PostVsMatch(RouteAction, body, v => act = v); Save("match_action.json", act ?? "null");
                if (act == null) { Fail("match/action rechazado"); yield break; }
                var q2 = new System.Collections.Generic.Dictionary<string, string> { { "season_id", (s.Season != null ? s.Season.season_id : 0).ToString() }, { "process_ids", mm.match_id } };
                yield return s.FetchObserved(RecoveredReadContracts.VsProcessResourceV2, v => procJson = v, q2);
                if (procJson == null) { Fail("process/resource/v2 sin respuesta"); yield break; }
                Save("process_resource_v2.json", procJson); { var lr = RecoveredLegacyRecorder.Begin(s); if (lr != null) lr.AddHttp("process_resource", procJson); }
            }
            var b = RecoveredRoomBattle.StartLoadingFrom1210(fe, json1210, procJson); // la revelacion del rival continua en la misma pantalla (RecoveredVsMatching.Reveal, llamada desde RoomBattle.BeginLoading); se cierra al entrar a la partida (vsLoad.Dispose)
            if (b == null) { Fail("no se pudo iniciar la partida"); yield break; }
            done = true; Debug.Log("[BBPC.VsMatch] partida iniciada");
            while (b != null) yield return null; // RoomBattle se destruye al salir de los resultados: sin esto Current seguia ocupado y el BattleButton no abria otra partida
            Destroy(gameObject);
        }
    }
}
