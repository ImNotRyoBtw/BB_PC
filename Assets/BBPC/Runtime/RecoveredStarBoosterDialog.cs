using System;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // StarBoosterActivateDialog original (Assets/VersusBattle/Prefabs/Dialog, bundle lightdialog16 -> pack UiPackWorker 9486a115).
    // DialogTool.ShowConfirmStarBoosterDialog(isAppend=false, confirm, cancel): titulo star_booster_use_title (LocalizedText), tips = I18N "star_booster_confirm".
    public static class RecoveredStarBoosterDialog
    {
        public const string PackMd5 = "9486a11501e32bef3249e94787b9ea72";
        public static GameObject Show(RecoveredFrontend frontend, Transform parent, Action confirm)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                var scene = pack == null ? null : Array.Find(pack.scenes, s => s.name == "StarBoosterActivateDialog");
                if (scene == null) { Debug.LogWarning("[BBPC.StarBoosterDialog] " + RecoveredUiPacks.LastError); return null; }
                var tree = RecoveredUiBuilder.Build(pack, scene, parent, frontend.PortraitCamera);
                var root = tree.Root; root.transform.SetAsLastSibling();
                var cv = root.GetComponentInChildren<Canvas>(true); if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = 1000; }
                var rt = root.transform as RectTransform; root.transform.localScale = Vector3.one;
                if (rt != null) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
                root.transform.localPosition = new Vector3(root.transform.localPosition.x, root.transform.localPosition.y, 0);
                SetText(tree, "TitleText", RecoveredLocalization.Text("star_booster_use_title", "Activate Star Booster"));
                SetText(tree, "TipsText", RecoveredLocalization.Text("star_booster_confirm", "Get extra stars faster.\nConfirm to use it?"));
                Action close = () => { if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
                Wire(tree.Find("ConfirmButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); close(); try { if (confirm != null) confirm(); } catch (Exception e) { Debug.LogException(e); } });
                Wire(tree.Find("CancelButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); close(); });
                Debug.Log("[BBPC.StarBoosterDialog] abierto");
                return root;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.StarBoosterDialog] " + e.Message); return null; }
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
