using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    public sealed class GodRow { public bool can_be_challenged; public LbLeader leader; }
    public sealed class GodData { public string id, description, vtag; public long update_time; public int timezone, min_leader_score, cur_challenge_power, max_challenge_power, type; public bool can_challenge; public GodRow[] full; public LbLeader me; }
    public sealed class GodEnv { public int status; public GodData data; }

    // GodLeaderboardDialog (pack summondialog d652b8af, UiPackWorker). Ghidra: Start/OnEnable -> Tracker battle_mode/god_rank/enter, GET battle/summon/leaderboard?season_id&vtag (log real v3_2 #51/52: 100 filas "full" + "me"),
    // Power = I18N god_challenge_power(cur,max), UpdateTime = time_lastreset(update_time + timezone h), celdas GodLeaderboardCell (ranking: <=3 medalla jb1..3 si no texto; BFCover = avatar; NameRankComponent; Divinity.Score = leader_info.score;
    // ChallengeButton solo con can_challenge && can_be_challenged && score >= min_leader_score), ultima celda BottomState "beatgod_leaderboard_min_score"; My: ranking/Percentage ("top_display" {0:F2} si rank 0), avatar, nombre, Score.
    // Clics: click_detail/click_instruction (dialogos de descripcion/introduccion sin portar: solo log), click_wait_for_summon (WS de espera, sin portar), click_challenge (StartDuel, sin portar: solo log).
    // NO portado: NextPowerIn (tiempo hasta el siguiente poder, lo calcula GodLeaderboardPollingService), polling incremental (IncrementalInfo).
    public sealed class RecoveredGodLeaderboard : MonoBehaviour
    {
        public static RecoveredGodLeaderboard Current; private int sortOrder = 90;
        private string simTasks; private RecoveredFrontend fe; private RecoveredUiTree dlg; private RecoveredCoverCache covers; private GodData data; private readonly List<GameObject> built = new List<GameObject>(); private Sprite[] medals = new Sprite[3];

        public static RecoveredGodLeaderboard Open(RecoveredFrontend f, string simFile = null, int order = 90)
        {
            if (Current != null) return Current;
            var go = new GameObject("BBPC.GodLeaderboard"); go.transform.SetParent(f.transform, false);
            var c = go.AddComponent<RecoveredGodLeaderboard>(); c.fe = f; c.simTasks = simFile != null ? System.IO.Path.Combine(System.IO.Path.GetDirectoryName(simFile) ?? "", "summon_tasks.json") : null; Current = c; c.sortOrder = order;
            try { c.Build(simFile); } catch (Exception e) { Debug.LogWarning("[BBPC.God] " + e); Destroy(go); return null; }
            return c;
        }
        private void OnDestroy() { if (Current == this) Current = null; foreach (var b in built) if (b != null) Destroy(b); if (dlg != null && dlg.Root != null) Destroy(dlg.Root); }
        private static Transform F(Transform t, string name) { if (t == null) return null; foreach (Transform c in t) { if (c.name == name) return c; var d = F(c, name); if (d != null) return d; } return null; }
        private static void Txt(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) { x.supportRichText = true; x.text = v ?? ""; } }
        private static string L(string key, string fb) { return RecoveredLocalization.Text(key, fb); }

        private void Build(string simFile)
        {
            dlg = RecoveredRenameDialog.Build(fe, RecoveredSummon.Pack, "GodLeaderboardDialog", sortOrder); if (dlg == null) throw new InvalidOperationException("escena ausente");
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredSummon.Pack });
            for (int i = 0; i < 3; i++) medals[i] = pack != null ? RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:jb" + (i + 1) + "_" + new[] { "-8796792606536705854", "-4625822498617754533", "-4790161913726880098" }[i]) : null;
            Debug.Log("[BBPC.God] Tracker battle_mode/god_rank/enter");
            RecoveredRenameDialog.Wire(dlg.Find("CloseButton"), () => Destroy(gameObject));
            RecoveredRenameDialog.Wire(dlg.Find("DetailDialogButton"), () => { Debug.Log("[BBPC.God] Tracker battle_mode/god_rank/click_detail -> RequestRewardAndShowDialog (GET battle/summon/tasks)"); RecoveredSoundManager.PlayOneShot("SE_Tap"); RecoveredSummonTasks.Open(fe, simTasks); });
            RecoveredRenameDialog.Wire(dlg.Find("DescButton"), () => Debug.Log("[BBPC.God] Tracker click_instruction (GodSlayingIntroductionDialog)"));
            RecoveredRenameDialog.Wire(dlg.Find("WaitingForSummon"), () => Debug.Log("[BBPC.God] Tracker click_wait_for_summon: StartWaiting (WS de espera) sin portar"));
            Txt(F(dlg.Root.transform, "WaitingForSummon") != null ? F(F(dlg.Root.transform, "WaitingForSummon"), "Text") : null, L("wait_for_summon", "Wait for Summon"));
            StartCoroutine(Load(simFile));
        }

        private IEnumerator Load(string simFile)
        {
            string body = null;
            if (simFile != null) { try { body = System.IO.File.ReadAllText(simFile); } catch (Exception e) { Debug.LogWarning("[BBPC.God] sim: " + e.Message); } }
            else { var q = new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() }, { "vtag", "" } }; yield return fe.Services.FetchObserved(RecoveredReadContracts.SummonLeaderboard, b => body = b, q); }
            GodEnv env = null; try { if (body != null) env = SongCatalog.Read<GodEnv>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.God] ilegible: " + e.Message); }
            if (env == null || env.data == null) { Debug.LogWarning("[BBPC.God] sin datos"); RecoveredTipsDialog.ShowServerError(fe, fe.transform, null); yield break; }
            data = env.data; Apply();
        }

        private void Apply()
        {
            var root = dlg.Root.transform;
            { var pw = F(root, "Power"); if (pw != null) pw.gameObject.SetActive(data.max_challenge_power > 0); } // currentGodPower: SetActive(max > 0) (Ghidra <Start>b__12_6)
            { var ws = F(root, "WaitingForSummon"); int myRank = fe.Services.Season != null ? fe.Services.Season.player_rank : -1; if (ws != null) ws.gameObject.SetActive(myRank >= 800 || (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_GOD_CAN_CHALLENGE") == "1")); } // waitForSummon: solo con rango propio >= 800 (Ranks.God, GodLeaderboardDialog.OnEnable 0x2B7F...)
            Txt(F(root, "Power"), L("god_challenge_power", "Challenge Power: _$$0$$_/_$$1$$_").Replace("_$$0$$_", data.cur_challenge_power.ToString()).Replace("_$$1$$_", data.max_challenge_power.ToString()).Replace("_$$_", data.cur_challenge_power + "/" + data.max_challenge_power));
            var np = F(root, "NextPowerIn"); if (np != null) np.gameObject.SetActive(false); // lo calcula GodLeaderboardPollingService (sin portar)
            string when = DateTimeOffset.FromUnixTimeMilliseconds(data.update_time).AddHours(data.timezone).ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);
            Txt(F(root, "UpdateTime"), L("time_lastreset", "Last Updated: _$$0$$_ UTC+_$$1$$_").Replace("_$$0$$_", when).Replace("_$$1$$_", data.timezone.ToString()));
            var li = F(root, "LoadingIndicator"); if (li != null) li.gameObject.SetActive(false);
            var scroll = F(F(root, "Scroll"), "Scroll View"); var content = F(scroll, "Content"); if (content == null) return;
            var rows = data.full ?? new GodRow[0]; float h = 144f; var cr = (RectTransform)content;
            cr.anchorMin = new Vector2(0, 1); cr.anchorMax = new Vector2(1, 1); cr.pivot = new Vector2(0.5f, 1); cr.anchoredPosition = Vector2.zero; cr.sizeDelta = new Vector2(0, h * (rows.Length + 1));
            var sr = scroll.GetComponent<ScrollRect>(); if (sr != null) { sr.content = cr; sr.horizontal = false; sr.vertical = true; sr.verticalNormalizedPosition = 1f; var vp = F(scroll, "Viewport"); if (sr.viewport == null && vp != null) sr.viewport = (RectTransform)vp; }
            for (int i = 0; i <= rows.Length; i++)
            {
                var cell = BuildCell(content, i, h); bool last = i == rows.Length; var bottom = F(cell, "BottomState"); var has = F(cell, "HasPlayerState");
                if (bottom != null) bottom.gameObject.SetActive(last); if (has != null) has.gameObject.SetActive(!last);
                if (last) { Txt(F(bottom, "Text"), L("beatgod_leaderboard_min_score", "Divinity of _$$_ or more required to enter the ranking").Replace("_$$_", data.min_leader_score.ToString())); continue; }
                var m = rows[i].leader; Player(cell, m); Rank(has, m.leader_info != null ? m.leader_info.rank : i + 1);
                var sc = F(cell, "Score"); Txt(sc, (m.leader_info != null ? m.leader_info.score : 0).ToString());
                var ch = F(cell, "Challenge"); bool can = data.can_challenge && rows[i].can_be_challenged && (m.leader_info != null && m.leader_info.score >= data.min_leader_score); if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_GOD_CAN_CHALLENGE") == "1") can = true; // solo Dev: ver el boton
                if (ch != null) { ch.gameObject.SetActive(can); var cb = F(ch, "ChallengeButton"); if (cb != null) { Txt(F(cb, "Text (1)"), L("challenge", "Challenge")); var bt = cb.GetComponent<Button>(); if (bt != null) { var mm = m; bt.onClick.RemoveAllListeners(); bt.onClick.AddListener(() => { Debug.Log("[BBPC.God] Tracker battle_mode/god_rank/click_challenge -> StartDuel rival=" + (mm.user != null ? mm.user.screen_name : "?")); /* DuelManager.SendDuelRequest: WS 960 PlayerSendDuelRequest {target_id, season_id} con espera de respuesta (961/962/963/965). Dry-run: no se envia. Sin logs de Frida del flujo de duelo: WaitingForDuelReplyDialog y respuestas NO portados. */ Debug.Log("[BBPC.God] WS 960 (dry-run, NO enviado) {\"target_id\":\"" + (mm.user != null ? mm.user.player_id : "") + "\",\"season_id\":" + (fe.Services.Season != null ? fe.Services.Season.season_id : 0) + "}"); }); } } }
            }
            var my = F(root, "My"); if (my != null) my.gameObject.SetActive(data.me != null); /* myPart: SetActive(model != null) (<Start>b__12_4) */ if (my != null && data.me != null) { Player(my, data.me); var li2 = data.me.leader_info; if (li2 != null && li2.rank > 0) { var rp = F(my, "RankParent"); Rank(rp, li2.rank); var pc = F(my, "Percentage"); if (pc != null) pc.gameObject.SetActive(false); } else { var rp = F(my, "RankParent"); if (rp != null) rp.gameObject.SetActive(false); var pc = F(my, "Percentage"); if (pc != null) { pc.gameObject.SetActive(true); Txt(pc, L("top_display", "Top _$$_%").Replace("_$$_", (li2 != null ? li2.percent : 0f).ToString("F2", CultureInfo.InvariantCulture))); } } Txt(F(my, "Score"), (li2 != null ? li2.score : 0).ToString()); }
            Debug.Log("[BBPC.God] leaderboard: filas=" + rows.Length + " me=" + (data.me != null && data.me.user != null ? data.me.user.screen_name : "-") + " min=" + data.min_leader_score + " can_challenge=" + data.can_challenge);
        }

        private Transform BuildCell(Transform content, int i, float h)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredSummon.Pack }); var sc = Array.Find(pack.scenes, s => s.name == "GodLeaderboardCell");
            var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); built.Add(tree.Root);
            var go = tree.Find("GodLeaderboardCell"); go.transform.SetParent(content, false);
            var rt = (RectTransform)go.transform; rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1); rt.anchoredPosition = new Vector2(0, -i * h); rt.sizeDelta = new Vector2(0, h); rt.localScale = Vector3.one;
            return go.transform;
        }
        private void Rank(Transform parent, int rank)
        {
            if (parent == null) return; var img = F(parent, "RankImage"); var txt = F(parent, "Rank"); bool medal = rank >= 1 && rank <= 3;
            if (img != null) { img.gameObject.SetActive(medal); if (medal && img.TryGetComponent<Image>(out var im) && medals[rank - 1] != null) im.sprite = medals[rank - 1]; }
            if (txt != null) { txt.gameObject.SetActive(!medal); Txt(txt, rank.ToString()); }
        }
        private void Player(Transform cell, LbLeader m)
        {
            var u = m != null ? m.user : null; if (u == null) return;
            var icon = F(cell, "BFIcon");
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && u.avatar != null) { icon.gameObject.SetActive(true); var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; var bfc = F(cell, "BFCover") as RectTransform; if (bfc != null) b.fitBox = bfc.rect.size; /* BFCoverComponent.UpdateRole(referencedSize) */ b.Bind(covers, u.avatar, raw, null, true, true); }
            var nr = F(cell, "Name&Rank"); string gname = (m.guild != null ? m.guild.guild_name : null) ?? (u.guild != null ? u.guild.guild_name : null);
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
