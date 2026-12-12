using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Matchmaking 3v3 (TeamVS): botones Fight for First / Random / Fight for Second de TeamVSPreparePresenter -> TeamVSGameManager.TryHostMatchAsync ->
    // TeamVSHelper.CreateGameMatch (POST /beatmusic/battle/teamvs/match {client_id,season_id,period_id}; LOG_NET_udp_V4_2 #2596) -> UDP ping (5 x 21 B) -> WS ws_url ->
    // 5 x 910 SyncTime -> OUT 1032 RoomHostMatch {..., udp_info, team_vs:{period_id,faction 0|1|-1}, battle_id:null} need_ack -> IN 1 (ack) -> OUT 1000 game_location 5 ... IN 1040 (sala) -> carga -> 1041/1042.
    // Pantalla: S28_TEAMVS_LOADING_Remote (TeamVSLoadingPresenter; pack 7e4a1b0c...92 con UiPackWorker). Estado inicial = clip "Matching" del Animator raiz Loading (anim.json), cronometro mm:ss
    // (Update: TimeSpan.FromMilliseconds(matchDuration + ahora - matchTs).ToString("mm:ss")), CancelButton: SE_Tap, boton desactivado, Text oculto, LoadingIndicator, WS 1034 RoomMatchCancel {battle_id:0} need_ack
    // (GameModeWSMessageSender.SendCancelMatch; ack IN type 1 request_type 1034; el servidor cierra el WS) y GET teamvs/info (LOG V4_2 #2649-2657 y #2719-2723).
    // Discrepancia con el encargo: cancelar NO llama a teamvs/quit; el quit (TeamVSNetworkCenter.TryPostExitGameRoomRequest, V4_2 #3860) solo sale de una sala ya formada, tras el resultado.
    // DRY-RUN SIEMPRE (matchmaking real = juntar a 5 personas reales; ni match, ni UDP, ni WS se envian): la respuesta del match sale de Sim/teamvs_match.json (grabada) y la secuencia se registra en el log.
    // NO portado: entrada de sala (1040: 6 jugadores/npcs/ping_config), carga de assets (process/resource/v2), 1041/1042 y partida; relicPart ("Using 10 to summon GOD"), godLoadPanel, ReturnButton por timeout.
    public sealed class RecoveredTeamVsMatch : MonoBehaviour
    {
        public const string Pack = "7e4a1b0c2d9f4e8a8c5b3a1d6f0e2c92", Scene = "S28_TEAMVS_LOADING_Remote", RouteMatch = "/beatmusic/battle/teamvs/match", RouteQuit = "/beatmusic/battle/teamvs/quit";
        public class Udp { public string host, ip; public int port; }
        public class MatchData { public string ws_url; public Udp[] udp_servers; public int udp_timeout, sync_timeout, progress_report_interval; }
        public class MatchEnv { public int status, err_code; public string message; public MatchData data; }

        public static RecoveredTeamVsMatch Current { get; private set; }
        private RecoveredFrontend fe; private RecoveredUiTree tree; private Text timeText; private float start; private bool matching = true, cancelling;
        private string periodId; private int faction;

        // faction: 0 = Fight for First, 1 = Fight for Second, -1 = Random (valores de team_vs.faction en el 1032 real).
        public static void Begin(RecoveredFrontend frontend, string period, int faction)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.TeamVsMatch"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredTeamVsMatch>(); c.fe = frontend; c.periodId = period ?? ""; c.faction = faction; Current = c;
            c.StartCoroutine(c.Run());
        }

        private IEnumerator Run()
        {
            var s = fe.Services; int sid = s.Season != null ? s.Season.season_id : 0;
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + sid + ",\"period_id\":\"" + periodId + "\"}";
            Debug.Log("[BBPC.TeamVs] Tracker battle_mode/multiplayer_battle_home/click_match_" + faction);
            Debug.Log("[BBPC.TeamVs] POST " + RouteMatch + " (dry-run, NO enviado; BBPC_TEAMVS_REAL no existe: matchmaking real no portado) body=" + body);
            try { Build(); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVs] pantalla de emparejamiento fallo: " + e); Close(); yield break; }
            MatchEnv env = null; string sim = Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/teamvs_match.json");
            try { if (File.Exists(sim)) env = SongCatalog.Read<MatchEnv>(File.ReadAllText(sim)); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVs] respuesta grabada ilegible: " + e.Message); }
            var u = env != null && env.data != null && env.data.udp_servers != null && env.data.udp_servers.Length > 0 ? env.data.udp_servers[0] : null;
            Debug.Log("[BBPC.TeamVs] respuesta grabada (V4_2 #2597) ws_url=" + (env != null && env.data != null ? "/ws/teamvs?ws_id=..." : "?") + " udp=" + (u != null ? u.host + ":" + u.port : "?"));
            yield return null;
            Debug.Log("[BBPC.TeamVs] dry-run UDP ping: 5 x 21 B a " + (u != null ? u.ip + ":" + u.port : "?") + " (no enviado)");
            Debug.Log("[BBPC.TeamVs] dry-run WS connect + 5 x 910 SyncTime (no conectado)");
            Debug.Log("[BBPC.TeamVs] dry-run WS OUT 1032 RoomHostMatch need_ack payload={\"background\":false,\"server_id\":-1,\"app_location\":9,\"game_location\":1,\"is_ad_showing\":false,\"udp_info\":{\"" + (u != null ? u.ip : "") + "\":[0,0,0,0,0]},\"team_vs\":{\"period_id\":\"" + periodId + "\",\"faction\":" + faction + "},\"battle_id\":null}");
            Debug.Log("[BBPC.TeamVs] dry-run WS IN 1 ack(1032); OUT 1000 game_location=5; en espera de IN 1040 (sala) que el simulador no genera");
        }

        private void Build()
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == Scene) : null;
            if (sc == null) throw new InvalidOperationException("pack TeamVS loading ausente: " + RecoveredUiPacks.LastError);
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack));
            tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera);
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (tree.Objects.TryGetValue(a.owner, out go) && go != null) RecoveredUiClipPlayer.Attach(go, anim, a, pack); }
            var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
            RecoveredShopDialogs.Layer(root, 1000);
            var top = tree.Find(Scene).transform;
            foreach (var cv in root.GetComponentsInChildren<Canvas>(true)) cv.sortingOrder = cv.name == "ScrollerCanvas" ? 1000 : cv.name == "Canvas10" ? 1010 : cv.name == "Canvas30" ? 1020 : cv.sortingOrder;
            ApplyMatching(anim, top);
            var tt = top.Find("Canvas30/CancelObject/TimeText"); timeText = tt != null ? tt.GetComponent<Text>() : null; start = Time.realtimeSinceStartup;
            RecoveredShopDialogs.Wire(top.Find("Canvas30/CancelObject/CancelButton"), OnCancel);
            Debug.Log("[BBPC.TeamVs] Tracker battle_mode/matching_page/enter; pantalla de emparejamiento montada (TimeText=" + (timeText != null) + ")");
        }

        // Estado inicial del Animator raiz "Loading": clip Matching (claves m_IsActive en t=0 sobre rutas relativas a la raiz del prefab).
        private static void ApplyMatching(UcData anim, Transform top)
        {
            if (anim == null || anim.clips == null) return;
            foreach (var c in anim.clips)
            {
                if (c.name != "Matching" || c.tracks == null) continue;
                foreach (var tr in c.tracks)
                {
                    if (tr.prop != "m_IsActive" || tr.v == null || tr.v.Length == 0) continue;
                    var tg = top.Find(tr.path); if (tg != null) tg.gameObject.SetActive(tr.v[0] > 0.5f);
                }
            }
        }

        private void Update()
        {
            if (!matching || timeText == null) return; // mm:ss desde el inicio del emparejamiento
            timeText.text = TimeSpan.FromSeconds(Time.realtimeSinceStartup - start).ToString(@"mm\:ss");
        }

        // TeamVSLoadingPresenter.CancelMatch (Ghidra 0x2B48DB4): SE_Tap, boton desactivado, Text oculto, indicador, SendCancelMatch (WS 1034 {battle_id:0}), volver a Prepare + GET teamvs/info.
        private void OnCancel()
        {
            if (cancelling) return; cancelling = true;
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            Debug.Log("[BBPC.TeamVs] Tracker battle_mode/matching_page/click_cancel");
            var top = tree.Find(Scene).transform; var cb = top.Find("Canvas30/CancelObject/CancelButton");
            if (cb != null) { if (cb.TryGetComponent<Button>(out var b)) b.enabled = false; var t = cb.GetComponentInChildren<Text>(true); if (t != null) t.gameObject.SetActive(false); var li = cb.Find("LoadingIndicator"); if (li != null) li.gameObject.SetActive(true); }
            StartCoroutine(CancelFlow());
        }

        private IEnumerator CancelFlow()
        {
            Debug.Log("[BBPC.TeamVs] dry-run WS OUT 1034 RoomMatchCancel need_ack payload={\"battle_id\":0} (no enviado); IN 1 ack(1034); WS cerrado por el servidor");
            yield return new WaitForSecondsRealtime(0.5f); // ack ~0,2 s en el log real (#2649 -> #2654)
            matching = false;
            if (RecoveredTeamVsPrepare.SimFile == null) { string b = null; yield return fe.Services.FetchObserved(RecoveredReadContracts.TeamVsInfo, v => b = v); Debug.Log("[BBPC.TeamVs] GET teamvs/info tras cancelar (" + (b != null ? b.Length : 0) + " B)"); }
            else Debug.Log("[BBPC.TeamVs] GET teamvs/info tras cancelar (simulador: omitido)");
            Close();
        }

        private void Close() { if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); } if (Current == this) Current = null; Destroy(gameObject); }
        private void OnDestroy() { if (Current == this) Current = null; if (tree != null && tree.Root != null) Destroy(tree.Root); }
    }
}
