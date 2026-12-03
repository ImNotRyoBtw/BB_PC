using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // SingleLineToastMessage original (bundle toastmessage_0a2378bc -> pack UiPackWorker). ToastMessageManager.ShowMessage: popupTime 5 s, DOFade(0, 0.4 s) al descartar.
    // Colocacion: ToastMessageParent/PopupTransfrom (ancla inferior, y=220). Ancho = texto + padding 70*2 del HorizontalLayoutGroup del prefab.
    public static class RecoveredToast
    {
        public const string PackMd5 = "0a2378bc443c3786e119719266020a93";
        public static void Show(RecoveredFrontend frontend, string message)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                var scene = pack == null ? null : Array.Find(pack.scenes, s => s.name == "SingleLineToastMessage");
                if (scene == null) { Debug.LogWarning("[BBPC.Toast] " + RecoveredUiPacks.LastError); return; }
                var holder = new GameObject("Toast", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup)); holder.transform.SetParent(frontend.transform, false);
                var cv = holder.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 2000;
                var hr = (RectTransform)holder.transform; hr.anchorMin = new Vector2(0, 0); hr.anchorMax = new Vector2(1, 0); hr.pivot = new Vector2(.5f, 0); hr.anchoredPosition = new Vector2(0, 220); hr.sizeDelta = new Vector2(0, 80);
                var tree = RecoveredUiBuilder.Build(pack, scene, holder.transform, frontend.PortraitCamera);
                var root = (RectTransform)tree.Root.transform; var tgo = tree.Find("Text"); var text = tgo != null ? tgo.GetComponent<Text>() : null;
                if (text != null) { text.text = message; text.supportRichText = true; }
                root.anchorMin = root.anchorMax = new Vector2(.5f, .5f); root.pivot = new Vector2(.5f, .5f); root.anchoredPosition = Vector2.zero; root.localScale = Vector3.one;
                float w = (text != null ? text.preferredWidth : 400f) + 140f; root.sizeDelta = new Vector2(Mathf.Min(w, 1200f), 80f);
                if (text != null) { var tr = (RectTransform)text.transform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(70, 0); tr.offsetMax = new Vector2(-70, 0); }
                frontend.StartCoroutine(Life(holder));
                Debug.Log("[BBPC.Toast] " + message);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Toast] " + e.Message); }
        }

        // FavoriteTipsDialog (DialogTool.CreateFavoriteTipsDialog; bundle heavydialog9 -> pack a00d716b, UiPackWorker). Init(tips): TipsText; Show: DOSizeDelta del BgImage de (x,0) a su alto authored,
        // 0.3 s ease 9 (OutCubic); Invoke("Dismiss", 1 s); Dismiss: DOColor alpha 0 en 0.4 s (texto y fondo) y BaseDialog.Dismiss. CloseButton (pantalla completa) = Dismiss.
        public const string FavoriteTipsPack = "a00d716b0c04d07cc0c8887fc71908da";
        public static void ShowFavoriteTips(RecoveredFrontend frontend, string message)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = FavoriteTipsPack });
                var scene = pack == null ? null : Array.Find(pack.scenes, s => s.name == "FavoriteTipsDialog");
                if (scene == null) { Debug.LogWarning("[BBPC.Toast] FavoriteTipsDialog: " + RecoveredUiPacks.LastError); return; }
                var tree = RecoveredUiBuilder.Build(pack, scene, frontend.transform, frontend.PortraitCamera);
                var cgo = tree.Find("Canvas");
                if (cgo != null)
                {
                    cgo.transform.SetParent(tree.Root.transform, false);
                    if (cgo.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 2001; }
                    var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
                }
                var tg = tree.Find("TipsText"); var bg = tree.Find("BgImage"); var cb = tree.Find("CloseButton");
                if (tg == null || bg == null) { UnityEngine.Object.Destroy(tree.Root); return; }
                tg.GetComponent<Text>().text = message;
                frontend.StartCoroutine(FavLife(tree.Root, (RectTransform)bg.transform, bg.GetComponent<Image>(), tg.GetComponent<Text>(), cb));
                Debug.Log("[BBPC.Toast] FavoriteTips " + message);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Toast] " + e.Message); }
        }
        private static IEnumerator FavLife(GameObject root, RectTransform bg, Image bgImg, Text tx, GameObject close)
        {
            bool dismiss = false; if (close != null && close.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.AddListener(() => dismiss = true); }
            float h = bg.sizeDelta.y; bg.sizeDelta = new Vector2(bg.sizeDelta.x, 0f); float t = 0f;
            while (t < 0.3f && root != null) { t += Time.unscaledDeltaTime; float u = Mathf.Clamp01(t / 0.3f); u = 1f - Mathf.Pow(1f - u, 3f); bg.sizeDelta = new Vector2(bg.sizeDelta.x, h * u); yield return null; }
            if (root == null) yield break; bg.sizeDelta = new Vector2(bg.sizeDelta.x, h);
            t = 0f; while (t < 1f && !dismiss && root != null) { t += Time.unscaledDeltaTime; yield return null; }
            t = 0f; Color bc = bgImg != null ? bgImg.color : Color.white, tc = tx.color;
            while (t < 0.4f && root != null) { t += Time.unscaledDeltaTime; float a = 1f - Mathf.Clamp01(t / 0.4f); if (bgImg != null) bgImg.color = new Color(bc.r, bc.g, bc.b, bc.a * a); tx.color = new Color(tc.r, tc.g, tc.b, tc.a * a); yield return null; }
            if (root != null) UnityEngine.Object.Destroy(root);
        }

        private static IEnumerator Life(GameObject go)
        {
            float t = 0; while (t < 5f && go != null) { t += Time.unscaledDeltaTime; yield return null; }
            var cg = go != null ? go.GetComponent<CanvasGroup>() : null; t = 0;
            while (cg != null && t < .4f) { t += Time.unscaledDeltaTime; cg.alpha = 1f - t / .4f; yield return null; }
            if (go != null) UnityEngine.Object.Destroy(go);
        }
    }
}
