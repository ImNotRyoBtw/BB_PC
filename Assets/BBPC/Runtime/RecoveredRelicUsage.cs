using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    public sealed class SummonRewardEntry { public int type, quantity; }
    public sealed class SummonGodSlaying { public int min_rank; public SummonRewardEntry[] rewards; public int[] use_relics; }
    public sealed class SummonEntryData { public int min_rank; public SummonRewardEntry[] rewards; public int[] use_relics; public SummonGodSlaying god_slaying; public RecoveredTrial.Entry trial; }
    public sealed class Battle1v1Entry { public SummonEntryData summon_entry; }
    public sealed class SeasonRelicEnv { public int status; public SeasonRelicData data; }
    public sealed class BossFightEntryRelic { public SummonEntryData summon_entry; }
    public sealed class SeasonRelicData { public int relics, divinity; public Battle1v1Entry battle_1v1_entry; public BossFightEntryRelic boss_fight_entry; }

    // RelicUsageButton del panel VS (VSNormalPanel.relicUsageButton 0x88, nodo "RelicUsageButton" de la pagina VS de sharedassets3). Ghidra VSNormalPanel._LoadData: RelicUsageButton.Refresh(VSGameManager.CurrentSeasonModel.battle_1v1_entry.summon_entry).
    // Refresh: visible si model.MinRank <= rango del jugador (season record.rank_info.rank); OnEnable: UseNoParent activo, UseFew/UseMore apagados; RefreshRelicUsage(n): UseNoParent solo con n==0/null, el texto "{0}" del
    // UseFew/UseMore segun cuantas reliquias (3 -> few, 10 -> more). Clic: ShowDialog(SummonIntroductionDialogForBattle) (Tracker battle_mode/relic_window/enter): botones use_3_relic / use_10_relic / use_no_relic.
    // Datos reales: battle/season {relics:63, divinity:1, battle_1v1_entry.summon_entry{min_rank:300, rewards, use_relics:[3,10], god_slaying}} (Logs_frida_v3 LOG_NET_uddp.txt:150).
    // NO portado: el uso de reliquias en el match (MatchStartInfo.Versus.Match(UseRelicCount)) no se envia a match/v2.
    public static class RecoveredRelicUsage
    {
        // RelicCenter.Update(relics) del END (BossFightAssaultEnd/BossFightRoomEnd/TeamVSRoomEnd Start, VSHelper.ReportResult): solo si event_detail.relics trae valor (Nullable<int>). Sin GET: el contador vive en battle/season data.relics (se re-pide al abrir el panel VS).
        // Datos reales: LOG_NET_udp_V4_2 #2435 (relics 68 -> 69, reward {type:12, reward:{type:15}}) y #3834 (69 -> 70); el siguiente GET battle/season (#2575/#3942) ya devuelve el mismo total.
        public static void UpdateRelics(RecoveredFrontend fe, int? relics)
        {
            var se = fe != null && fe.Services != null ? fe.Services.Season : null; if (!relics.HasValue || se == null || string.IsNullOrEmpty(se.raw)) return;
            var rx = new System.Text.RegularExpressions.Regex("\"relics\"\\s*:\\s*-?\\d+"); if (!rx.IsMatch(se.raw)) { Debug.LogWarning("[BBPC.Relic] RelicCenter.Update: battle/season sin data.relics"); return; }
            se.raw = rx.Replace(se.raw, "\"relics\":" + relics.Value, 1); Debug.Log("[BBPC.Relic] RelicCenter.Update(" + relics.Value + ") desde el END");
        }
        public static int UseRelicCount; // 0 = ninguna (UseRelicCount Nullable<int>)
        public static int BossUseRelicCount; // RelicUsageButton de BossFightPreparePresenter (gameMode 1): 0 = ninguna; va en el 1032 como "relics" solo si >0
        public const string BossPack = "b055f1b01d2e3a4b5c6d7e8f9a0b1c2d"; // pack de SummonIntroductionDialogForBossfight (UiPackWorker sobre summondialog d652b8af, raiz unica)
        private static Transform Find(Transform t, string n) { if (t == null) return null; foreach (Transform c in t) { if (c.name == n) return c; var r = Find(c, n); if (r != null) return r; } return null; }

        public static void Bind(RecoveredFrontend fe, Transform page, RecoveredSeasonData se)
        {
            var btn = Find(page, "RelicUsageButton");
            if (btn == null) { Debug.LogWarning("[BBPC.Relic] RelicUsageButton ausente en la pagina VS"); return; }
            SeasonRelicData d = null; try { if (se != null && !string.IsNullOrEmpty(se.raw)) { var env = SongCatalog.Read<SeasonRelicEnv>(se.raw); d = env != null ? env.data : null; } } catch (Exception e) { Debug.LogWarning("[BBPC.Relic] season: " + e.Message); }
            var entry = d != null && d.battle_1v1_entry != null ? d.battle_1v1_entry.summon_entry : null;
            bool show = entry != null && se != null && entry.min_rank <= se.player_rank; if (entry != null && Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_RELIC_SIM") == "1") show = true; /* solo Dev: fuerza el estado visible para verificarlo */ btn.gameObject.SetActive(show);
            Debug.Log("[BBPC.Relic] RelicUsageButton " + (show ? "visible" : "oculto") + " min_rank=" + (entry != null ? entry.min_rank : -1) + " rank=" + (se != null ? se.player_rank : -1) + " relics=" + (d != null ? d.relics : -1) + " hijos=" + Names(btn));
            { var path = new List<string>(); for (var t = btn; t != null; t = t.parent) path.Add(t.name + (t.gameObject.activeSelf ? "" : "(off)")); path.Reverse(); var rt0 = btn as RectTransform; Debug.Log("[BBPC.Relic] ruta=" + string.Join("/", path.ToArray()) + " activeInHierarchy=" + btn.gameObject.activeInHierarchy + (rt0 != null ? " rect=" + rt0.rect + " pos=" + rt0.anchoredPosition : "")); }
            if (!show) return;
            Apply(btn, UseRelicCount);
            if (btn.TryGetComponent<Button>(out var b) || (b = btn.GetComponentInChildren<Button>(true)) != null)
            { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => ShowDialog(fe, btn, d, entry, RecoveredSummon.Pack, "SummonIntroductionDialogForBattle", n => UseRelicCount = n)); }
        }

        // BossFightPreparePresenter.relicUsageButton (RelicUseGameMode 1): VSGameManager.CurrentSeasonModel.BossFightEntry.SummonEntry (boss_fight_entry.summon_entry del battle/season; V4_2: min_rank 100, use_relics [3,10]).
        public static void BindBossFight(RecoveredFrontend fe, Transform btn)
        {
            if (btn == null) return; var se = fe.Services.Season; SeasonRelicData d = null;
            try { if (se != null && !string.IsNullOrEmpty(se.raw)) { var env = SongCatalog.Read<SeasonRelicEnv>(se.raw); d = env != null ? env.data : null; } } catch (Exception e) { Debug.LogWarning("[BBPC.Relic] season (bossfight): " + e.Message); }
            LogRaw(se);
            var entry = d != null && d.boss_fight_entry != null ? d.boss_fight_entry.summon_entry : null;
            bool show = entry != null && se != null && entry.min_rank <= se.player_rank; if (entry != null && Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_RELIC_SIM") == "1") show = true;
            Debug.Log("[BBPC.Relic] BossFight RelicUsageButton " + (show ? "visible" : "oculto") + " min_rank=" + (entry != null ? entry.min_rank : -1) + " rank=" + (se != null ? se.player_rank : -1) + " relics=" + (d != null ? d.relics : -1));
            btn.gameObject.SetActive(show); if (!show) { BossUseRelicCount = 0; return; }
            if (d != null && BossUseRelicCount > d.relics) BossUseRelicCount = 0; Apply(btn, BossUseRelicCount);
            if (btn.TryGetComponent<Button>(out var b) || (b = btn.GetComponentInChildren<Button>(true)) != null)
            { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => ShowDialog(fe, btn, d, entry, BossPack, "SummonIntroductionDialogForBossfight", n => BossUseRelicCount = n)); }
        }
        public const string TeamPack = "b055f1b11d2e3a4b5c6d7e8f9a0b1c2d"; // pack de SummonIntroductionDialogForTeamVS (UiPackWorker sobre summondialog d652b8af, raiz unica)
        public static int TeamUseRelicCount;
        // TeamVSPreparePresenter.Start/_Refresh: relicUsageButton.Refresh(CurrentSeasonModel.TeamVSEntry.SummonEntry) (= team_vs_entry.summon_entry; el mismo en battle/teamvs/info). Refresh: visible si min_rank <= rango; modelo null -> solo rango > 800.
        private static void LogRaw(RecoveredSeasonData se)
        {
            if (se != null && se.raw != null) { var rm = System.Text.RegularExpressions.Regex.Match(se.raw, @"""(relics|divinity)""\s*:\s*(null|-?[0-9]+)"); Debug.Log("[BBPC.Relic] battle/season raw " + (rm.Success ? rm.Value : "sin campo relics") + " len=" + se.raw.Length); }
        }
        public static void BindTeamVs(RecoveredFrontend fe, Transform btn, SummonEntryData entry)
        {
            if (btn == null) return; var se = fe.Services.Season; SeasonRelicData d = null; LogRaw(se);
            try { if (se != null && !string.IsNullOrEmpty(se.raw)) { var env = SongCatalog.Read<SeasonRelicEnv>(se.raw); d = env != null ? env.data : null; } } catch (Exception e) { Debug.LogWarning("[BBPC.Relic] season (teamvs): " + e.Message); }
            int rank = se != null ? se.player_rank : -1; bool show = entry != null ? entry.min_rank <= rank : rank > 800;
            Debug.Log("[BBPC.Relic] TeamVS RelicUsageButton " + (show ? "visible" : "oculto") + " min_rank=" + (entry != null ? entry.min_rank : -1) + " rank=" + rank + " relics=" + (d != null ? d.relics : -1));
            btn.gameObject.SetActive(show); if (!show) { TeamUseRelicCount = 0; return; }
            if (d != null && TeamUseRelicCount > d.relics) TeamUseRelicCount = 0; Apply(btn, TeamUseRelicCount);
            if (entry != null && (btn.TryGetComponent<Button>(out var b) || (b = btn.GetComponentInChildren<Button>(true)) != null))
            { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => ShowDialog(fe, btn, d, entry, TeamPack, "SummonIntroductionDialogForTeamVS", n => TeamUseRelicCount = n)); }
        }
        private static string Names(Transform t) { var s = new List<string>(); foreach (Transform c in t) s.Add(c.name + (c.gameObject.activeSelf ? "" : "(off)")); return string.Join(",", s.ToArray()); }

        private static void Apply(Transform btn, int n)
        {
            var no = Find(btn, "UseNoParent"); var few = Find(btn, "Use1Parent"); var more = Find(btn, "Use10Parent"); // nodos reales de la pagina VS (campos useFewParent/useMoreParent)
            if (no != null) no.gameObject.SetActive(n == 0);
            if (few != null) few.gameObject.SetActive(n > 0 && n < 10); if (more != null) more.gameObject.SetActive(n >= 10);
            foreach (var t in new[] { few, more }) { var tx = t != null ? t.GetComponentInChildren<Text>(true) : null; if (tx != null) tx.text = n.ToString(); }
        }

        // GodSlayingButton.<Start>b__9_0: Tracker use_25_relic_slay_god + SE_Tap -> GodSlayingIntroductionDialog.Refresh(model). Refresh: rewardParent = una RewardDisplay por recompensa (activo si hay).
        // Go (<Start>b__3_1): Tracker use_25_go + sonido, MatchStartInfo.Versus.Match(UseRelicCount = model.UseRelics[0]) -> GameStartInfo.Versus.Match.GodSlaying -> OnlineGameHelper.CreateOnlineGame (matchmaking 1v1). Dry-run: no se inicia el emparejamiento.
        // NO portado: sprites buttonValid/InvalidSprite del GodSlayingButton segun reliquias (<Refresh>b__10_0).
        private static void ShowGodSlaying(RecoveredFrontend fe, SummonGodSlaying god)
        {
            Debug.Log("[BBPC.Relic] Tracker battle_mode/relic_window/use_25_relic_slay_god");
            var tree = RecoveredRenameDialog.Build(fe, RecoveredSummon.Pack, "GodSlayingIntroductionDialog", 99); if (tree == null) return; var root = tree.Root;
            var rp = tree.Find("RewardParent"); if (rp != null) { rp.SetActive(god.rewards != null && god.rewards.Length > 0); if (god.rewards != null) foreach (var r in god.rewards) RecoveredRewardDisplay.Create(fe, rp.transform, new RecoveredTaskReward { type = r.type, quantity = r.quantity }, 110f); }
            RecoveredRenameDialog.Wire(tree.Find("Back"), () => UnityEngine.Object.Destroy(root));
            RecoveredRenameDialog.Wire(tree.Find("Go"), () =>
            {
                Debug.Log("[BBPC.Relic] Tracker battle_mode/relic_window/use_25_go");
                Debug.Log("[BBPC.Relic] CreateOnlineGame(GameStartInfo.Versus.Match.GodSlaying, MatchStartInfo.Versus.Match UseRelicCount=" + god.use_relics[0] + ") (dry-run: no se inicia el emparejamiento)");
                UnityEngine.Object.Destroy(root);
            });
        }

        private static void ShowDialog(RecoveredFrontend fe, Transform btn, SeasonRelicData d, SummonEntryData entry, string pack, string scene, Action<int> setCount)
        {
            Debug.Log("[BBPC.Relic] Tracker battle_mode/relic_window/enter");
            var tree = RecoveredRenameDialog.Build(fe, pack, scene, 95); if (tree == null) return; var root = tree.Root;
            Action<string, int> pick = (tracker, n) => { Debug.Log("[BBPC.Relic] Tracker battle_mode/relic_window/" + tracker); setCount(n); Apply(btn, n); UnityEngine.Object.Destroy(root); };
            { // Refresh: rewardParent recibe una RewardDisplay por recompensa del SummonEntryModel (type/quantity)
                var rp = tree.Find("RewardParent"); if (rp != null) rp.SetActive(entry.rewards != null && entry.rewards.Length != 0); /* SummonIntroductionDialogBase.Refresh: rewardParent.gameObject.SetActive(rewards.Count != 0) */
                if (rp != null && entry.rewards != null && entry.rewards.Length != 0)
                {
                    // rewardParent tiene HorizontalLayoutGroup: las RewardDisplay son hijos suyos (junto al texto "Possible Rewards:")
                    bool trialKinds = true; foreach (var er in entry.rewards) if (er.type != 1 && er.type != 4 && er.type != 8) trialKinds = false;
                    if (trialKinds)
                    { // rewardDisplayPrefab del dialogo = SummonIntroductionDialogReward (bundle summondialog, 123,85x93): mismos hijos y medidas que TrialReward (icono 66,3 / 58 + "xN")
                        var conv = new RecoveredTrial.Reward[entry.rewards.Length]; for (int i = 0; i < conv.Length; i++) conv[i] = new RecoveredTrial.Reward { type = entry.rewards[i].type, quantity = entry.rewards[i].quantity };
                        RecoveredTrial.FillRewards(fe, rp.gameObject, conv, false, false, true);
                    }
                    else for (int i = 0; i < entry.rewards.Length; i++) { var rw = new RecoveredTaskReward { type = entry.rewards[i].type, quantity = entry.rewards[i].quantity }; RecoveredRewardDisplay.Create(fe, rp.transform, rw, 110f); }
                }
            }
            var opts = entry.use_relics ?? new int[0];
            // SummonIntroductionDialogBase.Refresh: useRelicText/useMoreRelicText = String.Format("x{0}", use_relics[0/1]); godSlayingButtonParent activo si hay god_slaying (Use25 = "x{god.use_relics[0]}")
            Action<string, int> setX = (btnName, n) => { var bt = tree.Find(btnName); if (bt == null) return; foreach (var tx in bt.GetComponentsInChildren<Text>(true)) if (System.Text.RegularExpressions.Regex.IsMatch(tx.text ?? "", "^x[0-9]+$")) tx.text = "x" + n; };
            if (opts.Length > 0) setX("Use1", opts[0]); if (opts.Length > 1) setX("Use10", opts[1]);
            if (entry.god_slaying != null && entry.god_slaying.use_relics != null && entry.god_slaying.use_relics.Length > 0) setX("Use25", entry.god_slaying.use_relics[0]);
            RecoveredRenameDialog.Wire(tree.Find("Use1"), () => pick("use_" + (opts.Length > 0 ? opts[0] : 3) + "_relic", opts.Length > 0 ? opts[0] : 3));
            RecoveredRenameDialog.Wire(tree.Find("Use10") ?? tree.Find("Use"), () => pick("use_" + (opts.Length > 1 ? opts[1] : 10) + "_relic", opts.Length > 1 ? opts[1] : 10));
            // <Refresh>b__21_0 (0x2B85468): Button.enabled = use_relics[i] <= reliquias; imagen = fewer/moreRelicSprite (button01/button02, los del prefab) o notEnoughRelicSprite (button03).
            Action<string, int> enough = (btnName, need) =>
            {
                var u = tree.Find(btnName); if (u == null || !u.TryGetComponent<Button>(out var ub) || need <= (d != null ? d.relics : 0)) return;
                ub.enabled = false; if (!u.TryGetComponent<Image>(out var ui)) return; var sd = RecoveredSummon.PackData(); if (sd == null) return;
                foreach (var a in sd.assets) if (a.name == "button03") { var sp = RecoveredUiBuilder.Asset<Sprite>(sd, a.id); if (sp != null) ui.sprite = sp; break; }
            };
            if (opts.Length > 0) enough("Use1", opts[0]); if (opts.Length > 1) enough(tree.Find("Use10") != null ? "Use10" : "Use", opts[1]);
            { var gp25 = tree.Find("25Parent"); if (gp25 != null) gp25.SetActive(entry.god_slaying != null); } // godSlayingButtonParent activo si hay god_slaying (SummonIntroductionDialogBase.Refresh)
            if (entry.god_slaying != null && entry.god_slaying.use_relics != null && entry.god_slaying.use_relics.Length > 0)
            { // GodSlayingButton.<Refresh>b__10_0 (RelicCountObservable): Button.enabled = UseRelics[0] <= reliquias; imagen = buttonValidSprite (button01, el del prefab) o buttonInvalidSprite (button03). Valid ya es el sprite del nodo.
                var u25 = tree.Find("Use25"); int need25 = entry.god_slaying.use_relics[0], have25 = d != null ? d.relics : 0;
                if (u25 != null && u25.TryGetComponent<Button>(out var ub)) { ub.enabled = need25 <= have25; if (need25 > have25 && u25.TryGetComponent<Image>(out var ui)) foreach (var a3 in RecoveredSummon.PackData().assets) if (a3.name == "button03") { var sp3 = RecoveredUiBuilder.Asset<Sprite>(RecoveredSummon.PackData(), a3.id); if (sp3 != null) ui.sprite = sp3; break; } }
                Debug.Log("[BBPC.Relic] Use25 reliquias " + have25 + "/" + need25 + (need25 <= have25 ? " valido" : " invalido"));
            }
            if (entry.god_slaying != null && entry.god_slaying.use_relics != null && entry.god_slaying.use_relics.Length > 0) RecoveredRenameDialog.Wire(tree.Find("Use25"), () => ShowGodSlaying(fe, entry.god_slaying));
            // OwnedRelicDisplayComponent.Start (Ghidra): relics.text = RelicCountObservable (VSGameManager, = battle/season "relics"); sin esto queda el "99999" del prefab.
            { var orc = tree.Find("OwnedRelicDisplayComponent"); if (orc != null) foreach (var otx in orc.GetComponentsInChildren<Text>(true)) otx.text = (d != null ? d.relics : 0).ToString(); }
            // SummonIntroductionDialogBase.<Start>b__20_2 (CloseButton): Tracker relic_window/use_no_relic + SE_Tap + RelicUsage = 0 + cierra.
            RecoveredRenameDialog.Wire(tree.Find("CloseButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); pick("use_no_relic", 0); });
            // SummonIntroductionDialogBase.__c.<Start>b__20_3 (Leaderboard): Tracker relic_window/click_rank + SE_Tap + DialogManager.GetDialog<GodLeaderboardDialog>().Show (GET battle/summon/leaderboard).
            RecoveredRenameDialog.Wire(tree.Find("Leaderboard"), () => { Debug.Log("[BBPC.Relic] Tracker battle_mode/relic_window/click_rank"); RecoveredSoundManager.PlayOneShot("SE_Tap"); RecoveredGodLeaderboard.Open(fe, null, 100); });
            Trial(fe, tree, entry.trial, root);
            var dump = new List<string>(); foreach (var t in root.GetComponentsInChildren<Button>(true)) dump.Add(t.name); Debug.Log("[BBPC.Relic] dialogo abierto; botones=" + string.Join(",", dump.ToArray()) + " relics=" + (d != null ? d.relics : -1));
        }

        // SummonIntroductionDialogBase.Refresh: trialButtonParent activo si TrialEntryModel != null. TrialButtonPart (Ghidra 0x2B8C3F0 Refresh): amountText "{0}/{1}" (finish/target, solo estado Play = status 3),
        // endInText = I18N close_in + " <color=#FE9E15>" + RemainingTime(end_ts - hora servidor) + "</color>"; clic: Tracker relic_window/go_god_trial + SE_Tap -> TrialSceneUtils.ShowPlayerSongList (RecoveredTrialList).
        // NO portado: estados Prepare (2) y WaitingForOpen (open_in + sprites onSprite/offSprite) del TrialButtonPart; en ellos el boton se muestra sin contador.
        private static void Trial(RecoveredFrontend fe, RecoveredUiTree tree, RecoveredTrial.Entry tr, GameObject root)
        {
            var parent = tree.Find("ButtonParentTrial"); if (parent == null) return; parent.SetActive(tr != null); if (tr == null) return;
            var ends = Find(parent.transform, "EndsIn"); var am = Find(parent.transform, "AmountText"); bool play = tr.status == 3;
            if (am != null) { am.gameObject.SetActive(play); var t = am.GetComponent<Text>(); if (t != null) t.text = tr.finish + "/" + tr.target; }
            if (ends != null) { ends.gameObject.SetActive(play); var t = ends.GetComponent<Text>(); long? now = fe.Services.CurrentServerTimestamp; string rem = now.HasValue ? RecoveredTimeText.RemainingString(tr.end_ts - now.Value) : null; if (t != null) { t.supportRichText = true; t.text = RecoveredLocalization.Text("close_in", "Close in") + " <color=#FE9E15>" + rem + "</color>"; } }
            RecoveredRenameDialog.Wire(Find(parent.transform, "TrialButton") != null ? Find(parent.transform, "TrialButton").gameObject : null, () =>
            {
                Debug.Log("[BBPC.Relic] Tracker battle_mode/relic_window/go_god_trial -> ShowPlayerSongList"); RecoveredSoundManager.PlayOneShot("SE_Tap");
                if (!play) { Debug.Log("[BBPC.Relic] trial status=" + tr.status + ": TrialSceneUtils.ShowGodPrepareRoom / WaitingForOpen no portado"); return; }
                UnityEngine.Object.Destroy(root); RecoveredTrialList.Open(fe, tr);
            });
        }
    }
}
