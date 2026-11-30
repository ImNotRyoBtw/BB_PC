using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // VSPassDialog (Ghidra: InitPassData 0x273DF.., GetCellView, RequestReceiveReward 0x273F064, RequestBuyExp 0x273F150, ShowVipTipDialogIfNeed) desde el pack UiPackWorker
    // del bundle vspassdialog (md5 50d67ef...). Una fila por (nivel, indice de tarea): FreeTask/PremiumTask; Rank oculto salvo en la primera fila del nivel;
    // CellMask = !Unlocked (nivel > actual). Reclamar = POST /beatmusic/battle/reward {client_id,season_id,type:1,receive_id}; comprar = POST /battle/exchange.
    // Diferencias conocidas: sin EnhancedScroller (todas las filas instanciadas), sin footer VSPassFooterCell, numeros de nivel como Text (TextureNumbers no exportado),
    // KeyReward estatico (primer rol no recibido), compra de VIP no portada (la tip abre y registra).
    public sealed class RecoveredVsPassDialog : MonoBehaviour
    {
        private const string PackMd5 = "50d67efdf2dd1ab9584c0cdd93504b65", TipMd5 = "a7860e0bdf141021f992a086d57061c1";
        private RecoveredFrontend frontend; private RecoveredUiTree tree, tip; private RecoveredUiData pack; private RecoveredVsPassModel pass;
        private RecoveredUiData cellsData; private RectTransform content, viewport; private readonly List<GameObject> rows = new List<GameObject>();
        private List<Row> rowData = new List<Row>(); private int lastKeyEnd = -2; private GameObject popup, alert; private bool busy; private int version = -1; private float nextTick; private Font font; private int unlockedRows;
        private struct Row { public int level; public bool hide, end, unlocked; public RecoveredVsPassTask free, prem; }
        public bool IsOpen => tree != null;

        public void Initialize(RecoveredFrontend host) { frontend = host; }

        public void Open()
        {
            if (IsOpen) return;
            try { OpenCore(); } catch (Exception e) { Debug.LogWarning("[BBPC.VsPass] Open fallo: " + e); CloseDialog(); }
        }

        private void OpenCore()
        {
            var se = frontend.Services != null ? frontend.Services.Season : null;
            pass = RecoveredVsPassState.Get(se);
            if (pass == null) { Debug.LogWarning("[BBPC.VsPass] sin vs_pass: no se abre"); return; }
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            if (pack == null) { Debug.LogWarning("[BBPC.VsPass] " + RecoveredUiPacks.LastError); return; }
            var scene = Array.Find(pack.scenes, s => s.name == "VSPassDialog");
            if (scene == null) { Debug.LogWarning("[BBPC.VsPass] escena VSPassDialog ausente"); return; }
            cellsData = RecoveredBattlePassCells.CellsData();
            var page = frontend.Navigation.Pages[MainPage.Versus];
            tree = RecoveredUiBuilder.Build(pack, scene, page.Root.transform, frontend.PortraitCamera);
            tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find("VSPassDialog");
            if (cgo != null)
            {
                cgo.transform.SetParent(tree.Root.transform, false);
                if (cgo.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 45; }
                var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0);
            }
            var anyText = tree.Root.GetComponentInChildren<Text>(true); font = anyText != null ? anyText.font : null;
            content = (RectTransform)tree.Root.transform.Find("VSPassDialog/Rewards/RewardScroll/Viewport/Content");
            viewport = (RectTransform)tree.Root.transform.Find("VSPassDialog/Rewards/RewardScroll/Viewport");
            if (content == null || viewport == null) throw new InvalidOperationException("VSPassDialog: sin Content/Viewport");
            Wire(Path("BottomPanel/CloseBtn"), CloseDialog);
            Wire(Path("TopPanel/FreePanel/PremiumPassBtn"), OpenVipTip);
            Refresh(true); version = RecoveredVsPassState.Version;
            Debug.Log("[BBPC.VsPass] dialogo abierto filas=" + rows.Count + " nivel=" + RecoveredVsPassState.CurrentLevel(pass) + " exp=" + pass.exp + " premium=" + pass.CanReceivePremium + " objetos=" + tree.Objects.Count);
        }

        private Transform Path(string p) { return tree != null ? tree.Root.transform.Find("VSPassDialog/" + p) : null; }
        private static void Wire(Transform t, Action a)
        {
            if (t == null || !t.TryGetComponent<Button>(out var b)) return;
            b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a());
        }

        private void Update()
        {
            if (tree == null) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { if (alert != null) Destroy(alert); else if (popup != null) ClosePopup(); else if (tip != null) CloseTip(); else CloseDialog(); }
            if (rowData.Count > 0) { float hh = rows.Count > 0 ? ((RectTransform)rows[0].transform).sizeDelta.y : 459f; int end = Mathf.Min(rowData.Count - 1, Mathf.FloorToInt((content.anchoredPosition.y + viewport.rect.height) / hh)); if (end != lastKeyEnd) BindKeyReward(end); }
            if (Time.unscaledTime < nextTick) return; nextTick = Time.unscaledTime + 1f;
            var se = frontend.Services.Season; var p = RecoveredVsPassState.Get(se); if (p == null) return; pass = p;
            if (version != RecoveredVsPassState.Version) { version = RecoveredVsPassState.Version; Refresh(false); }
            else SetRemain(se);
        }

        private void SetRemain(RecoveredSeasonData se)
        {
            var t = Path("TopPanel/RemainDay/RemainDayText"); if (t == null || !t.TryGetComponent<Text>(out var tx)) return;
            tx.supportRichText = true; tx.text = RecoveredVsPassState.RemainingText(se, frontend.Services.CurrentServerTimestamp);
        }

        // Refresh (0x273D220): FreePanel/PremiumPanel segun CanReceivePremium, nivel, barra de exp, comprar siguiente, filas.
        private void Refresh(bool scrollToCurrent)
        {
            var se = frontend.Services.Season; bool premium = pass.CanReceivePremium;
            var fp = Path("TopPanel/FreePanel"); if (fp != null) fp.gameObject.SetActive(!premium);
            var pp = Path("TopPanel/PremiumPanel"); if (pp != null) pp.gameObject.SetActive(premium);
            SetRemain(se);
            int level = RecoveredVsPassState.CurrentLevel(pass), exp = RecoveredVsPassState.CurrentLevelExp(pass), target = RecoveredVsPassState.CurrentLevelTargetExp(pass);
            // UpdateExpSlider: slider.maxValue = target, value = exp; texto "{pct}%".
            var sl = Path("PointProgress/PointSlider"); Slider slider = null;
            if (sl != null && sl.TryGetComponent<Slider>(out slider)) { slider.minValue = 0; slider.maxValue = target; slider.value = Mathf.Clamp(exp, 0, target); }
            var pt = Path("PointProgress/PointProgressText");
            if (pt != null && pt.TryGetComponent<Text>(out var ptx) && slider != null) ptx.text = Math.Round(slider.normalizedValue * 100.0, 1, MidpointRounding.AwayFromZero).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
            SetLevelNumber(level);
            BuildRows();
            BindBuyBar();
            BindKeyReward(lastKeyEnd < -1 ? 0 : lastKeyEnd);
            if (scrollToCurrent) ScrollToCurrent();
        }

        // TextureNumbers (PointNumbers) no se exporta: Ten/Bit ocultos y un Text con el nivel.
        private void SetLevelNumber(int level)
        {
            var pn = Path("PointProgress/PointNumbers"); if (pn == null) return;
            foreach (Transform c in pn) if (c.name == "Ten" || c.name == "Bit") c.gameObject.SetActive(false);
            var lt = pn.Find("LevelText");
            if (lt == null)
            {
                var go = new GameObject("LevelText", typeof(RectTransform), typeof(Text)); go.transform.SetParent(pn, false);
                var r = (RectTransform)go.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                var tx = go.GetComponent<Text>(); tx.font = font; tx.alignment = TextAnchor.MiddleCenter; tx.color = Color.white; tx.resizeTextForBestFit = true; tx.resizeTextMinSize = 20; tx.resizeTextMaxSize = 64; tx.raycastTarget = false;
                var ol = go.AddComponent<Outline>(); ol.effectColor = new Color(.1f, .1f, .3f, 1f); ol.effectDistance = new Vector2(2, -2);
                var le = go.AddComponent<LayoutElement>(); le.minWidth = 70; le.minHeight = 56; le.preferredWidth = 70; le.preferredHeight = 56;
                lt = go.transform;
            }
            lt.GetComponent<Text>().text = level.ToString();
        }

        private List<Row> Rows()
        {
            var list = new List<Row>(); int cur = RecoveredVsPassState.CurrentLevel(pass);
            foreach (var l in pass.level_tasks)
            {
                if (l == null || l.free == null || l.premium == null) continue;
                int n = Math.Max(l.free.Length, l.premium.Length);
                for (int i = 0; i < n; i++)
                    list.Add(new Row { level = l.level, hide = i != 0, end = n - 1 == i, unlocked = l.level <= cur, free = i < l.free.Length ? l.free[i] : null, prem = i < l.premium.Length ? l.premium[i] : null });
            }
            return list;
        }

        private void BuildRows()
        {
            var tpl = content.Find("BattlePassRewardCell"); if (tpl == null) throw new InvalidOperationException("VSPassDialog: sin plantilla de celda");
            tpl.gameObject.SetActive(false);
            foreach (var g in rows) if (g != null) Destroy(g);
            rows.Clear();
            var data = Rows(); rowData = data; lastKeyEnd = -2; float h = ((RectTransform)tpl).sizeDelta.y; if (h <= 1) h = 459f;
            unlockedRows = 0;
            for (int i = 0; i < data.Count; i++)
            {
                var go = Instantiate(tpl.gameObject, content, false); go.name = "VSPassRewardCell_" + i; go.SetActive(true);
                var rt = (RectTransform)go.transform; rt.anchoredPosition = new Vector2(0, -i * h); rt.sizeDelta = new Vector2(rt.sizeDelta.x, h);
                BindRow(go.transform, data[i]); rows.Add(go);
                if (data[i].unlocked) unlockedRows++;
            }
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, data.Count * h);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        }

        // VSPassRewardCell.RefreshCellView: levelContainer visible si !HideLevelView; UnlockedMask = !Unlocked; free/premium containers.
        private void BindRow(Transform cell, Row row)
        {
            var rank = cell.Find("Rank");
            if (rank != null) { rank.gameObject.SetActive(!row.hide); var t = rank.Find("Text"); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = row.level.ToString(); var nums = rank.Find("Numbers"); if (nums != null) nums.gameObject.SetActive(false); }
            var mask = cell.Find("CellMask"); if (mask != null) mask.gameObject.SetActive(!row.unlocked);
            BindTask(cell.Find("Free"), row.free, false);
            BindTask(cell.Find("VIpPass"), row.prem, true);
        }

        private void BindTask(Transform container, RecoveredVsPassTask task, bool vipRow)
        {
            if (container == null) return;
            if (task == null || task.reward == null) { container.gameObject.SetActive(false); return; } // IsValid() falso -> contenedor oculto
            var item = new RecoveredTaskPeriodItem { tid = task.receive_id, status = task.status, need_ad = 0, rewards = new[] { task.reward } };
            bool can = pass.CanReceivePremium; int type = task.reward.type;
            if (type == 3) Debug.Log("[BBPC.VsPass] cell nameframe receive_id=" + task.receive_id + " box=" + (task.reward.name_box == null ? "null" : task.reward.name_box.box_id + " fore=" + (task.reward.name_box.fore_box == null ? "null" : "ok")));
            if (type == 4 || type == 8) BindStar(container, item, task.reward, vipRow, can);
            else RecoveredBattlePassCells.BindContainer(cellsData, container, item, vipRow, can);
            bool claimable = task.status == 1 && (!vipRow || can);
            foreach (var b in container.GetComponentsInChildren<Button>(true))
            {
                b.onClick.RemoveAllListeners(); b.interactable = claimable && b.name == "ReceiveBtn"; var tk = task; var bb = b;
                b.onClick.AddListener(() => { if (bb.interactable) OnClaim(tk); });
            }
        }

        // BattlePassRewardStarShieldView/StarBoosterView.SetRewardTextByGivenType: I18N("star_keeper"/"star_booster") + " * " + cantidad. Portada = la authored de la vista.
        private void BindStar(Transform container, RecoveredTaskPeriodItem item, RecoveredTaskReward reward, bool vipRow, bool can)
        {
            foreach (Transform v in container) v.gameObject.SetActive(false);
            container.gameObject.SetActive(true);
            var view = container.Find(reward.type == 4 ? "StarShield" : "StarBooster"); if (view == null) { container.gameObject.SetActive(false); return; }
            view.gameObject.SetActive(true); Transform mask = null;
            foreach (var n in view.GetComponentsInChildren<Transform>(true))
            {
                if (n.name == "TitleText" && n.TryGetComponent<Text>(out var tx)) tx.text = RecoveredLocalization.Text(reward.type == 4 ? "star_keeper" : "star_booster", reward.type == 4 ? "Starkeeper" : "Star Booster") + " * " + reward.quantity;
                else if (n.name == "Cover Override" || n.name == "LoadingIndicator" || n.name == "UpgradeIcon" || n.name == "RarityIcon") n.gameObject.SetActive(false);
                else if (mask == null && n.name.EndsWith("Mask", StringComparison.Ordinal)) mask = n;
            }
            RecoveredBattlePassCells.SetState(view, mask, item, vipRow, can);
        }

        // BattlePassDiamondBuyNextBar: coste = GetNextRankRequireCostDiamond; oculto si no hay nivel siguiente. Sigue el borde entre el ultimo nivel alcanzado y el siguiente.
        private void BindBuyBar()
        {
            var bar = Path("Rewards/NextByDiamond"); if (bar == null) return;
            bool has = RecoveredVsPassState.HasNext(pass); bar.gameObject.SetActive(has); if (!has) return;
            int cost = RecoveredVsPassState.NextRankRequireCostDiamond(pass);
            foreach (var t in bar.GetComponentsInChildren<Text>(true)) t.text = cost.ToString();
            var track = bar.GetComponent<RecoveredBattlePassBuyBar>() ?? bar.gameObject.AddComponent<RecoveredBattlePassBuyBar>();
            track.Setup(content, viewport, unlockedRows, rows.Count > 0 ? ((RectTransform)rows[0].transform).sizeDelta.y : 459f);
            var buy = bar.GetComponentInChildren<Button>(true);
            if (buy != null) { buy.interactable = true; buy.transition = Selectable.Transition.None; buy.onClick.RemoveAllListeners(); buy.onClick.AddListener(OnBuy); }
        }

        // GetNextKeyReward(endCellIndex) (0x273..): primer reward de rol (isKeyReward: premium si CanReceive, si no el free) en una fila posterior a la ultima visible.
        private void BindKeyReward(int endIdx)
        {
            lastKeyEnd = endIdx;
            var kr = Path("Rewards/BattlePassKeyRewrad"); if (kr == null) return;
            RecoveredTaskReward found = null; bool can = pass.CanReceivePremium;
            for (int i = Math.Max(0, endIdx + 1); i < rowData.Count && found == null; i++)
            {
                var r = rowData[i];
                if (can && r.prem != null && r.prem.reward != null && r.prem.reward.type == 2) found = r.prem.reward;
                else if (r.free != null && r.free.reward != null && r.free.reward.type == 2) found = r.free.reward;
            }
            kr.gameObject.SetActive(found != null && found.role != null); if (found == null || found.role == null) return;
            var nm = kr.Find("KeyRewardName"); if (nm != null && nm.TryGetComponent<Text>(out var tx)) tx.text = found.role.title ?? "";
            var cover = kr.Find("KeyRewardCover/BFCover");
            if (cover != null)
            {
                foreach (var n in kr.GetComponentsInChildren<Transform>(true)) if (n.name == "Cover Override" || n.name == "LoadingIndicator" || n.name == "UpgradeIcon") n.gameObject.SetActive(false);
                var ri = cover.Find("RarityIcon"); RecoveredRarity.Apply(cellsData, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, found.role);
                var host = cover.GetComponentInParent<RecoveredFrontend>(); var raw = cover.Find("BFIcon") != null ? cover.Find("BFIcon").GetComponent<RawImage>() : null;
                if (host != null && raw != null && found.role.icon != null)
                {
                    var cache = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>();
                    var binding = raw.gameObject.GetComponent<RecoveredCoverBinding>() ?? raw.gameObject.AddComponent<RecoveredCoverBinding>(); binding.Bind(cache, found.role.icon, raw, null, true, true);
                }
            }
        }

        // ScrollForTopOffset: el nivel actual queda arriba.
        private void ScrollToCurrent()
        {
            Canvas.ForceUpdateCanvases();
            float h = rows.Count > 0 ? ((RectTransform)rows[0].transform).sizeDelta.y : 459f;
            int first = 0, curLevel = RecoveredVsPassState.CurrentLevel(pass); for (int i = 0; i < rowData.Count; i++) if (rowData[i].level == curLevel) { first = i; break; }
            float y = first * h, max = Mathf.Max(0, content.rect.height - viewport.rect.height);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Min(y, max));
        }

        // ---- Reclamar -----------------------------------------------------------------------------------------------------------
        private void OnClaim(RecoveredVsPassTask task)
        {
            if (busy || task == null || task.status != 1) return;
            StartCoroutine(Claim(task));
        }

        private IEnumerator Claim(RecoveredVsPassTask task)
        {
            busy = true; var se = frontend.Services.Season; string resp = null; IDisposable wheel = null;
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + se.season_id + ",\"type\":1,\"receive_id\":\"" + task.receive_id + "\"}";
            try { wheel = RecoveredClaimLoading.Begin(frontend.transform, frontend.PortraitCamera); } catch (Exception) { }
            yield return frontend.Services.PostVsPass("/beatmusic/battle/reward", body, r => resp = r);
            if (wheel != null) wheel.Dispose();
            RecoveredTaskRewardResultData result = null;
            if (resp != null) { try { result = RecoveredReadContracts.ReadTaskRewardResult(resp); } catch (Exception e) { Debug.LogWarning("[BBPC.VsPass] respuesta reward: " + e.Message); } }
            if (result == null || result.rewards == null || result.rewards.Length == 0) { busy = false; if (tree != null) Alert(RecoveredLocalization.Text("vs_internet_error", "An Internet error occured"), null, false); yield break; }
            // RewardHelper.DealReward: case 4 = RankHelper.ShieldCount += qty, case 8 = VSStarBoosterModel.count += qty (suma local, sin refetch de /season).
            foreach (var rw in result.rewards) { if (rw == null) continue; if (rw.type == 4) se.star_shield += rw.quantity; else if (rw.type == 8) se.star_boost_count += rw.quantity; if (rw.type == 4 || rw.type == 8) Debug.Log("[BBPC.VsPass] DealReward type=" + rw.type + " +" + rw.quantity + " -> shield=" + se.star_shield + " booster=" + se.star_boost_count); }
            task.status = 2; RecoveredVsPassState.Touch(); // VSPassManager: model.Status = Received + SendUpdateEvent
            if (tree != null) { version = RecoveredVsPassState.Version; float y = content.anchoredPosition.y; Refresh(false); content.anchoredPosition = new Vector2(content.anchoredPosition.x, y); ShowReward(result.rewards, 0); }
            busy = false;
            yield return frontend.Services.RefreshWealth(WealthRefreshTrigger.Reward, v => { });
            yield return frontend.Services.RefreshOwnRoles(v => { });
        }

        // RequestBuyExp -> ShowBuyExpDialog (use_diamonds_levelup) -> TryExchangeDiamondForNextLevel.
        private void OnBuy()
        {
            if (busy || !RecoveredVsPassState.HasNext(pass)) return;
            int cost = RecoveredVsPassState.NextRankRequireCostDiamond(pass);
            var wealth = frontend.Services.Account.Wealth;
            if (wealth != null && wealth.diamond < cost) { Alert(RecoveredLocalization.Text("gem_not_enough", "Not enough gems. Go to purchase?"), null, false); return; } // DiamondException "Diamond not enough"
            string msg = RecoveredLocalization.Text("use_diamonds_levelup", "Use _$$_ gems to unlock the next level reward of Battle Pass?").Replace("_$$_", cost.ToString());
            Alert(msg, () => StartCoroutine(Exchange(cost)), true);
        }

        private IEnumerator Exchange(int cost)
        {
            busy = true; var se = frontend.Services.Season; string resp = null; IDisposable wheel = null;
            int need = RecoveredVsPassState.NextRankRequireExp(pass);
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + se.season_id + ",\"cost\":" + cost + ",\"exp\":" + pass.exp + ",\"exp_exchange\":" + need + "}";
            try { wheel = RecoveredClaimLoading.Begin(frontend.transform, frontend.PortraitCamera); } catch (Exception) { }
            yield return frontend.Services.PostVsPass("/beatmusic/battle/exchange", body, r => resp = r);
            if (wheel != null) wheel.Dispose();
            RecoveredVsPassExchanged res = null;
            if (resp != null) { try { res = RecoveredReadContracts.Data<RecoveredVsPassExchanged>(resp); } catch (Exception e) { Debug.LogWarning("[BBPC.VsPass] respuesta exchange: " + e.Message); } }
            if (res == null) { busy = false; if (tree != null) Alert(RecoveredLocalization.Text("vs_internet_error", "An Internet error occured"), null, false); yield break; }
            RecoveredVsPassState.ApplyExchange(pass, res.exp); // exp total + tareas del nivel actual a Complete
            if (tree != null) { version = RecoveredVsPassState.Version; Refresh(false); }
            busy = false;
            yield return frontend.Services.RefreshWealth(WealthRefreshTrigger.Reward, v => { });
        }

        // ---- Popups -------------------------------------------------------------------------------------------------------------
        private void Alert(string message, Action ok, bool cancel)
        {
            if (alert != null) Destroy(alert);
            var shade = new GameObject("VsPassAlert", typeof(RectTransform), typeof(Image)); alert = shade; shade.transform.SetParent(tree.Root.transform, false);
            var c = shade.AddComponent<Canvas>(); c.overrideSorting = true; c.sortingOrder = 70; shade.AddComponent<GraphicRaycaster>();
            var sr = (RectTransform)shade.transform; sr.anchorMin = Vector2.zero; sr.anchorMax = Vector2.one; sr.offsetMin = sr.offsetMax = Vector2.zero; shade.GetComponent<Image>().color = new Color(0, 0, 0, .65f);
            var box = new GameObject("Box", typeof(RectTransform), typeof(Image)); box.transform.SetParent(shade.transform, false);
            var br = (RectTransform)box.transform; br.anchorMin = new Vector2(.08f, .36f); br.anchorMax = new Vector2(.92f, .64f); br.offsetMin = br.offsetMax = Vector2.zero; box.GetComponent<Image>().color = new Color(.1f, .1f, .2f, 1f);
            var t = new GameObject("Text", typeof(RectTransform), typeof(Text)); t.transform.SetParent(box.transform, false);
            var tr = (RectTransform)t.transform; tr.anchorMin = new Vector2(.05f, .38f); tr.anchorMax = new Vector2(.95f, .95f); tr.offsetMin = tr.offsetMax = Vector2.zero;
            var tx = t.GetComponent<Text>(); tx.font = font; tx.text = message; tx.alignment = TextAnchor.MiddleCenter; tx.color = Color.white; tx.resizeTextForBestFit = true; tx.resizeTextMinSize = 20; tx.resizeTextMaxSize = 60;
            Action<string, float, float, Color, Action> make = (cap, x0, x1, col, act) =>
            {
                var b = new GameObject(cap, typeof(RectTransform), typeof(Image), typeof(Button)); b.transform.SetParent(box.transform, false);
                var r = (RectTransform)b.transform; r.anchorMin = new Vector2(x0, .06f); r.anchorMax = new Vector2(x1, .32f); r.offsetMin = r.offsetMax = Vector2.zero; b.GetComponent<Image>().color = col;
                var l = new GameObject("T", typeof(RectTransform), typeof(Text)); l.transform.SetParent(b.transform, false);
                var lr = (RectTransform)l.transform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
                var lt = l.GetComponent<Text>(); lt.font = font; lt.text = cap; lt.alignment = TextAnchor.MiddleCenter; lt.color = Color.white; lt.resizeTextForBestFit = true; lt.resizeTextMinSize = 16; lt.resizeTextMaxSize = 50;
                b.GetComponent<Button>().onClick.AddListener(() => { Destroy(shade); if (act != null) act(); });
            };
            string okText = RecoveredLocalization.Text("ok", "OK"), cancelText = RecoveredLocalization.Text("cancel", "Cancel");
            if (cancel) { make(cancelText, .08f, .46f, new Color(.45f, .2f, .2f), null); make(okText, .54f, .92f, new Color(.9f, .5f, .05f), ok); }
            else make(okText, .3f, .7f, new Color(.9f, .5f, .05f), ok);
        }

        private void ClosePopup() { if (popup != null) { popup.SetActive(false); Destroy(popup); popup = null; } }

        private IEnumerator Shine(Transform lighting)
        {
            float e = 0; while (lighting != null && popup != null) { lighting.localRotation = Quaternion.Euler(0, 0, -144f * (e % 2.5f)); yield return null; e += Time.deltaTime; }
        }

        // GetRewardDialog (ShowRewardDialog 0x273F6..): un reward por pantalla, con el brillo (Lighting) girando; tipos 1/2/3/4/5/8/12.
        private void ShowReward(RecoveredTaskReward[] rewards, int index)
        {
            ClosePopup();
            while (index < rewards.Length && (rewards[index] == null || rewards[index].type == 6 || rewards[index].type == 9)) index++;
            if (index >= rewards.Length) return;
            var reward = rewards[index];
            var res = Resources.Load<TextAsset>("RecoveredClaimReward606/dialogs"); if (res == null) throw new InvalidOperationException("Missing claim reward dialog");
            var data = JsonUtility.FromJson<RecoveredUiData>(res.text); var scene = Array.Find(data.scenes, s => s.name == "GetRewardDialog");
            var t = RecoveredUiBuilder.Build(data, scene, frontend.transform, frontend.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(t, scene.name, frontend.transform);
            popup = t.Root; popup.transform.localScale = Vector3.one;
            var cv = popup.GetComponentInChildren<Canvas>(true); if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = 960; }
            var mask = popup.transform.Find("GetRewardDialog/MaskImage") ?? FindDeep(popup.transform, "MaskImage");
            foreach (var n in new[] { "AwardDisplayCell1", "AwardDisplayCell2", "AwardDisplayCell3" }) { var a = FindDeep(popup.transform, n); if (a != null) a.gameObject.SetActive(false); }
            foreach (var n in new[] { "BFCover", "DecorCover", "NameBoxComponent", "KeepStar", "StarBooster", "BFTicket" }) { var a = mask.Find(n); if (a != null) a.gameObject.SetActive(false); }
            var label = mask.Find("NameText").GetComponent<Text>(); label.text = reward.quantity.ToString();
            var host = frontend; var cache = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>();
            switch (reward.type)
            {
                case 1:
                    {
                        var cover = mask.Find("BFCover"); cover.gameObject.SetActive(true); cover.GetComponent<Image>().enabled = false;
                        foreach (var n in new[] { "RarityIcon", "UpgradeIcon" }) cover.Find(n).gameObject.SetActive(false);
                        var icon = cover.Find("BFIcon"); icon.gameObject.SetActive(true); icon.GetComponent<RawImage>().enabled = false;
                        var g = new GameObject("Diamond", typeof(RectTransform), typeof(Image)); var rr = (RectTransform)g.transform; rr.SetParent(icon, false); rr.anchorMin = Vector2.zero; rr.anchorMax = Vector2.one; rr.sizeDelta = Vector2.zero;
                        var im = g.GetComponent<Image>(); im.sprite = RecoveredRewardSprites.Diamond(reward.quantity); im.preserveAspect = true; break;
                    }
                case 2:
                    {
                        label.text = reward.role != null ? reward.role.title ?? "" : "";
                        var cover = mask.Find("BFCover"); cover.gameObject.SetActive(true); ((RectTransform)cover).sizeDelta = new Vector2(400, 520);
                        var ri = cover.Find("RarityIcon"); RecoveredRarity.Apply(data, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, reward.role);
                        var up = cover.Find("UpgradeIcon"); if (up != null) up.gameObject.SetActive(false);
                        var raw = cover.Find("BFIcon").GetComponent<RawImage>(); raw.gameObject.SetActive(true);
                        if (reward.role != null && reward.role.icon != null) cover.gameObject.AddComponent<RecoveredCoverBinding>().Bind(cache, reward.role.icon, raw, null, true, true);
                        break;
                    }
                case 3:
                    {
                        label.text = reward.name_box != null ? reward.name_box.box_title ?? "" : "";
                        var nb = mask.Find("NameBoxComponent"); nb.gameObject.SetActive(reward.name_box != null);
                        foreach (var p in new[] { "NameParent/NameText", "rankingText", "FriendOrEmoji", "GuildParent", "NameParent/GuildParent" }) { var a = nb.Find(p); if (a != null) a.gameObject.SetActive(false); }
                        nb.gameObject.AddComponent<RecoveredCoverBinding>().BindLocalSprite(cache, reward.name_box != null ? reward.name_box.fore_box : null, nb.GetComponent<Image>());
                        break;
                    }
                case 5:
                    {
                        label.text = reward.decor != null ? reward.decor.title ?? "" : "";
                        var dc = mask.Find("DecorCover"); dc.gameObject.SetActive(true); dc.GetComponent<Image>().enabled = false;
                        var loc = dc.Find("IconImage").GetComponent<Image>(); loc.sprite = RecoveredRewardSprites.DecorLocation(reward.decor); loc.gameObject.SetActive(true); loc.enabled = loc.sprite != null;
                        dc.gameObject.AddComponent<RecoveredCoverBinding>().BindLocalTexture(cache, reward.decor != null ? reward.decor.icon : null, dc.Find("DecorIcon").GetComponent<RawImage>(), new Vector2(400, 520));
                        break;
                    }
                case 4:
                case 8:
                    {
                        // KeepStarPresenter / StarBoosterPresenter (mismo patron que BFTicket): titulo + cantidad.
                        var st = mask.Find(reward.type == 4 ? "KeepStar" : "StarBooster"); st.gameObject.SetActive(true);
                        var title = st.Find("TitleText"); if (title != null) { title.gameObject.SetActive(true); title.GetComponent<Text>().text = RecoveredLocalization.Text(reward.type == 4 ? "star_keeper" : "star_booster", reward.type == 4 ? "Starkeeper" : "Star Booster"); }
                        var show = st.Find("ShowText"); if (show != null) { show.gameObject.SetActive(true); show.GetComponent<Text>().text = RecoveredLocalization.Text(reward.type == 4 ? "star_keeper_explain" : "star_booster_explain", ""); }
                        var count = st.Find("CountText"); if (count != null) count.GetComponent<Text>().text = "x" + reward.quantity;
                        label.text = ""; break;
                    }
                case 12:
                    {
                        var tk = mask.Find("BFTicket"); tk.gameObject.SetActive(true);
                        tk.Find("CardRawImage").GetComponent<Image>().sprite = RecoveredRewardSprites.Ticket(reward.quantity, true);
                        tk.Find("TitleText").GetComponent<Text>().text = "BF TICKET"; tk.Find("ShowText").GetComponent<Text>().text = ""; tk.Find("CountText").GetComponent<Text>().text = "x" + reward.quantity; label.text = ""; break;
                    }
                default: label.text = "Reward " + reward.type + " x " + reward.quantity; break;
            }
            var button = mask.Find("GetButton").GetComponent<Button>();
            button.transform.Find("Text").GetComponent<Text>().text = RecoveredLocalization.Text("receive", "RECEIVE");
            button.interactable = true; button.onClick.RemoveAllListeners(); int next = index + 1;
            button.onClick.AddListener(() => ShowReward(rewards, next));
            popup.SetActive(true); Canvas.ForceUpdateCanvases();
            StartCoroutine(Shine(mask.Find("Lighting")));
            Debug.Log("[BBPC.VsPass] reward popup type=" + reward.type + " qty=" + reward.quantity);
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        // ---- VIP tip (VSPassVipTipDialog): ConfirmButton = comprar VIP (no portado), CancelButton = cerrar ----------------------
        private void OpenVipTip()
        {
            if (tip != null) return;
            try
            {
                var tp = RecoveredUiPacks.Load(new RemoteSongFile { md5 = TipMd5 });
                if (tp == null) { Debug.LogWarning("[BBPC.VsPass] " + RecoveredUiPacks.LastError); return; }
                var scene = Array.Find(tp.scenes, s => s.name == "VSPassVipTipDialog"); if (scene == null) return;
                tip = RecoveredUiBuilder.Build(tp, scene, tree.Root.transform, frontend.PortraitCamera); tip.Root.transform.SetAsLastSibling();
                var cgo = tip.Find("Canvas");
                if (cgo != null)
                {
                    cgo.transform.SetParent(tip.Root.transform, false);
                    if (cgo.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 60; }
                    var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0);
                }
                var ok = tip.Find("ConfirmButton"); var no = tip.Find("CancelButton");
                if (ok != null) Wire(ok.transform, () => { Debug.Log("[BBPC.VsPass] VIP: compra de suscripcion no portada (VSPassDialog.ShowVipDialog refer=vs_pass)"); CloseTip(); });
                if (no != null) Wire(no.transform, CloseTip);
                Debug.Log("[BBPC.VsPass] VipTip abierto objetos=" + tip.Objects.Count);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.VsPass] VipTip fallo: " + e.Message); CloseTip(); }
        }

        private void CloseTip() { if (tip != null && tip.Root != null) { tip.Root.SetActive(false); Destroy(tip.Root); } tip = null; }

        public void CloseDialog()
        {
            ClosePopup(); CloseTip(); if (alert != null) Destroy(alert);
            if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); }
            tree = null; rows.Clear(); busy = false;
        }
    }
}
