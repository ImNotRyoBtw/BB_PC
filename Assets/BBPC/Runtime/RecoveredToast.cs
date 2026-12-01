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

        private static IEnumerator Life(GameObject go)
        {
            float t = 0; while (t < 5f && go != null) { t += Time.unscaledDeltaTime; yield return null; }
            var cg = go != null ? go.GetComponent<CanvasGroup>() : null; t = 0;
            while (cg != null && t < .4f) { t += Time.unscaledDeltaTime; cg.alpha = 1f - t / .4f; yield return null; }
            if (go != null) UnityEngine.Object.Destroy(go);
        }
    }
}
