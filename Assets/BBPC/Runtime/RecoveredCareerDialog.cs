using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // CareerDialog (lightdialog33 -> pack 575dffff, UiPackWorker). Ghidra CareerDialog.RefreshText(PlayerClass): TitleText ON, ChallengeMode OFF, solo el objeto de la clase propia (classDict: Defender 1 / Healer 2 / Attacker 3) ON; Show: BaseDialog.Show + escala
    // animada 0,25 s (DOTween.To localScale). Lo crea WorldBossPlayRoomPresenter al empezar la partida si WorldBossRPGPresenter.IsRpgMode y SelfClass != None (CreateCareerDialog) y lo cierra WorldBossRPGPresenter.DismissCareerDialog.
    // Sin evidencia de datos: player_class no aparece en ningun log (modo RPG no activo en el servidor), asi que no hay disparo automatico; driver `career defender|healer|attacker`.
    public static class RecoveredCareerDialog
    {
        public const string Pack = "575dffffdc21e48bfa6003c0e05d6061";
        private static Transform F(Transform t, string n) { if (t == null) return null; foreach (Transform c in t) { if (c.name == n) return c; var r = F(c, n); if (r != null) return r; } return null; }
        public static GameObject Show(RecoveredFrontend fe, int playerClass, float autoCloseSeconds = 0f)
        {
            var tree = RecoveredRenameDialog.Build(fe, Pack, "CareerDialog", 97); if (tree == null) return null; var root = tree.Root; var rt = root.transform;
            var title = F(rt, "TitleText"); if (title != null) title.gameObject.SetActive(true); var ch = F(rt, "ChallengeMode"); if (ch != null) ch.gameObject.SetActive(false);
            string[] names = { "Defender", "Healer", "Attacker" }; for (int i = 0; i < names.Length; i++) { var o = F(rt, names[i]); if (o != null) o.gameObject.SetActive(i + 1 == playerClass); }
            Debug.Log("[BBPC.Career] PlayerClass=" + playerClass);
            var dlg = F(rt, "Background"); if (dlg != null) fe.StartCoroutine(Scale(dlg));
            RecoveredRenameDialog.Wire(tree.Find("Mask"), () => UnityEngine.Object.Destroy(root));
            if (autoCloseSeconds > 0f) fe.StartCoroutine(Close(root, autoCloseSeconds));
            return root;
        }
        private static IEnumerator Scale(Transform t) { for (float e = 0; e < 0.25f; e += Time.unscaledDeltaTime) { if (t == null) yield break; t.localScale = Vector3.one * Mathf.Lerp(0f, 1f, e / 0.25f); yield return null; } if (t != null) t.localScale = Vector3.one; }
        private static IEnumerator Close(GameObject g, float s) { yield return new WaitForSecondsRealtime(s); if (g != null) UnityEngine.Object.Destroy(g); }
    }
}
