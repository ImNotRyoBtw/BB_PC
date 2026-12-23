using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Dialog opened by "Get" on the VS Legacy / Premium Legacy shop panels (original VSLegacyLotteryDialog / VSLegacyPremiumLotteryDialog,
    // bundle lightdialog32, exported to Resources/RecoveredLegacy606). Layout names come from the prefab; behaviour from dump.cs
    // (VSLegacyLotteryPresenter: two LotteryDrawButtons by payment index, remaining time, probability-up, progress container, close).
    //
    // NOT replicated yet (needs more disassembly): the draw animation (showcase/Skip), Current/Finished widgets, ProbabilityUp value, the AllBFDisplay dialog. Those widgets are hidden instead of showing invented values.
    // The exhibition art is the CDN prefab (zone.cover_res_pack); only the s16 pack is exported locally. Other events get no art.
    // Spending: same rules as the shop (two-step confirmation, one request at a time, never retried).
    public sealed class RecoveredLegacyDialog : MonoBehaviour
    {
        private RecoveredFrontend frontend;
        private RecoveredRewardsDialog rewards;
        private RecoveredUiData legacy;
        private RecoveredUiTree tree;
        private Transform parent;
        private Text status;
        private bool busy; private RecoveredAllBfDialog allBf; public Action<RecoveredRaffleZone> OnProbability;
        private Button armed; private Text armedLabel; private string armedText; private float armedAt;
        private Action changed;
        private RecoveredServiceClient Services => frontend.Services;
        public RecoveredUiData Sliders, Cells; public RecoveredCoverCache Covers;
        public bool IsOpen => tree != null && tree.Root != null;

        public void Initialize(RecoveredFrontend host, Transform dialogParent)
        {
            frontend = host; parent = dialogParent;
            var a = Resources.Load<TextAsset>("RecoveredLegacy606/legacy");
            if (a == null) throw new InvalidOperationException("Legacy dialog prefabs unavailable");
            legacy = JsonUtility.FromJson<RecoveredUiData>(a.text);
            rewards = frontend.gameObject.GetComponent<RecoveredRewardsDialog>() ?? frontend.gameObject.AddComponent<RecoveredRewardsDialog>();
            rewards.Initialize(frontend, dialogParent);
            allBf = gameObject.GetComponent<RecoveredAllBfDialog>() ?? gameObject.AddComponent<RecoveredAllBfDialog>(); allBf.Initialize(host, dialogParent);
        }

        // Driver de pruebas (paso allbf): abre AllBFDisplay con los datos vivos, sin pasar por el dialogo de loteria (no hay compra posible).
        public void OpenAllBf(RecoveredRaffleZone zone, bool premium) { allBf.Covers = Covers; allBf.Cells = Cells; allBf.OnProbability = OnProbability; allBf.Open(zone, premium); }

        public void Open(RecoveredRaffleZone zone, bool premium, Action onChanged)
        {
            Debug.Log("[BBPC.Legacy] Open zone=" + zone?.id + " premium=" + premium);
            Close();
            changed = onChanged;
            string name = premium ? "VSLegacyPremiumLotteryDialog" : "VSLegacyLotteryDialog";
            var scene = Array.Find(legacy.scenes, s => s.name == name);
            if (scene == null) throw new InvalidOperationException("Missing " + name);
            tree = RecoveredUiBuilder.Build(legacy, scene, parent, frontend.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, name, parent);
            RecoveredExplainDialog.FitRoot(tree.Root);
            tree.Root.transform.SetAsLastSibling(); SortAboveWorld(tree.Root);
            foreach (var pair in tree.Objects)
            {
                if (pair.Value.name == "LoadingIndicator") pair.Value.SetActive(false);
                if (pair.Value.TryGetComponent<Button>(out var b)) b.interactable = false;
            }
            string main = "Dialog/MainPanel/";
            // VSLegacyLotteryDialog.CheckAndSwitchStyle (Ghidra): PoolRotateModel.HasObtainedAll = every all_rewards entry has its reward_id in wins ->
            // the Finished presenter replaces the NotFinished one (draw buttons/progress). Current has no recovered owner and stays hidden.
            bool finished = HasObtainedAll(zone);
            // "Current" = showAllBFsButton (sprite dangqijuese + texto "All"): visible en ambos estados en las fotos originales; abre RecoveredAllBfDialog.
            var curBtn = Find(main + "Current")?.GetComponent<Button>();
            if (curBtn != null) { curBtn.interactable = true; curBtn.transition = Selectable.Transition.None; curBtn.onClick.RemoveAllListeners(); curBtn.onClick.AddListener(() => { allBf.Covers = Covers; allBf.Cells = Cells; allBf.OnProbability = OnProbability; allBf.Open(zone, premium); }); }
            if (finished) { Hide(main + "NotFinished"); var fin = Find(main + "Finished"); if (fin != null) fin.gameObject.SetActive(true); } else Hide(main + "Finished");
            // typetree: VSLegacyPremiumLotteryPresenter (NotFinished y Finished) apuntan progressContainer a MainPanel/Progress (compartido); el VS Legacy normal usa NotFinished/Progress.
            if (premium && finished) Hide(main + "Progress"); // foto 04-38: Premium Finished no muestra barra
            else if (premium) RecoveredProgressSliders.Fill(frontend, Covers, Sliders, Find(main + "Progress"), zone.progresses);
            else if (!finished) RecoveredProgressSliders.Fill(frontend, Covers, Sliders, Find(main + "NotFinished/Progress"), zone.progresses);
            Hide("Dialog/DrawingMaskImage"); Hide("Dialog/SkipDrawingMaskImage"); Hide("Dialog/SkipButton");
            var close = Find(main + "CloseButton")?.GetComponent<Button>();
            if (close != null) { close.interactable = true; close.onClick.RemoveAllListeners(); close.onClick.AddListener(Close); }
            ApplyProbability(Find(main + "ProbabilityParent"), zone);
            var remain = Find(main + "RemainingTime");
            if (remain != null && remain.TryGetComponent<Text>(out var rt)) rt.text = Remaining(zone.expiration);
            // One button per guess (1 and 10). Premium has two 10-draw payments; the free daily one (ptype 6) is not wired yet.
            BindButton(main + "NotFinished/1Button", zone, 1);
            BindButton(main + "NotFinished/10Button", zone, 10);
            if (premium) { BindVip(main + "NotFinished/10Button VIP", zone); BindVip(main + "Finished/10Button VIP", zone); }
            AddExhibition(main + "Container/PrefabParent", zone);
            if (premium)
            {
                FillShelf(Find(main + "RoleShelf"), zone);
                var np = Find(main + "NextPeriod"); // VSLegacyPremiumLotteryPresenter.RefreshUI: I18N shop_next_period(GetRemainingTimeString(rotate.Expiration - now))
                if (np != null && np.TryGetComponent<Text>(out var npt) && zone.rotate != null && zone.rotate.expiration.HasValue)
                    npt.text = RecoveredLocalization.Text("shop_next_period", "Next: _$$_").Replace("_$$_", "<color=#FF771C>" + RecoveredTimeText.RemainingString(zone.rotate.expiration.Value - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) + "</color>");
            }
            // CloseButton: el prefab exportado perdio la referencia del sprite; el CAB trae guanbi (X roja) sin usar en ningun otro nodo.
            if (close != null && close.TryGetComponent<Image>(out var closeImg)) { try { closeImg.sprite = RecoveredUiBuilder.Asset<Sprite>(legacy, "CAB-5155187802c66d386d6fb97bed8bf8fe:Sprite:guanbi"); } catch (Exception e) { Debug.LogWarning("[BBPC.Legacy] guanbi: " + e.Message); } }
            { var rr = tree.Root.transform as RectTransform; var cvs = tree.Root.GetComponentInParent<Canvas>(); Debug.Log("[BBPC.Legacy] dialog root=" + tree.Root.name + " active=" + tree.Root.activeInHierarchy + " rect=" + rr.rect + " scale=" + rr.lossyScale + " sibling=" + rr.GetSiblingIndex() + "/" + parent.childCount + " canvas=" + (cvs != null ? cvs.name + " order=" + cvs.sortingOrder : "none")); }
            var go = new GameObject("LegacyStatus", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(tree.Root.transform, false);
            var r = (RectTransform)go.transform; r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(1, 0); r.pivot = new Vector2(.5f, 0); r.sizeDelta = new Vector2(-32, 110); r.anchoredPosition = new Vector2(0, 40);
            status = go.GetComponent<Text>(); status.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); status.fontSize = 26; status.alignment = TextAnchor.LowerCenter; status.color = Color.yellow; status.raycastTarget = false;
        }

        // VSLegacyPremiumLotteryPresenter/RoleDisplayShelf.Refresh: rotate.display_rewards roles in the RoleShowCase slots (panel and dialog share the prefab part).
        public void FillShelf(Transform shelf, RecoveredRaffleZone zone)
        {
            if (shelf == null || zone?.rotate?.display_rewards == null || zone.rotate.all_rewards == null) return;
            for (int i = 0; i < shelf.childCount && i < zone.rotate.display_rewards.Length; i++)
            {
                var slot = shelf.GetChild(i); RecoveredServerRole role = null;
                foreach (var reward in zone.rotate.all_rewards) if (reward?.reward?.role != null && reward.reward.role.rid == zone.rotate.display_rewards[i]) { role = reward.reward.role; break; }
                if (role == null) continue;
                var name = slot.Find("Name"); if (name != null && name.TryGetComponent<Text>(out var nt)) nt.text = role.title ?? role.rid;
                var back = slot.Find("BFCoverBack");
                if (back != null)
                {
                    var icon = back.Find("BFIcon"); var rarity = back.Find("RarityIcon");
                    if (icon != null) { icon.gameObject.SetActive(true); if (icon.TryGetComponent<RawImage>(out var raw) && role.icon != null) { var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; b.Bind(Covers, role.icon, raw, null, false, true); } }
                    RecoveredRarity.Apply(Cells, back.GetComponent<Image>(), null, role, true);
                }
                // El prefab trae dos RarityIcon por slot (uno inactivo bajo BFCoverBack y otro activo): se aplica solo el estricto a ambos, conservando su activo authored.
                foreach (var ri in slot.GetComponentsInChildren<Image>(true)) if (ri.name == "RarityIcon") RecoveredRarity.Apply(Cells, null, ri, role, true);
                var obtained = slot.Find("Parent/Obtained"); if (obtained != null) obtained.gameObject.SetActive(Services.OwnsRole(new RecoveredBfOperation(RecoveredProfileFlag.BF, role.rid)));
            }
        }

        public RecoveredRewardsDialog Rewards => rewards;

        public static bool HasObtainedAll(RecoveredRaffleZone zone)
        {
            if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_DRYRUN_FINISHED") == "1") return true; // solo pruebas: estado Finished
            var rotate = zone?.rotate; if (rotate?.all_rewards == null) return false;
            var wins = new HashSet<string>(rotate.wins ?? new string[0]);
            foreach (var cr in rotate.all_rewards) if (cr == null || !wins.Contains(cr.reward_id)) return false;
            return true;
        }

        // Probability-up badge: value = zone.display_probability_up ("20%"), style child = zone.probability_up_style (authored children 0..4; mapping inferred).
        public static void ApplyProbability(Transform prob, RecoveredRaffleZone zone)
        {
            if (prob == null) return;
            bool any = !string.IsNullOrEmpty(zone.display_probability_up);
            prob.gameObject.SetActive(any);
            var comp = prob.Find("ProbabilityUpComponent");
            if (!any || comp == null) return;
            for (int i = 0; i < comp.childCount; i++) { var c = comp.GetChild(i); if (c.name.Length == 1 && char.IsDigit(c.name[0])) c.gameObject.SetActive(c.name[0] - '0' == zone.probability_up_style); }
            var v = comp.Find("Text"); if (v != null && v.TryGetComponent<Text>(out var vt)) vt.text = zone.display_probability_up;
        }

        // Sprite guanbi (X roja) del CAB compartido: los CloseButton de VSLegacy*/ThemedLottery MainDialog pierden la referencia al exportar (Image.sprite vacio -> cuadrado blanco).
        // En el original cada dialogo es su propio Canvas raiz (DialogManager) por encima de la pagina, y los SpriteRenderer del cover de la tienda (Matt/BF animados, SortingGroup 2 / orden 3) quedan DEBAJO.
        // Anidado en el MainCanvas (orden 0) esos renderers se pintaban encima del dialogo ("personajes sobrepuestos"). Cada dialogo abierto toma un orden > 40 y mayor que el de los ya abiertos.
        public static void SortAboveWorld(GameObject root)
        {
            if (root == null) return; var cv = root.GetComponent<Canvas>() ?? root.GetComponentInChildren<Canvas>(true); if (cv == null || cv.isRootCanvas) return; // Legacy/Themed: el Canvas esta en el hijo "Dialog"
            cv.overrideSorting = true; cv.sortingOrder = TopOrder(cv, 40);
        }
        // DialogManager.GetDialog (en DialogTool.CreateDialog 0x2CEC1B0): sortingOrder = baseSort++ (100, 101...): el ultimo dialogo abierto queda siempre encima; la rueda de carga (0x7fbb = 32699) va aparte.
        // Aqui: 1 + el mayor orden de los canvas VISIBLES. Los inactivos no cuentan (RecoveredClaimLoading deja su raiz apagada con 32699 bajo la pagina y subia Legacy/All por encima de PrizePool, 1500)
        // ni la capa reservada a avisos y rueda (2000 o mas).
        private const int ReservedOrder = 2000;
        public static int TopOrder(Canvas cv, int floor)
        {
            int top = floor; var scope = cv.isRootCanvas ? UnityEngine.Object.FindObjectsOfType<Canvas>() : cv.rootCanvas.GetComponentsInChildren<Canvas>(false);
            foreach (var other in scope)
                if (other != cv && other.isActiveAndEnabled && (other.overrideSorting || other.isRootCanvas) && !other.transform.IsChildOf(cv.transform) && other.sortingOrder >= top && other.sortingOrder < ReservedOrder) top = other.sortingOrder + 1;
            return Mathf.Min(top, ReservedOrder - 1);
        }
        private static Sprite guanbi;
        public static Sprite GuanbiSprite()
        {
            if (guanbi != null) return guanbi;
            try { var a = Resources.Load<TextAsset>("RecoveredLegacy606/legacy"); if (a != null) guanbi = RecoveredUiBuilder.Asset<Sprite>(JsonUtility.FromJson<RecoveredUiData>(a.text), "CAB-5155187802c66d386d6fb97bed8bf8fe:Sprite:guanbi"); }
            catch (Exception e) { Debug.LogWarning("[BBPC.Legacy] guanbi: " + e.Message); }
            return guanbi;
        }

        public static string RemainingText(long expirationMs) => Remaining(expirationMs);

        public void Close()
        {
            if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); }
            tree = null; armed = null; vips.Clear();
        }

        private Transform Find(string path) => tree?.Root.transform.Find(path);
        private void Hide(string path) { var t = Find(path); if (t != null) t.gameObject.SetActive(false); }

        internal static string Remaining(long expirationMs) => RecoveredTimeText.EndsInDraw(expirationMs, "#FF771C"); // VSLegacyPanel / VSLegacyLotteryPresenter / ThemedLotteryPresenter: restante en <color=#FF771C>

        // RoleExhibitionComponent.Refresh / RoleExhibitionCell (decompiled): each cell GameObject is named after a role id; its Image shows
        // cellSprite[owned ? 0 : 1] = "<rid>_z" when owned, "<rid>_a" when not; ownedText = "owned/total".
        // The prefab itself is the converted CDN pack named by zone.cover_res_pack (RecoveredUiPacks).
        public Transform AddExhibition(Transform slot, RecoveredRaffleZone zone, RecoveredFrontend host, string warning)
        {
            if (slot == null || zone?.cover_res_pack == null) return null;
            var pack = RecoveredUiPacks.Load(zone.cover_res_pack);
            if (pack == null) { Debug.LogWarning("[BBPC.Legacy] " + RecoveredUiPacks.LastError); return null; }
            var scene = Array.Find(pack.scenes, x => x.name == "RoleExhibition") ?? pack.scenes[0];
            var t = RecoveredUiBuilder.Build(pack, scene, slot, host.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(t, scene.name, slot);
            foreach (var pair in t.Objects) if (pair.Value.TryGetComponent<Button>(out var b)) b.interactable = false;
            int owned = 0, total = 0;
            var cellsRoot = t.Root.transform.Find("CellObjects");
            if (cellsRoot != null)
                for (int i = 0; i < cellsRoot.childCount; i++)
                {
                    var cell = cellsRoot.GetChild(i); total++;
                    bool has = host.Services.OwnsRole(new RecoveredBfOperation(RecoveredProfileFlag.BF, cell.name));
                    if (has) owned++;
                    var sprite = ExhibitionSprite(pack, scene, cell.name, has) ?? RecoveredUiPacks.Find(pack, cell.name + (has ? "_z" : "_a"));
                    if (sprite != null && cell.TryGetComponent<Image>(out var img)) img.sprite = sprite;
                }
            var text = t.Root.transform.Find("OwnedText"); if (text != null && text.TryGetComponent<Text>(out var ot)) ot.text = owned + "/" + total;
            return t.Root.transform;
        }

        // RoleExhibitionCell.SetOwned: cellSprite[owned ? 0 : 1] de la lista serializada del prefab.
        internal static Sprite ExhibitionSprite(RecoveredUiData pack, UiScene scene, string rid, bool owned)
        {
            foreach (var o in scene.objects)
            {
                if (o.name != rid || o.mbSprites == null) continue;
                foreach (var m in o.mbSprites) if (m.field == "cellSprite" && m.ids != null && m.ids.Length > 1) { string id = m.ids[owned ? 0 : 1]; return string.IsNullOrEmpty(id) ? null : RecoveredUiBuilder.Asset<Sprite>(pack, id); }
            }
            return null;
        }

        private void AddExhibition(string path, RecoveredRaffleZone zone) { AddExhibition(Find(path), zone, frontend, null); }

        private void BindButton(string path, RecoveredRaffleZone zone, int guess)
        {
            var node = Find(path); if (node == null) return;
            RecoveredPayment payment = null;
            if (zone.payments != null) foreach (var p in zone.payments) if (p != null && p.guess == guess && p.ptype == 1) { payment = p; break; }
            if (payment == null) { node.gameObject.SetActive(false); return; }
            var priceNode = node.Find("parent/Text"); if (priceNode != null && priceNode.TryGetComponent<Text>(out var pt)) pt.text = payment.quantity.ToString();
            var button = node.GetComponent<Button>(); if (button == null) return;
            var label = node.Find("Text") != null ? node.Find("Text").GetComponent<Text>() : null;
            button.interactable = true; button.transition = Selectable.Transition.None; button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() =>
            {
                if (busy) return;
                StartCoroutine(Spin(zone, payment)); // sin confirmacion: el original (LotteryPresenter._Draw) tira directamente
            });
        }

        // VIPDrawButton (Ghidra 0x28FC410/0x28FC6E0): payment ptype 6 (diario gratis). Caption = "Haz un draw N veces"; parent/Text "free" visible si canDraw, parent/Time cuenta atras si no;
        // Fake (boton transparente) visible si !canDraw y muestra el toast shop_draw_after(tiempo restante). Foto original: last_ts=-1 (nunca usado) -> "Free".
        private readonly List<KeyValuePair<Transform, RecoveredPayment>> vips = new List<KeyValuePair<Transform, RecoveredPayment>>(); private float vipAt;
        private void BindVip(string path, RecoveredRaffleZone zone)
        {
            var node = Find(path); if (node == null) return;
            RecoveredPayment payment = null;
            if (zone.payments != null) foreach (var p in zone.payments) if (p != null && p.ptype == 6) { payment = p; break; }
            if (payment == null) { node.gameObject.SetActive(false); return; }
            var cap = node.Find("Text"); if (cap != null && cap.TryGetComponent<Text>(out var ct)) ct.text = RecoveredLocalization.Text(payment.guess < 2 ? "draw_xtime" : "draw_xtimes", "Draw _$$_ Times").Replace("_$$_", payment.guess.ToString());
            if (cap != null && cap.TryGetComponent<Text>(out var ct2)) ct2.horizontalOverflow = HorizontalWrapMode.Overflow; // con Wrap "veces" caia a 2a linea y se recortaba; el original muestra 1 linea (tamano de fuente efectivo menor: no recuperado)
            var button = node.GetComponent<Button>();
            if (button != null) { button.interactable = true; button.transition = Selectable.Transition.None; button.onClick.RemoveAllListeners(); button.onClick.AddListener(() => { if (!busy && VipCanDraw(payment)) StartCoroutine(Spin(zone, payment)); }); }
            var fake = node.Find("Fake")?.GetComponent<Button>();
            if (fake != null) { fake.interactable = true; fake.transition = Selectable.Transition.None; fake.onClick.RemoveAllListeners(); fake.onClick.AddListener(() => RecoveredToast.Show(frontend, RecoveredLocalization.Text("shop_draw_after", "Free in _$$_").Replace("_$$_", RecoveredTimeText.RemainingString(VipRemaining(payment))))); }
            vips.Add(new KeyValuePair<Transform, RecoveredPayment>(node, payment)); RefreshVip(node, payment);
        }
        private long VipNow() { long? n = Services != null ? Services.CurrentServerTimestamp : null; return n ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        private long VipRemaining(RecoveredPayment p) => (p.interval ?? -1) + (p.last_ts ?? -1) - VipNow();
        private bool VipCanDraw(RecoveredPayment p) => (p.last_ts ?? -1) <= 0 || VipRemaining(p) < 1;
        private void RefreshVip(Transform node, RecoveredPayment p)
        {
            if (node == null) return;
            bool can = VipCanDraw(p);
            var parentGo = node.Find("parent"); var free = parentGo != null ? parentGo.Find("Text") : null; var time = parentGo != null ? parentGo.Find("Time") : null;
            if (free != null) free.gameObject.SetActive(can);
            if (time != null) { time.gameObject.SetActive(!can); if (!can && time.TryGetComponent<Text>(out var tt)) tt.text = RecoveredTimeText.RemainingString(VipRemaining(p)); }
            var button = node.GetComponent<Button>(); if (button != null) button.enabled = can;
            var fk = node.Find("Fake"); if (fk != null) fk.gameObject.SetActive(!can);
        }

        private void Disarm() { if (armedLabel != null && armedText != null) armedLabel.text = armedText; armed = null; armedLabel = null; armedText = null; }
        private void Update()
        {
            if (armed != null && Time.unscaledTime - armedAt >= 4f) Disarm();
            if (vips.Count > 0 && Time.unscaledTime - vipAt >= 1f) { vipAt = Time.unscaledTime; for (int i = vips.Count - 1; i >= 0; i--) { if (vips[i].Key == null) vips.RemoveAt(i); else RefreshVip(vips[i].Key, vips[i].Value); } }
        }
        private void Say(string message) { Debug.Log("[BBPC.Legacy] " + message); if (status != null) status.text = message ?? ""; }

        private IEnumerator Spin(RecoveredRaffleZone zone, RecoveredPayment payment)
        {
            if (busy) yield break;
            busy = true;
            try
            {
                RecoveredLotteryResultData result = null;
                yield return RecoveredLotteryDraw.Run(frontend, parent, zone, payment, frontend.ShopScreen?.DiamondZone, v => result = v);
                if (result != null)
                {
                    var names = new List<string>();
                    if (result.rewards != null) foreach (var r in result.rewards) if (r?.role != null) names.Add(r.role.title ?? r.role.rid);
                    yield return Services.RefreshWealth(WealthRefreshTrigger.Payment, v => { });
                    yield return Services.RefreshOwnRoles(v => { });
                    yield return RecoveredShopDialogs.ShowDrawResult(frontend, parent, Covers, null, result.rewards, rewards, () => changed?.Invoke());
                    yield return RecoveredExBfLevelUp.ShowAll(frontend, parent, result.rewards); // LotteryPresenter.ShowEXBFUpgrades (unlocked_ex_level > 1)
                    changed?.Invoke();
                }
            }
            finally { busy = false; }
        }
    }
}
