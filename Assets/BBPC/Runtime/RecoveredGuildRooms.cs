using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Salas de clan. Ghidra: GuildMainDialog.<Start>b__15_3 (CreateGame) -> DialogTool.ShowCreateGuildGameRoomDialog (CreateGuildGameRoomDialog: Worldboss/Bossfight/TeamVS/GodSlaying/PrivateRoom, <Start>b__11_0..4);
    // cada boton arma un GameStartInfo.*.GuildRoom y llama OnlineGameHelper.CreateOnlineGameImpl (Create*Game: LoadingScope -> Manager.TryHostGameRoomAsync (POST <modo>/create con guild_id) -> AppManager.ChangeLocation -> GuildPopupService.PushGuildGame).
    // GodSlaying: si reliquias actuales < use_relics[0] (god_slaying del season) -> DialogTool.ShowRelicNotEnoughHintDialog(necesarias, actuales); si no, POST godslaying/create {client_id, season_id, guild_id}.
    // 3v3: ChooseGuildTeamVSFactionDialog (Faction A/B) -> POST teamvs/create {client_id, guild_id, season_id, faction, period_id}.
    // JoinGame (celda y boton rapido <Start>b__15_2/QuickJoinGame): GuildRealTimePlayerInfoModel.CreateStartInfo segun Status.AppLocation (5 privada, 7 boss fight, 8 world boss, 9 3v3, 12 god slaying) + token -> OnlineGameHelper.JoinOnlineGameImpl (POST <modo>/join).
    // Sin token: alerta vs_clan_main_no_game_create_new (ok -> Tracker no_game_click_create + CreateGuildGameRoomDialog). Los POST NO se envian (dry-run): solo log "[BBPC.GuildRoom] POST ... body=". Dev: BBPC_GUILD_ROOMS_REAL=1 envia room/create (sala privada de clan).
    public sealed partial class RecoveredFriendsDialog
    {
        // Pack LOCAL (no es md5 de bundle del servidor; clave hex arbitraria exigida por ValidMd5). Origen: UiPackWorker sobre guilddialog_assets_all_b0e20404... raices CreateGuildGameRoomDialog + ChooseGuildTeamVSFactionDialog; ver ORIGEN.txt en la carpeta.
        public const string GuildRoomsMd5 = "c7a1e5d3b2f94a6d8e0c1f3a5b7d9e24";
        private RecoveredUiTree gcrTree, gcrFactionTree; private Transform gcrHolder;

        private void GuildPost(string route, string body) { Debug.Log("[BBPC.GuildRoom] POST " + route + " (dry-run, NO enviado) body=" + body); }
        private string GuildBody(params string[] kv)
        {
            var sb = new System.Text.StringBuilder("{\"client_id\":" + RecoveredRenameDialog.Quote(RecoveredReadContracts.NewClientId()));
            for (int i = 0; i + 1 < kv.Length; i += 2) sb.Append(",\"").Append(kv[i]).Append("\":").Append(kv[i + 1]);
            return sb.Append('}').ToString();
        }
        // CreateWithInvitationHandler: tras crear la sala con invitado, WSSendGuildGameInvite (950 con guild_id y world_boss/team_vs). Dry-run: solo log.
        private void GuildInviteLog(RecoveredFriendInfo invitee, string guildId, string wb, string tv)
        {
            var ws = RecoveredWebSocket.Instance; string id = PlayerIdOf(invitee); if (invitee == null || ws == null || string.IsNullOrEmpty(id)) return;
            Debug.Log("[BBPC.GuildRoom] WS 950 guild invite (dry-run, NO enviado) payload=" + ws.GuildGameInvitePayload(id, guildId, wb, tv));
        }
        // GuildPopupService.PushGuildGame (Ghidra 0x2BB3E5C): FromGuildGame = true; VSPanelTryPopGuildGame (RankBar.SequentialPopupDialogsAndAnimation): si FromGuildGame -> limpia y SafeShowGuildDialog.
        public static bool FromGuildGame;
        public static void PushGuildGame() { FromGuildGame = true; }
        public bool VSPanelTryPopGuildGame() { if (!FromGuildGame) return false; FromGuildGame = false; Debug.Log("[BBPC.GuildRoom] VSPanelTryPopGuildGame -> SafeShowGuildDialog"); OpenGuild(); return true; }
        private int GuildSeasonId() { var s = frontend.Services.Season; return s != null ? s.season_id : 0; }

        private void CloseGuildCreateRoom() { Kill(ref gcrFactionTree); Kill(ref gcrTree); if (gcrHolder != null) Destroy(gcrHolder.gameObject); gcrHolder = null; }

        // GuildWorldBossButtonStateSelector.GetPeriodState (Ghidra 0x2BD9564): WorldBossEntryModelHelper.GetCurrentForLeaderboard (0x2968D24: primera entrada con ts<=close; si ya empezo -> ella, si no -> la anterior, o null)
        // + GetRawRelation (close<ts => 2 cerrada, si no start<=ts => 1 activa, si no 0). Abierto (State 0) si relacion 2, o relacion 1 con entry.season_id == season_id; resto = por defecto (cerrado).
        private bool GuildWorldBossOpen()
        {
            var se = frontend.Services.Season; var l = se != null ? se.world_boss_entry : null; if (l == null || l.Count == 0) return false;
            long? nn = frontend.Services.CurrentServerTimestamp; if (nn == null) return false; long now = nn.Value; RecoveredWorldBossEntry cur = null; int i = 0;
            for (; i < l.Count; i++) if (now <= l[i].close_ts) break;
            if (i >= l.Count) cur = l[l.Count - 1]; else if (l[i].start_ts <= now) cur = l[i]; else cur = i >= 1 ? l[i - 1] : null;
            if (cur == null) return false;
            if (cur.close_ts < now) return true;
            return cur.start_ts <= now && cur.season_id == se.season_id;
        }

        private void StyleCreateButton(RecoveredUiData gp, RecoveredUiTree tree, string node, bool open)
        {
            var bf = tree.Find(node); if (bf == null || open) return; // GuildPeriodicButtonStyle: no abierto = sprite button02 + texto vs_clan_create_game_not_opened
            foreach (var a2 in gp.assets) if (a2.name == "button02" && bf.TryGetComponent<Image>(out var bfi)) { var sp = RecoveredUiBuilder.Asset<Sprite>(gp, a2.id); if (sp != null) bfi.sprite = sp; break; }
            var bft = bf.transform.Find("Text"); if (bft != null && bft.TryGetComponent<Text>(out var bftt)) bftt.text = bftt.text + RecoveredLocalization.Text("vs_clan_create_game_not_opened", "(Closed)");
        }

        // GuildMainDialog.CreateGame -> ShowCreateGuildGameRoomDialog (sin invitado: BaseCreateGameDialog.Refresh(null) deja InviteParent apagado).
        public void ShowCreateGuildGameRoom(string guildId, string from, RecoveredFriendInfo invitee = null)
        {
            if (gcrTree != null) return;
            try
            {
                var gp = RecoveredUiPacks.Load(new RemoteSongFile { md5 = GuildRoomsMd5 });
                if (gp == null) { Debug.LogWarning("[BBPC.GuildRoom] CreateGuildGameRoomDialog: " + RecoveredUiPacks.LastError); return; }
                gcrHolder = Overlay("GuildCreateRoom", 1600);
                gcrTree = BuildDialog(gp, "CreateGuildGameRoomDialog", gcrHolder, 1600);
                EnsureRaycasters(gcrHolder);
                foreach (var go in gcrTree.Objects.Values) if (go != null && (go.name == "Partical" || go.name == "EmoticonComponent" || go.name == "FriendButton")) go.SetActive(false);
                var nrt = gcrTree.Find("Name&Rank"); var ip = gcrTree.Find("InviteParent"); if (ip != null) ip.SetActive(invitee != null);
                if (invitee != null && nrt != null && nrt.transform.parent != null) { var bfi0 = nrt.transform.parent.Find("BFCover/BFIcon"); if (bfi0 != null) { var cb0 = bfi0.GetComponent<RecoveredCoverBinding>() ?? bfi0.gameObject.AddComponent<RecoveredCoverBinding>(); cb0.fitBox = new Vector2(100f, 104f); } BindPlayer(nrt.transform.parent, invitee); var rk = nrt.transform.Find("NameBoxComponent/rankingText"); if (rk != null) rk.gameObject.SetActive(false); } // BaseCreateGameDialog.Refresh(invitado)
                var title = gcrTree.Find("title"); if (title != null && title.TryGetComponent<Text>(out var tt)) tt.text = RecoveredLocalization.Text("create_game_title", "Create Game");
                Wire(gcrTree, "Close", CloseGuildCreateRoom);
                var sv = frontend.Services;
                var wbs = sv.Season != null ? sv.Season.world_boss_entry : null; RecoveredWorldBossEntry wb = wbs != null && wbs.Count > 0 ? wbs[0] : null;
                bool wbOpen = GuildWorldBossOpen(), bfOpen = sv.GetPeriodState(SeasonButton.BossFight).State == PeriodState.Opening, tvOpen = sv.GetPeriodState(SeasonButton.TeamVS).State == PeriodState.Opening;
                Debug.Log("[BBPC.GuildRoom] CreateGuildGameRoomDialog abierta (desde " + from + ") WorldBoss=" + wbOpen + " BossFight=" + bfOpen + " TeamVS=" + tvOpen + " guild_id=" + guildId);
                { var wt = gcrTree.Find("Worldboss"); var wtx = wt != null ? wt.transform.Find("Text") : null; if (wtx != null && wtx.TryGetComponent<Text>(out var wtt)) { bool s16 = sv.Season != null && sv.Season.season_id > 15; wtt.text = RecoveredLocalization.Text(s16 ? "vs_clan_create_game_worldboss_sp_min5players" : "vs_clan_create_game_worldboss_sp", wtt.text); } } // GuildWorldBossButtonTextSelector.OnEnable (S16FeatureOn)
                StyleCreateButton(gp, gcrTree, "Worldboss", wbOpen); StyleCreateButton(gp, gcrTree, "Bossfight", bfOpen); StyleCreateButton(gp, gcrTree, "TeamVS", tvOpen);
                string gq = RecoveredRenameDialog.Quote(guildId);
                Wire(gcrTree, "Worldboss", () =>
                {
                    Debug.Log("[BBPC.GuildRoom] Tracker battle_mode/clan_home/create_game_click_world_boss"); if (!wbOpen || wb == null) return;
                    GuildPost("/beatmusic/battle/worldboss/create", GuildBody("guild_id", gq, "season_id", GuildSeasonId().ToString(), "id", RecoveredRenameDialog.Quote(wb.id), "period_id", RecoveredRenameDialog.Quote(wb.period_id), "play_mode", wb.play_mode.ToString()));
                    GuildInviteLog(invitee, guildId, "{\"season_id\":" + GuildSeasonId() + ",\"id\":" + RecoveredRenameDialog.Quote(wb.id) + ",\"period_id\":" + RecoveredRenameDialog.Quote(wb.period_id) + ",\"play_mode\":" + wb.play_mode + "}", null);
                    Debug.Log("[BBPC.GuildRoom] PushGuildGame (dry-run: no se activa FromGuildGame, no se entra a la sala)");
                    CloseGuildCreateRoom();
                });
                Wire(gcrTree, "Bossfight", () =>
                {
                    Debug.Log("[BBPC.GuildRoom] Tracker battle_mode/clan_home/create_game_click_boss_fight"); if (!bfOpen) return;
                    GuildPost(RecoveredBossFight.RouteCreate, GuildBody("season_id", GuildSeasonId().ToString(), "guild_id", gq));
                    GuildInviteLog(invitee, guildId, null, null);
                    CloseGuildCreateRoom();
                });
                Wire(gcrTree, "TeamVS", () =>
                {
                    Debug.Log("[BBPC.GuildRoom] Tracker battle_mode/clan_home/create_game_click_3v3"); if (!tvOpen) return;
                    ShowGuildFactionChooser(gp, guildId, invitee);
                });
                Wire(gcrTree, "GodSlaying", () => GuildGodSlayingCreate(guildId, invitee));
                Wire(gcrTree, "PrivateRoom", () =>
                {
                    Debug.Log("[BBPC.GuildRoom] Tracker battle_mode/clan_home/create_game_click_private_room");
                    // GameStartInfo.Versus.GuildRoom -> CreatePrivateGame -> OnlineVSGameManager.TryPostCreateGameRoomRequest {client_id, season_id, guild_id}
                    var room = RecoveredPrivateRoom.Current;
                    if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_GUILD_ROOMS_REAL") == "1" && room != null) { room.GuildId = guildId; CloseGuildCreateRoom(); CloseGuild(); room.CreateThen(null); return; }
                    GuildPost(RecoveredReadContracts.RoomCreate, GuildBody("season_id", GuildSeasonId().ToString(), "guild_id", gq));
                    GuildInviteLog(invitee, guildId, null, null);
                    CloseGuildCreateRoom();
                });
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.GuildRoom] CreateGuildGameRoomDialog fallo: " + e); CloseGuildCreateRoom(); }
        }

        // CreateGuildGameRoomDialog.<Start>b__11_4: reliquias actuales (RelicCenter) < SummonEntry.UseRelics[0] -> RelicNotEnoughHintDialog(necesarias, actuales).
        private void GuildGodSlayingCreate(string guildId, RecoveredFriendInfo invitee)
        {
            Debug.Log("[BBPC.GuildRoom] Tracker battle_mode/clan_home/create_game_click_slay_god");
            SeasonRelicData d = null; var se = frontend.Services.Season; try { if (se != null && !string.IsNullOrEmpty(se.raw)) { var env = SongCatalog.Read<SeasonRelicEnv>(se.raw); d = env != null ? env.data : null; } } catch (Exception e) { Debug.LogWarning("[BBPC.GuildRoom] season relics: " + e.Message); }
            var gs = d != null && d.battle_1v1_entry != null && d.battle_1v1_entry.summon_entry != null ? d.battle_1v1_entry.summon_entry.god_slaying : null;
            int need = gs != null && gs.use_relics != null && gs.use_relics.Length > 0 ? gs.use_relics[0] : -1, have = d != null ? d.relics : 0;
            Debug.Log("[BBPC.GuildRoom] GodSlaying reliquias necesarias=" + need + " actuales=" + have);
            if (need < 0) return; // UseRelics vacio: el original lanza (thunk_noreturn), sin entrada de god slaying no hay sala
            if (have < need) { RecoveredRelicNotEnough.Show(frontend, need, have, 1700); return; }
            // POST godslaying/create (dry-run por defecto, ver RecoveredBossFight.OpenGuildGodSlaying) -> sala BossFightPrepare; el dialogo de clan se cierra y vuelve al salir (PushGuildGame).
            CloseGuildCreateRoom(); CloseGuild();
            RecoveredBossFight.OpenGuildGodSlaying(frontend, guildId, () => GuildInviteLog(invitee, guildId, null, null));
        }

        // BossFightManager.ExitGameRoomIfPossible (Ghidra 0x297C184): si la sala es GameStartInfo.BossFight.GuildGodSlayingRoom -> TryPostExitGuildGodSlayingGameRoomRequest (d__170, 0x2988094): POST /beatmusic/battle/godslaying/quit
        // {client_id, season_id, room_id, is_invite:false} (V4:1526 #337; resp {status:1,data:{}} en server_replies4_godslaying_quit.json); el WS del modo se cierra justo antes (V4:1525). Sin sala de godslaying portada (la escena de la sala
        // GOD vs YOU no esta convertida) nadie la llama aun: SIEMPRE dry-run salvo BBPC_GODSLAYING_REAL=1 en Development Build (RecoveredNetPolicy.SendUnverified).
        public const string RouteGodSlayingQuit = "/beatmusic/battle/godslaying/quit";
        public IEnumerator GuildGodSlayingQuit(string roomId)
        {
            string body = GuildBody("season_id", GuildSeasonId().ToString(), "room_id", RecoveredRenameDialog.Quote(roomId), "is_invite", "false");
            if (!RecoveredNetPolicy.SendUnverified("BBPC_GODSLAYING_REAL")) { GuildPost(RouteGodSlayingQuit, body); yield break; }
            Debug.Log("[BBPC.GuildRoom] POST " + RouteGodSlayingQuit + " (REAL, BBPC_GODSLAYING_REAL) body=" + body);
            string resp = null; yield return frontend.Services.PostBossAction(RouteGodSlayingQuit, body, v => resp = v);
            Debug.Log("[BBPC.GuildRoom] godslaying/quit -> " + (resp == null ? "null" : resp.Length > 200 ? resp.Substring(0, 200) : resp));
        }

        // ChooseGuildTeamVSFactionDialog: FactionFirst/FactionSecond -> OnClickFaction -> CreateGuildGameRoomDialog.Dialog_OnClickFaction -> GameStartInfo.TeamVS.GuildRoom(guild, season, period, faction).
        private void ShowGuildFactionChooser(RecoveredUiData gp, string guildId, RecoveredFriendInfo invitee)
        {
            if (gcrFactionTree != null) return;
            gcrFactionTree = BuildDialog(gp, "ChooseGuildTeamVSFactionDialog", gcrHolder, 1610); EnsureRaycasters(gcrHolder);
            Wire(gcrFactionTree, "Close", () => Kill(ref gcrFactionTree));
            string[] tr = { "create_game_click_3v3_select_A", "create_game_click_3v3_select_B" }; string[] nodes = { "FactionFirst", "FactionSecond" };
            for (int i = 0; i < 2; i++)
            {
                int f = i; // Faction.First = 0, Second = 1
                Wire(gcrFactionTree, nodes[i], () =>
                {
                    Debug.Log("[BBPC.GuildRoom] Tracker battle_mode/clan_home/" + tr[f]);
                    var se = frontend.Services.Season;
                    GuildPost("/beatmusic/battle/teamvs/create", GuildBody("guild_id", RecoveredRenameDialog.Quote(guildId), "season_id", GuildSeasonId().ToString(), "faction", f.ToString(), "period_id", RecoveredRenameDialog.Quote(se != null ? se.teamvs_period_id : "")));
                    GuildInviteLog(invitee, guildId, null, "{\"season_id\":" + GuildSeasonId() + ",\"period_id\":" + RecoveredRenameDialog.Quote(se != null ? se.teamvs_period_id : "") + ",\"faction\":" + f + "}");
                    Debug.Log("[BBPC.GuildRoom] PushGuildGame (dry-run)");
                    CloseGuildCreateRoom();
                });
            }
        }

        // GuildMainDialog.JoinGame(playerInfo) / QuickJoinGame: Tracker enter_* segun Status.AppLocation + JoinOnlineGameImpl(token).
        private void GuildJoinGame(RecoveredFriendInfo info, string guildId, bool quick)
        {
            var st = info != null ? info.status : null;
            if (st == null || string.IsNullOrEmpty(st.token))
            {
                if (!quick) return;
                RecoveredTipsDialog.Show(frontend, GuildOverlay(), RecoveredLocalization.Text("vs_clan_main_no_game_create_new", "No game in progress. Create a new one?"), () => { Debug.Log("[BBPC.GuildRoom] Tracker battle_mode/clan_home/no_game_click_create"); ShowCreateGuildGameRoom(guildId, "no_game"); }, null, true, 1500);
                return;
            }
            string ev = st.app_location == 5 ? "enter_private_room_game" : st.app_location == 7 ? "enter_boss_fight_game" : st.app_location == 8 ? "enter_world_boss_game" : st.app_location == 9 ? "enter_3V3_game" : "unknown";
            Debug.Log("[BBPC.GuildRoom] Tracker battle_mode/clan_home/" + ev + " token=" + st.token + " jugadores=" + st.current_players + "/" + st.max_players);
            string tq = RecoveredRenameDialog.Quote(st.token), gq = RecoveredRenameDialog.Quote(guildId), sid = GuildSeasonId().ToString();
            switch (st.app_location)
            {
                case 5: GuildPost(RecoveredReadContracts.RoomJoin, GuildBody("season_id", sid, "room_id", tq)); break;
                case 7: GuildPost(RecoveredBossFight.RouteJoin, GuildBody("season_id", sid, "room_id", tq)); break;
                case 8: { Debug.Log("[BBPC.GuildRoom] PushGuildGame (dry-run)"); var wbs = frontend.Services.Season != null ? frontend.Services.Season.world_boss_entry : null; var wb = wbs != null && wbs.Count > 0 ? wbs[0] : null; GuildPost(RecoveredWorldBoss.RouteJoin, GuildBody("token", tq, "guild_id", gq, "season_id", sid, "id", RecoveredRenameDialog.Quote(wb != null ? wb.id : ""), "period_id", RecoveredRenameDialog.Quote(wb != null ? wb.period_id : ""), "play_mode", (wb != null ? wb.play_mode : 0).ToString())); break; }
                case 9: Debug.Log("[BBPC.GuildRoom] PushGuildGame (dry-run)"); GuildPost("/beatmusic/battle/teamvs/join", GuildBody("guild_id", gq, "season_id", sid, "period_id", RecoveredRenameDialog.Quote(frontend.Services.Season != null ? frontend.Services.Season.teamvs_period_id : ""), "faction", (st.faction ?? 0).ToString(), "token", tq)); break;
                case 12: GuildPost("/beatmusic/battle/godslaying/join", GuildBody("season_id", sid, "room_id", tq)); break;
                default: Debug.Log("[BBPC.GuildRoom] AppLocation " + st.app_location + " sin CreateStartInfo (como el original: no se une)"); break;
            }
        }

        // RoomFirstStatusComparer.Compare (Ghidra 0x2BB357C), exacto: 1) sala llena (status != null y max<=current); 2) GetAppLocationEX (null=-32768; 5,7,8,9,12 -> 10001,10003,10004,10002,10005 (tabla de libil2cpp 0x11a5668); otros = valor);
        // 3) tiene PlayerInfo; 4) GameState; 5) offline(0): active_ts, si no VSRankModel.IsBetter (rank,level,star: devuelve -1 si x es mejor) y luego nombre (string.CompareTo).
        private static int LocEx(RecoveredGuildGameStatus st)
        {
            if (st == null) return -32768; int l = st.app_location;
            return l == 5 ? 10001 : l == 7 ? 10003 : l == 8 ? 10004 : l == 9 ? 10002 : l == 12 ? 10005 : l;
        }
        private static int RoomFirstCompare(RecoveredFriendInfo x, RecoveredFriendInfo y)
        {
            if (x == null || y == null) return x == y ? 0 : (x != null ? 1 : -1);
            int c = (x.status != null && x.status.max_players <= x.status.current_players ? 1 : 0).CompareTo(y.status != null && y.status.current_players >= y.status.max_players ? 1 : 0); if (c != 0) return c;
            c = LocEx(x.status).CompareTo(LocEx(y.status)); if (c != 0) return c;
            c = (x.user != null ? 1 : 0).CompareTo(y.user != null ? 1 : 0); if (c != 0) return c;
            if (x.user == null || y.user == null) return 0;
            c = x.game_state.CompareTo(y.game_state); if (c != 0) return c;
            if (x.game_state == 0) return x.active_ts.CompareTo(y.active_ts);
            var rx = x.rank_info ?? new RecoveredFriendRank(); var ry = y.rank_info ?? new RecoveredFriendRank();
            if (rx.rank != ry.rank) return ry.rank < rx.rank ? -1 : 1;
            if (rx.level != ry.level) return rx.level < ry.level ? -1 : 1;
            if (rx.star != ry.star) return ry.star < rx.star ? -1 : 1;
            return string.CompareOrdinal(x.user.screen_name ?? "", y.user.screen_name ?? "");
        }
        // QuickJoinGame: Where(jugador != yo) + OrderByDescending(RoomFirstStatusComparer) + FirstOrDefault.
        private void GuildQuickJoin(string guildId)
        {
            string me = frontend.Services.Identity != null ? frontend.Services.Identity.Auid : null;
            RecoveredFriendInfo pick = null;
            foreach (var m in mainMembers ?? new List<RecoveredFriendInfo>()) { if (m == null || m.user == null || m.user.auid == me) continue; if (pick == null || RoomFirstCompare(m, pick) > 0) pick = m; }
            GuildJoinGame(pick, guildId, true);
        }
    }
}
