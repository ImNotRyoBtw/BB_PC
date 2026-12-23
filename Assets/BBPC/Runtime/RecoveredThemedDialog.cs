using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Themed lottery dialog (original ThemedLotteryDialog, prefab "MainDialog" inside the CDN pack zone.resource_pack,
    // e.g. android_VoidMatt_17e5d1f634.assetbundle, converted by Tools/ui_pack). Layout names come from the prefab.
    // Ported: roulette cells, draw x1 / x10 buttons, close, "Ends in", roulette spin animation (PlayDrawAnimationAsync), Skip (x10), "?" = ExplainDialog
    // (ExplainButton), animated centre role. RoleDisplay camera/RT ported via RecoveredSkinPreview.Display (see ConfigureRoleDisplay); NOT ported: GodEffect/WorldEffect particles, decors, emoticon/friend popups.
    public sealed class RecoveredThemedDialog : MonoBehaviour
    {
        private RecoveredFrontend frontend; private RecoveredRewardsDialog rewards; private Transform parent; private RecoveredCoverCache covers;
        private RecoveredUiTree tree; private RecoveredUiData cells; public RecoveredUiData Sliders; private Text status; private bool busy; private Action changed;
        private Button armed; private Text armedLabel; private string armedText; private float armedAt;
        public RecoveredExplainDialog Explain;
        // Animacion de sorteo (LotteryRewardsShowcase.PlayDrawAnimationAsync/SetCurrentPos, LotteryPresenter.GetAnimationParam, ThemedLotteryPresenter.GetAnimationParam/SequentiallyProcessAllResults).
        private readonly Dictionary<int, RectTransform> cellByPos = new Dictionary<int, RectTransform>();
        private GameObject centerExtra; private RecoveredSkinPreview centerPreview; private Transform centerCover, centerName; private int centerGen; private RecoveredRaffleZone zoneOpen; private RectTransform haloMom; private GameObject drawMask, skipButtonGo; private int curPos, cellCount; private bool skipRequested;
        private RecoveredServiceClient Services => frontend.Services;

        public void Initialize(RecoveredFrontend host, Transform dialogParent, RecoveredRewardsDialog rewardsDialog, RecoveredCoverCache coverCache, RecoveredUiData rarityCells)
        { frontend = host; parent = dialogParent; rewards = rewardsDialog; covers = coverCache; cells = rarityCells; }

        // ShopManager.ShowThemedLottery (0x28EEC9C): PreloadRequest del resource_pack -> CreateDialog -> WithRetry(LoadingDialogDisplayScope) -> Refresh(model). El pack cambia con cada evento: se descarga y convierte aqui
        // (Ensure), con la rueda original; si falla, aviso con el motivo y Reintentar/Cancelar.
        private bool opening;
        public void Open(RecoveredRaffleZone zone, Action onChanged) { if (!opening) StartCoroutine(OpenRoutine(zone, onChanged)); }
        private IEnumerator OpenRoutine(RecoveredRaffleZone zone, Action onChanged)
        {
            opening = true; Close();
            try
            {
                while (true)
                {
                    RecoveredUiData pack = null; string error = null;
                    using (RecoveredClaimLoading.Begin(frontend.transform, frontend.PortraitCamera))
                    {
                        yield return RecoveredUiPacks.Ensure(zone.resource_pack);
                        pack = RecoveredUiPacks.Load(zone.resource_pack);
                        if (pack == null) error = RecoveredUiPacks.LastError;
                        else yield return RecoveredUiPacks.Prewarm(pack);
                    }
                    if (pack != null) { try { Show(zone, pack, onChanged); } catch (Exception e) { Debug.LogException(e); Close(); error = e.Message; } }
                    if (error == null) yield break;
                    Debug.LogWarning("[BBPC.Themed] " + zone.id + ": " + error);
                    bool again = false; yield return RecoveredErrorDialog.AskRetry(frontend, parent, error, v => again = v);
                    if (!again) yield break;
                }
            }
            finally { opening = false; }
        }

        private void Show(RecoveredRaffleZone zone, RecoveredUiData pack, Action onChanged)
        {
            Close(); changed = onChanged; zoneOpen = zone;
            var scene = Array.Find(pack.scenes, s => s.name == "MainDialog");
            if (scene == null) throw new InvalidOperationException("MainDialog missing in pack " + zone.resource_pack.md5);
            tree = RecoveredUiBuilder.Build(pack, scene, parent, frontend.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, scene.name, parent);
            RecoveredExplainDialog.FitRoot(tree.Root);
            tree.Root.transform.SetAsLastSibling(); RecoveredLegacyDialog.SortAboveWorld(tree.Root);
            foreach (var pair in tree.Objects)
            {
                var n = pair.Value.name;
                if (n == "RoleDisplay" || n == "DrawingMaskImage" || n == "SkipDrawingMaskImage" || n == "SkipButton") pair.Value.SetActive(false);
                if (pair.Value.TryGetComponent<Button>(out var b)) b.interactable = false;
            }
            string main = "Dialog/MainPanel/";
            var close = Find(main + "CloseButton")?.GetComponent<Button>() ?? Deep("CloseButton")?.GetComponent<Button>();
            if (close != null) { close.interactable = true; close.onClick.RemoveAllListeners(); close.onClick.AddListener(Close); }
            if (close != null && close.TryGetComponent<Image>(out var closeImg) && closeImg.sprite == null) { var gs = RecoveredLegacyDialog.GuanbiSprite(); if (gs != null) closeImg.sprite = gs; } // MainDialog CloseButton del pack 17e5d1f6: sprite vacio en el export
            // RewardNameText (PreviewImage) lo rellena ShowCenterReward: ya no se oculta
            var ends = Deep("EndsIn"); if (ends != null && ends.TryGetComponent<Text>(out var et)) et.text = RecoveredLegacyDialog.RemainingText(zone.expiration);
            var roulette = Deep("Roulette"); var reward = roulette != null ? roulette.Find("RewardParent") : null;
            if (reward != null && zone.probabilities != null)
                foreach (var pr in zone.probabilities)
                {
                    if (pr?.rewards == null || pr.rewards.Length == 0) continue;
                    var cell = FindCell(reward, pr.pos); if (cell != null) BindCell(cell, zone, pr);
                }
            // LotteryCentralDisplay: PreviewImage = RewardDisplay + RoleDisplay (RawImage con la camara RoleDisplayCamera). Aqui: la vista previa animada reutilizable (RecoveredSkinPreview) en el hueco del RawImage.
            centerPreview = null; centerCover = null; centerName = null;
            var pvi = Deep("PreviewImage"); if (pvi != null) { var rdn = pvi.Find("RoleDisplay"); if (rdn != null) rdn.gameObject.SetActive(false); centerPreview = RecoveredSkinPreview.Create(pvi); ConfigureRoleDisplay(centerPreview, pack); centerCover = pvi.Find("BFCover"); centerName = pvi.Find("RewardNameText"); if (centerCover != null) centerCover.gameObject.SetActive(false); foreach (var hn in new[] { "NameBoxComponent", "KeepStar", "StarBooster", "DiamondText" }) { var hx = pvi.Find(hn); if (hx != null) hx.gameObject.SetActive(false); } }
            cellByPos.Clear(); cellCount = 0; curPos = 0;
            if (reward != null) foreach (Transform c in reward) { int us = c.name.LastIndexOf('_'); int pp; if (us >= 0 && int.TryParse(c.name.Substring(us + 1), out pp) && c.gameObject.activeSelf) { cellByPos[pp] = (RectTransform)c; cellCount = Math.Max(cellCount, pp + 1); } }
            var hm = Deep("HaloMom"); haloMom = hm as RectTransform; drawMask = Deep("DrawingMaskImage")?.gameObject; skipButtonGo = Deep("SkipButton")?.gameObject;
            var sb = skipButtonGo != null ? skipButtonGo.GetComponent<Button>() : null; if (sb != null) { sb.interactable = true; sb.transition = Selectable.Transition.None; sb.onClick.RemoveAllListeners(); sb.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); skipRequested = true; }); }
            if (cellCount > 0) SetCurrentPos(0); // ThemedLotteryShowCase.Start -> SetCurrentPos(0)
            var xb = Deep("ExplainButton"); if (xb != null && xb.TryGetComponent<Button>(out var eb)) { eb.interactable = true; eb.onClick.RemoveAllListeners(); eb.onClick.AddListener(() => { try { RecoveredPrizePool.Show(frontend, zone.probabilities, covers); } catch (Exception e) { Debug.LogException(e); } }); } // ThemedLotteryPresenter.showProbabilityButton (_Start_b__8_0 0x28DC1EC) -> CreateShowDetailsDialog().RefreshList(model.probabilities)
            // ThemedLotteryPresenter.RefreshUI (Ghidra): one NormalSlider per progress under drawProgressParent (SliderScrollView/Content).
            var sliderContent = Deep("SliderScrollView"); sliderContent = sliderContent != null ? sliderContent.Find("Viewport/Content") : null;
            RecoveredProgressSliders.Fill(frontend, covers, Sliders, sliderContent, zone.progresses);
            BindDraw("Drawx1", zone, 1); BindDraw("Drawx10", zone, 10);
            var go = new GameObject("ThemedStatus", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(tree.Root.transform, false);
            var r = (RectTransform)go.transform; r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(1, 0); r.pivot = new Vector2(.5f, 0); r.sizeDelta = new Vector2(-32, 110); r.anchoredPosition = new Vector2(0, 40);
            status = go.GetComponent<Text>(); status.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); status.fontSize = 26; status.alignment = TextAnchor.LowerCenter; status.color = Color.yellow; status.raycastTarget = false;
        }

        public void Close() { centerGen++; if (centerPreview != null) { centerPreview.Hide(); centerPreview = null; } if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); } tree = null; armed = null; }

        private Transform Deep(string name) { if (tree == null) return null; foreach (var c in tree.Root.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c; return null; }
        private Transform Find(string path) => tree?.Root.transform.Find(path);
        private static Transform FindCell(Transform rewardParent, int pos) { foreach (Transform c in rewardParent) if (c.name.EndsWith("_" + pos)) return c; return null; }
        private static Transform Sub(Transform t, string name) { foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c; return null; }

        // RouletteCell.RefreshData + ThemedLotteryRouletteCell.RefreshData (Ghidra): the cell is active only if the probability has rewards; ownedObj =
        // LotteryModelV2.CheckWins (themed: pid_wins[pid].HasAll) and the quality icon is hidden when owned; countText (only when the pid is limited)
        // shows count/max. countTextFormat is a serialized string that was not recovered: "{0}/{1}" is assumed. Selected/deselected: deselected by default.
        private void BindCell(Transform cell, RecoveredRaffleZone zone, RecoveredProbability pr)
        {
            var reward = pr.rewards != null && pr.rewards.Length > 0 ? pr.rewards[0] : null;
            if (reward == null) { cell.gameObject.SetActive(false); return; }
            cell.gameObject.SetActive(true);
            var role = reward.role;
            bool owned = RecoveredPidWins.CheckWins(zone, pr);
            var got = Sub(cell, "GotMaskImage"); if (got != null) got.gameObject.SetActive(owned);
            var info = RecoveredPidWins.Find(zone, pr.pid);
            var count = Sub(cell, "Count");
            if (count != null) { bool show = info != null && !info.IsUnlimited; count.gameObject.SetActive(show); if (show && count.TryGetComponent<Text>(out var ct)) ct.text = info.count + "/" + info.max; }
            var click = Sub(cell, "ClickState"); var normal = Sub(cell, "NormalState");
            if (normal != null) normal.gameObject.SetActive(true); if (click != null) click.gameObject.SetActive(false);
            var name = Sub(cell, "NameText"); if (name != null && name.TryGetComponent<Text>(out var nt)) nt.text = role != null ? (role.title ?? "") : "";
            foreach (var n in new[] { "DiamondsImage", "DiamondText", "DecorCover", "KeepStar", "StarBooster", "Upgrade", "MAX", "UpgradeIcon", "CountText" }) { var x = Sub(cell, n); if (x != null) x.gameObject.SetActive(false); }
            if (role == null)
            { // RouletteCell.Refresh -> RewardDisplay.RefreshUI: premio sin rol (diamantes tipo 1) = icono + cantidad
                if (reward.type == 1) { var di = Sub(cell, "DiamondsImage"); if (di != null) di.gameObject.SetActive(true); var dtx = Sub(cell, "DiamondText"); if (dtx != null) { dtx.gameObject.SetActive(true); if (dtx.TryGetComponent<Text>(out var dtt)) dtt.text = reward.quantity.ToString(); } }
                return;
            }
            var cover = Sub(cell, "BFCover"); if (cover == null) return;
            cover.gameObject.SetActive(true);
            var icon = cover.Find("BFIcon"); var rarity = cover.Find("RarityIcon");
            if (icon != null) { icon.gameObject.SetActive(true); if (icon.TryGetComponent<RawImage>(out var raw) && role.icon != null) { var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, role.icon, raw, null, false, true); } }
            RecoveredRarity.Apply(cells, cover.GetComponent<Image>(), rarity != null ? rarity.GetComponent<Image>() : null, role);
            if (rarity != null) rarity.gameObject.SetActive(!owned);
        }

        private void BindDraw(string name, RecoveredRaffleZone zone, int guess)
        {
            var node = Deep(name); if (node == null) return;
            RecoveredPayment payment = null;
            if (zone.payments != null) foreach (var p in zone.payments) if (p != null && p.guess == guess && p.ptype == 1) { payment = p; break; }
            if (payment == null) { node.gameObject.SetActive(false); return; }
            var price = Sub(node, "DrawPointText"); if (price != null && price.TryGetComponent<Text>(out var pt)) pt.text = payment.quantity.ToString();
            var dt = Sub(node, "DrawText"); var label = dt != null ? dt.GetComponent<Text>() : null;
            var button = node.GetComponent<Button>(); if (button == null) return;
            button.interactable = true; button.transition = Selectable.Transition.None; button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() =>
            {
                if (busy) return;
                StartCoroutine(Spin(zone, payment)); // sin confirmacion: el original (LotteryPresenter._Draw) tira directamente
            });
        }

        private void Disarm() { if (armedLabel != null && armedText != null) armedLabel.text = armedText; armed = null; armedLabel = null; armedText = null; }
        private void Update() { if (armed != null && Time.unscaledTime - armedAt >= 4f) Disarm(); }
        private void Say(string m) { Debug.Log("[BBPC.Themed] " + m); if (status != null) status.text = m ?? ""; }

        // LotteryRewardsShowcase.SetCurrentPos(id): todas las celdas deseleccionadas, la elegida seleccionada (ClickState), halo a su posicion y tamano.
        private void SetCurrentPos(int id)
        {
            RectTransform t; if (!cellByPos.TryGetValue(id, out t)) return;
            foreach (var kv in cellByPos) { var click = Sub(kv.Value, "ClickState"); var normal = Sub(kv.Value, "NormalState"); bool sel = kv.Key == id; if (click != null) click.gameObject.SetActive(sel); if (normal != null) normal.gameObject.SetActive(!sel); }
            if (haloMom != null) { haloMom.gameObject.SetActive(true); haloMom.position = t.position; haloMom.sizeDelta = t.sizeDelta; }
            curPos = id; ShowCenter(id);
        }

        // LotteryCentralDisplay.ShowRewardByModel (InitShowReward + RewardDisplay.RefreshUI + AfterProcessRewardDisplay -> LoadRoleFinishAction): portada y nombre del rol de la celda bajo el halo y, al asentarse, el rol animado.
        private void ShowCenter(int pos)
        {
            if (centerPreview == null || zoneOpen == null || zoneOpen.probabilities == null) return;
            RecoveredRewardModel rw = null;
            foreach (var p in zoneOpen.probabilities) if (p != null && p.pos == pos && p.rewards != null && p.rewards.Length > 0) { rw = p.rewards[0]; break; }
            ShowCenterReward(rw);
        }

        // InitShowReward (oculta lo anterior) + RewardDisplay.RefreshUI: rol -> portada + nombre (+ rol animado al asentarse); otros tipos -> la vista del premio (RewardDisplay) y "xN".
        public void ShowCenterReward(RecoveredRewardModel rw)
        {
            int my = ++centerGen; centerPreview.Hide();
            if (centerExtra != null) { Destroy(centerExtra); centerExtra = null; }
            if (centerCover != null) centerCover.gameObject.SetActive(false); if (centerName != null) centerName.gameObject.SetActive(true);
            Text nt = centerName != null ? centerName.GetComponent<Text>() : null;
            if (rw == null) { if (nt != null) nt.text = ""; return; }
            if (rw.role != null)
            {
                if (nt != null) nt.text = rw.role.title ?? "";
                if (centerCover != null) { centerCover.gameObject.SetActive(true); BindCover(centerCover, rw.role); }
                StartCoroutine(CenterRoutine(my, rw.role)); return;
            }
            if (nt != null) nt.text = "x" + rw.quantity;
            var pv = centerCover != null ? centerCover.parent : null; if (pv == null) return;
            centerExtra = RecoveredRewardDisplay.Create(frontend, pv, new RecoveredTaskReward { type = rw.type, quantity = rw.quantity, decor = rw.decor }, 280f, true);
            if (centerExtra != null) { var cr = (RectTransform)centerExtra.transform; cr.anchorMin = cr.anchorMax = new Vector2(.5f, .5f); cr.anchoredPosition = new Vector2(-2f, -18f); }
        }

        // RoleDisplay original (MainDialog de la zona tematica): RawImage->RenderTexture<-RoleDisplayCamera + bg SpriteRenderer, todo leido del pack (valores VoidMatt/Agoti: RT 318x477, ortho 2.1, bg escala 1.2174).
        // No portados: GodEffect/RoleWorldEffect (particulas con RoleGodMode/efecto mundo), decors y EntryEffect del RoleDecorContainer (el rol de loteria no los trae).
        private static void ConfigureRoleDisplay(RecoveredSkinPreview pv, RecoveredUiData pack)
        {
            // Valores del pack (UiPackWorker exporta Camera/RenderTexture/SpriteRenderer/Transform del MainDialog); sin camara en el pack (pack viejo) no se activa el modo Display.
            RecoveredUiObjectLookup(pack, out var raw, out var cam, out var decor, out var bg);
            if (cam == null || cam.camera == null || raw == null || raw.rect == null || raw.rect.Length < 8) { Debug.LogWarning("[BBPC.Themed] pack sin RoleDisplayCamera/RawImage (pack viejo?); rol sin modo RoleDisplay"); return; }
            var c = cam.camera; var tt = c.targetTexture;
            pv.Exact = true; pv.Display = true; pv.DispSize = new Vector2(raw.rect[6], raw.rect[7]); pv.DispPos = new Vector2(raw.rect[4], raw.rect[5]);
            pv.DispRt = tt != null && tt.width > 0 ? new Vector2Int(tt.width, tt.height) : new Vector2Int(Mathf.RoundToInt(raw.rect[6] * 1.38f), Mathf.RoundToInt(raw.rect[7] * 1.38f));
            pv.DispOrtho = c.orthographicSize; pv.DispClear = c.clearFlags; if (c.backgroundColor != null && c.backgroundColor.Length == 4) pv.DispBgColor = new Color(c.backgroundColor[0], c.backgroundColor[1], c.backgroundColor[2], c.backgroundColor[3]);
            float dx = 0f, dy = 0f; // camara/bg en el marco del padre (RoleDisplay); RecoveredSkinPreview resta el centro que el original asigna al container (-1.5,1.1 BF / 0,0.2 GF), no su posicion del prefab (0,0.1)
            pv.DispCam = new Vector2(cam.position[0] - dx, cam.position[1] - dy); pv.DispMaxRef = 1f; // MaxHeightReference: hijo del container, localPosition y=1.0 (typetree android_VoidMatt_17e5d1f634)
            if (bg != null && bg.renderer != null) { pv.DispBgPos = new Vector2(bg.position[0] - dx, bg.position[1] - dy); pv.DispBgScale = bg.scale[0]; pv.DispBgOrder = bg.renderer.sortingOrder; pv.DispBg = RecoveredUiBuilder.Asset<Sprite>(pack, bg.renderer.sprite); }
            if (pv.DispBg == null) Debug.LogWarning("[BBPC.Themed] bg del RoleDisplay no esta en el pack");
            Debug.Log("[BBPC.Themed] RoleDisplay del pack: rt=" + pv.DispRt + " ortho=" + pv.DispOrtho + " cam=" + pv.DispCam + " bgPos=" + pv.DispBgPos + " bgScale=" + pv.DispBgScale + " bg=" + (pv.DispBg != null ? pv.DispBg.name : "null"));
        }

        private static void RecoveredUiObjectLookup(RecoveredUiData pack, out UiObject raw, out UiObject cam, out UiObject decor, out UiObject bg)
        {
            raw = cam = decor = bg = null; UiScene sc = null;
            if (pack.scenes != null) foreach (var s in pack.scenes) if (s.name == "MainDialog") sc = s;
            if (sc == null || sc.objects == null) return;
            foreach (var o in sc.objects) if (o.name == "RoleDisplay" && o.rawImage != null && o.rect != null && o.rect.Length >= 8) raw = o; // JsonUtility nunca deja null los campos: se valida por contenido
            foreach (var o in sc.objects) if (o.name == "RoleDisplayCamera" && o.camera != null && o.camera.orthographicSize > 0f) { cam = o; break; }
            if (cam == null) return;
            foreach (var o in sc.objects) if (o.parent == cam.parent) { if (o.name == "RoleDecorContainer") decor = o; else if (o.name == "bg" && o.renderer != null && !string.IsNullOrEmpty(o.renderer.sprite)) bg = o; }
        }

        private IEnumerator CenterRoutine(int my, RecoveredServerRole role)
        {
            yield return new WaitForSecondsRealtime(0.5f); // no cargar el rol de cada celda mientras corre la ruleta
            if (my != centerGen || centerPreview == null) yield break;
            centerPreview.LoadRole("themed:" + role.rid, role.rid, role.animation, false, new Vector2(230f, 345f), new Vector2(-2f, -8f), null, ok => { if (my == centerGen && ok && centerCover != null) centerCover.gameObject.SetActive(false); });
        }

        private void BindCover(Transform cover, RecoveredServerRole role)
        {
            var icon = cover.Find("BFIcon"); var rarity = cover.Find("RarityIcon");
            if (icon != null) { icon.gameObject.SetActive(true); if (icon.TryGetComponent<RawImage>(out var raw) && role.icon != null) { var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, role.icon, raw, null, false, true); } }
            RecoveredRarity.Apply(cells, cover.GetComponent<Image>(), rarity != null ? rarity.GetComponent<Image>() : null, role);
        }

        private bool IsOwnedCell(int pos) { RectTransform t; if (!cellByPos.TryGetValue(pos, out t)) return true; var g = Sub(t, "GotMaskImage"); return g != null && g.gameObject.activeSelf; }

        // GetNotOwnedPosListFromBase(basePos): posiciones a partir de basePos (con vuelta) sin las ya obtenidas.
        private List<int> NotOwnedFrom(int basePos)
        {
            var l = new List<int>(); for (int i = 0; i < cellCount; i++) { int p = (basePos + i) % cellCount; if (cellByPos.ContainsKey(p) && !IsOwnedCell(p)) l.Add(p); } return l;
        }

        private static int PosOfPid(RecoveredRaffleZone zone, string pid)
        {
            if (zone.probabilities == null || pid == null) return -1;
            foreach (var p in zone.probabilities) if (p != null && p.pid == pid) return p.pos;
            return -1;
        }

        // LotteryPresenter.GetAnimationParam: TargetIndex = pos de la probabilidad cuyo premio coincide con el resultado.
        private static int FindPos(RecoveredRaffleZone zone, RecoveredRewardModel r)
        {
            if (zone.probabilities == null || r == null) return -1;
            foreach (var p in zone.probabilities)
            {
                var pr = p != null && p.rewards != null && p.rewards.Length > 0 ? p.rewards[0] : null; if (pr == null || pr.type != r.type) continue;
                if (r.role != null || pr.role != null) { if (r.role != null && pr.role != null && r.role.rid == pr.role.rid) return p.pos; }
                else if (pr.quantity == r.quantity) return p.pos;
            }
            return -1;
        }

        private IEnumerator PlayDraw(RecoveredRaffleZone zone, RecoveredPayment payment, RecoveredRewardModel[] rewards, string[] pids)
        {
            if (cellCount < 1 || rewards == null || rewards.Length == 0) yield break;
            bool multi = payment.guess > 1; skipRequested = false;
            // ThemedLotteryPresenter.SequentiallyProcessAllResults: con payment > 1 el SkipButton se activa mientras dura el proceso (cts enlazado); DrawingMaskImage bloquea toques.
            if (drawMask != null) drawMask.SetActive(true); if (multi && skipButtonGo != null) skipButtonGo.SetActive(true);
            float step = 0.15f / (multi ? 2f : 1f); // AnimationParam.StepTime 0.15; ThemedLotteryPresenter.GetAnimationParam lo divide por 2 si payment > 1
            for (int ri = 0; ri < rewards.Length; ri++)
            {
                var r = rewards[ri]; if (skipRequested) break;
                int target = pids != null && ri < pids.Length ? PosOfPid(zone, pids[ri]) : FindPos(zone, r); // respuesta real: pid_rewards[].pid -> probabilities[].pos (AnimationParam.TargetIndex); los pids de diamantes (25/50/100/200) comparten pos 9; sin coincidencia el original lanza excepcion (aqui: sin ruleta)
                if (target < 0 && pids == null && Debug.isDebugBuild) { var l = NotOwnedFrom((curPos + 1) % cellCount); if (l.Count > 0) target = l[Math.Min(3, l.Count - 1)]; Debug.Log("[BBPC.Themed] DEV: premio sin celda, destino simulado pos=" + target); } // dry-run con respuesta ajena a la zona
                Debug.Log("[BBPC.Themed] zona=" + zone.id + " pid=" + (pids != null && ri < pids.Length ? pids[ri] : "?") + " -> pos=" + target + " celdas=" + cellCount + " propias=" + NotOwnedFrom(curPos).Count);
                if (target < 0) continue;
                yield return Roll(target, step);
            }
            if (drawMask != null) drawMask.SetActive(false); if (skipButtonGo != null) skipButtonGo.SetActive(false);
        }

        // LotteryRewardsShowcase.PlayDrawAnimationAsync: length = idx(target en notOwned) + (celdas / notOwned.Count) * notOwned.Count; total = StepTime * length;
        // cada frame avanza detectingPos mientras < interp(t/total) * length (interp = (sin((t-0,5)*pi)+1)/2), SetCurrentPos(notOwned[detectingPos % count]) + SE_Click; al final SetCurrentPos(target), SE_Click, Delay(StepTime).
        private IEnumerator Roll(int target, float step)
        {
            var np = NotOwnedFrom(curPos); int idx = np.IndexOf(target);
            if (idx < 0) { SetCurrentPos(target); RecoveredSoundManager.PlayOneShot("SE_Click"); yield break; }
            int length = idx + (cellCount / np.Count) * np.Count; float total = step * length, time = 0f; int det = 0;
            while (time < total && !skipRequested)
            {
                time += Time.unscaledDeltaTime; float t = Mathf.Min(1f, time / total); float v = (Mathf.Sin((t - 0.5f) * Mathf.PI) + 1f) * 0.5f * length;
                while (det < v && det < length) { SetCurrentPos(np[det % np.Count]); RecoveredSoundManager.PlayOneShot("SE_Click"); det++; }
                yield return null;
            }
            SetCurrentPos(target); RecoveredSoundManager.PlayOneShot("SE_Click");
            if (!skipRequested) yield return new WaitForSecondsRealtime(step);
        }

        // Solo Development (driver): sorteo con el pago de ese guess (con BBPC_DRYRUN_LOTTERY = respuesta grabada, sin POST).
        public void DebugCenter(int type, int quantity) { if (centerPreview != null) ShowCenterReward(new RecoveredRewardModel { type = type, quantity = quantity }); }
        public void DebugSkip() { skipRequested = true; }
        public void DebugExplain() { try { if (zoneOpen != null) RecoveredPrizePool.Show(frontend, zoneOpen.probabilities, covers); } catch (Exception e) { Debug.LogException(e); } }
        public void DebugDraw(int guess)
        {
            if (zoneOpen == null || zoneOpen.payments == null) return;
            foreach (var p in zoneOpen.payments) if (p != null && p.guess == guess && p.ptype == 1) { StartCoroutine(Spin(zoneOpen, p)); return; }
        }

        private IEnumerator Spin(RecoveredRaffleZone zone, RecoveredPayment payment)
        {
            if (busy) yield break; busy = true;
            try
            {
                RecoveredLotteryResultData result = null;
                yield return RecoveredLotteryDraw.Run(frontend, parent, zone, payment, frontend.ShopScreen?.DiamondZone, v => result = v);
                if (result != null)
                {
                    yield return Services.RefreshWealth(WealthRefreshTrigger.Payment, v => { });
                    yield return Services.RefreshOwnRoles(v => { });
                    yield return PlayDraw(zone, payment, result.rewards, result.pids);
                    var giftMask = Deep("SkipDrawingMaskImage"); if (giftMask != null) giftMask.gameObject.SetActive(true); // giftPageMask: GameObjectActivationScope durante ShowRewards/ShowSummary (Ghidra ThemedLotteryPresenter +0x70)
                    yield return RecoveredShopDialogs.ShowDrawResult(frontend, parent, covers, null, result.rewards, rewards, () => changed?.Invoke());
                    if (giftMask != null) giftMask.gameObject.SetActive(false);
                    yield return RecoveredExBfLevelUp.ShowAll(frontend, parent, result.rewards); // LotteryPresenter.ShowEXBFUpgrades (unlocked_ex_level > 1)
                    changed?.Invoke();
                }
            }
            finally { busy = false; }
        }
    }
}
