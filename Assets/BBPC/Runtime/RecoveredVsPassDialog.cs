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
        private const string PackMd5 = "50d67efdf2dd1ab9584c0cdd93504b65", TipMd5 = "a7860e0bdf141021f992a086d57061c1", TicketMd5 = "4ac850663e5ff3ccd1d596e6f4e77957";
        private RecoveredFrontend frontend; private RecoveredUiTree tree, tip, ticket; public static bool SimTicket; /* solo -bbpc-driver: fuerza la ventana del ticket sin escribir la pref */ private RecoveredUiData pack; private RecoveredVsPassModel pass;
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
            Wire(Path("TopPanel/FreePanel/PremiumPassBtn"), OpenVipDialog);
            Refresh(true); version = RecoveredVsPassState.Version;
            ShowActivatePremiumTicketDialogIfNeed();
            ShowVipTipDialogIfNeed(); MarkFirstEnter();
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
            else { if (type == 3) { var nbImg = container.Find("NameBox/RateBg/Image"); if (nbImg != null) nbImg.gameObject.SetActive(true); } /* RawImage inactivo en el prefab: sin esto isActiveAndEnabled=false descarta la descarga */ RecoveredBattlePassCells.BindContainer(cellsData, container, item, vipRow, can); }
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
            track.Setup(content, viewport, unlockedRows, rows.Count > 0 ? ((RectTransform)rows[0].transform).sizeDelta.y : 459f, 0f); // filas del VS Pass sin TopPadding (celdas en -i*h)
            var buy = bar.GetComponentInChildren<Button>(true);
            if (buy != null) { buy.interactable = true; buy.transition = Selectable.Transition.None; buy.onClick.RemoveAllListeners(); buy.onClick.AddListener(OnBuy); }
        }

        // GetNextKeyReward(endCellIndex) (0x273..): primer reward de rol (isKeyReward: premium si CanReceive, si no el free) en una fila posterior a la ultima visible.
        private void BindKeyReward(int endIdx)
        {
            lastKeyEnd = endIdx;
            var kr = Path("Rewards/BattlePassKeyRewrad"); if (kr == null) return;
            RecoveredTaskReward found = null; int foundLevel = 0; bool can = pass.CanReceivePremium;
            for (int i = Math.Max(0, endIdx + 1); i < rowData.Count && found == null; i++)
            {
                var r = rowData[i];
                if (can && r.prem != null && r.prem.reward != null && r.prem.reward.type == 2) { found = r.prem.reward; foundLevel = r.level; }
                else if (r.free != null && r.free.reward != null && r.free.reward.type == 2) { found = r.free.reward; foundLevel = r.level; }
            }
            kr.gameObject.SetActive(found != null && found.role != null); if (found == null || found.role == null) return;
            var nm = kr.Find("KeyRewardName"); if (nm != null && nm.TryGetComponent<Text>(out var tx)) tx.text = string.Format("LV{0}:{1}", foundLevel, found.role.title ?? ""); // VSPassDialog "LV{0}:{1}" (0x273..)
            var cover = kr.Find("KeyRewardCover/BFCover");
            if (cover != null)
            {
                foreach (var n in kr.GetComponentsInChildren<Transform>(true)) if (n.name == "Cover Override" || n.name == "LoadingIndicator" || n.name == "UpgradeIcon") n.gameObject.SetActive(false);
                var ri = cover.Find("RarityIcon"); RecoveredRarity.Apply(cellsData, cover.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, found.role, true);
                var host = cover.GetComponentInParent<RecoveredFrontend>(); var raw = cover.Find("BFIcon") != null ? cover.Find("BFIcon").GetComponent<RawImage>() : null;
                if (host != null && raw != null && found.role.icon != null)
                {
                    var cache = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>();
                    var binding = raw.gameObject.GetComponent<RecoveredCoverBinding>() ?? raw.gameObject.AddComponent<RecoveredCoverBinding>(); binding.fitBox = new Vector2(270f, 260f); binding.useAuthoredBox = true; /* BFCoverNetImage.LoadWithIndicator: 270x260 uniforme */ binding.Bind(cache, found.role.icon, raw, null, true, true);
                }
            }
        }

        // ScrollForTopOffset: el nivel actual queda arriba.
        private void ScrollToCurrent()
        {
            Canvas.ForceUpdateCanvases();
            float h = rows.Count > 0 ? ((RectTransform)rows[0].transform).sizeDelta.y : 459f;
            int first = 0, curLevel = RecoveredVsPassState.CurrentLevel(pass); int dbgLevel; if (int.TryParse(Environment.GetEnvironmentVariable("BBPC_VSPASS_SCROLL_LEVEL"), out dbgLevel)) curLevel = dbgLevel; /* solo pruebas */ for (int i = 0; i < rowData.Count; i++) if (rowData[i].level == curLevel) { first = i; break; }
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
            RecoveredDealReward.Apply(frontend.Services, result.rewards); // RewardHelper.DealReward (4/8 shield/booster, 1, 12, 2, 5)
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
        // DialogTool.CreateAlertDialog original (BaseDialog "Consejos"): RecoveredTipsDialog.
        private void Alert(string message, Action ok, bool cancel)
        {
            if (alert != null) Destroy(alert);
            alert = RecoveredTipsDialog.Show(frontend, frontend.transform, message, ok, null, cancel);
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
            RecoveredGetRewardView.Bind(frontend, data, mask, reward); // vista compartida con RecoveredClaimReward (todos los tipos del GetRewardDialog)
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
        // VSPassDialog.ShowVipDialog(refer) 0x273F3D4 -> BattlePassProductHelper.ShowBuyPassDialog("vip_pass") -> CreateVIPDialog = SubscribeDialog.
        private void OpenVipDialog() { RecoveredBattlePassVipDialog.Open(frontend, frontend.transform); }

        // VSPassDialog.ShowVipTipDialogIfNeed (0x273D9CC): si IsFirstEnterInCurrentSeason (pref Pref.VSPass.VS_PASS_NOT_FIRST_ENTER_<season> sin marcar) && !isVip && !isPremium -> VSPassVipTipDialog;
        // MarkFirstEnterInCurrentSeason (0x273DAEC) marca la pref tras mostrarlo. isVip = UserInfoManager VIP (wealth.vip>0, como EntryEffectDialog). SimVipTip (solo driver): fuerza la ventana y NO escribe la pref.
        public static bool SimVipTip;
        private string FirstEnterKey() { var se = frontend.Services != null ? frontend.Services.Season : null; return "Pref.VSPass.VS_PASS_NOT_FIRST_ENTER_" + (se != null ? se.season_id : 0); }
        private void ShowVipTipDialogIfNeed()
        {
            if (pass == null || tip != null) return;
            bool isVip = frontend.Services != null && frontend.Services.WealthVerified && frontend.Account != null && frontend.Account.Wealth != null && frontend.Account.Wealth.vip > 0;
            bool first = SimVipTip || PlayerPrefs.GetInt(FirstEnterKey(), 0) != 1;
            if (first && !isVip && !pass.CanReceivePremium) OpenVipTip();
        }
        private void MarkFirstEnter() { if (SimVipTip) return; PlayerPrefs.SetInt(FirstEnterKey(), 1); PlayerPrefs.Save(); }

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
                if (ok != null) Wire(ok.transform, () => { CloseTip(); OpenVipDialog(); });
                if (no != null) Wire(no.transform, CloseTip);
                Debug.Log("[BBPC.VsPass] VipTip abierto objetos=" + tip.Objects.Count);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.VsPass] VipTip fallo: " + e.Message); CloseTip(); }
        }


        // ---- VSPassTicketDialog (pack 4ac850..., "You get a premium Ticket for VS PASS by VIP" + GetButton "Activate Premium") ----------
        // VSPassDialog.ShowActivatePremiumTicketDialogIfNeed (0x273E850; el decompilado perdio la guarda, se infiere de IsPremiumTicketShownInCurrentSeason en Refresh/InitPassData:
        // isPremium (CanReceivePremiumReward) y pref "Pref.VSPass.VS_PASS_SHOW_ACTIVATE_PREMIUM_TICKET_<season>" sin marcar). Activar (DisplayClass69_0.b__0): Tracker premium_ticket_window_click_activate,
        // MarkPremiumTicketShownInCurrentSeason (SetBool pref), Refresh(modelo, true), cierra. Sin POST.
        private string TicketKey() { var se = frontend.Services != null ? frontend.Services.Season : null; return "Pref.VSPass.VS_PASS_SHOW_ACTIVATE_PREMIUM_TICKET_" + (se != null ? se.season_id : 0); }
        private void ShowActivatePremiumTicketDialogIfNeed()
        {
            if (ticket != null || pass == null) return;
            if (!SimTicket && (!pass.CanReceivePremium || PlayerPrefs.GetInt(TicketKey(), 0) == 1)) return;
            try
            {
                var tp = RecoveredUiPacks.Load(new RemoteSongFile { md5 = TicketMd5 });
                if (tp == null) { Debug.LogWarning("[BBPC.VsPass] " + RecoveredUiPacks.LastError); return; }
                var scene = Array.Find(tp.scenes, s => s.name == "VSPassTicketDialog"); if (scene == null) return;
                ticket = RecoveredUiBuilder.Build(tp, scene, tree.Root.transform, frontend.PortraitCamera); ticket.Root.transform.SetAsLastSibling();
                var cgo = ticket.Find("VSPassTicketDialog");
                if (cgo != null)
                {
                    cgo.transform.SetParent(ticket.Root.transform, false);
                    if (cgo.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 60; }
                    var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0);
                }
                var gb = ticket.Find("GetButton");
                if (gb != null) Wire(gb.transform, () =>
                {
                    Debug.Log("[BBPC.VsPass] premium_ticket_window_click_activate (sin POST; pref " + (SimTicket ? "NO escrita, simulacion" : "marcada") + ")");
                    if (!SimTicket) { PlayerPrefs.SetInt(TicketKey(), 1); PlayerPrefs.Save(); }
                    CloseTicket(); Refresh(false);
                });
                Debug.Log("[BBPC.VsPass] VSPassTicketDialog abierto objetos=" + ticket.Objects.Count);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.VsPass] Ticket fallo: " + e.Message); CloseTicket(); }
        }
        private void CloseTicket() { if (ticket != null && ticket.Root != null) { ticket.Root.SetActive(false); Destroy(ticket.Root); } ticket = null; }

        private void CloseTip() { if (tip != null && tip.Root != null) { tip.Root.SetActive(false); Destroy(tip.Root); } tip = null; }

        public void CloseDialog()
        {
            ClosePopup(); CloseTip(); CloseTicket(); if (alert != null) Destroy(alert);
            if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); }
            tree = null; rows.Clear(); busy = false;
        }
    }
}
