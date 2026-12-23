using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Original Shop page (ShopPanel, already built by RecoveredNavigation from Recovered606/navigation) filled with the
    // original cell prefabs (RecoveredShop606/shop.json) bound to the own-account GET /beatmusic/shop/goods payload.
    //
    // Money rules (every purchase/spin spends in-game currency):
    //  * explicit two-step confirmation per button (first click arms, second click within 4 s sends);
    //  * a single request at a time, never retried automatically, inventory/wealth reconciled afterwards;
    //  * request bodies come from RecoveredServiceClient (PurchaseGoods/SpinLottery/RequestShopDiscount).
    // Purchase contracts (live captures):
    //  * banner offer : {type: banner.type, id: banner.id, rids:[rid], diamond: discount_price ?? original_price}
    //  * bf_store item: {type: 2, id: rid, rids:[rid], diamond: price shown}; with an active store discount the shown
    //    price is original * (100 - off) / 100 (real-game screenshots: 8800 -> 6160, 7800 -> 5460 at 30 % off).
    // Pending: "Check All" full-screen dialog (BFStoreDialog, local bundle heavydialog10), Legacy exhibition art (CDN NetPrefab),
    // probability/info dialogs, ad button, diamond SKUs (real money, disabled).
    public sealed class RecoveredShopScreen : MonoBehaviour
    {
        private const float ArmSeconds = 4f;
        private RecoveredFrontend frontend;
        private RecoveredUiData cells, sliderData; private RecoveredThemedDialog themedDialog; private RecoveredExplainDialog explainDialog;
        private RectTransform content;
        private RecoveredShopPayload store;
        private RecoveredCoverCache covers;
        private Text statusLabel;
        private RecoveredLegacyDialog legacyDialog;
        public bool DebugOpenThemed(int index = 0) { var z = store != null ? store.themed_lottery_zone : null; string fx = Debug.isDebugBuild ? System.IO.Path.Combine(Application.persistentDataPath, "themed_fixture.json") : null; /* env no llega al Player lanzado por bbpc_cli: archivo en persistentDataPath */ if (!string.IsNullOrEmpty(fx) && System.IO.File.Exists(fx)) { var fp = JsonUtility.FromJson<RecoveredShopPayload>(System.IO.File.ReadAllText(fx)); if (fp != null && fp.themed_lottery_zone != null && fp.themed_lottery_zone.Length > 0) z = fp.themed_lottery_zone; } if (themedDialog == null || z == null || z.Length == 0) return false; themedDialog.Open(z[Mathf.Clamp(index, 0, z.Length - 1)], () => { }); return true; }
        public RecoveredDiamondSku[] DiamondZone => store?.diamond_zone;
        public RecoveredThemedDialog ThemedForDebug { get { return themedDialog; } }
        public bool DebugOpenAllBf(bool premium) { var z = premium ? store?.vs_legacy_premium_zone : store?.vs_legacy_zone; if (legacyDialog == null || z == null || z.Length == 0) return false; legacyDialog.OpenAllBf(z[0], premium); return true; }
        private bool busy, open, loadedOnce;
        private float loadedAt; private long loadedAtMs; public bool NeedRefresh; private GameObject loadingMask;
        private readonly List<GameObject> spawned = new List<GameObject>();
        private Button armed; private Text armedLabel; private string armedText; private float armedAt;
        private RecoveredServiceClient Services => frontend.Services;
        public bool IsOpen => open;
        public int SpawnedCount => spawned.Count;

        // ---- setup -------------------------------------------------------------------------------------------------
        public void Initialize(RecoveredFrontend host)
        {
            frontend = host;
            var source = Resources.Load<TextAsset>("RecoveredShop606/shop");
            if (source == null) throw new InvalidOperationException("Original shop cell prefabs unavailable");
            cells = JsonUtility.FromJson<RecoveredUiData>(source.text);
            if (cells.sourceVersion != "6.0.6") throw new InvalidOperationException("Wrong shop prefab version");
            var sl = Resources.Load<TextAsset>("RecoveredSlider606/slider"); if (sl != null) sliderData = JsonUtility.FromJson<RecoveredUiData>(sl.text);
            var page = frontend.Navigation.Pages[MainPage.Shop];
            foreach (var pair in page.Objects)
                if (pair.Value.name == "Content" && pair.Value.GetComponent<VerticalLayoutGroup>() != null) { content = (RectTransform)pair.Value.transform; break; }
            if (content == null) throw new InvalidOperationException("Shop Content missing");
            foreach (var pair in page.Objects) if (pair.Value.name == "LoadingIndicator") { pageSpinner = pair.Value; if (pageSpinner.GetComponent<RecoveredLoadingIndicator>() == null) pageSpinner.AddComponent<RecoveredLoadingIndicator>(); pageSpinner.SetActive(false); break; }
            Debug.Log("[BBPC.Shop] page LoadingIndicator=" + (pageSpinner != null));
            covers = frontend.GetComponent<RecoveredCoverCache>() ?? frontend.gameObject.AddComponent<RecoveredCoverCache>();
            // Visible diagnostic line: the shop must never fail silently.
            var labelGo = new GameObject("ShopStatus", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(page.Root.transform, false);
            var lr = (RectTransform)labelGo.transform; lr.anchorMin = new Vector2(0, 0); lr.anchorMax = new Vector2(1, 0); lr.pivot = new Vector2(.5f, 0);
            lr.sizeDelta = new Vector2(-32, 90); lr.anchoredPosition = new Vector2(0, 170);
            statusLabel = labelGo.GetComponent<Text>(); statusLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            statusLabel.fontSize = 24; statusLabel.alignment = TextAnchor.LowerCenter; statusLabel.color = Color.yellow; statusLabel.raycastTarget = false; statusLabel.text = "";
            labelGo.transform.SetAsLastSibling();
            prefetch = true;
            try { legacyDialog = frontend.gameObject.AddComponent<RecoveredLegacyDialog>(); legacyDialog.Initialize(frontend, page.Root.transform); legacyDialog.OnProbability = z => RecoveredPrizePool.Show(frontend, z.probabilities, covers); legacyDialog.Sliders = sliderData; legacyDialog.Cells = cells; legacyDialog.Covers = covers; }
            catch (Exception e) { Debug.LogException(e); if (legacyDialog != null) Destroy(legacyDialog); legacyDialog = null; }
            try { explainDialog = frontend.gameObject.AddComponent<RecoveredExplainDialog>(); explainDialog.Initialize(frontend, page.Root.transform, covers, cells); }
            catch (Exception e) { Debug.LogException(e); explainDialog = null; }
            try { themedDialog = frontend.gameObject.AddComponent<RecoveredThemedDialog>(); themedDialog.Initialize(frontend, page.Root.transform, legacyDialog != null ? legacyDialog.Rewards : null, covers, cells); themedDialog.Explain = explainDialog; themedDialog.Sliders = sliderData; }
            catch (Exception e) { Debug.LogException(e); themedDialog = null; }
            // ShopManager.TryInitShopConfig (Splash): precarga de goods al inicio; la pagina se construye una vez y se reutiliza (no se destruye al cambiar de pestana).
            if (!busy && !loadedOnce) StartCoroutine(Load());
        }
        private bool prefetch;

        private void Say(string message)
        {
            Debug.Log("[BBPC.Shop] " + message);
            if (statusLabel != null) statusLabel.text = message ?? "";
            frontend.Report(message);
        }

        // NewNavigationBarController.JumpToShopBannerArea 0x28CBD90 -> ShopPanel.JumpToBannerByIndex 0x28F1CFC: con jumpIndex != 0 -> giftBagBanner.ScrollTo(jumpIndex) y shopScrollRect al tope (normalizedPosition 1).
        private BannerCarousel bannerCarousel; private readonly Dictionary<string, int> bannerFirstItem = new Dictionary<string, int>();
        public void JumpToBannerArea(string bannerId)
        {
            if (bannerCarousel == null || !bannerFirstItem.TryGetValue(bannerId ?? "", out var i) || i == 0) return;
            bannerCarousel.ScrollTo(i);
            var sr = content.GetComponentInParent<ScrollRect>(); if (sr != null) { sr.StopMovement(); sr.verticalNormalizedPosition = 1f; }
            Debug.Log("[BBPC.Shop] JumpToBannerArea id=" + bannerId + " item=" + i);
        }

        // NewNavigationBarController.JumpToShopLuckyDrawArea 0x28CCB1C (b__0 0x28CE2DC): selecciona Tienda, ForceRebuild y content.y = |y zona sorteos| + indice*451 (alto de panel del original).
        // En el port los paneles RafflePanel miden otra cosa: se usa la posicion real (borde superior) del panel numero `index` del slot de sorteos.
        public RecoveredLegacyDialog LegacyDlg => legacyDialog;
        // JumpToShop{ThemedLottery,VSLegacy,VSLegacyPremium}AreaAndOpen (popups de tienda): abre el dialogo de la loteria con pop_type 2/3/4.
        public void OpenPopupTarget(RecoveredRaffleZone z, int popType)
        {
            Action done = () => { NeedRefresh = true; Reload(); };
            if (popType == 2 && themedDialog != null) themedDialog.Open(z, done);
            else if (popType != 2 && legacyDialog != null) legacyDialog.Open(z, popType == 4, done);
        }
        public void JumpToLuckyDrawArea(int index) { StartCoroutine(JumpLucky(index)); }
        private IEnumerator JumpLucky(int index)
        {
            yield return null; Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            var sr = content.GetComponentInParent<ScrollRect>(); var slot = content.Find("RafflePanel") as RectTransform;
            if (slot == null) yield break;
            var target = index >= 0 && index < slot.childCount ? slot.GetChild(index) as RectTransform : slot;
            if (sr != null) sr.StopMovement();
            var c = new Vector3[4]; target.GetWorldCorners(c);
            float y = content.rect.yMax - content.InverseTransformPoint(c[1]).y;
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, y);
            Debug.Log("[BBPC.Shop] JumpToLuckyDrawArea index=" + index + " y=" + y);
        }

        public void SetOpen(bool value)
        {
            open = value;
            if (value) { RefreshWealthTexts(); Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate(content); } // la pagina estaba inactiva al poblar: sin esto el primer frame sale con Content H=0
            // ShopManager original: carga una vez al inicio y no recarga al volver de otra pestana.
            // ShopPanel.RefreshDialog (Ghidra 0x28EFD10): recarga si NeedRefresh, >12 h (43200000 ms) desde LastRefreshTime o se llego a EarliestRefreshTime; LoadData pone LoadingMaskDialog.
            if (value && !busy && ShouldReload()) StartCoroutine(Load());
            if (value && !firstOpenDone) { firstOpenDone = true; if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_TEST_SHOPDLG") == "1") StartCoroutine(TestDialogs()); if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_TEST_LOTTERY") == "1") StartCoroutine(TestLottery()); if (!busy) StartCoroutine(FirstOpenMask()); }
            if (value && busy) ShowMask(); else if (!value) HideMask();
        }

        // Primera entrada: el original muestra LoadingMaskDialog mientras LoadShop construye la pagina (unos frames).
        private bool firstOpenDone;
        // TEMPORAL (prueba): BBPC_TEST_SHOPDLG=1 abre ConfirmPurchase (yes solo loguea) y luego JumpToBfDialog.
        private IEnumerator TestDialogs()
        {
            float give = Time.unscaledTime + 150f; while ((store == null || !loadedPopulated || busy) && Time.unscaledTime < give) yield return null;
            yield return new WaitForSecondsRealtime(3f);
            var d = RecoveredShopDialogs.OpenConfirmPurchase(frontend, null, 7800, "TEST", () => Debug.Log("[BBPC.Shop] TEST yes (no POST)"));
            yield return new WaitForSecondsRealtime(4f);
            if (d != null) Destroy(d);
            if (store != null && store.banners != null && store.banners.Length > 0) OpenJumpToBf(store.banners[0]);
        }
        // SOLO Development Build + BBPC_TEST_LOTTERY=1: respuesta simulada (sin POST) con 1 diamante x300 + 2 roles de la tienda + 1 decor falso; lanza la misma ruta que Spin.
        private IEnumerator TestLottery()
        {
            float give = Time.unscaledTime + 150f; while ((store == null || !loadedPopulated || busy) && Time.unscaledTime < give) yield return null;
            yield return new WaitForSecondsRealtime(3f);
            var list = new List<RecoveredRewardModel> { new RecoveredRewardModel { type = 1, quantity = 300 } };
            var goods = store?.bf_store?.role_goods_list;
            if (goods != null) foreach (var g in goods) if (g?.role != null && list.Count < 3) list.Add(new RecoveredRewardModel { type = 2, quantity = 1, role = g.role });
            Debug.Log("[BBPC.Shop] TEST lottery simulada (sin POST) rewards=" + list.Count);
            yield return ShowSpinRewards(new RecoveredLotteryResultData { rewards = list.ToArray() }, new List<string>());
            Debug.Log("[BBPC.Shop] TEST lottery: animacion terminada");
        }
        private IEnumerator FirstOpenMask()
        {
            ShowMask(); Debug.Log("[BBPC.Shop] mask primera entrada t=" + Time.unscaledTime.ToString("F2"));
            for (int i = 0; i < 4; i++) { Debug.Log("[BBPC.Shop] frame " + Time.frameCount + " store=" + (store != null) + " populated=" + loadedPopulated + " busy=" + busy + " contentH=" + content.rect.height.ToString("F0") + " children=" + content.childCount + " pageActive=" + frontend.Navigation.Pages[MainPage.Shop].Root.activeInHierarchy); yield return null; }
            while (busy) yield return null;
            HideMask(); Debug.Log("[BBPC.Shop] mask oculta t=" + Time.unscaledTime.ToString("F2"));
        }
        private static long NowMs() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        private long EarliestRefreshMs()
        {
            long best = long.MaxValue, now = loadedAtMs;
            Action<long> consider = e => { if (e > now && e < best) best = e; };
            if (store == null) return best;
            if (store.banners != null) foreach (var b in store.banners) if (b != null) consider(b.expiration);
            foreach (var zs in new[] { store.themed_lottery_zone, store.vs_legacy_zone, store.vs_legacy_premium_zone, store.lottery_zone_v2 })
                if (zs != null) foreach (var z in zs) if (z != null) consider(z.expiration);
            var d = store.bf_store != null ? store.bf_store.discount : null; if (d != null) { consider(d.expiration); consider(d.refresh_ts); }
            return best;
        }
        private bool ShouldReload()
        {
            if (!loadedOnce || NeedRefresh) return true;
            long now = NowMs();
            if (now - loadedAtMs > 43200000L) return true;
            return now >= EarliestRefreshMs();
        }

        // DialogTool.CreateLoadingMaskDialog -> LoadingDialog.prefab original (lightdialog 1431501a..., convertido con UiPackWorker): Mask 25% negro + Loading girando.
        private const string LoadingPackMd5 = "1431501a796586d0795ad2757fea789c";
        private void ShowMask()
        {
            if (loadingMask != null) return;
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = LoadingPackMd5 });
                var scene = pack == null ? null : Array.Find(pack.scenes, sc => sc.name == "LoadingDialog");
                if (scene == null) { Debug.LogWarning("[BBPC.Shop] LoadingDialog: " + RecoveredUiPacks.LastError); return; }
                var tree = RecoveredUiBuilder.Build(pack, scene, frontend.transform, frontend.PortraitCamera);
                var root = tree.Root; root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
                RecoveredShopDialogs.Layer(root, 1000);
                var spin = tree.Find("Loading"); if (spin != null && spin.GetComponent<RecoveredLoadingIndicator>() == null) spin.AddComponent<RecoveredLoadingIndicator>();
                loadingMask = root; Debug.Log("[BBPC.Shop] LoadingMaskDialog mostrado");
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Shop] LoadingMaskDialog: " + e.Message); }
        }
        private void HideMask() { if (loadingMask != null) { loadingMask.SetActive(false); Destroy(loadingMask); loadingMask = null; } }

        private GameObject pageSpinner;
        // La pagina de la tienda trae su propio BFTicketCount/Diamonds (prefab con "-"): RefreshUI de la barra solo tocaba DiamondsText.
        private void RefreshWealthTexts()
        {
            var w = frontend.Account?.Wealth; var page = frontend.Navigation.Pages[MainPage.Shop];
            if (w == null || !(Services.WealthVerified || frontend.Account.HasPersistedServerWealth)) return;
            foreach (var pair in page.Objects)
            {
                if (pair.Value == null || !pair.Value.TryGetComponent<Text>(out var tx) || pair.Value.transform.IsChildOf(content)) continue;
                if (pair.Value.name == "CountText") tx.text = w.bf_draw_ticket.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        public void Reload() { if (!busy) StartCoroutine(Load()); }

        private IEnumerator Load()
        {
            busy = true;
            if (open) ShowMask();
            try
            {
                RecoveredShopPayload value = null;
                // If the online bootstrap is still running, wait for it (max 90 s) instead of failing with "sin datos".
                if (Services.Attempted && !Services.Finished)
                {
                    Say("Tienda: esperando identidad y hora…"); float giveUp = Time.unscaledTime + 90f;
                    while (!Services.Finished && Time.unscaledTime < giveUp) yield return null;
                }
                yield return Services.FetchShopGoods(v => value = v);
                if (value != null)
                {
                    store = value; loadedOnce = true; loadedAt = Time.unscaledTime; loadedAtMs = NowMs(); NeedRefresh = false;
                    long ko = RecoveredHitchDiag.Mark(); RecoveredPopupQueue.Offer(frontend, value, covers); RecoveredHitchDiag.Cost("Shop.PopupOffer", ko); // MainRoomPopupManager: Banner(2) y SBF(5), una vez por arranque
                    // Packs rotativos (cover_res_pack de lotería temática/Legacy) sin convertir: descarga + UiPackWorker una vez (RecoveredUiPacks.Ensure).
                    foreach (var zones in new[] { value.themed_lottery_zone, value.vs_legacy_zone, value.vs_legacy_premium_zone })
                        if (zones != null) foreach (var zone in zones) if (zone != null && zone.cover_res_pack != null) { yield return RecoveredUiPacks.Ensure(zone.cover_res_pack); var zpack = RecoveredUiPacks.Load(zone.cover_res_pack); yield return RecoveredUiPacks.Prewarm(zpack); yield return RecoveredFontWarmup.Run(zpack); }
                    try
                    {
                        Populate();
                        Say("");
                        if (!themedPreload) { themedPreload = true; StartCoroutine(PreloadThemed(value.themed_lottery_zone)); }
                    }
                    catch (Exception e) { Debug.LogException(e); Say("Tienda: error al montar celdas: " + e.GetType().Name + " " + e.Message); }
                }
                else
                {
                    Say("Tienda sin datos. " + (string.IsNullOrEmpty(Services.Status) ? "(sin estado del servicio)" : Services.Status));
                    if (!loadedOnce && !preloadRetried) { preloadRetried = true; StartCoroutine(RetryPreload()); } // ShopManager original precarga tras el login: reintentar cuando el arranque online termine
                }
            }
            finally { busy = false; HideMask(); }
        }
        // ShopManager guarda un PreloadRequest por resource_pack (+0x48) al recibir la tienda: el dialogo tematico se descarga y convierte de fondo; si se pulsa antes, RecoveredThemedDialog espera con la rueda.
        private bool themedPreload;
        private IEnumerator PreloadThemed(RecoveredRaffleZone[] zones)
        {
            if (zones == null) yield break;
            foreach (var zone in zones) if (zone != null && zone.resource_pack != null) yield return RecoveredUiPacks.Ensure(zone.resource_pack);
        }
        private bool preloadRetried;
        private IEnumerator RetryPreload()
        {
            float give = Time.unscaledTime + 240f;
            while (Time.unscaledTime < give && !Services.Finished) yield return null;
            while (busy) yield return null;
            if (!loadedOnce) yield return Load();
        }

        // ---- helpers -----------------------------------------------------------------------------------------------
        private void Clear()
        {
            foreach (var go in spawned) if (go != null) { go.SetActive(false); Destroy(go); }
            spawned.Clear(); armed = null;
        }

        private RecoveredUiTree Spawn(string prefab, Transform parent)
        {
            var scene = Array.Find(cells.scenes, s => s.name == prefab);
            if (scene == null) throw new InvalidOperationException("Missing shop prefab " + prefab);
            var tree = RecoveredUiBuilder.Build(cells, scene, parent, frontend.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, prefab, parent);
            foreach (var pair in tree.Objects)
            {
                if (pair.Value.name == "Loading" || pair.Value.name == "LoadingIndicator") pair.Value.SetActive(false);
                if (pair.Value.TryGetComponent<Button>(out var b)) b.interactable = false;
            }
            // Parent layout groups size their rows from LayoutElement: without it a nested panel reports no height and overlaps its neighbours.
            var r = scene.objects[0].rect;
            if (r != null && r.Length == 10)
            {
                var le = tree.Root.GetComponent<LayoutElement>() ?? tree.Root.AddComponent<LayoutElement>();
                if (r[7] > 0 && Mathf.Approximately(r[1], r[3])) le.preferredHeight = r[7];
                if (r[6] > 0 && Mathf.Approximately(r[0], r[2])) le.preferredWidth = r[6];
            }
            spawned.Add(tree.Root);
            return tree;
        }

        private static Transform P(RecoveredUiTree t, string path) => t.Root.transform.Find(path);
        private static void SetText(RecoveredUiTree t, string path, string value) { var x = P(t, path); if (x != null && x.TryGetComponent<Text>(out var text)) text.text = value ?? ""; }
        private static void Show(RecoveredUiTree t, string path, bool on) { var x = P(t, path); if (x != null) x.gameObject.SetActive(on); }
        private static void ClearSamples(Transform slot) { for (int i = slot.childCount - 1; i >= 0; i--) { var c = slot.GetChild(i).gameObject; c.SetActive(false); Destroy(c); } }
        private static void FitHeight(Transform t)
        {
            var f = t.GetComponent<ContentSizeFitter>() ?? t.gameObject.AddComponent<ContentSizeFitter>();
            f.horizontalFit = ContentSizeFitter.FitMode.Unconstrained; f.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private static string Remaining(long expirationMs)
        {
            if (expirationMs <= 0) return "";
            var span = TimeSpan.FromMilliseconds(expirationMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (span.TotalSeconds <= 0) return "";
            return RecoveredLocalization.Text("ends_in", "Ends in") + " " + RecoveredTimeText.RemainingString((long)span.TotalMilliseconds);
        }

        // ShopBannerCell.UpdateRemainTimeText (Ghidra 0x2677570): ends_in + "  <size=26><color=#FFCC00>" + TimeHelper.GetRemainingTimeString + "</color></size>";
        // ya vencido: ends_in + "  " + minute_singular("0"). El texto del prefab (BannerCell/RemainTime) es rich text.
        private static string BannerRemaining(long expirationMs)
        {
            string ends = RecoveredLocalization.Text("ends_in", "Ends in");
            long left = expirationMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string time = left > 0 ? RecoveredTimeText.RemainingString(left) : "";
            if (left <= 0 || time.Length == 0) return ends + "  " + RecoveredLocalization.Text("minute_singular", "_$$_").Replace("_$$_", "0");
            return ends + "  <size=26><color=#FFCC00>" + time + "</color></size>";
        }

        // BFStoreDiscountBar.UpdateRemainTime (Ghidra 0x2774C..): ends_in + " <color=#FFCC00>" + time + "</color>"; time = days (day_singular/plural when >=1 day), else hours, else minutes.
        private static string DiscountRemaining(long expirationMs)
        {
            var span = TimeSpan.FromMilliseconds(expirationMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            int n; string one, many;
            if (span.Days >= 1) { n = span.Days; one = "day_singular"; many = "day_plural"; }
            else if (span.Hours > 0) { n = span.Hours; one = "hour_singular"; many = "hour_plural"; }
            else { n = Math.Max(0, span.Minutes); one = "minute_singular"; many = "minute_plural"; }
            string time = RecoveredLocalization.Text(n != 1 ? many : one, "_$$_").Replace("_$$_", n.ToString()).Trim();
            return RecoveredLocalization.Text("ends_in", "Ends in") + " <color=#FFCC00>" + time + "</color>";
        }

        private void BindCover(RecoveredUiTree t, string path, SongImage image, bool authoredBox = false, Vector2 box = default)
        {
            var node = P(t, path); if (node == null || !node.TryGetComponent<RawImage>(out var raw) || image == null) return;
            node.gameObject.SetActive(true); // RawImage inactivo en el prefab: con el binding inactivo la descarga se descarta (isActiveAndEnabled)
            var binding = node.GetComponent<RecoveredCoverBinding>() ?? node.gameObject.AddComponent<RecoveredCoverBinding>();
            binding.useAuthoredBox = authoredBox; binding.fitBox = box;
            if (lazyCovers) { deferredCovers.Add(new KeyValuePair<RawImage, SongImage>(raw, image)); return; } // dialogo BF: solo se descargan las celdas visibles (EnhancedScroller)
            binding.Bind(covers, image, raw, null, false, true);
        }

        private void ApplyRarity(RecoveredUiTree t, string coverPath, RecoveredServerRole role)
        {
            var bg = P(t, coverPath); var icon = P(t, coverPath + "/RarityIcon");
            RecoveredRarity.Apply(cells, bg != null ? bg.GetComponent<Image>() : null, icon != null ? icon.GetComponent<Image>() : null, role);
        }

        // ---- layout ------------------------------------------------------------------------------------------------
        private void Populate()
        {
            var sr = content.GetComponentInParent<ScrollRect>(); float keepY = content.anchoredPosition.y; bool keep = loadedPopulated && sr != null;
            { long kk = RecoveredHitchDiag.Mark(); Clear(); RecoveredHitchDiag.Cost("Shop.Clear", kk); }
            if (store == null) return;
            // Bind into the authored slots of the original Content (GiftBagBanner, RafflePanel, BFStorePreviewPanel, ...).
            { var slot = content.Find("RafflePanel"); if (slot != null) FitHeight(slot); } lotteryAreas.Clear(); frontCanvases.Clear(); laidWidth = 0f;
            foreach (var name in new[] { "ThemeLotteryPanel", "VSLegacyPanel", "VSLegacyPremiumPanel" }) if (content.Find(name) is RectTransform zone) zone.sizeDelta = new Vector2(zone.sizeDelta.x, 0f); // la altura la da SizeLotteryAreas
            { long kk = RecoveredHitchDiag.Mark(); EnsureSlotHeights(); RecoveredHitchDiag.Cost("Shop.EnsureSlotHeights", kk); }
            { long kk = RecoveredHitchDiag.Mark(); AddBanners(); RecoveredHitchDiag.Cost("Shop.AddBanners", kk); }
            { long kk = RecoveredHitchDiag.Mark(); AddZones("ThemedLotteryPanel", "ThemeLotteryPanel", store.themed_lottery_zone); RecoveredHitchDiag.Cost("Shop.AddZonesThemedLotteryPan", kk); }
            { long kk = RecoveredHitchDiag.Mark(); AddZones("VSLegacyPanel", "VSLegacyPanel", store.vs_legacy_zone); RecoveredHitchDiag.Cost("Shop.AddZonesVSLegacyPanelVSL", kk); }
            { long kk = RecoveredHitchDiag.Mark(); AddZones("VSLegacyPremiumPanel", "VSLegacyPremiumPanel", store.vs_legacy_premium_zone); RecoveredHitchDiag.Cost("Shop.AddZonesVSLegacyPremiumP", kk); }
            { long kk = RecoveredHitchDiag.Mark(); AddZones("RafflePanel", "RafflePanel", store.lottery_zone_v2); RecoveredHitchDiag.Cost("Shop.AddZonesRafflePanelRaffl", kk); }
            { long kk = RecoveredHitchDiag.Mark(); AddBfStore(); RecoveredHitchDiag.Cost("Shop.AddBfStore", kk); }
            { long kk = RecoveredHitchDiag.Mark(); AddDiamonds(); RecoveredHitchDiag.Cost("Shop.AddDiamonds", kk); }
            { long kk = RecoveredHitchDiag.Mark(); RefreshWealthTexts(); RecoveredHitchDiag.Cost("Shop.RefreshWealthTexts", kk); }
            SizeLotteryAreas();
            { long kk = RecoveredHitchDiag.Mark(); LayoutRebuilder.ForceRebuildLayoutImmediate(content); RecoveredHitchDiag.Cost("Shop.LayoutRebuilderForceRebu", kk); }
            { long kk = RecoveredHitchDiag.Mark(); if (bfDialog != null) FillBfDialog(); RecoveredHitchDiag.Cost("Shop.ifbfDialognullFillBfDial", kk); }
            loadedPopulated = true;
            StartCoroutine(RelayoutNextFrames(keep ? keepY : (float?)null));
        }
        private bool loadedPopulated;

        // ShopPanel.LotteryArea<T>.CalculatePartHeight (6.1, 0x34F5F74): k = ancho del canvas / ancho del prefab; cada panel mide (ancho, alto*k) y la zona n*(alto*k + 25).
        // Scale(panel, k) solo lo redefine VSLegacyPanel: multiplica la escala de Container/PrefabParent (0,7 en el prefab).
        private sealed class LotteryPart { public RectTransform slot, panel, container; public Vector2 size; public Vector3 scale; }
        private readonly List<LotteryPart> lotteryAreas = new List<LotteryPart>();
        private void SizeLotteryAreas()
        {
            float width = content.rect.width; if (width < 1f) return;
            var heights = new Dictionary<RectTransform, float>();
            foreach (var part in lotteryAreas)
            {
                if (part.panel == null || part.slot == null || part.size.x <= 0f) continue;
                float k = width / part.size.x, h = part.size.y * k; part.panel.sizeDelta = new Vector2(width, h);
                if (part.panel.TryGetComponent<LayoutElement>(out var le)) { le.preferredWidth = width; le.preferredHeight = h; }
                if (part.container != null) part.container.localScale = part.scale * k;
                heights.TryGetValue(part.slot, out var sum); heights[part.slot] = sum + h + 25f;
            }
            foreach (var pair in heights) pair.Key.sizeDelta = new Vector2(pair.Key.sizeDelta.x, pair.Value);
        }

        // Fonts, sprites and fitters settle a frame later; rebuilding again avoids the stacked/overlapping first paint.
        private IEnumerator RelayoutNextFrames(float? restoreY = null)
        {
            for (int i = 0; i < 3; i++) { yield return null; if (content == null) yield break; long kr = RecoveredHitchDiag.Mark(); SizeLotteryAreas(); Canvas.ForceUpdateCanvases(); RecoveredHitchDiag.Cost("Shop.ForceUpdateCanvases", kr); kr = RecoveredHitchDiag.Mark(); LayoutRebuilder.ForceRebuildLayoutImmediate(content); RecoveredHitchDiag.Cost("Shop.Relayout", kr); if (restoreY.HasValue) content.anchoredPosition = new Vector2(content.anchoredPosition.x, restoreY.Value); }
        }

        // Content's VerticalLayoutGroup reads LayoutElement; slots authored with a fixed sizeDelta but no LayoutElement collapse to 0
        // (the BF store preview vanished after the discount bar grew). Give each such slot its authored height.
        private void EnsureSlotHeights()
        {
            for (int i = 0; i < content.childCount; i++)
            {
                var child = content.GetChild(i) as RectTransform; if (child == null) continue;
                if (child.GetComponent<LayoutElement>() != null || child.GetComponent<LayoutGroup>() != null && child.GetComponent<ContentSizeFitter>() != null) continue;
                if (!Mathf.Approximately(child.anchorMin.y, child.anchorMax.y) || child.sizeDelta.y <= 0f) continue;
                child.gameObject.AddComponent<LayoutElement>().preferredHeight = child.sizeDelta.y;
            }
        }

        private void AddDiamonds()
        {
            var rows = content.Find("Content");
            if (rows == null || store.diamond_zone == null) return;
            var rowSlots = new List<Transform>();
            for (int i = 0; i < rows.childCount; i++) if (rows.GetChild(i).name.StartsWith("LayoutGroup")) { ClearSamples(rows.GetChild(i)); rowSlots.Add(rows.GetChild(i)); }
            int n = 0;
            foreach (var sku in store.diamond_zone)
            {
                if (sku == null || rowSlots.Count == 0) continue;
                var t = Spawn("DiamondsPanel", rowSlots[Math.Min(n / 3, rowSlots.Count - 1)]); n++;
                SetText(t, "Text", sku.quantity.ToString());
                // DiamondSpriteHelper.GetDiamondSpriteByQuantity (Ghidra 0x2D8E938): one original sprite per pack size.
                var gem = P(t, "Image"); var gemSprite = Resources.Load<Sprite>("RecoveredRewards606/Sprites/" + RecoveredRewardsDialog.GemSpriteName(sku.quantity));
                if (gem != null && gemSprite != null && gem.TryGetComponent<Image>(out var gemImage)) gemImage.sprite = gemSprite;
                SetText(t, "BuyButton/Text", "—"); // real-money purchase: not implemented on Windows
            }
        }

        // ---- banners (swipe carousel) -------------------------------------------------------------------------------
        private sealed class BannerCarousel : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            public readonly List<RectTransform> Items = new List<RectTransform>();
            public readonly List<Image> Dots = new List<Image>();
            private RectTransform viewport; private int index; private float offset, velocity, autoAt, startOffset, startLocal; private bool dragging;
            public void ScrollTo(int i) { if (Items.Count == 0) return; index = Mathf.Clamp(i, 0, Items.Count - 1); offset = 0; velocity = 0; autoAt = Time.unscaledTime; }
            public void Init(RectTransform host) { viewport = host; autoAt = Time.unscaledTime; }
            private float Width => Mathf.Max(1f, viewport.rect.width);
            private float Local(PointerEventData e) { RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, e.position, e.pressEventCamera, out var p); return p.x; }
            public void OnBeginDrag(PointerEventData e) { dragging = true; startOffset = offset; startLocal = Local(e); velocity = 0; }
            public void OnDrag(PointerEventData e) { offset = startOffset + (Local(e) - startLocal); }
            public void OnEndDrag(PointerEventData e)
            {
                dragging = false; autoAt = Time.unscaledTime; float threshold = Width * .2f;
                if (offset < -threshold) Step(1); else if (offset > threshold) Step(-1);
            }
            private void Step(int direction) { int n = Items.Count; if (n < 2) return; index = (index + direction + n) % n; offset += direction * Width; autoAt = Time.unscaledTime; }
            private void Update()
            {
                int n = Items.Count; if (n == 0 || viewport == null) return;
                if (!dragging)
                {
                    if (n > 1 && Time.unscaledTime - autoAt > 4f) Step(1); // ShopPanel.StartBannerAutoPlay: Observable.Interval(TimeSpan.FromSeconds(4)) (Ghidra 0x28EF964)
                    offset = Mathf.SmoothDamp(offset, 0f, ref velocity, .18f, Mathf.Infinity, Time.unscaledDeltaTime);
                }
                float w = Width;
                for (int i = 0; i < n; i++)
                {
                    if (Items[i] == null) continue;
                    int d = ((i - index) % n + n) % n; if (d > n / 2) d -= n; // shortest circular distance
                    Items[i].anchoredPosition = new Vector2(d * w + offset, 0);
                    Items[i].gameObject.SetActive(Mathf.Abs(d * w + offset) < w * 1.01f);
                }
                for (int i = 0; i < Dots.Count; i++) if (Dots[i] != null && Dots[i].enabled != (i == index)) Dots[i].enabled = i == index;
            }
        }

        private void AddBanners()
        {
            var banner = content.Find("GiftBagBanner");
            var viewport = banner != null ? banner.Find("Viewport") : null;
            var table = banner != null ? banner.Find("Index Table") : null;
            bool any = false;
            if (viewport != null)
            {
                ClearSamples(viewport); if (table != null) ClearSamples(table);
                var carousel = banner.gameObject.GetComponent<BannerCarousel>();
                if (carousel != null) Destroy(carousel);
                carousel = banner.gameObject.AddComponent<BannerCarousel>(); carousel.Init((RectTransform)viewport);
                bannerCarousel = carousel; bannerFirstItem.Clear();
                spawned.Add(null); // placeholder keeps indices stable; the component dies with Populate via Destroy above
                // ShopPanel.LoadGiftBagBanner 0x28F1... : una ShopBannerCell por ShopBannerModel (UpdateBanner(banner)), no por personaje.
                if (store.banners != null)
                    foreach (var b in store.banners) if (b != null && b.enable != 0 && b.role_goods_list != null && b.role_goods_list.Length > 0)
                    {
                        var root = AddBanner(viewport, b); if (!bannerFirstItem.ContainsKey(b.id ?? "")) bannerFirstItem[b.id ?? ""] = carousel.Items.Count; carousel.Items.Add((RectTransform)root.transform); any = true;
                        if (table != null) AddDot(table, carousel);
                    }
            }
            // No offers: hide the empty carousel and its title instead of leaving a blank gap.
            if (banner != null) banner.gameObject.SetActive(any);
            var title = content.Find("GiftBagTitle"); if (title != null) title.gameObject.SetActive(any);
        }

        // IndexTableManager (Index Table): un BannerIndex blanco (gundongdianx, indexSize 32,3) por banner y un unico Indicator rosa (gongdianda, estirado) dentro del seleccionado.
        private void AddDot(Transform table, BannerCarousel carousel)
        {
            var dot = Spawn("BannerIndicator", table); if (!dot.Root.TryGetComponent<Image>(out var index)) return;
            var white = RecoveredUiBuilder.Asset<Sprite>(cells, "sharedassets3.assets:Sprite:gundongdianx"); var pink = index.sprite;
            dot.Root.name = "BannerIndex"; if (white != null) index.sprite = white; ((RectTransform)dot.Root.transform).sizeDelta = new Vector2(32.3f, 32.3f);
            var le = dot.Root.GetComponent<LayoutElement>(); if (le != null) le.preferredWidth = le.preferredHeight = 32.3f;
            var go = new GameObject("Indicator", typeof(RectTransform)); go.layer = dot.Root.layer; var rt = (RectTransform)go.transform; rt.SetParent(dot.Root.transform, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var im = go.AddComponent<Image>(); im.sprite = pink; im.raycastTarget = false; im.enabled = false; carousel.Dots.Add(im);
        }

        // ShopBannerCell.UpdateBanner 0x2677AD4: UpdatePrice = GetGoodsOriginalPrice / GetGoodsDiscountPrice (suma de los goods NO poseidos: Where(!owned).Sum), Owned si IsOwned (todos poseidos).
        // Clic (ShopPanel._LoadGiftBagBanner_b__51_0 0x28F3A9C): IsPurchaseAvailable (algun rol sin poseer) -> PurchaseBanner(todos los rids del banner, precio con descuento); si no -> JumpToBfDialog.
        private bool GoodOwned(RecoveredRoleGoods g) { return g.owned || Services.OwnsRole(new RecoveredBfOperation(RecoveredProfileFlag.BF, g.role.rid)); }
        private GameObject AddBanner(Transform viewport, RecoveredBanner banner)
        {
            var t = Spawn("BannerCell", viewport);
            int original = 0, price = 0; bool anyUnowned = false; var rids = new List<string>(); var names = new List<string>();
            foreach (var g in banner.role_goods_list)
            {
                if (g?.role == null) continue;
                rids.Add(g.role.rid); names.Add(g.role.title ?? g.role.rid);
                if (GoodOwned(g)) continue;
                anyUnowned = true; original += g.original_price; price += g.discount_price ?? g.original_price;
            }
            bool owned = !anyUnowned;
            BindCover(t, "Background", banner.background);
            SetText(t, "Content/OriginalPrice/Price/PriceText", original.ToString());
            SetText(t, "Content/DiscountPrice/Price/PriceText", price.ToString());
            Show(t, "Content/OriginalPrice", price != original);
            Show(t, "Content", !owned); Show(t, "Owned", owned);
            SetText(t, "RemainTime", BannerRemaining(banner.expiration));
            var button = t.Root.GetComponent<Button>();
            if (button != null)
            {
                var label = P(t, "Content/DiscountPrice/Price/PriceText")?.GetComponent<Text>();
                var b = banner; int p = price; var ridArr = rids.ToArray();
                WireBuy(button, label, string.Join(", ", names), p, owned || p < 0 ? null : (Action)(() => StartCoroutine(Buy(b.type, b.id, ridArr, p))));
                if (owned || p < 0) { button.interactable = true; button.transition = Selectable.Transition.None; button.onClick.AddListener(() => { if (!busy && confirmDialog == null) OpenJumpToBf(b); }); }
            }
            return t.Root;
        }

        // JumpToBfDialog (lessuseddialog 0cda37e7..., UiPackWorker) + OwnBfCell: RefreshList 0x28D6E60 (Content.sizeDelta.x = max(760, n*190), una celda por rol);
        // OwnBfCell.Refresh: NameText = role.title + BFCoverComponent.UpdateRole; OnClick 0x28D718C: cierra y manda JumpToRoleEventArgs(rid) (BusEvent 0x69) -> pagina de personajes.
        private const string OwnBfMd5 = "0cda37e76f47a0dbc15dddada2c4efc9";
        private GameObject jumpDialogRoot;
        private void OnDisable() { HideMask(); }
        private void OnDestroy() { HideMask(); }
        private void OpenJumpToBf(RecoveredBanner banner)
        {
            if (banner == null || banner.role_goods_list == null || banner.role_goods_list.Length == 0 || confirmDialog != null || jumpDialogRoot != null) return;
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = OwnBfMd5 });
                var dlgScene = pack == null ? null : Array.Find(pack.scenes, sc => sc.name == "JumpToBfDialog");
                var cellScene = pack == null ? null : Array.Find(pack.scenes, sc => sc.name == "OwnBfCell");
                if (dlgScene == null || cellScene == null) { Debug.LogWarning("[BBPC.Shop] JumpToBfDialog: " + RecoveredUiPacks.LastError); return; }
                var tree = RecoveredUiBuilder.Build(pack, dlgScene, frontend.transform, frontend.PortraitCamera);
                var root = tree.Root; jumpDialogRoot = root; root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
                RecoveredShopDialogs.Layer(root, 900);
                var title = RecoveredShopDialogs.Find(tree, "TitleText")?.GetComponent<Text>();
                if (title != null) title.text = RecoveredLocalization.Text("jump_to_own_bf", "Bundle purchased. Go to check character?");
                var contentT = RecoveredShopDialogs.Find(tree, "Content") as RectTransform;
                var list = new List<RecoveredServerRole>();
                // OwnBfCell.Refresh recibe solo el rid: el rol se resuelve contra los personajes propios (rarity_v2/icon completos); el del banner es el respaldo.
                var own = frontend.Account.ServerRoles;
                foreach (var g in banner.role_goods_list) if (g != null && g.role != null)
                {
                    RecoveredServerRole full = null;
                    if (own != null && own.bfs != null) foreach (var o in own.bfs) if (o != null && o.role != null && o.role.rid == g.role.rid) { full = o.role; break; }
                    list.Add(full ?? g.role);
                }
                if (contentT != null) contentT.sizeDelta = new Vector2(Math.Max(760, list.Count * 190), contentT.sizeDelta.y);
                Action close = () => { if (root != null) { root.SetActive(false); Destroy(root); } };
                foreach (var role in list)
                {
                    var ct = RecoveredUiBuilder.Build(pack, cellScene, contentT, frontend.PortraitCamera);
                    RecoveredUiBuilder.UseAuthoredLayoutRoot(ct, "OwnBfCell", contentT);
                    ct.Root.transform.localScale = Vector3.one;
                    var nm = ct.Root.transform.Find("NameText"); if (nm != null && nm.TryGetComponent<Text>(out var nt)) nt.text = role.title ?? role.rid;
                    Show(ct, "BFCover/UpgradeIcon", false);
                    var cover = P(ct, "BFCover"); var rarity = P(ct, "BFCover/RarityIcon");
                    RecoveredRarity.Apply(cells, cover != null ? cover.GetComponent<Image>() : null, rarity != null ? rarity.GetComponent<Image>() : null, role);
                    var icon = P(ct, "BFCover/BFIcon");
                    if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && role.icon != null)
                    {
                        icon.gameObject.SetActive(true);
                        var binding = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>();
                        binding.useAuthoredBox = true; binding.fitBox = ((RectTransform)icon).sizeDelta;
                        binding.Bind(covers, role.icon, raw, null, false, true);
                    }
                    var click = P(ct, "ClickButton");
                    if (click != null) { var r = role.rid; RecoveredShopDialogs.Wire(click, () => { Debug.Log("[BBPC.Shop] JumpToBf click rid=" + r); close(); frontend.SkinsScreen?.JumpToRole(r); frontend.Navigation.Select(MainPage.Character); }); }
                }
                RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "Close"), close);
                confirmDialog = null;
                Debug.Log("[BBPC.Shop] JumpToBfDialog abierto: " + list.Count + " roles");
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Shop] JumpToBfDialog: " + e.Message); }
        }

        // ---- BF store ----------------------------------------------------------------------------------------------
        // BFStoreCell.UpdateDiscount (Ghidra): price = (int)((off * -0.01f + 1f) * originalPrice) in float, truncated; the discount only applies when the role
        // is not owned, available >= 1 and the server time is before expiration. Verified against the decompiled cell.
        private static int DiscountedPrice(int original, RecoveredShopDiscount d) => (int)((d.off.GetValueOrDefault() * -0.01f + 1f) * original);

        private void AddBfStore()
        {
            var goods = store.bf_store?.role_goods_list;
            var bar = content.Find("BFStoreDiscountBar");
            var d = store.bf_store?.discount;
            bool discounted = d != null && d.available.GetValueOrDefault() > 0 && d.off.GetValueOrDefault() > 0;
            BindDiscountBar(bar, d, discounted);
            var preview = content.Find("BFStorePreviewPanel");
            var rowCell = preview != null ? preview.Find("BFStoreRowCell") : null;
            var row = rowCell != null ? rowCell.Find("GameObject") : null;
            if (row == null) return;
            ClearSamples(row);
            if (goods == null) return;
            int shown = 0;
            foreach (var good in goods)
            {
                if (good?.role == null || string.IsNullOrWhiteSpace(good.role.rid)) continue;
                if (shown++ >= 3) break; // the preview row shows three; "Check All" lists the rest
                AddBfCell(row, good, discounted ? d : null);
            }
            var all = content.Find("BFStoreCheckAllButton");
            if (all != null && all.TryGetComponent<Button>(out var allButton))
            {
                allButton.onClick.RemoveAllListeners(); allButton.interactable = goods.Length > 3;
                var captured = goods; var dd = discounted ? d : null;
                allButton.onClick.AddListener(() => { Debug.Log("[BBPC.Shop] Comprobar todo: click"); try { OpenBfDialog(); } catch (Exception e) { Debug.LogException(e); Say("Tienda BF: " + e.Message); } });
            }
        }

        private void BindDiscountBar(Transform bar, RecoveredShopDiscount d, bool discounted)
        {
            if (bar == null) return;
            {
                var barElement = bar.GetComponent<LayoutElement>() ?? bar.gameObject.AddComponent<LayoutElement>();
                barElement.preferredHeight = discounted ? 145f : 94f; // BFStoreDiscountBar.FULL_HEIGHT / NO_DISCOUNT_HEIGHT (dump.cs)
                var info = bar.Find("DiscoountContent"); var ask = bar.Find("GetDicountButton");
                if (info != null) info.gameObject.SetActive(discounted);
                if (ask != null)
                {
                    ask.gameObject.SetActive(!discounted);
                    if (ask.TryGetComponent<Button>(out var askButton))
                    {
                        var askLabel = ask.Find("Text") != null ? ask.Find("Text").GetComponent<Text>() : null;
                        Wire(askButton, askLabel, () => StartCoroutine(AskDiscount()));
                    }
                }
                var infoText = info != null ? info.Find("DiscountInfo/DiscountInfoText") : null;
                if (discounted && infoText != null && infoText.TryGetComponent<Text>(out var it))
                    it.text = RecoveredLocalization.Text("discount_left", "").Replace("_$$0$$_", d.off.ToString()).Replace("_$$1$$_", d.available.ToString()); // I18N.TextWithArgs("discount_left", off, available)
                var remain = info != null ? info.Find("DiscountRemainTime/DiscountRemainTimeText") : null;
                if (discounted && remain != null && remain.TryGetComponent<Text>(out var rt))
                {
                    rt.text = DiscountRemaining(d.expiration);
                }
            
            }
        }

        private IEnumerator AskDiscount()
        {
            if (busy) yield break;
            busy = true;
            try
            {
                RecoveredShopDiscount result = null;
                yield return Services.RequestShopDiscount(v => result = v);
                if (result != null && store?.bf_store != null) { store.bf_store.discount = result; Populate(); Say("Descuento: " + result.off + " % en las próximas " + result.available + " compras."); }
                else Say((Services.Status ?? "") + " No se reintenta.");
            }
            finally { busy = false; }
        }

        // ---- BFStoreDialog ("Comprobar todo"; original prefab from heavydialog10) -----------------------------------------------
        private GameObject bfDialog; private bool lazyCovers; private readonly List<KeyValuePair<RawImage, SongImage>> deferredCovers = new List<KeyValuePair<RawImage, SongImage>>();
        private RecoveredUiData bfStoreData;

        private void OpenBfDialog()
        {
            if (bfStoreData == null)
            {
                var a = Resources.Load<TextAsset>("RecoveredBfStore606/bfstore"); if (a == null) throw new InvalidOperationException("BFStoreDialog unavailable");
                bfStoreData = JsonUtility.FromJson<RecoveredUiData>(a.text);
            }
            CloseBfDialog();
            var scene = Array.Find(bfStoreData.scenes, x => x.name == "BFStoreDialog");
            var tree = RecoveredUiBuilder.Build(bfStoreData, scene, frontend.Navigation.Pages[MainPage.Shop].Root.transform, frontend.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, "BFStoreDialog", frontend.Navigation.Pages[MainPage.Shop].Root.transform);
            bfDialog = tree.Root;
            // BFStoreDialog es un dialogo a pantalla completa: el original no deja ver la barra de navegacion inferior (foto 25時_2026-11-30-00-05-43).
            if (frontend.Navigation.Bar?.Root != null) frontend.Navigation.Bar.Root.SetActive(false);
            // The authored root has no RectTransform (plain Transform, rect = []); its Canvas child carries the layout.
            var rect = bfDialog.transform as RectTransform; if (rect == null) rect = bfDialog.AddComponent<RectTransform>(); /* sin RectTransform el Canvas hijo estirado mide 0 */ if (rect != null) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
            // The authored Canvas child is a nested canvas with scale 0 / rect 0 (the original root canvas gets its scale from the scaler): stretch it to the page.
            if (bfDialog.transform.Find("Canvas") is RectTransform cr) { cr.localScale = Vector3.one; cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one; cr.offsetMin = cr.offsetMax = Vector2.zero; cr.anchoredPosition = Vector2.zero; }
            bfDialog.transform.SetAsLastSibling();
            foreach (var pair in tree.Objects) if (pair.Value.TryGetComponent<Button>(out var b)) b.interactable = false;
            var back = bfDialog.transform.Find("Canvas/Container/BackButton")?.GetComponent<Button>();
            if (back != null) { back.interactable = true; back.onClick.RemoveAllListeners(); back.onClick.AddListener(CloseBfDialog); }
            FillBfDialog();
            var cv = bfDialog.GetComponentInChildren<Canvas>(true); var rt = bfDialog.transform as RectTransform;
            Debug.Log("[BBPC.Shop] BFStoreDialog: pack=" + (bfStoreData != null) + " parent=" + bfDialog.transform.parent?.name + " activeInHierarchy=" + bfDialog.activeInHierarchy + " scale=" + bfDialog.transform.localScale
                + " rect=" + (rt != null ? rt.rect.ToString() : "sin RectTransform") + " canvas=" + (cv == null ? "null" : cv.renderMode + "/sort=" + cv.sortingOrder + "/override=" + cv.overrideSorting + "/cam=" + (cv.worldCamera != null ? cv.worldCamera.name : "null") + "/active=" + cv.gameObject.activeInHierarchy + "/scale=" + cv.transform.localScale));
        }

        private void CloseBfDialog() { lazyCovers = false; if (bfDialog != null) { bfDialog.SetActive(false); Destroy(bfDialog); bfDialog = null; } if (frontend.Navigation.Bar?.Root != null) frontend.Navigation.Bar.Root.SetActive(true); }

        private void FillBfDialog()
        {
            if (bfDialog == null || store?.bf_store == null) return;
            var d = store.bf_store.discount;
            bool discounted = d != null && d.available.GetValueOrDefault() > 0 && d.off.GetValueOrDefault() > 0;
            var diamonds = bfDialog.transform.Find("Canvas/Container/UserDiamondBar/DiamondsText");
            if (diamonds != null && diamonds.TryGetComponent<Text>(out var dt) && frontend.Account?.Wealth != null) dt.text = frontend.Account.Wealth.diamond.ToString();
            BindDiscountBar(bfDialog.transform.Find("Canvas/Container/Cotent/BFStoreDiscountBar"), d, discounted);
            var grid = bfDialog.transform.Find("Canvas/Container/Cotent/ScrollView/Viewport/Content");
            ClearSamples(grid);
            Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)bfDialog.transform); // el viewport mide 0 hasta el primer layout
            var g = grid.GetComponent<GridLayoutGroup>() ?? grid.gameObject.AddComponent<GridLayoutGroup>();
            var scene = Array.Find(cells.scenes, x => x.name == "BFStoreCell"); var size = scene.objects[0].rect;
            float width = Mathf.Max(300f, ((RectTransform)grid.parent).rect.width > 10f ? ((RectTransform)grid.parent).rect.width : 1080f);
            float cell = Mathf.Floor((width - 36f - 2 * 4f) / 3f);
            g.cellSize = new Vector2(cell, size[7]); g.spacing = new Vector2(4, 0); g.padding = new RectOffset(18, 18, 0, 0); // BFStoreRowCell: HLG padding 18, spacing 4; filas contiguas de 407
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = 3; g.childAlignment = TextAnchor.UpperCenter;
            var fit = grid.GetComponent<ContentSizeFitter>() ?? grid.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            lazyCovers = true; deferredCovers.Clear();
            if (store.bf_store.role_goods_list != null)
                foreach (var good in store.bf_store.role_goods_list)
                    if (good?.role != null && !string.IsNullOrWhiteSpace(good.role.rid)) AddBfCell(grid, good, discounted ? d : null);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)grid);
            lazyCovers = false; // las siguientes (tienda principal) enlazan al instante
            // Tras el layout final: con las celdas ya colocadas, Defer solo pide las que caen dentro del viewport (y las demas al hacer scroll).
            foreach (var dc in deferredCovers) if (dc.Key != null) RecoveredVisibleBind.Defer(dc.Key.gameObject, covers, dc.Value, dc.Key, dc.Key.TryGetComponent<RecoveredCoverBinding>(out var cb) ? cb.fitBox : default);
            var pendingCovers = new List<KeyValuePair<RawImage, SongImage>>(deferredCovers); deferredCovers.Clear();
            StartCoroutine(RetryBfCovers(bfDialog, pendingCovers));
        }

        // VisibleBind no reintenta: una descarga caida (timeout 15 s + retryAfter 30 s del cache) dejaba el rect vacio para siempre.
        // Pasados 12 s sin imagen se vuelve a pedir; Defer solo enlaza si la celda esta (casi) visible.
        private IEnumerator RetryBfCovers(GameObject dialog, List<KeyValuePair<RawImage, SongImage>> pending)
        {
            var since = new Dictionary<RawImage, float>();
            while (dialog != null && dialog == bfDialog)
            {
                yield return new WaitForSecondsRealtime(5f);
                foreach (var pc in pending)
                {
                    var raw = pc.Key; if (raw == null || raw.enabled && raw.texture != null) { continue; }
                    float t; if (!since.TryGetValue(raw, out t)) { since[raw] = Time.unscaledTime; continue; }
                    if (Time.unscaledTime - t < 12f) continue;
                    since[raw] = Time.unscaledTime;
                    if (!raw.gameObject.activeInHierarchy) continue;
                    Debug.Log("[BBPC.Shop] portada BF sin cargar, reintento: " + raw.transform.parent?.parent?.name);
                    RecoveredVisibleBind.Defer(raw.gameObject, covers, pc.Value, raw, raw.TryGetComponent<RecoveredCoverBinding>(out var cb2) ? cb2.fitBox : default);
                }
            }
        }

        private void AddBfCell(Transform parent, RecoveredRoleGoods good, RecoveredShopDiscount discount)
        {
            var t = Spawn("BFStoreCell", parent);
            bool owned = good.owned || Services.OwnsRole(new RecoveredBfOperation(RecoveredProfileFlag.BF, good.role.rid));
            bool sale = discount != null && !owned && discount.available.GetValueOrDefault() > 0 && discount.off.GetValueOrDefault() > 0 && (discount.expiration <= 0 || discount.expiration > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            int price = sale ? DiscountedPrice(good.original_price, discount) : good.original_price;
            SetText(t, "Container/SaleInfo/Name", good.role.title ?? good.role.rid);
            SetText(t, "Container/SaleInfo/Original/OriginalPrice/Price/PriceText", good.original_price.ToString());
            SetText(t, "Container/SaleInfo/Price/Price/PriceText", price.ToString());
            Show(t, "Container/SaleInfo/Original", sale);
            Show(t, "Container/SaleInfo/Price", !owned); Show(t, "Container/SaleInfo/Owned", owned);
            Show(t, "Container/Discount", sale);
            if (sale) SetText(t, "Container/Discount/DiscountText", discount.off + "% off");
            Show(t, "Container/BFCover/UpgradeIcon", false);
            ApplyRarity(t, "Container/BFCover", good.role);
            BindCover(t, "Container/BFCover/BFIcon", good.role.icon, true, new Vector2(260f, 230f)); // BFStoreCell: UpdateRole(260,230)
            var button = t.Root.GetComponent<Button>(); if (button == null) return;
            var label = P(t, "Container/SaleInfo/Price/Price/PriceText")?.GetComponent<Text>();
            var g = good; int p = price;
            WireBuy(button, label, g.role.title ?? g.role.rid, p, owned || good.original_price < 0 ? null : (Action)(() => StartCoroutine(Buy(2, g.role.rid, new[] { g.role.rid }, p))));
        }

        // ---- lotteries ---------------------------------------------------------------------------------------------
        private void AddZones(string prefab, string slotName, RecoveredRaffleZone[] zones)
        {
            var slot = content.Find(slotName); if (slot == null) return;
            ClearSamples(slot);
            if (zones == null) return;
            foreach (var zone in zones)
            {
                if (zone?.payments == null || string.IsNullOrEmpty(zone.id)) continue;
                var t = Spawn(prefab, slot); var z = zone;
                if (prefab != "RafflePanel")
                {
                    var prt = (RectTransform)t.Root.transform; var inner = prefab == "VSLegacyPanel" ? P(t, "bg/Container/PrefabParent") as RectTransform : null;
                    lotteryAreas.Add(new LotteryPart { slot = (RectTransform)slot, panel = prt, size = prt.sizeDelta, container = inner, scale = inner != null ? inner.localScale : Vector3.one });
                }
                if (prefab == "RafflePanel") BindRaffle(t, zone);
                else
                {
                    string path = prefab == "ThemedLotteryPanel" ? "Image/Canvas/Button" : "bg/Button";
                    var button = P(t, path)?.GetComponent<Button>(); if (button == null) continue;
                    bool legacy = prefab == "VSLegacyPanel" || prefab == "VSLegacyPremiumPanel";
                    if (legacy)
                    {
                        try { BindLegacyPanel(t, zone, prefab == "VSLegacyPremiumPanel"); } catch (Exception e) { Debug.LogException(e); }
                        // "Get" opens the original lottery dialog (VSLegacyLotteryDialog); the draw itself happens there with its own confirmation.
                        bool premium = prefab == "VSLegacyPremiumPanel";
                        button.interactable = legacyDialog != null; button.transition = Selectable.Transition.None; button.onClick.RemoveAllListeners();
                        button.onClick.AddListener(() => { try { legacyDialog.Open(z, premium, () => { NeedRefresh = true; Reload(); }); } catch (Exception e) { Debug.LogException(e); Say("Diálogo Legacy: " + e.Message); } });
                        continue;
                    }
                    if (prefab == "ThemedLotteryPanel") { try { BindThemedPanel(t, zone); } catch (Exception e) { Debug.LogException(e); } }
                    if (prefab == "ThemedLotteryPanel" && themedDialog != null)
                    {
                        button.interactable = true; button.transition = Selectable.Transition.None; button.onClick.RemoveAllListeners();
                        button.onClick.AddListener(() => { try { themedDialog.Open(z, () => { NeedRefresh = true; Reload(); }); } catch (Exception e) { Debug.LogException(e); Say("Lotería temática: " + e.Message); } });
                        continue;
                    }
                    var payment = zone.payments.Length > 0 ? zone.payments[0] : null; if (payment == null) continue;
                    var label = P(t, path + "/Text")?.GetComponent<Text>();
                    Wire(button, label, () => StartCoroutine(Spin(z, payment)));
                }
            }
        }

        // ---- VS Legacy panels (VSLegacyPanel / VSLegacyPremiumPanel.Refresh) ----------------------------------------------------
        private static Transform Deep(Transform root, string name) { foreach (var c in root.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c; return null; }

        // ThemedLotteryPanel: Image/PrefabParent hosts the CDN cover prefab (zone.cover_res_pack, e.g. android_voidMatt_cover_*), RemainingTime is the countdown.
        // The cover pack only exports static images (bg/title/ex); its animated particle children have no exported components.
        private void BindThemedPanel(RecoveredUiTree t, RecoveredRaffleZone zone)
        {
            var load = Deep(t.Root.transform, "LoadingIndicator"); if (load != null) load.gameObject.SetActive(false);
            var remain = Deep(t.Root.transform, "RemainingTime");
            // Image/Canvas (typetree): overrideSorting, orden 10; "Get" y el tiempo van por encima de los personajes del cover (SortingGroup 1-2) y por debajo de la barra de navegacion (15).
            if (P(t, "Image/Canvas") is Transform front && front.TryGetComponent<Canvas>(out var fc)) frontCanvases.Add(fc); // Unity ignora overrideSorting en un Canvas inactivo: se aplica en Update con la tienda visible
            // ThemedLotteryExteriorDisplay.RefreshUI (0x28DA338): I18N day_left_draw("<color=#FF771C>" + restante + "</color>").
            if (remain != null && remain.TryGetComponent<Text>(out var rt)) { rt.supportRichText = true; rt.text = RecoveredTimeText.EndsInDraw(zone.expiration, "#FF771C"); }
            var slot = P(t, "Image/PrefabParent"); if (slot == null || zone.cover_res_pack == null) return;
            var pack = RecoveredUiPacks.Load(zone.cover_res_pack);
            if (pack == null || pack.scenes == null || pack.scenes.Length == 0) { Debug.LogWarning("[BBPC.Shop] " + RecoveredUiPacks.LastError); return; }
            var sub = RecoveredUiBuilder.Build(pack, pack.scenes[0], slot, frontend.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(sub, pack.scenes[0].name, slot);
            foreach (var pair in sub.Objects) if (pair.Value.TryGetComponent<Graphic>(out var g)) g.raycastTarget = false;
            // Matt/BF animado del cover (Animator + SpriteRenderer con BoyAnimator): clips de anim.json; BoyAnimator.PlayIdleIfNeed (0x28545AC) dispara el trigger idle desde el estado vacio y lo repite al acabar.
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(zone.cover_res_pack.md5));
            if (anim != null && anim.animators != null)
                foreach (var a in anim.animators)
                {
                    GameObject ago; if (!sub.Objects.TryGetValue(a.owner, out ago)) continue;
                    var cp = RecoveredUiClipPlayer.Attach(ago, anim, a, pack);
                    if (cp.HasState("idle") && ago.GetComponentInChildren<SpriteRenderer>(true) != null) { cp.restartWhenDone = true; cp.startState = "idle"; cp.PlayState("idle"); }
                }
        }

        private void BindLegacyPanel(RecoveredUiTree t, RecoveredRaffleZone zone, bool premium)
        {
            var remain = Deep(t.Root.transform, "RemainingTime");
            if (remain != null && remain.TryGetComponent<Text>(out var rt)) rt.text = RecoveredLegacyDialog.RemainingText(zone.expiration);
            RecoveredLegacyDialog.ApplyProbability(Deep(t.Root.transform, "ProbabilityParent"), zone);
            if (premium && remain != null && zone.rotate != null && zone.rotate.expiration.HasValue && remain.TryGetComponent<Text>(out var prt))
            {   // VSLegacyPremiumPanel.Refresh: I18N shop_next_period(<color=#FF771C>GetRemainingTimeString(rotate.Expiration - now)</color>)
                string left = RecoveredTimeText.RemainingString(zone.rotate.expiration.Value - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                prt.text = RecoveredLocalization.Text("shop_next_period", "Next: _$$_").Replace("_$$_", "<color=#FF771C>" + left + "</color>");
            }
            if (!premium) { if (legacyDialog != null) legacyDialog.AddExhibition(P(t, "bg/Container/PrefabParent"), zone, frontend, null); return; }
            // Premium: RoleDisplayShelf shows the rotate.display_rewards roles in the three RoleShowCase slots.
            var shelf = P(t, "bg/RoleShelf"); if (shelf == null || legacyDialog == null) return;
            legacyDialog.FillShelf(shelf, zone);
        }

        // ---- RafflePanel (RafflePanel.RefreshUI / RefreshProgress, decompiled) ---------------------------------------------------
        // title = featured role (probabilities[0]); subtitle = remaining time; colours from zone.config; one NormalSlider per progress
        // (icon, "progress/guarantee"); GetText = guarantee - progress of the last unfinished track; two draw buttons by guess (1, 10).
        // A button pays with BF tickets when zone.can_use_bf_ticket and wealth.bf_draw_ticket >= guess (PType.BFTicket = 5, cost = guess as in the video).
        private static Color Hex(string value, Color fallback) => !string.IsNullOrEmpty(value) && ColorUtility.TryParseHtmlString(value, out var c) ? c : fallback;
        private RecoveredServerRole Featured(RecoveredRaffleZone zone)
        {
            if (zone.probabilities != null) foreach (var p in zone.probabilities) if (p?.rewards != null) foreach (var r in p.rewards) if (r?.role != null) return r.role;
            return null;
        }

        // RafflePanel.RefreshUI (0x28E3E6C): titleText = LotteryModelV2.Title (JSON "title"); if empty, first reward role with RarityV2 20/30 -> its Title, or I18N "SBF" when that role has no title.
        private static string RaffleTitle(RecoveredRaffleZone zone)
        {
            if (!string.IsNullOrEmpty(zone.title)) return zone.title;
            if (zone.probabilities != null) foreach (var p in zone.probabilities) if (p?.rewards != null) foreach (var r in p.rewards)
                if (r?.role != null && r.role.rarity_v2.HasValue && (r.role.rarity_v2.Value == 20 || r.role.rarity_v2.Value == 30)) return r.role.title ?? RecoveredLocalization.Text("SBF", "SBF");
            return "";
        }

        private void BindRaffle(RecoveredUiTree t, RecoveredRaffleZone zone)
        {
            var z = zone;
            if (t.Root.TryGetComponent<Image>(out var bg)) bg.color = Hex(zone.config?.bg_color, bg.color);
            var edge = P(t, "EdgeImage"); if (edge != null && edge.TryGetComponent<Image>(out var ei)) { /* original: solo set_color; el GO sigue inactivo como en el prefab */ ei.color = Hex(zone.config?.edge_color, ei.color); }
            var featured = Featured(zone);
            var title = P(t, "TitleText")?.GetComponent<Text>();
            if (title != null) { title.text = RaffleTitle(zone); title.color = Hex(zone.config?.title_color, title.color); }
            SetText(t, "SubTitleText", Remaining(zone.expiration).ToUpperInvariant());
            if (featured != null)
            {
                var cover = P(t, "ShowImage/BFImage"); if (cover != null) { cover.gameObject.SetActive(true); BindCover(t, "ShowImage/BFImage", featured.icon, true); }
                var rarity = P(t, "ShowImage/RarityImage");
                if (rarity != null && rarity.TryGetComponent<Image>(out var ri)) { RecoveredRarity.Apply(cells, null, ri, featured); rarity.gameObject.SetActive(ri.enabled); }
            }
            var content = P(t, "SliderScrollView/Viewport/Content");
            RecoveredProgressInfo open = null;
            if (content != null && zone.progresses != null && sliderData != null)
            {
                ClearSamples(content);
                var scene = sliderData.scenes[0];
                foreach (var progress in zone.progresses)
                {
                    if (progress == null) continue;
                    var s = RecoveredUiBuilder.Build(sliderData, scene, content, frontend.PortraitCamera);
                    RecoveredUiBuilder.UseAuthoredLayoutRoot(s, "NormalSlider", content);
                    spawned.Add(s.Root);
                    SetText(s, "Text", progress.progress + "/" + progress.guarantee);
                    { var ft = P(s, "Text"); var font = RecoveredUiBuilder.Asset<Font>(cells, "CAB-62586c4f7f88efe0e5bcce4ee70be241:8205276534984544055"); if (ft != null && font != null && ft.TryGetComponent<Text>(out var ftext)) ftext.font = font; }
                    BindCover(s, "BfImage", progress.icon, true);
                    float ratio = progress.guarantee > 0 ? Mathf.Clamp01((float)progress.progress / progress.guarantee) : 0f;
                    if (s.Root.TryGetComponent<Slider>(out var slider)) slider.value = ratio;
                    else { var fill = P(s, "Fill Area/Fill") as RectTransform; if (fill != null) fill.anchorMax = new Vector2(ratio, fill.anchorMax.y); }
                    if (progress.status == 0) open = progress;
                }
            }
            var get = P(t, "GetText")?.GetComponent<Text>();
            if (get != null) { get.gameObject.SetActive(open != null && open.guarantee > 0); if (open != null) get.text = "100% GET IN " + Math.Max(0, open.guarantee - open.progress) + " SORTEOS"; }
            Show(t, "ButtonsContainer/AdButton", false); Show(t, "ExplainButton", true);
            if (P(t, "ExplainButton") is Transform ex && ex.TryGetComponent<Button>(out var exb)) { exb.interactable = explainDialog != null; exb.onClick.RemoveAllListeners(); exb.onClick.AddListener(() => { try { explainDialog.Open(zone); } catch (Exception e) { Debug.LogException(e); } }); }
            int tickets = frontend.Account?.Wealth != null ? frontend.Account.Wealth.bf_draw_ticket : 0;
            foreach (int guess in new[] { 1, 10 })
            {
                string name = guess == 1 ? "ButtonsContainer/1Button" : "ButtonsContainer/10Button";
                RecoveredPayment diamond = null;
                if (zone.payments != null) foreach (var p in zone.payments) if (p != null && p.guess == guess && p.ptype == 1) { diamond = p; break; }
                if (diamond == null) { Show(t, name, false); continue; }
                bool ticket = zone.can_use_bf_ticket && tickets >= guess;
                var paid = ticket ? new RecoveredPayment { guess = guess, ptype = 5, quantity = guess } : diamond;
                Show(t, name, true);
                SetText(t, name + "/Text", "HAZ UN DRAW " + guess + " VECES");
                SetText(t, name + "/parent/Text", paid.quantity.ToString());
                Show(t, name + "/parent/Diamond", !ticket); Show(t, name + "/parent/Ticket", ticket);
                // RafflePanelButton.RefreshUseType: costText.color = colorTicket (0x50) | colorDiamond (0x40); valores del prefab RafflePanel (sharedassets3, typetree).
                { var cost = P(t, name + "/parent/Text")?.GetComponent<Text>(); if (cost != null) cost.color = ticket ? new Color(1f, 0.8196079f, 0.07843138f, 1f) : new Color(0.2039216f, 0.8509804f, 1f, 1f); }
                var button = P(t, name)?.GetComponent<Button>(); if (button == null) continue;
                var label = P(t, name + "/Text")?.GetComponent<Text>(); var pay = paid;
                Wire(button, label, () => StartCoroutine(Spin(z, pay)));
            }
        }

        // ---- confirmation + requests -------------------------------------------------------------------------------
        // The original lottery draw / discount request has no confirmation dialog (only BFStore and banner purchases use ConfirmPurchaseDialog,
        // Ghidra: ShopPanel.PurchaseBanner, BFStoreHelper.SimplePurchaseBF); the tap sends the request. A null action leaves the button disabled.
        private void Wire(Button button, Text label, Action action)
        {
            button.onClick.RemoveAllListeners();
            button.interactable = action != null; if (action == null) return;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => { if (!busy) action(); });
        }

        // Compra con diamantes: dialogo original ConfirmPurchaseDialog (purchase_confirm); el POST solo tras pulsar YES. Sin pack: confirmacion de dos toques.
        private GameObject confirmDialog;
        private void WireBuy(Button button, Text label, string itemName, int price, Action action)
        {
            if (action == null) { Wire(button, label, null); return; }
            button.onClick.RemoveAllListeners(); button.interactable = true; button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                if (busy || confirmDialog != null) return;
                confirmDialog = RecoveredShopDialogs.OpenConfirmPurchase(frontend, frontend.Navigation.Pages[MainPage.Shop].Root.transform, price, itemName, action);
                if (confirmDialog == null) { Say("Sin dialogo de confirmacion: compra no enviada."); }
            });
        }

        private void Disarm()
        {
            if (armedLabel != null && armedText != null) armedLabel.text = armedText;
            armed = null; armedLabel = null; armedText = null;
        }

        private float laidWidth; private readonly List<Canvas> frontCanvases = new List<Canvas>();
        private void Update()
        {
            if (armed != null && Time.unscaledTime - armedAt >= ArmSeconds) Disarm();
            // La tienda se puede montar oculta o antes de cambiar el tamano de la ventana: los paneles de sorteo dependen del ancho del canvas.
            if (content == null || !content.gameObject.activeInHierarchy || Mathf.Abs(content.rect.width - laidWidth) < .5f) return;
            laidWidth = content.rect.width; SizeLotteryAreas();
            foreach (var c in frontCanvases) if (c != null) { c.overrideSorting = true; c.sortingOrder = 10; }
            LayoutRebuilder.MarkLayoutForRebuild(content);
        }

        private IEnumerator Buy(int type, string id, string[] rids, int diamond)
        {
            if (busy) yield break;
            busy = true;
            try
            {
                RecoveredPurchaseResultData result = null;
                Debug.Log("[BBPC.Shop] POST /beatmusic/shop/goods/purchase body= type=" + type + " id=" + id + " rids=[" + string.Join(",", rids) + "] diamond=" + diamond);
                yield return Services.PurchaseGoods(type, id, rids, diamond, v => result = v);
                if (result != null)
                {
                    yield return Reconcile(); Say("Compra respondida; saldo e inventario actualizados.");
                    // ShopPanel.PurchaseBanner / BFStoreHelper.SimplePurchaseBF -> BFStoreHelper.ShowPurchasedRoles(rewards) -> RewardHelper.ShowRewardModels: animacion de regalo por rol.
                    if (result.rewards != null && result.rewards.Length > 0)
                        yield return RecoveredShopDialogs.PlayRewards(frontend, frontend.Navigation.Pages[MainPage.Shop].Root.transform, covers, cells, result.rewards, sk => { });
                    RecoveredGamePadUnlocked.TryShowPopup(frontend); // ShopPanel.<PurchaseBanner>b__69_3 (0x28F4C34): GamePadAppearanceManager.TryShowPopup().Forget()
                }
                else Say((Services.Status ?? "") + " No se reintenta: revisa inventario antes de otra compra.");
            }
            finally { busy = false; }
        }

        private IEnumerator Spin(RecoveredRaffleZone zone, RecoveredPayment payment)
        {
            if (busy) yield break;
            busy = true;
            try
            {
                RecoveredLotteryResultData result = null; var dialogParent = frontend.Navigation.Pages[MainPage.Shop].Root.transform;
                // RafflePanel.DrawButtonClicked (d__33): ptype 1 con saldo menor que el precio -> CreateErrorDialog(gem_not_enough) y sin POST.
                if (payment.ptype == 1 && frontend.Account?.Wealth != null && Services.WealthVerified && frontend.Account.Wealth.diamond < payment.quantity)
                { RecoveredTipsDialog.Show(frontend, dialogParent, RecoveredLocalization.Text("gem_not_enough", "Not enough gems. Go to purchase?"), null); yield break; }
                Debug.Log("[BBPC.Shop] POST /beatmusic/shop/goods/lottery body= id=" + zone.id + " guess=" + payment.guess + " ptype=" + payment.ptype);
                using (RecoveredClaimLoading.Begin(frontend.transform, frontend.PortraitCamera)) yield return Services.SpinLottery(zone.id, payment.guess, payment.ptype, v => result = v); // GetReward: CreateLoadingMaskDialog
                if (result != null)
                {
                    var names = new List<string>();
                    if (result.rewards != null) foreach (var r in result.rewards) if (r?.role != null) names.Add(r.role.title ?? r.role.rid);
                    yield return Reconcile();
                    yield return ShowSpinRewards(result, names);
                }
                else RecoveredTipsDialog.ShowServerError(frontend, dialogParent, Services.LastLotteryError);
            }
            finally { busy = false; }
        }

        // Tras la respuesta del servidor: animacion de regalo (RewardAnimationDialog) y rejilla. Compartido con el hook de prueba.
        private IEnumerator ShowSpinRewards(RecoveredLotteryResultData result, List<string> names)
        {
                    if (result.rewards != null && result.rewards.Length > 0)
                    {
                        // RewardAnimationDialog (regalo); Saltar solo con varias; la rejilla Get10RewardDialog tras la x10 (foto del original).
                        bool skippedAnim = false, animDone = false;
                        yield return RecoveredShopDialogs.PlayRewards(frontend, frontend.Navigation.Pages[MainPage.Shop].Root.transform, covers, cells, result.rewards, sk => { skippedAnim = sk; animDone = true; });
                        if (legacyDialog != null && legacyDialog.Rewards != null && result.rewards.Length > 1) { int skipped = legacyDialog.Rewards.Show(result.rewards, null); Say(skipped > 0 ? skipped + " premio(s) no soportado(s) sin mostrar." : ""); }
                    }
                    else if (legacyDialog != null && legacyDialog.Rewards != null) { int skipped = legacyDialog.Rewards.Show(result.rewards, null); Say(skipped > 0 ? skipped + " premio(s) no soportado(s) sin mostrar." : ""); }
                    else Say(names.Count > 0 ? "Premios: " + string.Join(", ", names) : "Ruleta respondida; revisa inventario.");
                    // LotteryPresenter.ShowEXBFUpgrades: un EXBFLevelUpDialog por recompensa con unlocked_ex_level > 1
                    yield return RecoveredExBfLevelUp.ShowAll(frontend, frontend.Navigation.Pages[MainPage.Shop].Root.transform, result.rewards);
        }

        private IEnumerator Reconcile()
        {
            yield return Services.RefreshWealth(WealthRefreshTrigger.Payment, v => { });
            yield return Services.RefreshOwnRoles(v => { });
            RecoveredShopPayload fresh = null;
            yield return Services.FetchShopGoods(v => fresh = v);
            if (fresh != null) { store = fresh; loadedAt = Time.unscaledTime; loadedAtMs = NowMs(); NeedRefresh = false; Populate(); }
        }
    }
}
