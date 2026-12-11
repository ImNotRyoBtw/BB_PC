using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // FriendRelationApplyDialog (lightdialog23 -> pack 6bc38bc5, escena FriendRelationApplyDialog): solicitud de amistad recibida por WS 943 (FriendApply, payload AppFriendApplyModel {friend_request}).
    // Original AppManager.ShowFrApplyDialogDialogIfNeed (d__28 0x2C6C528): extra (FriendRequestModel+0x20) nulo -> nada; no hay WaitingForDuelReplyDialog (no portado);
    //   extra.app_location (+0x10) debe ser == CurrentAppLocation; extra.game_location (+0x14) == 4: si CurrentGameLocation != 4 y == 3 -> WaitUntil(game != 3) y entonces exige == 4; == 1: exige CurrentGameLocation == 1;
    //   DialogTool.CreateFriendApplyDialog -> Refresh(0x294CE..): NameRankComponent.RefreshUI(player) + messageLabel = I18N "friend_request_inquiry".
    // Aceptar (OnApply d__4): Tracker friend_request_window_accept, LoadingMask, FriendManager.RequestFriendProcess(player_id, 1); fallo -> toast commit_fail / friend_request_fulllist_player(0x30) / _me(0x2f).
    // Cancelar (BasePlayerMessageDialog._Start_b__0_0): OnCancel (no sobreescrito en FriendRelationApplyDialog) + Dismiss: no rechaza en servidor.
    public sealed partial class RecoveredFriendsDialog
    {
        private RecoveredUiTree frApplyTree; private Transform frApplyHolder; private bool frApplyShowing;

        private void OnFriendApplyWs(string payload)
        {
            if (frApplyShowing) { Debug.Log("[BBPC.Friends] 943 ignorada: ya hay una solicitud abierta"); return; }
            StartCoroutine(ShowFrApplyDialog(payload, true));
        }

        private IEnumerator ShowFrApplyDialog(string payload, bool gate)
        {
            string rest0, rest1, rest2;
            string fr = ObjectOf(payload, "friend_request", out rest0);
            if (fr == null) { Debug.LogWarning("[BBPC.Friends] 943 sin friend_request; ignorada"); yield break; }
            string player = ObjectOf(fr, "player", out rest1), extra = ObjectOf(rest1, "extra", out rest2);
            if (extra == null) { Debug.Log("[BBPC.Friends] 943 ignorada: sin extra (como el original)"); yield break; }
            int appLoc = (int)LongOf(extra, "app_location"), gameLoc = (int)LongOf(extra, "game_location");
            if (gate)
            {
                if (appLoc != RecoveredWebSocket.AppLocationValue) { Debug.Log("[BBPC.Friends] 943 ignorada: app_location " + appLoc + " != actual " + RecoveredWebSocket.AppLocationValue); yield break; }
                if (gameLoc == 4)
                {
                    int cur = RecoveredWebSocket.GameLocationValue;
                    if (cur != 4 && cur == 3)
                    {
                        while (RecoveredWebSocket.GameLocationValue == 3) yield return null; // WaitUntil(b__28_0: CurrentGameLocation != 3)
                        if (RecoveredWebSocket.GameLocationValue != 4) { Debug.Log("[BBPC.Friends] 943 ignorada tras esperar: game_location != 4"); yield break; }
                    }
                }
                else if (gameLoc == 1 && RecoveredWebSocket.GameLocationValue != 1) { Debug.Log("[BBPC.Friends] 943 ignorada: game_location actual != 1"); yield break; }
            }
            RecoveredFriendInfo who = null;
            if (player != null) { try { var d = RecoveredReadContracts.ReadFriendList("{\"status\":1,\"data\":{\"friends\":[" + player + "]}}"); if (d != null && d.friends != null && d.friends.Length > 0) who = d.friends[0]; } catch (Exception e) { Debug.LogWarning("[BBPC.Friends] 943 player ilegible: " + e.Message); } }
            string id = who != null && who.user != null ? who.user.player_id : null;
            if (string.IsNullOrEmpty(id)) { Debug.LogWarning("[BBPC.Friends] 943 sin player.user.player_id; ignorada"); yield break; }
            frApplyShowing = true;
            try
            {
                if (pack == null) pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                if (pack == null) { Debug.LogWarning("[BBPC.Friends] " + RecoveredUiPacks.LastError); frApplyShowing = false; yield break; }
                frApplyHolder = Overlay("FriendApply", 2090);
                frApplyTree = BuildDialog(pack, "FriendRelationApplyDialog", frApplyHolder, 2090);
                var nr = frApplyTree.Find("Name&Rank"); if (nr != null && nr.transform.parent != null) BindPlayer(nr.transform.parent, who);
                var mt = frApplyTree.Find("MessageText"); if (mt != null && mt.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("friend_request_inquiry", "Agree to the friend request?");
                var more = frApplyTree.Find("MoreButton"); if (more != null) more.SetActive(false); // BasePlayerMessageDialog.moreButton (perfil/ignorar): no portado
                RecoveredSoundManager.PlayOneShot("SE_Up_Star"); // BasePlayerMessageDialog.Show (0x28AA6C4)
                Wire(frApplyTree, "ConfirmButton", () => { CloseFrApply(); StartCoroutine(FrApplyAccept(id)); });
                Wire(frApplyTree, "CancelButton", () => CloseFrApply());
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] FriendRelationApplyDialog fallo: " + e); CloseFrApply(); yield break; }
            Debug.Log("[BBPC.Friends] solicitud 943 de " + id + " app_location=" + appLoc + " game_location=" + gameLoc);
        }

        private IEnumerator FrApplyAccept(string id)
        {
            var mask = RecoveredRenameDialog.ShowMask(frontend); // DialogTool.CreateLoadingMaskDialog
            // Politica: accion de usuario como 952/954; bajo -bbpc-driver dry-run salvo BBPC_SOCIAL_REAL=1 (Dev). Build normal: POST friend/process {player_ids:[id],reply:1} real por clic.
            if (!RecoveredNetPolicy.SendVerified("BBPC_SOCIAL_REAL")) Debug.Log("[BBPC.Friends] DRYRUN POST friend/process " + RecoveredReadContracts.FriendProcessBody(RecoveredReadContracts.NewClientId(), new[] { id }, 1) + " (sin POST)");
            else yield return Process(new System.Collections.Generic.List<string> { id }, 1);
            if (mask != null) Destroy(mask);
        }

        private void CloseFrApply() { Kill(ref frApplyTree); if (frApplyHolder != null) Destroy(frApplyHolder.gameObject); frApplyHolder = null; frApplyShowing = false; }

        // Solo pruebas (driver -bbpc-driver): muestra una solicitud con un amigo real del listado, sin filtros de ubicacion ni envio.
        public void TestShowFrApplyDialog()
        {
            var f = friends.Count > 0 ? friends[0] : null; string id = f != null && f.user != null ? f.user.player_id : "TEST";
            string nm = f != null && f.user != null ? (f.user.screen_name ?? "").Replace("\"", "") : "Test";
            frApplyShowing = false;
            StartCoroutine(ShowFrApplyDialog("{\"friend_request\":{\"player\":{\"user\":{\"player_id\":\"" + id + "\",\"screen_name\":\"" + nm + "\"}},\"refer\":0,\"state\":0,\"extra\":{\"app_location\":0,\"game_location\":1}}}", false));
        }
    }
}
