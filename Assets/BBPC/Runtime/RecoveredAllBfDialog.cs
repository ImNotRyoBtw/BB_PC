using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // VSLegacyAllBFDisplayDialog / VSLegacyPremiumAllBFDisplayDialog (bundle lightdialog32, convertido con UiPackWorker a UiPacks/90699001...; raices
    // VSLegacyAllBFDisplayDialog, VSLegacyPremiumAllBFDisplayDialog, TitleCell, BFTripleCell). Controlador original: AllBFDisplayController.Refresh (Ghidra 0x2900900):
    // GroupBy(categoria) -> por grupo una TitleCell (categoryDisplayInfos[cat].TitleI18NKey / DescriptionI18NKey, del typetree del prefab) y filas BFTripleCell de 3 BFCell.
    // Tag 1 = sprite pathID 2417168415288679836 (tagDisplayInfos del prefab). El EnhancedScroller no se porta: filas reales dentro del Content con VerticalLayoutGroup.
    // Datos: zone.rotate.all_rewards (category/tag del servidor, tanto Premium como VS Legacy normal: shop_goods trae rotate.all_rewards con category 1..3; Dialog.Refresh 0x98 = Rotate, 0x20 = AllRewards).
    public sealed class RecoveredAllBfDialog : MonoBehaviour
    {
        public const string Md5 = "90699001a1379f96ab0ec50c5b977bbd";
        private RecoveredFrontend frontend; private Transform parent; private GameObject root;
        public RecoveredCoverCache Covers; public RecoveredUiData Cells; public Action<RecoveredRaffleZone> OnProbability;
        public bool IsOpen => root != null;
        private const float WheelSensitivity = 65f; // adaptacion a PC: el prefab trae 1 (en el movil no hay rueda); mismo valor que las listas de RecoveredHomeDialogs

        // LotteryRewardCategory -> (titulo, descripcion) i18n: typetree de AllBFDisplayController.categoryDisplayInfos.
        private static readonly string[] TitleKeys = { null, "shop_all_bf_category_season_limited", "shop_all_bf_category_activity", "shop_all_bf_category_season", "shop_all_bf_category_banner", "shop_all_bf_category_vs_pass_premium" };
        private static readonly string[] DescKeys = { null, "shop_all_bf_desc_season_limited", "", "", "", "" };

        public void Initialize(RecoveredFrontend host, Transform dialogParent) { frontend = host; parent = dialogParent; }

        private sealed class Entry { public RecoveredServerRole role; public int category, tag; public bool owned; }

        public void Close() { if (root != null) { root.SetActive(false); Destroy(root); root = null; } }

        public void Open(RecoveredRaffleZone zone, bool premium)
        {
            Close();
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Md5 });
            if (pack == null) { Debug.LogWarning("[BBPC.AllBF] " + RecoveredUiPacks.LastError); return; }
            string name = premium ? "VSLegacyPremiumAllBFDisplayDialog" : "VSLegacyAllBFDisplayDialog";
            var scene = Array.Find(pack.scenes, s => s.name == name); var titleScene = Array.Find(pack.scenes, s => s.name == "TitleCell"); var tripleScene = Array.Find(pack.scenes, s => s.name == "BFTripleCell");
            if (scene == null || titleScene == null || tripleScene == null) { Debug.LogWarning("[BBPC.AllBF] faltan escenas en el pack"); return; }
            var tree = RecoveredUiBuilder.Build(pack, scene, parent, frontend.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, name, parent);
            RecoveredExplainDialog.FitRoot(tree.Root);
            tree.Root.transform.localScale = Vector3.one; // el prefab trae la raiz (Canvas) con scale 0
            tree.Root.transform.SetAsLastSibling(); root = tree.Root; RecoveredLegacyDialog.SortAboveWorld(root);
            var r = tree.Root.transform;
            var close = r.Find("BgPanel/CloseButton")?.GetComponent<Button>();
            if (close != null) { close.interactable = true; close.transition = Selectable.Transition.None; close.onClick.RemoveAllListeners(); close.onClick.AddListener(Close); }
            var prob = r.Find("BgPanel/probability")?.GetComponent<Button>();
            if (prob != null) { prob.interactable = true; prob.transition = Selectable.Transition.None; prob.onClick.RemoveAllListeners(); prob.onClick.AddListener(() => OnProbability?.Invoke(zone)); }
            var content = r.Find("BgPanel/BFs/Scroll View/Viewport/Content") as RectTransform;
            if (content == null) { Debug.LogWarning("[BBPC.AllBF] sin Content"); return; }
            // Prefab: ScrollRect horizontal=1 vertical=1 pero con EnhancedScroller scrollDirection=Vertical (Awake 0x...: solo el eje del scroller); sin esto se movia en todas direcciones.
            var sr0 = content.GetComponentInParent<ScrollRect>(); if (sr0 != null) { sr0.horizontal = false; sr0.vertical = true; }
            for (int i = content.childCount - 1; i >= 0; i--) { var c = content.GetChild(i).gameObject; c.SetActive(false); Destroy(c); }
            // EnhancedScroller da a cada celda el ancho completo del Content; aqui lo hace el VerticalLayoutGroup.
            var vlg = content.GetComponent<VerticalLayoutGroup>() ?? content.gameObject.AddComponent<VerticalLayoutGroup>(); vlg.childControlWidth = true; vlg.childForceExpandWidth = true; vlg.childControlHeight = true; vlg.childForceExpandHeight = false;
            var fit = content.GetComponent<ContentSizeFitter>() ?? content.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            // Grupos por categoria en orden de primera aparicion (Enumerable.GroupBy).
            var groups = new List<KeyValuePair<int, List<Entry>>>();
            foreach (var e in Collect(zone, premium))
            {
                var g = groups.Find(x => x.Key == e.category);
                if (g.Value == null) { g = new KeyValuePair<int, List<Entry>>(e.category, new List<Entry>()); groups.Add(g); }
                g.Value.Add(e);
            }
            foreach (var g in groups)
            {
                int cat = g.Key; string tk = cat >= 0 && cat < TitleKeys.Length ? TitleKeys[cat] : null, dk = cat >= 0 && cat < DescKeys.Length ? DescKeys[cat] : "";
                var t = RecoveredUiBuilder.Build(pack, titleScene, content, frontend.PortraitCamera);
                RecoveredUiBuilder.UseAuthoredLayoutRoot(t, "TitleCell", content); FitRow(t.Root);
                var tt = t.Root.transform.Find("Title")?.GetComponent<Text>(); if (tt != null) tt.text = string.IsNullOrEmpty(tk) ? "" : RecoveredLocalization.Text(tk, tk);
                var dt = t.Root.transform.Find("Description")?.GetComponent<Text>(); if (dt != null) { dt.text = string.IsNullOrEmpty(dk) ? "" : RecoveredLocalization.Text(dk, dk); dt.gameObject.SetActive(!string.IsNullOrEmpty(dk)); }
                for (int i = 0; i < g.Value.Count; i += 3)
                {
                    var row = RecoveredUiBuilder.Build(pack, tripleScene, content, frontend.PortraitCamera);
                    RecoveredUiBuilder.UseAuthoredLayoutRoot(row, "BFTripleCell", content); FitRow(row.Root);
                    for (int k = 0; k < 3; k++)
                    {
                        var cell = row.Root.transform.Find(k == 0 ? "BFCell" : "BFCell (" + k + ")"); if (cell == null) continue;
                        if (i + k < g.Value.Count) FillCell(cell, g.Value[i + k], pack); else { var cg = cell.GetComponent<CanvasGroup>() ?? cell.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0f; cg.blocksRaycasts = false; }
                    }
                }
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            // Prefab: BFs/Slider + FixSizedScrollerSlider en el Scroll View (0x295DC64): la barra y la lista se mueven juntas. Sin engancharlo la barra se arrastraba sola.
            var bar = r.Find("BgPanel/BFs/Slider")?.GetComponent<Slider>();
            if (sr0 != null)
            {
                if (sr0.viewport == null) sr0.viewport = content.parent as RectTransform; if (sr0.content == null) sr0.content = content;
                sr0.scrollSensitivity = WheelSensitivity; sr0.verticalNormalizedPosition = 1f;
                if (bar != null) { bar.interactable = true; (sr0.GetComponent<RecoveredScrollerSlider>() ?? sr0.gameObject.AddComponent<RecoveredScrollerSlider>()).Init(sr0, bar); }
                Debug.Log("[BBPC.AllBF] lista alto=" + content.rect.height.ToString("F0") + " ventana=" + (sr0.viewport != null ? sr0.viewport.rect.height.ToString("F0") : "null") + " barra=" + (bar != null));
            }
            Debug.Log("[BBPC.AllBF] abierto premium=" + premium + " grupos=" + groups.Count);
        }

        // EnhancedScroller fija el ancho de cada celda al del scroller; sin el, las raices del prefab (anclas 0, ancho 0) quedan sin ancho. Alto = el authored.
        private static void FitRow(GameObject go)
        {
            var rt = go.transform as RectTransform; if (rt == null) return;
            float h = rt.sizeDelta.y;
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1); rt.sizeDelta = new Vector2(0, h); rt.anchoredPosition = Vector2.zero;
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>(); le.preferredHeight = h; le.minHeight = h;
            // Hijos BFCell (ancho 0 en el prefab): reparto igual de ancho como lo daria el scroller de 3 columnas.
            foreach (Transform c in go.transform) if (c.name.StartsWith("BFCell")) { var ce = c.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>(); ce.flexibleWidth = 1; ce.minWidth = 0; }
        }

        private IEnumerable<Entry> Collect(RecoveredRaffleZone zone, bool premium)
        {
            var list = new List<Entry>();
            if (zone?.rotate?.all_rewards != null)
                foreach (var cr in zone.rotate.all_rewards) if (cr?.reward?.role != null) list.Add(new Entry { role = cr.reward.role, category = cr.category, tag = cr.tag, owned = zone.rotate.wins != null && Array.IndexOf(zone.rotate.wins, cr.reward_id) >= 0 });
            // Original: AllBFDisplayDialog.Refresh lee model.Rotate.AllRewards (CategorizedRewardModel); sin Rotate lanza NRE y no muestra nada.
            return list;
        }

        // BFCell.Refresh: Name = titulo del rol, Image = check de poseido, Tag = sprite del tag, BFCover con rareza.
        private void FillCell(Transform cell, Entry e, RecoveredUiData pack)
        {
            var role = e.role;
            var name = cell.Find("Parent/Name")?.GetComponent<Text>(); if (name != null) name.text = role.title ?? role.rid;
            var back = cell.Find("Parent/BFCover");
            if (back != null)
            {
                var icon = back.Find("BFIcon"); var rarity = back.Find("RarityIcon");
                if (icon != null)
                {
                    icon.gameObject.SetActive(true);
                    if (icon.TryGetComponent<RawImage>(out var raw) && role.icon != null) { var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; b.Bind(Covers, role.icon, raw, null, false, true); }
                }
                RecoveredRarity.Apply(Cells ?? pack, back.GetComponent<Image>(), rarity != null ? rarity.GetComponent<Image>() : null, role, true);
                var up = back.Find("UpgradeIcon"); if (up != null) up.gameObject.SetActive(false);
            }
            var owned = cell.Find("Parent/Image"); if (owned != null) owned.gameObject.SetActive(e.owned); // BFTripleCell.Refresh: obtained = wins.Contains(RewardID)
            var tag = cell.Find("Parent/Tag");
            if (tag != null)
            {
                var sp = e.tag == 1 ? RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:1_2417168415288679836") : null; // tagDisplayInfos[1].Sprite (typetree: pathID 2417168415288679836)
                if (sp != null && tag.TryGetComponent<Image>(out var timg)) { timg.sprite = sp; tag.gameObject.SetActive(true); } else tag.gameObject.SetActive(false);
            }
        }
    }
}
