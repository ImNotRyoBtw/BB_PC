using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // TrialEvaluateDialog (pack trialdialog): LikeButton / DisLikeButton + comentario (emoticono) + DoneButton. EvaluationPart.ShowRatingDialog lo abre desde TrialResult.
    // POST battle/trial/comment en DRY-RUN: body real = {"client_id","level_id","type":3,"eid","vote_type":2} (LOG_NET_v3 #222, con sticker). Sin evidencia: valor de vote_type para dislike y sin emoticono -> no se envia nada.
    // NO portado: EmoticonComponent (lista de stickers). TrialCommentDialog: ver RecoveredTrialComment.cs (GET trial/comment en LOG_NET_udp_V4_2 #587).
    public static class RecoveredTrialEvaluate
    {
        public static void Show(RecoveredFrontend fe, RecoveredTrialList.Level lv)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredTrial.DialogPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "TrialEvaluateDialog") : null;
            if (sc == null) { Debug.LogWarning("[BBPC.Trial] TrialEvaluateDialog ausente"); return; }
            var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one; RecoveredShopDialogs.Layer(root, 980);
            string pname = System.Text.RegularExpressions.Regex.Replace(lv.player != null && lv.player.user != null ? lv.player.user.screen_name ?? "" : "", "<[^>]+>", "");
            var title = RecoveredShopDialogs.Find(tree, "TitleText"); if (title != null && title.TryGetComponent<Text>(out var tt)) tt.text = RecoveredLocalization.Text("trial_of_sb", "Trial of _$$_").Replace("_$$_", pname);
            int vote = 0; var like = RecoveredShopDialogs.Find(tree, "LikeButton"); var dis = RecoveredShopDialogs.Find(tree, "DisLikeButton");
            Action<Transform, bool> mark = (t, on) => { if (t == null) return; foreach (var g in t.GetComponentsInChildren<Graphic>(true)) g.color = on ? Color.white : new Color(0.6f, 0.6f, 0.6f, 1f); };
            mark(like, false); mark(dis, false);
            RecoveredShopDialogs.Wire(like, () => { vote = 1; mark(like, true); mark(dis, false); });
            RecoveredShopDialogs.Wire(dis, () => { vote = 2; mark(dis, true); mark(like, false); });
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "DoneButton"), () =>
            {
                Debug.Log("[BBPC.Trial] Evaluate Done level=" + lv.level_id + " voto=" + (vote == 1 ? "like" : vote == 2 ? "dislike" : "ninguno") + " -> POST /beatmusic/battle/trial/comment (DRY-RUN, no enviado; vote_type sin evidencia salvo el POST con sticker)");
                close();
            });
            Debug.Log("[BBPC.Trial] TrialEvaluateDialog mostrado");
        }
    }
}
