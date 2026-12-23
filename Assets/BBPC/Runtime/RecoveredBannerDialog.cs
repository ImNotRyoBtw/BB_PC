using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // BannerDialog "Super paquete disponible" (lightdialog13 -> pack 4f1f393f, UiPackWorker) mostrado por BannerPopupRegistry (MainRoomPopupManager, OncePerStartUp, prioridad 2).
    // ShouldShowImpl 0x2911EF4: ahora-LatestShowPanelTs>=0; ahora-InstallTime>43199999 ms (12 h); UserInfoManager.GamePlayCount (PlayerPrefNormalInt "STARTER_PACK_REAL_COUNT") >10;
    //   banners.Any(CurrentVersionSupported (type<=3) && IsBannerPoolNew(id) && !IsOwned) (lambda 0x2913020).
    // Tarea b__2_0 0x2912630: GetModelAndIndex (FindAll type<=3, primer nuevo y no poseido, indice dentro de esa lista) -> DialogTool.CreateBannerDialog + UpdateBanner(model) (cover = model.background);
    //   titleLabel = I18N.TextWithArgs("notification_bundle", [I18N.Text("bundle_title")]); doneButton (GoButton) -> JumpToShopBannerArea(index)+Dismiss; cancelButton (Later) -> cerrar;
    //   SaveRecordedBannerPool(id) y SetLatestShowPanelTs(ahora).
    public static class RecoveredBannerDialog
    {
        public const string PackMd5 = "4f1f393fc94585f355c7e69809dddb66";
        private const string RecordedKey = "bbpc.hint.recorded_banner_pools", InstallKey = "APPRUN_INSTALL_TIME", PlayCountKey = "STARTER_PACK_REAL_COUNT";

        private static bool IsNew(string id) { return Array.IndexOf(PlayerPrefs.GetString(RecordedKey, "").Split(','), id) < 0; }
        private static void Record(string id) { if (!IsNew(id)) return; var cur = PlayerPrefs.GetString(RecordedKey, ""); PlayerPrefs.SetString(RecordedKey, cur.Length == 0 ? id : cur + "," + id); PlayerPrefs.Save(); }

        // AppRunHelper.get_InstallTime: pref "APPRUN_INSTALL_TIME" (ms) o -1 si no se marco (Init lo marca en el Splash).
        private static long InstallTimeMs() { return long.TryParse(PlayerPrefs.GetString(InstallKey, "-1"), out var v) ? v : 0; }

        // IsOwned: todos los personajes de role_goods_list poseidos (el contrato del port no trae decor/emoticon goods).
        private static bool Owned(RecoveredFrontend f, RecoveredBanner b)
        {
            if (b.role_goods_list == null || b.role_goods_list.Length == 0) return true;
            foreach (var g in b.role_goods_list)
                if (g?.role != null && !(g.owned || f.Services.OwnsRole(new RecoveredBfOperation(RecoveredProfileFlag.BF, g.role.rid)))) return false;
            return true;
        }

        public static Func<RecoveredUiTree> Pick(RecoveredFrontend f, RecoveredShopPayload store, RecoveredCoverCache covers, bool force)
        {
            if (store?.banners == null) return null;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            bool gates = now - InstallTimeMs() > 43199999 && PlayerPrefs.GetInt(PlayCountKey, 0) > 10;
            int idx = 0; RecoveredBanner pick = null; int pickIdx = 0;
            foreach (var b in store.banners) // FindAll(type<=3), indice dentro de la lista filtrada
            {
                if (b == null || b.type > 3) continue;
                if (pick == null && (force || IsNew(b.id)) && !Owned(f, b)) { pick = b; pickIdx = idx; }
                idx++;
            }
            Debug.Log("[BBPC.Banner] banners=" + store.banners.Length + " puertas(12h,partidas>10)=" + gates + " candidato=" + (pick != null ? pick.id : "ninguno") + " force=" + force);
            if (pick == null || !(force || gates)) return null;
            return () => Show(f, pick, pickIdx, covers);
        }

        public static RecoveredUiTree Show(RecoveredFrontend f, RecoveredBanner banner, int index, RecoveredCoverCache covers)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            var scene = pack != null ? Array.Find(pack.scenes, s => s.name == "BannerDialog") : null;
            if (scene == null) { Debug.LogWarning("[BBPC.Banner] BannerDialog: " + RecoveredUiPacks.LastError); return null; }
            var tree = RecoveredUiBuilder.Build(pack, scene, f.transform, f.PortraitCamera);
            var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
            RecoveredShopDialogs.Layer(root, 900);
            // titleLabel (TitleText) = TextWithArgs("notification_bundle", [Text("bundle_title")]); la plantilla es "_$$_ disponible".
            var title = RecoveredShopDialogs.Find(tree, "TitleText");
            if (title != null && title.TryGetComponent<Text>(out var tt))
                tt.text = RecoveredLocalization.Text("notification_bundle", "_$$_ available").Replace("_$$_", RecoveredLocalization.Text("bundle_title", "Super Bundle"));
            // UpdateBanner: ShowRawImage = model.background.
            var show = RecoveredShopDialogs.Find(tree, "ShowRawImage");
            if (show != null && show.TryGetComponent<RawImage>(out var raw) && banner.background != null)
            {
                show.gameObject.SetActive(true);
                var b = show.GetComponent<RecoveredCoverBinding>() ?? show.gameObject.AddComponent<RecoveredCoverBinding>();
                b.useAuthoredBox = true; b.fitBox = ((RectTransform)show).sizeDelta;
                b.Bind(covers, banner.background, raw, null, false, true);
            }
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "LaterButton"), close);
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "GoButton"), () =>
            {
                Debug.Log("[BBPC.Banner] JumpToShopBannerArea index=" + index + " id=" + banner.id);
                close(); f.Navigation.Select(MainPage.Shop); f.ShopScreen?.JumpToBannerArea(banner.id);
            });
            Record(banner.id); RecoveredHintTag.SetLong("lspt", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            Debug.Log("[BBPC.Banner] BannerDialog abierto id=" + banner.id + " titulo=" + banner.title);
            return tree;
        }
    }

    // AppRunHelper.Init 0x2663FE8 (SplashPresenter): TryMarkInstallTime (si get_InstallTime < 0 -> ahora en ms) y APPRUN_LAUNCH_COUNT + 1.
    public static class RecoveredAppRun
    {
        public static void Init()
        {
            if (!long.TryParse(PlayerPrefs.GetString("APPRUN_INSTALL_TIME", "-1"), out var t) || t < 0) PlayerPrefs.SetString("APPRUN_INSTALL_TIME", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString());
            long.TryParse(PlayerPrefs.GetString("APPRUN_LAUNCH_COUNT", "0"), out var n);
            PlayerPrefs.SetString("APPRUN_LAUNCH_COUNT", (n + 1).ToString()); PlayerPrefs.Save();
        }
    }

    // MainRoomPopupManager/PopupQueue.Show (0x29103A8): registries ordenados por Priority (Attract 0, Themed 1, Banner 2, VSLegacy 3, VSLegacyPremium 4, SBF 5, LoginTips 6);
    // cada tarea espera al cierre de su dialogo antes de la siguiente (WaitForDismiss), hasta popupInstanceSize (3) por pasada.
    // MainRoomPopupManager (.ctor 0x291EA04, CheckAndShow d__12) tiene DOS colas: esta (tienda, 3) y despues taskPopupQueue (2): FreeSong (0) y PeriodicTask (1). FreeSong iba por libre (HomeDialogs.AutoFreeSong) y se abria a la vez que las misiones.
    public static class RecoveredPopupQueue
    {
        private static RecoveredFrontend front; private static RecoveredShopPayload shop; private static RecoveredCoverCache shopCovers;
        private static readonly System.Collections.Generic.HashSet<string> shown = new System.Collections.Generic.HashSet<string>(); // PopupHelper.OncePerStartupRegistry (0x290F730): se marca al ejecutar la tarea (b__4_0 0x290F88C), no al evaluarla
        public static void Offer(RecoveredFrontend f, RecoveredShopPayload store, RecoveredCoverCache covers) { if (f == null || store == null) return; front = f; shop = store; shopCovers = covers; }

        // Los popups son de MainRoom/Home: nunca sobre una partida, su resultado, el 3v3 ni otra pagina.
        private static bool InHome(RecoveredFrontend f)
        {
            return f != null && f.Phase == FrontendPhase.MainRoom && f.Navigation != null && f.Navigation.Current == MainPage.Home && !Playing(f);
        }
        private static bool Playing(RecoveredFrontend f)
        {
            return RecoveredTeamVsPrepare.Current != null || RecoveredTeamVsMatch.Current != null || RecoveredTeamVsBattle.Current != null || RecoveredVsMatch.Current != null || RecoveredVsMatching.Current != null || (f.PlayRoom != null && f.PlayRoom.State != RecoveredPlayState.Closed);
        }

        // MainRoom ya no esta: en el original LoadingPresenter.Awake (0x2CCCE20) llama a DialogManager.DismissAllDialog y la cola muere con la escena (PopoverPresenter.Start 0x2AF62CC: GetCancellationTokenOnDestroy).
        private static bool Left(RecoveredFrontend f) { return f.Phase != FrontendPhase.MainRoom || Playing(f); }

        // PopoverPresenter.Start: una pasada cada vez que se entra en MainRoom. popupQueue (tienda, 3) y, si nadie salto a otra pantalla (Proceed), taskPopupQueue (cancion gratis y misiones). Salir a jugar cierra el aviso abierto y corta la pasada.
        public static System.Collections.IEnumerator Loop(RecoveredFrontend f)
        {
            while (f.Services == null || !f.Services.Finished) yield return null;
            float give = Time.unscaledTime + 60f; while ((shop == null || front != f) && Time.unscaledTime < give) yield return null;
            while (true)
            {
                while (!InHome(f)) yield return null;
                bool proceed = true; if (shop != null) yield return Run(f, shop, shopCovers, v => proceed = v);
                if (proceed) yield return TaskPass(f, false); else Debug.Log("[BBPC.Popup] pasada cortada");
                while (!Left(f)) yield return null;
            }
        }
        // BaseDialog.WaitForDismiss + PopupResult: false = se salio a jugar o el boton del aviso llevo a otra pagina (Terminate).
        private static System.Collections.IEnumerator WaitDismiss(RecoveredFrontend f, GameObject go, Action dismiss, Action<bool> proceed)
        {
            while (go != null && go.activeSelf)
            {
                if (Left(f)) { Debug.Log("[BBPC.Popup] fuera de MainRoom: se cierra " + go.name); dismiss(); proceed(false); yield break; }
                yield return null;
            }
            yield return null; proceed(InHome(f));
        }
        private static System.Collections.IEnumerator TaskPass(RecoveredFrontend f, bool force)
        {
            bool testing = f.GetComponent<RecoveredTestDriver>() != null && !force; // las pruebas automaticas no reciben la cancion gratis
            // CheckPopups: ShouldShow de los dos antes de mostrar ninguno.
            SongMetadata free = null; if (!testing) yield return f.Services.FetchFreeStage(v => free = v);
            bool song = free != null && !testing && (f.HomeDialogs.FreeSongShouldShow() || force);
            RecoveredTaskPeriodList pd = null; yield return f.Services.FetchPeriodicTasks(v => pd = v);
            bool tasks = PeriodicShouldShow(f, pd, force);
            Debug.Log("[BBPC.Popup] cola de tareas FreeSong=" + song + " PeriodicTask=" + tasks);
            bool proceed = InHome(f);
            if (song && proceed) yield return ShowTask(f, "FreeSong", () => f.HomeDialogs.ShowFreeStage(), v => proceed = v);
            if (tasks && proceed) yield return ShowTask(f, "PeriodicTask", () => { PeriodicExpiration = pd != null ? pd.refresh_ts : 0; f.HomeDialogs.ShowDailyTasks(); }, v => proceed = v);
        }
        private static System.Collections.IEnumerator ShowTask(RecoveredFrontend f, string name, Action show, Action<bool> proceed)
        {
            while (f.HomeDialogs.IsOpen && !Left(f)) yield return null; // HomeDialogs solo tiene un dialogo a la vez: abrir otro cerraba el que estaba leyendo el jugador
            if (!InHome(f)) { proceed(false); yield break; }
            show(); var go = f.HomeDialogs.DialogRoot; Debug.Log("[BBPC.Popup] " + name + " abierto=" + (go != null));
            yield return WaitDismiss(f, go, () => { if (f.HomeDialogs.DialogRoot == go) f.HomeDialogs.Close(); }, proceed);
            Debug.Log("[BBPC.Popup] " + name + " cerrado");
        }
        // Solo driver: la cola de tareas real, con los dos popups forzados.
        public static void TestTasks(RecoveredFrontend f) { if (Debug.isDebugBuild && f != null) f.StartCoroutine(TaskPass(f, true)); }

        private static System.Collections.IEnumerator Run(RecoveredFrontend f, RecoveredShopPayload store, RecoveredCoverCache covers, Action<bool> proceed)
        {
            bool force = Debug.isDebugBuild && (Environment.GetEnvironmentVariable("BBPC_TEST_POPUPS") == "1" || Environment.GetEnvironmentVariable("BBPC_TEST_SBF") == "1");
            // CheckPopups evalua ShouldShow de todos los registries primero (prioridad ascendente).
            var tasks = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, Func<GameObject>>>();
            Action<string, Func<GameObject>> add = (key, show) => { if (show != null) tasks.Add(new System.Collections.Generic.KeyValuePair<string, Func<GameObject>>(key, show)); };
            Func<Func<RecoveredUiTree>, Func<GameObject>> root = pick => pick == null ? (Func<GameObject>)null : () => { var t = pick(); return t != null ? t.Root : null; };
            Func<string, bool> pending = key => !shown.Contains(key);
            bool onlyShop = Debug.isDebugBuild && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BBPC_TEST_SHOPPOP"));
            if (!onlyShop) add("attract", RecoveredAttractDialog.Pick(f, Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_TEST_ATTRACT") == "1")); // el unico registrado sin OncePerStartUp (.ctor 0x291EA04): lo frena su propio ShouldShow
            if (pending("themed")) add("themed", root(RecoveredShopPopups.Pick(f, store, covers, 2, force)));
            if (!onlyShop && pending("banner")) add("banner", root(RecoveredBannerDialog.Pick(f, store, covers, force)));
            if (pending("legacy")) add("legacy", root(RecoveredShopPopups.Pick(f, store, covers, 3, force)));
            if (pending("premium")) add("premium", root(RecoveredShopPopups.Pick(f, store, covers, 4, force)));
            if (!onlyShop && pending("sbf")) add("sbf", root(RecoveredSbfDialog.Pick(f, store, covers, force)));
            bool go = InHome(f);
            for (int i = 0; i < tasks.Count && i < 3 && go; i++)
            {
                shown.Add(tasks[i].Key); var dialog = tasks[i].Value(); if (dialog == null) continue;
                Debug.Log("[BBPC.Popup] tienda " + tasks[i].Key + " abierto");
                yield return WaitDismiss(f, dialog, () => { dialog.SetActive(false); UnityEngine.Object.Destroy(dialog); }, v => go = v);
            }
            proceed(go);
        }
        // Solo driver: ejecuta la tarea periodica ahora (evalua ShouldShow y registra el resultado; fuerza la apertura para la captura).
        public static void TestPeriodic(RecoveredFrontend f) { if (f != null) f.StartCoroutine(TestPeriodicRun(f)); }
        private static System.Collections.IEnumerator TestPeriodicRun(RecoveredFrontend f)
        {
            RecoveredTaskPeriodList pd = null; yield return f.Services.FetchPeriodicTasks(v => pd = v);
            bool natural = PeriodicShouldShow(f, pd, false); Debug.Log("[BBPC.Popup] test periodic natural=" + natural);
            if (pd == null) yield break;
            PeriodicExpiration = pd.refresh_ts; f.HomeDialogs.ShowDailyTasks();
        }
        // HintTagHelper.PeriodicSigninTaskExpirationTimestamp (estatico, 0 al arrancar).
        public static long PeriodicExpiration;
        // HasRedDot (PeriodicTaskManager): alguna tarea/recompensa lista (status 1) en SignIn, Daily o Weekly (mismo criterio que los puntos rojos del PeriodicTaskDialog).
        // PeriodicTaskRegistry.ShouldShow (0x29148E4): punto rojo, escena no EndRoom y hora del servidor > expiracion. Tarea (b__6_0): TryShowSignInDialog(data), Expiration = data.RefreshTs.
        private static bool PeriodicShouldShow(RecoveredFrontend f, RecoveredTaskPeriodList d, bool force)
        {
            if (d == null || f.Services == null) return false;
            Func<RecoveredTaskPeriodItem[], bool> ready = a => Array.Exists(a ?? new RecoveredTaskPeriodItem[0], t => t != null && t.status == 1);
            bool red = ready(d.signin != null ? d.signin.tasks : null) || (d.daily != null && (ready(d.daily.point) || ready(d.daily.reward))) || (d.weekly != null && (ready(d.weekly.point) || ready(d.weekly.reward)));
            long? now = f.Services.CurrentServerTimestamp; bool expired = now.HasValue && PeriodicExpiration < now.Value;
            Debug.Log("[BBPC.Popup] PeriodicTaskRegistry.ShouldShow redDot=" + red + " ahora>expiracion=" + expired + " (exp=" + PeriodicExpiration + ")" + (force ? " [force]" : ""));
            return (red && expired) || (force && Debug.isDebugBuild);
        }
    }
}
