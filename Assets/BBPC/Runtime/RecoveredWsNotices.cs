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

        // DialogTool.CreateErrorDialog (0x2DF2xxx) para WSCommonErrorException: msg del servidor si no esta vacio; si no, por err_code (WSErrorCode): 1 vs_room_has_left, 3 vs_room_not_exist,
        // 4 vs_room_is_playing, 11 vs_start_game_fail; 18 (MatchSuspensionPenalty) = "vs_suspension_penalty " + mm:ss (no portado: sin extra_info); otro -> "vs_network_error code:N".
        public static string CommonErrorText(int errCode, string msg)
        {
            if (!string.IsNullOrEmpty(msg)) return msg;
            switch (errCode)
            {
                case 1: return RecoveredLocalization.Text("vs_room_has_left", "The room has been left");
                case 3: return RecoveredLocalization.Text("vs_room_not_exist", "The room does not exist");
                case 4: return RecoveredLocalization.Text("vs_room_is_playing", "The room is playing");
                case 11: return RecoveredLocalization.Text("vs_start_game_fail", "Failed to start the game");
                default: return RecoveredLocalization.Text("vs_network_error", "Network error") + " code:" + (errCode != 0 ? errCode.ToString() : "");
            }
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
            if (fe.PlayRoom != null && fe.PlayRoom.State != RecoveredPlayState.Closed && RecoveredVsSocial.Current == null) { Debug.Log("[BBPC.WS] 959 ignorado: partida en curso"); return; } // LikeNotificationManager.BlockLike
            LikePayload p = null; try { p = SongCatalog.Read<LikePayload>(payload); } catch (Exception e) { Debug.LogWarning("[BBPC.WS] 959 ilegible: " + e.Message); }
            if (p == null || p.source == null || p.target == null || p.source.user == null || p.target.user == null) { Debug.LogWarning("[BBPC.WS] 959 sin source/target"); return; }
            string self = fe.Services != null && fe.Services.Identity != null ? fe.Services.Identity.Auid : null;
            if (self != p.source.user.auid) RecoveredSoundManager.PlayOneShot("SE_Like_Tap");
            Debug.Log("[BBPC.WS] 959 GlobalLike " + p.source.user.screen_name + " -> " + p.target.user.screen_name);
            RecoveredToast.ShowLiked(fe, p.source.user, p.source.rank_info, p.target.user, p.target.rank_info);
        }
    }
}
