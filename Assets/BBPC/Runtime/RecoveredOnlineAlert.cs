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
        private static Transform Find(Transform t, string n) { foreach (Transform c in t) { if (c.name == n) return c; var x = Find(c, n); if (x != null) return x; } return null; }
    }
}
