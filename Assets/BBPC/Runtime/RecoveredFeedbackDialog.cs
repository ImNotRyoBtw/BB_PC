using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // NMNH.Module.Feedback.FeedbackDialog (pack ac397d08..., escena FeedbackDialog; heavydialog8). RE: SetPanelDialog.OnFeedBack (0x2D895xx):
    //   AppConfigManager.FeedbackEnable() (config common_feedback_enable, defecto "true") ? GetFeedbackDialog().Show : otro camino.
    // Description (multilinea, limite 100) y Email (tipo email, una linea). OK habilitado solo con len(Description) > 5 (enabledSprite dcanniu / disabledSprite anniuhui), refresco en cada cambio.
    // Close: sin poder enviar cierra; si puede enviar abre CreateDialog "leave_feedback_dialog_hint" (Ok = salir, Cancel = quedarse).
    // Envio (_AttemptToSendFeedback_d__9): LoadingDialogDisplayScope + FeedbackHelper.PostFeedbackRequest; si termina -> CreateDialog("commit_success", "ok") y se cierra el dialogo.
    // Boton "recv" siempre oculto (VA 0x2C879CC).
    // Politica de red: POST /common/feedback sin respuesta real grabada -> dry-run en TODOS los builds (log del body y aviso de fallo, nunca commit_success); real solo con BBPC_FEEDBACK_REAL=1 en Development Build.
    public static class RecoveredFeedbackDialog
    {
        public const string PackMd5 = "ac397d08de14acab93cedf684cf1eef2";

        // SetPanelDialog.OnFeedBack: FeedbackEnable()
        public static bool Enabled(RecoveredFrontend f)
        {
            var dyn = f.Services != null && f.Services.DynamicConfiguration != null ? f.Services.DynamicConfiguration.Values : null;
            object v; string s = "true";
            if (dyn != null && dyn.TryGetValue("common_feedback_enable", out v) && v != null) s = v.ToString();
            bool b; return !bool.TryParse(s, out b) || b;
        }

        public static void Open(RecoveredFrontend f)
        {
            if (!Enabled(f)) { Debug.Log("[BBPC.Feedback] common_feedback_enable=false: el original abre otro camino (sin dialogo)"); return; }
            var tree = RecoveredRenameDialog.Build(f, PackMd5, "FeedbackDialog", 960); if (tree == null) return;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            var on = RecoveredUiPacks.FieldSprites(pack, "FeedbackDialog", "FeedbackDialog", "enabledSprite");
            var off = RecoveredUiPacks.FieldSprites(pack, "FeedbackDialog", "FeedbackDialog", "disabledSprite");
            var desc = MakeField(tree.Find("Description"), true); var mail = MakeField(tree.Find("Email"), false);
            if (desc != null) desc.characterLimit = 100;
            var okGo = tree.Find("OKButton"); var okImg = okGo != null ? okGo.GetComponent<Image>() : null;
            var recv = tree.Find("recv"); if (recv != null) recv.SetActive(false);
            Func<bool> canSend = () => desc != null && (desc.text ?? "").Length > 5;
            Action refresh = () => { if (okImg == null) return; var arr = canSend() ? on : off; if (arr != null && arr.Length > 0 && arr[0] != null) okImg.sprite = arr[0]; };
            if (desc != null) desc.onValueChanged.AddListener(v => refresh());
            refresh();
            bool busy = false;
            Action leave = () => RecoveredRenameDialog.Close(tree);
            RecoveredRenameDialog.Wire(tree.Find("Close"), () =>
            {
                if (busy) return; RecoveredSoundManager.PlayOneShot("SE_Tap");
                if (!canSend()) { leave(); return; }
                RecoveredTipsDialog.Show(f, f.transform, RecoveredLocalization.Text("leave_feedback_dialog_hint", "Leave without sending your feedback?"), leave, null, true, 1000);
            });
            RecoveredRenameDialog.Wire(okGo, () =>
            {
                if (busy || !canSend()) return; RecoveredSoundManager.PlayOneShot("SE_Tap");
                f.StartCoroutine(Send(f, tree, desc.text, mail != null ? mail.text : "", b => busy = b));
            });
            Debug.Log("[BBPC.Feedback] FeedbackDialog abierto");
        }

        private static InputField MakeField(GameObject go, bool multi)
        {
            if (go == null) return null;
            var tx = go.transform.Find("Text"); var ph = go.transform.Find("Placeholder");
            var field = go.GetComponent<InputField>() ?? go.AddComponent<InputField>();
            var img = go.GetComponent<Graphic>(); if (img != null) field.targetGraphic = img;
            if (tx != null) field.textComponent = tx.GetComponent<Text>();
            if (ph != null) field.placeholder = ph.GetComponent<Graphic>();
            field.lineType = multi ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            if (!multi) field.contentType = InputField.ContentType.EmailAddress;
            if (go.GetComponent<NoSelectAllOnFocus>() == null) go.AddComponent<NoSelectAllOnFocus>().field = field;
            return field;
        }

        private static IEnumerator Send(RecoveredFrontend f, RecoveredUiTree tree, string content, string email, Action<bool> setBusy)
        {
            setBusy(true);
            var mask = RecoveredRenameDialog.ShowMask(f);
            string body = RecoveredReadContracts.FeedbackBody(Guid.NewGuid().ToString("N"), content, email);
            bool done;
            if (!RecoveredNetPolicy.SendUnverified("BBPC_FEEDBACK_REAL")) { Debug.Log("[BBPC.Feedback] DRYRUN POST " + RecoveredReadContracts.Feedback + " body=" + body + " (sin POST)"); yield return new WaitForSeconds(0.5f); done = false; } // sin respuesta real grabada: nunca "commit_success" falso; se trata como fallo de envio
            else { string reply = null; yield return f.Services.PostFeedback(body, r => reply = r); done = reply != null; }
            if (mask != null) { mask.SetActive(false); UnityEngine.Object.Destroy(mask); }
            setBusy(false);
            if (!done) { RecoveredTipsDialog.Show(f, f.transform, RecoveredLocalization.Text("loading_fail_retry", "Server is busy. Load failed.Tap to retry"), null, null, false, 1000); yield break; } // original: ExceptionHelper.ShowErrorDialogWaitForUserChoiceWithRetryTimeout (sin bucle de reintento aqui; el dialogo de feedback queda abierto)
            RecoveredTipsDialog.Show(f, f.transform, RecoveredLocalization.Text("commit_success", "Submitted successfully"), null, null, false, 1000);
            RecoveredRenameDialog.Close(tree);
        }
    }
}
