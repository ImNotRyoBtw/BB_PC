using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Dialogos originales del pase convertidos con UiPackWorker (StreamingAssets/Recovered606/UiPacks/<md5>):
    //  * Tips/"Consejos" (lightdialog10 ConfirmPurchaseDialog, md5 cdf50493...): TipsText + CancelButton/ConfirmButton. Mismo prefab que usa la tienda;
    //    el pase lo usa con use_diamonds_levelup (BattlePassManager.TryExchangeDiamondForNextLevel -> CreateAlertDialog).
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

        public static GameObject OpenTips(RecoveredFrontend frontend, Transform parent, string message, Action ok, Action cancelled)
        {
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredShopDialogs.ConfirmMd5 });
            if (data == null) { Debug.LogWarning("[BBPC.Pass] Consejos: " + RecoveredUiPacks.LastError); return null; }
            var tree = RecoveredUiBuilder.Build(data, data.scenes[0], parent, frontend.PortraitCamera);
            var root = tree.Root; Stretch(root);
            var canvas = RecoveredShopDialogs.Find(tree, "Canvas"); if (canvas != null) Stretch(canvas.gameObject);
            root.transform.SetAsLastSibling(); Raise(root);
            var tips = RecoveredShopDialogs.Find(tree, "TipsText")?.GetComponent<Text>();
            if (tips != null) tips.text = message;
            Action close = () => { if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "CancelButton"), () => { close(); if (cancelled != null) cancelled(); });
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "ConfirmButton"), () => { close(); try { if (ok != null) ok(); } catch (Exception e) { Debug.LogException(e); } });
            Debug.Log("[BBPC.Pass] Consejos abierto: " + message);
            return root;
        }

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
            string[] pending = { "SubscribeButton", "RestoreButton", "TermsButton", "ProvacyButton" };
            foreach (var name in pending)
            {
                string captured = name;
                RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, name), () => Debug.Log("[BBPC.Pass] SubscribeDialog." + captured + ": suscripcion/URL no portada"));
            }
            Debug.Log("[BBPC.Pass] SubscribeDialog abierto");
            return root;
        }
    }
}
