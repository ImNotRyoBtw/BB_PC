using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Aviso de skin de notas desbloqueada. Original:
    //  - WS 0x3AB (939) ServerAppHintModel {has_pending_signin_reward?, has_pending_periodic_task_reward?, gamepad_bundle_tid}. GamePadAppearanceManager.SubscribeHintEvent
    //    b__13_0 (0x2847504): tid no vacio -> infos.EnqueueTIDUnlocked(tid) + HintTagHelper.newGamePadBundleTids.AddIfNotContains(tid) (HintTagModel "gp_b_tids").
    //    (PeriodicTaskManager 0x3ab usa las otras dos claves: ver RecoveredWebSocket.ServerAppHint.)
    //  - EnqueueTIDUnlocked 0x284767C: tid2vm.TryGetValue(tid) (lista gamepad/list ya cargada); si UserProfileManager.MatchUserTs (ProfileModel.user_ts % 2 == 1) -> pendingUnlocks.Enqueue(vm);
    //    vm.AddRedDot(). UpdateRedDot 0x28477C4: manager.hasRedDot = HintTagHelper.AnyGamePadBundleNew() (gp_b_tids no vacia); GamePadListButton.redDot lo sigue (Start_b__2_1 0x2852E28).
    //  - TryShowPopup 0x28467D0 (loop TryPopGamePadBundle 0x2849950 -> ShowBundleUnlocked 0x28468C4 -> DialogTool.ShowGamePadUnlockedPopupHintDialog + WaitForDismiss). Llamado desde
    //    ShopPanel.PurchaseBanner (__c b__69_3 0x28F4C34), PopoverPresenter.ShowPopupsImpl, MainViewController y HomePageTopView (lambdas).
    //  - Dialogo (bundle gamepadappearancedialog_..., scene GamePadUnlockedPopupHintDialog): Refresh(vm): Icon = vm.Cover, TaskInfo = vm.Description. Go (b__4_0 0x2851CD8): Tracker
    //    v2_character_arrow_window go + BusEvent 0x69 JumpToRoleEventArgs(DialogType.GamePad=2, tid) + cierra. Later (b__4_1): cierra.
    // ClearRedDot (GamePadBundleViewModel 0x284AE44, tras PostUpdateSelected correcto): RemoveNewGamePadBundle(tid).
    public static class RecoveredGamePadUnlocked
    {
        private const string HintField = "gp_b_tids";
        private static List<string> newTids; // HintTagModel.newGamePadBundleTids; bajo -bbpc-driver solo en memoria (no escribe PlayerPrefs del usuario)
        private static readonly Queue<RecoveredGamePad.BundleModel> pending = new Queue<RecoveredGamePad.BundleModel>();
        private static bool showing;
        public static bool ForceMatchUserTs; // solo pruebas (driver)
        public static event Action<bool> RedDotChanged;

        private static List<string> Tids { get { if (newTids == null) newTids = RecoveredNetPolicy.Driver ? new List<string>() : RecoveredHintTag.GetStrings(HintField); return newTids; } }
        private static void Persist() { if (!RecoveredNetPolicy.Driver) RecoveredHintTag.SetStrings(HintField, Tids); }
        public static bool AnyNew { get { return Tids.Count > 0; } }                       // HintTagHelper.AnyGamePadBundleNew
        public static bool IsNew(string tid) { return tid != null && Tids.Contains(tid); } // HintTagHelper.IsGamePadBundleNew
        private static void RaiseRedDot() { if (RedDotChanged != null) RedDotChanged(AnyNew); }

        // UserProfileManager.MatchUserTs 0x2CC090C: Profile != null && Profile.UserTs % 2 == 1 (puerta del GamePadListButton: SetActive(MatchUserTs)).
        public static bool MatchUserTs(RecoveredFrontend f)
        {
            if (ForceMatchUserTs) return true;
            var p = f != null && f.Account != null ? f.Account.ServerProfile : null;
            return p != null && p.user_ts % 2 == 1;
        }

        // WS 939 (hilo principal). tid vacio = no hace nada.
        public static void OnAppHint(string tid)
        {
            if (string.IsNullOrEmpty(tid)) return;
            var f = UnityEngine.Object.FindObjectOfType<RecoveredFrontend>();
            Debug.Log("[BBPC.GamePad] 939 gamepad_bundle_tid=" + tid);
            Enqueue(f, tid);
            if (!Tids.Contains(tid)) { Tids.Add(tid); Persist(); } // AddIfNotContains
            RaiseRedDot();
        }

        // GamePadApperanceInfos.EnqueueTIDUnlocked: sin lista cargada (tid2vm vacio) el original no encuentra el tid y no hace nada.
        private static void Enqueue(RecoveredFrontend f, string tid)
        {
            var list = RecoveredGamePad.LastList; RecoveredGamePad.BundleModel vm = null;
            if (list != null && list.data != null && list.data.bundles != null) foreach (var b in list.data.bundles) if (b != null && b.task != null && b.task.tid == tid) { vm = b; break; }
            if (vm == null) { Debug.Log("[BBPC.GamePad] EnqueueTIDUnlocked: tid fuera de gamepad/list (o lista no cargada): ignorado"); return; }
            if (MatchUserTs(f)) pending.Enqueue(vm); else Debug.Log("[BBPC.GamePad] MatchUserTs=false: no se encola el popup (user_ts par)");
        }

        public static void ClearRedDot(string tid) { if (tid != null && Tids.Remove(tid)) { Persist(); RaiseRedDot(); } } // GamePadBundleViewModel.ClearRedDot

        // GamePadAppearanceManager.TryShowPopup: vacia la cola mostrando un dialogo por bundle.
        public static void TryShowPopup(RecoveredFrontend f) { if (f != null && !showing && pending.Count > 0) f.StartCoroutine(Run(f)); }

        private static IEnumerator Run(RecoveredFrontend f)
        {
            showing = true;
            try
            {
                while (pending.Count > 0)
                {
                    var b = pending.Dequeue(); bool done = false;
                    yield return Show(f, b, () => done = true);
                    while (!done) yield return null;
                }
            }
            finally { showing = false; }
        }

        private static IEnumerator Show(RecoveredFrontend f, RecoveredGamePad.BundleModel b, Action dismissed)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredGamePadDialog.PackMd5 });
            var scene = pack != null ? Array.Find(pack.scenes, s => s.name == "GamePadUnlockedPopupHintDialog") : null;
            if (scene == null) { Debug.LogWarning("[BBPC.GamePad] GamePadUnlockedPopupHintDialog: " + RecoveredUiPacks.LastError); dismissed(); yield break; }
            var tree = RecoveredUiBuilder.Build(pack, scene, f.transform, f.PortraitCamera);
            var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
            RecoveredShopDialogs.Layer(root, 900);
            var covers = f.GetComponent<RecoveredCoverCache>() ?? f.gameObject.AddComponent<RecoveredCoverCache>();
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } dismissed(); };
            // Textos del prefab (LocalizedText: gamepad_bundle_unlocked / newSBF_gotoDraw / later).
            SetText(tree, "TitleText", null, RecoveredLocalization.Text("gamepad_bundle_unlocked", ""));
            SetText(tree, "GoButton", "Text", RecoveredLocalization.Text("newSBF_gotoDraw", ""));
            SetText(tree, "LaterButton", "Text", RecoveredLocalization.Text("later", ""));
            SetText(tree, "TaskInfo", null, RecoveredGamePadDialog.Description(b));
            var icon = RecoveredShopDialogs.Find(tree, "Icon");
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && b.preview != null)
            {
                var bind = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>();
                bind.useAuthoredBox = true; bind.fitBox = ((RectTransform)icon).sizeDelta; bind.Bind(covers, b.preview.ToImage(), raw, null, false, true);
            }
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "LaterButton"), close);
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "GoButton"), () =>
            {
                Debug.Log("[BBPC.GamePad] popup Go tid=" + b.task.tid + " -> JumpToRole(DialogType.GamePad)");
                close();
                if (f.Navigation != null) f.Navigation.Select(MainPage.Character);
                RecoveredGamePadDialog.Open(f);
            });
            Debug.Log("[BBPC.GamePad] popup desbloqueo mostrado tid=" + b.task.tid);
            yield break;
        }

        private static void SetText(RecoveredUiTree t, string node, string child, string text)
        {
            var n = RecoveredShopDialogs.Find(t, node); if (n != null && child != null) n = n.Find(child);
            if (n != null && n.TryGetComponent<Text>(out var tx) && !string.IsNullOrEmpty(text)) tx.text = text;
        }

        // GamePadListButton.redDot: sigue manager.hasRedDot (valor inicial + cambios). 
        public static void BindRedDot(Transform button)
        {
            if (button == null) return;
            var dot = button.Find("Image"); // GamePadListButton.redDot = GameObject "Image" (hijo de GamePadButton; typetree CustomBfPanel)
            if (dot == null) { Debug.Log("[BBPC.GamePad] GamePadButton sin hijo Image (punto rojo)"); return; }
            var binder = button.GetComponent<RedDotBinder>() ?? button.gameObject.AddComponent<RedDotBinder>(); binder.dot = dot.gameObject;
            binder.Apply(AnyNew);
        }

        private sealed class RedDotBinder : MonoBehaviour
        {
            public GameObject dot;
            public void Apply(bool on) { if (dot != null) { dot.SetActive(on); Debug.Log("[BBPC.GamePad] punto rojo GamePadButton=" + on); } }
            private void OnEnable() { RedDotChanged += Apply; Apply(AnyNew); }
            private void OnDisable() { RedDotChanged -= Apply; }
        }
    }
}
