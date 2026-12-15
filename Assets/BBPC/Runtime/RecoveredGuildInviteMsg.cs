using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // GuildInvitationMessageDialog (pack guilddialog, escena GuildInvitationMessageDialog): invitacion de clan recibida por WS 803 GuildInviteNotification, payload {invitation:{guild,player,ts}}.
    // Original AppManager._StartSubscribeWSAppFriendEvents_b__21_? (0x2C6C1xx): solo si CanShowPopup -> DialogTool.CreateGuildInvitationMessageDialog(model) -> Refresh (0x2BC00D8):
    //   NameRankComponent.RefreshUI(invitation.player); messageLabel = I18N TextWithArgs("vs_clan_message_invite", [invitation.guild.guild_name]); guildName = guild.guild_name.
    // Confirm = OnApply (d__3): GuildHelper.PostProcessInvite(reply 1) y SafeShowGuildDialog (abre el clan). Cancel = OnCancel: PostProcessInvite(reply 2) + Dismiss.
    // POST /beatmusic/guild/invite/process {client_id, target:{guild_id,source_id}, reply} (GuildHelper._PostProcessInviteImpl_d__30): igual que la lista de invitaciones pendientes, SOLO log (no se envia).
    // MoreButton (ignoreButton -> BlockRequestDialog.SetGuild) no portado: oculto, como en FriendRelationApplyDialog.
    public sealed partial class RecoveredFriendsDialog
    {
        private RecoveredUiTree gInvMsgTree; private Transform gInvMsgHolder;

        private void OnGuildInviteWs(string payload)
        {
            if (RecoveredWebSocket.AppLocationValue >= 1) { Debug.Log("[BBPC.Guild] 803 ignorado: CanShowPopup=false (app_location=" + RecoveredWebSocket.AppLocationValue + ")"); return; }
            if (gInvMsgTree != null) { Debug.Log("[BBPC.Guild] 803 ignorado: ya hay una invitacion abierta"); return; }
            string rest; string inv = ObjectOf(payload ?? "", "invitation", out rest);
            if (inv == null) { Debug.LogWarning("[BBPC.Guild] 803 sin invitation; ignorado"); return; }
            RecoveredGuildInviteRow row = null; try { row = SongCatalog.Read<RecoveredGuildInviteRow>(inv); } catch (Exception e) { Debug.LogWarning("[BBPC.Guild] 803 ilegible: " + e.Message); }
            if (row == null || row.guild == null || row.player == null || row.player.user == null) { Debug.LogWarning("[BBPC.Guild] 803 sin guild/player; ignorado"); return; }
            ShowGuildInviteMsg(row);
        }

        private void ShowGuildInviteMsg(RecoveredGuildInviteRow row)
        {
            try
            {
                if (!GuildLoadPack()) return;
                gInvMsgHolder = Overlay("GuildInviteMsg", 2090);
                gInvMsgTree = BuildDialog(guildPack, "GuildInvitationMessageDialog", gInvMsgHolder, 2090);
                string gname = row.guild.guild_name ?? "", gid = row.guild.guild_id, src = row.player.user.player_id ?? row.player.user.auid;
                var nr = gInvMsgTree.Find("Name&Rank"); if (nr != null && nr.transform.parent != null) BindPlayer(nr.transform.parent, row.player);
                var mt = gInvMsgTree.Find("MessageText"); if (mt != null && mt.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("vs_clan_message_invite", "_$$_ invites you to join their clan").Replace("_$$_", gname);
                var gn = gInvMsgTree.Find("GuildName"); if (gn != null && gn.TryGetComponent<Text>(out var gt)) gt.text = gname;
                var more = gInvMsgTree.Find("MoreButton"); if (more != null) more.SetActive(false);
                RecoveredSoundManager.PlayOneShot("SE_Up_Star"); // BasePlayerMessageDialog.Show
                Wire(gInvMsgTree, "ConfirmButton", () => { CloseGuildInviteMsg(); GuildInviteProcess(gid, src, 1); OpenGuild(); });
                Wire(gInvMsgTree, "CancelButton", () => { CloseGuildInviteMsg(); GuildInviteProcess(gid, src, 2); });
                Wire(gInvMsgTree, "Close", CloseGuildInviteMsg);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Guild] GuildInvitationMessageDialog fallo: " + e); CloseGuildInviteMsg(); return; }
            Debug.Log("[BBPC.Guild] 803 invitacion de clan \"" + row.guild.guild_name + "\" de " + row.player.user.screen_name);
        }

        private static void GuildInviteProcess(string guildId, string sourceId, int reply)
        {
            Debug.Log("[BBPC.Guild] Tracker " + (reply == 1 ? "click_accept" : "click_reject") + "; POST guild/invite/process (dry-run, NO enviado) {\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"target\":{\"guild_id\":\"" + guildId + "\",\"source_id\":\"" + sourceId + "\"},\"reply\":" + reply + "}");
        }

        private void CloseGuildInviteMsg() { Kill(ref gInvMsgTree); if (gInvMsgHolder != null) Destroy(gInvMsgHolder.gameObject); gInvMsgHolder = null; }
    }
}
