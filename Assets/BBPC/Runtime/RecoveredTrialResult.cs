using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // TrialResult (level37: Canvas con TrialResultPanel + DownPanel). Rating = RatingUtils.GetRating(up, down) = round(up/(up+down)*100) (EvaluationText).
    // Estrellas: en dry-run se derivan de record_info.scores (el servidor las devuelve en trial/report). NO portado: TrialPlayerProgressView, DiamondImage (basic_diamond), Evaluate/Comment dialogs.
    public sealed class RecoveredTrialResult : MonoBehaviour
    {
        private static void Stretch(Transform t) { var r = t as RectTransform; if (r == null) return; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
        private static void LayerTop(GameObject root, int sort)
        {
            Stretch(root.transform);
            foreach (var cv in root.GetComponentsInChildren<Canvas>(true))
            {
                bool top = cv.gameObject == root || cv.transform.parent == root.transform; int authored = cv.sortingOrder;
                cv.overrideSorting = true; cv.sortingOrder = top ? sort : sort + authored; if (cv.GetComponent<GraphicRaycaster>() == null) cv.gameObject.AddComponent<GraphicRaycaster>();
                if (top) Stretch(cv.transform);
            }
        }

        public static void Show(RecoveredFrontend fe, RecoveredTrialList.Level lv, int score, int stars, RecoveredStageResult r = null, int diamonds = -1)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredTrial.ResultPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "Canvas") : null;
            if (sc == null) { Debug.LogWarning("[BBPC.Trial] TrialResult ausente: " + RecoveredUiPacks.LastError); return; }
            var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one; LayerTop(root, 950); // Layer() estira TODOS los canvas hijos (ScoreImage, 80x32 anclado, quedaba a pantalla completa y ScoreText fuera de pantalla): solo se estira el canvas raiz
            
            var rec = RecoveredShopDialogs.Find(tree, "TrialRecordPanel"); if (rec != null) rec.gameObject.SetActive(false);
            var res = RecoveredShopDialogs.Find(tree, "TrialResultPanel"); if (res == null) return; res.gameObject.SetActive(true); // los nombres se repiten en TrialRecordPanel: todo se busca bajo TrialResultPanel
            Action<string, string> txt = (path, v) => { var t = res.Find(path); if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; };
            int up = lv.upvote, down = lv.downvote; string rating = up + down < 1 ? "" : Mathf.RoundToInt(up * 100f / (up + down)) + "%";
            txt("ScoreImage/ScoreText", score.ToString()); txt("EvaluationPart/EvaluationText", rating);
            string pname = lv.player != null && lv.player.user != null ? System.Text.RegularExpressions.Regex.Replace(lv.player.user.screen_name ?? "", "<[^>]+>", "") : "";
            txt("TrialMakerInfo/TrialText", RecoveredLocalization.Text("trial_of_sb", "Trial of _$$_").Replace("_$$_", pname));
            var song = RecoveredShopDialogs.Find(tree, "VSSongCell");
            if (song != null) { Action<string, string> st = (n, v) => { var t = song.Find(n); if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; }; st("SongText", lv.stage.title); st("ArtistText", lv.stage.artist); st("DifficultyText", RecoveredDifficultyStyles.Label(lv.stage.CurrentDifficulty)); }
            // Result: PerfectScoreText / GreatScoreText / GoodScoreText; sin partida se ocultan los 9999 del prefab.
            string[] imgs = { "PerfectImg", "GreatImg", "GoodImg" }; int[] vals = r != null ? new[] { r.perfect, r.great, r.good } : null;
            for (int i = 0; i < 3; i++) { var im = res.Find("SettlementParent/Result/" + imgs[i]); if (im == null) continue; { var cv = RecoveredUiConfig.ResultCover(i); if (cv != null && im.TryGetComponent<Image>(out var cim)) cim.sprite = cv; } im.gameObject.SetActive(vals != null); if (vals != null) { var t = im.GetComponentInChildren<Text>(true); if (t != null) t.text = vals[i].ToString(); } }
            // TrialPlayerProgressView.Refresh(record_info.scores, score, primer BF del maker)
            var rbf = lv.record_info != null && lv.record_info.battle_bfs != null && lv.record_info.battle_bfs.Length > 0 ? lv.record_info.battle_bfs[0] : null;
            try { RecoveredTrialProgress.Refresh(fe, res.Find("TrialPlayerProgressView"), lv.record_info != null ? lv.record_info.scores : null, score, rbf); } catch (Exception e) { Debug.LogWarning("[BBPC.Trial] progreso: " + e); }
            var panim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(RecoveredTrial.ResultPack)); // animators del level37 (BorderImage solo en dificultad 8, como VSSongCell)
            if (panim != null && panim.animators != null) foreach (var a in panim.animators) { GameObject ago; if (tree.Objects.TryGetValue(a.owner, out ago) && ago.name == "BorderImage" && lv.stage != null && lv.stage.CurrentDifficulty == 8) RecoveredUiClipPlayer.Attach(ago, panim, a, pack); }
            var dia = res.Find("DiamondImage"); if (dia != null) { dia.gameObject.SetActive(diamonds >= 0); if (diamonds >= 0) { var dt = dia.GetComponentInChildren<Text>(true); if (dt != null) dt.text = diamonds.ToString(); } } // basic_diamond del report real (TrialResultPanel.Refresh diamondText) // basic_diamond viene en la respuesta del servidor (no portado en dry-run)
            { var sx = res.Find("ScoreImage/ScoreText"); var tx = res.Find("TrialMakerInfo/TrialText"); foreach (var q in new[] { sx, tx }) if (q != null && q.TryGetComponent<Text>(out var d)) Debug.Log("[BBPC.Trial] diag " + q.name + " text='" + d.text + "' enabled=" + d.enabled + " active=" + q.gameObject.activeInHierarchy + " color=" + d.color + " rect=" + ((RectTransform)q).rect.size + " font=" + (d.font != null ? d.font.name : "null") + " size=" + d.fontSize); else Debug.Log("[BBPC.Trial] diag ausente"); }
            // ScoreImage lleva un Canvas anidado (modo World, orden 2): quitarlo (DestroyImmediate) emborrona la pantalla (probado 7-dic), asi que se deja; ScoreText sigue sin verse.
            var mk = res.Find("TrialMakerInfo"); if (mk != null) foreach (var n in new[] { "LoadingIndicator" }) { var q = mk.Find(n); if (q != null) q.gameObject.SetActive(false); } // dependen del estado de la grabacion / carga del rol del maker (TrialMakerInfo.RefreshRole no portado)
            // TrialMakerInfo.RefreshData + RefreshRole: rango (sprite+numero, RankEffect) y roles del maker (record_info.battle_bfs) en el RoleQueue del CorruptInfoCell
            if (mk != null) { var cic = mk.Find("CorruptInfoCell"); if (cic != null)
            {
                cic.gameObject.SetActive(true); var covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
                var mp = lv.player ?? new WbPlayerInner(); RecoveredTrialLoading.Fill(cic, mp.user, mp.rank_info, covers, false);
                var mroles = lv.record_info != null && lv.record_info.battle_bfs != null && lv.record_info.battle_bfs.Length > 0 ? new System.Collections.Generic.List<RecoveredServerRole>(lv.record_info.battle_bfs) : RecoveredVsLoading.RolesOf(new RecoveredBattlePlayer { user = mp.user });
                var rh = RecoveredVsLoading.Helper(fe, root.transform, lv.stage, 950); rh.StartCoroutine(rh.LoadRoles(cic.Find("RoleQueue"), mroles, null));
            } }
            RecoveredTrialEvaluate.Show(fe, lv); // EvaluationPart.ShowRatingDialog
            Debug.Log("[BBPC.Trial] TrialResult score=" + score + " estrellas(umbrales)=" + stars + " rating=" + rating);
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "ReturnButton"), () => { close(); fe.ShowMainRoom(); });
            // OKButton = siguiente nivel (b__14_1: TryUpdateStarsAndHighScore + GetNextLevelInfo); DisableOkButton (Button.enabled=false) si es el ultimo nivel o stars < 1.
            RecoveredTrialList.Level next = null; var all = RecoveredTrialList.LastLevels; if (all != null) for (int i = 0; i + 1 < all.Length; i++) if (all[i] != null && all[i].level_id == lv.level_id) next = all[i + 1];
            var okT = RecoveredShopDialogs.Find(tree, "OKButton"); if (okT != null) { var okTx = okT.GetComponentInChildren<Text>(true); if (okTx != null) okTx.text = RecoveredLocalization.Text("back_to_challenge_mode", "Next"); } // TrialResultPanel.Refresh: texto del OK = back_to_challenge_mode ("Next") sin condicion (el decompilado lo deja tras DisableOkButton) bool okOff = next == null || stars < 1;
            bool okOff = next == null || stars < 1;
            if (okOff && okT != null && okT.TryGetComponent<Button>(out var okB)) okB.enabled = false;
            else RecoveredShopDialogs.Wire(okT, () => { close(); RecoveredTrialBattle.Begin(fe, next); });
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "ReplayButton"), () => { close(); RecoveredTrialBattle.Begin(fe, lv); });
        }
    }
}
