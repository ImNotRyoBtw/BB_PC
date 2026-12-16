using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Lista de niveles del Trial (TrialPlayerSongListView, escena TrialPrepare = level32: ChooseSong + TrialLevelCellView de sharedassets32).
    // GET battle/trial/list?season_id&trial_id (LOG_NET_v3 #153). Cada celda: ID romano, "Trial of {player}", dificultad, covers de battle_bfs, estados Passed/Current/Locked, Enter/Retry.
    // Original: clic en celda -> TrialSongInfoView (SongInfoCanvas, "Accept Trial") -> TrialGameManager; aqui Enter salta directo a la partida (SongInfo NO portado).
    public sealed class RecoveredTrialList : MonoBehaviour
    {
        public class Rec { public string process_id; public int[] scores; public RecoveredServerRole[] battle_bfs; }
        public class Level { public string level_id; public SongMetadata stage; public WbPlayerInner player; public Rec record_info; public int stars, high_score, upvote, downvote; public RecoveredTrial.Reward[][] progress_rewards; public RecoveredTrial.Reward[] rewards; public SkillEffect[] skill_effects; }
        public class SkillEffect { public int type; public string eff_id; public RemoteSongFile animation; } // TrialSkillEffectModel (TrialRoleAsset.LoadWinAsset: eff_id -> bundle de kill-effect)
        public class Data { public Level[] levels; }
        public class Env { public int status; public Data data; }

        public static RecoveredTrialList Current { get; private set; }
        public static string SimFile; public static Level[] LastLevels; // niveles del ultimo trial/list (para OK = siguiente nivel en el resultado)
        private RecoveredFrontend fe; private RecoveredTrial.Entry entry; private RecoveredUiTree tree; private Level[] levels; private RecoveredCoverCache covers;

        public static void Open(RecoveredFrontend f, RecoveredTrial.Entry e)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.TrialList"); go.transform.SetParent(f.transform, false);
            var c = go.AddComponent<RecoveredTrialList>(); c.fe = f; c.entry = e; Current = c; c.StartCoroutine(c.Run());
        }

        private IEnumerator Run()
        {
            string body = null;
            if (!string.IsNullOrEmpty(SimFile)) body = System.IO.File.ReadAllText(SimFile);
            else yield return fe.Services.FetchObserved(RecoveredReadContracts.TrialList, v => body = v, new System.Collections.Generic.Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() }, { "trial_id", entry.trial_id } });
            Env env = null; if (body != null) { try { env = SongCatalog.Read<Env>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.Trial] list parse: " + e.Message); } }
            if (env == null || env.data == null || env.data.levels == null) { Debug.LogWarning("[BBPC.Trial] trial/list sin datos"); Close(); yield break; }
            levels = env.data.levels; LastLevels = levels; Debug.Log("[BBPC.Trial] trial/list niveles=" + levels.Length + " finish=" + entry.finish + "/" + entry.target);
            try { Build(); } catch (Exception e) { Debug.LogWarning("[BBPC.Trial] lista fallo: " + e); Close(); }
        }

        private static string Roman(int n) { string[] r = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" }; return n >= 0 && n < r.Length ? r[n] : n.ToString(); }
        private static void Txt(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; }

        private void Build()
        {
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredTrial.ListPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "ChooseSong") : null; if (sc == null) throw new InvalidOperationException("ChooseSong ausente: " + RecoveredUiPacks.LastError);
            tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one; RecoveredShopDialogs.Layer(root, 900);
            long now = fe.Services.CurrentServerTimestamp ?? 0;
            // RemainingTime: "ends_in" + tiempo restante (TrialPlayerSongListView).
            foreach (var kv in tree.Objects) if (kv.Value != null && kv.Value.name == "RemainingTime") Txt(kv.Value.transform, RecoveredLocalization.Text("ends_in", "Ends in") + " " + RecoveredTimeText.RemainingString(entry.end_ts - now));
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(tree, "CloseButton"), Close);
            var content = RecoveredShopDialogs.Find(tree, "Content"); if (content == null) throw new InvalidOperationException("Content ausente");
            var cp = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredTrial.CellPack }); var cs = Array.Find(cp.scenes, x => x.name == "TrialLevelCellView");
            float y = 0f; var rt = (RectTransform)content; float curTop = 0f, curBottom = 0f;
            // TrialChooseSongView: nivel X arriba, I abajo (foto 05:34:38/40); header ("Finish Trial N to Unlock" + premios) sobre el nivel actual; isTop = dataIndex == ultimo nivel (oculta el texto).
            for (int d = 0; d < levels.Length; d++)
            {
                int i = levels.Length - 1 - d;
                var cell = RecoveredUiBuilder.Build(cp, cs, content, fe.PortraitCamera); var cr = (RectTransform)cell.Root.transform; cell.Root.SetActive(true);
                bool hdrOn = i == entry.finish; float h = hdrOn ? 524f : 324f;
                cr.anchorMin = new Vector2(0, 1); cr.anchorMax = new Vector2(1, 1); cr.pivot = new Vector2(0.5f, 1); cr.offsetMin = new Vector2(0, -(y + h)); cr.offsetMax = new Vector2(0, -y); cr.localScale = Vector3.one;
                BindCell(cell, levels[i], i, hdrOn); if (hdrOn) { curTop = y; curBottom = y + h; } y += h;
            }
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, y);
            StartCoroutine(ScrollToCurrent(rt, curBottom, y)); // GetScrollPositionForDataIndex(nivel actual)
            // CompletedParent (FinishAll + premios): solo con todos los niveles superados (finish >= target).
            var done = RecoveredShopDialogs.Find(tree, "CompletedParent"); if (done != null) done.gameObject.SetActive(entry.finish >= entry.target);
            Debug.Log("[BBPC.Trial] Tracker battle_mode/god_trial_list/show; lista construida");
        }

        private void BindCell(RecoveredUiTree cell, Level lv, int i, bool hdrOn)
        {
            var r = cell.Root.transform; var main = RecoveredShopDialogs.Find(cell, "Main"); var c = RecoveredShopDialogs.Find(cell, "Content"); // Build devuelve un contenedor; el prefab es su hijo
            var inner = r.childCount > 0 ? (RectTransform)r.GetChild(0) : null; if (inner != null) { inner.anchorMin = Vector2.zero; inner.anchorMax = Vector2.one; inner.offsetMin = inner.offsetMax = Vector2.zero; }
            // TrialLevelCellHeaderView.Refresh: cabecera solo en la primera celda (premios restantes); UnlockInfo oculto.
            var hdr = RecoveredShopDialogs.Find(cell, "TrialLevelCellViewHeader"); if (hdr != null) hdr.gameObject.SetActive(hdrOn);
            var hb = RecoveredShopDialogs.Find(cell, "TrialLevelCellViewHeaderBottom"); if (hb != null) hb.gameObject.SetActive(false);
            if (hdrOn && hdr != null)
            { // TrialLevelCellHeaderView.Refresh(index, model, isTop): UnlockInfo = "trial_list_finish_to_unlock"(IntToRoman(index+1)) oculto si isTop (ultimo nivel); premios = Rewards + ProgressRewards (MergeByQuantityIgnoreRefer)
                var ui = hdr.Find("Parent/UnlockInfo"); if (ui != null) { ui.gameObject.SetActive(i != levels.Length - 1); Txt(ui, RecoveredLocalization.Text("trial_list_finish_to_unlock", "Finish <color=#FF0000>Trial _$$_</color> to Unlock").Replace("_$$_", Roman(i + 1))); if (ui.TryGetComponent<Text>(out var ut)) ut.supportRichText = true; }
                var flat = new System.Collections.Generic.List<RecoveredTrial.Reward>();
                System.Action<RecoveredTrial.Reward> add = r0 => { if (r0 == null) return; var m0 = flat.Find(x => x.type == r0.type); if (m0 != null) m0.quantity += r0.quantity; else flat.Add(new RecoveredTrial.Reward { type = r0.type, quantity = r0.quantity }); };
                if (lv.rewards != null) foreach (var r0 in lv.rewards) add(r0); if (lv.progress_rewards != null) foreach (var g in lv.progress_rewards) if (g != null) foreach (var r0 in g) add(r0);
                var rp = hdr.Find("Parent/Rewards/RewardParent"); if (rp != null) RecoveredTrial.FillRewards(fe, rp.gameObject, flat.ToArray(), true); // prefab TrialRewardSmall (foto: gema + xN inline)
            }
            { var rgc = RecoveredShopDialogs.Find(cell, "RankImageComponent"); var pri = lv.player != null ? lv.player.rank_info : null; if (rgc != null && pri != null) RecoveredNameBox.ApplyRank(rgc, pri.rank, pri.level, pri.rank_num); } // TrialLevelCellView.Refresh: rankImage.RefreshRank(player.rank_info)
            bool passed = i < entry.finish, current = i == entry.finish, locked = i > entry.finish;
            foreach (var n in new[] { "Passed", "Locked", "Current" }) { var t = main != null ? main.Find(n) : null; if (t != null) t.gameObject.SetActive(n == "Passed" ? passed : n == "Locked" ? locked : current); }
            // LockMask (Canvas) contiene Mask/Chain (solo bloqueado) y CurrentMark (flecha blanca, solo el nivel actual: foto 05:34:38)
            var lm = main != null ? main.Find("LockMask") : null; if (lm != null) { lm.gameObject.SetActive(locked || current); foreach (var cn in new[] { "Mask", "Chain" }) { var ct = lm.Find(cn); if (ct != null) ct.gameObject.SetActive(locked); } var cm = lm.Find("CurrentMark"); if (cm != null) cm.gameObject.SetActive(current); }
            if (c == null) { Debug.LogWarning("[BBPC.Trial] celda sin Content"); return; }
            Txt(c.Find("ID"), Roman(i + 1));
            string pname = lv.player != null && lv.player.user != null ? lv.player.user.screen_name : ""; Txt(c.Find("Title"), RecoveredLocalization.Text("trial_of_sb", "Trial of _$$_").Replace("_$$_", StripTags(pname)));
            Txt(c.Find("DifficultyText"), RecoveredDifficultyStyles.Label(lv.stage.CurrentDifficulty));
            var play = c.Find("ButtonPlay"); var retry = c.Find("ButtonRetry");
            if (play != null) play.gameObject.SetActive(current); if (retry != null) retry.gameObject.SetActive(passed);
            var lvc = lv; if (play != null) RecoveredShopDialogs.Wire(play, () => Play(lvc)); if (retry != null) RecoveredShopDialogs.Wire(retry, () => Play(lvc));
            // RoleCoverQueue: Single / Double / Triple segun el numero de BF de la grabacion.
            var q = c.Find("RoleCoverQueue"); var bfs = lv.record_info != null ? lv.record_info.battle_bfs : null;
            if (q != null && bfs != null)
            {
                string[] kinds = { "Single", "Double", "Triple" }; int idx = Math.Max(0, Math.Min(2, bfs.Length - 1)); int k = 0;
                foreach (var kn in kinds) { var t = q.Find(kn); if (t != null) t.gameObject.SetActive(kn == kinds[idx]); }
                var sel = q.Find(kinds[idx]); if (sel != null) foreach (Transform p in sel) { if (k >= bfs.Length) break; var img = p.Find("Image"); if (img != null && img.TryGetComponent<RawImage>(out var raw) && bfs[k] != null && bfs[k].icon != null) RecoveredVisibleBind.Defer(img.gameObject, covers, bfs[k].icon, raw); k++; }
                var li = q.Find("LoadingIndicator"); if (li != null) li.gameObject.SetActive(false);
            }
            var rq = c.Find("RoleQueue"); if (rq != null) rq.gameObject.SetActive(false); // RoleQueue = BF animados (RoleQueue.RefreshAnimators): no portado
        }

        private IEnumerator ScrollToCurrent(RectTransform content, float curBottom, float total)
        {
            yield return null; yield return null;
            if (content == null) yield break; var vp = content.parent as RectTransform; if (vp == null) yield break;
            float vh = vp.rect.height; if (total <= vh) yield break; // deja el nivel actual visible al fondo de la vista (foto: I abajo)
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Clamp(curBottom - vh, 0f, total - vh));
        }

        private static string StripTags(string s) { return System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]+>", ""); }

        private void Play(Level lv)
        {
            Debug.Log("[BBPC.Trial] Tracker battle_mode/god_trial_list/click_trial level=" + lv.level_id + " sid=" + lv.stage.sid + " aid=" + lv.stage.aid + " process=" + (lv.record_info != null ? lv.record_info.process_id : "-"));
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            ShowInfo(lv);
        }

        // TrialSongInfoView (SongInfoCanvas): cancion, "Trial of X" + rating, premios por estrella, mejor puntuacion y PlayButton ("Accept Trial") -> TrialGameManager.
        private RecoveredUiTree info; private Level infoLevel;
        // Driver de pruebas: abrir la lista real, entrar a un nivel y aceptar.
        public static void DebugOpenReal(RecoveredFrontend f) { var e = RecoveredTrial.FromSeason(f); if (e == null) { Debug.Log("[BBPC.Trial] sin trial en season"); return; } Open(f, e); }
        public static void DebugEnter(int idx) { if (Current != null && Current.levels != null && idx >= 0 && idx < Current.levels.Length) Current.Play(Current.levels[idx]); else Debug.Log("[BBPC.Trial] DebugEnter sin lista"); }
        public static void DebugAccept() { var c = Current; if (c != null && c.infoLevel != null) { var l = c.infoLevel; if (c.info != null && c.info.Root != null) Destroy(c.info.Root); var f = c.fe; c.Close(); RecoveredTrialBattle.Begin(f, l); } else Debug.Log("[BBPC.Trial] DebugAccept sin SongInfo"); }
        private void ShowInfo(Level lv)
        {
            if (info != null && info.Root != null) Destroy(info.Root); infoLevel = lv;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredTrial.ListPack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "SongInfoCanvas") : null;
            if (sc == null) { Debug.LogWarning("[BBPC.Trial] SongInfoCanvas ausente"); Close(); RecoveredTrialBattle.Begin(fe, lv); return; }
            info = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); var root = info.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one; RecoveredShopDialogs.Layer(root, 920);
            long now = fe.Services.CurrentServerTimestamp ?? 0;
            Action<string, string> txt = (n, v) => { var t = RecoveredShopDialogs.Find(info, n); if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; };
            txt("RemainingTime", RecoveredLocalization.Text("ends_in", "Ends in") + " " + RecoveredTimeText.RemainingString(entry.end_ts - now));
            string pname = StripTags(lv.player != null && lv.player.user != null ? lv.player.user.screen_name : "");
            txt("TrialNameText", RecoveredLocalization.Text("trial_of_sb", "Trial of _$$_").Replace("_$$_", pname));
            { var rgi = RecoveredShopDialogs.Find(info, "RankImageComponent"); var pri = lv.player != null ? lv.player.rank_info : null; if (rgi != null && pri != null) RecoveredNameBox.ApplyRank(rgi, pri.rank, pri.level, pri.rank_num); } // TrialSongInfoView.rankImageComponent (foto: halo 349)
            int up = lv.upvote, down = lv.downvote; txt("RatingText", up + down < 1 ? "" : Mathf.RoundToInt(up * 100f / (up + down)) + "%");
            var cell = RecoveredShopDialogs.Find(info, "VSSongCell");
            if (cell != null) { Action<string, string> st = (n, v) => { var t = cell.Find(n); if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; }; st("SongText", lv.stage.title); st("ArtistText", lv.stage.artist); st("DifficultyText", RecoveredDifficultyStyles.Label(lv.stage.CurrentDifficulty)); }
            bool done = lv.stars > 0 || lv.high_score > 0; var comp = RecoveredShopDialogs.Find(info, "Completed"); var prog = RecoveredShopDialogs.Find(info, "Progressing"); if (comp != null) comp.gameObject.SetActive(done); if (prog != null) prog.gameObject.SetActive(!done);
            if (prog != null && lv.record_info != null) { try { var pv = prog.Find("TrialPlayerProgressView"); RecoveredTrialProgress.Refresh(fe, pv, lv.record_info.scores, lv.high_score, lv.record_info.battle_bfs != null && lv.record_info.battle_bfs.Length > 0 ? lv.record_info.battle_bfs[0] : null); } catch (Exception e) { Debug.LogWarning("[BBPC.Trial] progreso SongInfo: " + e.Message); } } // TrialSongInfoProgressingView.Refresh (current = highScore)
            txt("HighScore", RecoveredLocalization.Text("trial_info_current_high_score", "High Score: _$$_").Replace("_$$_", lv.high_score.ToString()));
            var rw = RecoveredShopDialogs.Find(info, "Rewards"); if (rw != null && lv.progress_rewards != null) { var flat = new System.Collections.Generic.List<RecoveredTrial.Reward>(); foreach (var g in lv.progress_rewards) if (g != null) foreach (var r0 in g) { var m0 = flat.Find(x => x.type == r0.type); if (m0 != null) m0.quantity += r0.quantity; else flat.Add(new RecoveredTrial.Reward { type = r0.type, quantity = r0.quantity }); } /* foto 05:35:36: 3 x 50 -> "x150" (una por tipo) */ RecoveredTrial.FillRewards(fe, rw.gameObject, flat.ToArray(), true); }
            var bp = RecoveredShopDialogs.Find(info, "BlessRewardParent"); if (bp != null) { bool hasGift = lv.rewards != null && lv.rewards.Length > 0; bp.gameObject.SetActive(hasGift); if (hasGift) { var bt = bp.Find("Text (2)"); if (bt != null && bt.TryGetComponent<Text>(out var btx)) btx.text = RecoveredLocalization.Text("trial_blessing_reward", "God Gift:"); var brp = bp.Find("RewardParent"); if (brp != null) RecoveredTrial.FillRewards(fe, brp.gameObject, lv.rewards, true); } } // "God Gift:" = level.rewards (trial/list LOG_NET_udp_V4_2 #484: [{1,100},{8,1},{4,1}])
            var lvc = lv;
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(info, "PlayButton"), () => { Debug.Log("[BBPC.Trial] Tracker click_play (Accept Trial) level=" + lvc.level_id); RecoveredSoundManager.PlayOneShot("SE_Tap"); if (info != null && info.Root != null) Destroy(info.Root); Close(); RecoveredTrialBattle.Begin(fe, lvc); });
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(info, "CloseButton"), () => { if (info != null && info.Root != null) Destroy(info.Root); });
            RecoveredShopDialogs.Wire(RecoveredShopDialogs.Find(info, "RatingButton"), () => { Debug.Log("[BBPC.Trial] click RatingButton -> DialogTool.ShowTrialCommentDialog (GET battle/trial/comment) level=" + lvc.level_id); RecoveredSoundManager.PlayOneShot("SE_Tap"); RecoveredTrialComment.Open(fe, lvc, entry); });
            Debug.Log("[BBPC.Trial] SongInfo level=" + lv.level_id + " done=" + done);
        }
        private void Close() { if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); } Current = null; Destroy(gameObject); }
    }
}
