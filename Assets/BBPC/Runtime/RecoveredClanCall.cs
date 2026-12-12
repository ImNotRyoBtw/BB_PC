using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // GuildGameInvitationDialog ("Clan Call"): el "+" de las salas de partida de clan (BossFightPreparePresenter / GuildTeamVSPreparePresenter / GuildWorldBossPreparePresenter, DialogTool -> DialogManager.GetDialog<GuildGameInvitationDialog>).
    // Muestra solo GuildGameInvitationPanel: titulo, "n/max Players" (membersTitle), refresco (Refresh) y la lista de miembros (GuildGameInvitationPlayerInfoCell, boton Invite si el jugador esta libre).
    // Pack local d4f7a2c9... = UiPackWorker.exe sobre guilddialog_assets_all_b0e20404... raiz GuildGameInvitationDialog (las celdas salen del pack b0e20404...). Foto original: uploads\Clan 05-31-28 / 05-32-10.
    // Invitar = WS 950 refer_type 3 (SendGuildInvite): dry-run en pruebas. Solo se abre por llamada explicita (salas de clan; los POST de creacion de sala de clan siguen en dry-run).
    public sealed partial class RecoveredFriendsDialog
    {
        public const string ClanCallMd5 = "d4f7a2c9e1b84b3f9a6c0e5d7b1f3a48";
        private RecoveredUiTree clanTree; private Transform clanHolder; private ScrollRect clanSr; private bool clanBusy;

        public bool ClanCallOpen { get { return clanTree != null || clanBusy; } }
        public void OpenClanCall() { if (!ClanCallOpen) StartCoroutine(ClanCallRoutine()); }
        public void CloseClanCall() { clanSr = null; Kill(ref clanTree); if (clanHolder != null) Destroy(clanHolder.gameObject); clanHolder = null; }

        private IEnumerator ClanCallRoutine()
        {
            clanBusy = true;
            Debug.Log("[BBPC.Friends] Tracker battle_mode/clan_call_open (GuildGameInvitationDialog)");
            try
            {
                var cp = RecoveredUiPacks.Load(new RemoteSongFile { md5 = ClanCallMd5 }); var gp = RecoveredUiPacks.Load(new RemoteSongFile { md5 = GuildDialogMd5 });
                if (cp == null || gp == null) { Debug.LogWarning("[BBPC.Friends] GuildGameInvitationDialog: " + RecoveredUiPacks.LastError); clanBusy = false; yield break; }
                invPack = gp; guildMembers = null; guildShown = 0;
                clanHolder = Overlay("ClanCall", 1550);
                clanTree = BuildDialog(cp, "GuildGameInvitationDialog", clanHolder, 1550);
                EnsureRaycasters(clanHolder);
                Wire(clanTree, "CloseButton", CloseClanCall);
                Wire(clanTree, "Refresh", () => StartCoroutine(ClanCallFill()));
                var sv = clanTree.Find("Scroll View"); clanSr = sv != null ? sv.GetComponent<ScrollRect>() : null;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] GuildGameInvitationDialog fallo: " + e); CloseClanCall(); clanBusy = false; yield break; }
            clanBusy = false;
            yield return ClanCallFill();
        }

        // GuildGameInvitationPanel.Refresh: GET guild/detail {guild_id, vtag}; "full" = miembros con estado; info.current/max_player_count.
        private IEnumerator ClanCallFill()
        {
            var prof = frontend.Account != null && frontend.Account.ServerProfile != null ? frontend.Account.ServerProfile.user : null; string gid = prof != null ? (prof.guild != null ? prof.guild.guild_id : prof.guild_id) : null;
            string body = null;
            if (string.IsNullOrEmpty(gid))
            {
                // Solo dry-run (pruebas): respuesta real grabada de guild/detail (LOG_NET_v3, cuenta con clan), como la pestana de clan de la invitacion.
                string sim = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/guild_detail.json");
                if (dryRunSocial && System.IO.File.Exists(sim)) { body = System.IO.File.ReadAllText(sim); Debug.Log("[BBPC.Friends] Clan Call: guild/detail SIMULADO (dry-run, respuesta grabada)"); }
                else { Debug.Log("[BBPC.Friends] Clan Call: sin clan en el perfil"); yield break; }
            }
            else yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildDetail, b => body = b, new Dictionary<string, string> { { "guild_id", gid }, { "vtag", "" } });
            if (clanTree == null || body == null) yield break;
            try
            {
                int fi = body.IndexOf("\"full\"", StringComparison.Ordinal); int a = fi < 0 ? -1 : body.IndexOf('[', fi); if (a < 0) yield break;
                int depth = 0, b2 = -1; bool str = false;
                for (int k = a; k < body.Length; k++) { char c = body[k]; if (str) { if (c == (char)92) k++; else if (c == '"') str = false; continue; } if (c == '"') str = true; else if (c == '[') depth++; else if (c == ']' && --depth == 0) { b2 = k; break; } }
                if (b2 < 0) yield break;
                string rest = body.Substring(a, b2 - a + 1); var pl = new List<string>();
                for (;;) { string pj = ObjectOf(rest, "player", out rest); if (pj == null) break; pl.Add(pj); }
                var d = RecoveredReadContracts.ReadFriendList("{\"status\":1,\"data\":{\"friends\":[" + string.Join(",", pl.ToArray()) + "]}}");
                if (d == null || d.friends == null) yield break;
                string r2; string info = ObjectOf(body, "info", out r2); long cur = LongOf(info, "current_player_count"), max = LongOf(info, "max_player_count");
                var mt = clanTree.Find("MembersText"); if (mt != null && mt.TryGetComponent<Text>(out var mtx)) mtx.text = RecoveredLocalization.Text("vs_clan_main_members", "_$$_ Players").Replace("_$$_", cur + "/" + max);
                // GuildGameInvitationPanel: sin entradas del propio jugador (la foto no lo muestra) -> se excluye al usuario.
                string me = frontend.Services.Identity != null ? frontend.Services.Identity.Auid : null;
                var list = new List<RecoveredFriendInfo>(d.friends); list.RemoveAll(m => m != null && m.user != null && m.user.auid == me);
                foreach (Transform ch in clanSr.content) Destroy(ch.gameObject);
                guildMembers = SortByState(list); guildShown = 0; AppendGuildMembers();
                Debug.Log("[BBPC.Friends] Clan Call: miembros=" + guildMembers.Count + " " + cur + "/" + max);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] Clan Call fallo: " + e); }
        }
    }
}
