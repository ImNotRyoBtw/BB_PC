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
        [Serializable] private sealed class EmoBannerHead { public string id = ""; public string title = ""; public int type = 0; public long expiration = 0; public EmoCover background = null; }
        private sealed class EmoBannerData { public string id, title; public int type; public long expiration; public SongImage background; public List<EmoGood> goods = new List<EmoGood>(); }
        private sealed class EmoGood { public RecoveredFriendsDialog.EmojiItem e; public int original, discount = -1; public bool owned; public int Price { get { return discount >= 0 ? discount : original; } } }

        private RecoveredUiTree emoDlg, emoInq; private GameObject emoPanel; private List<RecoveredFriendsDialog.EmojiItem> emoAll; private List<EmoGood> emoGoods; private List<EmoBannerData> emoBanners;
        private bool emoDirty, emoBusy; private int emoPanelEdit = -1; private readonly List<GameObject> emoMyCells = new List<GameObject>();
        private const int EmoOrder = 62;

        private void OpenEmojiEditor() { if (covers == null) covers = frontend.GetComponent<RecoveredCoverCache>() ?? frontend.gameObject.AddComponent<RecoveredCoverCache>(); RecoveredSoundManager.PlayOneShot("SE_Tap"); if (emoDlg == null && !emoBusy) StartCoroutine(OpenEmojiEditorRoutine()); }

        private IEnumerator OpenEmojiEditorRoutine()
        {
            emoBusy = true; Spin(true); string lb = null, sb = null;
            yield return frontend.Services.FetchObserved(RecoveredReadContracts.EmoticonList, v => lb = v);
            yield return frontend.Services.FetchObserved(RecoveredReadContracts.ShopGoodsEmoticon, v => sb = v);
            Spin(false); emoBusy = false;
            if (lb == null) { Debug.LogWarning("[BBPC.Room] emoji editor: emoticon/list sin respuesta"); yield break; }
            emoAll = new List<RecoveredFriendsDialog.EmojiItem>(); foreach (var raw in SplitItems(lb)) { var it = ParseEmoRaw(raw); if (it != null) emoAll.Add(it); }
            emoGoods = new List<EmoGood>(); emoBanners = new List<EmoBannerData>();
            if (sb != null)
            {
                foreach (var raw in SplitItems(sb)) { var g = ParseGoodRow(raw); if (g != null) emoGoods.Add(g); }
                foreach (var raw in SplitItems(sb, "banners")) // ShopBannerModel {id,title,type,background,expiration,emoticon_goods_list}
                {
                    try
                    {
                        var b = JsonUtility.FromJson<EmoBannerHead>(raw); if (b == null) continue; var bd = new EmoBannerData { id = b.id, title = b.title, type = b.type, expiration = b.expiration, background = b.background != null ? new SongImage { urls = b.background.urls, uri = b.background.uri } : null };
                        foreach (var gr in SplitItems(raw, "emoticon_goods_list")) { var g = ParseGoodRow(gr); if (g != null) bd.goods.Add(g); }
                        if (bd.goods.Count > 0) emoBanners.Add(bd);
                    }
                    catch (Exception e) { Debug.LogWarning("[BBPC.Room] emoji editor: banner ilegible: " + e.Message); }
                }
            }
            SortEmoAll(); emoDirty = false;
            if (covers != null) covers.AllowRemote = Application.isPlaying; // las covers de los stickers se descargan del CDN
            emoDlg = BuildDialog(EmojiPack, "EmoticonShopDialog", "EmoticonShopDialog", EmoOrder); if (emoDlg == null) yield break;
            Debug.Log("[BBPC.Room] emoji editor: propios=" + emoAll.Count + " tienda=" + emoGoods.Count);
            // EmoticonShopDialog.LoadGiftBagBanner: sin banners el bannerParent se oculta; EmojiButton (moneda dorada junto a la burbuja) visible; Slider = FixedSizedScrollerSlider (no portado).
            Show(emoDlg, "Banner", false);
            var emoBtn = emoDlg.Find("EmojiButton"); if (emoBtn != null && emoBtn.TryGetComponent<Button>(out var emoB)) emoB.enabled = false; // EmoticonComponent.InitUI(EditMode): emojiButton.enabled = (mode != EditMode) -> sin listener efectivo (Start b__14_0 solo para UseMode)
            // Slider = FixSizedScrollerSlider: se engancha en BuildShopGrid
            var pw = emoDlg.Find("PopupWindow"); if (pw != null) pw.SetActive(false);
            var cb = emoDlg.Find("EditEmoticonCell"); if (cb != null) cb.SetActive(false); cb = emoDlg.Find("EditEmoticonCellRev"); if (cb != null) cb.SetActive(false);
            var bg = emoDlg.Find("bg"); if (bg != null && bg.TryGetComponent<Button>(out var bgb)) { bgb.transition = Selectable.Transition.None; bgb.onClick.RemoveAllListeners(); bgb.onClick.AddListener(CloseEmojiEditor); }
            var pg = emoDlg.Find("Page"); if (pg != null) WireIn(pg.transform.Find("CloseButton"), CloseEmojiEditor); // el CloseButton de Page (las celdas plantilla tienen otro)
            var da = emoDlg.Find("AddButton"); if (da != null && da.TryGetComponent<Button>(out var ab)) { ab.transition = Selectable.Transition.None; ab.onClick.RemoveAllListeners(); ab.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Debug.Log("[BBPC.Room] emoji editor: AddButton (compra IAP de diamantes) no portado"); }); }
            RefreshEmoDiamonds();
            yield return BuildMyList(); yield return BuildShopGrid(); BuildEmoBanners();
        }

        // Entrada desde el panel VS (PersonalEditorButtons.editEmoButton -> StartEditor -> CreateEditEmojiDialog).
        public void OpenEmojiEditorFromHome() { OpenEmojiEditor(); }

        private void RefreshEmoDiamonds() { try { SetText(emoDlg, "DiamondsText", frontend.Account.Wealth.diamond.ToString(CultureInfo.InvariantCulture)); } catch (Exception) { } }

        // ---- datos ----
        private static EmoGood ParseGoodRow(string raw)
        {
            try
            {
                var r = JsonUtility.FromJson<EmoShopRow>(raw); if (r == null || r.emoticon == null || string.IsNullOrEmpty(r.emoticon.eid)) return null; var inner = Regex.Match(raw, @"""emoticon""\s*:\s*(\{)").Groups[1];
                return new EmoGood { e = ParseEmoRaw(ExtractObject(raw, inner.Index)), original = r.original_price, discount = Regex.IsMatch(raw, @"""discount_price""\s*:\s*\d") ? r.discount_price : -1, owned = r.owned };
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Room] emoji editor: item de tienda ilegible: " + e.Message); return null; }
        }
        private static List<string> SplitItems(string body, string key = "items")
        {
            var res = new List<string>(); int i = body.IndexOf("\"" + key + "\"", StringComparison.Ordinal); if (i < 0) return res; i = body.IndexOf('[', i); if (i < 0) return res;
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
        // EmoticonShopDialog: ShopScrollView (EnhancedScroller) con filas MultipleEmoticonShopCell = prefab EmoticonShopCellRow (4 EmoticonShopCell por fila, alto 212).
        private IEnumerator BuildShopGrid()
        {
            var sv = emoDlg.Find("ShopScrollView"); var content = FindUnder(sv, "Content"); if (content == null) { Debug.LogWarning("[BBPC.Room] emoji editor: Content de tienda ausente"); yield break; }
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = EmojiPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "EmoticonShopCellRow") : null;
            if (sc == null) { Debug.LogWarning("[BBPC.Room] EmoticonShopCellRow ausente: " + RecoveredUiPacks.LastError); yield break; }
            for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);
            if (content.TryGetComponent<VerticalLayoutGroup>(out var vl)) { vl.childControlHeight = true; vl.childForceExpandHeight = false; vl.childControlWidth = true; vl.childForceExpandWidth = true; }
            if (content.GetComponent<ContentSizeFitter>() == null) { var f = content.gameObject.AddComponent<ContentSizeFitter>(); f.verticalFit = ContentSizeFitter.FitMode.PreferredSize; }
            var sr = sv != null ? sv.GetComponent<ScrollRect>() : null; if (sr != null) { sr.horizontal = false; sr.vertical = true; sr.movementType = ScrollRect.MovementType.Clamped; if (sr.content == null) sr.content = content as RectTransform; } if (sr != null && sv.transform.parent != null) { var sl = sv.transform.parent.Find("Slider"); if (sl != null && sl.TryGetComponent<Slider>(out var slc) && sv.transform.parent.GetComponent<RecoveredScrollerSlider>() == null) sv.transform.parent.gameObject.AddComponent<RecoveredScrollerSlider>().Init(sr, slc); }
            var cr = (RectTransform)content; cr.anchorMin = new Vector2(0, 1); cr.anchorMax = new Vector2(1, 1); cr.pivot = new Vector2(0.5f, 1); cr.anchoredPosition = Vector2.zero; cr.sizeDelta = new Vector2(0, cr.sizeDelta.y);
            for (int i = 0; i < emoGoods.Count; i += 4)
            {
                if (content == null) yield break;
                var ct = RecoveredUiBuilder.Build(pack, sc, content, frontend.PortraitCamera);
                var row = ct.Find("EmoticonShopCellRow"); if (row == null) { Destroy(ct.Root); continue; }
                row.transform.SetParent(content, false); Destroy(ct.Root);
                var le = row.GetComponent<LayoutElement>() ?? row.AddComponent<LayoutElement>(); le.preferredHeight = 212;
                for (int k = 0; k < 4; k++)
                {
                    var cell = FindDeep(row.transform, "Cell" + (k + 1)); if (cell == null) continue;
                    if (i + k >= emoGoods.Count) { cell.gameObject.SetActive(false); continue; }
                    PaintShopCell(cell.gameObject, pack, emoGoods[i + k]);
                }
                if ((i / 4) % 3 == 2) yield return null;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content as RectTransform);
        }
        // EmoticonShopCell.RefreshUI: precio = discount ?? original; el padre de PriceText (DiamondObj) se oculta si owned; OwnedObj visible si owned; bgSprites[owned?1:0]; cover 132x132 (CoverModel).
        private void PaintShopCell(GameObject cell, RecoveredUiData pack, EmoGood g)
        {
            var raw = FindDeep(cell.transform, "EmojiRawImage");
            if (raw != null && raw.TryGetComponent<RawImage>(out var ri) && g.e.cover != null) { raw.gameObject.SetActive(true); var cbd = raw.GetComponent<RecoveredCoverBinding>() ?? raw.gameObject.AddComponent<RecoveredCoverBinding>(); cbd.fitBox = new Vector2(132, 132); cbd.Bind(covers, g.e.cover, ri, null, true, true); } // CoverModel 132x132: con el rect del padre (layout aun sin calcular, ancho 0) la imagen salia de tamano 0
            var pt = FindDeep(cell.transform, "PriceText"); if (pt != null && pt.TryGetComponent<Text>(out var ptx)) { ptx.supportRichText = false; ptx.text = g.Price.ToString(CultureInfo.InvariantCulture); }
            SetActiveDeep(cell.transform, "DiamondObj", !g.owned); SetActiveDeep(cell.transform, "OwnedObj", g.owned);
            var bgs = RecoveredUiPacks.Find(pack, g.owned ? "shangpinyigoumaidi" : "shangpindi"); if (bgs != null && cell.TryGetComponent<Image>(out var bgi)) bgi.sprite = bgs;
            if (cell.TryGetComponent<Button>(out var btn)) { btn.interactable = true; btn.transition = Selectable.Transition.None; btn.onClick.RemoveAllListeners(); btn.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); ShowEmoPanel(null, g); }); }
        }

        // ---- banners (GiftBagBanner: un BannerCell = ShopBannerCell por ShopBannerModel) ----
        // Precio = suma de los emoticonos NO poseidos (ShopBannerModel.GetGoodsOriginalPrice/DiscountPrice: Where(!owned).Sum). Click -> PurchaseBanner/BuyEmoticonBundleDialog: no portado (formato del POST de banner de emoticono sin confirmar).
        private sealed class EmoBannerCarousel : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler
        {
            public readonly List<RectTransform> Items = new List<RectTransform>(); public readonly List<Transform> Dots = new List<Transform>();
            private RectTransform viewport; private int index; private float offset, velocity, autoAt, startOffset, startLocal; private bool dragging;
            public void Init(RectTransform host) { viewport = host; autoAt = Time.unscaledTime; }
            private float Local(UnityEngine.EventSystems.PointerEventData e) { RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, e.position, e.pressEventCamera, out var p); return p.x; }
            public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData e) { dragging = true; startOffset = offset; startLocal = Local(e); velocity = 0; }
            public void OnDrag(UnityEngine.EventSystems.PointerEventData e) { offset = startOffset + (Local(e) - startLocal); }
            public void OnEndDrag(UnityEngine.EventSystems.PointerEventData e) { dragging = false; autoAt = Time.unscaledTime; float w = Mathf.Max(1f, viewport.rect.width); if (offset < -w * .2f) Step(1); else if (offset > w * .2f) Step(-1); }
            private void Step(int d) { int n = Items.Count; if (n < 2) return; index = (index + d + n) % n; offset += d * Mathf.Max(1f, viewport.rect.width); autoAt = Time.unscaledTime; }
            private void Update()
            {
                int n = Items.Count; if (n == 0 || viewport == null) return;
                if (!dragging) { if (n > 1 && Time.unscaledTime - autoAt > 5f) Step(1); offset = Mathf.SmoothDamp(offset, 0f, ref velocity, .18f, Mathf.Infinity, Time.unscaledDeltaTime); }
                float w = Mathf.Max(1f, viewport.rect.width);
                for (int i = 0; i < n; i++)
                {
                    if (Items[i] == null) continue;
                    int d = ((i - index) % n + n) % n; if (d > n / 2) d -= n;
                    Items[i].anchoredPosition = new Vector2(d * w + offset, 0); Items[i].gameObject.SetActive(Mathf.Abs(d * w + offset) < w * 1.01f);
                }
                for (int i = 0; i < Dots.Count; i++) { var ind = Dots[i] != null ? Dots[i].Find("Indicator") : null; if (ind != null) ind.gameObject.SetActive(i == index); }
            }
        }
        private void BuildEmoBanners()
        {
            if (emoDlg == null || emoBanners == null || emoBanners.Count == 0) return;
            var gb = emoDlg.Find("GiftBagBanner"); var vp = gb != null ? gb.transform.Find("Viewport") : null; var table = gb != null ? gb.transform.Find("Index Table") : null;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = EmojiPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "BannerCell") : null;
            if (vp == null || sc == null) { Debug.LogWarning("[BBPC.Room] emoji editor: GiftBagBanner/BannerCell ausente"); return; }
            GameObject dotTpl = null; if (table != null && table.childCount > 0) { dotTpl = table.GetChild(0).gameObject; dotTpl.SetActive(false); }
            for (int i = vp.childCount - 1; i >= 0; i--) Destroy(vp.GetChild(i).gameObject);
            var car = gb.GetComponent<EmoBannerCarousel>() ?? gb.AddComponent<EmoBannerCarousel>(); car.Init((RectTransform)vp);
            car.Items.Clear(); car.Dots.Clear(); if (table != null) for (int i = table.childCount - 1; i >= 1; i--) Destroy(table.GetChild(i).gameObject);
            // IndexTableManager.ChangeLayoutGroup (Ghidra): HorizontalLayoutGroup con childAlignment=4 (MiddleCenter) y childControlWidth=false.
            if (table != null && table.TryGetComponent<HorizontalLayoutGroup>(out var ihl)) { ihl.childAlignment = TextAnchor.MiddleCenter; ihl.childControlWidth = false; }
            foreach (var b in emoBanners)
            {
                var ct = RecoveredUiBuilder.Build(pack, sc, vp, frontend.PortraitCamera); var cell = ct.Find("BannerCell"); if (cell == null) { Destroy(ct.Root); continue; }
                cell.transform.SetParent(vp, false); Destroy(ct.Root);
                var rt = (RectTransform)cell.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one;
                var bg = FindDeep(rt, "Background"); if (bg != null && bg.TryGetComponent<RawImage>(out var bri) && b.background != null) { bg.gameObject.SetActive(true); (bg.GetComponent<RecoveredCoverBinding>() ?? bg.gameObject.AddComponent<RecoveredCoverBinding>()).Bind(covers, b.background, bri, null, true, true); }
                int orig = 0, disc = 0; bool avail = false; foreach (var g in b.goods) if (!g.owned) { orig += g.original; disc += g.Price; avail = true; }
                var op = FindDeep(rt, "OriginalPrice"); var dp = FindDeep(rt, "DiscountPrice");
                if (op != null) { var t = FindDeep(op, "PriceText"); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = orig.ToString(CultureInfo.InvariantCulture); op.gameObject.SetActive(disc != orig); }
                if (dp != null) { var t = FindDeep(dp, "PriceText"); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = disc.ToString(CultureInfo.InvariantCulture); }
                SetActiveDeep(rt, "Content", avail); SetActiveDeep(rt, "Owned", !avail); SetActiveDeep(rt, "Loading", false);
                if (cell.TryGetComponent<Button>(out var cb)) { var bb = b; cb.interactable = true; cb.transition = Selectable.Transition.None; cb.onClick.RemoveAllListeners(); cb.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); OpenBundleDialog(bb); }); }
                car.Items.Add(rt);
                if (dotTpl != null) { var dot = Instantiate(dotTpl, table); dot.SetActive(true); car.Dots.Add(dot.transform); }
            }
            Show(emoDlg, "Banner", car.Items.Count > 0);
            // GiftBagBanner: AspectRatioFitter modo 3 (FitInParent) del prefab; Banner recibe su alto del VerticalLayoutGroup de Scaled (force expand, 1/3 del sobrante). El ancho/alto salen del ARF (el conversor ahora exporta AspectRatioFitter).
            Canvas.ForceUpdateCanvases();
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
            if (cell != null) StartCoroutine(RecoveredStickerAsset.ShowInto(cell, item.raw, false)); // EditEmoticonCell.RefreshData -> ShowEmoticonComponent.LoadEmojiObj: prefab real del sticker (no la cover)
            SetActiveDeep(tr, "SpriteLoadingIndicator", true); // LoadEmojiObj: indicador visible hasta que carga el prefab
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
            var pv = FindDeep(tr, "PreviewButton"); if (pv != null && pv.TryGetComponent<Button>(out var pvb)) { pvb.interactable = true; pvb.transition = Selectable.Transition.None; pvb.onClick.RemoveAllListeners(); var pcell = cell; var praw = item.raw; pvb.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (pcell != null) StartCoroutine(RecoveredStickerAsset.ShowInto(pcell, praw, true)); }); } // PreviewButton: vuelve a cargar el prefab y suena (sticker real; no hay mas animacion en el bundle)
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
        private void DestroyEmojiEditor() { KillBundleDialog(); ClosePanel(); if (emoInq != null) Kill(ref emoInq); Kill(ref emoDlg); }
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


        // ---- BuyEmoticonBundleDialog (GetDialog/InitGoods/InitPrice) + EmoticonShopDialog.PurchaseBanner ----
        private RecoveredUiTree emoBundle; private GameObject emoBundlePreview;
        private static readonly int[][] BundleLayouts = { new int[0], new[] { 1 }, new[] { 2 }, new[] { 3 }, new[] { 4 }, new[] { 3, 2 } }; // emoticonLayouts del prefab (typetree); n>5: Layout(n) = bloques de nMaxEachRow=4 + resto
        private static int[] BundleLayout(int n) { if (n < BundleLayouts.Length) return BundleLayouts[n]; var l = new List<int>(); while (n > 4) { l.Add(4); n -= 4; } l.Add(n); return l.ToArray(); }
        private void OpenBundleDialog(EmoBannerData b)
        {
            if (emoBundle != null || b == null || emoBusy) return;
            if (!b.goods.Any(g => !g.owned)) return; // ShopBannerModel.IsPurchaseAvailable
            emoBundle = BuildDialog(EmojiPack, "BuyEmoticonBundleDialog", "BuyEmoticonBundleDialog", EmoOrder + 8); if (emoBundle == null) return;
            Debug.Log("[BBPC.Room] BuyEmoticonBundleDialog: banner " + b.id + " (" + b.title + ") items=" + b.goods.Count);
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = EmojiPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "EmoticonBundleCell") : null;
            SetText(emoBundle, "EmotionStoreText", b.title);
            var ec = emoBundle.Find("EditEmoticonCell"); if (ec != null) ec.SetActive(false);
            var layout = BundleLayout(b.goods.Count); int gi = 0;
            for (int r = 0; r < layout.Length && r < 2 && sc != null; r++)
            {
                var row = emoBundle.Find("Row" + (r + 1)); if (row == null) continue;
                for (int k = 0; k < layout[r] && gi < b.goods.Count; k++, gi++)
                {
                    var ct = RecoveredUiBuilder.Build(pack, sc, row.transform, frontend.PortraitCamera); var cell = ct.Find("EmoticonBundleCell"); if (cell == null) { Destroy(ct.Root); continue; }
                    cell.transform.SetParent(row.transform, false); Destroy(ct.Root);
                    foreach (var extra in new[] { "RarityIcon", "UpgradeIcon", "Upgrade", "MAX" }) SetActiveDeep(cell.transform, extra, false);
                    var g = b.goods[gi]; var icon = FindDeep(cell.transform, "BFIcon");
                    if (icon != null) icon.gameObject.SetActive(true); // BFIcon nace inactivo en el prefab: sin activarlo el binding (isActiveAndEnabled) descarta la descarga
                    if (icon != null && icon.TryGetComponent<RawImage>(out var ri) && g.e.cover != null) { var cbd = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); cbd.fitBox = new Vector2(152, 152); cbd.Bind(covers, g.e.cover, ri, null, true, true); }
                    if (cell.TryGetComponent<Button>(out var cbt)) { var gg = g; cbt.interactable = true; cbt.transition = Selectable.Transition.None; cbt.onClick.RemoveAllListeners(); cbt.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); ShowBundlePreview(gg, cell.transform); }); }
                }
            }
            int orig = 0, disc = 0; foreach (var g in b.goods) if (!g.owned) { orig += g.original; disc += g.Price; }
            var op = emoBundle.Find("OriginalPrice"); var opt = op != null ? FindDeep(op.transform, "PriceText") : null; if (opt != null && opt.TryGetComponent<Text>(out var otx)) { otx.supportRichText = false; otx.text = orig.ToString(CultureInfo.InvariantCulture); }
            var dp = emoBundle.Find("DiscountPrice"); var dpt = dp != null ? FindDeep(dp.transform, "PriceText") : null; if (dpt != null && dpt.TryGetComponent<Text>(out var dtx)) { dtx.supportRichText = false; dtx.text = disc.ToString(CultureInfo.InvariantCulture); }
            Wire(emoBundle, "CloseButton", CloseBundleDialog);
            Wire(emoBundle, "Buy", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); BundleBuyClick(b, disc); });
        }
        private void CloseBundleDialog() { RecoveredSoundManager.PlayOneShot("SE_Tap"); KillBundleDialog(); }
        private void KillBundleDialog() { emoBundlePreview = null; if (emoBundle != null) Kill(ref emoBundle); }
        // InitGoods.b__0: muestra previewCell (EditEmoticonCell) con el emoticono pulsado (RefreshUI(2): vista de poseido, sin botones de compra/fijar).
        private void ShowBundlePreview(EmoGood g, Transform at)
        {
            var tpl = emoBundle != null ? emoBundle.Find("EditEmoticonCell") : null; if (tpl == null) return;
            if (emoBundlePreview != null) Destroy(emoBundlePreview);
            emoBundlePreview = Instantiate(tpl, tpl.transform.parent); emoBundlePreview.name = "BundlePreview"; emoBundlePreview.transform.SetAsLastSibling();
            // b__0: previewCell.position = celda pulsada; anchoredPosition += EditEmoticonCell.offset (typetree: (0,254)); SetActive; RefreshUI(Preview=2).
            if (at != null) emoBundlePreview.transform.position = at.position; var prt = (RectTransform)emoBundlePreview.transform; prt.anchoredPosition += new Vector2(0f, 254f); emoBundlePreview.SetActive(true);
            var tr = emoBundlePreview.transform; var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = EmojiPack });
            var cell = FindDeep(tr, "EmojiTransform");
            if (cell != null) StartCoroutine(RecoveredStickerAsset.ShowInto(cell, g.e.raw, false)); // previewCell.RefreshData -> LoadEmojiObj: prefab real del sticker
            SetActiveDeep(tr, "SpriteLoadingIndicator", true); // LoadEmojiObj: indicador visible hasta que carga el prefab
            var bgImg = tr.GetComponent<Image>(); var bgs = RecoveredUiPacks.Find(pack, "goumaixingqingdi"); if (bgImg != null && bgs != null) bgImg.sprite = bgs; // RefreshUI(2): bgSprite[0] = goumaixingqingdi, precio visible, Buy/Top/Hide ocultos
            SetActiveDeep(tr, "DiamondObj", true); var ppt = FindDeep(tr, "PriceText"); if (ppt != null && ppt.TryGetComponent<Text>(out var pptx)) { pptx.supportRichText = false; pptx.text = g.Price.ToString(CultureInfo.InvariantCulture); }
            SetActiveDeep(tr, "BuyButton", false); SetActiveDeep(tr, "TopButton", false); SetActiveDeep(tr, "HideButton", false);
            var pv = emoBundlePreview;
            WireIn(tr, "CloseButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (pv != null) Destroy(pv); });
        }
        // PurchaseBanner: sin diamantes -> InquiryAppendDiamond (IAP, no portado); si alcanza -> ConfirmPurchaseDialog(price, title) -> Confirm.
        private void BundleBuyClick(EmoBannerData b, int disc)
        {
            int have = 0; try { have = frontend.Account.Wealth.diamond; } catch (Exception) { }
            if (have < disc) { Debug.Log("[BBPC.Room] bundle: diamantes insuficientes (" + have + " < " + disc + "): el original abre la compra IAP de diamantes (InquiryAppendDiamond), no portada"); return; }
            var d = RecoveredShopDialogs.OpenConfirmPurchase(frontend, null, disc, b.title, () => StartCoroutine(PurchaseBundle(b, disc)));
            if (d == null) Debug.LogWarning("[BBPC.Room] ConfirmPurchaseDialog no disponible");
        }
        // Confirm_0: GetPurchaseRequest(id=banner.id, GoodsType.EmoticonBanner=5, PType.Diamond=1, diamond=descuento, eids=GetEmoticonGoodsEids (todos)) -> CreatePurchaseParam case 5: {client_id,type,id,eids,diamond}.
        private string BundleBody(EmoBannerData b, int disc)
        {
            var sb = new StringBuilder("{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"type\":5,\"id\":\"" + b.id + "\",\"eids\":[");
            for (int i = 0; i < b.goods.Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(b.goods[i].e.eid).Append('"'); }
            return sb.Append("],\"diamond\":").Append(disc.ToString(CultureInfo.InvariantCulture)).Append('}').ToString();
        }
        private IEnumerator PurchaseBundle(EmoBannerData b, int disc)
        {
            if (emoBusy) yield break;
            string body = BundleBody(b, disc);
            if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_DRYRUN_TEAM") == "1") { Debug.Log("[BBPC.Room] DRYRUN POST " + RecoveredReadContracts.ShopGoodsPurchase + " body=" + body + " (sin POST)"); yield break; }
            Debug.Log("[BBPC.Room] POST " + RecoveredReadContracts.ShopGoodsPurchase + " body=" + body);
            emoBusy = true; Spin(true); string resp = null;
            yield return frontend.Services.PostRoomAction(RecoveredReadContracts.ShopGoodsPurchase, body, v => resp = v);
            Spin(false); emoBusy = false;
            if (resp == null || !resp.Contains("\"status\":1")) { RecoveredToast.ShowFavoriteTips(frontend, RecoveredLocalization.Text("purchase_failed", "Purchase failed")); yield break; }
            foreach (var g in b.goods)
            {
                g.owned = true; var sg = emoGoods.FirstOrDefault(x => x.e.eid == g.e.eid); if (sg != null) sg.owned = true;
                if (emoAll.All(x => x.eid != g.e.eid)) { g.e.state = 0; emoAll.Add(g.e); }
            }
            SortEmoAll(); KillBundleDialog(); BuildEmoBanners(); yield return BuildMyList(); yield return BuildShopGrid();
            yield return frontend.Services.RefreshWealth(WealthRefreshTrigger.Payment, w => { }); RefreshEmoDiamonds();
        }

        // ---- pruebas (RecoveredTestDriver "emoedit") ----
        // SOLO driver: abre el editor de decor / selector de canciones (pruebas de fotos).
        public void DebugOpenDecor() { if (Debug.isDebugBuild) OpenDecor(); }
        public void DebugOpenSongs() { if (!Debug.isDebugBuild) return; Debug.Log("[BBPC.Room] DebugOpenSongs isHost=" + isHost + " songs=" + (songs != null) + " inRoom=" + inRoom); OpenSongPicker(); if (songs != null) Debug.Log("[BBPC.Room] ChooseSongsDialog abierto"); else Debug.Log("[BBPC.Room] ChooseSongsDialog NO abierto (pack/estado)"); }
        public void DebugEmoEdit(string cmd)
        {
            if (emoDlg == null) { OpenEmojiEditor(); return; }
            if (cmd == "my" && emoAll.Count > 0) ShowEmoPanel(emoAll[0], null);
            else if (cmd == "shop" && emoGoods.Count > 0) ShowEmoPanel(null, emoGoods.FirstOrDefault(x => !x.owned) ?? emoGoods[0]);
            else if (cmd == "pin" && emoAll.Count > 0) OnTop(emoAll.FirstOrDefault(x => x.state == 0) ?? emoAll[0]);
            else if (cmd == "hide" && emoAll.Count > 0) OnHide(emoAll.FirstOrDefault(x => x.state == 0) ?? emoAll[0]);
            else if (cmd == "buy") { var g = emoGoods.FirstOrDefault(x => !x.owned) ?? emoGoods.FirstOrDefault(); if (g != null) OpenEmoInquiry(g); }
            else if (cmd == "confirm") { var g = emoGoods.FirstOrDefault(x => !x.owned) ?? emoGoods.FirstOrDefault(); if (g != null) { Kill(ref emoInq); StartCoroutine(PurchaseEmoji(g)); } }
            else if (cmd == "bundle") { var b = emoBanners.FirstOrDefault(); if (b != null) OpenBundleDialog(b); }
            else if (cmd == "bundlepreview") { var b = emoBanners.FirstOrDefault(); if (b != null && emoBundle != null) ShowBundlePreview(b.goods[0], emoBundle.Find("Row1") != null && emoBundle.Find("Row1").transform.childCount > 0 ? emoBundle.Find("Row1").transform.GetChild(0) : null); }
            else if (cmd == "bundlebuy") { var b = emoBanners.FirstOrDefault(); if (b != null) { int d = 0; foreach (var g in b.goods) if (!g.owned) d += g.Price; StartCoroutine(PurchaseBundle(b, d)); } }
            else if (cmd == "covers") { int on = 0, tot = 0; foreach (var ri in emoDlg.Root.GetComponentsInChildren<RawImage>(true)) { if (ri.name != "EmojiRawImage") continue; tot++; if (ri.enabled && ri.texture != null) on++; } Debug.Log("[BBPC.Room] emoji covers shop: cargadas " + on + "/" + tot + " activos=" + covers.ActiveRequests + " intentos=" + covers.NetworkAttempts + " err=" + covers.LastError); }
            else if (cmd == "close") CloseEmojiEditor();
        }
    }

    // Pages.MainRoom.Component.FixSizedScrollerSlider (0x295DC64): Slider visible solo si el contenido supera al viewport (LateUpdate);
    // scroll.onValueChanged -> slider.value = 1 - posicion normalizada (UpdateSliderValue); slider.onValueChanged -> scroll.verticalNormalizedPosition = 1 - valor (UpdateScrollPosition).
    public sealed class RecoveredScrollerSlider : MonoBehaviour
    {
        ScrollRect scroll; Slider slider;
        public void Init(ScrollRect s, Slider sl)
        {
            scroll = s; slider = sl; slider.minValue = 0f; slider.maxValue = 1f; slider.wholeNumbers = false;
            scroll.onValueChanged.AddListener(v => slider.SetValueWithoutNotify(1f - v.y));
            slider.onValueChanged.AddListener(v => scroll.verticalNormalizedPosition = 1f - v);
            slider.SetValueWithoutNotify(1f - scroll.verticalNormalizedPosition);
        }
        void LateUpdate()
        {
            if (scroll == null || slider == null || scroll.content == null || scroll.viewport == null) return;
            bool on = scroll.content.rect.height > scroll.viewport.rect.height;
            if (slider.gameObject.activeSelf != on) slider.gameObject.SetActive(on);
        }
    }
}
