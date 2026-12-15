using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // MasterChangeDialog (lightdialog20 -> pack b46fb1ed, UiPackWorker; escena MasterChangeDialog). Ghidra MasterChangeDialog (0x2738584..0x27393DC) + DialogTool.CreateMasterChangeDialog (0x2CEDDC4):
    //   RefreshUpDown(isUp, rank): upText/downText = I18N(rank<800 ? vs_rank_up/vs_rank_down : beatgod_rankchange); Up/Down segun isUp; Lighting, RankDown, RankUp, NumText, UpdateText y UpDownObject OFF.
    //   InitLevel(rank, time): rank>0 -> NumText = rank (ON); time>0 -> UpdateText = time_lastreset(yyyy/MM/dd HH:mm, "0") (ON).
    //   InitUpDown(isUp, rank, change): change!=0 -> UpDownImage = changeSpr[isUp?0:1] (up/down), ChangeNumText = |change|, UpDownObject ON, beforeRank = change + rank -> NumText.
    //   RefreshData(old, 0, new, newLevel): TapButton OFF, RankNameText = texto del rango viejo, RankDown/RankImage = icono viejo, RankUp = icono nuevo; Invoke StarChange 0,5 s.
    //   StarChange: sonido 8 sube / 10 baja; RankDown ON si baja, RankUp ON + Lighting ON si sube (RankImage = icono nuevo); Invoke AnimationFinish a 0,4 s (sube) / 0,8 s (baja).
    //   AnimationFinish: rec.TryActivityEffect(new), RankNameText = texto nuevo (si baja RankImage = nuevo), RankChangeEffect: sin cambio de puesto -> TapButton ON; con cambio: NumText DOScale (1,5;1,5;1) 0,2 s ->
    //   FastforwardTapButton ON + cuenta de beforeRank a rank cada 0,2 s (static .cctor) (clic = cancela y salta al valor final) -> NumText DOScale 1 en 0,2 s -> TapButton ON.
    public static class RecoveredMasterChange
    {
        public const string Pack = "b46fb1edb027f3860ef51cdb4db5b215";
        private const float Step = 0.2f; // MasterChangeDialog.<cctor> 0x3e4ccccd
        private static Transform F(Transform t, string n) { if (t == null) return null; foreach (Transform c in t) { if (c.name == n) return c; var r = F(c, n); if (r != null) return r; } return null; }
        private static void On(Transform t, bool v) { if (t != null) t.gameObject.SetActive(v); }
        private static Sprite Icon(int rank, int level) { return Resources.Load<Sprite>("Recovered606/Sprites/RankIcon_" + RecoveredVsHome.RankIconName(rank, level)); }

        // CreateMasterChangeDialog(isUp, rank = puesto actual, time = update_ts (ms), rankNumChange = puesto guardado - actual, ranks = rango actual) + RankBar.ShowMasterRankChangeAsync: RefreshData(rango guardado, 0, rango actual, nivel actual).
        public static void Show(RecoveredFrontend fe, bool isUp, int rankNum, long updateTs, int rankNumChange, int oldRank, int newRank, int newLevel)
        {
            var tree = RecoveredRenameDialog.Build(fe, Pack, "MasterChangeDialog", 97); if (tree == null) return;
            fe.StartCoroutine(Run(tree, isUp, rankNum, updateTs, rankNumChange, oldRank, newRank, newLevel));
        }

        private static IEnumerator Run(RecoveredUiTree tree, bool up, int rankNum, long ts, int change, int oR, int nR, int nL)
        {
            var root = tree.Root.transform;
            Debug.Log("[BBPC.MasterChange] " + (up ? "SUBE" : "BAJA") + " rango " + oR + " -> " + nR + "/" + nL + " puesto=" + rankNum + " cambio=" + change + " ts=" + ts);
            var upT = F(root, "UpRankText"); var downT = F(root, "DownRankText");
            // RefreshUpDown: ambos textos con vs_rank_up / vs_rank_down segun su propio objeto (Up = "vs_rank_up", Down = "vs_rank_down"); god: beatgod_rankchange en los dos.
            RecoveredRenameDialog.SetText(upT, RecoveredLocalization.Text(nR < 800 ? "vs_rank_up" : "beatgod_rankchange", "Rank Up"));
            RecoveredRenameDialog.SetText(downT, RecoveredLocalization.Text(nR < 800 ? "vs_rank_down" : "beatgod_rankchange", "Rank Down"));
            On(F(root, "Up"), up); On(F(root, "Down"), !up);
            var light = F(root, "Lighting"); var rd = F(root, "RankDown"); var ru = F(root, "RankUp"); var tap = F(root, "TapButton"); var ff = F(root, "FastforwardTapButton");
            var rg = F(root, "RankImageComponent"); var num = F(root, "NumText"); var timeT = F(root, "UpdateText"); var upDown = F(root, "UpDownObject"); var rec = F(root, "RankEffectController");
            On(light, false); On(rd, false); On(ru, false); On(num, false); On(timeT, false); On(upDown, false); On(tap, false); On(ff, false);
            Text numText = num != null ? num.GetComponent<Text>() : null;
            // InitLevel
            if (rankNum > 0 && numText != null) { numText.text = rankNum.ToString(); On(num, true); }
            if (ts > 0 && timeT != null)
            {
                string when = DateTimeOffset.FromUnixTimeMilliseconds(ts).ToString("yyyy/MM/dd HH:mm");
                RecoveredRenameDialog.SetText(timeT, RecoveredLocalization.Text("time_lastreset", "Last Updated: _$$0$$_ UTC+_$$1$$_").Replace("_$$0$$_", when).Replace("_$$1$$_", "0")); On(timeT, true);
            }
            // InitUpDown
            int before = 0;
            if (change != 0)
            {
                var udi = F(root, "UpDownImage"); var cnt = F(root, "ChangeNumText");
                var cs = RecoveredUiPacks.FieldSprites(RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }), "MasterChangeDialog", "MasterChangeDialog", "changeSpr"); var spr = cs != null && cs.Length > 1 ? cs[up ? 0 : 1] : null; // changeSpr[~isUp & 1] = [up, down]
                if (udi != null && spr != null && udi.TryGetComponent<Image>(out var ui)) ui.sprite = spr;
                RecoveredRenameDialog.SetText(cnt, Mathf.Abs(change).ToString()); On(upDown, true);
                before = change + rankNum; if (numText != null) numText.text = before.ToString();
            }
            // RefreshData
            RecoveredRenameDialog.SetText(F(root, "RankNameText"), RecoveredRankChange.RankText(oR, 0));
            var os = Icon(oR, 0); var ns = Icon(nR, nL);
            if (os != null) { if (rd != null && rd.TryGetComponent<Image>(out var a)) a.sprite = os; RecoveredNameBox.ApplyRank(rg, oR, 0, 0); }
            if (ns != null && ru != null && ru.TryGetComponent<Image>(out var b)) b.sprite = ns;
            if (change != 0 && numText != null && rg != null) { On(num, true); numText.text = before.ToString(); } // ApplyRank oculta NumText (rank_num 0): InitLevel/InitUpDown ya habian fijado el puesto
            yield return new WaitForSecondsRealtime(0.5f); // StarChange
            RecoveredSoundManager.Play(up ? 8 : 10);
            On(rd, !up); On(ru, up); On(light, up);
            if (up) RecoveredNameBox.ApplyRank(rg, nR, nL, 0);
            yield return new WaitForSecondsRealtime(up ? 0.4f : 0.8f); // AnimationFinish
            if (rec != null && nR > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(rec, nR, 500f); } catch (Exception e) { Debug.LogWarning("[BBPC.MasterChange] efecto: " + e.Message); } }
            RecoveredRenameDialog.SetText(F(root, "RankNameText"), RecoveredRankChange.RankText(nR, nL));
            if (!up) RecoveredNameBox.ApplyRank(rg, nR, nL, 0);
            // RankChangeEffect
            bool skip = false;
            if (before < 1 || change == 0) { }
            else
            {
                var rt = num != null ? num.GetComponent<RectTransform>() : null;
                yield return Scale(rt, 1.5f); // DOScale(1,5; 1,5; 1) 0,2 s
                On(ff, true); RecoveredRenameDialog.Wire(ff != null ? ff.gameObject : null, () => { skip = true; On(ff, false); });
                int cur = rankNum, min = Mathf.Min(rankNum, before), max = Mathf.Max(rankNum, before);
                // PlayRankNumChangeAsync: cambio>=1 (puesto mejora): cuenta de max a min; si no, de min a max.
                int i = change >= 1 ? max : min;
                while (!skip && i >= min && i <= max) { if (numText != null) numText.text = i.ToString(); yield return new WaitForSecondsRealtime(Step); i += change >= 1 ? -1 : 1; }
                On(ff, false);
                if (numText != null) numText.text = (change < 1 ? max : min).ToString();
                yield return Scale(rt, 1f);
            }
            if (tap != null) { On(tap, true); RecoveredRenameDialog.Wire(tap.gameObject, () => UnityEngine.Object.Destroy(tree.Root)); }
        }

        private static IEnumerator Scale(RectTransform rt, float to)
        {
            if (rt == null) yield break;
            Vector3 a = rt.localScale, b = new Vector3(to, to, 1f); float t = 0f;
            while (t < Step) { t += Time.unscaledDeltaTime; rt.localScale = Vector3.Lerp(a, b, Mathf.Clamp01(t / Step)); yield return null; }
            rt.localScale = b;
        }
    }
}
