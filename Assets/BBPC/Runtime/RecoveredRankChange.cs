using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // RankChangeDialog (heavydialog5 -> pack 39519b47, UiPackWorker). Ghidra RankChangeDialog: RefreshUpDown(isUp): Up/Down segun isUp, Lighting OFF, RankDown OFF, RankUp ON; RefreshData(old, oldLevel, new, newLevel): TapButton OFF,
    // RankNameText = RankHelper.GetRankI18NText(old, level), RankDown y RankImage = sprite del rango viejo, RankUp = sprite del nuevo; Invoke("StarChange", 0,5 s). StarChange: sonido (8 sube / 10 baja), RankDown ON si baja, RankUp ON y Lighting ON si sube,
    // si sube RankImage = sprite nuevo; Invoke("AnimationFinish", 0,4 s sube / 0,8 s baja). AnimationFinish: RankEffectController.TryActivityEffect(new), TapButton ON, RankNameText = texto del rango nuevo.
    // Disparo: RankBar.CheckAndShowRankChangeInstantBySeasonAsync compara el rango guardado (SaveCurrRankData por temporada) con el actual (VSRankModel.GetRank) -> CreateRankChangerDialog(isUp). Aqui: PlayerPrefs BBPC_LastRank_<season> en RecoveredVsHome.
    // Sin evidencia de logs (rank_change no aparece en ningun log); sonido: SoundType 8/10 (SE_Up_Level / SE_Down_Level).
    public static class RecoveredRankChange
    {
        public const string Pack = "39519b47b63e42e85596126ad6534936";
        private static readonly string[] Roman = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX" };
        public static string RankText(int rank, int level)
        {
            string key; switch (rank) { case 100: key = "rank_bronze"; break; case 200: key = "rank_silver"; break; case 300: key = "rank_gold"; break; case 400: key = "rank_Platinum"; break; case 500: key = "rank_Diamond"; break; case 550: key = "rank_Crown"; break; case 600: key = "rank_Master"; break; case 700: key = "rank_Legend"; break; case 800: key = "rank_BeatGod"; break; default: return ""; }
            string t = RecoveredLocalization.Text(key, key); return rank < 600 && level >= 1 && level <= 9 ? t + " " + Roman[level - 1] : t;
        }
        private static Sprite Icon(int rank, int level) { return Resources.Load<Sprite>("Recovered606/Sprites/RankIcon_" + RecoveredVsHome.RankIconName(rank, level)); }
        private static Transform F(Transform t, string n) { if (t == null) return null; foreach (Transform c in t) { if (c.name == n) return c; var r = F(c, n); if (r != null) return r; } return null; }

        public static void Show(RecoveredFrontend fe, int oldRank, int oldLevel, int newRank, int newLevel)
        {
            var tree = RecoveredRenameDialog.Build(fe, Pack, "RankChangeDialog", 96); if (tree == null) return;
            fe.StartCoroutine(Run(fe, tree, oldRank, oldLevel, newRank, newLevel));
        }
        private static IEnumerator Run(RecoveredFrontend fe, RecoveredUiTree tree, int oR, int oL, int nR, int nL)
        {
            var root = tree.Root.transform; bool up = nR > oR || (nR == oR && nL < oL); // Ranks mayor = mejor; el nivel baja al subir (III -> II -> I)
            Debug.Log("[BBPC.RankChange] " + (up ? "SUBE" : "BAJA") + " " + oR + "/" + oL + " -> " + nR + "/" + nL);
            var upObj = F(root, "Up"); var downObj = F(root, "Down"); var light = F(root, "Lighting"); var rd = F(root, "RankDown"); var ru = F(root, "RankUp"); var ri = F(root, "RankImage"); var rt = F(root, "RankNameText"); var tap = F(root, "TapButton"); var rec = F(root, "RankEffectController");
            if (upObj != null) upObj.gameObject.SetActive(up); if (downObj != null) downObj.gameObject.SetActive(!up); if (light != null) light.gameObject.SetActive(false); if (rd != null) rd.gameObject.SetActive(false); if (ru != null) ru.gameObject.SetActive(false); // RefreshUpDown
            if (tap != null) tap.gameObject.SetActive(false); if (rt != null && rt.TryGetComponent<Text>(out var tx)) tx.text = RankText(oR, oL);
            var os = Icon(oR, oL); var ns = Icon(nR, nL);
            if (os != null) { if (rd != null && rd.TryGetComponent<Image>(out var a)) a.sprite = os; if (ri != null && ri.TryGetComponent<Image>(out var b)) b.sprite = os; }
            if (ns != null && ru != null && ru.TryGetComponent<Image>(out var c)) c.sprite = ns;
            yield return new WaitForSecondsRealtime(0.5f); // StarChange
            RecoveredSoundManager.Play(up ? 8 : 10); // SoundManager.Play(8 sube / 10 baja) = SE_Up_Level / SE_Down_Level
            if (rd != null) rd.gameObject.SetActive(!up); if (ru != null) ru.gameObject.SetActive(up); if (light != null) light.gameObject.SetActive(up);
            if (up && ns != null && ri != null && ri.TryGetComponent<Image>(out var d)) d.sprite = ns;
            yield return new WaitForSecondsRealtime(up ? 0.4f : 0.8f); // AnimationFinish
            if (rec != null && nR > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(rec, nR, 500f); } catch (Exception e) { Debug.LogWarning("[BBPC.RankChange] efecto: " + e.Message); } }
            if (tap != null) { tap.gameObject.SetActive(true); RecoveredRenameDialog.Wire(tap.gameObject, () => UnityEngine.Object.Destroy(tree.Root)); }
            if (rt != null && rt.TryGetComponent<Text>(out var tx2)) tx2.text = RankText(nR, nL);
        }
    }
}
