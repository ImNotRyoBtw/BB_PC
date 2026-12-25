using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Matchmaking 1v1 del BattleButton de VS (VSNormalPanel.<Start>b__14_1: Tracker battle_mode/home/click_battle -> OnlineGameHelper.CreateOnlineGameImpl(GameStartInfo.Versus.Match) -> Create1v1MatchGame
    // -> VSGameManager.SetStartMatchInfo + ChangeAppLocation(4) + SceneHelper.ShowVSLoadingRoom). Flujo real (Logs_frida_v3 LOG_NET_uddp.txt:460-520):
    //   GET battle/match/v2?season_id&stoken= -> {type,ws_url,udp_hosts,udp_timeout,sync_timeout,udp_servers[]} -> WS ws_url (PING UDP + OUT 920 + 930) -> IN 1210 TransferToSimulation (rival = registro grabado)
    //   -> el cliente cierra el WS -> (delay) POST battle/match/action {client_id,type:1,action_type:2,match_id} -> {} -> GET battle/process/resource/v2?season_id&process_ids=<match_id> -> carga + partida
    //   -> POST battle/report + battle/process/report (NO portados: process/report va cifrado/comprimido; la partida muestra el resultado local).
    // IN 1040/1042 (rival humano): secuencia de Ghidra (UpdateTransferBySimulationState 0x26D6D50, _TryTransferBySimulation_d__205 0x26E3214); sin log real de un 1040 de match.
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
        // Matched_Old/WSMatched_Non_RealTime/WillEnterVSPanel/EnterVSPanel (1,4,5,6) -> 3 (InvalidEnd); 3 y 7 no envian. Aqui: antes del 1210 = 0/2 (Cancel), despues = InvalidEnd. Boton: RecoveredVsMatching; driver: `vscancel`.
        public static void Cancel() { if (Current != null) Current.CancelNow(); }
        // Clic en Cancelar: CancellationTokenSource.Cancel (para la espera en curso) -> POST action -> BackToTab -> cierre del WS. Un 1210 que llegue despues se ignora (el Flow ya no existe y el WS esta cerrado).
        private void CancelNow()
        {
            if (done) return; done = true; StopAllCoroutines(); CloseSocket(); var vm = RecoveredVsMatching.Current; if (vm != null) RecoveredArenaTransition.Play(fe, fe.transform, () => { if (vm != null) vm.Dispose(); }); // BackToTab 0x2743054: ArenaTransitionDialog y la pestana detras
            string mid = null; if (got1210 != null) { try { mid = SongCatalog.Read<RecoveredVs1210Msg>(got1210).payload.event_detail.match.match_id; } catch { } }
            int at = got1210 == null ? 1 : 3;
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"type\":1,\"action_type\":" + at + ",\"match_id\":" + (mid == null ? "null" : "\"" + mid + "\"") + "}";
            if (SimMode || (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_VS_REAL") != "1")) { Debug.Log("[BBPC.VsMatch] Cancel DRY-RUN action_type=" + at + " match_id=" + (mid != null)); Destroy(gameObject); return; }
            StartCoroutine(PostCancel(body));
        }
        private IEnumerator PostCancel(string body) { string r = null; yield return fe.Services.PostVsMatch(RouteAction, body, v => r = v); Destroy(gameObject); }
        private void CloseSocket() { var k = sock; sock = null; if (k != null) { try { k.Close(); } catch { } } }
        private void OnDestroy() { if (Current == this) Current = null; CloseSocket(); }
        // VSLoadingPresenter: CreateErrorDialog(texto, "tips", "ok") y vuelta a la pestana VS.
        private void Fail(string log, string key, string fallback)
        {
            Debug.LogWarning("[BBPC.VsMatch] fallo: " + log + " -> " + key); done = true; if (RecoveredVsMatching.Current != null) RecoveredVsMatching.Current.Dispose();
            RecoveredErrorDialog.Show(fe, fe.Navigation.Pages[MainPage.Versus].Root.transform, key, fallback, null, "ok"); Destroy(gameObject);
        }
        // Codigo de error de match/v2 -> clave de texto (mapa de VSLoadingPresenter).
        private static string ErrorKey(int code) { switch (code) { case 4: return "vs_version_error"; case 7: case 8: return "vs_no_storage_error"; case 10: return "operation_too_often"; case 11: return "signed_in_other_device"; default: return "vs_unknown_error"; } }
        internal static void Save(string name, string text) { try { var d = Path.Combine(Application.persistentDataPath, "server_replies"); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, name), text); } catch { } }

        // AppConfigManager.VSMatchTimeoutDuration 0x2CA88DC: config "vs_match_duration" en segundos (180 en todas las respuestas grabadas).
        private static float MatchTimeout(RecoveredServiceClient s)
        {
            float dev; if (SimWs && float.TryParse(Environment.GetEnvironmentVariable("BBPC_SIM_MATCH_TIMEOUT"), out dev)) return dev; // solo simulador
            object v; try { if (s.Configuration != null && s.Configuration.Values.TryGetValue("vs_match_duration", out v) && v != null) { float f = Convert.ToSingle(v, System.Globalization.CultureInfo.InvariantCulture); if (f > 0) return f; } } catch (Exception) { }
            return 180f;
        }
        // simWs (`vsmatch simws <clave>`): match/v2 type 1 de fichero (match_v2_ws.json) contra un WS/UDP local (tools\\legacy\\match_ws_sim.py) que entrega el 1210 grabado; match/action y process/resource/v2 no salen a la red.
        public static bool SimWs;
        private IEnumerator Flow(string simDir)
        {
            var s = fe.Services; string procJson = null; var clock = System.Diagnostics.Stopwatch.StartNew(); // VSGameManager.matchTime: arranca con la busqueda, antes del GET (match_elapsed del WS y del 920)
            Debug.Log("[BBPC.VsMatch] Tracker battle_mode/home/click_battle");
            // La busqueda se abre con la pagina rota (video 6.1, 0:05): la pantalla se monta con todo tapado y ahi empieza a contar (VSLoadingPresenter.Start).
            SimMode = simDir != null; bool shown = false; Action show = () => { if (shown) return; shown = true; if (!done) RecoveredVsMatching.Show(fe, () => { if (!done) CancelNow(); }); };
            RecoveredArenaTransition.Play(fe, fe.transform, show); for (float w = 0f; !shown && w < 5f; w += Time.unscaledDeltaTime) yield return null; if (!shown) { Debug.LogWarning("[BBPC.VsMatch] pagina rota sin terminar: se abre la busqueda sin ella"); show(); } clock.Restart();
            bool online = false; string season = (s.Season != null ? s.Season.season_id : 0).ToString();
            if (simDir != null)
            {
                string error = null; try { procJson = File.ReadAllText(Path.Combine(simDir, "process_resource_v2_" + SimKey + ".json")); if (!SimWs) got1210Later = File.ReadAllText(Path.Combine(simDir, "ws_1210_" + SimKey + ".json")); } catch (Exception e) { error = e.Message; }
                if (error != null) { Fail(error, "vs_match_fail_error", "Match failed"); yield break; }
            }
            if (simDir != null && !SimWs)
            {
                Debug.Log("[BBPC.VsMatch] SIM: 1210 y process/resource/v2 grabados (sin red)"); { var lr = RecoveredLegacyRecorder.Begin(s, true); if (lr != null) { lr.AddWs(1210, got1210Later); lr.AddHttp("process_resource", procJson); } }
                yield return new WaitForSecondsRealtime(9f); got1210 = got1210Later; // solo sim: tiempo para ver la pantalla de matching
            }
            else
            {
                string resp = null; var q = new System.Collections.Generic.Dictionary<string, string> { { "season_id", season }, { "stoken", "" } };
                string again = SimWs ? Path.Combine(simDir, "match_v2_ws.json") : Debug.isDebugBuild ? Environment.GetEnvironmentVariable("BBPC_VS_RESUME") : null; // prueba: respuesta de fichero en vez de pedir otra partida
                if (!string.IsNullOrEmpty(again)) resp = File.ReadAllText(again); else yield return s.FetchObserved(RecoveredReadContracts.VsMatchV2, v => resp = v, q);
                if (resp == null) { Fail("match/v2 sin respuesta", "vs_network_error", "Network error"); yield break; }
                if (!SimWs) Save("match_v2.json", resp); MatchEnv env = null; try { env = SongCatalog.Read<MatchEnv>(resp); } catch (Exception e) { Debug.LogWarning("[BBPC.VsMatch] match/v2 ilegible: " + e.Message); }
                { var lm = RecoveredLegacyRecorder.Begin(s, SimWs); if (lm != null) lm.AddHttp("match_v2", resp); }
                if (env != null && env.data == null && env.err_code != 0) { Fail("match/v2 err_code=" + env.err_code, ErrorKey(env.err_code), "Unknown error"); yield break; }
                // VSMatchType (dump 6.1): Simulation 0 / Online 1. DealMatchInfo (0x2A117A4): type 1 -> TryTransferToOnline (WS); type 0 -> el rival (ficticio en rangos bajos) ya viene en data y se carga su registro por match_id, igual que tras un 1210.
                if (env != null && env.data != null && env.data.type == 0 && !string.IsNullOrEmpty(env.data.match_id)) got1210 = "{\"type\":1210,\"payload\":{\"event_detail\":{\"match\":" + DataOf(resp) + "}}}";
                else
                {
                    if (env == null || env.data == null || string.IsNullOrEmpty(env.data.ws_url)) { Fail("match/v2 sin ws_url", "vs_match_fail_error", "Match failed"); yield break; }
                    online = true; RecoveredWebSocket.SetLocation(4, 1); // Create1v1MatchGame: ChangeAppLocation(4)
                    var us = env.data.udp_servers != null && env.data.udp_servers.Length > 0 ? env.data.udp_servers[0] : null;
                    string pid = fe.Account != null && fe.Account.ServerProfile != null && fe.Account.ServerProfile.user != null ? fe.Account.ServerProfile.user.player_id : null; if (SimWs && string.IsNullOrEmpty(pid)) pid = "sim-self";
                    sock = RecoveredRoomSocket.OpenMatch(s, env.data.ws_url, us != null ? (!string.IsNullOrEmpty(us.ip) ? us.ip : us.host) : null, us != null ? us.port : 0, pid, clock);
                    if (sock == null) { Fail("WS de match no abierto", "vs_match_fail_error", "Match failed"); yield break; }
                    if (env.data.sync_timeout > 0) sock.TimeSync.TimeoutMs = env.data.sync_timeout;
                    sock.Received += m => { int t = (int)RecoveredWebSocket.LongFieldPublic(m, "type"); if (t == 1210) got1210 = m; else if (t == 1040) got1040 = m; };
                    float limit = MatchTimeout(s); while (got1210 == null && got1040 == null && clock.Elapsed.TotalSeconds < limit) yield return null; // el WS se reconecta solo (RecoveredRoomSocket.RunRx); un cierre no acaba la busqueda
                    if (got1210 == null && got1040 != null)
                    {
                        Debug.Log("[BBPC.VsMatch] IN 1040: rival humano -> revelacion y carga en la misma escena VSLoading");
                        var rb = RecoveredRoomBattle.StartMatch1040(fe, sock, got1040); if (rb == null) { Fail("1040 de match incompleto", "vs_match_fail_error", "Match failed"); yield break; }
                        done = true; sock.Received += m => { if (rb != null) rb.OnWs((int)RecoveredWebSocket.LongFieldPublic(m, "type"), m); };
                        while (rb != null) yield return null;
                        Destroy(gameObject); yield break;
                    }
                    if (got1210 == null)
                    {
                        // Sin 1210/1040 en vs_match_duration: dialogo de tiempo agotado + CancelMatch.
                        var f = fe; Debug.LogWarning("[BBPC.VsMatch] sin 1210 en " + limit + " s"); CancelNow(); RecoveredErrorDialog.Show(f, f.Navigation.Pages[MainPage.Versus].Root.transform, "vs_match_timeout_error", "Match timeout", null, "ok"); yield break;
                    }
                    CloseSocket(); // el cliente cierra el WS al recibir el 1210 (25-90 ms despues en los logs)
                }
            }
            // MatchGame. 1210 por WS: Cancelar se oculta ya; type 0: tras 'delay'. match/action sale al acabar 'delay' y process/resource/v2 cuando la revelacion del rival termino (4,8-7,1 s despues en los logs).
            string json1210 = got1210; if (!SimMode) Save("ws_1210.json", json1210); RecoveredVs1210Match mm = null; try { mm = SongCatalog.Read<RecoveredVs1210Msg>(json1210).payload.event_detail.match; } catch (Exception e) { Debug.LogWarning("[BBPC.VsMatch] 1210 ilegible: " + e.Message); }
            if (mm == null) { Fail("1210 sin match", "vs_match_fail_error", "Match failed"); yield break; }
            if (online && RecoveredVsMatching.Current != null) RecoveredVsMatching.Current.HideCancelButton();
            Debug.Log("[BBPC.VsMatch] 1210 recibido en " + clock.ElapsedMilliseconds + " ms, delay=" + mm.delay); if (mm.delay > 0) yield return new WaitForSecondsRealtime(mm.delay / 1000f);
            if (RecoveredVsMatching.Current != null) RecoveredVsMatching.Current.HideCancelButton();
            if (SimMode) Debug.Log("[BBPC.VsMatch] SIM match/action action_type=2 en " + clock.ElapsedMilliseconds + " ms");
            else
            {
                string act = null; bool answered = false; string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"type\":1,\"action_type\":2,\"match_id\":\"" + mm.match_id + "\"}";
                StartCoroutine(PostAction(body, v => { act = v; answered = true; })); for (float t = 0; !answered && t < 20f; t += Time.unscaledDeltaTime) yield return null; // 20 s; un fallo no detiene la partida
                Save("match_action.json", act ?? "null"); if (act == null) Debug.LogWarning("[BBPC.VsMatch] match/action sin respuesta: se sigue");
            }
            var view = RecoveredRoomBattle.Reveal1210(fe, mm); if (view == null) { Fail("1210 incompleto", "vs_match_fail_error", "Match failed"); yield break; }
            while (view != null && !view.Shown) yield return null;
            if (!SimMode)
            {
                var q2 = new System.Collections.Generic.Dictionary<string, string> { { "season_id", season }, { "process_ids", mm.match_id } };
                yield return s.FetchObserved(RecoveredReadContracts.VsProcessResourceV2, v => procJson = v, q2);
                if (procJson == null) { Fail("process/resource/v2 sin respuesta", "vs_network_error", "Network error"); yield break; } // texto sin evidencia (el original pasa por el error de carga)
                Save("process_resource_v2.json", procJson); { var lr = RecoveredLegacyRecorder.Begin(s); if (lr != null) lr.AddHttp("process_resource", procJson); }
            }
            Debug.Log("[BBPC.VsMatch] process/resource/v2 en " + clock.ElapsedMilliseconds + " ms");
            var b = RecoveredRoomBattle.StartLoadingFrom1210(fe, json1210, procJson); // sigue en la misma pantalla (Reveal ya hecho); se cierra al entrar a la partida (vsLoad.Dispose)
            if (b == null) { Fail("no se pudo iniciar la partida", "vs_match_fail_error", "Match failed"); yield break; }
            done = true; Debug.Log("[BBPC.VsMatch] partida iniciada");
            while (b != null) yield return null; // RoomBattle se destruye al salir de los resultados: sin esto Current seguia ocupado y el BattleButton no abria otra partida
            Destroy(gameObject);
        }
        private string got1210Later;
        private IEnumerator PostAction(string body, Action<string> set) { string r = null; yield return fe.Services.PostVsMatch(RouteAction, body, v => r = v); set(r); }
    }
}
