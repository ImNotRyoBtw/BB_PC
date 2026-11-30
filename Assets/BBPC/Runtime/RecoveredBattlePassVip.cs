using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Dialogos originales del pase convertidos con UiPackWorker (StreamingAssets/Recovered606/UiPacks/<md5>):
    //  * Tips/"Consejos": BaseDialog (basedialog, md5 1c0e8ef7...) via DialogTool.CreateAlertDialog; el pase lo usa con use_diamonds_levelup
    //    (BattlePassManager.TryExchangeDiamondForNextLevel).
    //  * SubscribeDialog (heavydialog4, md5 f0678900...): pantalla VIP PASS. DoneButton cierra; Subscribe/Restore/Terms/Privacy no estan portados
    //    (compra de suscripcion de tienda): solo log. TryVipText se vacia (el precio lo da la tienda: product localizedPrice).
    public static class RecoveredBattlePassVipDialog
    {
        public const string SubscribeMd5 = "f06789006e0760e1af7cd5e030553246";

        private static void Stretch(GameObject go)
        {
            var r = go.transform as RectTransform; if (r == null) return;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        }

        // El pack trae su Canvas con sortingOrder original (bajo); el dialogo del pase esta en 950: subir los canvases con override por encima.
        private static void Raise(GameObject root)
        {
            foreach (var c in root.GetComponentsInChildren<Canvas>(true)) { c.overrideSorting = true; c.sortingOrder += 960; }
        }

        // BaseDialog "Consejos" original (CreateAlertDialog): ver RecoveredTipsDialog.
        public static GameObject OpenTips(RecoveredFrontend frontend, Transform parent, string message, Action ok, Action cancelled)
        { return RecoveredTipsDialog.Show(frontend, parent, message, ok, cancelled); }

        public static GameObject Open(RecoveredFrontend frontend, Transform parent)
        {
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = SubscribeMd5 });
            if (data == null) { Debug.LogWarning("[BBPC.Pass] SubscribeDialog: " + RecoveredUiPacks.LastError); return null; }
            var tree = RecoveredUiBuilder.Build(data, data.scenes[0], parent, frontend.PortraitCamera);
            var root = tree.Root; Stretch(root);
            var canvas = RecoveredShopDialogs.Find(tree, "Canvas"); if (canvas != null) Stretch(canvas.gameObject);
            root.transform.SetAsLastSibling(); Raise(root);
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(SubscribeMd5));
            if (anim != null && anim.animators != null)
                foreach (var a in anim.animators) { GameObject go; if (tree.Objects.TryGetValue(a.owner, out go)) RecoveredUiClipPlayer.Attach(go, anim, a, data); }
            var tryVip = RecoveredShopDialogs.Find(tree, "TryVipText")?.GetComponent<Text>(); if (tryVip != null) tryVip.text = "";
            Action close = () => { if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "DoneButton"), close);
            // Viewport del texto legal llega con anchors 0/0 y tamano 0 (mascara vacia): estirarlo al Scroll View como en la foto original.
            foreach (var rt in root.GetComponentsInChildren<RectTransform>(true))
                if (rt.name == "Viewport" && rt.parent != null && rt.parent.name == "Scroll View" && rt.rect.width < 1f)
                { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; Debug.Log("[BBPC.Pass] SubscribeDialog: Viewport del texto legal estirado"); }
            // SubscribeDialog.Start: MonoExtension.SetVisible(restoreButton, false) incondicional (Restore solo existe en el listener iOS): oculto.
            var restore = RecoveredShopDialogs.Find(tree, "RestoreButton"); if (restore != null) restore.gameObject.SetActive(false);
            // SubscribeDialog.Start (0x2779..): DOTween.Sequence loop -1: subscribeButton.DOScale(0.9, 0.52) -> DOScale(1, 0.52), SetUpdate(true) (tiempo sin escala).
            var sub = RecoveredShopDialogs.Find(tree, "SubscribeButton"); if (sub != null) sub.gameObject.AddComponent<RecoveredSubscribePulse>();
            string[] pending = { "SubscribeButton", "TermsButton", "ProvacyButton" };
            foreach (var name in pending)
            {
                string captured = name;
                RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, name), () => Debug.Log("[BBPC.Pass] SubscribeDialog." + captured + ": suscripcion/URL no portada"));
            }
            Debug.Log("[BBPC.Pass] SubscribeDialog abierto");
            return root;
        }
    }

    public sealed class RecoveredSubscribePulse : MonoBehaviour
    {
        private float t;
        private void OnEnable() { t = 0f; transform.localScale = Vector3.one; }
        private void Update()
        {
            t = (t + Time.unscaledDeltaTime) % 1.04f;
            float k = t < 0.52f ? Mathf.Lerp(1f, 0.9f, t / 0.52f) : Mathf.Lerp(0.9f, 1f, (t - 0.52f) / 0.52f);
            transform.localScale = new Vector3(k, k, 1f);
        }
    }
}
