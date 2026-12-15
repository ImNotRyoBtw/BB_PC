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
            // EvaluationButtons (Ghidra): likeState 0/1/2 (None/Up/Down); clic = toggle (state != X ? X : 0). sprites[] del MonoBehaviour: [zan01,zan02,cai01,cai02]; estado 0: like=[0],dis=[2]; 1: like=[1],dis=[2]; 2: like=[0],dis=[3]. HasLikeValue(state!=0) habilita DoneButton (TrialEvaluateDialog.Init: canEva => Done no interactuable hasta votar).
            int vote = 0; var like = RecoveredShopDialogs.Find(tree, "LikeButton"); var dis = RecoveredShopDialogs.Find(tree, "DisLikeButton");
            var spr = RecoveredUiPacks.FieldSprites(pack, "EvaluationButtons", "EvaluationButtons", "sprites");
            var lImg = like != null ? like.Find("LImage") : null; var dImg = dis != null ? dis.Find("DImage") : null; Image li = lImg != null ? lImg.GetComponent<Image>() : null, di = dImg != null ? dImg.GetComponent<Image>() : null;
            var cpart = RecoveredShopDialogs.Find(tree, "CommentPart"); var done = RecoveredShopDialogs.Find(tree, "DoneButton"); var doneBtn = done != null ? done.GetComponent<Button>() : null;
            Action refresh = () =>
            {
                if (spr != null && spr.Length >= 4) { if (li != null) li.sprite = spr[vote == 1 ? 1 : 0]; if (di != null) di.sprite = spr[vote == 2 ? 3 : 2]; }
                if (doneBtn != null) doneBtn.interactable = vote != 0; // b__7_1(enable): CommentPart.SetActive(enable) + Done.interactable = enable
                if (cpart != null) cpart.gameObject.SetActive(vote != 0);
            };
            refresh();
            RecoveredShopDialogs.Wire(like, () => { vote = vote != 1 ? 1 : 0; refresh(); });
            RecoveredShopDialogs.Wire(dis, () => { vote = vote != 2 ? 2 : 0; refresh(); });
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } };
            RecoveredShopDialogs.Wire(done, () =>
            {
                // PostTrialCommentAsync: {client_id,level_id,type,eid,vote_type?} (vote_type solo si HasValue; TrialVoteType Up=1 Down=2). DRY-RUN.
                Debug.Log("[BBPC.Trial] Evaluate Done level=" + lv.level_id + " vote_type=" + (vote == 0 ? "(sin valor)" : vote.ToString()) + " -> POST /beatmusic/battle/trial/comment (DRY-RUN, no enviado); UpdateRating local");
                if (vote == 1) lv.upvote++; else if (vote == 2) lv.downvote++; // TrialLevelInfoViewModel.UpdateRating(TrialVoteType)
                close();
            });
            Debug.Log("[BBPC.Trial] TrialEvaluateDialog mostrado");
        }
    }
}
