using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // GamePadListDialog (DialogTool.ShowGamePadListDialog 0x2CF23CC; prefab del bundle gamepadappearancedialog_assets_all_b3103ef2..., UiPackWorker -> pack b3103ef2...).
    // Abridor: GamePadListButton.Start 0x2852AFC -> RequestAndShowGamePadList 0x2852CD8 -> GamePadAppearanceManager.GetInfoAsync + ShowListDialogAsync 0x284652C. El boton esta en
    // MainPanel/ShowBF/GamePadButton de la pagina de skins (RecoveredSkinsScreen).
    // GamePadBundleCell.Refresh 0x2851648 (icon NetImage + iconTarget RawImage, useButton, inUse, Go, VIP, descripcion, barra de progreso, "New"): estados segun GamePadBundleViewModel
    // (IsUnlocked = task==null || task.status==2; Current=task.finish; Total=task.target; ShowProgress). Seleccion = POST /beatmusic/gamepad/config {type:3,arr_id,ceff_id}.
    public static class RecoveredGamePadDialog
    {
        public const string PackMd5 = "b3103ef218012bf141797f32067fe6d9";
        private const float TopPad = 100f, CellH = 533.72f, Spacing = 20f; // TopPad = alto del paddingCell: AddCellToTop con SizeCalculator __c._Start_b__6_2 0x2851AD0 devuelve 100f (no el 114.163 del prefab PadCellTop); CellH = RectTransform de GamePadBundleCell; EnhancedScroller.spacing 20

        public static void Open(RecoveredFrontend f) { if (f != null) f.StartCoroutine(Run(f)); }

        private static IEnumerator Run(RecoveredFrontend f)
        {
            RecoveredGamePad.ListEnvelope env = null;
            yield return RecoveredGamePad.FetchList(f, e => env = e);
            if (env == null) { Debug.Log("[BBPC.GamePad] GamePadListDialog: gamepad/list no disponible (identidad/hora sin verificar o error de red)"); yield break; }
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            var dlgScene = pack != null ? Array.Find(pack.scenes, s => s.name == "GamePadListDialog") : null;
            var cellScene = pack != null ? Array.Find(pack.scenes, s => s.name == "GamePadBundleCell") : null;
            if (dlgScene == null || cellScene == null) { Debug.LogWarning("[BBPC.GamePad] pack del dialogo: " + RecoveredUiPacks.LastError); yield break; }
            var tree = RecoveredUiBuilder.Build(pack, dlgScene, f.transform, f.PortraitCamera);
            var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
            RecoveredShopDialogs.Layer(root, 900);
            var covers = f.GetComponent<RecoveredCoverCache>() ?? f.gameObject.AddComponent<RecoveredCoverCache>();
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "Close"), close);
            var content = RecoveredShopDialogs.Find(tree, "Content") as RectTransform;
            if (content == null) { Debug.LogWarning("[BBPC.GamePad] GamePadListDialog sin Content"); yield break; }
            var scroll = RecoveredShopDialogs.Find(tree, "Scroll View");
            var sr = scroll != null ? (scroll.GetComponent<ScrollRect>() ?? scroll.gameObject.AddComponent<ScrollRect>()) : null;
            var viewport = RecoveredShopDialogs.Find(tree, "Viewport") as RectTransform;
            if (sr != null) { sr.content = content; if (viewport != null) sr.viewport = viewport; sr.horizontal = false; sr.vertical = true; sr.movementType = ScrollRect.MovementType.Elastic; }
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(.5f, 1);

            var cells = new System.Collections.Generic.List<Action>();
            float y = TopPad;
            foreach (var b in env.data.bundles)
            {
                if (b == null) continue;
                var cell = RecoveredUiBuilder.Build(pack, cellScene, content, f.PortraitCamera);
                var rt = cell.Root.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(.5f, 1); rt.pivot = new Vector2(.5f, 1); rt.anchoredPosition = new Vector2(0, -y); rt.localScale = Vector3.one;
                // UiBuilder envuelve la escena en una raiz: el nodo real "GamePadBundleCell" conserva su ancla centrada y pos y=40.58 del prefab (EnhancedScroller le impone el rect de la celda).
                var inner = cell.Find("GamePadBundleCell");
                if (inner != null && inner != cell.Root)
                {
                    rt.sizeDelta = new Vector2(828f, CellH);
                    var irt = (RectTransform)inner.transform; irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one; irt.offsetMin = irt.offsetMax = Vector2.zero; irt.pivot = new Vector2(.5f, .5f);
                    rt.anchoredPosition = new Vector2(0, -y);
                }
                cell.Root.SetActive(true); y += CellH + Spacing;
                cells.Add(Bind(f, cell, b, covers, close, () => { foreach (var r in cells) r(); }));
            }
            content.sizeDelta = new Vector2(0, y);
            foreach (var r in cells) r();
            Canvas.ForceUpdateCanvases(); yield return null; yield return null;
            content.anchoredPosition = Vector2.zero; if (sr != null) { sr.StopMovement(); sr.verticalNormalizedPosition = 1f; }
            Debug.Log("[BBPC.GamePad] GamePadListDialog abierto: " + env.data.bundles.Length + " bundles, en uso arrow=" + RecoveredGamePad.CurrentArrowId + " click_effect=" + RecoveredGamePad.CurrentClickEffectId);
        }

        // GamePadBundleViewModel.get_Description 0x2949... (default/vip: textos propios; resto: task.desc localizado).
        public static string Description(RecoveredGamePad.BundleModel b)
        {
            string d = b.task != null ? b.task.desc : null;
            if (b.task != null && b.task.tid == "default") d = RecoveredLocalization.Text("gamepad_desc_default", d ?? "");
            else if (b.type == 2) d = RecoveredLocalization.Text("gamepad_desc_vip", d ?? "");
            else if (!string.IsNullOrEmpty(d)) d = RecoveredLocalization.Text(d, d);
            return d ?? "";
        }

        private static Transform N(RecoveredUiTree t, string name) { return RecoveredShopDialogs.Find(t, name); }
        private static void Active(Transform t, bool on) { if (t != null) t.gameObject.SetActive(on); }

        // Devuelve el refresco de estado de la celda (usado, desbloqueado...).
        private static Action Bind(RecoveredFrontend f, RecoveredUiTree cell, RecoveredGamePad.BundleModel b, RecoveredCoverCache covers, Action close, Action refreshAll)
        {
            var icon = N(cell, "Icon");
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && b.preview != null)
            {
                var bind = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>();
                bind.useAuthoredBox = true; bind.fitBox = ((RectTransform)icon).sizeDelta; bind.Bind(covers, b.preview.ToImage(), raw, null, false, true);
            }
            var reward = RecoveredGamePad.ValidReward(b);
            var use = N(cell, "Use"); var inUse = N(cell, "InUse"); var go = N(cell, "Go"); var vip = N(cell, "VIP");
            var newMark = N(cell, "New"); Active(newMark, b.task != null && RecoveredGamePadUnlocked.IsNew(b.task.tid)); // New = vm.HasRedDot (HintTagHelper.IsGamePadBundleNew)
            SetText(use, "Text (Legacy)", RecoveredLocalization.Text("use", "Usar")); SetText(go, "Text (Legacy)", RecoveredLocalization.Text("go", "Ir"));
            if (inUse != null && inUse.TryGetComponent<Text>(out var iut)) iut.text = RecoveredLocalization.Text("in_use", "En uso");
            // Descripcion y progreso (ShowProgress = need_progress; Current/Total = finish/target).
            var desc = N(cell, "Description");
            if (desc != null && desc.TryGetComponent<Text>(out var dt)) dt.text = Description(b);
            var barParent = N(cell, "BarParent"); var bar = N(cell, "Bar");
            bool progress = b.task != null && b.task.need_progress && b.task.target > 0;
            Active(barParent, progress);
            if (progress && bar != null)
            {
                if (bar.TryGetComponent<Image>(out var bi)) { bi.type = Image.Type.Filled; bi.fillMethod = Image.FillMethod.Horizontal; bi.fillAmount = Mathf.Clamp01((float)b.task.finish / b.task.target); }
                foreach (var tx in bar.GetComponentsInChildren<Text>(true)) tx.text = Math.Min(b.task.finish, b.task.target) + "/" + b.task.target;
            }
            var obtained = N(cell, "ObtainedParent"); bool unlocked = RecoveredGamePad.IsUnlocked(b);
            Active(obtained, unlocked && b.type != 2);
            RecoveredShopDialogs.Wire(use, () => f.StartCoroutine(Select(f, reward, b.task != null ? b.task.tid : null, refreshAll)));
            RecoveredShopDialogs.Wire(go, () =>
            {
                Debug.Log("[BBPC.GamePad] Go open_url=" + b.open_url);
                if (!string.IsNullOrEmpty(b.open_url) && b.open_url.StartsWith("local://shop")) { close(); f.Navigation.Select(MainPage.Shop); }
            });
            RecoveredShopDialogs.Wire(vip, () => Debug.Log("[BBPC.GamePad] VIP (compra de VIP no portada)"));
            return () =>
            {
                bool used = reward != null && reward.arrow.arr_id == RecoveredGamePad.CurrentArrowId && reward.click_effect.ceff_id == RecoveredGamePad.CurrentClickEffectId;
                Active(inUse, b.type != 2 && unlocked && used);
                Active(use, b.type != 2 && unlocked && !used && reward != null);
                Active(go, b.type != 2 && !unlocked && !string.IsNullOrEmpty(b.open_url));
                Active(vip, b.type == 2);
            };
        }

        private static void SetText(Transform parent, string child, string text)
        {
            var t = parent != null ? parent.Find(child) : null; if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = text;
        }

        // GamePadApperanceInfos.PostUpdateSelected: POST y, si el servidor acepta, recarga la seleccion (UserModel.Arrow/ClickEffect -> LoadConfig).
        private static IEnumerator Select(RecoveredFrontend f, RecoveredGamePad.RewardModel r, string tidOf, Action refreshAll)
        {
            if (r == null) yield break;
            bool ok = false;
            yield return f.Services.PostGamePadConfig(r.arrow.arr_id, r.click_effect.ceff_id, v => ok = v);
            if (!ok) { Debug.Log("[BBPC.GamePad] seleccion rechazada o sin identidad"); yield break; }
            if (RecoveredNetPolicy.SendVerified("BBPC_GAMEPAD_REAL")) yield return RecoveredGamePad.LoadSelected(f);
            else yield return RecoveredGamePad.LoadLocal(r.arrow.arr_id, r.arrow.animation != null ? r.arrow.animation.ToRemote() : null, r.click_effect.ceff_id, r.click_effect.animation != null ? r.click_effect.animation.ToRemote() : null);
            RecoveredGamePadUnlocked.ClearRedDot(tidOf); // GamePadBundleViewModel.ClearRedDot tras PostUpdateSelected correcto
            refreshAll();
        }
    }
}
