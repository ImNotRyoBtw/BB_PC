using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // "?" probabilities dialog (original ExplainDialog.RefreshList(List<ProbabilitiesModel>), bundle lessuseddialog, exported to Resources/RecoveredExplain606).
    // Each row is a PoolGlPanel (GlPanel prefab): BFCover (icon + rarity), NameText = reward name, GlText = probabilityText (display_probability).
    // The explanatory text row (expTextObj) is hidden: its localization key is not recovered. Row order = list order (no sort, as ExplainDialog.RefreshList).
    public sealed class RecoveredExplainDialog : MonoBehaviour
    {
        private RecoveredFrontend frontend; private Transform parent; private RecoveredCoverCache covers; private RecoveredUiData cells, data; private RecoveredUiTree tree;

        public void Initialize(RecoveredFrontend host, Transform dialogParent, RecoveredCoverCache coverCache, RecoveredUiData rarityCells)
        {
            frontend = host; parent = dialogParent; covers = coverCache; cells = rarityCells;
            var a = Resources.Load<TextAsset>("RecoveredExplain606/shop");
            if (a == null) throw new InvalidOperationException("Explain dialog prefabs unavailable");
            data = JsonUtility.FromJson<RecoveredUiData>(a.text);
        }

        // Root authored sin RectTransform y Canvas hijo con escala 0 / rect 0: sin esto el dialogo no se ve (visto en BFStoreDialog).
        public static void FitRoot(GameObject root)
        {
            var rect = root.transform as RectTransform ?? root.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            foreach (var cn in new[] { "Canvas", "Dialog" }) if (root.transform.Find(cn) is RectTransform cr && cr.localScale.x == 0f && cr.localScale.y == 0f /* la pone su CanvasScaler: (0,0,1) en Void Matt, (0,0,0) en los packs de diciembre */) { cr.localScale = Vector3.one; cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one; cr.offsetMin = cr.offsetMax = Vector2.zero; cr.anchoredPosition = Vector2.zero; }
        }

        public void Open(RecoveredRaffleZone zone)
        {
            Close();
            var scene = Array.Find(data.scenes, s => s.name == "ExplainDialog"); var rowScene = Array.Find(data.scenes, s => s.name == "GlPanel");
            if (scene == null || rowScene == null) throw new InvalidOperationException("Missing ExplainDialog/GlPanel");
            tree = RecoveredUiBuilder.Build(data, scene, parent, frontend.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, scene.name, parent);
            RecoveredExplainDialog.FitRoot(tree.Root);
            tree.Root.transform.SetAsLastSibling(); RecoveredLegacyDialog.SortAboveWorld(tree.Root);
            RectTransform content = null; Transform close = null, explain = null;
            foreach (var c in tree.Root.GetComponentsInChildren<Transform>(true)) { if (c.name == "Content" && content == null) content = c as RectTransform; if (c.name == "Close") close = c; if (c.name == "Explain") explain = c; }
            // El builder deja todo Button con interactable=false: sin esto la X no recibia clics (D4 "no se puede salir").
            if (close != null && close.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.onClick.RemoveAllListeners(); cb.onClick.AddListener(Close); }
            if (content == null || zone.probabilities == null) { if (explain != null) explain.gameObject.SetActive(true); return; }
            // ExplainDialog.RefreshList: una fila (GlPanel) por ProbabilitiesModel, en el orden de la lista, sin ordenar.
            int count = 0;
            foreach (var pr in zone.probabilities)
            {
                if (pr == null) continue;
                count++;
                var row = RecoveredUiBuilder.Build(data, rowScene, content, frontend.PortraitCamera);
                RecoveredUiBuilder.UseAuthoredLayoutRoot(row, rowScene.name, content);
                var rr = row.Root.transform;
                var first = pr.rewards != null && pr.rewards.Length > 0 ? pr.rewards[0] : null;
                var role = first != null ? first.role : null;
                // GlPanel.Refresh: GlText = display_probability o (int)probability + "%".
                string gl = !string.IsNullOrEmpty(pr.display_probability) ? pr.display_probability : ((int)pr.probability).ToString() + "%";
                // NameText/GlText directos del GlPanel (hay otro NameText dentro de NameBoxComponent, oculto: tomar el primero dejaba el "0" del prefab).
                SetDirect(rr, "GlText", gl);
                Debug.Log("[BBPC.Explain] fila " + count + " pid=" + pr.pid + " display=" + pr.display_probability + " prob=" + pr.probability + " reward0=" + (first == null ? "null" : "type" + first.type + " role=" + (role != null ? role.rid + "/v2=" + (role.rarity_v2.HasValue ? role.rarity_v2.Value.ToString() : "null") + "/icon=" + (role.icon != null) : "-") + " q=" + first.quantity));
                foreach (var n in new[] { "UpgradeIcon", "DecorCover", "KeepStar", "StarBooster", "FriendOrEmoji", "NameBoxComponent", "IconImage" }) Hide(row, n);
                var cover = rr.Find("BFCover");
                if (cover == null || first == null) continue;
                var icon = cover.Find("BFIcon"); var rarity = cover.Find("RarityIcon");
                if (role == null && first.type == 1)
                {
                    // Gemas: DiamondSpriteHelper.GetDiamondSpriteByQuantity; el nombre es la cantidad (foto del original: 250 / 150 / 100).
                    SetDirect(rr, "NameText", first.quantity.ToString());
                    var gs = Resources.Load<Sprite>("RecoveredRewards606/Sprites/" + RecoveredRewardsDialog.GemSpriteName(first.quantity));
                    cover.gameObject.SetActive(true);
                    if (icon != null && gs != null && icon.TryGetComponent<RawImage>(out var graw)) { graw.texture = gs.texture; graw.enabled = true; icon.gameObject.SetActive(true); }
                    if (rarity != null) rarity.gameObject.SetActive(false);
                    continue;
                }
                // GlPanel.Refresh(ProbabilitiesModel): title (model+0x28) y cover (model+0x20) propios de la fila ("Rare BF"); tipo 5 = decor.
                SongImage own = null; string ownName = null;
                if (!string.IsNullOrEmpty(pr.title) && pr.cover != null) { own = pr.cover; ownName = pr.title; }
                else if (first.type == 5 && first.decor != null) { own = first.decor.icon; ownName = first.decor.title; }
                if (own != null)
                {
                    SetDirect(rr, "NameText", ownName);
                    cover.gameObject.SetActive(true);
                    if (icon != null && icon.TryGetComponent<RawImage>(out var oraw)) { icon.gameObject.SetActive(true); var ob = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); ob.useAuthoredBox = true; ob.Bind(covers, own, oraw, null, false, true); }
                    if (rarity != null) rarity.gameObject.SetActive(false);
                    continue;
                }
                if (role == null) continue;
                SetDirect(rr, "NameText", role.title ?? role.rid);
                // BFCover y BFIcon vienen inactivos en el prefab: con el RawImage inactivo la descarga se descarta (isActiveAndEnabled).
                cover.gameObject.SetActive(true);
                if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && role.icon != null) { icon.gameObject.SetActive(true); var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; b.Bind(covers, role.icon, raw, null, false, true); }
                // Fondo/rareza los pinta el BFCover (qualityBgDict + RarityIcon), no BgImage; rarity_v2 estricto.
                RecoveredRarity.Apply(cells, cover.GetComponent<Image>(), rarity != null ? rarity.GetComponent<Image>() : null, role, true);
            }
            // ExplainDialog.RefreshList: trans.sizeDelta.y = count * 160 + 630 (150 de celda + 10 de separacion; 630 = texto fijo): da el scroll.
            content.sizeDelta = new Vector2(content.sizeDelta.x, count * 160f + 630f);
            Debug.Log("[BBPC.Explain] filas=" + count + " content.sizeDelta=" + content.sizeDelta);
            // ExplainDialog.RefreshList: expTextObj.SetAsLastSibling + SetActive(true) (texto fijo del prefab, incluido el aviso de Apple).
            if (explain != null) { explain.SetAsLastSibling(); explain.gameObject.SetActive(true); }
        }

        public void Close() { if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); } tree = null; }
        private static Transform Sub(Transform t, string name) { foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c; return null; }
        private static void Hide(RecoveredUiTree t, string name) { var x = Sub(t.Root.transform, name); if (x != null) x.gameObject.SetActive(false); }
        private static void SetDirect(Transform root, string name, string value) { var x = root.Find(name); if (x != null && x.TryGetComponent<Text>(out var tx)) tx.text = value ?? ""; }
        private static void SetText(RecoveredUiTree t, string name, string value) { var x = Sub(t.Root.transform, name); if (x != null && x.TryGetComponent<Text>(out var tx)) tx.text = value ?? ""; }
    }
}
