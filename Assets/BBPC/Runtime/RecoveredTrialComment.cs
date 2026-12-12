using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    public sealed class TcEmoticon { public string eid; public SongImage cover; }
    public sealed class TcRow { public LbLeader player; public TcEmoticon emoticon; public string cursor_id; }
    public sealed class TcData { public int upvote, downvote; public bool has_reached_end; public TcRow[] emoticons; }
    public sealed class TcEnv { public int status; public TcData data; }

    // TrialCommentDialog (pack trialdialog e8e97c15): se abre con el RatingButton de SongInfoCanvas (fotos 05:35:36 -> 05:35:39). Ghidra DialogTool.ShowTrialCommentDialog(TrialLevelInfoViewModel) ->
    // GET /beatmusic/battle/trial/comment?season_id&level_id (LOG_NET_udp_V4_2 #587: {upvote,downvote,has_reached_end,emoticons[{player{user,rank_info,relation,active_ts},emoticon{eid,cover,asset,state,used_ts},cursor_id}]}).
    // Refresh: rankImageComponent/trialNameText/remainingTime (de la fila del nivel), UpvoteRate = up*100/(up+down) %, UpvoteCount, DownvoteCount; lista = TrialCommentCellView (OtherSide/MySide segun isMe, Creator si el autor es el jugador del trial):
    // BFCover (avatar), Name&Rank (NameBox + rango), ShowEmoticonComponent (sticker). El prefab de celda esta en el mismo bundle y no es raiz de pack: pack local 6c1d8e2f... (ver ORIGEN.txt).
    // Portado: paginacion (cursor_id), celdas LoadingCellView/NoMoreCellView, myPart "Author" solo si eres el creador. NO portado: enviar sticker (POST trial/comment, no se ejecuta), sticker animado del bundle `asset` (se usa el cover PNG).
    public sealed class RecoveredTrialComment : MonoBehaviour
    {
        public const string CellPack = "6c1d8e2f4a7b4c3d9e0f1a2b3c4d5e61";
        private RecoveredFrontend fe; private RecoveredUiTree dlg; private RecoveredCoverCache covers; private RecoveredTrialList.Level level; private RecoveredTrial.Entry entry; private readonly List<GameObject> built = new List<GameObject>();
        public static RecoveredTrialComment Current;

        public static void Open(RecoveredFrontend f, RecoveredTrialList.Level lv, RecoveredTrial.Entry e)
        {
            if (Current != null || lv == null) return;
            var go = new GameObject("BBPC.TrialComment"); go.transform.SetParent(f.transform, false);
            var c = go.AddComponent<RecoveredTrialComment>(); c.fe = f; c.level = lv; c.entry = e; Current = c;
            try { c.Build(); } catch (Exception ex) { Debug.LogWarning("[BBPC.Trial] comment: " + ex); Destroy(go); }
        }
        private void OnDestroy() { if (Current == this) Current = null; foreach (var b in built) if (b != null) Destroy(b); if (dlg != null && dlg.Root != null) Destroy(dlg.Root); }
        private static Transform F(Transform t, string name) { if (t == null) return null; foreach (Transform c in t) { if (c.name == name) return c; var d = F(c, name); if (d != null) return d; } return null; }
        private static void Txt(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) { x.supportRichText = true; x.text = v ?? ""; } }

        private void Build()
        {
            dlg = RecoveredRenameDialog.Build(fe, RecoveredTrial.DialogPack, "TrialCommentDialog", 940); if (dlg == null) throw new InvalidOperationException("escena ausente");
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            RecoveredRenameDialog.Wire(dlg.Find("CloseButton"), () => Destroy(gameObject));
            var root = dlg.Root.transform; var pl = level.player; var ri = pl != null ? pl.rank_info : null;
            var rg = F(root, "RankImageComponent"); if (rg != null && ri != null) RecoveredNameBox.ApplyRank(rg, ri.rank, ri.level, ri.rank_num);
            string pname = System.Text.RegularExpressions.Regex.Replace(pl != null && pl.user != null ? pl.user.screen_name ?? "" : "", "<[^>]+>", "");
            Txt(F(root, "TrialNameText"), RecoveredLocalization.Text("trial_of_sb", "Trial of _$$_").Replace("_$$_", pname));
            long now = fe.Services.CurrentServerTimestamp ?? 0;
            Txt(F(root, "RemainingTime"), RecoveredLocalization.Text("ends_in", "Ends in") + " " + RecoveredTimeText.RemainingString(entry.end_ts - now));
            Debug.Log("[BBPC.Trial] TrialCommentDialog abierto level=" + level.level_id);
            StartCoroutine(Load());
        }

        private IEnumerator Load()
        {
            string body = null; var q = new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() }, { "level_id", level.level_id } };
            yield return fe.Services.FetchObserved(RecoveredReadContracts.TrialComment, b => body = b, q);
            TcEnv env = null; try { if (body != null) env = SongCatalog.Read<TcEnv>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.Trial] comment ilegible: " + e.Message); }
            if (env == null || env.data == null) { Debug.LogWarning("[BBPC.Trial] comment sin datos"); RecoveredTipsDialog.ShowServerError(fe, fe.transform, null); yield break; }
            try { Apply(env.data); } catch (Exception e) { Debug.LogWarning("[BBPC.Trial] comment: " + e); }
        }

        private RectTransform content; private ScrollRect scrollRect; private RecoveredUiData cellPack; private UiScene cellScene; private float yOff; private bool reached, fetching; private string cursor, mineId, creatorId; private GameObject endCell; private const float RowH = 150f, EndH = 140f;
        private const string LoadingPack = "6c1d8e2f4a7b4c3d9e0f1a2b3c4d5e62", NoMorePack = "6c1d8e2f4a7b4c3d9e0f1a2b3c4d5e63"; // LoadingCellView / NoMoreCellView (loadingCellPrefab/noMoreCellPrefab de TrialCommentDialog, bundle trialdialog)

        private void Apply(TcData d)
        {
            var root = dlg.Root.transform; int tot = d.upvote + d.downvote;
            Txt(F(root, "UpvoteRate"), tot < 1 ? "" : Mathf.RoundToInt(d.upvote * 100f / tot) + "%"); Txt(F(root, "UpvoteCount"), d.upvote.ToString()); Txt(F(root, "DownvoteCount"), d.downvote.ToString());
            var scroll = F(root, "CommentScrollView"); content = F(F(scroll, "Viewport"), "Content") as RectTransform; if (content == null) return;
            cellPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = CellPack }); cellScene = cellPack != null ? Array.Find(cellPack.scenes, s => s.name == "TrialCommentCellView") : null; if (cellScene == null) { Debug.LogWarning("[BBPC.Trial] celda de comentario ausente"); return; }
            var cr = content; cr.anchorMin = new Vector2(0, 1); cr.anchorMax = new Vector2(1, 1); cr.pivot = new Vector2(0.5f, 1); cr.anchoredPosition = Vector2.zero;
            foreach (var g in content.GetComponentsInChildren<LayoutGroup>(true)) g.enabled = false;
            var sr = scroll.GetComponent<ScrollRect>(); scrollRect = sr; if (sr != null) { sr.content = cr; sr.horizontal = false; sr.vertical = true; sr.verticalNormalizedPosition = 1f; var vp = F(scroll, "Viewport"); if (sr.viewport == null && vp != null) sr.viewport = (RectTransform)vp; }
            mineId = fe.Services.Identity != null ? fe.Services.Identity.Auid : null; creatorId = level.player != null && level.player.user != null ? level.player.user.auid : null;
            // Refresh: myPart ("Author") solo si el jugador actual es el creador del trial (GetCurrentPlayerID == player.user.auid); EmoticonComponent.RefreshData(3,"trial_comment") y AddComment = POST trial/comment (no se ejecuta en pruebas)
            var au = F(root, "Author"); if (au != null) au.gameObject.SetActive(mineId != null && creatorId != null && mineId == creatorId);
            AddRows(d);
        }

        // AppendListAsync: GET trial/comment?level_id&cursor_id=<ultimo cursor_id> mientras !has_reached_end; el scroller muestra loadingCell al final y noMoreCell cuando has_reached_end.
        private void AddRows(TcData d)
        {
            var rows = d.emoticons ?? new TcRow[0]; var cr = content;
            if (endCell != null) { Destroy(endCell); endCell = null; yOff -= EndH; }
            for (int i = 0; i < rows.Length; i++)
            {
                var tree = RecoveredUiBuilder.Build(cellPack, cellScene, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); built.Add(tree.Root);
                var cell = tree.Find("TrialCommentCellView"); cell.transform.SetParent(content, false); cell.SetActive(true);
                var rt = (RectTransform)cell.transform; rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1); rt.anchoredPosition = new Vector2(0, -yOff); rt.sizeDelta = new Vector2(0, RowH); rt.localScale = Vector3.one; yOff += RowH;
                if (!string.IsNullOrEmpty(rows[i].cursor_id)) cursor = rows[i].cursor_id;
                var u = rows[i].player != null ? rows[i].player.user : null; bool me = u != null && mineId != null && u.auid == mineId; bool isCreator = u != null && creatorId != null && u.auid == creatorId;
                var other = cell.transform.Find("OtherSide"); var my = cell.transform.Find("MySide"); if (other != null) other.gameObject.SetActive(!me); if (my != null) my.gameObject.SetActive(me);
                var side = me ? my : other; if (side == null) continue;
                var cre = side.Find("Creator"); if (cre != null) cre.gameObject.SetActive(isCreator);
                Player(side, rows[i].player);
                var emo = F(side, "EmojiTransform"); var cv = rows[i].emoticon != null ? rows[i].emoticon.cover : null;
                if (emo != null && cv != null)
                {
                    var go = new GameObject("Sticker", typeof(RectTransform), typeof(RawImage)); var gr = (RectTransform)go.transform; gr.SetParent(emo, false); gr.anchorMin = Vector2.zero; gr.anchorMax = Vector2.one; gr.offsetMin = gr.offsetMax = Vector2.zero; gr.localScale = Vector3.one;
                    var b = go.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, cv, go.GetComponent<RawImage>(), null, true, true);
                }
            }
            reached = d.has_reached_end || rows.Length == 0;
            var ep = RecoveredUiPacks.Load(new RemoteSongFile { md5 = reached ? NoMorePack : LoadingPack }); var es = ep != null ? Array.Find(ep.scenes, s => s.name == (reached ? "NoMoreCellView" : "LoadingCellView")) : null;
            if (es != null)
            {
                var et = RecoveredUiBuilder.Build(ep, es, fe.transform, fe.PortraitCamera); et.Root.transform.SetParent(transform, false); built.Add(et.Root);
                var ec = et.Find(reached ? "NoMoreCellView" : "LoadingCellView"); ec.transform.SetParent(content, false); ec.SetActive(true); endCell = ec;
                var er = (RectTransform)ec.transform; er.anchorMin = new Vector2(0, 1); er.anchorMax = new Vector2(1, 1); er.pivot = new Vector2(0.5f, 1); er.anchoredPosition = new Vector2(0, -yOff); er.sizeDelta = new Vector2(0, EndH); er.localScale = Vector3.one; yOff += EndH;
            }
            cr.sizeDelta = new Vector2(0, yOff); fetching = false;
            Debug.Log("[BBPC.Trial] comentarios: filas=" + rows.Length + " up=" + d.upvote + " down=" + d.downvote + " fin=" + d.has_reached_end + " total_h=" + yOff);
        }

        private void Update()
        {
            if (scrollRect == null || reached || fetching || content == null || cursor == null) return;
            if (content.rect.height > ((RectTransform)scrollRect.viewport ?? (RectTransform)scrollRect.transform).rect.height && scrollRect.verticalNormalizedPosition <= 0.02f) { fetching = true; StartCoroutine(Append()); }
        }
        private IEnumerator Append()
        {
            string body = null; var q = new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() }, { "level_id", level.level_id }, { "cursor_id", cursor } };
            Debug.Log("[BBPC.Trial] AppendList GET trial/comment cursor_id=" + cursor);
            yield return fe.Services.FetchObserved(RecoveredReadContracts.TrialComment, b => body = b, q);
            TcEnv env = null; try { if (body != null) env = SongCatalog.Read<TcEnv>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.Trial] comment(append) ilegible: " + e.Message); }
            if (env == null || env.data == null) { fetching = false; cursor = null; yield break; }
            try { AddRows(env.data); } catch (Exception e) { Debug.LogWarning("[BBPC.Trial] comment(append): " + e); fetching = false; }
        }

        // Igual que GodLeaderboardCell/BFCoverComponent + NameRankComponent.
        private void Player(Transform side, LbLeader m)
        {
            var u = m != null ? m.user : null; if (u == null) return;
            var icon = F(side, "BFIcon");
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && u.avatar != null) { icon.gameObject.SetActive(true); var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; var bfc = F(side, "BFCover") as RectTransform; if (bfc != null) b.fitBox = bfc.rect.size; b.Bind(covers, u.avatar, raw, null, true, true); }
            var nr = F(side, "Name&Rank"); string gname = (m.guild != null ? m.guild.guild_name : null) ?? (u.guild != null ? u.guild.guild_name : null);
            if (nr != null)
            {
                RecoveredNameBox.Bind(F(nr, "NameBoxComponent"), covers, u.name_box, u.screen_name, gname, true);
                foreach (var ic in nr.GetComponentsInChildren<Image>(true)) if (ic.name == "Icon" && ic.sprite == null) ic.enabled = false;
                var rk = F(nr, "rankingText"); if (rk != null) rk.gameObject.SetActive(false); var fo = F(nr, "FriendOrEmoji"); if (fo != null) fo.gameObject.SetActive(false);
                var rg = F(nr, "RankImageComponent"); if (rg != null) RecoveredNameBox.ApplyRank(rg, m.rank_info != null ? m.rank_info.rank : 0, m.rank_info != null ? m.rank_info.level : 0, m.rank_info != null ? m.rank_info.rank_num : 0);
            }
        }
    }
}
