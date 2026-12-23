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
    // <Name> + HolidayTaskCell [+ HolidayExchangeCell, HolidaySignInCell segun el tipo]). ActivityType (VSActivityModel): 1 LotteryAndTask {Roulette, Tasks},
    // 2 ExchangeTaskAndSignIn {Exchange, Tasks, SignIn} (Christmas Eve S29), 3 LotteryTaskAndSignIn {Roulette, Tasks, SignIn}. HolidayEventDialogTab: buttonL/M/R en el orden de las paginas.
    // GET battle/activity/tasks {season_id,activity_id,type}: "1" tareas, "2" check-in (data.signin). GET battle/activity/rewards: "1" ruleta/shop, "2" lista exchange (el servidor devuelve las tres listas con cualquier type).
    // POST battle/activity/reward (VSActivePointRewardAcquireModel): type 1 = tarea o dia de check-in (id=tid, cost 0), 2 = ruleta (id=lottery.id), 3 = articulo (id=gid, cost=quantity). Con driver no se envia nada (RecoveredNetPolicy).
    // Ruleta (HolidayRoulettePresenter.OnClickDrawFun 0x293D264): boton -> POST type 2 {id=lottery.id, cost} -> data.pid = celda premiada; con todo ganado (wins = probabilities) el mismo boton compra shop[0] (type 3).
    // SIN trafico grabado del POST type 2: la respuesta {rewards,pid,cost} sale de VSActivityManager.ActivityRewardRespModel. Centro: rol animado (ShowCenterRole) y filtro gris SetGrayOn/Off con todo ganado (RefreshGray).
    public sealed class RecoveredHolidayEvent : MonoBehaviour
    {
        public static RecoveredHolidayEvent Current { get; private set; }
        private sealed class Task { public string tid, desc; public int target, finish, status, rewardQty; public bool needProgress, shortTerm; public long expiration; public RecoveredTaskReward[] rewards; }

        private RecoveredFrontend fe; private RecoveredUiTree dlg; private RecoveredUiData cellPack;
        private string activityId; private int seasonId; private string sim; private ActivityState st; private Dictionary<string, object> model;
        private long activePoint { get { return st.point; } set { st.point = value; } }
        private readonly List<Task> tasks = new List<Task>();
        private Transform Parent { get { return fe.Navigation.Pages[MainPage.Versus].Root.transform; } }

        // VSActivityModel (battle/season activity). Se conserva mientras no llegue otra respuesta de season: los reclamos locales actualizan saldo y estados (y con ellos el punto rojo del boton de entrada).
        public sealed class ActivityState
        {
            public string raw; public int type, cost, task, signin; public long point;
            // get_ShouldShowHint: 1 = puntos>=lottery_cost || tareas; 2 = tareas || check-in; 3 = puntos>=lottery_cost || tareas || check-in (HintStatus 1 = Hint).
            public bool ShouldHint { get { bool t = task == 1, s = signin == 1, l = point >= cost; return type == 1 ? l || t : type == 2 ? t || s : type == 3 && (l || t || s); } }
            // get_EntryPageIndex: tipo 1 = tareas?1:0; tipos 2 y 3 = check-in?2 : tareas?1 : 0. HolidayEntryButton.ShowDialogAsync -> SetFirstPageIndex.
            public int EntryPage { get { return type != 1 && signin == 1 ? 2 : task == 1 ? 1 : 0; } }
        }
        private static ActivityState live;
        private static ActivityState ParseState(Dictionary<string, object> a, string raw) { return new ActivityState { raw = raw, type = (int)L(a, "type"), cost = (int)L(a, "lottery_cost"), task = (int)L(a, "task_status"), signin = (int)L(a, "signin_status"), point = L(a, "active_point") }; }
        public static ActivityState StateOf(RecoveredSeasonData season)
        {
            if (season == null || string.IsNullOrEmpty(season.activity_id) || season.raw == null) return null;
            if (live == null || !ReferenceEquals(live.raw, season.raw)) live = ParseState(D(RecoveredConfiguration.Parse(season.raw).Values, "activity"), season.raw);
            return live;
        }

        public static void Open(RecoveredFrontend frontend) { Begin(frontend, null, -1); }
        // Solo Development Build (driver `holidaysim [xmas] [saldo]`): modelo y respuestas GET grabadas (Sim\holiday_*). Nada sale a la red; reclamar/intercambiar solo cambia el estado de la simulacion.
        // `saldo` sustituye active_point (el real grabado de Navidad es 0) para ver los estados de compra.
        public static void OpenSim(RecoveredFrontend frontend, string tag = "halloween", int points = -1) { if (Debug.isDebugBuild) Begin(frontend, tag, points); }
        // tag "next" = evento siguiente grabado (christmas_2026, tipo 3) con la ruleta real de Halloween 2026 (sin premios ganados); "nextwins" = la misma pantalla con la respuesta real "todo ganado" (LogF id 136).
        private static bool SimNext(string tag) { return tag == "next" || tag == "nextwins"; }
        private static string SimFile(string tag, string kind)
        {
            if (SimNext(tag)) { if (kind != "rewards") tag = "xmas"; else if (tag == "nextwins") { string w = Path.Combine(Application.streamingAssetsPath, "Recovered606", "Sim", "holiday_rewards_halloween2024_wins_LogF.json"); return File.Exists(w) ? File.ReadAllText(w) : null; } }
            string n = tag == "xmas" ? (kind == "model" ? "holiday_model_" : kind == "rewards" ? "holiday_rewards_" : kind == "signin" ? "holiday_tasks_type2_" : "holiday_tasks_type1_") + "christmaseve2026.json" : "holiday_" + kind + "_halloween2026_LogReal606.json";
            string f = Path.Combine(Application.streamingAssetsPath, "Recovered606", "Sim", n); return File.Exists(f) ? File.ReadAllText(f) : null;
        }
        // Devuelve el modelo holiday_activity[id] y rellena id/season/estado con lo grabado. Halloween (LogReal606) no trae type/estados: tipo 1.
        private static Dictionary<string, object> SimModel(string tag, out string id, out int season, out ActivityState state)
        {
            if (tag == "xmas" || SimNext(tag))
            {
                var j = SongCatalog.Read<SimIds>(SimFile(tag, "model")); id = j.activity.activity_id; season = j.activity.season_id; string wrapped = "{\"status\":1,\"data\":" + SimFile(tag, "model") + "}";
                var v = RecoveredConfiguration.Parse(wrapped).Values; state = ParseState(D(v, "activity"), null); if (SimNext(tag)) { id = S(D(v, "next_activity"), "activity_id"); state.type = 3; state.task = state.signin = 0; } return D(D(v, "holiday_activity"), id);
            }
            var m = RecoveredConfiguration.Parse(SimFile(tag, "model")).Values; id = S(m, "activity_id"); season = (int)L(m, "season_id"); state = ParseState(m, null); state.type = 1; return D(m, "model");
        }
        public class SimIds { public SimActivity activity; } public class SimActivity { public string activity_id; public int season_id; }

        // Dev (driver `holidayfetch`): guarda en persistentDataPath\server_replies las lecturas GET del evento vigente. Ghidra VSActivityManager: tasks type "1" (RefreshEventActivityTasksInfoAsync) y "2"
        // (RefreshEventSignInTasksInfoAsync); rewards type "1" (RefreshEventRewardsInfoAsync) y "2" (RefreshEventExchangeInfoAsync). type 0/3 y sin type solo para comprobar que responde el servidor. Sin POST.
        public static IEnumerator CaptureReads(RecoveredFrontend fe)
        {
            if (!Debug.isDebugBuild) yield break; var s = fe.Services; if (s.Season == null) { Debug.LogWarning("[BBPC.Holiday] captura: sin Season"); yield break; }
            string dir = Path.Combine(Application.persistentDataPath, "server_replies"), id = s.Season.activity_id; Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "holiday_season.json"), s.Season.raw ?? "");
            string dyn = null; yield return s.FetchObserved(RecoveredReadContracts.DynamicConfig, v => dyn = v); if (dyn != null) File.WriteAllText(Path.Combine(dir, "holiday_dynamic.json"), dyn);
            foreach (var route in new[] { RecoveredReadContracts.ActivityTasks, RecoveredReadContracts.ActivityRewards }) foreach (var type in new[] { "1", "2", "0", "3", "" })
            {
                var prm = new Dictionary<string, string> { { "season_id", s.Season.season_id.ToString() }, { "activity_id", id } }; if (type != "") prm["type"] = type;
                string body = null; yield return s.FetchObserved(route, v => body = v, prm);
                Debug.Log("[BBPC.Holiday] captura " + route + " type=" + type + " bytes=" + (body == null ? "null " + s.Status : body.Length.ToString()));
                if (body != null) File.WriteAllText(Path.Combine(dir, "holiday_" + route.Substring(route.LastIndexOf('/') + 1) + "_type" + type + ".json"), body);
            }
        }

        private static void Begin(RecoveredFrontend frontend, string sim, int simPoints)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.HolidayEvent"); go.transform.SetParent(frontend.transform, false);
            var c = go.AddComponent<RecoveredHolidayEvent>(); c.fe = frontend; c.sim = sim; Current = c;
            c.StartCoroutine(c.Run(simPoints));
        }

        private static Dictionary<string, object> D(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        private static string S(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : null; }
        private static long L(object o, string k) { long r; return long.TryParse(S(o, k) ?? "", out r) ? r : 0; }

        private IEnumerator Run(int simPoints)
        {
            if (sim != null) { model = SimModel(sim, out activityId, out seasonId, out st); if (simPoints >= 0) st.point = simPoints; }
            else
            {
                var s = fe.Services; if (s.Season == null || string.IsNullOrEmpty(s.Season.activity_id)) { Debug.Log("[BBPC.Holiday] sin activity_id vigente"); Close(); yield break; }
                activityId = s.Season.activity_id; seasonId = s.Season.season_id; model = RecoveredSeasonData.HolidayModel(s.DynamicConfiguration, activityId); st = StateOf(s.Season);
            }
            var android = D(D(model, "main_window"), "android"); string name = S(D(model, "main_window"), "name");
            if (android == null || name == null) { Debug.LogWarning("[BBPC.Holiday] holiday_activity." + activityId + ".main_window ausente"); Close(); yield break; }
            var pack = new RemoteSongFile { url = S(android, "url"), md5 = S(android, "md5") };
            var roots = new List<string> { name, "HolidayTaskCell" }; if (st.type == 2) roots.Add("HolidayExchangeCell"); if (st.type == 2 || st.type == 3) roots.Add("HolidaySignInCell");
            yield return RecoveredUiPacks.Ensure(pack, roots.ToArray(), true);
            var data = RecoveredUiPacks.Load(pack);
            if (data == null) { Debug.LogWarning("[BBPC.Holiday] pack: " + RecoveredUiPacks.LastError); Close(); yield break; }
            cellPack = data; covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); rarityData = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : null;
            Build(data, name, RecoveredUiPacks.FindDirectory(pack.md5));
        }

        // GET de una pagina (o el JSON grabado en simulacion).
        private IEnumerator Fetch(bool taskRoute, string type, Action<string> done)
        {
            if (sim != null) { done(SimFile(sim, !taskRoute ? "rewards" : type == "2" ? "signin" : "tasks")); yield break; }
            string body = null; var prm = new Dictionary<string, string> { { "season_id", seasonId.ToString() }, { "activity_id", activityId }, { "type", type } };
            yield return fe.Services.FetchObserved(taskRoute ? RecoveredReadContracts.ActivityTasks : RecoveredReadContracts.ActivityRewards, v => body = v, prm);
            if (body == null) Debug.LogWarning("[BBPC.Holiday] GET activity/" + (taskRoute ? "tasks" : "rewards") + " type=" + type + " sin cuerpo");
            done(body);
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
                    object rl; if (t.TryGetValue("rewards", out rl) && rl is List<object> && ((List<object>)rl).Count > 0) { var rw = ((List<object>)rl)[0]; task.rewardQty = (int)L(rw, "quantity"); task.rewards = new[] { new RecoveredTaskReward { type = (int)L(rw, "type"), quantity = task.rewardQty } }; }
                    groups[g].Add(task);
                }
            }
            tasks.Clear();
            foreach (int st in new[] { 1, 0, 2 }) for (int g = 0; g < 3; g++) foreach (var t in groups[g]) if (t.status == st) tasks.Add(t);
            Debug.Log("[BBPC.Holiday] tasks=" + tasks.Count + " claimable=" + tasks.FindAll(x => x.status == 1).Count + " activity=" + activityId);
        }

        private void Build(RecoveredUiData data, string sceneName, string dir)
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
            // RoleDisplay (RawImage de PreviewImage): se activa al mostrar un rol (ShowCenterRole). CanvasWithNoEffect no tiene hijos en Halloween26/Christmas26.
            foreach (var n in new[] { "RoleDisplay", "CanvasWithNoEffect" }) { var g = dlg.Find(n); if (g != null) g.SetActive(false); }
            // LocalizedDynamicConfigText (path "holiday.<id>.main_title" en los dialogos de evento) -> app_config/dynamic localized_string.
            SetDynamicText(fe, dlg, sc, activityId, "main_title");
            RefreshPoint();
            var close = dlg.Find("CloseButton"); if (close != null && close.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.transition = Selectable.Transition.None; cb.onClick.RemoveAllListeners(); cb.onClick.AddListener(Close); }
            // RouletteCell/PreviewImage: el original activa solo la vista del tipo de premio; hasta que llegan los datos se ocultan las vistas por defecto (NameBoxComponent trae FriendOrEmoji visible).
            var rp0 = dlg.Find("RoulettePage"); if (rp0 != null) foreach (var t in rp0.GetComponentsInChildren<Transform>(true)) if (t.name == "NameBoxComponent") t.gameObject.SetActive(false);
            BindTabs(data, dir);
            var add = dlg.Find("AddButton"); if (add != null && add.TryGetComponent<Button>(out var ab)) { ab.onClick.RemoveAllListeners(); ab.onClick.AddListener(() => ShowPage(pages.FindIndex(p => p.node == "TaskPage"))); } // HolidayTokenPresenter: GoToPage<TaskCenterPage>
            { var draw = dlg.Find("DrawButton"); if (draw != null && draw.TryGetComponent<Button>(out var db)) { drawButton = db; drawImage = draw.GetComponent<Image>(); commonButton = drawImage != null ? drawImage.sprite : null; db.transition = Selectable.Transition.None; db.onClick.RemoveAllListeners(); db.onClick.AddListener(() => Draw(-1)); } } // commonButton = sprite del prefab
            ShowPage(Mathf.Clamp(st.EntryPage, 0, pages.Count - 1));
            { var cvx = dlg.Find("Canvas"); var bgx = dlg.Find("bg"); var cc = cvx != null ? cvx.GetComponent<Canvas>() : null; var c4 = new Vector3[4]; if (bgx != null) ((RectTransform)bgx.transform).GetWorldCorners(c4);
              Debug.Log("[BBPC.Holiday] diag root=" + dlg.Root.activeInHierarchy + " canvas=" + (cc != null ? cc.renderMode + " cam=" + (cc.worldCamera != null) + " order=" + cc.sortingOrder + " en=" + cc.enabled : "null") + " bgActive=" + (bgx != null && bgx.activeInHierarchy) + " corners=" + c4[0] + c4[2] + " scale=" + dlg.Root.transform.lossyScale + " layer=" + dlg.Root.layer + " parent=" + dlg.Root.transform.parent.name); }
            Debug.Log("[BBPC.Holiday] dialogo abierto " + activityId + " season=" + seasonId + " tipo=" + st.type + " puntos=" + activePoint + " task_status=" + st.task + " signin_status=" + st.signin + " pagina=" + current + (sim != null ? " SIM " + sim : ""));
        }

        private static void SetDynamicText(RecoveredFrontend fe, RecoveredUiTree tree, UiScene scene, string id, string leaf)
        {
            var cfg = fe.Services != null ? fe.Services.DynamicConfiguration : null; string s = cfg == null ? null : S(D(D(D(cfg.Values, "localized_string"), "holiday"), id), leaf); if (s == null) return;
            foreach (var o in scene.objects) if (o.scripts != null && Array.IndexOf(o.scripts, "Universal.Modules.Base.LocalizedDynamicConfigText") >= 0 && tree.Objects.TryGetValue(o.id, out var go) && go.TryGetComponent<Text>(out var tx)) tx.text = s;
        }
        private void RefreshPoint() { var pt = dlg.Find("ActivePointText"); if (pt != null && pt.TryGetComponent<Text>(out var ptx)) ptx.text = "x" + activePoint; } // HolidayTokenPresenter

        // ---- Paginas y pestanas (HolidayEventDialogTab: TabItem {toggle, page, hint, ToggleAnimation}).
        private sealed class Page { public string node; public GameObject hint; public RecoveredUiClipPlayer anim; public Toggle toggle; public bool ready; }
        private readonly List<Page> pages = new List<Page>(); private int current = -1, pageToken; private bool busy;
        private void BindTabs(RecoveredUiData data, string dir)
        {
            foreach (var n in new[] { "RoulettePage", "ExchangeShopPage", "TaskPage", "SignInPage" }) if (dlg.Find(n) != null) pages.Add(new Page { node = n });
            var anim = RecoveredUiAnim.Load(dir); int k = 0;
            foreach (var n in new[] { "buttonL", "buttonM", "buttonR" })
            {
                var go = dlg.Find(n); if (go == null || k >= pages.Count) continue; int i = k++; var p = pages[i];
                var h = go.transform.Find("Hint"); p.hint = h != null ? h.gameObject : null;
                // ToggleAnimation: triggers "idle"/"selected" del Animator tabButton* (posicion, sprite, color y sombra del texto).
                if (anim != null && anim.animators != null) foreach (var a in anim.animators) if (dlg.Objects.TryGetValue(a.owner, out var ago) && ago == go) p.anim = RecoveredUiClipPlayer.Attach(go, anim, a, data);
                if (go.TryGetComponent<Toggle>(out p.toggle)) { p.toggle.onValueChanged.RemoveAllListeners(); p.toggle.SetIsOnWithoutNotify(false); p.toggle.onValueChanged.AddListener(on => { if (on) ShowPage(i); }); }
                else { var b = go.GetComponent<Button>() ?? go.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.onClick.AddListener(() => ShowPage(i)); }
            }
            if (sim != null && st.task == 0) { ParseTasks(SimFile(sim, "tasks")); st.task = tasks.Exists(t => t.status == 1) ? 1 : 0; } // grabacion sin task_status: solo el punto rojo
            RefreshHints();
        }
        // SignIn/Tasks = CheckAnyCompleteButNotReceived; ExchangeShopPage = siempre false; ruleta = VSActivityModel.ShouldShowHintOnLottery (0x29EF748): lottery_cost <= active_point.
        private void RefreshHints() { foreach (var p in pages) if (p.hint != null) p.hint.SetActive(p.node == "TaskPage" ? st.task == 1 : p.node == "RoulettePage" ? st.point >= st.cost : p.node == "SignInPage" && st.signin == 1); }

        // HolidayEventDialog.ActivePage: loadingMask visible, resto de paginas ocultas, refresca los datos de la pagina y la activa.
        private void ShowPage(int page)
        {
            if (dlg == null || page < 0 || page >= pages.Count || page == current) return; current = page;
            for (int i = 0; i < pages.Count; i++)
            {
                if (pages[i].toggle != null) pages[i].toggle.SetIsOnWithoutNotify(i == page);
                if (pages[i].anim != null) pages[i].anim.PlayState(i == page ? "selected" : "idle");
                if (i != page) dlg.Find(pages[i].node).SetActive(false);
            }
            if (gray != null) gray.SetActive(false);
            StartCoroutine(Activate(pages[page], ++pageToken));
        }
        private void Mask(bool on)
        {
            var m = dlg != null ? dlg.Find("loadingMask") : null; if (m == null) return;
            var ind = m.transform.Find("LoadingIndicator"); if (ind != null && ind.GetComponent<RecoveredLoadingIndicator>() == null) ind.gameObject.AddComponent<RecoveredLoadingIndicator>();
            m.SetActive(on);
        }
        private IEnumerator Activate(Page p, int token)
        {
            var go = dlg.Find(p.node);
            if (sim == null || !p.ready) { if (!p.ready) go.SetActive(false); Mask(true); yield return Load(p, token); if (dlg == null || token != pageToken) yield break; p.ready = true; }
            go.SetActive(true); Mask(false);
            Debug.Log("[BBPC.Holiday] pagina " + p.node + " activa");
        }
        private IEnumerator Load(Page p, int token)
        {
            string body = null; Func<bool> stale = () => dlg == null || (token >= 0 && token != pageToken);
            if (p.node == "RoulettePage") { yield return LoadRoulette(stale); yield break; } // RefreshDataForActivePanel: pide los datos cada vez que se entra
            yield return Fetch(p.node != "ExchangeShopPage", p.node == "TaskPage" ? "1" : "2", v => body = v);
            if (body == null && !stale() && p.node == "TaskPage") { LoadError(p); yield break; }
            if (body == null || stale()) yield break; if (pages[current] == p) dlg.Find(p.node).SetActive(true); // activa antes de crear celdas: las portadas se enlazan con el objeto activo
            if (p.node == "TaskPage") { ParseTasks(body); st.task = tasks.Exists(t => t.status == 1) ? 1 : 0; BuildTasks(); }
            else if (p.node == "SignInPage")
            {   // RefreshEventSignInTasksInfoAsync: SignInTaskModels = data.signin.tasks[i][0], en el orden del servidor.
                var env = SongCatalog.Read<SignEnv>(body); signs.Clear();
                if (env != null && env.data != null && env.data.signin != null && env.data.signin.tasks != null) foreach (var g in env.data.signin.tasks) if (g != null && g.Length > 0 && g[0] != null) signs.Add(g[0]);
                st.signin = signs.Exists(t => t.status == 1) ? 1 : 0; BuildSignIn(true);
            }
            else { var env = SongCatalog.Read<RouletteEnv>(body); goods.Clear(); if (env != null && env.data != null && env.data.exchange != null) goods.AddRange(env.data.exchange); BuildExchange(); }
            RefreshHints();
            Debug.Log("[BBPC.Holiday] " + p.node + " datos: tasks=" + tasks.Count + " signin=" + signs.Count + " exchange=" + goods.Count);
        }

        // EnhancedScroller de las tres listas (typetree): spacing 10, padding.top 5; su VerticalLayoutGroup (creado en Awake) estira las celdas al ancho del Content (700).
        private Transform ClearList(string view)
        {
            var v = dlg.Find(view); var content = v != null ? v.transform.Find("Viewport/Content") : null; if (content == null) return null;
            for (int i = content.childCount - 1; i >= 0; i--) { content.GetChild(i).gameObject.SetActive(false); Destroy(content.GetChild(i).gameObject); }
            var lg = content.GetComponent<LayoutGroup>(); if (lg != null) lg.enabled = false; var fit = content.GetComponent<ContentSizeFitter>(); if (fit != null) fit.enabled = false;
            return content;
        }
        private RectTransform AddCell(Transform content, string sceneName, ref float y)
        {
            var scene = Array.Find(cellPack.scenes, s => s.name == sceneName); if (scene == null) { Debug.LogWarning("[BBPC.Holiday] escena " + sceneName + " ausente"); return null; }
            var tree = RecoveredUiBuilder.Build(cellPack, scene, content, fe.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, sceneName, content);
            var cell = (RectTransform)tree.Root.transform; float h = cell.sizeDelta.y; cell.anchorMin = new Vector2(0, 1); cell.anchorMax = Vector2.one; cell.pivot = new Vector2(.5f, 1); cell.sizeDelta = new Vector2(0, h); cell.anchoredPosition = new Vector2(0, -y); y += h + 10f;
            return cell;
        }
        private static void FitList(Transform content, float y, float scroll)
        {
            var r = (RectTransform)content; r.anchorMin = new Vector2(0, 1); r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, 1); r.sizeDelta = new Vector2(0, Mathf.Max(0, y - 10f));
            float max = Mathf.Max(0, r.sizeDelta.y - ((RectTransform)r.parent).rect.height); r.anchoredPosition = new Vector2(0, Mathf.Clamp(scroll, 0, max));
        }

        // ---- Check In (HolidayEventSignInScroller / HolidayEventSignInCell.InitUI 0x2948A2C)
        public class SignTask { public string tid, desc; public int target, finish, status; public RecoveredTaskReward[] rewards; }
        public class SignBlock { public SignTask[][] tasks; } public class SignData { public SignBlock signin; } public class SignEnv { public int status; public SignData data; }
        private readonly List<SignTask> signs = new List<SignTask>(); private readonly List<RouletteGoods> goods = new List<RouletteGoods>();
        private void BuildSignIn(bool jump)
        {
            var content = ClearList("SignInScrollView"); if (content == null) return; float y = 5, keep = ((RectTransform)content).anchoredPosition.y, h = 0;
            foreach (var task in signs)
            {
                var cell = AddCell(content, "HolidaySignInCell", ref y); if (cell == null) return; h = cell.sizeDelta.y; var t2 = task;
                Label(cell, "Title", task.desc);
                // status: 0 pendiente (ni boton ni marca), 1 reclamable, 2 reclamado (fondo obtainedSprite).
                if (task.status == 2) { var sp = RecoveredUiPacks.Find(cellPack, "qiandao-yilingqud"); if (sp != null) cell.GetComponent<Image>().sprite = sp; }
                cell.Find("Obtained").gameObject.SetActive(task.status == 2);
                var b = cell.Find("ObtainButton").GetComponent<Button>(); b.gameObject.SetActive(task.status == 1); b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => ClaimSign(t2));
                // NReward = 3 (static del original): DAY 4 trae 4 premios y la celda solo ensena los 3 primeros.
                for (int i = 0; i < 3; i++)
                {
                    var r = cell.Find("layout/HolidaySignInRewardCell" + (i + 1)); if (r == null) continue; bool has = task.rewards != null && i < task.rewards.Length; r.gameObject.SetActive(has);
                    if (has) { string n = BindDisplay(r, task.rewards[i]); Label(r, "Name", n); }
                }
            }
            // OnRefresh al abrir: primera celda con status 1; si no hay, la primera con status 0.
            int to = signs.FindIndex(t => t.status == 1); if (to < 0) to = signs.FindIndex(t => t.status == 0);
            FitList(content, y, jump ? Mathf.Max(0, to) * h : keep);
        }
        private void ClaimSign(SignTask t)
        {
            // ObtainReward(TaskModel) con mascara; error -> I18N loading_fail_retry.
            StartCoroutine(Post(1, t.tid, 0, t.rewards, true, () => { t.status = 2; st.signin = signs.Exists(x => x.status == 1) ? 1 : 0; BuildSignIn(true); }, "loading_fail_retry", "Loading failed, please retry", "SignInPage"));
        }

        // ---- Intercambio (HolidayEventExchangeScroller / HolidayEventExchangeCell.InitUI 0x294768C + RefreshPurchaseStatus 0x29477F8)
        private void BuildExchange()
        {
            var content = ClearList("ExchangeScrollView"); if (content == null) return; float y = 5, keep = ((RectTransform)content).anchoredPosition.y;
            var list = new List<RouletteGoods>(); foreach (var g in goods) if (g.purchased < g.limit) list.Add(g); foreach (var g in goods) if (g.purchased >= g.limit) list.Add(g); // OrderByDescending(Sign(limit-purchased)), estable
            foreach (var goodsItem in list)
            {
                var g = goodsItem; var cell = AddCell(content, "HolidayExchangeCell", ref y); if (cell == null) return; bool can = g.purchased < g.limit;
                string name = ""; if (g.reward != null) name = BindDisplay(cell.Find("RewardCell"), g.reward);
                if (g.reward != null && g.reward.type == 1) { Label(cell, "RewardCell/Diamond/Quantity", "x" + g.reward.quantity); name = ""; } // DiamondPresenter: format "x{0}", setSelfOnly
                Label(cell, "Name", name); Label(cell, "ExchangeButton/Cost", "x" + g.quantity); Label(cell, "ExchangeButton/RemainingAmount", g.purchased + "/" + g.limit);
                if (!can) { var sp = RecoveredUiPacks.Find(cellPack, "qiandao-yilingqud"); if (sp != null) cell.GetComponent<Image>().sprite = sp; }
                cell.Find("Obtained").gameObject.SetActive(!can);
                var b = cell.Find("ExchangeButton").GetComponent<Button>(); b.gameObject.SetActive(can); b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => Exchange(g));
            }
            FitList(content, y, keep);
        }
        // TaskCenterHelper.CheckEventActivePointAndObtainReward: saldo < coste -> CreateErrorDialog(token_not_enough_message ?? I18N not_enough_coins, tips, ok); fallo de red -> vs_internet_error.
        private void Exchange(RouletteGoods g)
        {
            if (busy) return;
            if (activePoint < g.quantity) { string m = S(model, "token_not_enough_message"); Error(string.IsNullOrEmpty(m) ? "not_enough_coins" : "", string.IsNullOrEmpty(m) ? "Not enough coins" : m); Debug.Log("[BBPC.Holiday] saldo insuficiente " + activePoint + " < " + g.quantity + " gid=" + g.gid); return; }
            StartCoroutine(Post(3, g.gid, g.quantity, new[] { g.reward }, false, () => { g.purchased++; BuildExchange(); }, "vs_internet_error", "Network error", "ExchangeShopPage"));
        }
        private void Error(string key, string fallback, Action retry = null, Action cancel = null)
        {
            var root = RecoveredErrorDialog.Show(fe, Parent, key, fallback, retry, retry != null ? "retry" : "ok", cancel); if (root == null) return;
            var cv = root.GetComponentInChildren<Canvas>(true); if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = 80; } // por encima del dialogo del evento (70)
        }
        private static void Label(Transform root, string path, string text) { var t = root.Find(path); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = text ?? ""; }

        // RewardDisplay (InitGameObject(false) + RefreshUI) de HolidayExchangeCell/HolidaySignInRewardCell: referencedSize 90x90. Devuelve GetHintText.
        private string BindDisplay(Transform r, RecoveredTaskReward w)
        {
            foreach (var n in new[] { "Diamond", "BFCover", "NameBoxComponent", "StarShield", "DecorCover", "StarBooster", "BFTicket" }) { var c = r.Find(n); if (c != null) c.gameObject.SetActive(false); }
            Func<string, Transform> on = n => { var c = r.Find(n); if (c != null) c.gameObject.SetActive(true); else Debug.LogWarning("[BBPC.Holiday] RewardDisplay sin vista " + n); return c; };
            switch ((RecoveredRewardType)w.type)
            {
                case RecoveredRewardType.Diamond: { var c = on("Diamond"); var sp = RecoveredRewardSprites.Diamond(w.quantity); if (c != null && sp != null) c.GetComponent<Image>().sprite = sp; return w.quantity.ToString(); }
                case RecoveredRewardType.StarShield: on("StarShield"); return RecoveredLocalization.Text("star_keeper", "Starkeeper") + ": x" + w.quantity;
                case RecoveredRewardType.StarBooster: on("StarBooster"); return RecoveredLocalization.Text("star_booster", "Star Booster") + ": x" + w.quantity;
                case RecoveredRewardType.BFDrawTicket: { var c = on("BFTicket"); var sp = RecoveredRewardSprites.Ticket(w.quantity, false); if (c != null && sp != null) c.GetComponent<Image>().sprite = sp; return w.quantity.ToString(); }
                case RecoveredRewardType.Role:
                    {
                        var c = on("BFCover"); if (c == null || w.role == null) return ""; var ri = c.Find("RarityIcon"); if (rarityData != null) RecoveredRarity.Apply(rarityData, c.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, w.role);
                        var up = c.Find("UpgradeIcon"); if (up != null) up.gameObject.SetActive(false);
                        Cover(c.Find("BFIcon"), w.role.icon); return w.role.title ?? "";
                    }
                case RecoveredRewardType.Decor:
                    {
                        var c = on("DecorCover"); if (c == null || w.decor == null) return ""; var loc = c.Find("IconImage"); if (loc != null && loc.TryGetComponent<Image>(out var li)) { li.sprite = RecoveredRewardSprites.DecorLocation(w.decor); li.enabled = li.sprite != null; }
                        Cover(c.Find("DecorIcon"), w.decor.icon); return w.decor.title ?? "";
                    }
                case RecoveredRewardType.Border:
                    {
                        var c = on("NameBoxComponent"); if (c == null || w.name_box == null) return ""; foreach (var n in new[] { "NameParent", "rankingText", "FriendOrEmoji", "GuildParent" }) { var q = c.Find(n); if (q != null) q.gameObject.SetActive(false); }
                        if (c.TryGetComponent<Image>(out var im)) c.gameObject.AddComponent<RecoveredCoverBinding>().BindSprite(covers, w.name_box.fore_box, im); else Debug.LogWarning("[BBPC.Holiday] NameBoxComponent sin Image");
                        return w.name_box.box_title ?? "";
                    }
                default: Debug.LogWarning("[BBPC.Holiday] premio tipo " + w.type + " sin vista"); return "";
            }
        }
        private void Cover(Transform icon, SongImage image)
        {
            if (icon == null || image == null || !icon.TryGetComponent<RawImage>(out var raw)) return; icon.gameObject.SetActive(true);
            var b = icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.fitBox = new Vector2(90, 90); b.Bind(covers, image, raw, null, true, true);
        }

        // POST battle/activity/reward. Cuerpo VSActivePointRewardAcquireModel (Ghidra 0x2A05F30): {client_id, season_id, activity_id, type, id, cost, active_type 9}.
        // Grabado del juego real: type 1 (LogReal606 id 349) y type 3 con un articulo de shop (LogF ids 142-148: {"rewards":[...],"cost":50}; tambien {"status":1,"err_code":36}). Sin grabar: type 1 de check-in y type 3 de exchange.
        // RecoveredNetPolicy.SendVerified: build normal envia; con driver NUNCA (salvo BBPC_HOLIDAY_REAL=1 en Development Build).
        private IEnumerator Post(int type, string id, int cost, RecoveredTaskReward[] expected, bool useMask, Action applied, string failKey, string failText, string page)
        {
            if (busy) yield break; busy = true;
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + seasonId + ",\"activity_id\":\"" + activityId + "\",\"type\":" + type + ",\"id\":\"" + id + "\",\"cost\":" + cost + ",\"active_type\":9}";
            if (sim != null || !RecoveredNetPolicy.SendVerified("BBPC_HOLIDAY_REAL"))
            {
                Debug.Log("[BBPC.Holiday] POST /beatmusic/battle/activity/reward (dry-run, NO enviado) body=" + body); busy = false;
                if (sim != null && type == 2) { drawn = simDraw; activePoint -= cost; RefreshPoint(); }
                else if (sim != null) { Deal(expected, cost); applied(); RefreshHints(); }
                yield break;
            }
            if (useMask) Mask(true);
            string resp = null; yield return fe.Services.PostActivityReward(body, r => resp = r);
            busy = false; if (dlg != null && useMask) Mask(false);
            RewardEnv env = null; try { env = resp == null ? null : SongCatalog.Read<RewardEnv>(resp); } catch (Exception e) { Debug.LogWarning("[BBPC.Holiday] reward respuesta: " + e.Message); }
            if (env == null || env.status != 1 || env.err_code != 0 || env.data == null) { Debug.LogWarning("[BBPC.Holiday] reward no aceptado err_code=" + (env != null ? env.err_code : -1) + " " + (env != null ? env.message : "")); if (dlg != null) Error(failKey, failText); yield break; }
            if (type == 2) { drawn = env.data; activePoint -= cost; if (dlg != null) RefreshPoint(); yield break; } // el premio se ensena al parar la ruleta
            Deal(env.data.rewards, cost);
            if (dlg == null) yield break; applied(); RefreshHints();
            var p = pages.Find(x => x.node == page); if (p != null) yield return Load(p, -1); // RefreshAll: el estado definitivo es el del servidor
        }
        public class RewardData { public RecoveredTaskReward[] rewards; public string pid; public int cost; } public class RewardEnv { public int status, err_code; public string message; public RewardData data; }
        // TaskCenterHelper.ObtainReward d__20: IncreaseActivePoint(-cost) + DealRewards (9 = copos) + ShowRewardModels (GetRewardDialog por premio; 9 no se ensena).
        private void Deal(RecoveredTaskReward[] rewards, int cost)
        {
            long add = 0; bool show = false; if (rewards != null) foreach (var r in rewards) if (r != null) { if (r.type == (int)RecoveredRewardType.EventActivePoint) add += r.quantity; else show = true; }
            activePoint += add - cost; if (dlg != null) RefreshPoint();
            if (show && fe.HomeDialogs != null) fe.HomeDialogs.ShowStandaloneRewards(rewards, sim != null);
            Debug.Log("[BBPC.Holiday] cobrado: copos +" + add + " -" + cost + " = " + activePoint + " otros premios=" + show);
        }

        // HolidayTaskScroller.GetCellView: HolidayTaskCell por tarea; patron igual al de PeriodicTaskCell (RenderPeriod).
        private void BuildTasks()
        {
            var content = ClearList("TaskScrollView"); if (content == null) return; float y = 5, keep = ((RectTransform)content).anchoredPosition.y;
            var tokenSprite = dlg.Find("Token") != null && dlg.Find("Token").TryGetComponent<Image>(out var tk) ? tk.sprite : null;
            foreach (var task in tasks)
            {
                var cell = AddCell(content, "HolidayTaskCell", ref y); if (cell == null) return;
                var bg = cell.Find("MainBgImage"); if (bg == null) continue;
                // HolidayTaskCell.bgSprites (typetree): [0]=tiaomu1 corto plazo, [1]=tiaowu2 largo plazo, [2]=tiaomu3 completada (TaskCellBase.RefreshUI 0x267F230). HolidayTaskItemViewModel.ParseFromModel
                // (b__0/b__1/b__2) pone isShortTerm=false en las tres listas: en el evento siempre es [1].
                { long sid = task.status == 2 ? -1803258880616120930L : 1079451647511378940L; string nm = task.status == 2 ? "tiaomu3_" : "tiaowu2_";
                  var bsp = RecoveredUiBuilder.Asset<Sprite>(cellPack, "Sprite:" + nm + sid); if (bsp != null) bg.GetComponent<Image>().sprite = bsp; }
                bg.Find("TaskNameText").GetComponent<Text>().text = task.desc ?? "";
                var ap = bg.Find("ActiveImage"); if (ap != null) { var img = ap.GetComponent<Image>(); if (img != null && tokenSprite != null) img.sprite = tokenSprite; ap.Find("ActivePointText").GetComponent<Text>().text = "x" + task.rewardQty; }
                var slider = bg.Find("ProgressSlider").GetComponent<Slider>(); slider.maxValue = Math.Max(1, task.target); slider.value = task.finish; slider.gameObject.SetActive(task.needProgress);
                bg.Find("ProgressSlider/ProgressText").GetComponent<Text>().text = task.finish + "/" + task.target;
                var timer = bg.Find("BottomRefreshTimeText"); if (timer != null) timer.gameObject.SetActive(!task.needProgress);
                bg.Find("CompleteImage").gameObject.SetActive(task.status == 2);
                var button = bg.Find("GetButton").GetComponent<Button>(); button.gameObject.SetActive(task.status == 1); button.interactable = true; button.transition = Selectable.Transition.None;
                var t2 = task; button.onClick.RemoveAllListeners(); button.onClick.AddListener(() => Claim(t2));
            }
            FitList(content, y, keep);
        }

        // HolidayTaskScroller.OnReceiveButtonClick -> VSActivityManager.ObtainReward -> RefreshAll. type 9 no abre GetRewardDialog.
        private void Claim(Task t)
        {
            if (t.status != 1) return;
            StartCoroutine(Post(1, t.tid, 0, t.rewards, true, () => { t.status = 2; st.task = tasks.Exists(x => x.status == 1) ? 1 : 0; var sorted = new List<Task>(); foreach (int s in new[] { 1, 0, 2 }) foreach (var x in tasks) if (x.status == s) sorted.Add(x); tasks.Clear(); tasks.AddRange(sorted); BuildTasks(); }, "loading_fail_retry", "Loading failed, please retry", "TaskPage"));
        }

        // ---- Ruleta: GET battle/activity/rewards {season_id,activity_id,type=1} (LogReal606 id 354). Celdas RouletteCell*_<pos> (probabilities[].pos). Solo diamante (1) y BF (2); tipos 3/4/8 sin vista portada.
        public class RouletteProb { public int pos, probability; public string pid, title, display_probability; public RecoveredTaskReward[] rewards; }
        public class RoulettePay { public int guess, ptype, quantity; }
        public class RouletteLottery { public string id; public int type; public string[] wins; public RoulettePay[] payments; public RouletteProb[] probabilities; }
        public class RouletteGoods { public string gid; public int ptype, quantity, pstatus, limit, purchased; public RecoveredTaskReward reward; }
        public class RouletteData { public RouletteLottery[] lotteries; public RouletteGoods[] shop, exchange; }
        public class RouletteEnv { public int status; public RouletteData data; }
        private RouletteProb[] probs; private Transform[] cells; private bool[] owned; private Transform halo, preview; private Text rewardName;
        private RecoveredUiData rarityData; private RecoveredCoverCache covers;
        private bool playing, winning; private float rewardTime = 0.6f /* Start: 0x3f19999a */, timing; private int haloIndex = -1, rewardIndex = -1; private GameObject drawingMask;

        private RouletteLottery lottery; private RouletteGoods common; private int drawCost = int.MaxValue; private bool allOwned; private Button drawButton; private Image drawImage; private Sprite commonButton;
        private RewardData drawn, simDraw; private readonly List<string> simWins = new List<string>();

        // HolidayEventLuckyWheelPage._RefreshDataForActivePanel_d__3 (0x29455CC): GET rewards type 1; si falla, CreateErrorDialog con retry / cancel (cancel cierra el dialogo del evento). Luego RoulettePresenter.RefreshData (0x2689930).
        private IEnumerator LoadRoulette(Func<bool> stale, bool firstIn = true)
        {
            string body = null; yield return Fetch(false, "1", v => body = v);
            if (stale()) yield break; RouletteEnv env = null; try { env = body == null ? null : SongCatalog.Read<RouletteEnv>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.Holiday] ruleta: " + e.Message); }
            if (env == null || env.data == null || env.data.lotteries == null || env.data.lotteries.Length == 0 || env.data.lotteries[0].probabilities == null) { LoadError(pages.Find(p => p.node == "RoulettePage")); yield break; }
            var page = dlg.Find("RoulettePage"); if (page == null) yield break; if (pages[current].node == "RoulettePage") page.SetActive(true); // activa antes de enlazar portadas
            lottery = env.data.lotteries[0]; common = env.data.shop != null && env.data.shop.Length > 0 ? env.data.shop[0] : null;
            playing = winning = false; timing = 0; drawingMask = dlg.Find("DrawingMaskImage"); if (drawingMask != null) drawingMask.SetActive(false);
            // probabilitiesModels ordenado por pos: indice de lista == indice de RouletteCell (rouletteCellArr) == SetHaloPos(index).
            var list = new List<RouletteProb>(lottery.probabilities); list.Sort((a, b) => a.pos.CompareTo(b.pos)); probs = list.ToArray();
            cells = new Transform[probs.Length]; owned = new bool[probs.Length]; var wins = new List<string>(simWins); if (lottery.wins != null) wins.AddRange(lottery.wins);
            for (int k = 0; k < probs.Length; k++)
            {
                owned[k] = wins.Contains(probs[k].pid); // LotteryModelV2.CheckWins (0x27D1708), type 2
                foreach (var t in page.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("RouletteCell") && t.name.EndsWith("_" + probs[k].pos)) { cells[k] = t; break; }
                if (cells[k] == null) continue; if (probs[k].rewards == null || probs[k].rewards.Length == 0) { cells[k].gameObject.SetActive(false); continue; }
                BindCell(k);
            }
            halo = null; foreach (var t in page.GetComponentsInChildren<Transform>(true)) if (t.name == "HaloImage") { halo = t; break; }
            foreach (var t in page.GetComponentsInChildren<Transform>(true)) if (t.name == "PreviewImage") { preview = t; break; }
            if (preview != null) { var rn = preview.Find("RewardNameText"); rewardName = rn != null ? rn.GetComponent<Text>() : null; }
            if (firstIn || haloIndex < 0) InitShowReward(); else StartCoroutine(SetHaloPos(haloIndex)); // RefreshData: SetHaloPos(firstIn ? -1 : haloIndex)
            allOwned = wins.Count >= probs.Length && NotOwnedCount() == 0; // CheckHasAll: wins.Count == probabilities.Count
            if (Debug.isDebugBuild && sim != null && Environment.GetEnvironmentVariable("BBPC_HOLIDAY_SIMFINISHED") == "1") allOwned = true; // SIM: ver el estado Finished sin ganar todo el pozo
            RefreshDrawButton(page.transform);
            { var ex = dlg.Find("ExplainButton"); if (ex != null && ex.TryGetComponent<Button>(out var eb)) { eb.onClick.RemoveAllListeners(); eb.onClick.AddListener(() => ShowPrizePool()); } }
            RefreshHints();
            Debug.Log("[BBPC.Holiday] ruleta " + lottery.id + ": " + probs.Length + " celdas, ganadas=" + (probs.Length - NotOwnedCount()) + " coste=" + drawCost + " puntos=" + activePoint + " todo=" + allOwned);
        }
        private void LoadError(Page p)
        {
            Mask(false); Error("loading_fail_retry", "Loading failed, please retry", () => { if (dlg != null && p != null && current >= 0 && pages[current] == p) { p.ready = false; StartCoroutine(Activate(p, ++pageToken)); } }, Close);
        }
        // RouletteCell.RefreshData (0x267ED34): fondo por tipo de premio (backgroundForType, igual en Halloween26 y Christmas26: pequenas 2/3/5/7 = shipindi, resto = suanshidi; las grandes conservan el suyo), GotMaskImage si esta
        // ganada (y sin icono de rareza) y clic = ShowRewardByModel (0x2689F8C): SE_Tap + halo y vista previa en esa celda.
        private void BindCell(int k)
        {
            var c = cells[k]; c.gameObject.SetActive(true); var rw = probs[k].rewards[0]; BindReward(c, rw);
            if (c.name.Contains("Small")) { var sp = RecoveredUiPacks.Find(cellPack, rw.type == 2 || rw.type == 3 || rw.type == 5 || rw.type == 7 ? "shipindi" : "suanshidi"); if (sp != null && c.TryGetComponent<Image>(out var im)) im.sprite = sp; }
            var got = c.Find("GotMaskImage"); if (got != null) got.gameObject.SetActive(owned[k]);
            var ri = c.Find("BFCover/RarityIcon"); if (ri != null && ri.TryGetComponent<Image>(out var rimg)) rimg.enabled = !owned[k];
            if (c.TryGetComponent<Button>(out var b)) { int index = k; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { if (playing) return; RecoveredSoundManager.PlayOneShot("SE_Tap"); haloIndex = index; StartCoroutine(SetHaloPos(index)); }); }
        }

        // S8HolidayDrawButton / LotteryDrawButtonBase (Ghidra RoulettePresenter.RefreshData 0x2689930: estado segun BattleActiveRewardsModel.GetStateOfIndex -> LotteryModelV2.CheckHasAll):
        //   DrawPointText = "x"+costo (GetCost 0x293D0F8 = payments con ptype 4; con todo ganado = shop[0].quantity, vacio si se agoto). Drawable: ClearState = sprite comun y ExtraGoodsCell OCULTO.
        //   Finished (tiene todo): sprite extra + RefreshExtraGoodsCell (0x293DC60) con shop[0] = CommonGoodsModel (get_CommonGoodsModel = primera de VSActivityManager).
        //   ExtraGoodsCell.RefreshUI (0x267D348): CostPointText = quantity, TimesText = purchased"/"limit, BuyButton+TimesText visibles si purchased<limit y pstatus!=0, LimitImage el inverso; premio por RewardDisplay.
        //   SetMinCharge (0x293D070): el coste mostrado pasa a VSActivityModel.lottery_cost (puntos rojos).
        //   setEffectOn/Off = S8HolidayEventDialog.SetGrayOn/Off (RefreshGray).
        private void RefreshDrawButton(Transform page)
        {
            Transform dp = null, cell = null;
            foreach (var t in page.GetComponentsInChildren<Transform>(true)) { if (t.name == "DrawPointText" && dp == null) dp = t; else if (t.name == "ExtraGoodsCell" && cell == null) cell = t; }
            RoulettePay pay = lottery.payments == null ? null : Array.Find(lottery.payments, x => x != null && x.ptype == 4); var g = common;
            drawCost = !allOwned ? (pay != null ? pay.quantity : int.MaxValue) : g != null && g.purchased < g.limit ? g.quantity : int.MaxValue;
            if (dp != null && dp.TryGetComponent<Text>(out var dtx)) dtx.text = drawCost == int.MaxValue ? "" : "x" + drawCost;
            st.cost = drawCost; SetDrawable(true); RefreshGray();
            if (!allOwned || g == null || g.reward == null) { if (cell != null) cell.gameObject.SetActive(false); if (drawImage != null) drawImage.sprite = commonButton; return; }
            if (drawImage != null) { var sp = RecoveredUiPacks.Find(cellPack, "choujianganniu2") ?? RecoveredUiPacks.Find(cellPack, "anniu01"); if (sp != null) drawImage.sprite = sp; } // extraButton: Halloween26 / Christmas26
            if (drawButton != null) drawButton.interactable = g.purchased < g.limit;
            if (cell == null) return; cell.gameObject.SetActive(true);
            var cost = cell.Find("CostPointText"); if (cost != null && cost.TryGetComponent<Text>(out var ct)) ct.text = g.quantity.ToString();
            var times = cell.Find("TimesText"); if (times != null && times.TryGetComponent<Text>(out var tt)) tt.text = g.purchased + "/" + g.limit;
            bool can = g.purchased < g.limit && g.pstatus != 0;
            var buy = cell.Find("BuyButton"); if (buy != null) buy.gameObject.SetActive(can); if (times != null) times.gameObject.SetActive(can);
            var lim = cell.Find("LimitImage"); if (lim != null) lim.gameObject.SetActive(!can);
            var di = cell.Find("DiamondImage"); if (di != null) di.gameObject.SetActive(g.reward.type == 1);
            if (g.reward.type == 1 && di != null) { var dt = di.Find("DiamondText"); if (dt != null && dt.TryGetComponent<Text>(out var dx)) dx.text = g.reward.quantity.ToString(); }
            else BindReward(cell, g.reward);
            if (buy != null && buy.TryGetComponent<Button>(out var bb)) { bb.onClick.RemoveAllListeners(); bb.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); BuyCommon(); }); }
            Debug.Log("[BBPC.Holiday] ExtraGoodsCell: gid=" + g.gid + " cost=" + g.quantity + " " + g.purchased + "/" + g.limit);
        }
        // LotteryDrawButtonBase.SetState: Drawable = activo y en su sitio; Drawing = inactivo y offsetOnPressed (0,-25).
        private void SetDrawable(bool on) { if (drawButton == null) return; drawButton.enabled = on; ((RectTransform)drawButton.transform).anchoredPosition = on ? Vector2.zero : new Vector2(0, -25f); }
        // TaskCenterHelper.CheckEventActivePointAndObtainReward: true si hay saldo; si no, aviso token_not_enough_message (o not_enough_coins).
        private bool CanPay(int cost, string what)
        {
            if (activePoint >= cost) return true; string m = S(model, "token_not_enough_message"); Error(string.IsNullOrEmpty(m) ? "not_enough_coins" : "", string.IsNullOrEmpty(m) ? "Not enough coins" : m);
            Debug.Log("[BBPC.Holiday] saldo insuficiente " + activePoint + " < " + cost + " " + what); return false;
        }
        private void BuyCommon()
        {
            var g = common; if (busy || g == null || g.purchased >= g.limit || !CanPay(g.quantity, "gid=" + g.gid)) return;
            StartCoroutine(Buy(g));
        }
        private IEnumerator Buy(RouletteGoods g)
        {
            if (drawingMask != null) drawingMask.SetActive(true);
            yield return Post(3, g.gid, g.quantity, new[] { g.reward }, false, () => { g.purchased++; var pg = dlg.Find("RoulettePage"); if (pg != null) RefreshDrawButton(pg.transform); }, "vs_internet_error", "Network error", "RoulettePage");
            if (dlg != null && drawingMask != null) drawingMask.SetActive(false);
        }
        // HolidayRoulettePresenter.OnClickDrawFun (0x293D264). simPos: solo simulacion (driver `holidaydraw N`), celda que "responde" el servidor; -1 = la primera sin ganar.
        private void Draw(int simPos)
        {
            if (dlg == null || playing || busy || lottery == null || probs == null) return;
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            if (allOwned) { BuyCommon(); return; }
            if (drawCost == int.MaxValue || !CanPay(drawCost, "ruleta=" + lottery.id)) return;
            if (sim != null)
            {
                int i = simPos >= 0 ? Array.FindIndex(probs, p => p.pos == simPos) : Array.IndexOf(owned, false); if (i < 0) return;
                simDraw = new RewardData { rewards = probs[i].rewards, pid = probs[i].pid, cost = drawCost };
            }
            StartCoroutine(DrawFlow());
        }
        private IEnumerator DrawFlow()
        {
            if (drawingMask != null) drawingMask.SetActive(true);
            winning = false; timing = 0; playing = true; SetDrawable(false); drawn = null; // isOnClickPlaying antes del POST: el halo ya gira mientras responde
            yield return Post(2, lottery.id, drawCost, null, false, null, "vs_internet_error", "Network error", null);
            if (dlg == null) yield break;
            if (drawn == null) { playing = false; SetDrawable(true); if (drawingMask != null) drawingMask.SetActive(false); yield break; }
            RefreshHints(); // OnDrawStateChange -> RefreshAllHints
            rewardIndex = Mathf.Clamp(Array.FindIndex(probs, p => p.pid == drawn.pid), 0, probs.Length - 1); // GetRewardIndexByPid acotado como el original
            Debug.Log("[BBPC.Holiday] ruleta: premio pid=" + drawn.pid + " indice=" + rewardIndex + (sim != null ? " SIM" : ""));
            yield return DrawAni();
        }

        // S8HolidayEventDialog.SetGrayState (0x2942170) + SetGrayIgnoreEnable (0x29421BC): SetFinished pone GrayFactor 1 y ClearState/OnDisable lo quitan (setEffectOn/Off del S8HolidayDrawButton).
        // Rectangulos en uv del Canvas: centro = canvas/2 + anchoredPosition; mitad = rect * escala de "bg" / 2 (en Ignore el alto va sin escalar).
        private GameObject gray;
        private void RefreshGray()
        {
            if (!allOwned || current < 0 || pages[current].node != "RoulettePage") { if (gray != null) gray.SetActive(false); return; } // OnDisable del boton (0x2941D70) lo quita al salir de la pagina
            if (gray == null)
            {
                var cv = dlg.Find("Canvas"); var bw = dlg.Find("GrayEffectRect"); var ig = dlg.Find("GrayEffectIngoreRect"); var bg = dlg.Find("bg"); var page = dlg.Find("RoulettePage");
                var sh = Resources.Load<Shader>("Shaders/BBPCBlackWhiteRect"); if (cv == null || bw == null || ig == null || bg == null || page == null || sh == null) { Debug.LogWarning("[BBPC.Holiday] filtro gris: faltan objetos o shader"); return; }
                Canvas.ForceUpdateCanvases();
                Vector2 size = ((RectTransform)cv.transform).rect.size, sc = bg.transform.localScale, one = new Vector2(sc.x, 1f);
                var m = new Material(sh); m.SetFloat("_GrayFactor", 1f); GrayRect(m, "Gray", (RectTransform)bw.transform, size, sc); GrayRect(m, "Ignore", (RectTransform)ig.transform, size, one);
                gray = new GameObject("BBPC.BlackAndWhite", typeof(RectTransform), typeof(Canvas), typeof(Image)); gray.layer = cv.layer; gray.transform.SetParent(cv.transform, false);
                var r = (RectTransform)gray.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                var gc = gray.GetComponent<Canvas>(); gc.overrideSorting = true; gc.sortingOrder = 75; // encima del dialogo (70) y debajo de los avisos (80), que en el original usan otra camara
                var im = gray.GetComponent<Image>(); im.raycastTarget = false; im.material = m;
                Debug.Log("[BBPC.Holiday] filtro gris canvas=" + size + " x=" + m.GetFloat("_GrayXMin") + ".." + m.GetFloat("_GrayXMax") + " y=" + m.GetFloat("_GrayYMin") + ".." + m.GetFloat("_GrayYMax"));
            }
            gray.SetActive(true);
        }
        private static void GrayRect(Material m, string n, RectTransform t, Vector2 canvas, Vector2 scale)
        {
            Vector2 c = canvas * .5f + t.anchoredPosition, h = Vector2.Scale(t.rect.size, scale) * .5f;
            m.SetFloat("_" + n + "XMin", (c.x - h.x) / canvas.x); m.SetFloat("_" + n + "XMax", (c.x + h.x) / canvas.x); m.SetFloat("_" + n + "YMin", (c.y - h.y) / canvas.y); m.SetFloat("_" + n + "YMax", (c.y + h.y) / canvas.y);
        }

        // Rol animado del centro (ShowRewardByModel 0x268A054, tipo 2): la vista BFCover del RewardDisplay "Roulette" es null en el prefab y el rol lo pinta RoleDecorContainer -> RoleDisplayCamera -> RawImage RoleDisplay.
        // Camara, RenderTexture y MaxHeightReference se leen del pack; el objeto RoleDisplay de la camara lleva escala 1.14286, que agranda el rol respecto a la camara ortografica.
        private RecoveredSkinPreview centerRole; private int centerGen;
        private void HideCenterRole() { centerGen++; if (centerRole != null) centerRole.Hide(); }
        private void ShowCenterRole(RecoveredServerRole role)
        {
            HideCenterRole(); if (role == null || preview == null) return;
            if (centerRole == null && !BuildCenterRole()) return;
            StartCoroutine(CenterRole(centerGen, role));
        }
        private void ShowCenterDecor(RecoveredServerDecor decor)
        {
            HideCenterRole(); var part = RecoveredRoleDecors.ForDisplay(decor); if (part == null || preview == null) return;
            if (centerRole == null && !BuildCenterRole()) return;
            StartCoroutine(CenterDecor(centerGen, decor, part));
        }
        private IEnumerator CenterDecor(int my, RecoveredServerDecor decor, RecoveredRoleDecors.Part part)
        {
            bool ready = RecoveredDynamicRoles.IsRoleReady(part.md5); if (!ready) { centerRole.ShowDecor("holiday:display", null); if (playing) yield return new WaitForSeconds(0.25f); }
            Func<bool> gone = () => my != centerGen || dlg == null || centerRole == null; if (gone()) yield break;
            if (!ready) { string err = null; yield return RecoveredDynamicRoles.PrepareRole(part.id, decor.animation.url, part.md5, null, e => err = e, gone, "PREFAB:Decor"); if (gone()) yield break; if (err != null) { Debug.LogWarning("[BBPC.Holiday] decoracion del centro sin cargar " + part.id + ": " + err); yield break; } }
            bool ok = centerRole.ShowDecor("holiday:" + part.id, part); Debug.Log("[BBPC.Holiday] centro decoracion " + part.id + " lugar=" + part.location + " " + ok);
        }
        private bool BuildCenterRole()
        {
            var sc = Array.Find(cellPack.scenes, x => x.name.EndsWith("EventDialog")); var slot = preview.Find("RoleDisplay"); if (sc == null || slot == null) return false;
            var cam = Array.Find(sc.objects, o => o.name == "RoleDisplayCamera" && o.camera != null && o.camera.orthographicSize > 0f); if (cam == null) { Debug.LogWarning("[BBPC.Holiday] pack sin RoleDisplayCamera"); return false; }
            var par = Array.Find(sc.objects, o => o.transformId == cam.parent); var box = par == null ? null : Array.Find(sc.objects, o => o.name == "RoleDecorContainer" && o.parent == par.transformId); var max = box == null ? null : Array.Find(sc.objects, o => o.name == "MaxHeightReference" && o.parent == box.transformId);
            float scale = par != null ? par.scale[1] : 1f; var tt = cam.camera.targetTexture; var size = ((RectTransform)slot).rect.size;
            slot.gameObject.SetActive(true); if (slot.TryGetComponent<RawImage>(out var raw)) raw.enabled = false; // su RenderTexture se dibuja en el RawImage hijo
            var p = centerRole = RecoveredSkinPreview.Create(slot); p.Exact = p.Display = p.NoActions = true; p.DispSize = size; p.DispPos = Vector2.zero;
            p.DispRt = tt != null && tt.width > 0 ? new Vector2Int(tt.width, tt.height) : new Vector2Int(Mathf.RoundToInt(size.x), Mathf.RoundToInt(size.y));
            p.DispOrtho = cam.camera.orthographicSize / scale; p.DispCam = new Vector2(cam.position[0], cam.position[1]); p.DispMaxRef = max != null ? max.position[1] : 1f; p.DispClear = cam.camera.clearFlags;
            var bc = cam.camera.backgroundColor; if (bc != null && bc.Length == 4) p.DispBgColor = new Color(bc[0], bc[1], bc[2], bc[3]);
            Debug.Log("[BBPC.Holiday] RoleDisplay rt=" + p.DispRt + " ortho=" + p.DispOrtho + " max=" + p.DispMaxRef + " rect=" + size); return true;
        }
        private IEnumerator CenterRole(int my, RecoveredServerRole role)
        {
            // Con la ruleta girando el halo cambia cada 0,08 s: no se convierte un rol que ya no se va a ver (el original cancela la carga anterior en cada paso).
            if (playing && role.animation != null && !RecoveredDynamicRoles.IsRoleReady(role.animation.md5)) yield return new WaitForSeconds(0.25f);
            if (my != centerGen || dlg == null || centerRole == null || !centerRole.isActiveAndEnabled) yield break;
            var size = centerRole.DispSize; centerRole.LoadRole("holiday:" + role.rid, role.rid, role.animation, role.type == 2, size, Vector2.zero, RoleSpinner(), ok => { if (!ok) Debug.LogWarning("[BBPC.Holiday] rol del centro sin cargar " + role.rid); });
        }
        // RoleLoading (LoadingIndicator, sprite splash_progress de 0.66 unidades) en el origen de RoleDisplay = centro de la camara.
        private GameObject spinnerSource;
        private Transform RoleSpinner()
        {
            if (spinnerSource != null) return spinnerSource.transform; var sp = RecoveredUiPacks.Find(cellPack, "splash_progress"); if (sp == null) return null;
            spinnerSource = new GameObject("RoleLoading", typeof(RectTransform), typeof(Image)); spinnerSource.layer = preview.gameObject.layer; spinnerSource.transform.SetParent(centerRole.transform.parent, false); spinnerSource.SetActive(false);
            spinnerSource.GetComponent<Image>().sprite = sp; ((RectTransform)spinnerSource.transform).sizeDelta = Vector2.one * (sp.rect.width / sp.pixelsPerUnit) * centerRole.DispSize.y / (2f * centerRole.DispOrtho);
            return spinnerSource.transform;
        }

        // RewardDisplay (vistas por tipo): 1 DiamondText, 2/7/10 BFCover, 3 NameBoxComponent, 4 KeepStar, 8 StarBooster. Mismo patron para RouletteCell y PreviewImage. Devuelve el titulo.
        private string BindReward(Transform root, RecoveredTaskReward r)
        {
            foreach (var n in new[] { "DiamondText", "NameBoxComponent", "BFCover", "DecorCover", "KeepStar", "StarBooster", "GotMaskImage" }) { var c = root.Find(n); if (c != null) c.gameObject.SetActive(false); }
            if (root == preview) HideCenterRole();
            string title = "";
            if (r.type == 1) { var dt = root.Find("DiamondText"); if (dt != null) { dt.gameObject.SetActive(true); var tx = dt.GetComponent<Text>(); if (tx != null) tx.text = r.quantity.ToString(); } }
            else if (r.type == 2 && r.role != null)
            {
                title = r.role.title ?? ""; if (root == preview) { ShowCenterRole(r.role); return title; }
                var cv = root.Find("BFCover"); if (cv == null) return title; cv.gameObject.SetActive(true);
                var ri = cv.Find("RarityIcon"); if (rarityData != null) RecoveredRarity.Apply(rarityData, cv.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, r.role);
                var icon = cv.Find("BFIcon"); if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && r.role.icon != null) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, r.role.icon, raw); } // caja = rect authored del BFIcon
            }
            else if (r.type == 3 && r.name_box != null)
            {
                title = r.name_box.box_title ?? "";
                var nb = root.Find("NameBoxComponent"); if (nb == null) return title; nb.gameObject.SetActive(true);
                foreach (var pth in new[] { "NameParent/NameText", "rankingText", "FriendOrEmoji", "GuildParent", "NameParent/GuildParent" }) { var q = nb.Find(pth); if (q != null) q.gameObject.SetActive(false); }
                (nb.gameObject.GetComponent<RecoveredCoverBinding>() ?? nb.gameObject.AddComponent<RecoveredCoverBinding>()).BindSprite(covers, r.name_box.fore_box, nb.GetComponent<Image>());
            }
            else if (r.type == 5 && r.decor != null)
            {
                title = r.decor.title ?? ""; if (root == preview) { ShowCenterDecor(r.decor); return title; }
                var dc = root.Find("DecorCover"); if (dc == null) return title; dc.gameObject.SetActive(true);
                var loc = dc.Find("IconImage"); if (loc != null && loc.TryGetComponent<Image>(out var li)) { li.sprite = RecoveredRewardSprites.DecorLocation(r.decor); li.enabled = li.sprite != null; }
                var icon = dc.Find("DecorIcon"); if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && r.decor.icon != null) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, r.decor.icon, raw); }
            }
            else if (r.type == 7 && r.cover != null)
            {
                var cv = root.Find("BFCover"); if (cv == null) return title; cv.gameObject.SetActive(true); foreach (var n in new[] { "RarityIcon", "UpgradeIcon" }) { var q = cv.Find(n); if (q != null) q.gameObject.SetActive(false); }
                var icon = cv.Find("BFIcon"); if (icon != null && icon.TryGetComponent<RawImage>(out var raw)) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, r.cover, raw); }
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
            if (preview != null) foreach (var n in new[] { "DiamondText", "NameBoxComponent", "BFCover", "KeepStar", "StarBooster" }) { var c = preview.Find(n); if (c != null) c.gameObject.SetActive(false); }
            HideCenterRole();
            if (rewardName != null) rewardName.text = ""; CenterBg(true);
        }
        private void CenterBg(bool on) { var g = dlg != null ? dlg.Find("CenterBgImage") : null; if (g != null) g.SetActive(on); } // visible solo sin vista previa (InitShowReward / ShowRewardByModel 0x268A054)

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
        // SIM (Development): Draw con la celda elegida por el driver (`holidaydraw N`); en el original sale de la respuesta (pid -> GetRewardIndexByPid).
        // Driver `holidaycell N` (indice): mismo efecto que tocar la celda (ShowRewardByModel), solo vista previa y sin POST.
        public void SimCell(int index) { if (!Debug.isDebugBuild || playing || cells == null || index < 0 || index >= cells.Length) return; haloIndex = index; StartCoroutine(SetHaloPos(index)); }
        // Solo driver: vista previa de una decoracion real de christmaseve_2026 (exchange 6..8) en el centro de la ruleta; las ruletas grabadas no traen premios de tipo 5.
        public void SimDecor(int index)
        {
            if (!Debug.isDebugBuild || preview == null) return; int n = 0;
            foreach (var x in SongCatalog.Read<SimDecorEnv>(SimFile("xmas", "rewards")).data.exchange) if (x.reward != null && x.reward.type == 5 && n++ == index) { BindReward(preview, x.reward); return; }
        }
        private sealed class SimDecorEnv { public SimDecorData data; } private sealed class SimDecorData { public SimDecorItem[] exchange; } private sealed class SimDecorItem { public RecoveredTaskReward reward; }
        public void SimDraw(int pos) { if (Debug.isDebugBuild && sim != null) Draw(pos); }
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
            {   // ShowRewardByModel(probabilitiesModels[index]): PreviewImage con el premio bajo el halo; un rol sale animado (ShowCenterRole).
                CenterBg(false); string t = BindReward(preview, probs[index].rewards[0]); if (rewardName != null) rewardName.text = t;
            }
            if (winning && index == rewardIndex)
            {
                yield return new WaitForSeconds(0.3f); // 0x3fd3333340000000
                if (dlg == null) yield break; winning = false; playing = false; timing = 0;
                RecoveredSoundManager.PlayOneShot("SE_Up_Level"); SetDrawable(true);
                var got = drawn; drawn = null; if (sim != null && got != null) simWins.Add(got.pid);
                Debug.Log("[BBPC.Holiday] ruleta termina en pos=" + probs[index].pos);
                // refreshDataAction (GET rewards) y RewardHelper.ShowRewardModels(getModels); la mascara se quita al final.
                if (got != null) Deal(got.rewards, 0);
                yield return LoadRoulette(() => dlg == null || pages[current].node != "RoulettePage", false);
                if (dlg != null && drawingMask != null) drawingMask.SetActive(false);
            }
        }

        // ---- popup_window (VSPopupManager: SeasonDescription 0, WorldFaction 1, Holiday 2, WorldBoss 3, Trial* 4-5; solo Holiday portado). HolidayPopupRegistry.ShouldShow (0x2919D24):
        // VSActivityModel.ShouldDisplayIntroduce (ahora < activity.introduce_close_ts) && (activity_id != ultimo mostrado || >24 h desde la ultima vez). Se evalua al abrir el panel VS.
        // S8HolidayEventPopupDialog: CloseButton, FightBossButton (GotoBossFight -> BossFight), GetBFButton (GotoHolidayDialog -> dialogo del evento).
        // HolidayPopupRegistry: campos ESTATICOS en memoria (no persisten entre ejecuciones, como el original)
        private static string lastPopupId = ""; private static long lastPopupTs;
        public static IEnumerator PopupFlow(RecoveredFrontend frontend) { yield return PopupRoutine(frontend, null); while (popupTree != null && popupTree.Root != null && popupTree.Root.activeSelf) yield return null; }
        private static RecoveredUiTree popupTree;
        private static RemoteSongFile PopupPack(Dictionary<string, object> model, out string name) { var a = D(D(model, "popup_window"), "android"); name = S(D(model, "popup_window"), "name"); return a == null || name == null ? null : new RemoteSongFile { url = S(a, "url"), md5 = S(a, "md5") }; }
        public static IEnumerator PreloadPopup(RecoveredFrontend fe)
        {
            var s = fe.Services; if (s.Season == null || string.IsNullOrEmpty(s.Season.activity_id)) yield break; string name;
            var pack = PopupPack(RecoveredSeasonData.HolidayModel(s.DynamicConfiguration, s.Season.activity_id), out name); if (pack != null) yield return RecoveredUiPacks.Ensure(pack, new[] { name });
        }
        public static void OfferPopupSim(RecoveredFrontend frontend, string tag = "halloween") { if (Debug.isDebugBuild && frontend != null) frontend.StartCoroutine(PopupRoutine(frontend, tag)); }
        private static IEnumerator PopupRoutine(RecoveredFrontend fe, string tag)
        {
            bool sim = tag != null;
            Dictionary<string, object> model; string id; long now, introduceClose = 0;
            if (sim)
            {
                int season; ActivityState state; model = SimModel(tag, out id, out season, out state); now = 0; introduceClose = 1;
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
            Wire(tree, "GetBFButton", () => { dismiss(); if (sim) OpenSim(fe, tag); else Open(fe); });
            SetDynamicText(fe, tree, sc, id, "popup_title");
            Debug.Log("[BBPC.Holiday] popup mostrado " + name + " sim=" + sim);
        }
        private static void Wire(RecoveredUiTree t, string n, Action a) { var g = t.Find(n); if (g != null && g.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); } }

        public static void CloseCurrent() { if (Current != null) Current.Close(); }
        public void Close() { if (dlg != null && dlg.Root != null) { dlg.Root.SetActive(false); Destroy(dlg.Root); } dlg = null; if (Current == this) Current = null; Destroy(gameObject); }
    }
}
