using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // ThemedLotteryPopupRegistry (Priority 1, ShouldShowImpl 0x2916E08), VSLegacyPopupRegistry (3) y VSLegacyPremiumPopupRegistry (4), MainRoomPopupManager.
    // ShouldShow: ahora-LatestShowPanelTs>24 h (86399999), ahora-InstallTime>12 h (43199999) y alguna LotteryModelV2 con PopType==2/3/4 (campo pop_type del servidor).
    // Tarea (<CreateTaskFactory>b__3_0): GetModelAndIndex (primera con ese PopType) -> DialogTool.Create*PopupDialog (prefab lightdialog32, UiPackWorker -> UiPacks/90699001...) + Refresh(model)
    //   (ThemedLotteryExteriorDisplay / VSLegacyPanel / VSLegacyPremiumPanel: cuenta atras, cover_res_pack, probabilidades, estante) -> SetLatestShowPanelTs(ahora) -> WaitForDismiss.
    //   doneButton -> NewNavigationBarController.JumpToShop{ThemedLottery,VSLegacy,VSLegacyPremium}AreaAndOpen(index, model) + Dismiss (aqui: pestana Tienda + dialogo de la loteria); cancelButton -> Dismiss.
    // NO portado: salto de scroll al panel (se abre directo el dialogo), animacion de entrada del dialogo, ShowRawImage/Lighting animados (solo sprites estaticos del prefab), 3D del estante premium.
    public static class RecoveredShopPopups
    {
        private const string Md5 = "90699001a1379f96ab0ec50c5b977bbd", InstallKey = "APPRUN_INSTALL_TIME";

        private static long Now() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        private static long Pref(string key, long def) { return long.TryParse(PlayerPrefs.GetString(key, def.ToString()), out var v) ? v : def; }

        public static Func<RecoveredUiTree> Pick(RecoveredFrontend f, RecoveredShopPayload store, RecoveredCoverCache covers, int popType, bool force)
        {
            if (store == null || f.ShopScreen == null) return null;
            // Solo pruebas (Development Build): BBPC_TEST_SHOPPOP=<2|3|4> fuerza ese popup e ignora los demas.
            string tp = Debug.isDebugBuild ? Environment.GetEnvironmentVariable("BBPC_TEST_SHOPPOP") : null;
            if (!string.IsNullOrEmpty(tp)) { if (tp != popType.ToString()) return null; force = true; }
            long now = Now();
            bool gates = now - RecoveredHintTag.GetLong("lspt") > 86399999 && now - Pref(InstallKey, 0) > 43199999;
            RecoveredRaffleZone zone = null;
            foreach (var arr in new[] { store.themed_lottery_zone, store.vs_legacy_zone, store.vs_legacy_premium_zone, store.lottery_zone_v2 })
                if (arr != null) foreach (var z in arr) if (zone == null && z != null && z.pop_type == popType) zone = z;
            Debug.Log("[BBPC.Popup] ShopPopup pop_type=" + popType + " gates=" + gates + " zona=" + (zone != null ? zone.id : "ninguna") + (force ? " [force]" : ""));
            if (zone == null || !(gates || force)) return null;
            var chosen = zone;
            return () => Show(f, chosen, popType);
        }

        public static RecoveredUiTree Show(RecoveredFrontend f, RecoveredRaffleZone zone, int popType)
        {
            string sceneName = popType == 2 ? "ThemedLotteryPopupDialog" : popType == 3 ? "VSLegacyLotteryPopupDialog" : "VSLegacyPremiumLotteryPopupDialog";
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Md5 });
            var scene = pack != null ? Array.Find(pack.scenes, s => s.name == sceneName) : null;
            if (scene == null) { Debug.LogWarning("[BBPC.Popup] " + sceneName + ": " + RecoveredUiPacks.LastError); return null; }
            var tree = RecoveredUiBuilder.Build(pack, scene, f.transform, f.PortraitCamera);
            var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
            RecoveredShopDialogs.Layer(root, 900);
            var rt = root.transform;
            var load = Deep(rt, "LoadingIndicator"); if (load != null) load.gameObject.SetActive(false);
            var remain = Deep(rt, "RemainingTime");
            if (remain != null && remain.TryGetComponent<Text>(out var tx)) tx.text = RecoveredLegacyDialog.RemainingText(zone.expiration);
            try
            {
                if (popType == 2) BindThemed(f, tree, zone);
                else BindLegacy(f, rt, zone, popType == 4, remain);
            }
            catch (Exception e) { Debug.LogException(e); }
            // UIAbove (canvas anidado, sortingOrder 5 en el original) debe quedar sobre el cover/estante, que se construyen despues con sus propios ordenes.
            int top = 900; foreach (var cv in root.GetComponentsInChildren<Canvas>(true)) if (cv.overrideSorting && cv.sortingOrder > top) top = cv.sortingOrder;
            foreach (var sg in root.GetComponentsInChildren<UnityEngine.Rendering.SortingGroup>(true)) top = Mathf.Max(top, sg.sortingOrder);
            foreach (var rd in root.GetComponentsInChildren<Renderer>(true)) if (rd.GetComponentInParent<UnityEngine.Rendering.SortingGroup>(true) == null) top = Mathf.Max(top, rd.sortingOrder);
            var above = Deep(rt, "UIAbove"); if (above != null && above.TryGetComponent<Canvas>(out var acv)) acv.sortingOrder = top + 1;
            // MaskImage (estirado, color 0,0,0,0.6): si la raiz no tiene tamano aun, cubrir la pantalla.
            Canvas.ForceUpdateCanvases();
            var maskT = Deep(rt, "MaskImage") as RectTransform;
            if (maskT != null && maskT.rect.width < 1f) { maskT.anchorMin = maskT.anchorMax = new Vector2(0.5f, 0.5f); maskT.sizeDelta = new Vector2(4000f, 8000f); Debug.Log("[BBPC.Popup] MaskImage sin tamano: cubierta fija"); }
            if (maskT != null && maskT.TryGetComponent<Graphic>(out var mg)) { mg.SetAllDirty(); }
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            string goName = popType == 2 ? "GoButton" : "Button";
            Transform go = Deep(rt, goName); if (go == null) go = Deep(rt, "Button");
            RecoveredShopDialogs.Wire(go, () => { Debug.Log("[BBPC.Popup] " + sceneName + " go zona=" + zone.id); close(); f.Navigation.Select(MainPage.Shop); f.ShopScreen?.OpenPopupTarget(zone, popType); });
            RecoveredShopDialogs.Wire(Deep(rt, "LaterButton"), close);
            if (!(Debug.isDebugBuild && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BBPC_TEST_SHOPPOP")))) RecoveredHintTag.SetLong("lspt", Now()); // SetLatestShowPanelTs; la prueba forzada no escribe
            if (Debug.isDebugBuild)
                foreach (var n in new[] { "MaskImage", "GoButton", "LaterButton", "UIAbove", "ShowRawImage" })
                {
                    var d = Deep(rt, n); if (d == null) continue; var im = d.GetComponent<Image>(); var cvs = d.GetComponentInParent<Canvas>(); var rr = (RectTransform)d; var wc = new Vector3[4]; rr.GetWorldCorners(wc);
                    Debug.Log("[BBPC.Popup] diag " + n + " activo=" + d.gameObject.activeInHierarchy + " img=" + (im != null ? im.enabled + "/" + (im.sprite != null ? im.sprite.name : "null") + "/" + im.color : "-") + " canvas=" + (cvs != null ? cvs.renderMode + "/" + cvs.sortingOrder + "/" + cvs.enabled : "-") + " esq0=" + wc[0] + " esq2=" + wc[2]);
                }
            Debug.Log("[BBPC.Popup] " + sceneName + " abierto zona=" + zone.id);
            return tree;
        }

        private static Transform Deep(Transform root, string name) { foreach (var c in root.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c; return null; }

        // ThemedLotteryExteriorDisplay: NetPrefab con el cover_res_pack (igual que ThemedLotteryPanel de la tienda).
        private static void BindThemed(RecoveredFrontend f, RecoveredUiTree t, RecoveredRaffleZone zone)
        {
            var slot = Deep(t.Root.transform, "Prefab Parent"); if (slot == null || zone.cover_res_pack == null) return;
            var pack = RecoveredUiPacks.Load(zone.cover_res_pack);
            if (pack == null || pack.scenes == null || pack.scenes.Length == 0) { Debug.LogWarning("[BBPC.Popup] " + RecoveredUiPacks.LastError); return; }
            var sub = RecoveredUiBuilder.Build(pack, pack.scenes[0], slot, f.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(sub, pack.scenes[0].name, slot);
            foreach (var pair in sub.Objects) if (pair.Value.TryGetComponent<Graphic>(out var g)) g.raycastTarget = false;
            // Los personajes del cover son SpriteRenderer (SortingGroup 1-2 en el prefab, bajo UIAbove = 5): suben con el dialogo; con su orden de prefab quedaban detras del fondo.
            foreach (var sg in sub.Root.GetComponentsInChildren<UnityEngine.Rendering.SortingGroup>(true)) if (sg.transform.parent.GetComponentInParent<UnityEngine.Rendering.SortingGroup>(true) == null) sg.sortingOrder += 900;
            foreach (var rd in sub.Root.GetComponentsInChildren<Renderer>(true)) if (rd.GetComponentInParent<UnityEngine.Rendering.SortingGroup>(true) == null) rd.sortingOrder += 900;
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(zone.cover_res_pack.md5));
            if (anim != null && anim.animators != null)
                foreach (var a in anim.animators)
                {
                    GameObject ago; if (!sub.Objects.TryGetValue(a.owner, out ago)) continue;
                    var cp = RecoveredUiClipPlayer.Attach(ago, anim, a, pack);
                    if (cp.HasState("idle") && ago.GetComponentInChildren<SpriteRenderer>(true) != null) { cp.restartWhenDone = true; cp.startState = "idle"; cp.PlayState("idle"); }
                }
        }

        // VSLegacyPanel / VSLegacyPremiumPanel.Refresh (mismo cuerpo que RecoveredShopScreen.BindLegacyPanel).
        private static void BindLegacy(RecoveredFrontend f, Transform rt, RecoveredRaffleZone zone, bool premium, Transform remain)
        {
            var dlg = f.ShopScreen.LegacyDlg; if (dlg == null) return;
            RecoveredLegacyDialog.ApplyProbability(Deep(rt, "ProbabilityParent"), zone);
            if (premium && remain != null && zone.rotate != null && zone.rotate.expiration.HasValue && remain.TryGetComponent<Text>(out var prt))
            {
                string left = RecoveredTimeText.RemainingString(zone.rotate.expiration.Value - Now());
                prt.text = RecoveredLocalization.Text("shop_next_period", "Next: _$$_").Replace("_$$_", "<color=#FF771C>" + left + "</color>");
            }
            if (!premium) { dlg.AddExhibition(Deep(rt, "PrefabParent"), zone, f, null); return; }
            var shelf = Deep(rt, "RoleShelf"); if (shelf != null) dlg.FillShelf(shelf, zone);
        }
    }
}
