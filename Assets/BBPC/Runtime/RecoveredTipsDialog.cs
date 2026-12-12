using System;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // DialogTool.CreateAlertDialog(title=null->I18N "tips", message, done=null->I18N "ok", doneAction, showCancel, showClose, cancel=null->I18N "cancel", cancelAction):
    // BaseDialog original (Assets/Dialog/BaseDialog, pack UiPackWorker 1c0e8ef7...): panel morado "Consejos", CANCELAR/ACEPTAR. Reutilizable por cualquier confirmacion del juego.
    public static class RecoveredTipsDialog
    {
        // ExceptionHelper.HandleServerException -> CreateAlertDialog(ServerException): ErrorMsg = "message" de la respuesta (NetworkHelper.ProcessResponseForServerError: err_code!=0 o status!=1).
        // Sin mensaje (respuesta ausente/ilegible) = UnityWebRequestException -> dialogo de red del original (vs_network_error).
        public static GameObject ShowServerError(RecoveredFrontend frontend, Transform parent, string message)
        {
            if (string.IsNullOrEmpty(message)) return RecoveredErrorDialog.Show(frontend, parent, "vs_network_error", "Network error");
            return Show(frontend, parent, message, null, null, false);
        }

        public static GameObject Show(RecoveredFrontend frontend, Transform parent, string message, Action ok, Action cancelled = null, bool showCancel = true, int sortingOrder = 1000)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredErrorDialog.PackMd5 });
                if (pack == null) { Debug.LogWarning("[BBPC.Tips] " + RecoveredUiPacks.LastError); return null; }
                var scene = Array.Find(pack.scenes, s => s.name == "BaseDialog");
                if (scene == null) return null;
                var tree = RecoveredUiBuilder.Build(pack, scene, parent, frontend.PortraitCamera);
                var root = tree.Root; root.transform.SetAsLastSibling();
                var cv = root.GetComponentInChildren<Canvas>(true); if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = sortingOrder; }
                var rt = root.transform as RectTransform; root.transform.localScale = Vector3.one;
                if (rt != null) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
                root.transform.localPosition = new Vector3(root.transform.localPosition.x, root.transform.localPosition.y, 0);
                { var crt = cv != null ? cv.transform as RectTransform : null; if (crt != null && crt != rt) { crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one; crt.offsetMin = crt.offsetMax = Vector2.zero; crt.localScale = Vector3.one; crt.localPosition = new Vector3(crt.localPosition.x, crt.localPosition.y, 0f); } } // objeto authored con Canvas y rect 0 (como en BuildDialog): se estira a pantalla completa
                SetText(tree, "TitleText", RecoveredLocalization.Text("tips", "Tips"));
                SetText(tree, "MessageText", message);
                SetText(tree, "DoneText", RecoveredLocalization.Text("ok", "OK"));
                SetText(tree, "CancelText", RecoveredLocalization.Text("cancel", "Cancel"));
                var cancel = tree.Find("CancelButton"); if (cancel != null) cancel.SetActive(showCancel);
                Action close = () => { if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
                Wire(tree.Find("DoneButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); /* DismissWithOKSE */ close(); try { if (ok != null) ok(); } catch (Exception e) { Debug.LogException(e); } });
                Wire(cancel, () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); /* DismissWithCancelSE */ close(); if (cancelled != null) cancelled(); });
                RecoveredSoundManager.PlayOneShot("SE_Tap"); // DialogTool.CreateDialog -> ShowWithOKSE (BaseDialog 0x2CE9864)
                Debug.Log("[BBPC.Tips] abierto: " + message);
                return root;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Tips] " + e.Message); return null; }
        }

        private static void Wire(GameObject go, Action act)
        {
            if (go == null || !go.TryGetComponent<Button>(out var b)) return;
            b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => act());
        }

        private static void SetText(RecoveredUiTree tree, string name, string text)
        { var go = tree.Find(name); if (go != null && go.TryGetComponent<Text>(out var t)) { t.supportRichText = false; t.text = text; } }
    }
}
