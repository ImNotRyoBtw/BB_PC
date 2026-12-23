using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Evento de temporada (HolidayEvents / VSActivityManager). El boton HolidayEntryButton del SeasonPanel solo existe si battle/season trae activity.activity_id
    // y /app_config/dynamic holiday_activity[id] (HolidayModel). Dialogo = holiday_activity[id].main_window (bundle android_<Name>EventDialog, UiPackWorker con raices
    // <Name> + HolidayTaskCell). Estructura S8HolidayEventDialog (typetree Halloween26EventDialog): bg/PointPanel(HolidayTokenPresenter), bg/Tab (buttonL=Roulette, buttonR=Tasks),
    // bg/Pages/{RoulettePage,TaskPage}. TaskPage = HolidayEventTaskCenterPage + HolidayTaskScroller (celdas HolidayTaskCell).
    // GET battle/activity/tasks {season_id,activity_id,type=1} (LogReal606 id 348). Reclamar = POST battle/activity/reward: SOLO DRY-RUN (log del body).
    // NO portado: contenido de la ruleta (GET battle/activity/rewards + POST lottery), pagina SignIn/Exchange (otros eventos), popup_window.
    public sealed class RecoveredHolidayEvent : MonoBehaviour
    {
        public static RecoveredHolidayEvent Current { get; private set; }
        private sealed class Task { public string tid, desc; public int target, finish, status, rewardType, rewardQty; public bool needProgress, shortTerm; public long expiration; }

        private RecoveredFrontend fe; private RecoveredUiTree dlg; private RecoveredUiData cellPack;
        private string lotteryId; private int lotteryCost = -1;
        private string activityId; private int seasonId; private long activePoint; private string simTasks;
        private readonly List<Task> tasks = new List<Task>();
        private Transform Parent { get { return fe.Navigation.Pages[MainPage.Versus].Root.transform; } }

        public static void Open(RecoveredFrontend frontend) { Begin(frontend, null, null); }
        // Solo Development Build (driver `holidaysim`): inyecta el modelo y la respuesta de tasks grabados (Sim\holiday_*_halloween2026_LogReal606.json).
        public static void OpenSim(RecoveredFrontend frontend)
        {
            if (!Debug.isDebugBuild) return;
            string dir = Path.Combine(Application.streamingAssetsPath, "Recovered606", "Sim");
            var m = RecoveredConfiguration.Parse(File.ReadAllText(Path.Combine(dir, "holiday_model_halloween2026_LogReal606.json"))).Values;
            Begin(frontend, m, File.ReadAllText(Path.Combine(dir, "holiday_tasks_halloween2026_LogReal606.json")));
        }

        private static void Begin(RecoveredFrontend frontend, Dictionary<string, object> sim, string simTasks)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.HolidayEvent"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredHolidayEvent>(); c.fe = frontend; c.simTasks = simTasks; Current = c;
            c.StartCoroutine(c.Run(sim));
        }

        private static Dictionary<string, object> D(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        private static string S(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : null; }
        private static long L(object o, string k) { long r; return long.TryParse(S(o, k) ?? "", out r) ? r : 0; }

        private IEnumerator Run(Dictionary<string, object> sim)
        {
            Dictionary<string, object> model = null;
            if (sim != null) { activityId = S(sim, "activity_id"); seasonId = (int)L(sim, "season_id"); activePoint = L(sim, "active_point"); model = D(sim, "model"); }
            else
            {
                var s = fe.Services; if (s.Season == null || string.IsNullOrEmpty(s.Season.activity_id)) { Debug.Log("[BBPC.Holiday] sin activity_id vigente"); Close(); yield break; }
                activityId = s.Season.activity_id; seasonId = s.Season.season_id; model = RecoveredSeasonData.HolidayModel(s.DynamicConfiguration, activityId);
                var raw = RecoveredConfiguration.Parse(s.Season.raw).Values; activePoint = L(D(raw, "activity"), "active_point");
            }
            var android = D(D(model, "main_window"), "android"); string name = S(D(model, "main_window"), "name");
            if (android == null || name == null) { Debug.LogWarning("[BBPC.Holiday] holiday_activity." + activityId + ".main_window ausente"); Close(); yield break; }
            var pack = new RemoteSongFile { url = S(android, "url"), md5 = S(android, "md5") };
            yield return RecoveredUiPacks.Ensure(pack, new[] { name, "HolidayTaskCell" });
            var data = RecoveredUiPacks.Load(pack);
            if (data == null) { Debug.LogWarning("[BBPC.Holiday] pack: " + RecoveredUiPacks.LastError); Close(); yield break; }
            cellPack = data;
            // Tareas: GET real (o grabado en simulacion).
            string body = simTasks;
            if (body == null)
            {
                var prm = new Dictionary<string, string> { { "season_id", seasonId.ToString() }, { "activity_id", activityId }, { "type", "1" } };
                yield return fe.Services.FetchObserved(RecoveredReadContracts.ActivityTasks, v => body = v, prm);
            }
            if (body != null) ParseTasks(body); else Debug.LogWarning("[BBPC.Holiday] GET activity/tasks sin cuerpo");
            Build(data, name);
        }

        // HolidayTaskItemViewModel.ParseFromModel (0x293E...): grupos daily, weekly, season; orden final = status 1 (reclamable), 0 (sin terminar), 2 (reclamado) en cada grupo en ese orden.
        private void ParseTasks(string body)
        {
            var d = RecoveredConfiguration.Parse(body).Values; var groups = new List<Task>[3] { new List<Task>(), new List<Task>(), new List<Task>() }; string[] keys = { "daily", "weekly", "season" };
            for (int g = 0; g < 3; g++)
            {
                var blk = D(d, keys[g]); object tl; if (blk == null || !blk.TryGetValue("tasks", out tl)) continue; var list = tl as List<object>; if (list == null) continue;
                foreach (var entry in list)
                {
                    var inner = entry as List<object>; object first = inner != null && inner.Count > 0 ? inner[0] : entry; var t = first as Dictionary<string, object>; if (t == null) continue;
                    var task = new Task { tid = S(t, "tid"), desc = S(t, "desc"), target = (int)L(t, "target"), finish = (int)L(t, "finish"), status = (int)L(t, "status"), shortTerm = g < 2, expiration = L(blk, "expiration"), needProgress = S(t, "need_progress") == "True" || S(t, "need_progress") == "true" };
                    object rl; if (t.TryGetValue("rewards", out rl) && rl is List<object> && ((List<object>)rl).Count > 0) { task.rewardType = (int)L(((List<object>)rl)[0], "type"); task.rewardQty = (int)L(((List<object>)rl)[0], "quantity"); }
                    groups[g].Add(task);
                }
            }
            tasks.Clear();
            foreach (int st in new[] { 1, 0, 2 }) for (int g = 0; g < 3; g++) foreach (var t in groups[g]) if (t.status == st) tasks.Add(t);
            Debug.Log("[BBPC.Holiday] tasks=" + tasks.Count + " claimable=" + tasks.FindAll(x => x.status == 1).Count + " activity=" + activityId);
        }

        private void Build(RecoveredUiData data, string sceneName)
        {
            var sc = Array.Find(data.scenes, x => x.name == sceneName); if (sc == null) { Debug.LogWarning("[BBPC.Holiday] escena ausente " + sceneName); Close(); return; }
            dlg = RecoveredUiBuilder.Build(data, sc, Parent, fe.PortraitCamera); dlg.Root.transform.SetAsLastSibling();
            var canvas = dlg.Find("Canvas");
            if (canvas != null)
            {
                canvas.transform.SetParent(dlg.Root.transform, false);
                if (canvas.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 70; }
                var r = (RectTransform)canvas.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
            }
            // RoleDisplay/DrawingMaskImage: vista previa 3D de la ruleta (RoleDisplay con camara propia), no portada.
            foreach (var n in new[] { "RoleDisplay", "CanvasWithNoEffect" }) { var g = dlg.Find(n); if (g != null) g.SetActive(false); }
            var pt = dlg.Find("ActivePointText"); if (pt != null && pt.TryGetComponent<Text>(out var ptx)) ptx.text = "x" + activePoint;
            var close = dlg.Find("CloseButton"); if (close != null && close.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.transition = Selectable.Transition.None; cb.onClick.RemoveAllListeners(); cb.onClick.AddListener(Close); }
            var add = dlg.Find("AddButton"); if (add != null && add.TryGetComponent<Button>(out var ab)) { ab.onClick.RemoveAllListeners(); ab.onClick.AddListener(() => ShowPage(1)); }
            var loading = dlg.Find("loadingMask"); if (loading != null) loading.SetActive(false);
            BindTab("buttonL", 0); BindTab("buttonR", 1);
            var hint = dlg.Find("buttonR") != null ? dlg.Find("buttonR").transform.Find("Hint") : null; if (hint != null) hint.gameObject.SetActive(tasks.Exists(t => t.status == 1));
            var hintL = dlg.Find("buttonL") != null ? dlg.Find("buttonL").transform.Find("Hint") : null; if (hintL != null) hintL.gameObject.SetActive(false);
            // RouletteCell/PreviewImage: el original activa solo la vista del tipo de premio (rewards GET, no portado); sin datos se ocultan las vistas por defecto (NameBoxComponent trae FriendOrEmoji visible).
            var rp0 = dlg.Find("RoulettePage"); if (rp0 != null) foreach (var t in rp0.GetComponentsInChildren<Transform>(true)) if (t.name == "NameBoxComponent") t.gameObject.SetActive(false);
            BuildTasks();
            ShowPage(0);
            StartCoroutine(LoadRoulette());
            var draw = dlg.Find("DrawButton"); if (draw != null && draw.TryGetComponent<Button>(out var db)) { db.onClick.RemoveAllListeners(); db.onClick.AddListener(() => Debug.Log("[BBPC.Holiday] POST /beatmusic/battle/activity/reward (dry-run, NO enviado) body={\"client_id\":\"<uuid>\",\"season_id\":" + seasonId + ",\"activity_id\":\"" + activityId + "\",\"type\":2,\"id\":\"" + lotteryId + "\",\"cost\":" + lotteryCost + ",\"active_type\":9}  // VSActivePointRewardAcquireModel.Builder.AsRoulette (Ghidra 0x2A05F30): Type=2, ID=lottery.id, Cost=payments[0].quantity; AsEvent: active_type=9")); }
            { var cvx = dlg.Find("Canvas"); var bgx = dlg.Find("bg"); var cc = cvx != null ? cvx.GetComponent<Canvas>() : null; var c4 = new Vector3[4]; if (bgx != null) ((RectTransform)bgx.transform).GetWorldCorners(c4);
              Debug.Log("[BBPC.Holiday] diag root=" + dlg.Root.activeInHierarchy + " canvas=" + (cc != null ? cc.renderMode + " cam=" + (cc.worldCamera != null) + " order=" + cc.sortingOrder + " en=" + cc.enabled : "null") + " bgActive=" + (bgx != null && bgx.activeInHierarchy) + " corners=" + c4[0] + c4[2] + " scale=" + dlg.Root.transform.lossyScale + " layer=" + dlg.Root.layer + " parent=" + dlg.Root.transform.parent.name); }
            Debug.Log("[BBPC.Holiday] dialogo abierto " + activityId + " season=" + seasonId + " puntos=" + activePoint);
        }

        private void BindTab(string name, int page)
        {
            var go = dlg.Find(name); if (go == null) return;
            if (go.TryGetComponent<Toggle>(out var tg)) { tg.onValueChanged.RemoveAllListeners(); tg.onValueChanged.AddListener(on => { if (on) ShowPage(page); }); tg.isOn = page == 0; }
            else { var b = go.GetComponent<Button>() ?? go.AddComponent<Button>(); b.onClick.AddListener(() => ShowPage(page)); }
        }

        private void ShowPage(int page)
        {
            var rp = dlg.Find("RoulettePage"); var tp = dlg.Find("TaskPage");
            if (rp != null) rp.SetActive(page == 0); if (tp != null) tp.SetActive(page == 1);
            foreach (var n in new[] { "buttonL", "buttonR" }) { var g = dlg.Find(n); if (g != null && g.TryGetComponent<Toggle>(out var tg)) { bool want = (n == "buttonL") == (page == 0); if (tg.isOn != want) tg.SetIsOnWithoutNotify(want); } }
        }

        // HolidayTaskScroller.GetCellView: HolidayTaskCell por tarea; patron igual al de PeriodicTaskCell (RenderPeriod).
        private void BuildTasks()
        {
            var view = dlg.Find("TaskScrollView"); if (view == null) return;
            var content = view.transform.Find("Viewport/Content"); if (content == null) return;
            for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);
            var lg = content.GetComponent<LayoutGroup>(); if (lg != null) lg.enabled = false; var fit = content.GetComponent<ContentSizeFitter>(); if (fit != null) fit.enabled = false;
            var scene = Array.Find(cellPack.scenes, s => s.name == "HolidayTaskCell"); if (scene == null) { Debug.LogWarning("[BBPC.Holiday] escena HolidayTaskCell ausente"); return; }
            var tokenSprite = dlg.Find("Token") != null && dlg.Find("Token").TryGetComponent<Image>(out var tk) ? tk.sprite : null;
            int index = 0; var parent = (RectTransform)content;
            foreach (var task in tasks)
            {
                var tree = RecoveredUiBuilder.Build(cellPack, scene, parent, fe.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, scene.name, parent);
                var cell = (RectTransform)tree.Root.transform; cell.anchorMin = new Vector2(.5f, 1); cell.anchorMax = cell.anchorMin; cell.pivot = new Vector2(.5f, 1); cell.anchoredPosition = new Vector2(0, -index * 150); index++;
                var bg = cell.Find("MainBgImage"); if (bg == null) continue;
                // HolidayTaskCell.bgSprites (typetree): [0]=tiaomu1 largo plazo, [1]=tiaowu2 corto plazo, [2]=tiaomu3 completada (TaskCellBase.RefreshUI).
                { long sid = task.status == 2 ? -1803258880616120930L : task.shortTerm ? 1079451647511378940L : 8173646872781873648L; string nm = task.status == 2 ? "tiaomu3_" : task.shortTerm ? "tiaowu2_" : "tiaomu1_";
                  var bsp = RecoveredUiBuilder.Asset<Sprite>(cellPack, "Sprite:" + nm + sid); if (bsp != null) bg.GetComponent<Image>().sprite = bsp; }
                bg.Find("TaskNameText").GetComponent<Text>().text = task.desc ?? "";
                var ap = bg.Find("ActiveImage"); if (ap != null) { var img = ap.GetComponent<Image>(); if (img != null && img.sprite == null && tokenSprite != null) img.sprite = tokenSprite; ap.Find("ActivePointText").GetComponent<Text>().text = "x" + task.rewardQty; }
                var slider = bg.Find("ProgressSlider").GetComponent<Slider>(); slider.maxValue = Math.Max(1, task.target); slider.value = task.finish; slider.gameObject.SetActive(task.needProgress);
                bg.Find("ProgressSlider/ProgressText").GetComponent<Text>().text = task.finish + "/" + task.target;
                var timer = bg.Find("BottomRefreshTimeText"); if (timer != null) timer.gameObject.SetActive(!task.needProgress);
                bg.Find("CompleteImage").gameObject.SetActive(task.status == 2);
                var button = bg.Find("GetButton").GetComponent<Button>(); button.gameObject.SetActive(task.status == 1); button.interactable = true; button.transition = Selectable.Transition.None;
                var t2 = task; button.onClick.RemoveAllListeners(); button.onClick.AddListener(() => Claim(t2));
            }
            parent.anchorMin = new Vector2(0, 1); parent.anchorMax = Vector2.one; parent.pivot = new Vector2(.5f, 1); parent.sizeDelta = new Vector2(0, index * 150); parent.anchoredPosition = Vector2.zero;
        }

        // HolidayTaskScroller.OnReceiveButtonClick -> VSActivityManager.ObtainReward -> POST battle/activity/reward (LogReal606 id 349). DRY-RUN: no se envia.
        private void Claim(Task t)
        {
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + seasonId + ",\"activity_id\":\"" + activityId + "\",\"type\":1,\"id\":\"" + t.tid + "\",\"cost\":0,\"active_type\":9}";
            // Politica de red (RecoveredNetPolicy): body y respuesta verificados con LogReal606 id 349 -> real en build normal; con driver solo BBPC_HOLIDAY_REAL=1 (Dev).
            if (simTasks == null && t.status == 1 && RecoveredNetPolicy.SendVerified("BBPC_HOLIDAY_REAL")) { StartCoroutine(ClaimReal(t, body)); return; }
            Debug.Log("[BBPC.Holiday] POST /beatmusic/battle/activity/reward (dry-run, NO enviado) body=" + body);
            if (simTasks == null || t.status != 1) return;
            ApplyClaimed(t);
        }
        private IEnumerator ClaimReal(Task t, string body)
        {
            string resp = null; yield return fe.Services.PostActivityReward(body, r => resp = r);
            bool ok = false; try { var env = RecoveredConfiguration.Parse(resp ?? "{}").Values; ok = L(env, "status") == 1; } catch (Exception e) { Debug.LogWarning("[BBPC.Holiday] reward respuesta: " + e.Message); }
            if (!ok) { Debug.LogWarning("[BBPC.Holiday] reward no aceptado por el servidor"); yield break; }
            ApplyClaimed(t);
        }
        // Respuesta grabada LogReal606 id 349: data.rewards=[{type 9,quantity}]: VSActivityManager.ObtainReward -> TaskCenterHelper.IncreaseActivePoint + DealRewards, HolidayTaskScroller.OnReceiveButtonClick -> RefreshAll. type 9 no abre GetRewardDialog.
        private void ApplyClaimed(Task t)
        {
            activePoint += t.rewardQty; t.status = 2;
            var pt = dlg.Find("ActivePointText"); if (pt != null && pt.TryGetComponent<Text>(out var ptx)) ptx.text = "x" + activePoint;
            var hint = dlg.Find("buttonR") != null ? dlg.Find("buttonR").transform.Find("Hint") : null; if (hint != null) hint.gameObject.SetActive(tasks.Exists(x => x.status == 1));
            tasks.Sort((x, y) => Order(x.status).CompareTo(Order(y.status)));
            BuildTasks();
            Debug.Log("[BBPC.Holiday] tarea " + t.tid + " reclamada, puntos=" + activePoint);
        }
        private static int Order(int status) { return status == 1 ? 0 : status == 0 ? 1 : 2; }

        // ---- Ruleta: GET battle/activity/rewards {season_id,activity_id,type=1} (LogReal606 id 354). Celdas RouletteCell*_<pos> (probabilities[].pos). Solo diamante (1) y BF (2); tipos 3/4/8 sin vista portada.
        public class RouletteProb { public int pos, probability; public string title, display_probability; public RecoveredTaskReward[] rewards; }
        public class RoulettePay { public int guess, ptype, quantity; }
        public class RouletteLottery { public string id; public RoulettePay[] payments; public RouletteProb[] probabilities; }
        public class RouletteGoods { public string gid; public int ptype, quantity, pstatus, limit, purchased; public RecoveredTaskReward reward; }
        public class RouletteData { public RouletteLottery[] lotteries; public RouletteGoods[] shop; }
        public class RouletteEnv { public int status; public RouletteData data; }
        private RouletteProb[] probs; private Transform[] cells; private bool[] owned; private Transform halo, preview; private Text rewardName;
        private RecoveredUiData rarityData; private RecoveredCoverCache covers;
        private bool playing, winning; private float rewardTime, timing; private int haloIndex = -1, rewardIndex = -1; private GameObject drawingMask;

        private IEnumerator LoadRoulette()
        {
            string body = null;
            if (simTasks != null) { try { body = File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Recovered606", "Sim", "holiday_rewards_halloween2026_LogReal606.json")); } catch (Exception) { } }
            else { var prm = new Dictionary<string, string> { { "season_id", seasonId.ToString() }, { "activity_id", activityId }, { "type", "1" } }; yield return fe.Services.FetchObserved(RecoveredReadContracts.ActivityRewards, v => body = v, prm); }
            if (body == null || dlg == null) yield break;
            var env = SongCatalog.Read<RouletteEnv>(body); if (env == null || env.data == null || env.data.lotteries == null || env.data.lotteries.Length == 0) yield break;
            var lot = env.data.lotteries[0];
            lotteryId = lot.id; lotteryCost = lot.payments != null && lot.payments.Length > 0 ? lot.payments[0].quantity : -1;
            var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); rarityData = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : null;
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            var page = dlg.Find("RoulettePage"); if (page == null) yield break;
            // probabilitiesModels ordenado por pos: indice de lista == indice de RouletteCell (rouletteCellArr) == SetHaloPos(index).
            var list = new List<RouletteProb>(lot.probabilities); list.Sort((a, b) => a.pos.CompareTo(b.pos)); probs = list.ToArray();
            cells = new Transform[probs.Length]; owned = new bool[probs.Length];
            for (int k = 0; k < probs.Length; k++)
            {
                foreach (var t in page.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("RouletteCell") && t.name.EndsWith("_" + probs[k].pos)) { cells[k] = t; break; }
                if (cells[k] == null || probs[k].rewards == null || probs[k].rewards.Length == 0) continue;
                BindReward(cells[k], probs[k].rewards[0]);
            }
            halo = null; foreach (var t in page.GetComponentsInChildren<Transform>(true)) if (t.name == "HaloImage") { halo = t; break; }
            foreach (var t in page.GetComponentsInChildren<Transform>(true)) if (t.name == "PreviewImage") { preview = t; break; }
            if (preview != null) { var rn = preview.Find("RewardNameText"); rewardName = rn != null ? rn.GetComponent<Text>() : null; }
            drawingMask = dlg.Find("DrawingMaskImage");
            InitShowReward();
            RefreshDrawButton(page.transform, env.data.shop);
            { var ex = dlg.Find("ExplainButton"); if (ex != null && ex.TryGetComponent<Button>(out var eb)) { eb.onClick.RemoveAllListeners(); eb.onClick.AddListener(() => ShowPrizePool()); } }
            Debug.Log("[BBPC.Holiday] ruleta: " + probs.Length + " celdas con datos");
        }

        // S8HolidayDrawButton / LotteryDrawButtonBase (Ghidra RoulettePresenter.RefreshData 0x2689930: SetState(Finished) y luego SetState segun BattleActiveRewardsModel.GetStateOfIndex -> LotteryModelV2.CheckHasAll):
        //   DrawPointText = "x"+costo (GetCost = payments[0].quantity). Drawable (no tiene todo el pozo): ClearState = sprite comun y ExtraGoodsCell OCULTO.
        //   Finished (tiene todo): sprite extra (choujianganniu2) + RefreshExtraGoodsCell (S8HolidayDrawButton 0x293DC60) con shop[0] = CommonGoodsModel (get_CommonGoodsModel = primera de VSActivityManager).
        //   ExtraGoodsCell.RefreshUI (0x267D348): CostPointText = quantity, TimesText = purchased"/"limit, BuyButton+TimesText visibles si purchased<limit y pstatus!=0, LimitImage el inverso; premio por RewardDisplay.
        //   Click de compra: SE_Tap + TaskCenterHelper.CheckActivePointAndObtainReward(AsCommonGoods: Type=3, ID=gid, Cost=quantity) -> POST battle/activity/reward (dry-run, no se envia).
        // NO portado: setEffectOn/Off (UnityEvents del prefab, el pack no los exporta).
        private void RefreshDrawButton(Transform page, RouletteGoods[] shop)
        {
            Transform dp = null, cell = null, btn = null;
            foreach (var t in page.GetComponentsInChildren<Transform>(true)) { if (t.name == "DrawPointText" && dp == null) dp = t; else if (t.name == "ExtraGoodsCell" && cell == null) cell = t; else if (t.name == "DrawButton" && btn == null) btn = t; }
            if (dp != null && lotteryCost >= 0 && dp.TryGetComponent<Text>(out var dtx)) dtx.text = "x" + lotteryCost;
            bool finished = owned != null && owned.Length > 0 && NotOwnedCount() == 0; if (Debug.isDebugBuild && simTasks != null && Environment.GetEnvironmentVariable("BBPC_HOLIDAY_SIMFINISHED") == "1") finished = true; // SIM: ver el estado Finished sin ganar todo el pozo
            var g = shop != null && shop.Length > 0 ? shop[0] : null;
            if (cell == null) return;
            if (!finished || g == null || g.reward == null) { cell.gameObject.SetActive(false); return; }
            if (btn != null && btn.TryGetComponent<Image>(out var bi)) { var sp = RecoveredUiPacks.Find(cellPack, "choujianganniu2"); if (sp != null) bi.sprite = sp; }
            cell.gameObject.SetActive(true);
            // SetFinished (Ghidra): coste del boton = goods.quantity (MaxInt si purchased>=limit); interactable = purchased<limit.
            if (dp != null && dp.TryGetComponent<Text>(out var dtx2)) dtx2.text = "x" + (g.purchased >= g.limit ? int.MaxValue : g.quantity);
            if (btn != null && btn.TryGetComponent<Button>(out var dbn)) dbn.interactable = g.purchased < g.limit;
            var cost = cell.Find("CostPointText"); if (cost != null && cost.TryGetComponent<Text>(out var ct)) ct.text = g.quantity.ToString();
            var times = cell.Find("TimesText"); if (times != null && times.TryGetComponent<Text>(out var tt)) tt.text = g.purchased + "/" + g.limit;
            bool can = g.purchased < g.limit && g.pstatus != 0;
            var buy = cell.Find("BuyButton"); if (buy != null) buy.gameObject.SetActive(can); if (times != null) times.gameObject.SetActive(can);
            var lim = cell.Find("LimitImage"); if (lim != null) lim.gameObject.SetActive(!can);
            var di = cell.Find("DiamondImage"); if (di != null) di.gameObject.SetActive(g.reward.type == 1);
            if (g.reward.type == 1 && di != null) { var dt = di.Find("DiamondText"); if (dt != null && dt.TryGetComponent<Text>(out var dx)) dx.text = g.reward.quantity.ToString(); }
            else BindReward(cell, g.reward);
            if (buy != null && buy.TryGetComponent<Button>(out var bb)) { bb.onClick.RemoveAllListeners(); bb.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Debug.Log("[BBPC.Holiday] POST /beatmusic/battle/activity/reward (dry-run, NO enviado) body={\"client_id\":\"<uuid>\",\"season_id\":" + seasonId + ",\"activity_id\":\"" + activityId + "\",\"type\":3,\"id\":\"" + g.gid + "\",\"cost\":" + g.quantity + ",\"active_type\":9}  // AsCommonGoods (Ghidra 0x2A05FC4)"); }); }
            Debug.Log("[BBPC.Holiday] ExtraGoodsCell: gid=" + g.gid + " cost=" + g.quantity + " " + g.purchased + "/" + g.limit);
        }

        // RewardDisplay (vistas por tipo): 1 DiamondText, 2/7/10 BFCover, 3 NameBoxComponent, 4 KeepStar, 8 StarBooster. Mismo patron para RouletteCell y PreviewImage. Devuelve el titulo.
        private string BindReward(Transform root, RecoveredTaskReward r)
        {
            foreach (var n in new[] { "DiamondText", "NameBoxComponent", "BFCover", "DecorCover", "KeepStar", "StarBooster", "GotMaskImage" }) { var c = root.Find(n); if (c != null) c.gameObject.SetActive(false); }
            var rd = root.Find("RoleDisplay"); if (rd != null) rd.gameObject.SetActive(false);
            string title = "";
            if (r.type == 1) { var dt = root.Find("DiamondText"); if (dt != null) { dt.gameObject.SetActive(true); var tx = dt.GetComponent<Text>(); if (tx != null) tx.text = r.quantity.ToString(); } }
            else if (r.type == 2 && r.role != null)
            {
                title = r.role.title ?? "";
                var cv = root.Find("BFCover"); if (cv == null) return title; cv.gameObject.SetActive(true);
                var ri = cv.Find("RarityIcon"); if (rarityData != null) RecoveredRarity.Apply(rarityData, cv.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, r.role);
                var icon = cv.Find("BFIcon"); if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && r.role.icon != null) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, r.role.icon, raw); } // caja = rect authored del BFIcon
            }
            else if (r.type == 3 && r.name_box != null)
            {
                title = r.name_box.box_title ?? "";
                var nb = root.Find("NameBoxComponent"); if (nb == null) return title; nb.gameObject.SetActive(true);
                foreach (var pth in new[] { "NameParent/NameText", "rankingText", "FriendOrEmoji", "GuildParent", "NameParent/GuildParent" }) { var q = nb.Find(pth); if (q != null) q.gameObject.SetActive(false); }
                (nb.gameObject.GetComponent<RecoveredCoverBinding>() ?? nb.gameObject.AddComponent<RecoveredCoverBinding>()).BindLocalSprite(covers, r.name_box.fore_box, nb.GetComponent<Image>());
            }
            else if (r.type == 4 || r.type == 8)
            {
                var st = root.Find(r.type == 4 ? "KeepStar" : "StarBooster"); if (st == null) return title; st.gameObject.SetActive(true);
                foreach (var tn in new[] { "TitleText", "ShowText" }) { var q = st.Find(tn); if (q != null) q.gameObject.SetActive(false); }
                var cnt = st.Find("CountText"); if (cnt != null) cnt.GetComponent<Text>().text = "x" + r.quantity;
            }
            return title;
        }

        // RoulettePresenter.OnExplain (0x2689...) -> DialogTool.CreateShowDetailsDialog = PrizePoolDetailsDialog.RefreshList(probabilitiesModels) (bundle lightdialog28 f9945c71..., pack local por UiPackWorker con raices PrizePoolDetailsDialog + PoolGlPanel).
        // RefreshList: Content.sizeDelta.y = n*123 + 15 + 450; una PoolGlPanel por modelo (Refresh: oculta si sin rewards; ProbabilityText = display_probability o "<probability>%"; RewardNameText = title si no vacio); al final ExplainText al final de Content.
        private RecoveredUiTree prizeTree;
        private void ShowPrizePool()
        {
            if (prizeTree != null || probs == null) return;
            Debug.Log("[BBPC.Holiday] Tracker holiday/click/explain (PrizePoolDetailsDialog)");
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = "f9945c717ae5fa942a6845184c706d4b" }); if (data == null) { Debug.LogWarning("[BBPC.Holiday] PrizePoolDetailsDialog: " + RecoveredUiPacks.LastError); return; }
            var sc = Array.Find(data.scenes, x => x.name == "PrizePoolDetailsDialog"); var pc = Array.Find(data.scenes, x => x.name == "PoolGlPanel"); if (sc == null || pc == null) return;
            // el prefab no trae Canvas: overlay propio (mismo patron que las salas de clan) y la raiz del prefab (escala 0 hasta que DialogManager la muestra) se estira a pantalla
            var h = new GameObject("BBPC.PrizePool", typeof(RectTransform), typeof(Canvas), typeof(RecoveredCanvasScaler), typeof(GraphicRaycaster)); h.transform.SetParent(fe.transform, false);
            var hc = h.GetComponent<Canvas>(); hc.renderMode = RenderMode.ScreenSpaceCamera; hc.worldCamera = fe.PortraitCamera; hc.planeDistance = 100; hc.overrideSorting = true; hc.sortingOrder = 1500;
            var hs = h.GetComponent<RecoveredCanvasScaler>(); hs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; hs.referenceResolution = new Vector2(828, 1792); hs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; hs.matchWidthOrHeight = 1f;
            prizeTree = RecoveredUiBuilder.Build(data, sc, h.transform, fe.PortraitCamera); var root = h; prizeTree.Root.SetActive(true);
            { var wr = (RectTransform)prizeTree.Root.transform; wr.anchorMin = Vector2.zero; wr.anchorMax = Vector2.one; wr.offsetMin = wr.offsetMax = Vector2.zero; wr.localScale = Vector3.one;
              var innerGo = prizeTree.Find("PrizePoolDetailsDialog"); // objeto authored sin RectTransform y con escala 0 (como el resto de dialogos: RecoveredFriendsDialog.BuildDialog)
              if (innerGo != null) { if (innerGo.transform as RectTransform == null) innerGo.AddComponent<RectTransform>(); var inner = (RectTransform)innerGo.transform; inner.anchorMin = Vector2.zero; inner.anchorMax = Vector2.one; inner.offsetMin = inner.offsetMax = Vector2.zero; inner.localScale = Vector3.one; inner.localPosition = new Vector3(inner.localPosition.x, inner.localPosition.y, 0); } }
            var cl = prizeTree.Find("CloseButton"); if (cl != null && cl.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.transition = Selectable.Transition.None; cb.onClick.AddListener(() => { UnityEngine.Object.Destroy(root); prizeTree = null; }); }
            var content = prizeTree.Find("Content"); if (content == null) return;
            var crt = (RectTransform)content.transform; crt.sizeDelta = new Vector2(crt.sizeDelta.x, probs.Length * 123f + 15f + 450f);
            foreach (var pr in probs)
            {
                var cell = RecoveredUiBuilder.Build(data, pc, content.transform, fe.PortraitCamera);
                // el prefab PoolGlPanel (556x93, Content con layout vertical) se instancia directo bajo Content: se saca el objeto authored del envoltorio del builder
                var authored = cell.Find("PoolGlPanel"); if (authored != null && authored.transform != cell.Root.transform) { authored.transform.SetParent(content.transform, false); if (authored.transform.localScale.x == 0f) authored.transform.localScale = Vector3.one; UnityEngine.Object.Destroy(cell.Root); }
                var cr = authored != null ? authored.transform : cell.Root.transform;
                if (pr.rewards == null || pr.rewards.Length == 0) { cr.gameObject.SetActive(false); continue; }
                var pt = cell.Find("ProbabilityText"); if (pt != null && pt.TryGetComponent<Text>(out var ptx)) ptx.text = !string.IsNullOrEmpty(pr.display_probability) ? pr.display_probability : pr.probability + "%";
                string title = PoolBind(cr, pr.rewards[0]);
                var rn = cell.Find("RewardNameText"); if (rn != null && rn.TryGetComponent<Text>(out var rnt)) rnt.text = !string.IsNullOrEmpty(pr.title) ? pr.title : (title ?? "");
            }
            var ex = prizeTree.Find("Explain"); if (ex != null) { ex.transform.SetAsLastSibling(); ex.SetActive(true); } // expTextObj (contenedor Explain) al final de Content
            LayoutRebuilder.ForceRebuildLayoutImmediate(crt);
            var bg = prizeTree.Find("BgPanel"); var c4 = new Vector3[4]; if (bg != null) ((RectTransform)bg.transform).GetWorldCorners(c4); Debug.Log("[BBPC.Holiday] prizepool listo cells=" + content.transform.childCount + " bg=" + c4[0] + c4[2] + " lossy=" + (bg != null ? bg.transform.lossyScale.ToString() : "null") + " canvasEnabled=" + h.GetComponent<Canvas>().enabled);
        }
        // PoolGlPanel: vistas por tipo de RewardDisplay (1 DiamondImage, 2/7/10 BFCover, 3 NameBoxComponent, 4 KeepStarImage, 8 StarBoosterImage).
        private string PoolBind(Transform root, RecoveredTaskReward r)
        {
            foreach (var n in new[] { "DiamondImage", "NameBoxComponent", "BFCover", "DecorCover", "KeepStarImage", "StarBoosterImage", "BorderImage" }) { var c = FindDeep(root, n); if (c != null) c.gameObject.SetActive(false); }
            string title = "";
            if (r.type == 1) { var d = FindDeep(root, "DiamondImage"); if (d != null) d.gameObject.SetActive(true); }
            else if (r.type == 2 && r.role != null)
            {
                title = r.role.title ?? ""; var cv = FindDeep(root, "BFCover"); if (cv == null) return title; cv.gameObject.SetActive(true);
                var ri = cv.Find("RarityIcon"); if (rarityData != null) RecoveredRarity.Apply(rarityData, cv.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, r.role);
                var icon = cv.Find("BFIcon"); if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && r.role.icon != null) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, r.role.icon, raw); }
            }
            else if (r.type == 3 && r.name_box != null)
            {
                title = r.name_box.box_title ?? ""; var nb = FindDeep(root, "NameBoxComponent"); if (nb == null) return title; nb.gameObject.SetActive(true);
                foreach (var pth in new[] { "NameParent/NameText", "rankingText", "FriendOrEmoji", "GuildParent", "NameParent/GuildParent" }) { var q = nb.Find(pth); if (q != null) q.gameObject.SetActive(false); }
                (nb.gameObject.GetComponent<RecoveredCoverBinding>() ?? nb.gameObject.AddComponent<RecoveredCoverBinding>()).BindLocalSprite(covers, r.name_box.fore_box, nb.GetComponent<Image>());
            }
            else if (r.type == 4 || r.type == 8) { var st = FindDeep(root, r.type == 4 ? "KeepStarImage" : "StarBoosterImage"); if (st != null) st.gameObject.SetActive(true); }
            return title;
        }
        private static Transform FindDeep(Transform t, string n) { foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == n) return c; return null; }

        // RoulettePresenter.InitShowReward (0x2689F38): oculta RoleDecorContainer y RewardDisplay.InitGameObject(false); sin halo.
        private void InitShowReward()
        {
            if (halo != null) halo.gameObject.SetActive(false);
            if (preview != null) foreach (var n in new[] { "DiamondText", "NameBoxComponent", "BFCover", "KeepStar", "StarBooster", "RoleDisplay" }) { var c = preview.Find(n); if (c != null) c.gameObject.SetActive(false); }
            if (rewardName != null) rewardName.text = "";
        }

        // ---- Animacion (RoulettePresenter, Ghidra _global/RoulettePresenter.c): Update 0x26890A8, StartDrawAni_d__40 0x268B68C, SetHaloPos_d__35 0x268AF30, GetTargetPos 0x26894B4, GetDistance 0x2689524.
        private int NotOwnedCount() { int c = 0; for (int i = 0; i < owned.Length; i++) if (!owned[i]) c++; return c; }
        private int GetTargetPos(int backIndex, int range)
        {   // retrocede 'range' celdas no poseidas desde backIndex (cclico)
            int n = owned.Length, found = 0; if (range <= 0) return backIndex;
            do { backIndex--; if (backIndex < 0) backIndex = n - 1; if (!owned[backIndex] && ++found == range) break; } while (true);
            return backIndex;
        }
        private int GetDistance(int start, int target)
        {
            if (start == target) return 0; int n = owned.Length, d = 0;
            do { start = start + 1 < n ? start + 1 : 0; d += owned[start] ? 0 : 1; } while (start != target);
            return d;
        }
        // SIM (Development): OnClickDrawFun sin POST: el destino lo elige el driver (`holidaydraw N`), en el original sale de la respuesta (pid -> GetRewardIndexByPid).
        public void SimDraw(int pos)
        {
            if (!Debug.isDebugBuild || simTasks == null || probs == null || playing) return;
            rewardIndex = Array.FindIndex(probs, p => p.pos == pos); if (rewardIndex < 0) return;
            Debug.Log("[BBPC.Holiday] SIM OnClickDrawFun: Tracker holiday/click/draw; SE_Tap; sin POST; destino=" + pos);
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            if (drawingMask != null) drawingMask.SetActive(true);
            playing = true; winning = false; timing = 0; if (haloIndex < 0) haloIndex = 0; // haloIndex arranca en 0 (campo por defecto)
            StartCoroutine(DrawAni());
        }
        private IEnumerator DrawAni()
        {
            int count = NotOwnedCount();
            if (count != 1)
            {
                rewardTime = 0.8f; // 0x3f4ccccd
                for (int i = 0; i < 8; i++) { yield return new WaitForSeconds(0.1f); rewardTime += -0.09f; }
                int target = GetTargetPos(rewardIndex, 8); int dist = GetDistance(haloIndex, target);
                yield return new WaitForSeconds((count + dist) * 0.08f);
            }
            else yield return new WaitForSeconds(0.4f);
            for (int i = 0; i < 7; i++) { yield return new WaitForSeconds(0.2f); rewardTime += 0.06f; }
            winning = true;
        }
        private void Update()
        {
            if (!playing || cells == null) return;
            timing += Time.deltaTime; if (timing < rewardTime) return; timing = 0;
            do { haloIndex++; if (haloIndex >= cells.Length) haloIndex = 0; } while (owned[haloIndex] && NotOwnedCount() > 0);
            RecoveredSoundManager.PlayOneShot("SE_Click");
            StartCoroutine(SetHaloPos(haloIndex));
        }
        private IEnumerator SetHaloPos(int index)
        {
            if (halo != null && cells[index] != null)
            {
                halo.gameObject.SetActive(true); halo.position = cells[index].position; ((RectTransform)halo).sizeDelta = ((RectTransform)cells[index]).sizeDelta;
            }
            if (index < probs.Length && probs[index].rewards != null && probs[index].rewards.Length > 0 && preview != null)
            {   // ShowRewardByModel(probabilitiesModels[index]): PreviewImage con el premio bajo el halo. RoleDisplay (3D RoleDecorContainer) no portado: el BF se muestra con BFCover.
                string t = BindReward(preview, probs[index].rewards[0]); if (rewardName != null) rewardName.text = t;
            }
            if (winning && index == rewardIndex)
            {
                playing = false; // original: Update sigue activo hasta que RefreshData limpia isOnClickPlaying; aqui se detiene en el premio.
                yield return new WaitForSeconds(0.3f); // 0x3fd3333340000000
                RecoveredSoundManager.PlayOneShot("SE_Up_Level");
                if (drawingMask != null) drawingMask.SetActive(false);
                Debug.Log("[BBPC.Holiday] SIM ruleta termina en pos=" + probs[index].pos + " (original: ShowRewardModels(getModels) + refresh, no portado)");
            }
        }

        // ---- popup_window (VSPopupManager: SeasonDescription 0, WorldFaction 1, Holiday 2, WorldBoss 3, Trial* 4-5; solo Holiday portado). HolidayPopupRegistry.ShouldShow (0x2919D24):
        // VSActivityModel.ShouldDisplayIntroduce (ahora < activity.introduce_close_ts) && (activity_id != ultimo mostrado || >24 h desde la ultima vez). Se evalua al abrir el panel VS.
        // S8HolidayEventPopupDialog: CloseButton, FightBossButton (GotoBossFight -> BossFight), GetBFButton (GotoHolidayDialog -> dialogo del evento).
        // HolidayPopupRegistry: campos ESTATICOS en memoria (no persisten entre ejecuciones, como el original)
        private static string lastPopupId = ""; private static long lastPopupTs;
        public static IEnumerator PopupFlow(RecoveredFrontend frontend) { yield return PopupRoutine(frontend, false); while (popupTree != null && popupTree.Root != null && popupTree.Root.activeSelf) yield return null; }
        private static RecoveredUiTree popupTree;
        private static RemoteSongFile PopupPack(Dictionary<string, object> model, out string name) { var a = D(D(model, "popup_window"), "android"); name = S(D(model, "popup_window"), "name"); return a == null || name == null ? null : new RemoteSongFile { url = S(a, "url"), md5 = S(a, "md5") }; }
        public static IEnumerator PreloadPopup(RecoveredFrontend fe)
        {
            var s = fe.Services; if (s.Season == null || string.IsNullOrEmpty(s.Season.activity_id)) yield break; string name;
            var pack = PopupPack(RecoveredSeasonData.HolidayModel(s.DynamicConfiguration, s.Season.activity_id), out name); if (pack != null) yield return RecoveredUiPacks.Ensure(pack, new[] { name });
        }
        public static void OfferPopupSim(RecoveredFrontend frontend) { if (Debug.isDebugBuild && frontend != null) frontend.StartCoroutine(PopupRoutine(frontend, true)); }
        private static IEnumerator PopupRoutine(RecoveredFrontend fe, bool sim)
        {
            Dictionary<string, object> model; string id; long now, introduceClose = 0;
            if (sim)
            {
                var m = RecoveredConfiguration.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Recovered606", "Sim", "holiday_model_halloween2026_LogReal606.json"))).Values; model = D(m, "model"); id = S(m, "activity_id"); now = 0; introduceClose = 1;
            }
            else
            {
                float until = Time.unscaledTime + 20f; while (Time.unscaledTime < until && (fe.Services.Season == null || fe.Services.CurrentServerTimestamp == null)) yield return null;
                var s = fe.Services; if (s.Season == null || string.IsNullOrEmpty(s.Season.activity_id) || s.CurrentServerTimestamp == null) yield break;
                id = s.Season.activity_id; now = s.CurrentServerTimestamp.Value; model = RecoveredSeasonData.HolidayModel(s.DynamicConfiguration, id);
                introduceClose = L(D(RecoveredConfiguration.Parse(s.Season.raw).Values, "activity"), "introduce_close_ts");
                if (!(now < introduceClose)) yield break;
                if (lastPopupId == id && (now - lastPopupTs) / 3600000.0 <= 24.0) yield break;
            }
            var android = D(D(model, "popup_window"), "android"); string name = S(D(model, "popup_window"), "name"); if (android == null || name == null) yield break;
            if (!sim) { lastPopupId = id; lastPopupTs = now; }
            var pack = new RemoteSongFile { url = S(android, "url"), md5 = S(android, "md5") };
            float asked = Time.realtimeSinceStartup; yield return RecoveredUiPacks.Ensure(pack, new[] { name }); Debug.Log("[BBPC.Holiday] popup listo en " + (int)((Time.realtimeSinceStartup - asked) * 1000) + " ms");
            while (!sim && RecoveredVsPopupQueue.PlayerDialogOpen(fe)) yield return null;
            var data = RecoveredUiPacks.Load(pack); var sc = data == null ? null : Array.Find(data.scenes, x => x.name == name); if (sc == null) { Debug.LogWarning("[BBPC.Holiday] popup pack: " + RecoveredUiPacks.LastError); yield break; }
            var parent = fe.Navigation.Pages[MainPage.Versus].Root.transform;
            var tree = RecoveredUiBuilder.Build(data, sc, parent, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling(); popupTree = tree;
            var canvas = tree.Find("Canvas");
            if (canvas != null)
            {
                canvas.transform.SetParent(tree.Root.transform, false);
                if (canvas.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 65; }
                var r = (RectTransform)canvas.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
            }
            Action dismiss = () => { if (tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); } };
            Wire(tree, "CloseButton", dismiss);
            Wire(tree, "FightBossButton", () => { dismiss(); RecoveredBossFight.Open(fe); });
            Wire(tree, "GetBFButton", () => { dismiss(); if (sim) OpenSim(fe); else Open(fe); });
            Debug.Log("[BBPC.Holiday] popup mostrado " + name + " sim=" + sim);
        }
        private static void Wire(RecoveredUiTree t, string n, Action a) { var g = t.Find(n); if (g != null && g.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); } }

        public void Close() { if (dlg != null && dlg.Root != null) { dlg.Root.SetActive(false); Destroy(dlg.Root); } dlg = null; if (Current == this) Current = null; Destroy(gameObject); }
    }
}
