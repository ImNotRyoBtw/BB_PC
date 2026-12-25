using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // BossFightRoomEnd (level16 de data.unity3d = BossFightRoomEndPresenter, pack b055f1a0 generado con tools\uipack\level_to_pack.py level16 Canvas). Reutiliza los tipos de 1131 de WorldBoss (WbEnd/WbScore/WbReward).
    // Ghidra BossFightRoomEndPresenter: Init -> SavePlayerLikeInfo -> DealDummyLikes -> Deal -> RefreshScoreImpl (3 celdas PlayerResultFirst/Second/Third por rank) -> DealRewards -> ShowResultEffect -> ShowSummonReward -> GoToNextGame.
    // Premios: filas MissionDiamondCell (in-scene, plantilla apagada) con el texto de app_config/dynamic boss_fight_reward y MissionDiamondCellRewards (prefab de sharedassets16, tomado del pack de WorldBoss b055f18a).
    // Animator Clear/Lighting: anim.json de level16 (AttachAnims); WinParticleEffect portado (PlayEffect). NO portado: ShowSummonReward (reward type 12: DialogTool.ShowSummonRewardDialog, SummonRewardDialog del pack d652b8af con la RewardModel type 15; sin ejemplo visual), emoticonos y boton de amigo/like por WS, TryShowPassiveAD, textura de like (sprite liked1).
    public sealed class BossFightRoomEnd : MonoBehaviour
    {
        public const string Pack = "b055f1a01d2e3a4b5c6d7e8f9a0b1c2d", WbPack = RecoveredWorldBossRoomEnd.Pack;
        private const int CanvasOrder = 150;

        private RecoveredFrontend fe; private RecoveredUiData pack, wbPack; private RecoveredCoverCache covers; private RecoveredVsLoading helper;
        private readonly List<RecoveredUiTree> trees = new List<RecoveredUiTree>(); private Transform root; private WbPlayer[] room; private WbPlayer self; private SongMetadata stage; private WbWinCondition[] conds; private WbEnd end;
        private readonly Transform[] podium = new Transform[3]; private readonly int[] podiumRank = new int[3]; private Transform podiumSelf;
        private bool hasWon, going, alive = true; private Action onOk;

        public static BossFightRoomEnd Show(RecoveredFrontend fe, WbPlayer[] room, WbPlayer self, SongMetadata stage, BfBoss boss, WbWinCondition[] conds, WbEnd end, Action onOk)
        {
            var r = new GameObject("BossFightRoomEnd").AddComponent<BossFightRoomEnd>(); r.transform.SetParent(fe.transform, false);
            try { r.Build(fe, room, self, stage, boss, conds, end, onOk); } catch (Exception e) { Debug.LogWarning("[BBPC.BossEnd] " + e); }
            return r;
        }

        private static Transform F(Transform t, string name) { if (t == null) return null; foreach (Transform c in t) { if (c.name == name) return c; var d = F(c, name); if (d != null) return d; } return null; }
        private Transform P(string path) { var t = root; foreach (var s in path.Split('/')) { if (t == null) return null; t = t.Find(s); } return t; }
        private static void Txt(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; }
        private static void On(Transform t, bool on) { if (t != null) t.gameObject.SetActive(on); }

        private GameObject BuildPrefab(RecoveredUiData pk, string scene, Transform parent)
        {
            var sc = Array.Find(pk.scenes, s => s.name == scene); if (sc == null) throw new InvalidOperationException("escena " + scene + " ausente");
            var tree = RecoveredUiBuilder.Build(pk, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); trees.Add(tree);
            var go = tree.Find(scene); go.transform.SetParent(parent, false); return go;
        }

        private void Build(RecoveredFrontend frontend, WbPlayer[] pl, WbPlayer me, SongMetadata st, BfBoss boss, WbWinCondition[] cd, WbEnd e, Action ok)
        {
            fe = frontend; room = pl; self = me; stage = st; conds = cd; end = e; onOk = ok;
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) throw new InvalidOperationException(RecoveredUiPacks.LastError);
            wbPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = WbPack });
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            var sc = Array.Find(pack.scenes, s => s.name == "Canvas"); var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); trees.Add(tree);
            var cgo = tree.Find("Canvas"); cgo.transform.SetParent(tree.Root.transform, false); root = cgo.transform;
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = CanvasOrder;
            var r = (RectTransform)root; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            RecoveredBossFight.AttachAnims(tree, RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack)), pack); // anim.json de level16 (Result/ResultLighting/Omega/ball), level_anim_multiroot.py level16 Canvas
            helper = RecoveredVsLoading.Helper(fe, transform, stage, CanvasOrder);
            Debug.Log("[BBPC.BossEnd] Tracker battle_mode/boss_fight_end/enter");
            On(P("Content/BlackMask"), true);
            hasWon = false; if (end.condition_meet != null) foreach (var c in end.condition_meet) if (c == 1) hasWon = true; // WinConditionSummary: condition_meet.Any(x == 1)
            var frp = P("Content/FightResultPart");
            foreach (var n in new[] { "Clear", "Lighting", "FailI" }) On(frp != null ? frp.Find(n) : null, false); // FightResultPart.Awake 0x2AFEA1C: aparecen al final (ShowResultEffect)
            string ct = ""; if (conds != null) for (int i = 0; i < conds.Length; i++) if (conds[i] != null) ct += (i > 0 ? "\n" : "") + RecoveredLocalization.Text("win_condition_type_" + conds[i].type, "").Replace("_$$_", conds[i].value.ToString());
            Txt(frp != null ? frp.Find("ConditionText") : null, ct);
            RefreshSongInfo(frp != null ? frp.Find("VSSongCell") : null, boss);
            RefreshScore(); InitPodium(); RefreshRewards(); RecoveredRelicUsage.UpdateRelics(fe, end.relics);
            var okb = P("Content/OKButton"); if (okb != null)
            {
                Txt(okb.Find("OKText"), RecoveredLocalization.Text("ok", "OK")); On(okb.Find("LoadingIndicator"), false);
                if (okb.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.AddListener(OnOk); }
            }
            var pt = P("Content/Particals"); if (pt != null) foreach (Transform w in pt) w.gameObject.SetActive(false);
            DealDummyLikes(); RecoveredSoundManager.PlayBGM(); // BossFightRoomEndPresenter.Start 0x26CCD2C
            Debug.Log("[BBPC.BossEnd] escena montada hasWon=" + hasWon + " scores=" + (end.scores != null ? end.scores.Length : 0) + " rewards=" + (end.rewards != null ? end.rewards.Length : 0));
        }

        // VSSongCell.RefreshData: titulo/artista/dificultad/portada del stage. En BossFight la portada es la del jefe (stage.cover = bossfight_s28_superray.png, foto 05:42:13).
        private void RefreshSongInfo(Transform t, BfBoss boss)
        {
            if (t == null || stage == null) return;
            Txt(t.Find("SongText"), stage.title); Txt(t.Find("ArtistText"), stage.artist);
            var d = t.Find("DifficultyText"); if (d != null && d.TryGetComponent<Text>(out var dt)) { d.gameObject.SetActive(true); RecoveredDifficultyStyles.ApplyLabel(dt, stage.CurrentDifficulty); }
            var bd = t.Find("BorderImage"); RecoveredDifficultyStyle ds;
            if (bd != null && bd.TryGetComponent<Image>(out var bi) && RecoveredDifficultyStyles.TryGet(stage.CurrentDifficulty, out ds)) { var spr = RecoveredUiBuilder.Asset<Sprite>(RecoveredDifficultyStyles.Data, ds.resourceId); if (spr != null) bi.sprite = spr; }
            var cover = t.Find("CoverIcon");
            if (cover != null && stage.cover != null && cover.TryGetComponent<RawImage>(out var raw)) { cover.gameObject.SetActive(true); var b = cover.GetComponent<RecoveredCoverBinding>() ?? cover.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, stage.cover, raw, null); }
        }

        // RefreshScoreImpl: scores por rank -> PlayerResultFirst (1), Second (2), Third (3) (foto 05:42:13: 2.o izquierda, 1.o centro, 3.o derecha; el orden lo da el HorizontalLayoutGroup del prefab).
        private void RefreshScore()
        {
            var pr = P("Content/PlayerResult"); string[] names = { "PlayerResultFirst", "PlayerResultSecond", "PlayerResultThird" };
            foreach (var n in names) On(pr != null ? pr.Find(n) : null, false);
            if (pr == null || end.scores == null) return;
            string selfId = self != null && self.player != null && self.player.user != null ? self.player.user.player_id : null;
            foreach (var sc in end.scores)
            {
                if (sc.rank < 1 || sc.rank > 3) continue;
                int slot = sc.rank - 1; while (slot < 2 && podium[slot] != null) slot++; // RefreshScorePart 0x26CD658: con empate usa la celda siguiente libre
                var cell = pr.Find(names[slot]); if (cell == null) continue; cell.gameObject.SetActive(true); podium[slot] = cell; podiumRank[slot] = sc.rank;
                if (sc.rank - 1 != slot) CopyRank(pr.Find(names[sc.rank - 1]), cell);
                WbPlayer pl = null; foreach (var p in room) if (p != null && p.player != null && p.player.user != null && p.player.user.player_id == sc.player_id) pl = p;
                RefreshCell(cell, sc, pl, sc.player_id == selfId);
            }
        }

        // PlayerResultComponent.RefreshRank 0x2B01210: fondo, tira superior y numero segun el puesto (los sprites de cada puesto estan en su celda del prefab)
        private static void CopyRank(Transform from, Transform to)
        {
            if (from == null) return;
            foreach (var n in new[] { "", "TopImage", "RankingImage" }) { var a = n == "" ? from : F(from, n); var b = n == "" ? to : F(to, n); if (a == null || b == null) continue; if (a.TryGetComponent<Image>(out var ia) && b.TryGetComponent<Image>(out var ib)) ib.sprite = ia.sprite; b.localScale = a.localScale; }
        }

        private void RefreshCell(Transform c, WbScore sc, WbPlayer pl, bool isSelf)
        {
            Txt(F(c, "ScoreText"), sc.score.ToString()); Txt(F(c, "PerfectScoreText"), sc.perfect.ToString()); Txt(F(c, "GreatScoreText"), sc.great.ToString()); Txt(F(c, "GoodScoreText"), sc.good.ToString()); Txt(F(c, "MissScoreText"), sc.miss.ToString());
            string[] hn = { "PerfectScoreText", "GreatScoreText", "GoodScoreText", "MissScoreText" }; // PlayerResultComponent.Refresh: hitResultImages[i].sprite = SceneConfig.result[i].cover (variante ui_config del usuario)
            for (int hi = 0; hi < 4; hi++) { var ht = F(c, hn[hi]); var cv = RecoveredUiConfig.ResultCover(hi); if (ht != null && ht.parent != null && cv != null && ht.parent.TryGetComponent<Image>(out var him)) him.sprite = cv; }
            var like = F(c, "LikeButton"); On(like, false); if (isSelf) podiumSelf = c; // InitUI 0x2B00970 lo apaga; ShowResultAnimation lo enciende si no es propio
            if (like != null && like.TryGetComponent<Button>(out var lb)) { lb.interactable = true; var b = lb; lb.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Like_Tap"); Debug.Log("[BBPC.BossEnd] Tracker click_like -> " + (pl != null && pl.player != null && pl.player.user != null ? pl.player.user.screen_name : "?") + " (emoticono WS no enviado)"); b.interactable = false; }); }
            On(F(c, "YouImage"), isSelf);
            if (pl == null || pl.player == null || pl.player.user == null) { Debug.LogWarning("[BBPC.BossEnd] jugador " + sc.player_id + " no esta en la sala"); return; }
            var u = pl.player.user; var rk = pl.player.rank_info; string guild = u.guild != null ? u.guild.guild_name : null;
            RecoveredNameBox.Bind(F(c, "NameBoxComponent"), covers, u.name_box, u.screen_name, guild, false);
            var rank = F(c, "RankImageComponent"); var eff = F(c, "RankEffectController");
            if (rk != null) { RecoveredNameBox.ApplyRank(rank, rk.rank, rk.level, rk.rank_num); if (eff != null && rk.rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(eff, rk.rank, 80f); } catch (Exception e) { Debug.LogWarning("[BBPC.BossEnd] RankEffect: " + e.Message); } } }
            var foe = F(c, "FriendOrEmoji"); On(foe, false); // boton amigo/emoji: no portado en esta pantalla
            var queue = F(c, "RoleQueue"); var yi = F(c, "YouImage");
            if (queue != null) { var bp = new RecoveredBattlePlayer { user = u, rank_info = rk }; helper.StartCoroutine(helper.LoadRoles(queue, RecoveredVsLoading.RolesOf(bp), yi != null && isSelf ? yi.parent : null)); }
        }

        // DealRewards/RefreshRewards: MergeModels (tipo+args) -> fila con titulo (boss_fight_reward) + RewardDisplay de diamantes.
        private void RefreshRewards()
        {
            var content = P("Content/Reward/Scroll View/Viewport/Content"); var tpl = content != null ? content.Find("MissionDiamondCell") : null; if (end.rewards == null || tpl == null) return;
            var merged = new List<WbReward>();
            // Start 0x26CCD2C (_Start_b__11_0..2): los tipos 8 y 12 (BossFightRewardModel.IsSimplify 0x296F0FC) no van en la lista; su premio sale como RewardDisplay en el RewardParent de la celda propia (PlayerResultComponent.RefreshUI 0x2B00C84)
            var own = podiumSelf != null ? podiumSelf.Find("RewardParent") : null; if (own != null && own.TryGetComponent<Canvas>(out var oc)) { oc.overrideSorting = true; oc.sortingOrder = CanvasOrder + 1; }
            foreach (var r in end.rewards)
            {
                if (r == null || !Simplify(r) || r.reward == null || own == null || wbPack == null) continue; var od = BuildPrefab(wbPack, "MissionDiamondCellRewards", own);
                foreach (var n in new[] { "DiamondParent", "KeepsakeParent", "RelicParent" }) On(F(od.transform, n), false); var op = F(od.transform, r.reward.type == 15 ? "RelicParent" : "DiamondParent"); if (op != null) { op.gameObject.SetActive(true); Txt(F(op, "NumText"), r.reward.quantity.ToString()); }
            }
            foreach (var r in end.rewards) { if (r != null && Simplify(r)) continue; bool rel = r != null && r.reward != null && r.reward.type == 15; if (r == null || (r.diamond <= 0 && !rel)) continue; WbReward m = null; foreach (var x in merged) if (x.type == r.type && string.Join(",", x.args ?? new string[0]) == string.Join(",", r.args ?? new string[0])) m = x; if (m == null) { m = new WbReward { type = r.type, args = r.args }; merged.Add(m); } m.diamond += Math.Max(0, r.diamond); if (rel) { if (m.reward == null) m.reward = new TvRewInner { type = 15 }; m.reward.quantity += Math.Max(1, r.reward.quantity); } }
            foreach (var r in merged)
            {
                var cell = Instantiate(tpl.gameObject, content, false); cell.SetActive(true); Txt(F(cell.transform, "MissionTitle"), RewardText(r));
                var rp = F(cell.transform, "RewardParent"); if (rp == null || wbPack == null) continue;
                var rd = BuildPrefab(wbPack, "MissionDiamondCellRewards", rp);
                foreach (var n in new[] { "DiamondParent", "KeepsakeParent", "RelicParent" }) On(F(rd.transform, n), false);
                var dp = F(rd.transform, "DiamondParent"); if (dp != null && r.diamond > 0) { dp.gameObject.SetActive(true); Txt(F(dp, "NumText"), r.diamond.ToString()); }
                if (r.reward != null && r.diamond > 0) rd = BuildPrefab(wbPack, "MissionDiamondCellRewards", rp); // diamante + reliquia en la misma fila: un RewardDisplay por premio (como team_vs_reward)
                if (r.reward != null) { foreach (var n in new[] { "DiamondParent", "KeepsakeParent", "RelicParent" }) On(F(rd.transform, n), false); var rl = F(rd.transform, "RelicParent"); if (rl != null) { rl.gameObject.SetActive(true); Txt(F(rl, "NumText"), r.reward.quantity.ToString()); } } // RewardModel type 15 (reliquia de invocacion): RelicParent del RewardDisplay
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)content);
        }

        private static bool Simplify(WbReward r) { return (r.type & ~4) == 8; }
        private string RewardText(WbReward r)
        {
            try
            {
                var cfg = fe.Services != null ? fe.Services.DynamicConfiguration : null; object o;
                if (cfg != null && cfg.Values.TryGetValue("boss_fight_reward", out o)) { var d = o as Dictionary<string, object>; object e; if (d != null && d.TryGetValue(r.type.ToString(), out e)) { var m = e as Dictionary<string, object>; object s;
                    if (m != null && r.args != null && r.args.Length > 0 && m.TryGetValue("desc_with_args", out s)) { string t = s as string ?? ""; for (int i = 0; i < r.args.Length; i++) { int k = t.IndexOf("_$$_", StringComparison.Ordinal); if (k >= 0) t = t.Substring(0, k) + r.args[i] + t.Substring(k + 4); } return t; }
                    if (m != null && m.TryGetValue("desc_without_args", out s)) return s as string ?? ""; } }
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.BossEnd] boss_fight_reward: " + e.Message); }
            Debug.LogWarning("[BBPC.BossEnd] sin texto boss_fight_reward para tipo " + r.type); return "";
        }

        // DealDummyLikes: por cada like {from,to,delay}: SE_Like_Tap si yo no soy el emisor + toast "liked" (LikeNotificationManager).
        private void DealDummyLikes() { if (end.likes != null) foreach (var l in end.likes) if (l != null) StartCoroutine(LikeAfter(l)); }
        private IEnumerator LikeAfter(WbLike l)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(0, l.delay) / 1000f); if (!alive) yield break;
            WbPlayer a = null, b = null; foreach (var p in room) if (p != null && p.player != null && p.player.user != null) { if (p.player.user.player_id == l.from) a = p; if (p.player.user.player_id == l.to) b = p; }
            if (a == null || b == null) yield break;
            string selfId = self != null && self.player != null && self.player.user != null ? self.player.user.player_id : null;
            if (selfId != l.from) RecoveredSoundManager.PlayOneShot("SE_Like_Tap");
            RecoveredToast.ShowLiked(fe, a.player.user, a.player.rank_info, b.player.user, b.player.rank_info);
        }

        // Estado inicial del podio (PlayerResultComponent.InitUI 0x2B00970): celda 276x81 y detalle 560 por debajo. "missions" (Reward) sale al final.
        private void InitPodium()
        {
            foreach (var c in podium)
            {
                if (c == null) continue; var rt = (RectTransform)c; rt.sizeDelta = new Vector2(276f, 81f);
                var d = F(c, "GradeDetails") as RectTransform; if (d != null) d.anchoredPosition = new Vector2(0f, -560f); On(c.Find("RewardParent"), false);
            }
            On(P("Content/Reward"), false);
        }

        // ShowSceneTrans 0x26CDCAC (ArenaTransition.Close) -> ShowResultEffect
        public void PlayEffect() { On(P("Content/BlackMask"), false); StartCoroutine(ShowResultEffect()); }

        // _ShowResultEffect_d__22 (0x26D0B24): SE_BossFight_End, las tres celdas crecen a la vez; 0,15 s; detalle del 3.o, 2.o y 1.o; cartel, 0,3 s, luz y particulas; premios.
        private IEnumerator ShowResultEffect()
        {
            RecoveredSoundManager.PlayOneShot("SE_BossFight_End");
            // PlayerResultComponent.ShowResultAnimation 0x2B01828: DOSizeDelta lineal hasta (276, 641/588/559) en 1,6453/1,4926/1,4 s segun el puesto
            float[] h = { 641f, 588f, 559f }, dur = { 1.6453f, 1.4926f, 1.4f };
            foreach (var c in podium) if (c != null) On(F(c, "LikeButton"), c != podiumSelf);
            float t = 0f, max = 0f; for (int i = 0; i < 3; i++) if (podium[i] != null) max = Mathf.Max(max, dur[podiumRank[i] - 1]);
            while (t < max)
            {
                t += Time.unscaledDeltaTime;
                for (int i = 0; i < 3; i++) if (podium[i] != null) { int k = podiumRank[i] - 1; ((RectTransform)podium[i]).sizeDelta = new Vector2(276f, Mathf.Lerp(81f, h[k], t / dur[k])); }
                yield return null; if (!alive) yield break;
            }
            yield return new WaitForSecondsRealtime(0.15f);
            for (int i = 2; i >= 0 && alive; i--) if (podium[i] != null) yield return ShowDetail(podium[i]);
            if (!alive) yield break;
            On(P("Content/Reward"), true); // _ShowResultEffect_b__6 0x26CF8DC: resultPart.ShowResultAnimation + missions
            // FightResultPart._ShowResultAnimation_d__12 0x2AFEED0
            On(P("Content/FightResultPart/" + (hasWon ? "Clear" : "FailI")), true); yield return new WaitForSecondsRealtime(0.3f);
            if (!alive) yield break; On(P("Content/FightResultPart/Lighting"), hasWon); if (hasWon) StartCoroutine(WinParticles());
        }

        // PlayerResultComponent.ShowResultDetail 0x2B01A14: DOAnchorPosY(0, 0,3 s), enciende RewardParent y espera 0,3 s
        private IEnumerator ShowDetail(Transform c)
        {
            var d = F(c, "GradeDetails") as RectTransform;
            for (float t = 0f; d != null && t < 0.3f && alive; ) { t += Time.unscaledDeltaTime; float k = 1f - Mathf.Clamp01(t / 0.3f); d.anchoredPosition = new Vector2(0f, -560f * k * k); yield return null; }
            if (!alive) yield break; On(c.Find("RewardParent"), true); yield return new WaitForSecondsRealtime(0.3f);
        }

        // WinParticleEffect.ShowWinParticles (Ghidra, igual que WorldBoss): apaga las 4, 0,5 s, SE_Win_Arena, 0,05 s, activa 1 (0,34 s), 2 (0,34 s), 3 (0,385 s), 4. WinParticleN = UIParticle (scale 120/120/120/240) con LevelUpParticle; se recrean con RecoveredRankFx "win".
        private IEnumerator WinParticles()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            RecoveredSoundManager.PlayOneShot("SE_Win_Arena"); yield return new WaitForSecondsRealtime(0.05f);
            var host = P("Content/Particals"); float[] gap = { 0.34f, 0.34f, 0.385f, 0f };
            for (int i = 1; i <= 4 && alive; i++)
            {
                var par = host != null ? host.Find("WinParticle" + i) : null;
                if (par != null)
                {
                    par.gameObject.SetActive(true); foreach (Transform c in par) c.gameObject.SetActive(false);
                    var h = new GameObject("BBPC_WinFx" + i, typeof(RectTransform)); h.layer = par.gameObject.layer; h.transform.SetParent(par, false); var rt = (RectTransform)h.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.anchoredPosition = Vector2.zero; rt.sizeDelta = Vector2.zero; rt.localScale = Vector3.one;
                    try { h.AddComponent<RecoveredRankFx>().Build("win", null, i == 4 ? 240f : 120f); } catch (Exception e) { Debug.LogWarning("[BBPC.BossEnd] WinParticle" + i + ": " + e.Message); }
                }
                Debug.Log("[BBPC.BossEnd] WinParticle" + i); if (gap[i - 1] > 0) yield return new WaitForSecondsRealtime(gap[i - 1]);
            }
        }

        private void OnOk()
        {
            if (going) return; going = true; RecoveredSoundManager.PlayOneShot("SE_Tap"); /* _Awake_b__10_0 0x26CE09C */ Debug.Log("[BBPC.BossEnd] Tracker battle_mode/boss_fight_end/click_OK -> GoToNextGame");
            RecoveredArenaTransition.Play(fe, fe.transform, () => { var f = onOk; onOk = null; if (f != null) f(); });
        }

        public void Dispose()
        {
            alive = false; StopAllCoroutines();
            foreach (var t in trees) if (t != null && t.Root != null) Destroy(t.Root);
            if (helper != null) helper.Dispose();
            Destroy(gameObject);
        }
    }
}
