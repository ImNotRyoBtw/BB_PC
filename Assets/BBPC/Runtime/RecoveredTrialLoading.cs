using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Pantalla TrialLoading (escena level34 de data.unity3d, TrialLoadingPresenter; pack LoadingPack = tools\uipack\level_to_pack.py level34 Canvas + level_anim.py).
    // Ghidra RefreshData(mode): VSSongCell.RefreshData(stage), PlayerInfoCell/IdentityText = trial_challenger (Challenge) / trial_maker (Record); TrialMakerInfo.TrialText = trial_of_sb + nombre del maker;
    // LoadPlayersData: TrialMakerInfo.RefreshRole (roles del maker = record_info.battle_bfs) y CorruptInfoCell.InstantiateRole/RefreshUserData del propio jugador. Se cierra al empezar la partida.
    // NO portado: LoadingIndicator del maker (se oculta una vez cargados los roles), carga real de TrialRoleAsset (la hace la tuberia normal del port).
    public sealed class RecoveredTrialLoading : MonoBehaviour
    {
        private RecoveredFrontend fe; private RecoveredUiTree tree; private RecoveredUiData pack; private UcData anim; private Slider selfSlider; private RecoveredVsLoading helper; private bool alive = true;

        public static RecoveredTrialLoading Show(RecoveredFrontend fe, RecoveredTrialList.Level lv)
        {
            var r = new GameObject("BBPC.TrialLoading").AddComponent<RecoveredTrialLoading>(); r.transform.SetParent(fe.transform, false);
            try { r.Build(fe, lv); } catch (Exception e) { Debug.LogWarning("[BBPC.TrialLoading] " + e); }
            return r;
        }

        private void Build(RecoveredFrontend frontend, RecoveredTrialList.Level lv)
        {
            fe = frontend; pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredTrial.LoadingPack }); if (pack == null) throw new InvalidOperationException(RecoveredUiPacks.LastError);
            anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(RecoveredTrial.LoadingPack));
            var covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false);
            var cgo = tree.Find("Canvas"); cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 400;
            var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (tree.Objects.TryGetValue(a.owner, out go)) { if (go.name == "BallImage") continue; /* ApplyGodSprites ya anima la bola (RecoveredBallFloat) */ if (go.name == "BorderImage" && (lv.stage == null || lv.stage.CurrentDifficulty != 8)) continue; RecoveredUiClipPlayer.Attach(go, anim, a, pack); } }
            helper = RecoveredVsLoading.Helper(fe, transform, lv.stage, 400);
            var stage = lv.stage;
            // VSSongCell.RefreshData
            var sc = tree.Find("VSSongCell"); if (sc != null && stage != null)
            {
                Action<string, string> txt = (n, v) => { var c = sc.transform.Find(n); if (c != null && c.TryGetComponent<Text>(out var x)) x.text = v ?? ""; };
                txt("SongText", stage.title); txt("ArtistText", stage.artist);
                var d = sc.transform.Find("DifficultyText"); if (d != null && d.TryGetComponent<Text>(out var dt)) { d.gameObject.SetActive(true); RecoveredDifficultyStyles.ApplyLabel(dt, stage.CurrentDifficulty); }
                var bd = sc.transform.Find("BorderImage"); RecoveredDifficultyStyle ds;
                if (bd != null && bd.TryGetComponent<Image>(out var bi) && RecoveredDifficultyStyles.TryGet(stage.CurrentDifficulty, out ds)) { var spr = RecoveredUiBuilder.Asset<Sprite>(RecoveredDifficultyStyles.Data, ds.resourceId); if (spr != null) bi.sprite = spr; }
                var cover = sc.transform.Find("CoverIcon");
                if (cover != null && stage.cover != null)
                {
                    var b = cover.GetComponent<RecoveredCoverBinding>() ?? cover.gameObject.AddComponent<RecoveredCoverBinding>(); cover.gameObject.SetActive(true);
                    if (cover.TryGetComponent<RawImage>(out var ri)) b.Bind(covers, stage.cover, ri, null); else if (cover.TryGetComponent<Image>(out var ci)) b.BindSprite(covers, stage.cover, ci);
                }
            }
            string pname = lv.player != null && lv.player.user != null ? System.Text.RegularExpressions.Regex.Replace(lv.player.user.screen_name ?? "", "<[^>]+>", "") : "";
            var makerInfo = tree.Find("TrialMakerInfo"); var playerCell = tree.Find("PlayerInfoCell");
            if (makerInfo != null) { var tt = makerInfo.transform.Find("TrialText"); if (tt != null && tt.TryGetComponent<Text>(out var x)) x.text = RecoveredLocalization.Text("trial_of_sb", "Trial of _$$_").Replace("_$$_", pname); }
            if (playerCell != null) { var it = playerCell.transform.Find("IdentityText"); if (it != null && it.TryGetComponent<Text>(out var x)) x.text = RecoveredLocalization.Text("trial_challenger", "Challenger"); }
            // roles + cajas de nombre: maker (battle_bfs de la grabacion) y propio
            var self = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null; var se = fe.Services != null ? fe.Services.Season : null;
            var makerP = lv.player ?? new WbPlayerInner();
            var makerRoles = lv.record_info != null && lv.record_info.battle_bfs != null && lv.record_info.battle_bfs.Length > 0 ? new List<RecoveredServerRole>(lv.record_info.battle_bfs) : RecoveredVsLoading.RolesOf(new RecoveredBattlePlayer { user = makerP.user });
            var selfP = new RecoveredBattlePlayer { user = self, rank_info = se != null && se.player_rank > 0 ? new RecoveredBattleRank { rank = se.player_rank, level = se.rank_level } : null };
            Fill(makerInfo != null ? makerInfo.transform.Find("CorruptInfoCell") : null, makerP.user, makerP.rank_info, covers, false); // TrialMakerInfo.RefreshData: solo rango (sprite+numero) y RankEffect; NO RefreshUserData (la caja de nombre queda como el prefab; el nombre sale en TrialText)
            Fill(playerCell != null ? playerCell.transform.Find("CorruptInfoCell") : null, self, selfP.rank_info, covers, true);
            if (makerInfo != null) { var q = makerInfo.transform.Find("CorruptInfoCell/RoleQueue"); StartCoroutine(helper.LoadRoles(q, makerRoles, null)); }
            if (playerCell != null) { var q = playerCell.transform.Find("CorruptInfoCell/RoleQueue"); StartCoroutine(helper.LoadRoles(q, RecoveredVsLoading.RolesOf(selfP), null)); }
            var li = makerInfo != null ? makerInfo.transform.Find("LoadingIndicator") : null; if (li != null) li.gameObject.SetActive(false); // TrialMakerInfo.RefreshRole oculta el indicador al terminar
            var pli = playerCell != null ? playerCell.transform.Find("LoadingIndicator") : null; if (pli != null) pli.gameObject.SetActive(false);
            var ss = playerCell != null ? playerCell.transform.Find("CorruptInfoCell/RoleInfo/LoadingSlider") : null; selfSlider = ss != null ? ss.GetComponent<Slider>() : null; if (selfSlider != null) selfSlider.value = 0;
            RecoveredSoundManager.StopBGM(); // TrialLoadingPresenter.Awake: StopBGM
            Debug.Log("[BBPC.TrialLoading] pantalla montada: maker=" + pname + " roles maker=" + makerRoles.Count);
        }

        // CorruptInfoCell.RefreshUserData: RoleInfo/NameTextBgImage = {RankEffectController, RankImageComponent, NameBoxComponent}
        internal static void Fill(Transform cell, RecoveredServerUser u, RecoveredBattleRank rk, RecoveredCoverCache covers, bool isYou)
        {
            if (cell == null) return;
            var bg = cell.Find("RoleInfo/NameTextBgImage"); if (bg != null)
            {
                int rank = rk != null ? rk.rank : 0;
                RecoveredNameBox.ApplyRank(bg.Find("RankImageComponent"), rank, rk != null ? rk.level : 0, rk != null ? rk.rank_num : 0);
                var rec = bg.Find("RankEffectController"); if (rec != null && rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(rec, rank, 80f); } catch (Exception e) { Debug.LogWarning("[BBPC.TrialLoading] RankEffect: " + e.Message); } }
                var nbx = bg.Find("NameBoxComponent"); if (!isYou) return; // (maker: sin RefreshUserData)
                RecoveredNameBox.Bind(nbx, covers, u != null ? u.name_box : null, u != null ? u.screen_name : "", u != null && u.guild != null ? u.guild.guild_name : null, false);
                var fo = nbx != null ? nbx.Find("FriendOrEmoji") : null; if (fo != null) fo.gameObject.SetActive(false);
            }
            var you = cell.Find("RoleInfo/YouImage"); if (you != null) you.gameObject.SetActive(isYou);
        }

        private void Update()
        {
            if (!alive || fe == null) return;
            if (selfSlider != null) selfSlider.value = Mathf.Min(95f, fe.LoadingProgress * 100f); // progreso real de la carga del port
            if (fe.Loading != null && fe.Loading.Root.activeSelf) fe.Loading.Root.SetActive(false); // sustituye al Loading generico
        }

        public void Dispose()
        {
            alive = false; if (helper != null) helper.Dispose(); StopAllCoroutines();
            if (tree != null && tree.Root != null) Destroy(tree.Root);
            Destroy(gameObject);
        }
    }
}
