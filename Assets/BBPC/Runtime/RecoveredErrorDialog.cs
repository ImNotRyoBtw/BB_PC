using System;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // DialogTool.CreateErrorDialog(message, title = "tips", done = "ok", doneAction): BaseDialog original (Assets/Dialog/BaseDialog, pack UiPackWorker 1c0e8ef7...).
    // titleText = I18N "tips"; messageText = mensaje; done = I18N "retry" (cuando done == "ok"); CancelButton oculto sin cancelAction. DoneButton -> doneAction (p.ej. Dismiss).
    public static class RecoveredErrorDialog
    {
        public const string PackMd5 = "1c0e8ef7e26673b17204bba4ebd71564";

        public static GameObject Show(RecoveredFrontend frontend, Transform parent, string messageKey, string fallback, Action onDone = null, string doneKey = "retry", Action onCancel = null)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                if (pack == null) { Debug.LogWarning("[BBPC.ErrorDialog] " + RecoveredUiPacks.LastError); return null; }
                var scene = Array.Find(pack.scenes, s => s.name == "BaseDialog");
                if (scene == null) return null;
                var tree = RecoveredUiBuilder.Build(pack, scene, parent, frontend.PortraitCamera);
                var root = tree.Root; root.transform.SetAsLastSibling();
                var cv = root.GetComponentInChildren<Canvas>(true); if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = RecoveredLegacyDialog.TopOrder(cv, 60); } // encima del dialogo que falla (GetDialog: baseSort++)
                if (cv != null && cv.transform.localScale == Vector3.zero)
                {   // BaseDialog trae escala 0 serializada (la pone su CanvasScaler como canvas raiz); anidado en otro canvas (pagina Versus) nadie la cambia y el aviso no se veia.
                    var ct = (RectTransform)cv.transform; ct.anchorMin = Vector2.zero; ct.anchorMax = Vector2.one; ct.offsetMin = ct.offsetMax = Vector2.zero; ct.localScale = Vector3.one;
                }
                var rt = (RectTransform)root.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one; rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, 0);
                SetText(tree, "TitleText", RecoveredLocalization.Text("tips", "Tips"));
                SetText(tree, "MessageText", RecoveredLocalization.Text(messageKey, fallback));
                SetText(tree, "DoneText", RecoveredLocalization.Text(doneKey, doneKey == "ok" ? "OK" : "Retry"));
                var cancel = tree.Find("CancelButton"); if (cancel != null) cancel.SetActive(onCancel != null); // DialogTool.CreateErrorDialog 0x2CF2804: con cancelAction se ve con I18N "cancel"
                if (onCancel != null && cancel != null && cancel.TryGetComponent<Button>(out var cbt)) { SetText(tree, "CancelText", RecoveredLocalization.Text("cancel", "Cancel")); cbt.interactable = true; cbt.transition = Selectable.Transition.None; cbt.onClick.RemoveAllListeners(); cbt.onClick.AddListener(() => { UnityEngine.Object.Destroy(root); onCancel(); }); }
                var done = tree.Find("DoneButton");
                if (done != null && done.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { UnityEngine.Object.Destroy(root); if (onDone != null) onDone(); }); }
                return root;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.ErrorDialog] " + e.Message); return null; }
        }

        // ExceptionHelper.ShowErrorDialogWaitForUserChoiceWithRetryTimeout (0x2C9AAD0, retryDelay 3000): CreateErrorDialog(e) con "retry" y "cancel"; al elegir reintentar completa los 3 s con la rueda. Mensaje: Exception.Message, 256 caracteres como mucho (0x2C9A170).
        public static System.Collections.IEnumerator AskRetry(RecoveredFrontend frontend, Transform parent, string message, Action<bool> choice)
        {
            bool? picked = null; float at = Time.unscaledTime; if (message != null && message.Length > 256) message = message.Substring(0, 256);
            var dialog = Show(frontend, parent, "", message ?? "", () => picked = true, "retry", () => picked = false);
            while (picked == null && dialog != null) yield return null;
            float left = 3f - (Time.unscaledTime - at);
            if (picked == true && left > 0f) using (RecoveredClaimLoading.Begin(frontend.transform, frontend.PortraitCamera)) yield return new WaitForSecondsRealtime(left);
            choice(picked == true);
        }

        private static void SetText(RecoveredUiTree tree, string name, string text)
        { var go = tree.Find(name); if (go != null && go.TryGetComponent<Text>(out var t)) { t.supportRichText = false; t.text = text; } }
    }
}
