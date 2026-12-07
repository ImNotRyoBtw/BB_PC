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
            foreach (var n in new[] { "RoleDisplay", "DrawingMaskImage", "CanvasWithNoEffect" }) { var g = dlg.Find(n); if (g != null) g.SetActive(false); }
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
            var draw = dlg.Find("DrawButton"); if (draw != null && draw.TryGetComponent<Button>(out var db)) { db.onClick.RemoveAllListeners(); db.onClick.AddListener(() => Debug.Log("[BBPC.Holiday] DrawButton (dry-run: POST lottery no portado) activity=" + activityId)); }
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
                bg.Find("TaskNameText").GetComponent<Text>().text = task.desc ?? "";
                var ap = bg.Find("ActiveImage"); if (ap != null) { var img = ap.GetComponent<Image>(); if (img != null && img.sprite == null && tokenSprite != null) img.sprite = tokenSprite; ap.Find("ActivePointText").GetComponent<Text>().text = "x" + task.rewardQty; }
                var slider = bg.Find("ProgressSlider").GetComponent<Slider>(); slider.maxValue = Math.Max(1, task.target); slider.value = task.finish; slider.gameObject.SetActive(task.needProgress);
                bg.Find("ProgressSlider/ProgressText").GetComponent<Text>().text = task.finish + "/" + task.target;
                var timer = bg.Find("BottomRefreshTimeText"); if (timer != null) timer.gameObject.SetActive(!task.needProgress);
                bg.Find("CompleteImage").gameObject.SetActive(task.status == 2);
                var button = bg.Find("GetButton").GetComponent<Button>(); button.gameObject.SetActive(task.status == 1);
                var t2 = task; button.onClick.RemoveAllListeners(); button.onClick.AddListener(() => Claim(t2));
            }
            parent.anchorMin = new Vector2(0, 1); parent.anchorMax = Vector2.one; parent.pivot = new Vector2(.5f, 1); parent.sizeDelta = new Vector2(0, index * 150); parent.anchoredPosition = Vector2.zero;
        }

        // HolidayTaskScroller.OnReceiveButtonClick -> VSActivityManager.ObtainReward -> POST battle/activity/reward (LogReal606 id 349). DRY-RUN: no se envia.
        private void Claim(Task t)
        {
            Debug.Log("[BBPC.Holiday] POST /beatmusic/battle/activity/reward (dry-run, NO enviado) body={\"client_id\":\"<uuid>\",\"season_id\":" + seasonId + ",\"activity_id\":\"" + activityId + "\",\"type\":1,\"id\":\"" + t.tid + "\",\"cost\":0,\"active_type\":9}");
        }

        public void Close() { if (dlg != null && dlg.Root != null) { dlg.Root.SetActive(false); Destroy(dlg.Root); } dlg = null; if (Current == this) Current = null; Destroy(gameObject); }
    }
}
