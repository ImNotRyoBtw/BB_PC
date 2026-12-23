using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // NormalPanel de la pagina Versus: RankBar (rango/estrellas/bonus del /season record.rank_info) y RoleQueue (equipo VS en idle).
    // Fuentes: RankBar.RefreshRankBar/SetUIDisplayForState/RefreshMaxRankImage/RefreshCurrentStars, RankIconHelper.GetRankSpriteByRl,
    // RankImageComponent.SetSprite, RankHelper.GetMaxStars/Init (Ghidra); VSTeamRolesManager.InitSelectedRoles/CheckSelectedSafe, RoleQueue.AddAnimators/AddAnimatorByObject.
    // Solo muestra (sin Edit Team). Sin datos de corazones/escudos/booster en la respuesta: DefendCardPresenter y StarBoosterPresenter quedan ocultos.
    public sealed class RecoveredVsHome : MonoBehaviour
    {
        private const string DefaultRid = "__DEFAULT_BF__"; 
        private RecoveredFrontend frontend; private RecoveredUiTree page;
        private Transform rankBar, roleQueue;
        private bool open; private float nextTick; private string rankSig, roleSig; private bool rolesLoading;
        private RecoveredPrivateRoom privateRoom; private RecoveredFriendsDialog friendsDialog; private RecoveredBattleTeamDialog teamDialog; private RecoveredRecordDialog recordDialog; private RecoveredSeasonDialog seasonDialog; private bool claiming; private int claimedSeason = -1; private IDisposable wheel; private readonly List<GameObject> actors = new List<GameObject>();

        public void Initialize(RecoveredFrontend host)
        {
            frontend = host; page = host.Navigation.Pages[MainPage.Versus]; RecoveredRankBarAnim.Attach(page);
            var rb = page.Find("RankBar"); if (rb != null) { rankBar = rb.transform; rb.SetActive(false); } // hasta tener Season (el original oculta Rank sin season)
            // PersonalEditorButtons.TeamVS -> VSTeamRolesManager.PrepareChangeSelectedRoles -> BattleBFTeamEditDialog.
            teamDialog = gameObject.AddComponent<RecoveredBattleTeamDialog>(); teamDialog.Initialize(host);
            var tb = page.Find("TeamButton");
            if (tb != null && tb.TryGetComponent<Button>(out var teamButton)) { teamButton.interactable = true; teamButton.transition = Selectable.Transition.None; teamButton.onClick.RemoveAllListeners(); teamButton.onClick.AddListener(teamDialog.Open); }
            // PersonalEditorButtons.showEntryEffectDialog -> EntryEffectShopDialog.
            var eeb = page.Find("EntryEffectButton");
            if (eeb != null && eeb.TryGetComponent<Button>(out var eeButton)) { eeButton.interactable = true; eeButton.transition = Selectable.Transition.None; eeButton.onClick.RemoveAllListeners(); eeButton.onClick.AddListener(() => RecoveredEntryEffectDialog.Open(frontend)); }
            else Debug.LogWarning("[BBPC.EntryEffect] EntryEffectButton ausente en la pagina VS");
            // PersonalEditorButtons.editEmoButton (Init 0x2712F34): StartEditor + Tracker battle_mode/sticker_store + DialogTool.CreateEditEmojiDialog (EmoticonShopDialog).
            var emb = page.Find("EditEmojiButton");
            privateRoom = gameObject.AddComponent<RecoveredPrivateRoom>(); privateRoom.Initialize(host);
            // VSNormalPanel.battleButton (<Start>b__14_1): Tracker click_battle + CreateOnlineGameImpl(Versus.Match) -> matchmaking 1v1 (RecoveredVsMatch.cs).
            var bbn = page.Find("BattleButton");
            if (bbn != null && bbn.TryGetComponent<Button>(out var battleButton)) { battleButton.interactable = true; battleButton.transition = Selectable.Transition.None; battleButton.onClick.RemoveAllListeners(); battleButton.onClick.AddListener(() => RecoveredVsMatch.Open(frontend)); }
            else Debug.LogWarning("[BBPC.VsMatch] BattleButton ausente en la pagina VS");
            if (emb != null && emb.TryGetComponent<Button>(out var emoButton)) { emoButton.interactable = true; emoButton.transition = Selectable.Transition.None; emoButton.onClick.RemoveAllListeners(); emoButton.onClick.AddListener(privateRoom.OpenEmojiEditorFromHome); }
            else Debug.LogWarning("[BBPC.Emoji] EditEmojiButton ausente en la pagina VS");
            // VSNormalPanel FriendsButton (<Start>b__3): DialogTool.CreateFriendsDialog(0).ShowWithInviteData("tab_battle",0,"",0).
            friendsDialog = gameObject.AddComponent<RecoveredFriendsDialog>(); friendsDialog.Initialize(host);
            var fbn = page.Find("FriendsButton");
            // PersonalEditorButtons / VSNormalPanel: GameUIConfig.battleTeamButton (0x28) y friendsButton (0x30) del ui_config de la cuenta.
            if (tb != null) RecoveredNavigation.SetConfigSprite(tb.transform, "vs_team"); if (fbn != null) RecoveredNavigation.SetConfigSprite(fbn.transform, "vs_friends");
            if (fbn != null && fbn.TryGetComponent<Button>(out var friendsButton)) { friendsButton.interactable = true; friendsButton.transition = Selectable.Transition.None; friendsButton.onClick.RemoveAllListeners(); friendsButton.onClick.AddListener(friendsDialog.Open); }
            else Debug.LogWarning("[BBPC.Friends] FriendsButton ausente en la pagina VS");
            // VSNormalPanel.GuildButton (<Start>b__7): Tracker click_clan + GuildManager.SafeShowGuildDialog (RecoveredGuild.cs).
            var gbn = page.Find("GuildButton");
            if (gbn != null && gbn.TryGetComponent<Button>(out var guildButton)) { guildButton.interactable = true; guildButton.transition = Selectable.Transition.None; guildButton.onClick.RemoveAllListeners(); guildButton.onClick.AddListener(friendsDialog.OpenGuild); }
            else Debug.LogWarning("[BBPC.Guild] GuildButton ausente en la pagina VS");
            // VSNormalPanel.recordButton (<Start>b__14_0): DialogTool.TryShowRecordDialog -> RecordDialog.RefreshData.
            recordDialog = gameObject.AddComponent<RecoveredRecordDialog>(); recordDialog.Initialize(host);
            var rb2 = page.Find("RecordButton");
            if (rb2 != null && rb2.TryGetComponent<Button>(out var recordButton)) { recordButton.interactable = true; recordButton.transition = Selectable.Transition.None; recordButton.onClick.RemoveAllListeners(); recordButton.onClick.AddListener(recordDialog.Open); }
            // RankBar.RewardButton (<RefreshRankBar>b__30_0): Tracker click_show_rank_reward + DialogTool.CreateSeasonDialog(Season) -> SeasonDialogWithKeepSake.
            seasonDialog = gameObject.AddComponent<RecoveredSeasonDialog>(); seasonDialog.Initialize(host);
            var rwb = page.Find("RewardButton");
            if (rwb != null && rwb.TryGetComponent<Button>(out var rewardButton)) { rewardButton.interactable = true; rewardButton.transition = Selectable.Transition.None; rewardButton.onClick.RemoveAllListeners(); rewardButton.onClick.AddListener(seasonDialog.Open); }
            // VersusPanel.detailButton (<Start>b__10_0): CreateSeasonDisplayDialog (RecoveredSeasonDisplayDialog).
            var seasonDisplay = gameObject.AddComponent<RecoveredSeasonDisplayDialog>(); seasonDisplay.Initialize(host);
            var dtb = page.Find("DetailButton");
            if (dtb != null && dtb.TryGetComponent<Button>(out var detailButton)) { detailButton.interactable = true; detailButton.transition = Selectable.Transition.None; detailButton.onClick.RemoveAllListeners(); detailButton.onClick.AddListener(seasonDisplay.Open); }
            var rq = page.Find("RoleQueue"); if (rq != null) { var bubble = rq.transform.Find("ShowEmoticonComponent/BgImage"); if (bubble != null) bubble.gameObject.SetActive(false); /* burbuja de emoji: solo en ShowEmoji */ roleQueue = rq.transform; foreach (Transform t in roleQueue) if (t.name == "Single" || t.name == "Couple" || t.name == "Triple") t.gameObject.SetActive(false); }
        }

        public void SetOpen(bool value) { open = value; nextTick = 0; RefreshWheel(); }

        private void RefreshWheel()
        {
            bool want = open && rolesLoading;
            if (want && wheel == null)
            {
                try { wheel = RecoveredClaimLoading.Begin(page.Root.transform, frontend.PortraitCamera); }
                catch (Exception e) { Debug.LogWarning("[BBPC.VsHome] rueda: " + e.Message); }
            }
            else if (!want && wheel != null) { wheel.Dispose(); wheel = null; }
        }

        private void OnDestroy() { if (wheel != null) wheel.Dispose(); }

        private bool simDone;
        private void Update()
        {
            if (!open || Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + .5f;
            var s = frontend.Services; if (s == null) return;
            RecoveredVsPanelStates.Apply(page, s.Season, s.SeasonRequestResult, r => s.RefreshSeasonForVersusPanel()); // VersusPanel.LoadData: Normal / NeedPlay / Error
            if (s.Season != null && s.SeasonRequestResult == 0) RecoveredSeasonIntroduction.TryAutoShow(frontend, s.Season.season_id); // LoadData: guia de la temporada y !IsIntroduceVideoShowed -> TryShowCurrentSeasonIntroduction
            if (s.Season != null && rankBar != null)
            {
                var sim = Environment.GetEnvironmentVariable("BBPC_SIM_DEAL"); if (!string.IsNullOrEmpty(sim) && !simDone) { simDone = true; var pp = sim.Split(':'); int st, q; if (pp.Length == 2 && int.TryParse(pp[0], out st) && int.TryParse(pp[1], out q)) RecoveredVsPassState.DealRewards(s.Season, new[] { new RecoveredTaskReward { type = st, quantity = q } }); } // solo pruebas: simula la respuesta de /battle/reward sin POST
                var se = s.Season; string sig = se.season_id + ":" + se.private_room + ":" + se.has_rank_info + ":" + se.player_rank + ":" + se.rank_level + ":" + se.rank_star + ":" + se.rank_bonus + ":" + se.rank_stars.Count + ":" + se.star_boost_count + ":" + se.star_boost_end_ts + ":" + se.star_shield;
                if (sig != rankSig) { rankSig = sig; ApplyRank(se); ApplyBottomButtons(se); RecoveredRelicUsage.Bind(frontend, page.Root.transform, se); StartClaim(se); }
            }
            if (s.Season != null && rankBar != null) UpdateBoosterTime(s.Season);
            var profile = frontend.Account.ServerProfile;
            if (profile != null && profile.user != null && !rolesLoading)
            {
                var u = profile.user; string sig = (u.bf != null ? u.bf.rid : "") + "|";
                if (u.battle_bfs != null) foreach (var r in u.battle_bfs) sig += (r != null ? r.rid : "null") + ",";
                if (sig != roleSig) { roleSig = sig; StartCoroutine(LoadRoles(u)); }
            }
        }

        // ---- RankBar -------------------------------------------------------------------------------------------------------------
        // RankIconHelper.GetRankSpriteByRl: "RankIcon/" + id(rango) + ("-" + level si rango no es 600/700/800 y level != 0). Id por defecto "1".
        public static string RankIconName(int rank, int level)
        {
            string id;
            switch (rank) { case 100: id = "1"; break; case 200: id = "2"; break; case 300: id = "3"; break; case 400: id = "4"; break; case 500: id = "5"; break; case 550: id = "6"; break; case 600: id = "7"; break; case 700: id = "8"; break; case 800: id = "9"; break; default: id = "1"; break; }
            if (rank != 600 && rank != 700 && rank != 800 && level != 0) id += "-" + level;
            return id;
        }

        private static float MasterEnd(RecoveredSeasonData se, int rank, int stars)
        {
            int m6 = Math.Max(1, se.GetMaxStars(600, 600)), m7 = Math.Max(1, se.GetMaxStars(700, 700));
            if (rank == 600) return (float)stars / (m6 + 1f);
            if (rank == 700) { float d = m7 - m6; return d == 0f ? 0f : (stars - d) / d; }
            return rank == 800 ? 1f : 0f;
        }
        private int prevStars = -1, prevRank = -1, prevLevel = -1;
        private void ApplyRank(RecoveredSeasonData se)
        {
            // RefreshRankBar: sin rank_info -> newRanks 100, newLevels 3, newStars 0, newPoint 0 (valores por defecto del original).
            int rank = RecoveredParticleBuilder.ForcedRank(se.has_rank_info ? se.player_rank : 100), level = se.rank_level, star = se.rank_star, bonus = se.rank_bonus;
            { // RankBar.CheckAndShowRankChangeInstantBySeasonAsync: rango guardado (SaveCurrRankData por temporada) vs actual -> RankChangeDialog
                // RankHelper.CurrentRankSaved/CurrentLevelSaved (PlayerPrefsSaveManager, claves reales __VS_CURRENT_RANK_SAVED__ / __VS_CURRENT_LEVEL_SAVED__, por defecto -1); RankBar.SaveCurrRankData las actualiza
                int pr = PlayerPrefs.GetInt("__VS_CURRENT_RANK_SAVED__", -1), pl = PlayerPrefs.GetInt("__VS_CURRENT_LEVEL_SAVED__", -1); prevStars = PlayerPrefs.GetInt("__VS_CURRENT_STARS_SAVED__", -1); prevRank = pr; prevLevel = pl;
                { var sim = Debug.isDebugBuild ? Environment.GetEnvironmentVariable("BBPC_SIM_SAVED_STARS") : null; int ss; if (sim != null && int.TryParse(sim, out ss)) { prevStars = ss; prevRank = rank; prevLevel = level; pr = rank; pl = level; } } // solo Dev: simula estrellas guardadas distintas
                if (se.has_rank_info) { PlayerPrefs.SetInt("__VS_CURRENT_RANK_SAVED__", rank); PlayerPrefs.SetInt("__VS_CURRENT_LEVEL_SAVED__", level); PlayerPrefs.SetInt("__VS_CURRENT_STARS_SAVED__", se.rank_star); }
                { // RankBar.CheckAndShowRankChangeInstantBySeasonAsync (rango>=700): puesto guardado (__VS_SELF_RANK_SAVED__) vs rank_num -> MasterChangeDialog; si no, RankChangeDialog
                    int savedNum = PlayerPrefs.GetInt("__VS_SELF_RANK_SAVED__", -1); int chg = (savedNum != se.rank_num && se.rank_num > 0 && savedNum > 0) ? savedNum - se.rank_num : 0;
                    var simm = Debug.isDebugBuild ? Environment.GetEnvironmentVariable("BBPC_TEST_MASTERCHANGE") : null; if (simm == "1") { chg = 12; savedNum = se.rank_num + 12; }
                    if (chg == 0 && se.rank_num > 0 && savedNum != se.rank_num) PlayerPrefs.SetInt("__VS_SELF_RANK_SAVED__", se.rank_num);
                    bool master = se.has_rank_info && rank >= 700 && pr != -1 && (pr != rank || (rank >= 800 && chg != 0)) || simm == "1";
                    if (simm == "1") RecoveredMasterChange.Show(frontend, true, 57, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 3600000L, 12, 600, 700, 1); // solo pruebas: valores sinteticos (cuenta de prueba sin rango maestro)
                    else if (master) { bool upm = rank > pr || (rank == pr && chg > 0); if (rank == pr || simm == "1") upm = chg > 0; RecoveredMasterChange.Show(frontend, upm, se.rank_num, se.rank_update_ts, chg, pr == -1 ? rank : pr, rank, level); if (chg != 0 && simm != "1") PlayerPrefs.SetInt("__VS_SELF_RANK_SAVED__", se.rank_num); }
                    else
                if (se.has_rank_info && pr != -1 && (pr != rank || pl != level)) RecoveredRankChange.Show(frontend, pr, pl, rank, level);
                }
                // RankBar.IsHeartChanged + DisplayReviveSuccess/HeartDecrease: corazones guardados (__VS_CURRENT_HEART_SAVED__, defecto -1) vs actuales (rank_info.current_heart): corazones distintos: estrellas suben (diff.Star>0) -> InitSuccess; resto (bajan o solo corazon) -> InitStatue (ShowAnimationAsync, Ghidra)
                int ph = PlayerPrefs.GetInt("__VS_CURRENT_HEART_SAVED__", -1); var simh = Debug.isDebugBuild ? Environment.GetEnvironmentVariable("BBPC_SIM_SAVED_HEART") : null; int sh; if (simh != null && int.TryParse(simh, out sh)) ph = sh;
                if (se.has_rank_info && se.rank_current_heart >= 0) { PlayerPrefs.SetInt("__VS_CURRENT_HEART_SAVED__", se.rank_current_heart); PlayerPrefs.SetInt("__VS_MAX_HEART_SAVED__", se.rank_max_heart); if (ph >= 0 && ph != se.rank_current_heart && (pr == -1 || pr == rank)) RecoveredRankRevive.Show(frontend, prevStars >= 0 && star > prevStars, se.rank_max_heart, se.rank_current_heart, null); }
                else if (Debug.isDebugBuild && simh != null && ph >= 0) RecoveredRankRevive.Show(frontend, false, 3, Math.Max(0, ph - 1), null); // solo Dev: cuenta sin corazones
                if (friendsDialog != null) friendsDialog.VSPanelTryPopGuildGame(); // RankBar.SequentialPopupDialogsAndAnimation -> GuildPopupService.VSPanelTryPopGuildGame

            }
            rankBar.gameObject.SetActive(true);
            foreach (var n in new[] { "DefendCardPresenter", "Rank/MasterSlider", "Rank/DeadLineImage", "Rank/BonusSlider/Fill Area/BoosterEffect" })
            { var t = rankBar.Find(n); if (t != null) t.gameObject.SetActive(false); }
            { // RankBar.InitMasterSlider/GetEndValue: rango >= 600 y temporada > 4 -> MasterSlider activo con el valor del tramo (Master: stars/(max600+1); Legend: (stars-(max700-max600))/(max700-max600); BeatGod: 1)
                var ms = rankBar.Find("Rank/MasterSlider");
                if (ms != null && rank >= 600 && se.season_id > 4) { ms.gameObject.SetActive(true); var msl = ms.GetComponent<Slider>(); if (msl != null) msl.value = MasterEnd(se, rank, star); }
            }
            ApplyStarBooster(se.star_boost_count); UpdateBoosterTime(se);
            ApplyDefendCard(se.star_shield);
            ApplyPassBar(se);
            // RefreshMaxRankImage -> RankImageComponent.SetSprite(sprite, rank): sprite nulo = oculta; Image solo si rank < 800, GodImage si rank >= 800.
            var icon = rankBar.Find("Rank/RankImageComponent");
            if (icon != null)
            {
                var sprite = Resources.Load<Sprite>("Recovered606/Sprites/RankIcon_" + RankIconName(rank, level));
                icon.gameObject.SetActive(sprite != null);
                var img = icon.GetComponent<Image>(); if (img != null) { if (sprite != null) img.sprite = sprite; img.enabled = rank < 800; }
                var god = icon.Find("GodImage"); if (god != null) { god.gameObject.SetActive(rank >= 800); if (rank >= 800) RecoveredSeasonDialog.ApplyGodSprites(god); }
            }
            var rankFx = rankBar.Find("Rank/RankEffectController"); if (rankFx != null) { rankFx.gameObject.SetActive(true); RecoveredParticleBuilder.ApplyRankEffect(rankFx, rank); }
            // RefreshCurrentStars(rank, stars, GetMaxStars): <600 -> StarBg_i activo si i < max, StarLight_i activo si i < stars; >=600 -> NumberText = stars.
            int max = se.GetMaxStars(rank, level);
            var byRank = rankBar.Find("Rank/StarsByRank"); var byNumber = rankBar.Find("Rank/StarsByNumber");
            if (rank < 600)
            {
                if (byRank != null) byRank.gameObject.SetActive(true);
                if (byNumber != null) byNumber.gameObject.SetActive(false);
                for (int i = 0; i < 5 && byRank != null; i++)
                {
                    var bg = byRank.Find("StarBg" + i); if (bg == null) continue; bg.gameObject.SetActive(i < max);
                    var light = bg.Find("StarLight" + i); if (light != null) light.gameObject.SetActive(i < star);
                    // RankBar.ProStars/DeStars + DisplayStarIncrease/DecreaseAnimation: la estrella que cambia reproduce el estado Promotion (gana) / Demotion (pierde) de su Animator StarsChange si el rango/nivel no cambio
                    if (light != null && prevRank == rank && prevLevel == level && prevStars >= 0 && prevStars != star && i == (star > prevStars ? star - 1 : star)) { RecoveredRankBarAnim.PlayStar(light.gameObject, star > prevStars); Debug.Log("[BBPC.RankBar] estrella " + i + (star > prevStars ? " Promotion" : " Demotion")); }
                }
            }
            else
            {
                if (byRank != null) byRank.gameObject.SetActive(false);
                if (byNumber != null) { byNumber.gameObject.SetActive(true); var nt = byNumber.Find("NumberText"); if (nt != null) nt.GetComponent<Text>().text = star.ToString(); }
            }
            if (prevStars >= 0 && prevStars != star) { var anis = rankBar.GetComponentsInChildren<Animator>(true); var nm = new List<string>(); foreach (var a in anis) nm.Add(a.transform.parent != null ? a.transform.parent.name + "/" + a.name : a.name); Debug.Log("[BBPC.RankBar] estrellas guardadas=" + prevStars + " actuales=" + star + " rank " + prevRank + "/" + rank + " nivel " + prevLevel + "/" + level + " animators=" + string.Join(",", nm.ToArray())); }
            var bonusSlider = rankBar.Find("Rank/BonusSlider"); if (bonusSlider != null) { bonusSlider.gameObject.SetActive(true); var bsl = bonusSlider.GetComponent<Slider>(); bsl.value = bonus; var bfx = bonusSlider.Find("Fill Area/BoosterEffect"); if (bfx != null && bfx.TryGetComponent<Image>(out var bfi)) bfi.fillAmount = Mathf.Max(0f, (bsl.value - bsl.minValue) / (bsl.maxValue - bsl.minValue)); /* BarLengthSetter.SetBar (0x271299C) */ }
            Debug.Log("[BBPC.VsHome] RankBar rank=" + rank + " level=" + level + " star=" + star + "/" + max + " bonus=" + bonus + " icon=RankIcon/" + RankIconName(rank, level) + " info=" + se.has_rank_info);
        }

        // VSNormalPanel.LoadData: privateRoomButton.SetActive(VSGameManager.CurrentSeasonModel.PrivateRoom (Nullable<bool> en 0x78/0x79)); guildButton.SetActive(GuildManager.<min season> <= CurrentSeasonID).
        // La prefab trae PrivateRoomButton inactivo; el original lo activa con el flag private_room de la season. El clic abre ChooseRoomDialog (RecoveredPrivateRoom).
        private void ApplyBottomButtons(RecoveredSeasonData se)
        {
            var pr = page.Find("PrivateRoomButton");
            if (pr != null)
            {
                pr.SetActive(se.private_room);
                if (pr.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(privateRoom.Open); }
            }
            // GuildButton.RedIconImage (RedDotComponent): sin notificaciones de clan el punto no se muestra (el original no lo pinta con valor 0).
            var dot = page.Find("RedIconImage"); if (dot != null) dot.SetActive(false);
            Debug.Log("[BBPC.VsHome] PrivateRoom active=" + se.private_room);
        }

        // StarBoosterPresenter.UpdateCard (0x2AF9D88): HaveCard -> boton interactable + "<color=white>x</color>{count}"; si no, no interactable + "<color=white>x0</color>" (el gris es el tinte disabled del Button).
        // UpdateDisplay: sin VSStarBoosterModel activo el original no hace nada mas (RemainingTime oculto).
        // Button.m_Transition = 2 (SpriteSwap) en el prefab: highlighted/pressed/selected = jiasuanniu, disabled = jiasuanniuhui (sharedassets3 id 551, exportado del typetree).
        private static void SetBoosterSprites(Button b)
        {
            var on = b.targetGraphic is Image img ? img.sprite : null; var off = Resources.Load<Sprite>("Recovered606/Sprites/jiasuanniuhui");
            b.transition = Selectable.Transition.SpriteSwap;
            b.spriteState = new SpriteState { highlightedSprite = on, pressedSprite = on, selectedSprite = on, disabledSprite = off };
            if (off == null) Debug.LogWarning("[BBPC.VsHome] falta jiasuanniuhui");
        }

        private void ApplyStarBooster(int count)
        {
            var sp = rankBar.Find("StarBoosterPresenter"); if (sp == null) return;
            sp.gameObject.SetActive(true);
            var sb = sp.Find("StarBooster"); if (sb == null) return;
            if (sb.TryGetComponent<Button>(out var b)) { SetBoosterSprites(b); b.interactable = count > 0; b.onClick.RemoveAllListeners(); b.onClick.AddListener(OpenStarBoosterDialog); }
            var t = sb.Find("Text"); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = count > 0 ? "<color=\"white\">x</color>" + count : "<color=\"white\">x0</color>";
            Debug.Log("[BBPC.VsHome] StarBooster count=" + count + " interactable=" + (count > 0));
        }

        // StarBoosterPresenter.get_HasActivated (0x2AF9970): CurrentServerTimestamp < star_boost.end_ts. UpdateTime: RemainingTimeParent + activationImage solo si activo;
        // texto = I18N.TextWithArgs("star_booster_activating", "<color=#FCE840>" + GetRemainingTimeString(remaining) + "</color>").
        private bool BoosterActive(RecoveredSeasonData se) { long? now = frontend.Services.CurrentServerTimestamp; return now != null && se.star_boost_end_ts > 0 && now.Value < se.star_boost_end_ts; }

        private void UpdateBoosterTime(RecoveredSeasonData se)
        {
            bool on = BoosterActive(se);
            var parent = rankBar.Find("Rank/StarBoosterRemainingTimeParent"); if (parent != null) parent.gameObject.SetActive(on);
            var fx = rankBar.Find("Rank/BonusSlider/Fill Area/BoosterEffect"); if (fx != null) { fx.gameObject.SetActive(on); if (on && fx.GetComponent<BoosterFlipbook>() == null) fx.gameObject.AddComponent<BoosterFlipbook>(); }
            if (!on || parent == null) return;
            var tx = parent.GetComponentInChildren<Text>(true); if (tx == null) return;
            string rem = RecoveredBattlePassHelpers.RemainingTime(se.star_boost_end_ts - frontend.Services.CurrentServerTimestamp.Value) ?? "";
            tx.text = RecoveredLocalization.Text("star_booster_activating", "Star Booster activated\n_$$_ remaining").Replace("_$$_", "<color=#FCE840>" + rem + "</color>");
        }

        // StarBoosterPresenter.UseStarBooster (0x2AFA048): activo -> toast star_booster_cantuse_repeat; si no, StarBoosterActivateDialog y, al confirmar, TryUseStarBoosterAsync
        // (POST /battle/item/operation {client_id,season_id,action:1,item_type:8,match_id:null}) -> season.StarBoost = respuesta.star_boost (rank_diff no se usa en "use") + UpdateDisplay.
        // BoosterEffect (sharedassets3 1258): Animator con el clip "shandian" (PPtr curve del Image.sprite: shandian_5x1_0,1,2,3,4,0; bucle, 31/60 s, 6 claves) -> relampagos amarillos sobre la barra de bonus.
        private sealed class BoosterFlipbook : MonoBehaviour
        {
            private Sprite[] frames; private Image img;
            private void Awake()
            {
                img = GetComponent<Image>(); frames = new Sprite[5];
                frames[0] = Resources.Load<Sprite>("Recovered606/Sprites/sharedassets3.assets_409");
                for (int i = 1; i < 5; i++) frames[i] = Resources.Load<Sprite>("Recovered606/Sprites/shandian_5x1_" + i);
            }
            private void Update()
            {
                if (img == null) return;
                int k = Mathf.Min(5, (int)(Time.unscaledTime % (31f / 60f) / (31f / 60f / 6f))); var f = frames[k % 5]; if (f != null) img.sprite = f;
            }
        }

        public void OpenStarBoosterDialog()
        {
            var se = frontend.Services.Season; if (se == null || starBusy) return;
            if (BoosterActive(se)) { RecoveredToast.Show(frontend, RecoveredLocalization.Text("star_booster_cantuse_repeat", "There is already an activated Star Booster")); return; }
            RecoveredStarBoosterDialog.Show(frontend, frontend.transform, () => StartCoroutine(UseStarBooster()));
        }

        private bool starBusy;
        public sealed class StarBoostJ { public int count; public long end_ts; }
        public sealed class StarBoostRespJ { public StarBoostJ star_boost; }

        private IEnumerator UseStarBooster()
        {
            starBusy = true; var se = frontend.Services.Season; string resp = null; IDisposable w = null;
            string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + se.season_id + ",\"action\":1,\"item_type\":8,\"match_id\":null}";
            try { w = RecoveredClaimLoading.Begin(frontend.transform, frontend.PortraitCamera); } catch (Exception) { }
            Debug.Log("[BBPC.VS] POST " + RecoveredReadContracts.ItemOperation + " body=" + body);
            yield return frontend.Services.PostVsPass(RecoveredReadContracts.ItemOperation, body, r => resp = r);
            if (w != null) w.Dispose();
            StarBoostRespJ res = null;
            if (resp != null) { try { res = RecoveredReadContracts.Data<StarBoostRespJ>(resp); } catch (Exception e) { Debug.LogWarning("[BBPC.VS] item/operation: " + e.Message); } }
            if (res == null || res.star_boost == null) { starBusy = false; RecoveredTipsDialog.Show(frontend, frontend.transform, RecoveredLocalization.Text("vs_internet_error", "An Internet error occured"), null, null, false); yield break; }
            Debug.Log("[BBPC.VS] star_boost count=" + res.star_boost.count + " end_ts=" + res.star_boost.end_ts);
            se.star_boost_count = res.star_boost.count; se.star_boost_end_ts = res.star_boost.end_ts;
            starBusy = false; nextTick = 0; // Update refresca contador (ApplyStarBooster) e indicador de activo
        }

        // VSPassBar (RecoveredVsPassBar): nivel/progreso/tiempo reales de /season vs_pass; ClaimTip si HasAnyCompleteReward; clic abre VSPassDialog.
        private RecoveredVsPassDialog passDialog;
        private void ApplyPassBar(RecoveredSeasonData se)
        {
            var bar = page.Find("VSPassBar"); if (bar == null) return;
            if (passDialog == null) { passDialog = gameObject.AddComponent<RecoveredVsPassDialog>(); passDialog.Initialize(frontend); }
            bar.SetActive(true);
            var pb = bar.GetComponent<RecoveredVsPassBar>() ?? bar.AddComponent<RecoveredVsPassBar>();
            pb.Bind(frontend, () => passDialog.Open());
        }

        // DefendCardPresenter.InitCard (0x2AF5D30): Card activo si star_shield > 0, texto "x"+count. Heart (RankHelper +0x28) sin dato en /season: oculto.
        private void ApplyDefendCard(int count)
        {
            var dp = rankBar.Find("Rank/DefendCardPresenter"); if (dp == null) return;
            dp.gameObject.SetActive(true);
            if(rankBar!=null&&count>0)rankBar.SetAsLastSibling(); // la carta (esquina izq. del RankBar) debe quedar sobre el boton Boss Fight, no tapada
            var card = dp.Find("Card"); if (card != null) { card.gameObject.SetActive(count > 0); var t = card.Find("Text"); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = "x" + count; }
            var heart = dp.Find("Heart"); if (heart != null) heart.gameObject.SetActive(false);
            Debug.Log("[BBPC.VsHome] StarShield(Defend card) count=" + count);
        }

        // RankBar.RefreshRankBar -> SequentialPopupDialogsAndAnimation -> GetAllRewards -> RequestAllRankRewards: por cada VSRankRewardModel con Status == Unreceived (1),
        // RankHelper.GetRewardModels(season, rank, level) = POST /beatmusic/battle/reward (+ GetRewardDialog con lo recibido, NO portado). Es una peticion que cobra recompensas reales:
        // solo se envia con la variable de entorno BBPC_CLAIM_RANK_REWARDS=1 y nunca con el driver de pruebas activo.
        private void StartClaim(RecoveredSeasonData se)
        {
            if (claiming || se.unreceived_rewards.Count == 0 || claimedSeason == se.season_id) return;
            if (!RecoveredNetPolicy.SendUnverified("BBPC_CLAIM_RANK_REWARDS") || GetComponent<RecoveredTestDriver>() != null || frontend.GetComponent<RecoveredTestDriver>() != null)
            { Debug.Log("[BBPC.VsHome] recompensas de rango sin cobrar=" + se.unreceived_rewards.Count + " (cobro automatico desactivado)"); return; }
            claimedSeason = se.season_id; StartCoroutine(Claim(se));
        }

        private IEnumerator Claim(RecoveredSeasonData se)
        {
            claiming = true;
            foreach (var rl in se.unreceived_rewards)
            {
                var op = new RecoveredRankRewardOperation(se.season_id, rl[0], rl[1]); string body = null; bool done = false;
                Debug.Log("[BBPC.VsHome] POST " + RecoveredRankRewardOperation.Route + " body=" + op.Json);
                IEnumerator run = null; try { run = frontend.Services.ClaimRankReward(op, b => { body = b; done = true; }); } catch (Exception e) { Debug.LogWarning("[BBPC.VsHome] reward: " + e.Message); break; }
                while (true) { bool more; try { more = run.MoveNext(); } catch (Exception e) { Debug.LogWarning("[BBPC.VsHome] reward: " + e.Message); break; } if (!more) break; yield return run.Current; }
                Debug.Log("[BBPC.VsHome] reward rank=" + rl[0] + " level=" + rl[1] + " ok=" + (done && body != null) + (body != null ? " body=" + body : ""));
            }
            claiming = false;
        }

        // ---- RoleQueue -----------------------------------------------------------------------------------------------------------
        // VSTeamRolesManager.InitSelectedRoles/CheckSelectedSafe: selectedRoles = profile.battle_bfs; vacio -> BF equipado; "__DEFAULT_BF__" -> BF por defecto.
        // Solo el BF por defecto tiene prefab reconstruido en el port (las skins de pago no se descargan/convierten aun).
        private IEnumerator LoadRoles(RecoveredServerUser u)
        {
            rolesLoading = true; RefreshWheel(); long t0 = Stopwatch.GetTimestamp();
            var rids = new List<string>();
            // CheckSelectedSafe solo sustituye el slot 0 vacio por el BF por defecto; los slots 1-2 vacios ("No BF") quedan sin rol (no se rellenan).
            if (u.battle_bfs != null) for (int bi = 0; bi < u.battle_bfs.Length; bi++) { var r = u.battle_bfs[bi]; bool has = r != null && !string.IsNullOrEmpty(r.rid); if (has) rids.Add(r.rid); else if (bi == 0) rids.Add(DefaultRid); }
            if (rids.Count == 0) rids.Add(u.bf != null && !string.IsNullOrEmpty(u.bf.rid) ? u.bf.rid : DefaultRid);
            string res = RecoveredRoleAssets.PrefabResource(RecoveredSkinPreview.DefaultBfBundle, "BF_Default");
            var req = Resources.LoadAsync<GameObject>(res); yield return req;
            foreach (var a in actors) if (a != null) Destroy(a);
            actors.Clear();
            var prefab = req.asset as GameObject; int n = Math.Min(rids.Count, 3);
            Transform group = null; Transform[] slots = new Transform[0]; int[] orders = new int[0];
            string gname = n == 1 ? "Single" : n == 2 ? "Couple" : "Triple";
            foreach (Transform t in roleQueue) if (t.name == "Single" || t.name == "Couple" || t.name == "Triple") { bool on = t.name == gname; t.gameObject.SetActive(on); if (on) group = t; }
            if (group != null)
            {
                // roles[0] = centro (orden 5), siguientes izquierda/derecha; ordenes de SortingGroup de los slots originales (typetree base_seasonpanel).
                string[] names = n == 1 ? new[] { "SingleMiddle" } : n == 2 ? new[] { "CoupleLeft", "CoupleRight" } : new[] { "TripleMiddle", "TripleLeft", "TripleRight" };
                orders = n == 1 ? new[] { 5 } : n == 2 ? new[] { 5, 4 } : new[] { 5, 4, 3 };
                slots = new Transform[n]; for (int i = 0; i < n; i++) slots[i] = group.Find(names[i]);
            }
            for (int i = 0; i < n; i++)
            {
                if (slots[i] == null) continue;
                // Escala 145 del typetree original (base_seasonpanel SingleMiddle/Couple*/Triple*), sin factor extra: el original medido (foto 720x1280, canvas ref 1792 alto) da 217 u de lienzo / 1.52 u del BF_Default = 143.
                slots[i].localScale = Vector3.one * 145f;
                var sg = slots[i].GetComponent<SortingGroup>() ?? slots[i].gameObject.AddComponent<SortingGroup>(); sg.sortingOrder = orders[i];
                if (rids[i] != DefaultRid)
                {
                    // BF de pago: PrepareRole(rid, animation.url, md5) bajo demanda (cache LRU en disco) + InstantiateRole(bf_play) + RecoveredRolePlayer idle, a la altura del Default.
                    var own = frontend.Account.ServerRoles; RecoveredServerRole role = null;
                    if (own != null && own.bfs != null) foreach (var r in own.bfs) if (r != null && r.role != null && r.role.rid == rids[i]) { role = r.role; break; }
                    if (role == null || role.animation == null || string.IsNullOrEmpty(role.animation.md5)) { Debug.LogWarning("[BBPC.VsHome] rol '" + rids[i] + "' sin animation en role/own"); continue; }
                    string err = null; yield return RecoveredDynamicRoles.PrepareRole(role.rid, role.animation.url, role.animation.md5, null, e => err = e, () => this == null, "BF");
                    if (err != null) { Debug.LogWarning("[BBPC.VsHome] rol '" + rids[i] + "' no cargado: " + err); continue; }
                    var dyn = RecoveredDynamicRoles.InstantiateRole(role.animation.md5, "bf_play", slots[i]);
                    if (dyn == null) { Debug.LogWarning("[BBPC.VsHome] rol '" + rids[i] + "' sin prefab bf_play"); continue; }
                    SetLayer(dyn, slots[i].gameObject.layer); actors.Add(dyn);
                    var rp = RecoveredRolePlayer.Attach(dyn); RecoveredIdleReplay.Attach(dyn, rp); yield return null;
                    // Sin FitHeight: NormalizeHeight (0x2AF9020) solo lo llama PlayerResultCell (world boss); el lobby respeta la escala del prefab del bundle (el pajaro, mas bajo que un BF, salia agrandado).
                    Debug.Log("[BBPC.VsHome] rol animado " + rids[i] + " slot=" + slots[i].name);
                    continue;
                }
                if (prefab == null) { Debug.LogWarning("[BBPC.VsHome] sin prefab BF_Default"); continue; }
                var go = Instantiate(prefab, slots[i], false); SetLayer(go, slots[i].gameObject.layer); actors.Add(go);
                go.AddComponent<IdleKeeper>();
                yield return null; // un actor por frame
            }
            Debug.Log("[BBPC.VsHome] RoleQueue " + gname + " roles=" + string.Join(",", rids.ToArray()) + " ms=" + (Stopwatch.GetTimestamp() - t0) * 1000 / Stopwatch.Frequency);
            rolesLoading = false; RefreshWheel();
        }

        // Altura mundial (en el slot) del BF por defecto: referencia para FitHeight de las skins (RoleQueue.NormalizeHeight, constante original no confirmada).
        private static float DefaultHeight(GameObject prefab, Transform slot)
        {
            var tmp = Instantiate(prefab, slot, false); tmp.GetComponentInChildren<Animator>()?.Update(0); float h = 0; bool any = false; Bounds bb = default;
            foreach (var r in tmp.GetComponentsInChildren<SpriteRenderer>(false)) if (r.enabled && r.sprite != null) { if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); }
            if (any) h = bb.size.y; Destroy(tmp); return h;
        }

        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform t in go.transform) SetLayer(t.gameObject, layer); }

        // BoyAnimator.PlayIdleIfNeed cada 0.5 s (RoleQueue.Update): relanza idle si el estado no es loop y termino.
        internal sealed class IdleKeeper : MonoBehaviour
        {
            private Animator animator; private int idle; private float timer; private bool started;
            private void Awake() { animator = GetComponentInChildren<Animator>(); idle = Animator.StringToHash("Base Layer.idle"); if (animator != null && !animator.HasState(0, idle)) idle = 0; }
            private void Update()
            {
                if (animator == null || idle == 0) return;
                timer += Time.deltaTime; if (timer < .5f) return; timer -= .5f;
                var info = animator.GetCurrentAnimatorStateInfo(0);
                if ((!started || !info.loop) && info.normalizedTime >= 1f) { animator.Play(idle, 0, 0); started = true; }
            }
        }
    }
}
