using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Dialogos originales de la tienda convertidos con UiPackWorker (Assets/StreamingAssets/Recovered606/UiPacks/<md5>):
    //  * ConfirmPurchaseDialog (lightdialog10, md5 cdf50493...): TipsText + CancelButton/ConfirmButton. Texto = clave purchase_confirm.
    //  * RewardAnimationDialog (heavydialog, md5 5cd5109f...): caja de regalo (StartImage: clips Come 2.09 s -> Surprise 0.75 s), RewardAnimations
    //    (RewardImage/RarityImage/RewardText/SpecialEffect), GreatBgImage si la recompensa es rol/decor, Continue; SkipButton solo con varias (x10).
    //    Ghidra RewardAnimationDialog.RefreshAni/RefreshData/ControlAni/Skip. Los triggers condicionales del Animator se aproximan con PlayState.
    public static class RecoveredShopDialogs
    {
        public const string ConfirmMd5 = "cdf50493372476899d92b7626678d079";
        public const string RewardMd5 = "5cd5109f2042575ed50ab6db6e6b3b49";

        private static void Stretch(GameObject go)
        {
            var r = go.transform as RectTransform; if (r == null) return;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        }

        // Los dialogos de pack cuelgan de la raiz del frontend (como Rename/Error: visibles) con canvas propio sobre toda la UI; colgados de la pagina de tienda no se pintaban.
        internal static void Layer(GameObject root, int sort)
        {
            Stretch(root);
            foreach (var cv in root.GetComponentsInChildren<Canvas>(true))
            {
                cv.overrideSorting = true; cv.sortingOrder = sort; if (cv.GetComponent<GraphicRaycaster>() == null) cv.gameObject.AddComponent<GraphicRaycaster>();
                Stretch(cv.gameObject);
            }
        }

        internal static Transform Find(RecoveredUiTree tree, string name)
        {
            foreach (var pair in tree.Objects) if (pair.Value != null && pair.Value.name == name) return pair.Value.transform;
            return null;
        }

        // Devuelve el dialogo (destruirlo para cerrar) o null si el pack no esta.
        public static GameObject OpenConfirmPurchase(RecoveredFrontend frontend, Transform parent, int diamonds, string itemName, Action yes)
        {
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = ConfirmMd5 });
            if (data == null) { Debug.LogWarning("[BBPC.Shop] ConfirmPurchaseDialog: " + RecoveredUiPacks.LastError); return null; }
            var tree = RecoveredUiBuilder.Build(data, data.scenes[0], frontend.transform, frontend.PortraitCamera);
            var root = tree.Root; root.transform.SetAsLastSibling(); Layer(root, 900);
            string fmt = RecoveredLocalization.Text("purchase_confirm", "¿Usando _$$0$$_ Diamantes para comprar _$$1$$_?");
            var tips = Find(tree, "TipsText")?.GetComponent<Text>();
            if (tips != null) tips.text = fmt.Replace("_$$0$$_", diamonds.ToString()).Replace("_$$1$$_", itemName ?? "");
            Action close = () => { if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            Wire(Find(tree, "CancelButton"), close);
            Wire(Find(tree, "ConfirmButton"), () => { close(); try { if (yes != null) yes(); } catch (Exception e) { Debug.LogException(e); } });
            Debug.Log("[BBPC.Shop] ConfirmPurchaseDialog abierto: " + diamonds + " / " + itemName);
            return root;
        }

        internal static void Wire(Transform t, Action click)
        {
            if (t == null) return;
            var b = t.GetComponent<Button>() ?? t.gameObject.AddComponent<Button>();
            if (b.targetGraphic == null) b.targetGraphic = t.GetComponent<Graphic>();
            b.transition = Selectable.Transition.None; b.interactable = true;
            b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => click());
        }

        // Resultado de una tirada (LotteryPresenter._Draw): animacion de regalo; con varias premios, despues la rejilla Get10RewardDialog.
        // Si no hay animacion posible (sin pack / solo tipos sin animacion) se muestra la rejilla directamente.
        public static IEnumerator ShowDrawResult(RecoveredFrontend frontend, Transform parent, RecoveredCoverCache covers, RecoveredUiData cells,
            RecoveredRewardModel[] result, RecoveredRewardsDialog grid, Action closed)
        {
            bool animated = false;
            if (result != null && result.Length > 0)
            {
                int playable = 0; foreach (var r in result) if (r != null && (r.type == 1 || r.type == 2 && r.role != null || r.type == 5 && r.decor != null)) playable++;
                animated = playable > 0 && RecoveredUiPacks.Load(new RemoteSongFile { md5 = RewardMd5 }) != null;
                if (animated) yield return PlayRewards(frontend, parent, covers, cells, result, sk => { });
            }
            Debug.Log("[BBPC.Rewards] ShowDrawResult animated=" + animated + " n=" + (result == null ? -1 : result.Length) + " grid=" + (grid != null));
            if (grid != null && (!animated || result.Length > 1)) grid.Show(result, closed); else if (closed != null) closed();
        }

        // Animacion de regalo por recompensa; Saltar (solo >1) y el fin llaman a done(skipped).
        public static IEnumerator PlayRewards(RecoveredFrontend frontend, Transform parent, RecoveredCoverCache covers, RecoveredUiData shopCells,
            RecoveredRewardModel[] rewards, Action<bool> done)
        {
            var list = new List<RecoveredRewardModel>();
            if (rewards != null) foreach (var r in rewards) if (r != null && (r.type == 1 || r.type == 2 && r.role != null || r.type == 5 && r.decor != null)) list.Add(r);
            var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RewardMd5 });
            if (data == null || list.Count == 0)
            {
                if (data == null) Debug.LogWarning("[BBPC.Shop] RewardAnimationDialog: " + RecoveredUiPacks.LastError);
                if (done != null) done(false); yield break;
            }
            var tree = RecoveredUiBuilder.Build(data, data.scenes[0], frontend.transform, frontend.PortraitCamera);
            var root = tree.Root; root.transform.SetAsLastSibling(); Layer(root, 900);
            foreach (var uo in data.scenes[0].objects) // script original SSImagePivotFixer (0x26B9AD0): sin esto los cuadros del regalo se estiran al rect authored
                if (RecoveredUiBuilder.HasScript(uo, ".SSImagePivotFixer") && tree.Objects.TryGetValue(uo.id, out var pf) && pf != null) pf.AddComponent<RecoveredSsPivotFixer>();
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(RewardMd5));
            if (anim != null && anim.animators != null)
                foreach (var a in anim.animators) { GameObject go; if (tree.Objects.TryGetValue(a.owner, out go)) RecoveredUiClipPlayer.Attach(go, anim, a, data); }
            var box = Find(tree, "StartImage"); var anis = Find(tree, "RewardAnimations"); var great = Find(tree, "GreatBgImage");
            var cont = Find(tree, "Continue"); var skip = Find(tree, "SkipButton");
            var rawT = Find(tree, "RewardImage"); var raw = rawT != null ? rawT.GetComponent<RawImage>() : null;
            var rarT = Find(tree, "RarityImage"); var rarity = rarT != null ? rarT.GetComponent<Image>() : null;
            var labT = Find(tree, "RewardText"); var label = labT != null ? labT.GetComponent<Text>() : null;
            var player = box != null ? box.GetComponent<RecoveredUiClipPlayer>() : null;
            bool next = false, skipped = false;
            Wire(cont, () => next = true);
            if (skip != null) Wire(skip, () => { skipped = true; next = true; });
            for (int i = 0; i < list.Count && !skipped; i++)
            {
                var reward = list[i]; next = false;
                if (cont != null) cont.gameObject.SetActive(false);
                if (skip != null) skip.gameObject.SetActive(list.Count > 1);
                if (anis != null) anis.gameObject.SetActive(false);
                if (great != null) great.gameObject.SetActive(false);
                if (player != null) player.PlayState("Come");
                bool isGreat = reward.type != 1;
                if (rarity != null) rarity.enabled = false;
                if (raw != null)
                {
                    raw.enabled = false;
                    if (reward.type == 1)
                    {
                        var sp = Resources.Load<Sprite>("RecoveredRewards606/Sprites/" + RecoveredRewardsDialog.GemSpriteName(reward.quantity));
                        if (sp != null) raw.texture = sp.texture;
                        raw.rectTransform.sizeDelta = new Vector2(300f, 300f); raw.enabled = true;
                    }
                    else
                    {
                        var b = raw.GetComponent<RecoveredCoverBinding>() ?? raw.gameObject.AddComponent<RecoveredCoverBinding>();
                        var icon = reward.type == 5 ? reward.decor.icon : reward.role.icon; // RewardAnimationDialog.RefreshData: Decor (5) usa DecorModel
                        b.useAuthoredBox = true; if (icon != null) b.Bind(covers, icon, raw, null, false, true);
                        if (rarity != null && reward.role != null) RecoveredRarity.Apply(shopCells ?? data, null, rarity, reward.role);
                    }
                }
                if (label != null) label.text = reward.type == 1 ? reward.quantity.ToString() : reward.type == 5 ? (reward.decor.title ?? reward.decor.did) : (reward.role.title ?? reward.role.rid);
                // Primera recompensa: ControlAni tras 2 s (Invoke 2.0f); las siguientes de inmediato.
                float wait = i == 0 ? 2f : 0f, t0 = Time.unscaledTime;
                while (Time.unscaledTime - t0 < wait && !skipped) yield return null;
                if (skipped) break;
                if (anis != null) anis.gameObject.SetActive(true);
                if (isGreat && great != null) great.gameObject.SetActive(true);
                if (player != null) player.PlayState("Surprise");
                t0 = Time.unscaledTime; while (Time.unscaledTime - t0 < 1.0f && !skipped) yield return null;
                if (cont != null) cont.gameObject.SetActive(true);
                while (!next) yield return null;
            }
            root.SetActive(false); UnityEngine.Object.Destroy(root);
            if (done != null) done(skipped);
        }
    }

    // SSImagePivotFixer.LateUpdate (0x26B9AD0): image.SetNativeSize(); useSpriteMesh = true; rectTransform.pivot = sprite.pivot / tamano del sprite.
    public sealed class RecoveredSsPivotFixer : MonoBehaviour
    {
        private RectTransform rt; private Image img;
        private void Awake() { rt = transform as RectTransform; img = GetComponent<Image>(); }
        private void LateUpdate()
        {
            if (rt == null || img == null || img.sprite == null) return;
            img.SetNativeSize(); img.useSpriteMesh = true;
            var sp = img.sprite; var sz = sp.rect.size;
            if (sz.x > 0f && sz.y > 0f) rt.pivot = new Vector2(sp.pivot.x / sz.x, sp.pivot.y / sz.y);
        }
    }
}
