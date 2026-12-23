using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // PrizePoolDetailsDialog (lightdialog28 f9945c71..., pack UiPackWorker): "Probability" + filas PoolGlPanel + texto Explain + Cerrar.
    // Original: AllBFDisplayDialog._Start_b__3_1 (0x29020D8) -> DialogTool.CreateShowDetailsDialog().RefreshList(model.Probabilities) (model+0x58); la misma que usa la ruleta de eventos.
    // PoolGlPanel.Refresh (0x267E2xx): fila oculta sin rewards; ProbabilityText = display_probability o "<probability>%"; copia rewards[0] con Cover = model.cover (+0x20) y RewardDisplay.RefreshUI; RewardNameText = model.title si no vacio.
    // RefreshList: Content.sizeDelta.y = n*123 + 15 + 450 (como en RecoveredHolidayEvent.ShowPrizePool).
    public static class RecoveredPrizePool
    {
        public const string PackMd5 = "f9945c717ae5fa942a6845184c706d4b";
        private static GameObject open;

        public static void Show(RecoveredFrontend fe, RecoveredProbability[] probs, RecoveredCoverCache covers)
        {
            if (open != null || probs == null) return;
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            if (data == null) { Debug.LogWarning("[BBPC.PrizePool] " + RecoveredUiPacks.LastError); return; }
            var sc = Array.Find(data.scenes, x => x.name == "PrizePoolDetailsDialog"); var pc = Array.Find(data.scenes, x => x.name == "PoolGlPanel"); if (sc == null || pc == null) return;
            var h = new GameObject("BBPC.PrizePool", typeof(RectTransform), typeof(Canvas), typeof(RecoveredCanvasScaler), typeof(GraphicRaycaster)); h.transform.SetParent(fe.transform, false); open = h;
            var hc = h.GetComponent<Canvas>(); hc.renderMode = RenderMode.ScreenSpaceCamera; hc.worldCamera = fe.PortraitCamera; hc.planeDistance = 100; hc.sortingOrder = RecoveredLegacyDialog.TopOrder(hc, 1500); // encima de quien lo abre (All, Legacy, Themed)
            var hs = h.GetComponent<RecoveredCanvasScaler>(); hs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; hs.referenceResolution = new Vector2(828, 1792); hs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; hs.matchWidthOrHeight = 1f;
            var tree = RecoveredUiBuilder.Build(data, sc, h.transform, fe.PortraitCamera); tree.Root.SetActive(true);
            var wr = (RectTransform)tree.Root.transform; wr.anchorMin = Vector2.zero; wr.anchorMax = Vector2.one; wr.offsetMin = wr.offsetMax = Vector2.zero; wr.localScale = Vector3.one;
            var innerGo = tree.Find("PrizePoolDetailsDialog"); // objeto authored sin RectTransform y escala 0 (como RecoveredHolidayEvent.ShowPrizePool)
            if (innerGo != null) { if (innerGo.transform as RectTransform == null) innerGo.AddComponent<RectTransform>(); var inner = (RectTransform)innerGo.transform; inner.anchorMin = Vector2.zero; inner.anchorMax = Vector2.one; inner.offsetMin = inner.offsetMax = Vector2.zero; inner.localScale = Vector3.one; inner.localPosition = new Vector3(inner.localPosition.x, inner.localPosition.y, 0); }
            var cl = tree.Find("CloseButton"); if (cl != null && cl.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.transition = Selectable.Transition.None; cb.onClick.AddListener(Close); }
            var content = tree.Find("Content"); if (content == null) return;
            var crt = (RectTransform)content.transform; crt.sizeDelta = new Vector2(crt.sizeDelta.x, probs.Length * 123f + 15f + 450f);
            foreach (var pr in probs)
            {
                if (pr == null) continue;
                var cell = RecoveredUiBuilder.Build(data, pc, content.transform, fe.PortraitCamera);
                var authored = cell.Find("PoolGlPanel"); if (authored != null && authored.transform != cell.Root.transform) { authored.transform.SetParent(content.transform, false); if (authored.transform.localScale.x == 0f) authored.transform.localScale = Vector3.one; UnityEngine.Object.Destroy(cell.Root); }
                var cr = authored != null ? authored.transform : cell.Root.transform;
                if (pr.rewards == null || pr.rewards.Length == 0) { cr.gameObject.SetActive(false); continue; }
                var pt = cell.Find("ProbabilityText"); if (pt != null && pt.TryGetComponent<Text>(out var ptx)) ptx.text = !string.IsNullOrEmpty(pr.display_probability) ? pr.display_probability : pr.probability + "%";
                string name = Bind(cr, pr.rewards[0], pr.cover, covers);
                var rn = cell.Find("RewardNameText"); if (rn != null && rn.TryGetComponent<Text>(out var rnt)) rnt.text = !string.IsNullOrEmpty(pr.title) ? pr.title : (name ?? "");
            }
            var ex = tree.Find("Explain"); if (ex != null) { ex.transform.SetAsLastSibling(); ex.SetActive(true); }
            LayoutRebuilder.ForceRebuildLayoutImmediate(crt);
            Debug.Log("[BBPC.PrizePool] orden=" + hc.sortingOrder + " filas=" + probs.Length);
        }

        public static void Close() { if (open != null) UnityEngine.Object.Destroy(open); open = null; }

        // RewardDisplay.RefreshUI por tipo: 1 DiamondImage (sprite por cantidad), 2 BFCover (icono = cover propio de la fila), 5 DecorCover.
        private static string Bind(Transform root, RecoveredRewardModel r, SongImage cover, RecoveredCoverCache covers)
        {
            foreach (var n in new[] { "DiamondImage", "NameBoxComponent", "BFCover", "DecorCover", "KeepStarImage", "StarBoosterImage", "BorderImage" }) { var c = Deep(root, n); if (c != null) c.gameObject.SetActive(false); }
            if (r.type == 1)
            {
                var d = Deep(root, "DiamondImage"); if (d == null) return r.quantity.ToString();
                d.gameObject.SetActive(true);
                var gs = Resources.Load<Sprite>("RecoveredRewards606/Sprites/" + RecoveredRewardsDialog.GemSpriteName(r.quantity));
                if (gs != null && d.TryGetComponent<Image>(out var im)) im.sprite = gs;
                return r.quantity.ToString();
            }
            var cv = Deep(root, r.type == 5 ? "DecorCover" : "BFCover"); if (cv == null) return null;
            cv.gameObject.SetActive(true);
            var icon = cv.Find(r.type == 5 ? "DecorIcon" : "BFIcon"); var rarity = cv.Find("RarityIcon"); if (rarity != null) rarity.gameObject.SetActive(false);
            SongImage src = cover ?? (r.role != null ? r.role.icon : (r.decor != null ? r.decor.icon : null));
            if (icon != null && src != null && icon.TryGetComponent<RawImage>(out var raw)) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, src, raw); }
            return r.role != null ? r.role.title : (r.decor != null ? r.decor.title : null);
        }
        private static Transform Deep(Transform t, string n) { foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == n) return c; return null; }
    }
}
