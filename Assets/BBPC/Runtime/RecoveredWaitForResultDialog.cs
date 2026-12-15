using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // DialogTool.CreateWaitForResultDialog (lightdialog15 -> pack d1e55fba, UiPackWorker, raiz WaitForResultDialog) + OnlineVSPlayerResultManager.ShowDummyWaitingResultDialog (Ghidra 0x29EA280):
    // DismissWaitingDialog, mensaje = I18N "vs_online_waiting_battle_result", WaitForResultDialog.Show(message): messageLabel = texto, cancel (Button +0x88) oculto y desactivado, BaseDialog.Show;
    // el original reprograma RefreshButton a los 10 s (muestra/actualiza el boton de salida: sin portar).
    public static class RecoveredWaitForResultDialog
    {
        public const string Pack = "d1e55fbac22230707a71cb97c6f71451";
        public static GameObject Show(RecoveredFrontend fe, Transform parent, string message, Action onCancel = null)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack });
                if (pack == null) { Debug.LogWarning("[BBPC.WaitResult] " + RecoveredUiPacks.LastError); return null; }
                var scene = Array.Find(pack.scenes, s => s.name == "WaitForResultDialog"); if (scene == null) return null;
                var tree = RecoveredUiBuilder.Build(pack, scene, parent, fe.PortraitCamera); var root = tree.Root; root.transform.SetAsLastSibling();
                var cv = root.GetComponentInChildren<Canvas>(true); if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = 1100; }
                var rt = root.transform as RectTransform; root.transform.localScale = Vector3.one; if (rt != null) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
                root.transform.localPosition = new Vector3(root.transform.localPosition.x, root.transform.localPosition.y, 0);
                var title = tree.Find("TitleText"); if (title != null && title.TryGetComponent<Text>(out var tt)) tt.text = RecoveredLocalization.Text("tips", "Tips");
                var msg = tree.Find("MessageText"); if (msg != null && msg.TryGetComponent<Text>(out var mt)) mt.text = message;
                var cancel = tree.Find("CancelButton"); if (cancel != null) { cancel.SetActive(false); if (cancel.TryGetComponent<Button>(out var cb)) cb.enabled = false; }
                var li = tree.Find("LoadingIndicator"); if (li != null) li.SetActive(true);
                var host = root.AddComponent<RefreshHost>(); host.Cancel = cancel; // Show: Invoke("RefreshButton", 10f) -> activa y habilita el boton cancel
                if (cancel != null && cancel.TryGetComponent<Button>(out var cb2)) cb2.onClick.AddListener(() => { if (root != null) UnityEngine.Object.Destroy(root); if (onCancel != null) onCancel(); }); // BossFight: _ShowWaitingResultDialog_b__14_0 (Ghidra 0x2C03134): Tracker play_end_wait_cancel, cancela WSSendCTS, ExitGameRoom, ChangeLocation(-1) + ArenaTransition a la pestana de batalla
                Debug.Log("[BBPC.WaitResult] abierto: " + message);
                return root;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.WaitResult] " + e.Message); return null; }
        }
        private sealed class RefreshHost : MonoBehaviour
        {
            public GameObject Cancel;
            private IEnumerator Start() { yield return new WaitForSecondsRealtime(10f); if (Cancel != null) { Cancel.SetActive(true); if (Cancel.TryGetComponent<Button>(out var b)) b.enabled = true; Debug.Log("[BBPC.WaitResult] RefreshButton: cancel activo"); } }
        }
    }
}
