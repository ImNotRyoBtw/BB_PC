using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // RankReviveDialog (lightdialog16 -> pack 9486a115, raices StarBoosterActivateDialog + RankReviveDialog). Ghidra: InitSuccess(finish): Tracker battle_mode/rank_revive/window_show, CloseButton = finish, Reviving OFF, Success ON, Timer 1 s -> finish;
    // InitStatue(maxHeart, currentHeart, finish): Tracker window_show, Reviving ON, Success OFF, Timer 1 s -> instancia HeartBroken (prefab propio) por corazon bajo HeartTransform (animacion de corazones rotos: NO portada, el prefab HeartBroken no esta en el pack).
    // Llamado por RankBar.DisplayReviveSuccessAnimation / DisplayReviveFailAnimation (animaciones de RankBar sin portar). Sin evidencia de logs.
    public static class RecoveredRankRevive
    {
        public const string Pack = "9486a11501e32bef3249e94787b9ea72";
        private static Transform F(Transform t, string n) { if (t == null) return null; foreach (Transform c in t) { if (c.name == n) return c; var r = F(c, n); if (r != null) return r; } return null; }
        public static void Show(RecoveredFrontend fe, bool success, int maxHeart, int currentHeart, Action finish)
        {
            var tree = RecoveredRenameDialog.Build(fe, Pack, "RankReviveDialog", 96); if (tree == null) return;
            var root = tree.Root; var rt = root.transform; Debug.Log("[BBPC.RankRevive] Tracker battle_mode/rank_revive/window_show success=" + success + " heart=" + currentHeart + "/" + maxHeart);
            var rev = F(rt, "Reviving"); var suc = F(rt, "Success"); if (rev != null) rev.gameObject.SetActive(!success); if (suc != null) suc.gameObject.SetActive(success);
            Action done = () => { if (root != null) UnityEngine.Object.Destroy(root); if (finish != null) finish(); };
            RecoveredRenameDialog.Wire(tree.Find("CloseButton"), done);
            fe.StartCoroutine(Timer(1f, () => { if (root != null && success) done(); }));
        }
        private static IEnumerator Timer(float s, Action a) { yield return new WaitForSecondsRealtime(s); a(); }
    }
}
