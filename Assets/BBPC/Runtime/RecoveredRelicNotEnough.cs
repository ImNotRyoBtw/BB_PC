using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // RelicNotEnoughHintDialog (pack summondialog d652b8af). Ghidra Refresh(relicCountNeeded): "Need [reliquia xN] to create room" (i18n relic_need_to_host) y "Current: [reliquia xM]" (RelicCenter). Lo muestra CreateGuildGameRoomDialog al crear sala de clan sin reliquias
    // suficientes (DialogTool.CreateRelicNotEnoughHintDialog). Sin evidencia de logs; no hay disparo automatico (el port no tiene la creacion de sala con reliquias): driver `relichint N [actual]`.
    public static class RecoveredRelicNotEnough
    {
        private static Transform F(Transform t, string n) { if (t == null) return null; foreach (Transform c in t) { if (c.name == n) return c; var r = F(c, n); if (r != null) return r; } return null; }
        public static GameObject Show(RecoveredFrontend fe, int needed, int current, int sort = 98)
        {
            var tree = RecoveredRenameDialog.Build(fe, RecoveredSummon.Pack, "RelicNotEnoughHintDialog", sort); if (tree == null) return null; var root = tree.Root; var rt = root.transform;
            foreach (var pn in new[] { "Parent", "Parent (1)" })
            {
                var par = F(rt, pn); if (par == null) continue; var q = F(F(par, "SummonIntroductionDialogReward"), "Quantity"); if (q != null && q.TryGetComponent<Text>(out var t)) t.text = (pn == "Parent" ? needed : current).ToString();
            }
            RecoveredRenameDialog.Wire(tree.Find("CloseButton"), () => UnityEngine.Object.Destroy(root));
            Debug.Log("[BBPC.Relic] RelicNotEnoughHint need=" + needed + " current=" + current);
            return root;
        }
    }
}
