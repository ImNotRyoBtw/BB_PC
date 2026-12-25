using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // WorldBoss (Super Boss, 9 jugadores). Fase W1/W2: WorldBossButtonEventHandler -> DialogTool.CreateWorldBossDisplayDialog(WorldBossDisplayDialog.Init(modelos))
    // -> OKButton ("GO", StartOnlineGameRoutine) -> OnlineGameHelper.CreateOnlineGame(GameStartInfo.WorldBoss.Match) = WorldBossManager.TryHostMatchAsync:
    // PING UDP, POST worldboss/match {client_id,season_id,id,period_id,play_mode}, WS (ws_url), OUT 1032 RoomHostMatch (LOG_NET_v4:45-97).
    // Pack a330a658... = lightdialog29 (UiPackWorker). Respuestas/WS reales: _mcp_data\server_replies\worldboss\.
    public sealed class RecoveredWorldBoss : MonoBehaviour
    {
        public const string DialogPack = "a330a658d7f544f812fb621367613a78";
        public const string RouteMatch = "/beatmusic/battle/worldboss/match", RouteCreate = "/beatmusic/battle/worldboss/create", RouteQuit = "/beatmusic/battle/worldboss/quit",
            RouteJoin = "/beatmusic/battle/worldboss/join";
        public static bool IsAllowed(string route) { return route == RouteMatch || route == RouteQuit; }
        public static RecoveredWorldBoss Current { get; private set; }

        public class RewardReceive { public int current, max; public long next_ts; }
        public class Entry
        {
            public int season_id, highest_diamond, remaining_plays, play_mode, min_rank; public string id, period_id, description, description_guild; public long start_ts, close_ts;
            public RecoveredServerRole role; public RewardReceive reward_receive, reward_receive_guild;
        }
        public class Data { public Entry[] world_boss_entry; }
        public class Env { public int status; public Data data; }

        public class Udp { public string host, ip; public int port; }
        public class MatchData { public string ws_url; public Udp[] udp_servers; public int udp_timeout, sync_timeout, progress_report_interval; }
        public class MatchEnv { public int status, err_code; public string message; public MatchData data; }

        private RecoveredFrontend fe; private Entry[] entries; private RecoveredUiTree dlg; private bool busy;
        private RecoveredWorldBossSocket sock; private MatchData match; private Entry played; private string udpInfo;
        private Transform Parent { get { return fe.Navigation.Pages[MainPage.Versus].Root.transform; } }
        private long Now { get { return fe.Services.CurrentServerTimestamp ?? 0; } }

        // Clic en WorldBossButton.
        public static void Open(RecoveredFrontend frontend)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.WorldBoss"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredWorldBoss>(); c.fe = frontend; Current = c;
            try { c.ShowDisplay(); } catch (Exception e) { Debug.LogWarning("[BBPC.WB] dialogo fallo: " + e); Destroy(go); }
        }

        // GetCurrentForMatch / GetCurrentDisplayingWorldBoss: primera entrada no cerrada que aun tenga partidas (misma regla que RecoveredSeasonData.GetPeriodState).
        private Entry Current_()
        {
            long now = Now; if (entries == null) return null;
            foreach (var e in entries) if (!(e.close_ts < now || (e.start_ts <= now && e.remaining_plays < 1))) return e;
            return entries.Length > 0 ? entries[entries.Length - 1] : null;
        }

        private void ShowDisplay()
        {
            var s = fe.Services; if (s.Season == null || string.IsNullOrEmpty(s.Season.raw)) throw new InvalidOperationException("sin season");
            var env = SongCatalog.Read<Env>(s.Season.raw); entries = env != null && env.data != null ? env.data.world_boss_entry : null;
            var m = Current_(); if (m == null) throw new InvalidOperationException("sin world_boss_entry");
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = DialogPack }); if (pack == null) throw new InvalidOperationException("pack ausente: " + RecoveredUiPacks.LastError);
            var sc = Array.Find(pack.scenes, x => x.name == "WorldBossDisplayDialog"); if (sc == null) throw new InvalidOperationException("escena ausente");
            dlg = RecoveredUiBuilder.Build(pack, sc, Parent, fe.PortraitCamera); dlg.Root.transform.SetAsLastSibling();
            var canvas = dlg.Find("Canvas");
            if (canvas != null)
            {
                canvas.transform.SetParent(dlg.Root.transform, false);
                if (canvas.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 60; }
                var r = (RectTransform)canvas.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            }
            bool opening = m.start_ts <= Now && Now < m.close_ts; // WorldBossEntryModel.Relation: 1 Opening, 0 Incoming
            // RefreshByModel (Ghidra 0x2A40298): cover si min_rank <= rango del jugador, si no "?"; OKButton habilitado solo en Opening; MaxDiamondText = highest_diamond;
            // RemainingRewardsOpen (Opening) / Close (texto vs_reward); UpdateCountDown: close_in/open_in + tiempo restante a close_ts/start_ts.
            int rank = s.Season.player_rank >= 0 ? s.Season.player_rank : 100; bool show = m.min_rank <= rank;
            var cover = dlg.Find("BFCover"); var q = dlg.Find("?");
            if (cover != null) cover.SetActive(show); if (q != null) q.SetActive(!show);
            if (show && cover != null && m.role != null)
            {
                var icon = cover.transform.Find("BFIcon"); var ri = cover.transform.Find("RarityIcon");
                var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); var rarityData = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : null;
                if (rarityData != null) RecoveredRarity.Apply(rarityData, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, m.role);
                var covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
                if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && m.role.icon != null) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, m.role.icon, raw, new Vector2(300f, 300f)); }
            }
            SetText("EndText", RecoveredLocalization.Text(opening ? "close_in" : "open_in", opening ? "Closes in" : "Opens in") + " " + RecoveredTimeText.RemainingString((opening ? m.close_ts : m.start_ts) - Now));
            SetText("MaxDiamondText", m.highest_diamond.ToString());
            var ok = dlg.Find("OKButton"); if (ok != null && ok.TryGetComponent<Button>(out var okb)) okb.enabled = opening;
            var open = dlg.Find("RemainingRewardsOpen"); var close = dlg.Find("RemainingRewardsClose");
            if (close != null) close.SetActive(!opening); if (open != null) open.SetActive(opening);
            if (open != null && m.reward_receive != null) { var t = open.transform.Find("Text"); if (t != null && t.TryGetComponent<Text>(out var tt)) tt.text = m.reward_receive.current + "/" + m.reward_receive.max; }
            Wire("Close", Dismiss); Wire("OKButton", () => StartCoroutine(Go()));
            Wire("DetailDialogButton", ShowInfo);
            Wire("DetailDisplayButton", ShowLeaderboard);
            Debug.Log("[BBPC.WB] dialogo abierto id=" + m.id + " period=" + m.period_id + " opening=" + opening + " plays=" + m.remaining_plays);
        }

        // _Start_b__17_1: Tracker show_introduction + CreateDisplayDetailDialog(entry.description)
        // _Start_b__17_2: Tracker click_chart + GetCurrentForLeaderboard -> WorldBossLeaderboardDialog.Refresh(id, period_id) (sin entrada: placeholder, no portado)
        public void ShowLeaderboard() { Debug.Log("[BBPC.WB] Tracker battle_mode/world_boss_window/click_chart"); var cur = Current_(); if (cur != null) RecoveredWorldBossLeaderboard.Show(fe, cur.id, cur.period_id, fe.Services.Season.season_id); }

        public void ShowInfo() { Debug.Log("[BBPC.WB] Tracker battle_mode/world_boss_window/show_introduction"); var cur = Current_(); if (cur != null) RecoveredDetailDialog.Show(fe, cur.description, 100); }

        private void SetText(string name, string v) { var go = dlg.Find(name); if (go != null && go.TryGetComponent<Text>(out var t)) t.text = v; }
        private void Wire(string name, Action a)
        {
            var go = dlg.Find(name);
            if (go != null && go.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); }
            else Debug.LogWarning("[BBPC.WB] boton ausente: " + name);
        }
        private void Dismiss() { if (dlg != null && dlg.Root != null) { dlg.Root.SetActive(false); Destroy(dlg.Root); } dlg = null; if (!busy && sock == null) Destroy(gameObject); }

        private RecoveredUiTree nokey;
        private void ShowNoKey(Entry m, Action<int> done)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = DialogPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "NoWorldBossKeyConfirmationDialog") : null;
            if (sc == null) { Debug.LogWarning("[BBPC.WB] NoKey: escena ausente"); done(1); return; }
            nokey = RecoveredUiBuilder.Build(pack, sc, Parent, fe.PortraitCamera); nokey.Root.transform.SetAsLastSibling();
            var canvas = nokey.Find("Canvas"); canvas.transform.SetParent(nokey.Root.transform, false);
            if (canvas.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 70; }
            var r = (RectTransform)canvas.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            Action<string, string> txt = (n, k) => { var g = nokey.Find(n); if (g != null && g.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text(k, t.text); };
            txt("TitleText", "world_boss_cannot_reward"); txt("Next", "world_boss_key_next"); txt("DoneText", "continue_play_game"); txt("CancelText", "cancel");
            var tm = nokey.Find("Time"); if (tm != null && tm.TryGetComponent<Text>(out var tt)) tt.text = RecoveredLocalization.Text("world_boss_key_refreshtime", tt.text).Replace("{0}", RecoveredTimeText.RemainingString((m.reward_receive.next_ts) - Now)).Replace("_$$_", RecoveredTimeText.RemainingString(m.reward_receive.next_ts - Now));
            Action<string, int> wire = (n, v) => { var g = nokey.Find(n); if (g != null && g.TryGetComponent<Button>(out var b)) { b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { if (nokey != null && nokey.Root != null) { nokey.Root.SetActive(false); Destroy(nokey.Root); } nokey = null; done(v); }); } };
            wire("DoneButton", 1); wire("CancelButton", 2);
            Debug.Log("[BBPC.WB] NoWorldBossKeyConfirmationDialog mostrado");
        }

        public void GoNow() { StartCoroutine(Go()); }

        // StartOnlineGameRoutine: "click_play"; si no quedan recompensas ("no_reward_click_play") el original muestra NoWorldBossKeyConfirmationDialog (pendiente).
        private IEnumerator Go()
        {
            if (busy) yield break; var m = Current_(); if (m == null || !(m.start_ts <= Now && Now < m.close_ts)) yield break;
            // StartOnlineGameRoutine: !RewardReceive.CanReceiveRewards (Current > 0) -> Tracker no_reward_click_play + NoWorldBossKeyConfirmationDialog (Time = world_boss_key_refreshtime(RemainingTime(next_ts - ahora))); Continue = jugar igual, Cancel = salir
            if (m.reward_receive != null && m.reward_receive.current <= 0)
            {
                Debug.Log("[BBPC.WB] Tracker battle_mode/world_boss_window/no_reward_click_play"); int choice = 0; ShowNoKey(m, c => choice = c);
                while (choice == 0) yield return null; if (choice != 1) yield break;
            }
            busy = true; played = m;
            Debug.Log("[BBPC.WB] click_play");
            Dismiss();
            yield return StartMatch(m);
        }

        // Dev: misma partida real contra tools/legacy/worldboss_ws_sim.py, sin HTTP ni servidor.
        private bool local;
        public static void OpenLocal(RecoveredFrontend frontend, string url)
        {
            if (Current != null) return; var go = new GameObject("BBPC.WorldBoss"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredWorldBoss>(); c.fe = frontend; c.local = true; c.match = new MatchData { ws_url = url }; Current = c; c.StartCoroutine(c.StartMatch(new Entry { id = "local", period_id = "local" }));
        }

        // WorldBossManager.TryHostMatchAsync (LOG_NET_v4:45-97).
        public IEnumerator StartMatch(Entry m)
        {
            var s = fe.Services; busy = true; played = m;
            string pid = fe.Account.ServerProfile != null && fe.Account.ServerProfile.user != null ? fe.Account.ServerProfile.user.player_id : null;
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + s.Season.season_id + ",\"id\":\"" + m.id + "\",\"period_id\":\"" + m.period_id + "\",\"play_mode\":" + m.play_mode + "}";
            string resp = null; if (!local) yield return s.PostBossAction(RouteMatch, body, v => resp = v);
            MatchEnv env = local ? new MatchEnv { status = 1, data = match } : null; try { if (resp != null) env = SongCatalog.Read<MatchEnv>(resp); } catch (Exception e) { Debug.LogWarning("[BBPC.WB] match ilegible: " + e.Message); }
            if (resp != null) { try { File.WriteAllText(Path.Combine(Application.persistentDataPath, "worldboss_match.json"), resp); } catch { } }
            if (env == null || env.status != 1 || env.err_code != 0 || env.data == null || string.IsNullOrEmpty(env.data.ws_url))
            { Debug.LogWarning("[BBPC.WB] match fallo err_code=" + (env == null ? -1 : env.err_code)); RecoveredTipsDialog.ShowServerError(fe, Parent, env != null ? env.message : null); busy = false; Destroy(gameObject); yield break; }
            match = env.data; load = RecoveredWorldBossLoading.Show(fe, new WbPlayer[0], null, null, null, null); load.OnCancel = () => StartCoroutine(CancelMatch()); load.OnReturn = () => ReturnTab(); // escena WorldBossLoading en estado Matching hasta el 1040
            var u = match.udp_servers != null && match.udp_servers.Length > 0 ? match.udp_servers[0] : null;
            if (u != null)
            {
                long off = s.CurrentServerTimestamp.HasValue ? s.CurrentServerTimestamp.Value - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : 0;
                var t = new System.Threading.Thread(() => udpInfo = RecoveredWorldBossSocket.UdpPing(u.ip, u.port, pid, off)) { IsBackground = true }; t.Start();
                while (t.IsAlive) yield return null;
            }
            RecoveredWebSocket.SetLocation(8, 1, "");
            sock = RecoveredWorldBossSocket.Open(s, match.ws_url, "worldboss_ws.log"); if (sock == null) { ReturnTab(); yield break; }
            if (match.sync_timeout > 0) sock.TimeSync.TimeoutMs = match.sync_timeout;
            sock.Received += OnWs;
            while (!sock.Connected && !sock.ClosedByRemote) yield return null;
            yield return new WaitForSecondsRealtime(0.6f); // 5 x 910 antes del 1032 (LOG_NET_v4:69-91)
            string up = string.IsNullOrEmpty(udpInfo) ? "" : ",\"udp_info\":" + udpInfo;
            Debug.Log("[BBPC.WB] POST-WS 1032 RoomHostMatch id=" + m.id);
            sock.Send(1032, "{\"background\":false,\"server_id\":-1,\"app_location\":8,\"game_location\":1,\"is_ad_showing\":false" + up + ",\"world_boss\":{\"id\":\"" + m.id + "\",\"period_id\":\"" + m.period_id + "\"},\"battle_id\":null}", true);
            sock.GameLocation = 1;
            yield return new WaitForSecondsRealtime(0.4f);
            if (battle != null || leaving) yield break; RecoveredWebSocket.SetLocation(8, 5, "");
            if (battle != null || leaving) yield break;
            sock.GameLocation = 5; sock.Send(1000, "{\"background\":false,\"server_id\":-1,\"app_location\":8,\"game_location\":5,\"is_ad_showing\":false}", false);
        }

        // IN: 1 (ack de 1032), 930, y 1040 (sala con 9 jugadores + world_boss.boss + udp_server + ping_config) -> Loading (pendiente). Se vuelca todo a worldboss_ws.log.
        private void OnWs(string m)
        {
            int i = m.IndexOf("\"type\":"); string t = i >= 0 ? m.Substring(i + 7, Math.Min(6, m.Length - i - 7)).TrimStart() : "?";
            if (!t.StartsWith("930") && !t.StartsWith("910")) Debug.Log("[BBPC.WB] WS IN type=" + t + " len=" + m.Length);
            int type = 0; foreach (char ch in t) { if (ch < '0' || ch > '9') break; type = type * 10 + (ch - '0'); }
            // UpdateMatchToLoading 0x2A6393C: el 1040 solo vale mientras se busca (game_location 5).
            if (type == 1040 && battle == null && !leaving && sock != null) { battle = RecoveredWorldBossBattle.RealStart(fe, this, sock, load, m); load = null; return; }
            if (type == 1034 && cancelling) { ReturnTab(); return; }
            if (battle != null) battle.OnWs(type, m);
            if (t.StartsWith("1070") || t.StartsWith("1011")) DismissRoom(t.StartsWith("1070") ? "vs_room_has_left" : "vs_game_Interrupted_title", t.StartsWith("1070") ? "Room owner has left" : "Game Disconnected");
        }

        // WorldBossWSMessageHandler.HandleWSEvent (0x42e / 0x3f3): StopCurrentTransition + DismissGameRoom(I18N): alerta, ExitGameRoom (cierra el WS) y ArenaTransition -> pestana principal.
        private bool dismissed, leaving, cancelling; private RecoveredWorldBossLoading load; private RecoveredWorldBossBattle battle;
        // CancelMatch 0x2A5A044 -> GameModeWSMessageSender.SendCancelMatch (1034, need_ack; aun sin sala, battle_id nulo como en el 1032) -> DisconnectAndReturnTab.
        private IEnumerator CancelMatch()
        {
            if (cancelling || battle != null || sock == null) yield break; cancelling = true; sock.Send(1034, "{\"battle_id\":null}", true);
            float t0 = Time.realtimeSinceStartup; while (!leaving && battle == null && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            cancelling = false; if (battle == null) ReturnTab();
        }
        // WorldBossManager.DisconnectAndReturnTab 0x29A4A5C: ExitGameRoom 0x29A3384 (cierra el WS y, con sala, POST worldboss/quit; LOG_NET_v4:24551) y transicion a la pestana principal.
        internal void ReturnTab(string room = null)
        {
            if (leaving) return; leaving = true; if (sock != null) { sock.Close(); sock = null; } RecoveredWebSocket.SetLocation(RecoveredWebSocket.TabAppLocation, 1, "");
            if (!string.IsNullOrEmpty(room) && !local) fe.StartCoroutine(fe.Services.PostBossAction(RouteQuit, "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + fe.Services.Season.season_id + ",\"room_id\":\"" + room + "\"}", v => Debug.Log("[BBPC.WB] quit " + (v != null))));
            var ld = load; load = null; var self0 = this; RecoveredArenaTransition.Play(fe, fe.transform, () => { if (ld != null) ld.Dispose(); busy = false; if (self0 != null) Destroy(self0.gameObject); });
        }
        // BaseWebSocket: conexion perdida del todo (agotados los reintentos) mientras se busca; en la partida avisa RecoveredWorldBossBattle.
        private void Update() { if (sock != null && sock.ClosedByRemote && battle == null && !leaving) ReturnTab(); }
        private void DismissRoom(string key, string fallback)
        {
            if (dismissed || leaving) return; dismissed = leaving = true; var f = fe; if (battle != null) battle.RoomGone(); if (load != null) { load.Dispose(); load = null; } var self0 = this; Debug.LogWarning("[BBPC.WB] DismissGameRoom: " + key);
            if (sock != null) { sock.Close(); sock = null; }
            RecoveredWebSocket.SetLocation(RecoveredWebSocket.TabAppLocation, 1, "");
            RecoveredTipsDialog.Show(f, f.transform, RecoveredLocalization.Text(key, fallback), null, null, false, 2200);
            RecoveredArenaTransition.Play(f, f.transform, () => { busy = false; if (self0 != null) Destroy(self0.gameObject); });
        }

        public IEnumerator Leave()
        {
            if (sock != null) { sock.Close(); sock = null; }
            RecoveredWebSocket.SetLocation(RecoveredWebSocket.TabAppLocation, 1, "");
            yield return null; busy = false; Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null; if (sock != null) sock.Close();
            if (dlg != null && dlg.Root != null) { dlg.Root.SetActive(false); Destroy(dlg.Root); }
        }
    }
}
