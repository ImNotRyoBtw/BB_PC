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
                frontend.StartCoroutine(Life(holder, root));
                Debug.Log("[BBPC.Toast] " + message);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Toast] " + e.Message); }
        }

        // FriendInvitationToastMessage (ToastMessageManager.ShowFriendInvitationInfo(info, apply_friend_popup)): InitDataForChildren: PopupUserInfo.Init(info); texto con espacios -> NBSP, Split('$'):
        // "You sent _$$_ a friend request" -> TextBefore = parte[0].TrimEnd('_'), TextAfter = parte[2].TrimStart('_'); [TextBefore][UserInfo1][TextAfter] en el HorizontalLayoutGroup del prefab (padding 70, alto 80).
        public static void ShowFriendInvitation(RecoveredFrontend frontend, RecoveredServerUser u, string guildName, RecoveredFriendRank rank, string text)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                var scene = pack == null ? null : Array.Find(pack.scenes, sc => sc.name == "FriendInvitationToastMessage");
                if (scene == null) { Debug.LogWarning("[BBPC.Toast] FriendInvitationToastMessage: " + (pack == null ? RecoveredUiPacks.LastError : "escena ausente")); return; }
                // ToastMessageParent (canvas 828x1792, match 1): PopupTransfrom ancla inferior y=220.
                var holder = new GameObject("Toast", typeof(RectTransform), typeof(Canvas), typeof(RecoveredCanvasScaler), typeof(CanvasGroup)); holder.transform.SetParent(frontend.transform, false);
                var cv = holder.GetComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = frontend.PortraitCamera; cv.planeDistance = 100; cv.overrideSorting = true; cv.sortingOrder = 2000;
                var sc0 = holder.GetComponent<RecoveredCanvasScaler>(); sc0.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc0.referenceResolution = new Vector2(828, 1792); sc0.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; sc0.matchWidthOrHeight = 1f;
                var tree = RecoveredUiBuilder.Build(pack, scene, holder.transform, frontend.PortraitCamera);
                foreach (var go in tree.Objects.Values) if (go != null && (go.name == "Partical" || go.name == "EmoticonComponent" || go.name == "FriendButton" || go.name == "RankEffectController" || go.name == "rankingText")) go.SetActive(false);
                var parts = (text ?? "").Replace(' ', ' ').Split('$');
                if (parts.Length >= 3 && parts[1] == "")
                {
                    var tb = tree.Find("TextBefore"); if (tb != null && tb.TryGetComponent<Text>(out var tbt)) tbt.text = parts[0].TrimEnd('_');
                    var ta = tree.Find("TextAfter"); if (ta != null && ta.TryGetComponent<Text>(out var tat)) tat.text = parts[2].TrimStart('_');
                }
                var ui = tree.Find("UserInfo1");
                if (ui != null && u != null)
                {
                    var covers = frontend.GetComponent<RecoveredCoverCache>() ?? frontend.gameObject.AddComponent<RecoveredCoverCache>();
                    RecoveredNameBox.Bind(ui.transform.Find("Name&Rank/NameBoxComponent"), covers, u.name_box, u.screen_name, guildName, true);
                    var rg = ui.transform.Find("Name&Rank/RankImageComponent"); if (rg != null) RecoveredNameBox.ApplyRank(rg, rank != null ? rank.rank : 0, rank != null ? rank.level : 0, rank != null ? rank.rank_num : 0);
                }
                // prefab authored: anclas (0,0)-(1,0), sizeDelta (0,80): la barra ocupa todo el ancho y el HorizontalLayoutGroup (centrado, padding 70) coloca [TextBefore][UserInfo1][TextAfter].
                var root = (RectTransform)tree.Root.transform;
                root.anchorMin = new Vector2(0, 0); root.anchorMax = new Vector2(1, 0); root.pivot = new Vector2(.5f, 0); root.anchoredPosition = new Vector2(0f, 220f); root.sizeDelta = new Vector2(0f, 80f); root.localScale = Vector3.one;
                Fill(tree, "FriendInvitationToastMessage");
                LayoutRebuilder.ForceRebuildLayoutImmediate(root);
                frontend.StartCoroutine(Life(holder, root));
                Debug.Log("[BBPC.Toast] FriendInvitation " + (u != null ? u.screen_name : "?"));
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Toast] FriendInvitation: " + e.Message); }
        }

        // ToastMessageManager.ShowLiked(info1, info2) -> LikedToastMessage (prefab del bundle toastmessage, mismo BaseToastMessage que la invitacion): [UserInfo1][corazon "Image"][UserInfo2]; SE_Like_Tap lo pone LikeNotificationManager.ShowLikeDialog.
        public static void ShowLiked(RecoveredFrontend frontend, RecoveredServerUser from, RecoveredBattleRank fromRank, RecoveredServerUser to, RecoveredBattleRank toRank, string selfAuid = null)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                var scene = pack == null ? null : Array.Find(pack.scenes, sc => sc.name == "LikedToastMessage");
                if (scene == null) { Debug.LogWarning("[BBPC.Toast] LikedToastMessage: " + (pack == null ? RecoveredUiPacks.LastError : "escena ausente")); return; }
                var holder = new GameObject("ToastLiked", typeof(RectTransform), typeof(Canvas), typeof(RecoveredCanvasScaler), typeof(CanvasGroup)); holder.transform.SetParent(frontend.transform, false);
                var cv = holder.GetComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = frontend.PortraitCamera; cv.planeDistance = 100; cv.overrideSorting = true; cv.sortingOrder = 2000;
                var sc0 = holder.GetComponent<RecoveredCanvasScaler>(); sc0.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc0.referenceResolution = new Vector2(828, 1792); sc0.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; sc0.matchWidthOrHeight = 1f;
                var tree = RecoveredUiBuilder.Build(pack, scene, holder.transform, frontend.PortraitCamera);
                foreach (var go in tree.Objects.Values) if (go != null && (go.name == "Partical" || go.name == "EmoticonComponent" || go.name == "FriendButton" || go.name == "RankEffectController" || go.name == "rankingText" || go.name == "FriendOrEmoji")) go.SetActive(false);
                var covers = frontend.GetComponent<RecoveredCoverCache>() ?? frontend.gameObject.AddComponent<RecoveredCoverCache>();
                Action<string, RecoveredServerUser, RecoveredBattleRank> fill = (n, u, rk) =>
                {
                    var ui = tree.Find(n); if (ui == null || u == null) return;
                    // PopupUserInfo.Init 0x2D87080: NameBoxComponent.Refresh(nombre, rankNum, boxModel null, clan) -> sin marco; el propio se llama "vs_you" y va en verde (0,1,0), los demas en blanco.
                    string me = selfAuid ?? (frontend.Services != null && frontend.Services.Identity != null ? frontend.Services.Identity.Auid : null); bool mine = me != null && u.auid == me; var nbx = ui.transform.Find("Name&Rank/NameBoxComponent");
                    RecoveredNameBox.Bind(nbx, covers, null, mine ? RecoveredLocalization.Text("vs_you", "You") : u.screen_name, u.guild != null ? u.guild.guild_name : null, true);
                    var nf = nbx != null ? nbx.Find("NameParent/NameText") : null; if (nf != null && nf.TryGetComponent<Text>(out var nft)) nft.color = mine ? Color.green : Color.white;
                    var rg = ui.transform.Find("Name&Rank/RankImageComponent"); if (rg != null) RecoveredNameBox.ApplyRank(rg, rk != null ? rk.rank : 0, rk != null ? rk.level : 0, rk != null ? rk.rank_num : 0);
                };
                fill("UserInfo1", from, fromRank); fill("UserInfo2", to, toRank);
                var root = (RectTransform)tree.Root.transform;
                root.anchorMin = new Vector2(0, 0); root.anchorMax = new Vector2(1, 0); root.pivot = new Vector2(.5f, 0); root.anchoredPosition = new Vector2(0f, 220f); root.sizeDelta = new Vector2(0f, 80f); root.localScale = Vector3.one;
                Fill(tree, "LikedToastMessage");
                var th = tree.Find("LikedToastMessage"); var im = th != null ? th.transform.Find("Image") : null; // AspectRatioFitter del prefab (el pack no trae sus datos): el pulgar va a lo alto de la barra, cuadrado como su sprite
                if (im != null) { ((RectTransform)im).sizeDelta = new Vector2(80f, 0f); var ig = im.GetComponent<Image>(); if (ig != null) ig.preserveAspect = true; Debug.Log("[BBPC.Toast] pulgar sprite=" + (ig != null && ig.sprite != null) + " activo=" + im.gameObject.activeInHierarchy + " escala=" + im.lossyScale.x); } else Debug.LogWarning("[BBPC.Toast] LikedToastMessage sin Image");
                LayoutRebuilder.ForceRebuildLayoutImmediate(root);
                frontend.StartCoroutine(Life(holder, root));
                Debug.Log("[BBPC.Toast] Liked " + (from != null ? from.screen_name : "?") + " -> " + (to != null ? to.screen_name : "?"));
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Toast] Liked: " + e.Message); }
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

        // BaseToastMessage.ShowWithTime (Ghidra 0x2886E4C): Init (sizeDelta (0,0)) + DOSizeDelta((0,80), 0.3 s, Ease 9 = OutCubic); Invoke("Dismiss", popupTime 5); Dismiss: DOFade(0, 0.4 s).
        // El constructor de UI envuelve el prefab: su raiz trae (0,280) del bundle y se sumaba a los 220 de PopupTransfrom (salia 240 mas arriba). Rellena el contenedor, que es quien tiene posicion y alto.
        private static void Fill(RecoveredUiTree tree, string name) { var g = tree.Find(name); if (g == null || g == tree.Root) return; var r = (RectTransform)g.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
        private static IEnumerator Life(GameObject go, RectTransform root = null)
        {
            if (root != null) { float x = root.sizeDelta.x, h = 80f, k = 0f; root.sizeDelta = new Vector2(x, 0f); while (k < .3f && go != null) { k += Time.unscaledDeltaTime; float u = 1f - Mathf.Pow(1f - Mathf.Clamp01(k / .3f), 3f); root.sizeDelta = new Vector2(x, h * u); yield return null; } if (go != null) root.sizeDelta = new Vector2(x, h); }
            float t = 0; while (t < 5f && go != null) { t += Time.unscaledDeltaTime; yield return null; }
            var cg = go != null ? go.GetComponent<CanvasGroup>() : null; t = 0;
            while (cg != null && t < .4f) { t += Time.unscaledDeltaTime; cg.alpha = 1f - t / .4f; yield return null; }
            if (go != null) UnityEngine.Object.Destroy(go);
        }
    }
}
