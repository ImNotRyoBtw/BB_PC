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
        private RecoveredUiTree invTree; private Transform invHolder; private bool invOpening;
        public bool InvitationOpen { get { return invTree != null || invOpening; } }

        public void OpenGameInvitation() { if (!InvitationOpen) StartCoroutine(OpenInvitation()); }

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
                invHolder = Overlay("GameInvitation", 1500);
                invTree = BuildDialog(ip, "GameInvitationDialog", invHolder, 1500);
                var cvo = invTree.Find("Canvas"); if (cvo != null && cvo.TryGetComponent<Canvas>(out var c2)) { c2.overrideSorting = true; c2.sortingOrder = 1500; }
                EnsureRaycasters(invHolder);
                Wire(invTree, "CloseButton", CloseInvitation);
                var gt = invTree.Find("GuildTab"); if (gt != null) gt.SetActive(false);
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
            if (dryRunSocial) { Debug.Log("[BBPC.Friends] invitacion de sala (dry-run, no enviada) a " + id + " refer_type=" + refer); return; }
            string cid = ws.SendFriendGameInvite(id, refer);
            Debug.Log("[BBPC.Friends] invitacion de sala enviada a " + id + " refer_type=" + refer + " client_id=" + cid);
        }

        private void CloseInvitation() { Kill(ref invTree); if (invHolder != null) Destroy(invHolder.gameObject); invHolder = null; }
    }
}
