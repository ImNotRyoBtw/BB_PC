using System;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Notificaciones del WS de app sin pantalla propia (AppManager._StartSubscribeWSAppFriendEvents y LikeNotificationManager.SubscribeLikeReceiveEvent).
    //  * 807 GuildApplyApprovedNotification {player:PlayerInfoModel}: AppManager b__21_1 (0x2C6C0xx): solo si CanShowPopup -> CreateAlertDialog(TextWithArgs("vs_clan_message_apply_approved", [player.guild.guild_name])), OK sin accion.
    //    CanShowPopup = CurrentAppLocation < 1 (pestanas) && !BlockFriendInvite && !OnlineGameHelper en juego && sin WaitingForDuelReplyDialog.
    //  * 959 GlobalLikeResponse {source,target:PlayerInfoModel}: LikeNotificationManager.ShowLikeDialogIfReady(from,to) -> SE_Like_Tap si yo no soy el emisor + ToastMessageManager.ShowLiked.
    public static class RecoveredWsNotices
    {
        public sealed class Info { public RecoveredServerUser user; public RecoveredBattleRank rank_info; public Guild guild; }
        public sealed class Guild { public string guild_id, guild_name; }
        public sealed class ApprovedPayload { public Info player; }
        public sealed class LikePayload { public Info source, target; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            RecoveredWebSocket.GuildApplyApproved -= OnGuildApproved; RecoveredWebSocket.GuildApplyApproved += OnGuildApproved;
            RecoveredWebSocket.GlobalLikeReceived -= OnLike; RecoveredWebSocket.GlobalLikeReceived += OnLike;
        }

        private static void OnGuildApproved(string payload)
        {
            if (RecoveredWebSocket.AppLocationValue >= 1) { Debug.Log("[BBPC.WS] 807 ignorado: CanShowPopup=false (app_location=" + RecoveredWebSocket.AppLocationValue + ")"); return; }
            var fe = UnityEngine.Object.FindObjectOfType<RecoveredFrontend>(); if (fe == null) return;
            ApprovedPayload p = null; try { p = SongCatalog.Read<ApprovedPayload>(payload); } catch (Exception e) { Debug.LogWarning("[BBPC.WS] 807 ilegible: " + e.Message); }
            string gname = p != null && p.player != null && p.player.guild != null && p.player.guild.guild_name != null ? p.player.guild.guild_name : "";
            string msg = RecoveredLocalization.Text("vs_clan_message_apply_approved", "You're approved to join _$$_").Replace("_$$_", gname);
            Debug.Log("[BBPC.WS] 807 GuildApplyApproved: alerta \"" + msg + "\"");
            RecoveredTipsDialog.Show(fe, fe.transform, msg, null, null, false, 2200);
        }

        private static void OnLike(string payload)
        {
            var fe = UnityEngine.Object.FindObjectOfType<RecoveredFrontend>(); if (fe == null) return;
            if (fe.PlayRoom != null && fe.PlayRoom.State != RecoveredPlayState.Closed) { Debug.Log("[BBPC.WS] 959 ignorado: partida en curso"); return; } // LikeNotificationManager.BlockLike
            LikePayload p = null; try { p = SongCatalog.Read<LikePayload>(payload); } catch (Exception e) { Debug.LogWarning("[BBPC.WS] 959 ilegible: " + e.Message); }
            if (p == null || p.source == null || p.target == null || p.source.user == null || p.target.user == null) { Debug.LogWarning("[BBPC.WS] 959 sin source/target"); return; }
            string self = fe.Services != null && fe.Services.Identity != null ? fe.Services.Identity.Auid : null;
            if (self != p.source.user.auid) RecoveredSoundManager.PlayOneShot("SE_Like_Tap");
            Debug.Log("[BBPC.WS] 959 GlobalLike " + p.source.user.screen_name + " -> " + p.target.user.screen_name);
            RecoveredToast.ShowLiked(fe, p.source.user, p.source.rank_info, p.target.user, p.target.rank_info);
        }
    }
}
