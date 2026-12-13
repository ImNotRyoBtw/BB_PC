using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Boton "+" de la sala privada: BattleStatePresenter.<Awake>b__13_1 -> Tracker battle_mode/private_room/click_invite_friend -> GameInvitationDialog (bundle guilddialog, prefab
    // GameInvitationDialog: Tab Guild/Friends, FriendPanel = FriendGameInvitationPanel con FriendsScrollView; GuildPanel = GuildGameInvitationPanel).
    // FriendsScrollView en modo invitacion: recientes (AddFriendCell, refer_type 2) + amigos en linea (BuddyListCell con hasInvite: ApplyButton "Invite" visible si idle, InviteGameButton y MoreButton ocultos; refer_type 1)
    // -> FriendManager.WSSendFriendGameInvite (950 con el token de la sala) + toast have_invited_friend. La pestana de clan no esta portada (sin datos de clan en el port): se oculta.
    public sealed partial class RecoveredFriendsDialog
    {
        private const string GuildDialogMd5 = "b0e20404523d34863f22dab5efa1ec46";
        private RecoveredUiTree invTree; private Transform invHolder; private bool invOpening; private RecoveredUiData invPack; private List<RecoveredFriendInfo> guildMembers; private int guildShown; private bool guildTabOn;
        public bool InvitationOpen { get { return invTree != null || invOpening; } }

        public bool InviteSendDry; // BossFight: invitacion 950 sin verificar con ese modo -> solo log (dry-run)
        public void OpenGameInvitation(bool dry = false) { if (!InvitationOpen) { InviteSendDry = dry; StartCoroutine(OpenInvitation()); } }

        private IEnumerator OpenInvitation()
        {
            invOpening = true; invitedPlayers.Clear(); // FriendsHelper.ClearPlayers al abrir (el boton no queda en Invited entre aperturas)
            Debug.Log("[BBPC.Friends] Tracker battle_mode/private_room/click_invite_friend");
            RecoveredUiData ip = null; RecoveredFriendListData data = null; bool done = false;
            try
            {
                if (pack == null) pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                ip = RecoveredUiPacks.Load(new RemoteSongFile { md5 = GuildDialogMd5 });
                if (pack == null || ip == null) { Debug.LogWarning("[BBPC.Friends] GameInvitationDialog: " + RecoveredUiPacks.LastError); invOpening = false; yield break; }
                invPack = ip; guildMembers = null; guildShown = 0; guildTabOn = false;
                invHolder = Overlay("GameInvitation", 1500);
                invTree = BuildDialog(ip, "GameInvitationDialog", invHolder, 1500);
                var cvo = invTree.Find("Canvas"); if (cvo != null && cvo.TryGetComponent<Canvas>(out var c2)) { c2.overrideSorting = true; c2.sortingOrder = 1500; }
                EnsureRaycasters(invHolder);
                Wire(invTree, "CloseButton", CloseInvitation);
                var gt = invTree.Find("GuildTab"); if (gt != null) gt.SetActive(false); // aparece al confirmar clan (SetupGuildTab)
                var gp = invTree.Find("GuildPanel"); if (gp != null) gp.SetActive(false);
                var fp = invTree.Find("FriendPanel"); if (fp != null) fp.SetActive(true);
                var nf = invTree.Find("NoFriends"); if (nf != null) nf.SetActive(false);
                // Viewport = [Content, BgImage]: BgImage (Image con raycast, ultimo hijo) quedaba ENCIMA de las celdas y se comia todos los clics; va detras (fondo de la lista).
                if (fp != null) foreach (var vp in fp.GetComponentsInChildren<ScrollRect>(true)) if (vp.viewport != null) { var bgi = vp.viewport.Find("BgImage"); if (bgi != null) bgi.SetAsFirstSibling(); }
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] GameInvitationDialog fallo: " + e); CloseInvitation(); invOpening = false; yield break; }
            yield return frontend.Services.FetchFriendList("", d => { data = d; done = true; });
            invOpening = false;
            if (!done || data == null || invTree == null) { Debug.LogWarning("[BBPC.Friends] invitacion: friend/list sin respuesta"); yield break; }
            try { FillInvitation(data); EnsureRaycasters(invHolder); }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] invitacion: lista fallo: " + e); }
            yield return SetupGuildTab();
        }

        private void FillInvitation(RecoveredFriendListData data)
        {
            var fpanel = invTree.Find("FriendPanel"); var sr = fpanel != null ? fpanel.GetComponentInChildren<ScrollRect>(true) : null; if (sr == null) { Debug.LogWarning("[BBPC.Friends] invitacion: sin ScrollRect"); return; }
            ConfigureScrollRect(sr);
            var all = SortByState(new List<RecoveredFriendInfo>(data.friends ?? new RecoveredFriendInfo[0]));
            if (dryRunSocial) foreach (var f0 in all) f0.game_state = 1; // dry-run (pruebas): amigos como libres para ver el boton Invite
            var online = dryRunSocial ? all : all.FindAll(f => f.game_state != 0); // dry-run (pruebas): todos los amigos como en linea
            var ids = new HashSet<string>(); foreach (var f in all) if (f.user != null) ids.Add(f.user.player_id ?? f.user.auid);
            var recents = new List<RecoveredFriendRequest>();
            if (data.recent_players != null) foreach (var r in data.recent_players) if (r != null && r.player != null && r.player.user != null && r.player.relation != 1 && !ids.Contains(r.player.user.player_id ?? r.player.user.auid)) recents.Add(r);
            if (recents.Count > 0)
            {
                var title = NewCell("FriendsTitleCell", sr.content);
                if (title != null) { var tt = title.Find("BgImage/TitleText"); if (tt != null && tt.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("recently_player", "Recently Played With"); var bc = title.Find("ButtonCell"); if (bc != null) bc.gameObject.SetActive(false); }
                foreach (var r in recents)
                {
                    var cell = NewCell("AddFriendCell", sr.content); if (cell == null) continue;
                    BindPlayer(cell, r.player); BindAddCell(cell, r, true);
                    var ab = cell.Find("StatusButtonElement/StatusCell/ApplyButton"); if (ab != null) { ab.gameObject.SetActive(true); var tx = ab.Find("Text"); if (tx != null && tx.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("invite_friend", "Invite"); }
                    var at = cell.Find("StatusButtonElement/StatusCell/ApplyText"); if (at != null) at.gameObject.SetActive(false);
                    var player = r.player; var c = cell;
                    WireButton(cell, "StatusButtonElement/StatusCell/ApplyButton", () => SendRoomInvite(player, 2, c));
                    if (IsInvited(r.player)) MarkInvited(cell);
                }
            }
            var title2 = NewCell("FriendsTitleCell", sr.content);
            if (title2 != null) { var tt = title2.Find("BgImage/TitleText"); if (tt != null && tt.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("online_friends", "Online friend(s): ") + online.Count; var bc = title2.Find("ButtonCell"); if (bc != null) bc.gameObject.SetActive(false); }
            foreach (var info in online)
            {
                var cell = NewCell("BuddyListCell", sr.content); if (cell == null) continue;
                BindPlayer(cell, info); BindBuddyState(cell, info);
                // BuddyListCellDisplay.RefreshData(hasInvite=true): ApplyButton (Invite) activo, InviteGameButton y MoreButton ocultos.
                var ib = cell.Find("StatusButtonElement/StatusCell/InviteButton"); if (ib != null) ib.gameObject.SetActive(false);
                var mb = cell.Find("MoreButton"); if (mb != null) mb.gameObject.SetActive(false);
                var ab = cell.Find("StatusButtonElement/StatusCell/ApplyButton");
                if (ab != null) { ab.gameObject.SetActive(true); var tx = ab.Find("Text"); if (tx != null && tx.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("invite_friend", "Invite"); }
                var captured = info; var c = cell;
                WireButton(cell, "StatusButtonElement/StatusCell/ApplyButton", () => SendRoomInvite(captured, 1, c));
                if (IsInvited(info)) MarkInvited(cell);
            }
            var nf = invTree.Find("NoFriends"); if (nf != null) nf.SetActive(online.Count == 0 && recents.Count == 0);
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
            Debug.Log("[BBPC.Friends] GameInvitationDialog: recientes=" + recents.Count + " amigos en linea=" + online.Count);
        }

        // ---- Pestana Clan (GuildGameInvitationPanel): miembros reales de GET guild/detail ("full" = jugadores con game_state; info.current_player_count/max_player_count). La pestana solo aparece si hay clan.
        // GuildGameInvitationPlayerInfoCell.Refresh: boton InviteGame solo si el jugador esta Idle (game_state 1) y no invitado; hasInvited si ya invitado. GuildDuty: Leader 10, ViceLeader 8.
        private IEnumerator SetupGuildTab()
        {
            var prof = frontend.Account != null && frontend.Account.ServerProfile != null ? frontend.Account.ServerProfile.user : null; string gid = prof != null ? (prof.guild != null ? prof.guild.guild_id : prof.guild_id) : null;
            string body = null;
            if (string.IsNullOrEmpty(gid))
            {
                // Solo dry-run (pruebas): respuesta real grabada de guild/detail (LOG_NET_v3, cuenta con clan) en StreamingAssets/Recovered606/Sim.
                string sim = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/guild_detail.json");
                if (dryRunSocial && System.IO.File.Exists(sim)) { body = System.IO.File.ReadAllText(sim); Debug.Log("[BBPC.Friends] guild/detail SIMULADO (dry-run, respuesta grabada)"); }
                else { Debug.Log("[BBPC.Friends] sin clan en el perfil: pestana de clan oculta"); yield break; }
            }
            else yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildDetail, b => body = b, new Dictionary<string, string> { { "guild_id", gid }, { "vtag", "" } }); // GuildHelper.GetDetailImpl: GET guild/detail {guild_id, vtag}
            if (invTree == null) yield break;
            if (body == null) { Debug.Log("[BBPC.Friends] guild/detail sin respuesta: pestana de clan oculta"); yield break; }
            try
            {
                int fi = body.IndexOf("\"full\"", StringComparison.Ordinal); int a = fi < 0 ? -1 : body.IndexOf('[', fi); if (a < 0) { Debug.Log("[BBPC.Friends] guild/detail sin full: sin clan"); yield break; }
                int depth = 0, b2 = -1; bool str = false;
                for (int k = a; k < body.Length; k++) { char c = body[k]; if (str) { if (c == '\\') k++; else if (c == '"') str = false; continue; } if (c == '"') str = true; else if (c == '[') depth++; else if (c == ']' && --depth == 0) { b2 = k; break; } }
                if (b2 < 0) yield break;
                string rest = body.Substring(a, b2 - a + 1); var pl = new List<string>();
                for (;;) { string pj = ObjectOf(rest, "player", out rest); if (pj == null) break; pl.Add(pj); }
                var d = RecoveredReadContracts.ReadFriendList("{\"status\":1,\"data\":{\"friends\":[" + string.Join(",", pl.ToArray()) + "]}}");
                if (d == null || d.friends == null || d.friends.Length == 0) yield break;
                guildMembers = SortByState(new List<RecoveredFriendInfo>(d.friends)); guildShown = 0;
                string r2; string info = ObjectOf(body, "info", out r2); long cur = LongOf(info, "current_player_count"), max = LongOf(info, "max_player_count");
                var gp = invTree.Find("GuildPanel"); var gt = invTree.Find("GuildTab"); var ft = invTree.Find("FriendsTab");
                if (gp == null || gt == null || ft == null) yield break;
                var mt = gp.transform.Find("membersTitle/bg/MembersText"); if (mt != null && mt.TryGetComponent<Text>(out var mtx)) mtx.text = RecoveredLocalization.Text("vs_clan_main_members", "_$$_ Players").Replace("_$$_", cur + "/" + max);
                var sv = gp.transform.Find("Players/Scroll View") as RectTransform;
                if (sv != null) { sv.anchorMin = Vector2.zero; sv.anchorMax = Vector2.one; sv.offsetMin = new Vector2(-20f + 0f, 10f); sv.offsetMax = new Vector2(-20f, -10f); sv.offsetMin = new Vector2(20f, 10f); sv.offsetMax = new Vector2(-20f, -10f); }
                guildTabOn = true; gt.SetActive(true);
                Wire(invTree, "GuildTab", () => SelectInviteTab(true)); Wire(invTree, "FriendsTab", () => SelectInviteTab(false));
                SelectInviteTab(false);
                Debug.Log("[BBPC.Friends] pestana de clan: miembros=" + guildMembers.Count + " " + cur + "/" + max);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] pestana de clan fallo: " + e); }
        }

        // GameInvitationTabButton.SetSelected: selectedSprite/unselectedSprite + selectedColor (1,.906,.204) / unselectedColor (.137,.129,.341) del texto.
        private void SelectInviteTab(bool guild)
        {
            if (invTree == null) return;
            var fp = invTree.Find("FriendPanel"); var gp = invTree.Find("GuildPanel"); if (fp != null) fp.SetActive(!guild); if (gp != null) gp.SetActive(guild);
            Action<string, bool, string, string> paint = (n, sel, selSprite, unSprite) =>
            {
                var go = invTree.Find(n); if (go == null) return;
                if (go.TryGetComponent<Image>(out var im)) foreach (var a in invPack.assets) if (a.name == (sel ? selSprite : unSprite)) { var sp = RecoveredUiBuilder.Asset<Sprite>(invPack, a.id); if (sp != null) im.sprite = sp; break; }
                // selectedColor (1,.906,.204) / unselectedColor (.137,.129,.341): no se aplican al Text (quedaba ilegible); su destino (UIShadow/outline) no esta resuelto -> pendiente.
            };
            paint("GuildTab", guild, "renwubiaoqian2-x", "renwubiaoqian2-w"); paint("FriendsTab", !guild, "renwubiaoqian1-x", "rwubiaoqian1-w");
            if (guild && guildShown == 0) AppendGuildMembers();
        }

        // GuildGameInvitationPanel.SendInvite -> Tracker invite_clan_sent -> FriendManager.WSSendGuildGameInvite (Ghidra d__26): WS 950 (0x3b6) WSPayloadClientFriendEventModel
        // {player_id, app_location, game_location, token, refer_type = ReferType.Guild (3)}; guild_id/WorldBoss/TeamVS solo para partidas de clan (IGuildGame): una sala privada no los lleva.
        private void SendGuildInvite(RecoveredFriendInfo info, Transform cell)
        {
            var ws = RecoveredWebSocket.Instance; string id = PlayerIdOf(info);
            Debug.Log("[BBPC.Friends] Tracker battle_mode/private_room/invite_clan_sent id=" + id);
            if (ws == null || string.IsNullOrEmpty(id)) return;
            invitedPlayers.Add(id);
            var hi = cell != null ? cell.Find("hasInvited") : null; if (hi != null) hi.gameObject.SetActive(true); var ib = cell != null ? cell.Find("InviteGame") : null; if (ib != null) ib.gameObject.SetActive(false);
            if (dryRunSocial || InviteSendDry) { Debug.Log("[BBPC.Friends] invitacion de clan (dry-run, no enviada) a " + id + " refer_type=3"); return; }
            string cid = ws.SendFriendGameInvite(id, 3); Debug.Log("[BBPC.Friends] invitacion de clan enviada a " + id + " refer_type=3 client_id=" + cid);
        }

        private void AppendGuildMembers()
        {
            if (guildMembers == null || (invTree == null && clanSr == null)) return;
            var gp = invTree != null ? invTree.Find("GuildPanel") : null; var sr = clanSr != null ? clanSr : (gp != null ? gp.GetComponentInChildren<ScrollRect>(true) : null); if (sr == null) return; // clanSr: dialogo "Clan Call" (RecoveredClanCall)
            ConfigureScrollRect(sr);
            sr.onValueChanged.RemoveAllListeners(); sr.onValueChanged.AddListener(_ => { if (sr.verticalNormalizedPosition < .15f && guildShown < guildMembers.Count) AppendGuildMembers(); });
            var scene = Array.Find(invPack.scenes, x => x.name == "GuildGameInvitationPlayerInfoCell"); if (scene == null) { Debug.LogWarning("[BBPC.Friends] celda de clan ausente"); return; }
            string me = frontend.Services.Identity != null ? frontend.Services.Identity.Auid : null;
            int end = Math.Min(guildMembers.Count, guildShown + Batch);
            for (; guildShown < end; guildShown++)
            {
                var info = guildMembers[guildShown];
                var ct = RecoveredUiBuilder.Build(invPack, scene, sr.content, frontend.PortraitCamera); var cellGo = ct.Find("GuildGameInvitationPlayerInfoCell"); if (cellGo == null) { UnityEngine.Object.Destroy(ct.Root); continue; }
                cellGo.transform.SetParent(sr.content, false); UnityEngine.Object.Destroy(ct.Root);
                foreach (var g in ct.Objects.Values) if (g != null && (g.name == "Partical" || g.name == "EmoticonComponent" || g.name == "FriendButton" || g.name == "RankEffectController")) g.SetActive(false);
                var cell = cellGo.transform; var gpi = cell.Find("GuildPlayerInfo"); if (gpi == null) continue;
                var bfi = gpi.Find("BFCover/BFIcon"); if (bfi != null) { var cb = bfi.GetComponent<RecoveredCoverBinding>() ?? bfi.gameObject.AddComponent<RecoveredCoverBinding>(); cb.fitBox = new Vector2(100f, 104f); } // GuildPlayerDetailComponent.referencedSize (typetree)
                BindPlayer(gpi, info);
                int duty = info.user != null && info.user.guild != null ? info.user.guild.guild_duty : 0; // GuildDuty: Leader 10, ViceLeader 8
                var lm = gpi.Find("Leader"); if (lm != null) lm.gameObject.SetActive(duty == 10); var vm = gpi.Find("ViceLeader"); if (vm != null) vm.gameObject.SetActive(duty == 8);
                bool isMe = me != null && info.user != null && info.user.auid == me; var ym = gpi.Find("You"); if (ym != null) ym.gameObject.SetActive(isMe);
                bool offline = info.game_state == 0; string txt = GameStateText(info);
                var st = gpi.Find("Status"); if (st != null) { st.gameObject.SetActive(!offline); if (st.TryGetComponent<Text>(out var t1)) t1.text = txt; }
                var so = gpi.Find("OfflineStatus"); if (so != null) { so.gameObject.SetActive(offline); if (so.TryGetComponent<Text>(out var t2)) t2.text = txt; }
                bool invited = IsInvited(info), canInvite = info.game_state == 1 && !invited && !isMe;
                var hi = cell.Find("hasInvited"); if (hi != null) hi.gameObject.SetActive(invited);
                var ib = cell.Find("InviteGame"); if (ib != null) { ib.gameObject.SetActive(canInvite); var cap = info; var cc = cell; WireButton(cell, "InviteGame", () => SendGuildInvite(cap, cc)); }
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
        }

        // FriendsHelper.AddInvitedPlayer / IsInvited (se vacia con FriendsHelper.ClearPlayers al abrir FriendsDialog).
        private static readonly HashSet<string> invitedPlayers = new HashSet<string>();
        private static string PlayerIdOf(RecoveredFriendInfo i) { return i != null && i.user != null ? i.user.player_id : null; }
        private static bool IsInvited(RecoveredFriendInfo i) { var id = PlayerIdOf(i); return id != null && invitedPlayers.Contains(id); }
        // BuddyListCellDisplay/AddFriendCellEventHandler._SendInvite: ApplyButton oculto y ApplyText = have_invited_friend.
        private static void MarkInvited(Transform cell)
        {
            var ab = cell.Find("StatusButtonElement/StatusCell/ApplyButton"); if (ab != null) ab.gameObject.SetActive(false);
            var at = cell.Find("StatusButtonElement/StatusCell/ApplyText");
            if (at != null) { at.gameObject.SetActive(true); if (at.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("have_invited_friend", "Invited"); }
        }
        // Los Canvas anidados del prefab necesitan su propio GraphicRaycaster para recibir clics.
        private static void EnsureRaycasters(Transform root)
        {
            foreach (var cv in root.GetComponentsInChildren<Canvas>(true)) if (cv.GetComponent<GraphicRaycaster>() == null) cv.gameObject.AddComponent<GraphicRaycaster>();
        }

        // 950 con el token de la sala (RecoveredWebSocket.LocationToken). Solo por clic del usuario.
        // Original (_SendInvite): Tracker invite_friend_sent, AddInvitedPlayer, oculta el boton, WSSendFriendGameInvite(refer 1).
        private void SendRoomInvite(RecoveredFriendInfo info, int refer, Transform cell)
        {
            var ws = RecoveredWebSocket.Instance; string id = PlayerIdOf(info);
            Debug.Log("[BBPC.Friends] invitar a sala: click id=" + id + " refer_type=" + refer);
            if (ws == null || string.IsNullOrEmpty(id)) { Debug.LogWarning("[BBPC.Friends] invitar (sala): sin WS o sin player_id"); return; }
            invitedPlayers.Add(id); if (cell != null) MarkInvited(cell);
            if (dryRunSocial || InviteSendDry) { Debug.Log("[BBPC.Friends] invitacion de sala (dry-run, no enviada) a " + id + " refer_type=" + refer); return; }
            string cid = ws.SendFriendGameInvite(id, refer);
            Debug.Log("[BBPC.Friends] invitacion de sala enviada a " + id + " refer_type=" + refer + " client_id=" + cid);
        }

        private void CloseInvitation() { Kill(ref invTree); if (invHolder != null) Destroy(invHolder.gameObject); invHolder = null; }
    }
}
