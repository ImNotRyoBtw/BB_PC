using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // EditEmoticonDialog / EmoticonShopDialog (prefab EmoticonShopDialog, bundle lightdialog24 = pack 387e8c76) abierto desde EditEmojiButton de la sala.
    // Original (Ghidra EmoticonManager / EditEmoticonCell / ShopManager.CreatePurchaseParam):
    //  - GET emoticon/list (EmoticonInfoModel {eid,cover,state,asset,used_ts}; state 0 normal, 1 fijado, 2 oculto) y GET shop/goods/emoticon (items[{emoticon,original_price,discount_price,owned}], banners).
    //  - Celda propia (EditEmoticonCell, UIState.Edit): TopButton (state==1 -> ResetEmotionState, si GetEmotionPinnedCount>4 -> FavoriteTipsDialog "top_num_limit", si no TopEmotion: state=1 + used_ts=ahora),
    //    HideButton (state==2 -> ResetEmotionState, si no HideEmoticon: state=2 + used_ts=ahora). SortEmotions: grupos state 1, 0, 2 por used_ts desc (DistinctBy eid). NeedSyncToServer=true.
    //  - Reset: state 2 -> ObtainEmoticon (used_ts de la 2da normal; las 2 primeras +1), state 1 -> used_ts=ahora; state=0.
    //  - Celda de tienda (UIState.Purchase/Preview): BuyButton -> EmoticonInquiryDialog (PriceText = discount ?? original) -> RequestPurchaseEmoticon:
    //    ShopManager.GetPurchaseRequest(id=eid, GoodsType.Emoticon=4, PType.Diamond=1, diamond=precio, eids=[eid]) -> CreatePurchaseParam case 4: {client_id,type:4,eids:[eid],diamond} (sin "id" ni "off").
    //  - Al cerrar con NeedSyncToServer: POST emoticon/sync {client_id, items:[TODA la lista EmoticonInfoModel en el orden ordenado]} (LOG_NET_v4:24550/27879; respuesta {"status":1,"data":{}}).
    // No portado: banners de bundles (GiftBagBanner/BuyEmoticonBundleDialog), sticker animado/audio (asset.android, requiere conversor): se muestra la cover real; MultipleEmoticonShopCell (no localizable) -> rejilla de EmoticonUseCell.
    public sealed partial class RecoveredPrivateRoom
    {
        public const string EmojiPack = "387e8c76ac95ee9a422557e923688dc2";
        [Serializable] private sealed class EmoCover { public string[] urls = null; public string uri = null; }
        [Serializable] private sealed class EmoShopEmo { public string eid = ""; public EmoCover cover = null; public int state = 0; public long used_ts = 0; }
        [Serializable] private sealed class EmoShopRow { public EmoShopEmo emoticon = null; public int original_price = 0; public int discount_price = -1; public bool owned = false; }
        private sealed class EmoGood { public RecoveredFriendsDialog.EmojiItem e; public int original, discount = -1; public bool owned; public int Price { get { return discount >= 0 ? discount : original; } } }

        private RecoveredUiTree emoDlg, emoInq; private GameObject emoPanel; private List<RecoveredFriendsDialog.EmojiItem> emoAll; private List<EmoGood> emoGoods;
        private bool emoDirty, emoBusy; private int emoPanelEdit = -1; private readonly List<GameObject> emoMyCells = new List<GameObject>();
        private const int EmoOrder = 62;

        private void OpenEmojiEditor() { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (emoDlg == null && !emoBusy) StartCoroutine(OpenEmojiEditorRoutine()); }

        private IEnumerator OpenEmojiEditorRoutine()
        {
            emoBusy = true; Spin(true); string lb = null, sb = null;
            yield return frontend.Services.FetchObserved(RecoveredReadContracts.EmoticonList, v => lb = v);
            yield return frontend.Services.FetchObserved(RecoveredReadContracts.ShopGoodsEmoticon, v => sb = v);
            Spin(false); emoBusy = false;
            if (lb == null) { Debug.LogWarning("[BBPC.Room] emoji editor: emoticon/list sin respuesta"); yield break; }
            emoAll = new List<RecoveredFriendsDialog.EmojiItem>(); foreach (var raw in SplitItems(lb)) { var it = ParseEmoRaw(raw); if (it != null) emoAll.Add(it); }
            emoGoods = new List<EmoGood>();
            if (sb != null) foreach (var raw in SplitItems(sb))
            {
                try { var r = JsonUtility.FromJson<EmoShopRow>(raw); if (r == null || r.emoticon == null || string.IsNullOrEmpty(r.emoticon.eid)) continue; var inner = Regex.Match(raw, "\"emoticon\"\\s*:\\s*(\\{)").Groups[1];
                    emoGoods.Add(new EmoGood { e = ParseEmoRaw(ExtractObject(raw, inner.Index)), original = r.original_price, discount = Regex.IsMatch(raw, "\"discount_price\"\\s*:\\s*\\d") ? r.discount_price : -1, owned = r.owned }); }
                catch (Exception e) { Debug.LogWarning("[BBPC.Room] emoji editor: item de tienda ilegible: " + e.Message); }
            }
            SortEmoAll(); emoDirty = false;
            if (covers != null) covers.AllowRemote = Application.isPlaying; // las covers de los stickers se descargan del CDN
            emoDlg = BuildDialog(EmojiPack, "EmoticonShopDialog", "EmoticonShopDialog", EmoOrder); if (emoDlg == null) yield break;
            Debug.Log("[BBPC.Room] emoji editor: propios=" + emoAll.Count + " tienda=" + emoGoods.Count);
            Show(emoDlg, "Banner", false); // GiftBagBanner (bundles de emojis): no portado
            Show(emoDlg, "EmojiButton", false); Show(emoDlg, "Slider", false);
            var pw = emoDlg.Find("PopupWindow"); if (pw != null) pw.SetActive(false);
            var cb = emoDlg.Find("EditEmoticonCell"); if (cb != null) cb.SetActive(false); cb = emoDlg.Find("EditEmoticonCellRev"); if (cb != null) cb.SetActive(false);
            var bg = emoDlg.Find("bg"); if (bg != null && bg.TryGetComponent<Button>(out var bgb)) { bgb.transition = Selectable.Transition.None; bgb.onClick.RemoveAllListeners(); bgb.onClick.AddListener(CloseEmojiEditor); }
            var pg = emoDlg.Find("Page"); if (pg != null) WireIn(pg.transform.Find("CloseButton"), CloseEmojiEditor); // el CloseButton de Page (las celdas plantilla tienen otro)
            var da = emoDlg.Find("AddButton"); if (da != null && da.TryGetComponent<Button>(out var ab)) { ab.transition = Selectable.Transition.None; ab.onClick.RemoveAllListeners(); ab.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Debug.Log("[BBPC.Room] emoji editor: AddButton (compra IAP de diamantes) no portado"); }); }
            RefreshEmoDiamonds();
            yield return BuildMyList(); yield return BuildShopGrid();
        }

        private void RefreshEmoDiamonds() { try { SetText(emoDlg, "DiamondsText", frontend.Account.Wealth.diamond.ToString(CultureInfo.InvariantCulture)); } catch (Exception) { } }

        // ---- datos ----
        private static List<string> SplitItems(string body)
        {
            var res = new List<string>(); int i = body.IndexOf("\"items\"", StringComparison.Ordinal); if (i < 0) return res; i = body.IndexOf('[', i); if (i < 0) return res;
            int depth = 0, start = -1; bool str = false;
            for (int k = i + 1; k < body.Length; k++)
            {
                char c = body[k];
                if (str) { if (c == '\\') k++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true;
                else if (c == '{') { if (depth++ == 0) start = k; }
                else if (c == '}') { if (--depth == 0 && start >= 0) { res.Add(body.Substring(start, k - start + 1)); start = -1; } }
                else if (c == ']' && depth == 0) break;
            }
            return res;
        }
        private static string ExtractObject(string s, int open)
        {
            int depth = 0; bool str = false;
            for (int k = open; k < s.Length; k++)
            {
                char c = s[k];
                if (str) { if (c == '\\') k++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true; else if (c == '{') depth++; else if (c == '}' && --depth == 0) return s.Substring(open, k - open + 1);
            }
            return s.Substring(open);
        }
        private static RecoveredFriendsDialog.EmojiItem ParseEmoRaw(string raw)
        {
            try { var r = JsonUtility.FromJson<EmoShopEmo>(raw); if (r == null || string.IsNullOrEmpty(r.eid)) return null; return new RecoveredFriendsDialog.EmojiItem { eid = r.eid, state = r.state, usedTs = r.used_ts, raw = raw, cover = r.cover != null ? new SongImage { urls = r.cover.urls, uri = r.cover.uri } : null }; }
            catch (Exception) { return null; }
        }
        // SortEmotions: grupos state 1, 0, 2; cada uno por used_ts descendente; DistinctBy eid.
        private void SortEmoAll()
        {
            var res = new List<RecoveredFriendsDialog.EmojiItem>();
            foreach (int st in new[] { 1, 0, 2 }) res.AddRange(emoAll.Where(x => x.state == st).OrderByDescending(x => x.usedTs));
            emoAll = res.GroupBy(x => x.eid).Select(g => g.First()).ToList();
        }
        private static long EmoNow() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        private void EmoSet(RecoveredFriendsDialog.EmojiItem m, int state, long ts)
        {
            m.state = state; m.usedTs = ts;
            m.raw = Regex.Replace(m.raw, "\"state\"\\s*:\\s*-?\\d+", "\"state\":" + state, RegexOptions.None);
            m.raw = Regex.Replace(m.raw, "\"used_ts\"\\s*:\\s*-?\\d+", "\"used_ts\":" + ts.ToString(CultureInfo.InvariantCulture));
            emoDirty = true;
        }
        private void EmoReset(RecoveredFriendsDialog.EmojiItem m)
        {
            if (m.state == 2) // ObtainEmoticon: las 2 primeras normales +1 y el modelo toma el used_ts de la 2da
            {
                var top2 = emoAll.Where(x => x.state == 0 && x != m).OrderByDescending(x => x.usedTs).Take(2).ToList();
                if (top2.Count == 0) EmoSet(m, 0, EmoNow());
                else { long v = top2[top2.Count - 1].usedTs; foreach (var t in top2) EmoSet(t, t.state, t.usedTs + 1); EmoSet(m, 0, v); }
            }
            else EmoSet(m, 0, EmoNow()); // state 1: UpdateEmoticonUsedTsToNow
            SortEmoAll();
        }
        private string BuildSyncBody()
        {
            var sb = new StringBuilder("{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"items\":[");
            for (int i = 0; i < emoAll.Count; i++) { if (i > 0) sb.Append(','); sb.Append(emoAll[i].raw); }
            return sb.Append("]}").ToString();
        }

        // ---- listas ----
        private IEnumerator BuildMyList()
        {
            var content = FindUnder(emoDlg.Find("DialogImage"), "Content"); if (content == null) { Debug.LogWarning("[BBPC.Room] emoji editor: Content propio ausente"); yield break; }
            foreach (var c in emoMyCells) if (c != null) Destroy(c); emoMyCells.Clear();
            ConfigHList(content, emoDlg.Find("DialogImage"));
            yield return FillCells(content, emoAll.Select(x => x).ToList<object>(), (o, cell) => { var m = (RecoveredFriendsDialog.EmojiItem)o; PaintUseCell(cell, m, m.state == 2, m.state == 1, () => ShowEmoPanel(m, null)); emoMyCells.Add(cell); });
        }
        private IEnumerator BuildShopGrid()
        {
            var sv = emoDlg.Find("ShopScrollView"); var content = FindUnder(sv, "Content"); if (content == null) { Debug.LogWarning("[BBPC.Room] emoji editor: Content de tienda ausente"); yield break; }
            if (content.TryGetComponent<VerticalLayoutGroup>(out var vl)) DestroyImmediate(vl); // un solo LayoutGroup por objeto
            var grid = content.GetComponent<GridLayoutGroup>() ?? content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(132, 132); grid.spacing = new Vector2(12, 12); grid.padding = new RectOffset(12, 12, 12, 12); grid.startCorner = GridLayoutGroup.Corner.UpperLeft; grid.childAlignment = TextAnchor.UpperLeft;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 5;
            if (content.GetComponent<ContentSizeFitter>() == null) { var f = content.gameObject.AddComponent<ContentSizeFitter>(); f.verticalFit = ContentSizeFitter.FitMode.PreferredSize; }
            var sr = sv != null ? sv.GetComponent<ScrollRect>() : null; if (sr != null) { sr.horizontal = false; sr.vertical = true; sr.movementType = ScrollRect.MovementType.Clamped; if (sr.content == null) sr.content = content as RectTransform; }
            var cr = (RectTransform)content; cr.anchorMin = new Vector2(0, 1); cr.anchorMax = new Vector2(1, 1); cr.pivot = new Vector2(0.5f, 1); cr.anchoredPosition = Vector2.zero; cr.sizeDelta = new Vector2(0, cr.sizeDelta.y);
            yield return FillCells(content, emoGoods.ToList<object>(), (o, cell) => { var g = (EmoGood)o; PaintUseCell(cell, g.e, g.owned, false, () => ShowEmoPanel(null, g)); });
            LayoutRebuilder.ForceRebuildLayoutImmediate(content as RectTransform);
        }
        private static Transform FindUnder(GameObject root, string name) { if (root == null) return null; foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t; return null; }
        private static void ConfigHList(Transform content, GameObject root)
        {
            if (content.TryGetComponent<HorizontalLayoutGroup>(out var hl)) { hl.childControlWidth = false; hl.childControlHeight = false; hl.childForceExpandWidth = false; hl.childAlignment = TextAnchor.MiddleLeft; }
            if (content.GetComponent<ContentSizeFitter>() == null) { var f = content.gameObject.AddComponent<ContentSizeFitter>(); f.horizontalFit = ContentSizeFitter.FitMode.PreferredSize; }
            var sr = root != null ? root.GetComponentInChildren<ScrollRect>(true) : null; if (sr != null) { sr.horizontal = true; sr.vertical = false; sr.movementType = ScrollRect.MovementType.Clamped; if (sr.content == null) sr.content = content as RectTransform; }
        }
        private IEnumerator FillCells(Transform content, List<object> models, Action<object, GameObject> paint)
        {
            if (toastPack == null) toastPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = "0a2378bc443c3786e119719266020a93" });
            var sc = toastPack != null ? Array.Find(toastPack.scenes, x => x.name == "EmoticonUseCell") : null;
            if (sc == null) { Debug.LogWarning("[BBPC.Room] EmoticonUseCell ausente: " + RecoveredUiPacks.LastError); yield break; }
            for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);
            int n = 0;
            foreach (var m in models)
            {
                if (content == null) yield break;
                var ct = RecoveredUiBuilder.Build(toastPack, sc, content, frontend.PortraitCamera);
                var cell = ct.Find("EmoticonUseCell"); if (cell == null) { Destroy(ct.Root); continue; }
                cell.transform.SetParent(content, false); Destroy(ct.Root);
                var le = cell.GetComponent<LayoutElement>() ?? cell.AddComponent<LayoutElement>(); le.preferredWidth = 132; le.preferredHeight = 132;
                paint(m, cell);
                if (++n % 10 == 0) yield return null;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content as RectTransform);
        }
        private void PaintUseCell(GameObject cell, RecoveredFriendsDialog.EmojiItem it, bool dim, bool tag, Action click)
        {
            var bt = cell.transform.Find("Button"); if (bt == null) return;
            if (bt.TryGetComponent<RawImage>(out var raw) && it.cover != null) { var cb = bt.GetComponent<RecoveredCoverBinding>() ?? bt.gameObject.AddComponent<RecoveredCoverBinding>(); cb.Bind(covers, it.cover, raw, null, true, true); }
            if (bt.TryGetComponent<Button>(out var btn)) { btn.interactable = true; btn.transition = Selectable.Transition.None; btn.onClick.RemoveAllListeners(); btn.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); click(); }); }
            var t = cell.transform.Find("TagImage"); if (t != null) t.gameObject.SetActive(tag);
            var cg = cell.GetComponent<CanvasGroup>() ?? cell.AddComponent<CanvasGroup>(); cg.alpha = dim ? 0.45f : 1f;
        }
        private void RefreshMyList()
        {
            var content = FindUnder(emoDlg != null ? emoDlg.Find("DialogImage") : null, "Content"); if (content == null) return;
            StartCoroutine(BuildMyList());
        }

        // ---- panel EditEmoticonCell (UIState Edit / Purchase / Preview) ----
        private void ClosePanel() { if (emoPanel != null) Destroy(emoPanel); emoPanel = null; }
        private void ShowEmoPanel(RecoveredFriendsDialog.EmojiItem my, EmoGood good)
        {
            if (emoDlg == null) return; ClosePanel();
            var tpl = emoDlg.Find(my != null ? "EditEmoticonCell" : "EditEmoticonCellRev"); if (tpl == null) { Debug.LogWarning("[BBPC.Room] emoji editor: plantilla de celda ausente"); return; }
            emoPanel = Instantiate(tpl, tpl.transform.parent); emoPanel.name = "EmoPanel"; emoPanel.SetActive(true); emoPanel.transform.SetAsLastSibling();
            var tr = emoPanel.transform; var item = my ?? good.e; var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = EmojiPack });
            int ui = my != null ? 0 : (good.owned ? 2 : 1);
            var cell = FindDeep(tr, "EmojiTransform");
            if (cell != null && item.cover != null)
            {
                var go = new GameObject("Cover", typeof(RectTransform), typeof(RawImage)); go.transform.SetParent(cell, false);
                var r = (RectTransform)go.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                var raw = go.GetComponent<RawImage>(); raw.raycastTarget = false; go.AddComponent<RecoveredCoverBinding>().Bind(covers, item.cover, raw, null, true, true);
            }
            SetActiveDeep(tr, "SpriteLoadingIndicator", false);
            var bgImg = tr.GetComponent<Image>(); var bgs = RecoveredUiPacks.Find(pack, ui == 1 ? "goumaixingqingdi" : "yiyouxiangqingdi"); if (bgImg != null && bgs != null) bgImg.sprite = bgs;
            bool edit = ui == 0;
            SetActiveDeep(tr, "DiamondObj", ui == 1); SetActiveDeep(tr, "BuyButton", ui == 1); SetActiveDeep(tr, "TopButton", edit); SetActiveDeep(tr, "HideButton", edit);
            if (ui == 1) { var pt = FindDeep(tr, "PriceText"); if (pt != null && pt.TryGetComponent<Text>(out var ptx)) ptx.text = good.Price.ToString(CultureInfo.InvariantCulture); }
            if (edit)
            {
                var ti = FindDeep(tr, "TopButton"); if (ti != null && ti.TryGetComponent<Image>(out var tim)) { var sp = RecoveredUiPacks.Find(pack, my.state == 1 ? "quxiaozhidinganniu" : "zhidinganniu"); if (sp != null) tim.sprite = sp; }
                var hi = FindDeep(tr, "HideButton"); if (hi != null && hi.TryGetComponent<Image>(out var him)) { var sp = RecoveredUiPacks.Find(pack, my.state == 2 ? "xianshi" : "yincang"); if (sp != null) him.sprite = sp; }
            }
            WireIn(tr, "CloseButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); ClosePanel(); });
            WireIn(tr, "TopButton", () => OnTop(my));
            WireIn(tr, "HideButton", () => OnHide(my));
            WireIn(tr, "BuyButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); OpenEmoInquiry(good); });
            var pv = FindDeep(tr, "PreviewButton"); if (pv != null && pv.TryGetComponent<Button>(out var pvb)) pvb.interactable = false; // animacion del sticker (asset.android) no portada
            Debug.Log("[BBPC.Room] emoji editor: panel " + item.eid + " ui=" + (ui == 0 ? "Edit" : ui == 1 ? "Purchase" : "Preview") + (good != null ? " precio=" + good.Price : " state=" + item.state));
        }
        private static void WireIn(Transform btn, Action a)
        { if (btn != null && btn.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); a(); }); } }
        private static void WireIn(Transform root, string name, Action a)
        { var t = FindDeep(root, name); if (t != null && t.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); } }

        private void OnTop(RecoveredFriendsDialog.EmojiItem m)
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            if (m.state == 1) EmoReset(m);
            else
            {
                if (emoAll.Count(x => x.state == 1) > 4) { RecoveredToast.ShowFavoriteTips(frontend, RecoveredLocalization.Text("top_num_limit", "Pin limit reached")); ClosePanel(); return; }
                EmoSet(m, 1, EmoNow()); SortEmoAll();
            }
            ClosePanel(); RefreshMyList(); Debug.Log("[BBPC.Room] emoji editor: " + m.eid + " -> state " + m.state);
        }
        private void OnHide(RecoveredFriendsDialog.EmojiItem m)
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            if (m.state == 2) EmoReset(m); else { EmoSet(m, 2, EmoNow()); SortEmoAll(); }
            ClosePanel(); RefreshMyList(); Debug.Log("[BBPC.Room] emoji editor: " + m.eid + " -> state " + m.state);
        }

        // ---- cierre: POST emoticon/sync solo si cambio (NeedSyncToServer) ----
        private void CloseEmojiEditor()
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap"); if (emoBusy) return;
            if (emoDirty) StartCoroutine(SyncThenCloseEmoji()); else DestroyEmojiEditor();
        }
        private void DestroyEmojiEditor() { ClosePanel(); if (emoInq != null) Kill(ref emoInq); Kill(ref emoDlg); }
        private IEnumerator SyncThenCloseEmoji()
        {
            string body = BuildSyncBody();
            if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_DRYRUN_TEAM") == "1") Debug.Log("[BBPC.Room] DRYRUN POST " + RecoveredReadContracts.EmoticonSync + " items=" + emoAll.Count + " body=" + (body.Length > 500 ? body.Substring(0, 500) + "..." : body) + " (sin POST)");
            else
            {
                emoBusy = true; Spin(true); string resp = null;
                yield return frontend.Services.PostRoomAction(RecoveredReadContracts.EmoticonSync, body, v => resp = v);
                Spin(false); emoBusy = false;
                if (resp == null || !resp.Contains("\"status\":1")) { Debug.LogWarning("[BBPC.Room] emoticon/sync fallo: " + (resp ?? "sin respuesta")); }
            }
            emoDirty = false; emojiItems = emoAll.Where(e => e.state != 2).OrderBy(e => e.state == 1 ? 0 : 1).ToList(); // selector de la sala (ParseEmojis) con la lista nueva
            DestroyEmojiEditor();
        }

        // ---- EmoticonInquiryDialog + compra ----
        private void OpenEmoInquiry(EmoGood g)
        {
            if (emoInq != null || g == null) return;
            emoInq = BuildDialog(EmojiPack, "EmoticonInquiryDialog", "Canvas", EmoOrder + 8); if (emoInq == null) return;
            SetText(emoInq, "PriceText", g.Price.ToString(CultureInfo.InvariantCulture));
            var raw = emoInq.Find("EmojiRawImage"); if (raw != null && raw.TryGetComponent<RawImage>(out var ri) && g.e.cover != null) (raw.GetComponent<RecoveredCoverBinding>() ?? raw.AddComponent<RecoveredCoverBinding>()).Bind(covers, g.e.cover, ri, null, true, true);
            Wire(emoInq, "DoneButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref emoInq); StartCoroutine(PurchaseEmoji(g)); });
            Wire(emoInq, "CancelButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref emoInq); });
            Show(emoInq, "CloseButton", false);
        }
        private IEnumerator PurchaseEmoji(EmoGood g)
        {
            if (emoBusy) yield break;
            int have = 0; try { have = frontend.Account.Wealth.diamond; } catch (Exception) { }
            if (have < g.Price) { Debug.Log("[BBPC.Room] emoji: diamantes insuficientes (" + have + " < " + g.Price + "): el original abre la compra IAP de diamantes, no portada"); yield break; }
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"type\":4,\"eids\":[\"" + g.e.eid + "\"],\"diamond\":" + g.Price.ToString(CultureInfo.InvariantCulture) + "}";
            if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_DRYRUN_TEAM") == "1") { Debug.Log("[BBPC.Room] DRYRUN POST " + RecoveredReadContracts.ShopGoodsPurchase + " body=" + body + " (sin POST)"); yield break; }
            emoBusy = true; Spin(true); string resp = null;
            yield return frontend.Services.PostRoomAction(RecoveredReadContracts.ShopGoodsPurchase, body, v => resp = v);
            Spin(false); emoBusy = false;
            if (resp == null || !resp.Contains("\"status\":1")) { RecoveredToast.ShowFavoriteTips(frontend, RecoveredLocalization.Text("purchase_failed", "Purchase failed")); yield break; }
            g.owned = true; // ObtainAndAddToList + SortEmotions
            if (emoAll.All(x => x.eid != g.e.eid)) { g.e.state = 0; emoAll.Add(g.e); SortEmoAll(); }
            ClosePanel(); yield return BuildMyList(); yield return BuildShopGrid();
            yield return frontend.Services.RefreshWealth(WealthRefreshTrigger.Payment, w => { }); RefreshEmoDiamonds();
        }

        // ---- pruebas (RecoveredTestDriver "emoedit") ----
        public void DebugEmoEdit(string cmd)
        {
            if (emoDlg == null) { OpenEmojiEditor(); return; }
            if (cmd == "my" && emoAll.Count > 0) ShowEmoPanel(emoAll[0], null);
            else if (cmd == "shop" && emoGoods.Count > 0) ShowEmoPanel(null, emoGoods.FirstOrDefault(x => !x.owned) ?? emoGoods[0]);
            else if (cmd == "pin" && emoAll.Count > 0) OnTop(emoAll.FirstOrDefault(x => x.state == 0) ?? emoAll[0]);
            else if (cmd == "hide" && emoAll.Count > 0) OnHide(emoAll.FirstOrDefault(x => x.state == 0) ?? emoAll[0]);
            else if (cmd == "buy") { var g = emoGoods.FirstOrDefault(x => !x.owned) ?? emoGoods.FirstOrDefault(); if (g != null) OpenEmoInquiry(g); }
            else if (cmd == "confirm") { var g = emoGoods.FirstOrDefault(x => !x.owned) ?? emoGoods.FirstOrDefault(); if (g != null) { Kill(ref emoInq); StartCoroutine(PurchaseEmoji(g)); } }
            else if (cmd == "close") CloseEmojiEditor();
        }
    }
}
