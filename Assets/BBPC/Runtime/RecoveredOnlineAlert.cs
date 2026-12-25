using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // OnlineVSAlertDialog (lightdialog15 -> pack d1e55fba, escena OnlineVSAlertDialog). OnlineVsDialogHelper.ShowGameInterruptedDialog (0x26C4DA8): titulo vs_game_Interrupted_title, mensaje
    // vs_game_Interrupted_message_disconnect (resizeTextMaxSize 28), boton unico "ok" (CancelButton oculto); OK -> DismissAllShowingDialog + ExitGameRoom + lista principal.
    // Disparo: OnlineVSPlayRoomPresenter.StartSubscribeRoomState (WSState==WSClose y !isWaitQuit) y OnlineVSPlayerResultManager.SendBattleResultAsync (fallo).
    public static class RecoveredOnlineAlert
    {
        public static void ShowGameInterrupted(RecoveredFrontend fe, Action ok)
        {
            var tree = RecoveredRenameDialog.Build(fe, "d1e55fbac22230707a71cb97c6f71451", "OnlineVSAlertDialog", 230);
            if (tree == null) { if (ok != null) ok(); return; }
            var r = tree.Root.transform;
            Func<string, Transform> T = n => Find(r, n);
            RecoveredRenameDialog.SetText(T("TitleText"), RecoveredLocalization.Text("vs_game_Interrupted_title", "Game Disconnected"));
            var m = T("MessageText"); RecoveredRenameDialog.SetText(m, RecoveredLocalization.Text("vs_game_Interrupted_message_disconnect", "Connection to the server was lost"));
            if (m != null && m.TryGetComponent<Text>(out var mt)) mt.resizeTextMaxSize = 28;
            var no = T("NoButton"); if (no != null) no.gameObject.SetActive(false);
            RecoveredRenameDialog.SetText(T("YesText"), RecoveredLocalization.Text("ok", "OK"));
            var yes = T("YesButton");
            RecoveredRenameDialog.Wire(yes != null ? yes.gameObject : null, () => { RecoveredRenameDialog.Close(tree); if (ok != null) ok(); });
            Debug.Log("[BBPC.OnlineAlert] GameInterrupted abierto");
        }
        // BossAssaultDialog._Start_b__12_1 (Ghidra 0x2C1A648): CreateOnlineVSAlertDialog con I18N(key) en el mensaje, TitleText y NoButton ocultos, "ok" (resizeTextMaxSize 45); OK cierra.
        public static void ShowMessage(RecoveredFrontend fe, string key, string fallback)
        {
            var tree = RecoveredRenameDialog.Build(fe, "d1e55fbac22230707a71cb97c6f71451", "OnlineVSAlertDialog", 2200);
            if (tree == null) return;
            var r = tree.Root.transform; Func<string, Transform> T = n => Find(r, n);
            var ti = T("TitleText"); if (ti != null) ti.gameObject.SetActive(false);
            var m = T("MessageText"); RecoveredRenameDialog.SetText(m, RecoveredLocalization.Text(key, fallback));
            if (m != null && m.TryGetComponent<Text>(out var mt)) mt.resizeTextMaxSize = 45;
            var no = T("NoButton"); if (no != null) no.gameObject.SetActive(false);
            RecoveredRenameDialog.SetText(T("YesText"), RecoveredLocalization.Text("ok", "OK"));
            var yes = T("YesButton"); RecoveredRenameDialog.Wire(yes != null ? yes.gameObject : null, () => RecoveredRenameDialog.Close(tree));
            Debug.Log("[BBPC.OnlineAlert] mensaje " + key);
        }
        // OnlineVsDialogHelper: ExitInquiry 0x26C2A00, DissolutionInquiry 0x26C2D24, ShowRoomDismissTipDialog 0x26C2750, ShowErrorDialog 0x26C3938. Todos usan OnlineVSAlertDialog: con titulo (ShowWithTitle 0x26C1F34, mensaje
        // hasta 28) o sin el (ShowWithoutTitle 0x26C1FD4, hasta 45); solo las dos preguntas de salida dejan el boton Cancel.
        public static RecoveredUiTree Ask(RecoveredFrontend fe, string titleKey, string key, string fallback, Action ok, bool cancel, int order = 230)
        {
            var tree = RecoveredRenameDialog.Build(fe, "d1e55fbac22230707a71cb97c6f71451", "OnlineVSAlertDialog", order);
            if (tree == null) { if (ok != null) ok(); return null; }
            var r = tree.Root.transform; Func<string, Transform> T = n => Find(r, n);
            var ti = T("TitleText"); if (ti != null) { ti.gameObject.SetActive(titleKey != null); if (titleKey != null) RecoveredRenameDialog.SetText(ti, RecoveredLocalization.Text(titleKey, "")); }
            var m = T("MessageText"); RecoveredRenameDialog.SetText(m, RecoveredLocalization.Text(key, fallback)); if (m != null && m.TryGetComponent<Text>(out var mt)) mt.resizeTextMaxSize = titleKey != null ? 28 : 45;
            RecoveredRenameDialog.SetText(T("YesText"), RecoveredLocalization.Text("ok", "OK")); RecoveredRenameDialog.SetText(T("NoText"), RecoveredLocalization.Text("cancel", "Cancel"));
            var no = T("NoButton"); if (no != null) { no.gameObject.SetActive(cancel); RecoveredRenameDialog.Wire(no.gameObject, () => RecoveredRenameDialog.Close(tree)); }
            var yes = T("YesButton"); RecoveredRenameDialog.Wire(yes != null ? yes.gameObject : null, () => { RecoveredRenameDialog.Close(tree); if (ok != null) ok(); });
            Debug.Log("[BBPC.OnlineAlert] " + key); return tree;
        }
        // Boton de salir de una sala: RoomNumberPresenter 0x2A53554 y BossFightPreparePresenter.<Awake>b__15_3 0x26C98C0. Invitado Ready = aviso y no sale; anfitrion acompañado = DissolutionInquiry; el resto = ExitInquiry.
        public static RecoveredUiTree AskLeaveRoom(RecoveredFrontend fe, bool host, bool others, bool selfReady, Action leave)
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            if (!host && selfReady) { RecoveredToast.ShowFavoriteTips(fe, RecoveredLocalization.Text("vs_cannot_exit_room", "Can't leave when you are Ready")); return null; }
            return Ask(fe, host && others ? "vs_exit_room" : null, host && others ? "vs_ask_dismiss_room" : "vs_ask_exit_room", "Leave this room?", leave, true);
        }
        private static Transform Find(Transform t, string n) { foreach (Transform c in t) { if (c.name == n) return c; var x = Find(c, n); if (x != null) return x; } return null; }
    }
}
