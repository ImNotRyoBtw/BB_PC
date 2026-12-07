using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    public sealed class RecoveredGuildInviteRow { public RecoveredGuildInfo guild; public RecoveredFriendInfo player; public long ts; }
    public sealed class RecoveredGuildInviteList { public RecoveredGuildInviteRow[] items; }

    // PendingGuildInvitationDialog (GET guild/invite/pending, items[{guild,player,ts}]) y GuildMemberManagementDialog (More del clan). Los POST (invite/process, member/*, quit, disband) NO se envian: solo log con body.
    public sealed partial class RecoveredFriendsDialog
    {
        private RecoveredUiTree pendInvTree, mgmtTree;

        private IEnumerator ShowPendingInvites()
        {
            Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_offer_list/enter");
            pendInvTree = GuildBuild("PendingGuildInvitationDialog", 1510);
            Wire(pendInvTree, "Close", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref pendInvTree); });
            Wire(pendInvTree, "RefuseButton", () => Debug.Log("[BBPC.Guild] POST guild/invite/process (dry-run, NO enviado) refuse all"));
            GuildWheel(true); string body = null;
            yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildInvitePending, b => body = b);
            GuildWheel(false);
            if (pendInvTree == null || body == null) { if (body == null) Debug.LogWarning("[BBPC.Guild] guild/invite/pending sin respuesta"); yield break; }
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(GuildDir, "guild_invite_pending.json"), body); } catch { }
            try
            {
                var d = RecoveredReadContracts.Data<RecoveredGuildInviteList>(body);
                var sr = pendInvTree.Root.GetComponentInChildren<ScrollRect>(true); if (sr == null) yield break;
                ConfigureScrollRect(sr); int n = 0;
                if (d != null && d.items != null) foreach (var it in d.items)
                {
                    if (it == null || it.guild == null) continue;
                    var cell = NewGuildCell("GuildInvitationInfoCell", sr.content); if (cell == null) continue; n++;
                    var g = it.guild; SetT(cell, "Name", g.guild_name ?? ""); SetT(cell, "Lv", "Lv." + g.level); SetT(cell, "Member", g.current_player_count + "/" + g.max_player_count);
                    if (g.leader != null) { if (g.leader.guild != null) g.leader.guild = null; if (g.leader.user != null) g.leader.user.guild = null; var ld = cell.Find("Leader"); if (ld != null) BindPlayer(ld, g.leader, false); }
                    string gid = g.guild_id;
                    WireButton(cell, "Accept", () => Debug.Log("[BBPC.Guild] Tracker click_accept; POST guild/invite/process (dry-run, NO enviado) guild_id=" + gid));
                    WireButton(cell, "Refuse", () => Debug.Log("[BBPC.Guild] Tracker click_reject; POST guild/invite/process (dry-run, NO enviado) guild_id=" + gid));
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
                Debug.Log("[BBPC.Guild] invitaciones pendientes: " + n);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Guild] invitaciones no parseadas: " + e.Message); }
        }

        // GuildMemberManagementDialog: titulo/Lv., elegibilidad (min_rank + permiso), N/M miembros, lista GuildManagementPlayerInfoCell con OperationButton.
        private void ShowMemberManagement()
        {
            if (mgmtTree != null || mainData == null || mainData.info == null) return;
            Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_more/enter");
            mgmtTree = GuildBuild("GuildMemberManagementDialog", 1510);
            var info = mainData.info;
            Wire(mgmtTree, "CloseButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref mgmtTree); });
            Wire(mgmtTree, "InfoButton", () => Debug.Log("[BBPC.Guild] Tracker click_introduction (dialogo de informacion: pendiente de portar)"));
            Wire(mgmtTree, "Edit", () => { Debug.Log("[BBPC.Guild] Tracker click_change_name"); ShowChangeName(); });
            Wire(mgmtTree, "ChangeEligibility", () => { Debug.Log("[BBPC.Guild] Tracker click_change_apply_method"); ShowChangeEligibility(); });
            Wire(mgmtTree, "Apply", () => { if (applyTree == null) StartCoroutine(ShowPendingApply()); });
            Wire(mgmtTree, "Invite", () => { if (guildInvTree == null) StartCoroutine(ShowGuildInvitation()); });
            var ttl = mgmtTree.Find("Title"); if (ttl != null) RecoveredRenameDialog.SetText(ttl.transform, info.guild_name ?? "");
            var lvl = mgmtTree.Find("Lv"); if (lvl != null) RecoveredRenameDialog.SetText(lvl.transform, "Lv." + info.level);
            var mt = mgmtTree.Find("MembersText"); if (mt != null) RecoveredRenameDialog.SetText(mt.transform, RecoveredLocalization.Text("vs_clan_main_members", "_$$_ Players").Replace("_$$_", info.current_player_count + "/" + info.max_player_count));
            int perm = info.eligibility != null && info.eligibility.permission_type.HasValue ? info.eligibility.permission_type.Value : 0;
            var pt = mgmtTree.Find("Permission"); if (pt != null) RecoveredRenameDialog.SetText(pt.transform, perm == 1 ? RecoveredLocalization.Text("vs_clan_permission_free_short", "Free") : RecoveredLocalization.Text("vs_clan_permission_apply_short", "Apply"));
            var rk = mgmtTree.Find("Rank"); if (rk != null && info.eligibility != null && info.eligibility.min_rank.HasValue && rk.TryGetComponent<Image>(out var rim)) { var sp = GuildRankSprite(info.eligibility.min_rank.Value); if (sp != null) rim.sprite = sp; }
            int acc = Acc(myDuty);
            var ve = mgmtTree.Find("Edit"); if (ve != null) ve.SetActive((acc & 128) != 0);
            var va = mgmtTree.Find("Apply"); if (va != null) { va.SetActive((acc & 32) != 0); var rn = va.transform.Find("RedIconImage"); if (rn != null) { rn.gameObject.SetActive(mainData.pending_count > 0); var nt = rn.Find("NumText"); if (nt != null) RecoveredRenameDialog.SetText(nt, mainData.pending_count.ToString()); } }
            var vi = mgmtTree.Find("Invite"); if (vi != null) vi.SetActive((acc & 64) != 0);
            var vc = mgmtTree.Find("ChangeEligibility"); if (vc != null) vc.SetActive((acc & 512) != 0);
            var op = mgmtTree.Find("OperationPopupMask"); if (op != null) op.SetActive(false);
            var sr = mgmtTree.Find("Players") != null ? mgmtTree.Find("Players").GetComponentInChildren<ScrollRect>(true) : null;
            if (sr == null || mainMembers == null) return;
            ConfigureScrollRect(sr); string me = frontend.Services.Identity != null ? frontend.Services.Identity.Auid : null; int n = 0;
            foreach (var m in mainMembers)
            {
                var cell = NewGuildCell("GuildManagementPlayerInfoCell", sr.content); if (cell == null) continue; n++;
                var gpi = cell.Find("GuildPlayerInfo"); if (gpi == null) continue;
                var bfi = gpi.Find("BFCover/BFIcon"); if (bfi != null) { var cb = bfi.GetComponent<RecoveredCoverBinding>() ?? bfi.gameObject.AddComponent<RecoveredCoverBinding>(); cb.fitBox = new Vector2(100f, 104f); }
                BindPlayer(gpi, m);
                int duty = m.guild != null ? m.guild.guild_duty : 0;
                var lm = gpi.Find("Leader"); if (lm != null) lm.gameObject.SetActive(duty == 10); var vm = gpi.Find("ViceLeader"); if (vm != null) vm.gameObject.SetActive(duty == 8);
                bool isMe = me != null && m.user != null && m.user.auid == me; var ym = gpi.Find("You"); if (ym != null) ym.gameObject.SetActive(isMe);
                bool off = m.game_state == 0; string txt = GameStateText(m);
                var st = gpi.Find("Status"); if (st != null) { st.gameObject.SetActive(!off); if (st.TryGetComponent<Text>(out var t1)) t1.text = txt; }
                var so = gpi.Find("OfflineStatus"); if (so != null) { so.gameObject.SetActive(off); if (so.TryGetComponent<Text>(out var t2)) t2.text = txt; }
                var ob = cell.Find("OperationButton"); if (ob != null) ob.gameObject.SetActive(!isMe || myDuty != 10);
                var cap = m; var obt = ob != null ? ob : null; WireButton(cell, "OperationButton", () => ShowOperations(cap, obt));
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
            Debug.Log("[BBPC.Guild] GuildMemberManagementDialog abierto: miembros=" + n);
        }
    }
}
