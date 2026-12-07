using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // RewardDisplay reutilizable (componente RewardDisplay del original: views = {1,2,7,10 -> BFCover, 3 -> NameBoxComponent, 4 -> KeepStar, 5 -> DecorCover, 8 -> StarBooster, 12 -> BFTicket}; RefreshUI(RewardModel) activa solo la vista del tipo y pinta el texto).
    // Se monta con las mismas vistas que el GetRewardDialog (lightdialog6, Resources/RecoveredClaimReward606/dialogs): se toma su MaskImage, se descartan los botones/luces y se escala al tamano pedido, y RecoveredGetRewardView.Bind rellena la vista por tipo.
    // Uso: SummonIntroductionDialog (RewardParent), Trial (popup/lista), cualquier lista de premios (RecoveredTaskReward {type, quantity, role/name_box/decor/...}). Tipos sin vista (11, 15-17, 6/9) no pintan nada, como el original.
    public static class RecoveredRewardDisplay
    {
        private static readonly string[] Chrome = { "GetButton", "Lighting", "TitleText", "Title", "GetHintText", "CloseButton" };
        public static GameObject Create(RecoveredFrontend fe, Transform parent, RecoveredTaskReward reward, float cellSize = 120f, bool compactText = true)
        {
            var resource = Resources.Load<TextAsset>("RecoveredClaimReward606/dialogs"); if (resource == null) { Debug.LogWarning("[BBPC.RewardDisplay] sin dialogs"); return null; }
            var data = JsonUtility.FromJson<RecoveredUiData>(resource.text); var scene = Array.Find(data.scenes, s => s.name == "GetRewardDialog"); if (scene == null) return null;
            var tree = RecoveredUiBuilder.Build(data, scene, fe.transform, fe.PortraitCamera);
            var mask = Find(tree.Root.transform, "MaskImage"); if (mask == null) { UnityEngine.Object.Destroy(tree.Root); return null; }
            foreach (var n in Chrome) { var c = Find(mask, n); if (c != null) c.gameObject.SetActive(false); }
            var img = mask.GetComponent<Image>(); if (img != null) img.enabled = false; // fondo del dialogo, no de la celda
            RecoveredGetRewardView.Bind(fe, data, mask, reward);
            if (compactText) { var nt = Find(mask, "NameText"); if (nt != null && nt.TryGetComponent<Text>(out var tx)) tx.text = "x" + reward.quantity; } // listas de premios: solo la cantidad (los nombres largos del GetRewardDialog no caben)
            if (compactText) foreach (var tx2 in mask.GetComponentsInChildren<Text>(true)) if (tx2.name != "NameText") tx2.gameObject.SetActive(false); // textos descriptivos de las vistas (hints largos)
            var cell = new GameObject("RewardDisplay", typeof(RectTransform)); var cr = (RectTransform)cell.transform; cr.SetParent(parent, false); cr.sizeDelta = new Vector2(cellSize, cellSize); var le = cell.AddComponent<LayoutElement>(); le.preferredWidth = cellSize; le.preferredHeight = cellSize; le.minWidth = cellSize; le.minHeight = cellSize;
            mask.SetParent(cr, false); var mr = (RectTransform)mask; mr.anchorMin = mr.anchorMax = new Vector2(0.5f, 0.5f); mr.pivot = new Vector2(0.5f, 0.5f); mr.anchoredPosition = Vector2.zero;
            float s = cellSize / 520f; mr.localScale = new Vector3(s, s, 1f); // vistas de 400x520 (RewardDisplay.referencedSize)
            UnityEngine.Object.Destroy(tree.Root);
            return cell;
        }
        private static Transform Find(Transform t, string n) { foreach (Transform c in t) { if (c.name == n) return c; var r = Find(c, n); if (r != null) return r; } return null; }
    }
}
