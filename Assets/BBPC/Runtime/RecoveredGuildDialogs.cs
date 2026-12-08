using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    public sealed class RecoveredGuildApplyRow { public RecoveredFriendInfo player; public long ts; }
    public sealed class RecoveredGuildApplyList { public RecoveredGuildApplyRow[] items; }

    // Dialogos secundarios del clan. GuildFunctionAccessibility (dump.cs): Transfer 2, Remove 4, Quit 8, Disband 16, DealPendingApply 32, Invite 64, EditName 128, EditDescription 256, EditEligibility 512, AssignViceLeader 1024, PopupLevelUp 2048.
    // GuildDutyHelper.ToAccessibility (Ghidra 0x2BB4F08): duty 0 -> 8; 8 (vice) -> 0xb6c; 10 (lider) -> 0xff6. TODOS los POST son dry-run (log "POST ... (dry-run, NO enviado) body=").
    public sealed partial class RecoveredFriendsDialog
    {
        private RecoveredUiTree applyTree, guildInvTree, newGuildTree, chNameTree, chEligTree, lvTree; private int myDuty = 0; private readonly string[] rankKeys = { "rank_bronze", "rank_silver", "rank_gold", "rank_Platinum", "rank_Diamond", "rank_Crown", "rank_Master", "rank_Legend", "rank_BeatGod" };
        private static readonly int[] rankVals = { 100, 200, 300, 400, 500, 550, 600, 700, 800 };
        private static int Acc(int duty) { return duty == 0 ? 8 : duty == 8 ? 0xb6c : duty == 10 ? 0xff6 : 8; }
        private void GuildDry(string route, string body) { Debug.Log("[BBPC.Guild] POST " + route + " (dry-run, NO enviado) body=" + body); }
        private static string Cid() { return "\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\""; }
        private static string Q(string v) { return RecoveredRenameDialog.Quote(v); }
        private List<string> RankLabels() { var l = new List<string>(); for (int i = 0; i < rankKeys.Length; i++) l.Add(RecoveredLocalization.Text(rankKeys[i], rankKeys[i])); return l; }
        // El builder del pack no crea Dropdown/Toggle: se monta el Dropdown de Unity con el Template del prefab (Template/Viewport/Content/Item[Toggle: Item Background, Item Checkmark, Item Icon, Item Label]); caption = Label (+Icon en rangos).
        private void FillDropdown(RecoveredUiTree t, string name, List<string> opts, int idx)
        {
            var g = t.Find(name); if (g == null) { Debug.LogWarning("[BBPC.Guild] dropdown " + name + " ausente"); return; }
            bool rank = name == "RankDropdown";
            var dd = g.GetComponent<Dropdown>() ?? g.AddComponent<Dropdown>();
            var tpl = g.transform.Find("Template") as RectTransform; if (tpl == null) { Debug.LogWarning("[BBPC.Guild] dropdown " + name + " sin Template"); return; }
            var vp = tpl.Find("Viewport"); var content = vp != null ? vp.Find("Content") as RectTransform : null; var item = content != null ? content.Find("Item") : null; if (item == null) { Debug.LogWarning("[BBPC.Guild] dropdown " + name + " sin Item"); return; }
            var tg = item.GetComponent<Toggle>() ?? item.gameObject.AddComponent<Toggle>();
            Func<string, Image> im = n => { var x = item.Find(n); return x != null ? x.GetComponent<Image>() : null; };
            tg.targetGraphic = im("Item Background"); tg.graphic = im("Item Checkmark"); tg.isOn = true;
            var sr = tpl.GetComponent<ScrollRect>(); if (sr != null) { if (sr.content == null) sr.content = content; if (sr.viewport == null) sr.viewport = vp as RectTransform; }
            dd.template = tpl;
            var lb = g.transform.Find("Label"); dd.captionText = lb != null ? lb.GetComponent<Text>() : null;
            var il = item.Find("Item Label"); dd.itemText = il != null ? il.GetComponent<Text>() : null;
            var ic = g.transform.Find("Icon"); var iic = item.Find("Item Icon");
            if (rank) { dd.captionImage = ic != null ? ic.GetComponent<Image>() : null; dd.itemImage = iic != null ? iic.GetComponent<Image>() : null; }
            else { if (ic != null) ic.gameObject.SetActive(false); if (iic != null) iic.gameObject.SetActive(false); }
            dd.options.Clear();
            for (int i = 0; i < opts.Count; i++) dd.options.Add(new Dropdown.OptionData(opts[i], rank ? GuildRankSprite(rankVals[Mathf.Clamp(i, 0, rankVals.Length - 1)]) : null));
            dd.value = idx; dd.RefreshShownValue();
            var rg = g.GetComponent<Graphic>(); if (rg != null) rg.raycastTarget = true;
        }
        private int DropVal(RecoveredUiTree t, string name) { var g = t.Find(name); return g != null && g.TryGetComponent<Dropdown>(out var dd) ? dd.value : 0; }
        private void SetDiamonds(RecoveredUiTree t) { var dt = t.Find("DiamondsText"); if (dt != null) RecoveredRenameDialog.SetText(dt.transform, frontend.Account.Wealth != null ? frontend.Account.Wealth.diamond.ToString() : "0"); }

        // ---- CreateGuildDialog (Outside.Create): nombre (max 10, GuildManager.GuildNameMaxCharacters), metodo, rango minimo, coste 1000 diamantes (get_CreateGuildDiamondAmount) ----
        public void TestCreateGuild() { ShowCreateGuild(); } // solo driver
        private void ShowCreateGuild()
        {
            if (newGuildTree != null) return;
            newGuildTree = GuildBuild("CreateGuildDialog", 1510);
            Wire(newGuildTree, "Close", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref newGuildTree); });
            var cd = newGuildTree.Find("Diamond"); if (cd != null) RecoveredRenameDialog.SetText(cd.transform, "1000");
            SetDiamonds(newGuildTree); var fmt = newGuildTree.Find("Format"); if (fmt != null) RecoveredRenameDialog.SetText(fmt.transform, RecoveredLocalization.Text("vs_clan_create_name_format_label", "Up to 10 characters")); // LocalizedDynamicConfigText
            var field = newGuildTree.Find("Field"); InputField inp = null; if (field != null && field.TryGetComponent<InputField>(out inp)) inp.characterLimit = 10;
            FillDropdown(newGuildTree, "PermissionDropdown", new List<string> { RecoveredLocalization.Text("vs_clan_permission_free", "Free to Join"), RecoveredLocalization.Text("vs_clan_permission_apply", "Apply to Join") }, 0);
            FillDropdown(newGuildTree, "RankDropdown", RankLabels(), 0);
            Wire(newGuildTree, "Create", () =>
            {
                string n = inp != null ? inp.text : ""; if (string.IsNullOrEmpty(n)) { Debug.Log("[BBPC.Guild] crear clan: nombre vacio"); return; }
                int perm = DropVal(newGuildTree, "PermissionDropdown") == 0 ? 1 : 0; int mr = rankVals[Mathf.Clamp(DropVal(newGuildTree, "RankDropdown"), 0, rankVals.Length - 1)];
                GuildDry("guild/create", "{" + Cid() + ",\"name\":" + Q(n) + ",\"diamonds\":1000,\"eligibility\":{\"permission_type\":" + perm + ",\"min_rank\":" + mr + "}}");
            });
            Debug.Log("[BBPC.Guild] CreateGuildDialog abierto");
        }

        // ---- PendingGuildApplyDialog (Management.Apply, DealPendingApply): GET guild/apply/pending items[{player,ts}] ----
        private IEnumerator ShowPendingApply()
        {
            Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_candidate_list/enter");
            applyTree = GuildBuild("PendingGuildApplyDialog", 1520);
            Wire(applyTree, "Close", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref applyTree); });
            string gid = mainGuildId;
            Wire(applyTree, "AcceptButton", () => { Debug.Log("[BBPC.Guild] Tracker click_accept_all"); GuildDry("guild/apply/process", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"player_ids\":[...todos],\"reply\":1}"); });
            Wire(applyTree, "RefuseButton", () => { Debug.Log("[BBPC.Guild] Tracker click_reject_all"); GuildDry("guild/apply/process", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"player_ids\":[...todos],\"reply\":2}"); });
            GuildWheel(true); string body = null;
            if (dryRunSocial) { Debug.Log("[BBPC.Guild] guild/apply/pending SIMULADO: sin muestra grabada, lista vacia"); body = "{\"status\":1,\"data\":{\"items\":[]}}"; }
            else yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildApplyPending, b => body = b);
            GuildWheel(false);
            if (applyTree == null || body == null) yield break;
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(GuildDir, "guild_apply_pending.json"), body); } catch { }
            try
            {
                var d = RecoveredReadContracts.Data<RecoveredGuildApplyList>(body);
                var sr = applyTree.Root.GetComponentInChildren<ScrollRect>(true); if (sr == null) yield break; ConfigureScrollRect(sr); int n = 0;
                if (d != null && d.items != null) foreach (var it in d.items)
                {
                    if (it == null || it.player == null) continue;
                    var cell = NewGuildCell("GuildApplyInfoCell", sr.content); if (cell == null) continue; n++;
                    BindPlayer(cell, it.player); string pid = PlayerIdOf(it.player);
                    WireButton(cell, "Accept", () => { Debug.Log("[BBPC.Guild] Tracker click_accept"); GuildDry("guild/apply/process", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"player_ids\":[" + Q(pid) + "],\"reply\":1}"); });
                    WireButton(cell, "Refuse", () => { Debug.Log("[BBPC.Guild] Tracker click_reject"); GuildDry("guild/apply/process", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"player_ids\":[" + Q(pid) + "],\"reply\":2}"); });
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content); Debug.Log("[BBPC.Guild] solicitudes pendientes: " + n);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Guild] solicitudes no parseadas: " + e.Message); }
        }

        // ---- GuildInvitationDialog (Management.Invite): amigos que no estan en el clan, boton Invite -> POST guild/invite {client_id, guild_id, player_id, refer, extra} ----
        private IEnumerator ShowGuildInvitation()
        {
            guildInvTree = GuildBuild("GuildInvitationDialog", 1520);
            Wire(guildInvTree, "CloseButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref guildInvTree); });
            GuildWheel(true); RecoveredFriendListData data = null; bool done = false;
            yield return frontend.Services.FetchFriendList("", d => { data = d; done = true; });
            GuildWheel(false);
            if (guildInvTree == null || !done || data == null) yield break;
            var sr = guildInvTree.Root.GetComponentInChildren<ScrollRect>(true); if (sr == null) yield break; ConfigureScrollRect(sr);
            var list = new List<RecoveredFriendInfo>(data.friends ?? new RecoveredFriendInfo[0]); string gid = mainGuildId; int n = 0;
            foreach (var f in list)
            {
                if (f == null || f.user == null) continue; if (f.guild != null && !string.IsNullOrEmpty(f.guild.guild_id)) continue;
                var cell = NewGuildCell("GuildBuddyListCell", sr.content); if (cell == null) continue; n++;
                BindPlayer(cell, f); string pid = PlayerIdOf(f);
                foreach (var nm in new[] { "FullText", "ApplyText", "StatusText" }) { var tt = cell.Find("GuildStatusButtonElement/" + (nm == "StatusText" ? nm : "StatusCell/" + nm)); if (tt != null) tt.gameObject.SetActive(false); }
                var ab = cell.Find("GuildStatusButtonElement/StatusCell/ApplyButton"); if (ab != null) ab.gameObject.SetActive(true);
                WireButton(cell, "GuildStatusButtonElement/StatusCell/ApplyButton", () => GuildDry("guild/invite", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"player_id\":" + Q(pid) + ",\"refer\":0}"));
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content); Debug.Log("[BBPC.Guild] GuildInvitationDialog: amigos sin clan=" + n);
        }

        // ---- GuildChangeNameDialog / GuildChangeEligibilityDialog (POST guild/profile {client_id, guild_id, edit_type, new_str | eligibility, diamond}) ----
        private void ShowChangeName()
        {
            if (chNameTree != null || mainData == null) return;
            chNameTree = GuildBuild("GuildChangeNameDialog", 1520);
            Wire(chNameTree, "Close", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref chNameTree); });
            SetDiamonds(chNameTree); var cd = chNameTree.Find("Diamond"); if (cd != null) RecoveredRenameDialog.SetText(cd.transform, "1000"); // GuildChangeNameDialog.Start (Ghidra 0x2BBC570): diamondText = 1000 constante
            var field = chNameTree.Find("Field"); InputField inp = null; if (field != null && field.TryGetComponent<InputField>(out inp)) { inp.characterLimit = 10; inp.text = mainData.info.guild_name ?? ""; }
            string gid = mainGuildId;
            Wire(chNameTree, "Create", () => GuildDry("guild/profile", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"edit_type\":0,\"new_str\":" + Q(inp != null ? inp.text : "") + ",\"diamond\":1000}"));
        }
        private void ShowChangeEligibility()
        {
            if (chEligTree != null || mainData == null) return;
            chEligTree = GuildBuild("GuildChangeEligibilityDialog", 1520);
            Wire(chEligTree, "Close", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref chEligTree); });
            var el = mainData.info.eligibility; int perm = el != null && el.permission_type.HasValue ? el.permission_type.Value : 0; int mr = el != null && el.min_rank.HasValue ? el.min_rank.Value : 100;
            FillDropdown(chEligTree, "PermissionDropdown", new List<string> { RecoveredLocalization.Text("vs_clan_permission_free", "Free to Join"), RecoveredLocalization.Text("vs_clan_permission_apply", "Apply to Join") }, perm == 1 ? 0 : 1);
            FillDropdown(chEligTree, "RankDropdown", RankLabels(), Mathf.Max(0, Array.IndexOf(rankVals, mr)));
            string gid = mainGuildId;
            Wire(chEligTree, "Create", () => GuildDry("guild/profile", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"edit_type\":1,\"eligibility\":{\"permission_type\":" + (DropVal(chEligTree, "PermissionDropdown") == 0 ? 1 : 0) + ",\"min_rank\":" + rankVals[Mathf.Clamp(DropVal(chEligTree, "RankDropdown"), 0, rankVals.Length - 1)] + "}}"));
        }

        // ---- GuildLevelUpDialog (GuildMainDialog.TryShowUpgradePopup): LevelInfo antes/despues (Level, MaxPlayerCount, ViceLeaderCount). El "antes" sale del ultimo estado visto (PlayerPrefs) ----
        private void TryLevelUp(RecoveredGuildDetailData d)
        {
            if (d == null || d.info == null || string.IsNullOrEmpty(d.info.guild_id)) return;
            string key = "BBPC.Guild.Lv." + d.info.guild_id; string cur = d.info.level + "," + d.info.max_player_count + "," + d.vice_leader_count; string old = PlayerPrefs.GetString(key, "");
            PlayerPrefs.SetString(key, cur); PlayerPrefs.Save();
            if (string.IsNullOrEmpty(old)) return; var p = old.Split(',');
            int l0, m0, v0; if (p.Length != 3 || !int.TryParse(p[0], out l0) || !int.TryParse(p[1], out m0) || !int.TryParse(p[2], out v0) || l0 >= d.info.level) return;
            if ((Acc(myDuty) & 2048) == 0) return; // PopupLevelUp
            ShowLevelUp(l0, m0, v0, d.info.level, d.info.max_player_count, d.vice_leader_count);
        }
        private void ShowLevelUp(int l0, int m0, int v0, int l1, int m1, int v1)
        {
            if (lvTree != null) return;
            lvTree = GuildBuild("GuildLevelUpDialog", 1530);
            Wire(lvTree, "Close", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref lvTree); });
            Action<string, string> s = (n, v) => { var g = lvTree.Find(n); if (g != null) RecoveredRenameDialog.SetText(g.transform, v); };
            s("ValLvBefore", l0.ToString()); s("ValLvAfter", l1.ToString()); s("ValnMemberBefore", m0.ToString()); s("ValnMemberAfter", m1.ToString()); s("ValnVLeaderBefore", v0.ToString()); s("ValnVLeaderAfter", v1.ToString());
            Debug.Log("[BBPC.Guild] GuildLevelUpDialog " + l0 + "->" + l1 + " miembros " + m0 + "->" + m1 + " vice " + v0 + "->" + v1);
        }
        public void TestSetGuildLevelPref() { PlayerPrefs.SetString("BBPC.Guild.Lv.fvznfw", "29,96,5"); PlayerPrefs.Save(); }

        // ---- Popup de operaciones (GuildMemberManagementPanel.Show + GetMemberManagementAccessibility, Ghidra 0x2BD5BAC): mascara = esMio ? Quit|Disband : Transfer|AssignVice; Remove (4) si el rango del objetivo < el mio ----
        private void ShowOperations(RecoveredFriendInfo target, Transform at)
        {
            if (mgmtTree == null) return;
            var mask = mgmtTree.Find("OperationPopupMask"); if (mask == null) return;
            string me = frontend.Services.Identity != null ? frontend.Services.Identity.Auid : null; bool isMe = me != null && target.user != null && target.user.auid == me;
            int tduty = target.guild != null ? target.guild.guild_duty : 0; bool s16 = frontend.Services.Season != null && frontend.Services.Season.season_id > 15;
            int a = Acc(myDuty); int m = isMe ? 0x18 : 0x402; int r = (a & m & ~7) | (a & m & 3) | (tduty < myDuty ? 4 : 0); if (!s16) r &= ~0x400;
            int viceNow = 0; if (mainMembers != null) foreach (var x in mainMembers) if (x.guild != null && x.guild.guild_duty == 8) viceNow++;
            bool vacancy = mainData != null && viceNow < mainData.vice_leader_count;
            Func<string, GameObject> g = n => { var o = mgmtTree.Find(n); return o; };
            Action<string, bool, Action> item = (n, on, act) => { var o = g(n); if (o == null) return; o.SetActive(on); if (on) WireItem(o, act); };
            string pid = PlayerIdOf(target), gid = mainGuildId;
            item("Transfer", (r & 2) != 0, () => Confirm("vs_clan_confirm_transfer", "click_transfer_leader", () => GuildDry("guild/member/designate", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"player_id\":" + Q(pid) + ",\"guild_duty\":10}")));
            item("DesigateViceLeader", (r & 0x400) != 0 && tduty != 8 && vacancy, () => Confirm("vs_clan_confirm_desigate_vice_leader", "click_set_vice_leader", () => GuildDry("guild/member/designate", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"player_id\":" + Q(pid) + ",\"guild_duty\":8}")));
            item("DismissViceLeader", (r & 0x400) != 0 && tduty == 8, () => Confirm("vs_clan_confirm_dismiss_vice_leader", "click_cancel_vice_leader", () => GuildDry("guild/member/designate", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"player_id\":" + Q(pid) + ",\"guild_duty\":0}")));
            item("Remove", (r & 4) != 0, () => Confirm("vs_clan_confirm_remove", "click_kick_out", () => GuildDry("guild/member/remove", "{" + Cid() + ",\"guild_id\":" + Q(gid) + ",\"player_id\":" + Q(pid) + "}")));
            item("Quit", (r & 8) != 0, () => Confirm("vs_clan_confirm_quit", "click_leave_clan", () => GuildDry("guild/quit", "{" + Cid() + ",\"guild_id\":" + Q(gid) + "}")));
            item("Disband", (r & 16) != 0, () => Confirm("vs_clan_confirm_disband", "click_disband", () => GuildDry("guild/disband", "{" + Cid() + ",\"guild_id\":" + Q(gid) + "}")));
            var pivot = mask.transform.Find("Pivot"); if (pivot != null && at != null) pivot.position = at.position;
            mask.SetActive(true); RecoveredRenameDialog.Wire(mask, () => mask.SetActive(false));
            Debug.Log("[BBPC.Guild] popup de operaciones id=" + pid + " mascara=0x" + r.ToString("x") + " vacante vice=" + vacancy);
        }
        private static void WireItem(GameObject o, Action act) { var b = o.GetComponent<Button>() ?? o.GetComponentInChildren<Button>(true); if (b == null) b = o.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => act()); }
        // ShowSecondaryConfirm(onConfirm, verb, object): confirmacion antes de cada operacion (aqui: aviso con OK; la accion es dry-run).
        private void Confirm(string key, string tracker, Action ok)
        {
            Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_more/" + tracker);
            RecoveredRenameDialog.Info(frontend, "", RecoveredLocalization.Text(key, key), false, ok);
        }
    }
}
