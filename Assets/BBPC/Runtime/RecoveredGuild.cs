using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Respuestas de clan (GuildHelper, nombres JSON de los JsonProperty de dump.cs 6.0.6).
    public sealed class RecoveredGuildElig { public int? permission_type, min_rank; } // PermissionType: 0 NeedApply, 1 Free; min_rank = Ranks (100 Bronze .. 800 BeatGod)
    public sealed class RecoveredGuildInfo { public string guild_id, guild_name; public int level, max_player_count, current_player_count; public RecoveredFriendInfo leader; public RecoveredGuildElig eligibility; }
    public sealed class RecoveredGuildRel { public RecoveredGuildInfo info; public int relation; } // Relation: 0 Unapplied, 1 Applied, 2 Member
    public sealed class RecoveredGuildListData { public RecoveredGuildRel[] guilds; }
    public sealed class RecoveredGuildIntroGuild { public string guild_id, guild_name; public int guild_duty; }
    public sealed class RecoveredGuildIntroData { public RecoveredGuildIntroGuild guild; public int status; public string description; }
    public sealed class RecoveredGuildMemberRow { public RecoveredFriendInfo player; public RecoveredGuildGameStatus status; } // GuildRealTimePlayerInfoModel {player,status}
    public sealed class RecoveredGuildIncr { public RecoveredGuildGameStatus status; public int game_state; public long? active_ts; } // GuildPlayerIncrementalDataModel
    public sealed class RecoveredGuildDetailData { public string desc, vtag; public int pending_count, exp, max_exp, vice_leader_count; public RecoveredGuildInfo info; public RecoveredGuildMemberRow[] full; public string[] invited_player_ids; public int type; public Dictionary<string, RecoveredGuildIncr> incremental; }

    // Sistema de clan (GuildManager.SafeShowGuildDialog, Ghidra 0x2BB1960): GET guild/intro; sin clan -> OutsideGuildOperationDialog (Create/Join/Invitations), con clan -> GuildMainDialog.
    // Prefabs del bundle guilddialog (pack b0e20404). Los POST (apply/create/quit...) NO se envian: solo log "[BBPC.Guild] POST ... body=" (regla de pruebas).
    public sealed partial class RecoveredFriendsDialog
    {
        private RecoveredUiData guildPack; private Transform guildHolder; private RecoveredUiTree outsideTree, joinTree, mainTree; private bool guildOpening; private IDisposable guildWheel;
        public bool GuildOpen { get { return outsideTree != null || joinTree != null || mainTree != null || guildOpening; } }
        private static string GuildDir { get { return Application.persistentDataPath; } }

        // VSNormalPanel.GuildButton (<Start>b__7): Tracker click_clan + GuildManager.SafeShowGuildDialog.
        public void OpenGuild() { if (!GuildOpen) StartCoroutine(OpenGuildRoutine()); }
        public void CloseGuild() { Kill(ref lvTree); Kill(ref chEligTree); Kill(ref chNameTree); Kill(ref newGuildTree); Kill(ref guildInvTree); Kill(ref applyTree); Kill(ref mgmtTree); Kill(ref pendInvTree); Kill(ref mainTree); Kill(ref joinTree); Kill(ref outsideTree); if (guildHolder != null) Destroy(guildHolder.gameObject); guildHolder = null; guildOpening = false; }

        private void GuildWheel(bool on)
        {
            if (on && guildWheel == null) { try { guildWheel = RecoveredClaimLoading.Begin(frontend.Navigation.Pages[MainPage.Versus].Root.transform, frontend.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.Guild] rueda: " + e.Message); } }
            else if (!on && guildWheel != null) { guildWheel.Dispose(); guildWheel = null; }
        }

        private bool GuildLoadPack()
        {
            if (guildPack == null) guildPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = GuildDialogMd5 });
            if (guildPack == null) { Debug.LogWarning("[BBPC.Guild] pack guilddialog: " + RecoveredUiPacks.LastError); return false; }
            return true;
        }

        private IEnumerator OpenGuildRoutine()
        {
            guildOpening = true;
            Debug.Log("[BBPC.Guild] Tracker battle_mode/home/click_clan");
            GuildWheel(true);
            string simPath = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/guild_detail.json");
            string gid = null; string body = null; myDuty = 0;
            if (dryRunSocial && System.IO.File.Exists(simPath))
            {   // Cuenta de prueba sin clan: dry-run usa la respuesta real grabada de guild/detail (LOG_NET_v3) para la vista de miembro.
                RecoveredGuildDetailData sd = null;
                try { sd = RecoveredReadContracts.Data<RecoveredGuildDetailData>(System.IO.File.ReadAllText(simPath)); } catch (Exception e) { Debug.LogWarning("[BBPC.Guild] sim: " + e.Message); }
                if (sd != null && sd.info != null) { gid = sd.info.guild_id; myDuty = 10; } // simulacion: cuenta sin clan, se asume lider para ver toda la UI
                Debug.Log("[BBPC.Guild] guild/intro SIMULADO (dry-run): clan " + gid);
            }
            else
            {
                yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildIntro, b => body = b);
                if (body == null) { Debug.LogWarning("[BBPC.Guild] guild/intro sin respuesta"); GuildWheel(false); guildOpening = false; yield break; }
                try { System.IO.File.WriteAllText(System.IO.Path.Combine(GuildDir, "guild_intro.json"), body); } catch { }
                try { var it = RecoveredReadContracts.Data<RecoveredGuildIntroData>(body); gid = it != null && it.guild != null ? it.guild.guild_id : null; myDuty = it != null && it.guild != null ? it.guild.guild_duty : 0; Debug.Log("[BBPC.Guild] guild/intro status=" + (it != null ? it.status : -1) + " guild=" + (gid ?? "-")); }
                catch (Exception e) { Debug.LogWarning("[BBPC.Guild] guild/intro no parseado: " + e.Message); }
            }
            yield return null;
            try
            {
                if (!GuildLoadPack()) { GuildWheel(false); guildOpening = false; yield break; }
                if (string.IsNullOrEmpty(gid)) ShowOutside(); else StartCoroutine(ShowMain(gid));
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Guild] abrir fallo: " + e); CloseGuild(); }
            GuildWheel(false);
            guildOpening = false;
        }

        private Transform GuildOverlay() { if (guildHolder == null) guildHolder = Overlay("Guild", 1500); return guildHolder; }
        private RecoveredUiTree GuildBuild(string scene, int sort)
        {
            var t = BuildDialog(guildPack, scene, GuildOverlay(), sort);
            var cvo = t.Find("Canvas"); if (cvo != null && cvo.TryGetComponent<Canvas>(out var c2)) { c2.overrideSorting = true; c2.sortingOrder = sort; }
            EnsureRaycasters(guildHolder);
            return t;
        }

        // ---- OutsideGuildOperationDialog (Ghidra Start: createButton / joinButton / invitationsButton; Tracker clan_click_create/join/invitation) ----
        private void ShowOutside()
        {
            outsideTree = GuildBuild("OutsideGuildOperationDialog", 1500);
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref outsideTree); if (joinTree == null && mainTree == null && guildHolder != null) { Destroy(guildHolder.gameObject); guildHolder = null; } };
            Wire(outsideTree, "Close", close);
            Wire(outsideTree, "Create", () => { Debug.Log("[BBPC.Guild] Tracker battle_mode/home/clan_click_create"); ShowCreateGuild(); });
            Wire(outsideTree, "Join", () => { Debug.Log("[BBPC.Guild] Tracker battle_mode/home/clan_click_join"); if (joinTree == null) StartCoroutine(ShowJoin()); });
            Wire(outsideTree, "Invitations", () => { Debug.Log("[BBPC.Guild] Tracker battle_mode/home/clan_click_invitation"); if (pendInvTree == null) StartCoroutine(ShowPendingInvites()); });
            var rd = outsideTree.Find("RedIconImage"); if (rd != null) rd.SetActive(false); // RedDotComponent: GuildHintService (invitaciones pendientes), sin datos
            Debug.Log("[BBPC.Guild] OutsideGuildOperationDialog abierto");
        }

        // ---- JoinGuildDialog: SearchBar + RecommendPanel (GET guild/recommend) / SearchPanel (GET guild/search?query) ----
        private List<RecoveredGuildRel> joinModels = new List<RecoveredGuildRel>(); private int joinFilter = 1; private bool joinSearchMode; // JoinGuildRecommendPanel.defaultFilterIndex = 1 (typetree)
        private IEnumerator ShowJoin()
        {
            Debug.Log("[BBPC.Guild] Tracker battle_mode/join_clan/enter");
            joinTree = GuildBuild("JoinGuildDialog", 1510);
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref joinTree); if (outsideTree == null && mainTree == null && guildHolder != null) { Destroy(guildHolder.gameObject); guildHolder = null; } };
            Wire(joinTree, "Close", close);
            joinSearchMode = false; joinFilter = 1;
            var sp = joinTree.Find("SearchPanel"); if (sp != null) sp.SetActive(false);
            var rp = joinTree.Find("RecommendPanel"); if (rp != null) rp.SetActive(true);
            Wire(joinTree, "Filter", () => { joinFilter = (joinFilter + 1) % 2; RefreshJoinList(); });
            Wire(joinTree, "Refresh", () => StartCoroutine(JoinFetch(false)));
            Wire(joinTree, "SearchButton", () => StartCoroutine(JoinSearch()));
            yield return JoinFetch(false);
        }

        private IEnumerator JoinFetch(bool search)
        {
            GuildWheel(true);
            string body = null;
            if (!search) yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildRecommend, b => body = b);
            else
            {
                var it = joinTree != null ? joinTree.Find("InputField") : null; string q = it != null && it.TryGetComponent<InputField>(out var inp) ? inp.text : "";
                yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildSearch, b => body = b, new Dictionary<string, string> { { "query", q } });
            }
            GuildWheel(false);
            if (joinTree == null) yield break;
            if (body == null) { Debug.LogWarning("[BBPC.Guild] guild/" + (search ? "search" : "recommend") + " sin respuesta"); yield break; }
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(GuildDir, search ? "guild_search.json" : "guild_recommend.json"), body); } catch { }
            try
            {
                var d = RecoveredReadContracts.Data<RecoveredGuildListData>(body);
                joinModels = new List<RecoveredGuildRel>(d != null && d.guilds != null ? d.guilds : new RecoveredGuildRel[0]);
                joinSearchMode = search;
                Debug.Log("[BBPC.Guild] guild/" + (search ? "search" : "recommend") + ": " + joinModels.Count + " clanes");
                RefreshJoinList();
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Guild] lista de clanes no parseada: " + e.Message); }
        }

        private IEnumerator JoinSearch()
        {
            var it = joinTree != null ? joinTree.Find("InputField") : null; string q = it != null && it.TryGetComponent<InputField>(out var inp) ? inp.text : "";
            if (string.IsNullOrEmpty(q))
            {   // JoinGuildDialog.ReshowRecommend: sin texto vuelve al panel de recomendados
                var sp = joinTree.Find("SearchPanel"); if (sp != null) sp.SetActive(false); var rp = joinTree.Find("RecommendPanel"); if (rp != null) rp.SetActive(true);
                joinSearchMode = false; yield return JoinFetch(false); yield break;
            }
            Debug.Log("[BBPC.Guild] Tracker battle_mode/join_clan/seached query=" + q);
            var sp2 = joinTree.Find("SearchPanel"); if (sp2 != null) sp2.SetActive(true); var rp2 = joinTree.Find("RecommendPanel"); if (rp2 != null) rp2.SetActive(false);
            yield return JoinFetch(true);
        }

        private int MyRank() { var se = frontend.Services != null ? frontend.Services.Season : null; return se != null && se.has_rank_info ? se.player_rank : 100; } // VSRankModel.GetRank, defecto 100

        // BaseJoinGuildPanel.RefreshFilter: filtros [0] "all" (todos), [1] "vs_clan_filter_applicable" (min_rank <= mi rango); el panel de busqueda usa solo "all".
        private void RefreshJoinList()
        {
            if (joinTree == null) return;
            var panel = joinTree.Find(joinSearchMode ? "SearchPanel" : "RecommendPanel"); if (panel == null) return;
            int fi = joinSearchMode ? 0 : joinFilter;
            var ft = joinTree.Find("FilterText"); if (ft != null && ft.TryGetComponent<Text>(out var ftx)) ftx.text = fi == 0 ? RecoveredLocalization.Text("all", "All") : RecoveredLocalization.Text("vs_clan_filter_applicable", "Available");
            var sr = panel.GetComponentInChildren<ScrollRect>(true); if (sr == null) return;
            ConfigureScrollRect(sr);
            for (int i = sr.content.childCount - 1; i >= 0; i--) Destroy(sr.content.GetChild(i).gameObject);
            int my = MyRank(), n = 0;
            foreach (var m in joinModels)
            {
                if (m == null || m.info == null) continue;
                int minRank = m.info.eligibility != null && m.info.eligibility.min_rank.HasValue ? m.info.eligibility.min_rank.Value : -1;
                if (fi == 1 && minRank > my) continue;
                var cell = NewGuildCell("JoinGuildInfoCell", sr.content); if (cell == null) continue;
                BindJoinCell(cell, m, my); n++;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
            Debug.Log("[BBPC.Guild] lista de clanes mostrada: " + n + "/" + joinModels.Count + " filtro=" + fi);
        }

        private Transform NewGuildCell(string sceneName, Transform content)
        {
            var scene = Array.Find(guildPack.scenes, s => s.name == sceneName);
            if (scene == null) { Debug.LogWarning("[BBPC.Guild] celda " + sceneName + " ausente"); return null; }
            var ct = RecoveredUiBuilder.Build(guildPack, scene, content, frontend.PortraitCamera);
            var cell = ct.Find(sceneName); if (cell == null) { Destroy(ct.Root); return null; }
            cell.transform.SetParent(content, false); Destroy(ct.Root);
            foreach (var g in ct.Objects.Values) if (g != null && (g.name == "Partical" || g.name == "EmoticonComponent" || g.name == "FriendButton" || g.name == "RankEffectController")) g.SetActive(false);
            return cell.transform;
        }

        // GetRankSpriteByRank (RankIconHelper): RankIcon/Ranks/<Nombre>; >=700 RankIcon/<7|8|9> (igual que EntryEffectManager.GetRankCover en el port).
        private static Sprite GuildRankSprite(int rank)
        {
            string n = rank >= 700 ? (rank == 700 ? "RankIcon_8" : rank == 800 ? "RankIcon_9" : "RankIcon_7")
                : "RankMic_" + (rank == 100 ? "Bronze" : rank == 200 ? "Silver" : rank == 300 ? "Gold" : rank == 400 ? "Platinum" : rank == 500 ? "Diamond" : rank == 550 ? "Crown" : rank == 600 ? "Master" : "Bronze");
            return Resources.Load<Sprite>("Recovered606/Sprites/" + n);
        }

        private static void SetT(Transform root, string path, string text) { var t = root.Find(path); if (t != null && t.TryGetComponent<Text>(out var x)) { x.supportRichText = true; x.text = text; } }

        // JoinGuildInfoCell.Refresh + RefreshSharedState (Ghidra 0x2BD9...): GuildLeaderInfoComponent (Name, "Lv.{0}", "{0}/{1}", lider), MinRankParent si S16FeatureOn (temporada > 15) y hay min_rank;
        // Join = Free && minRank<=miRango && relacion!=Applied; Apply = NeedApply && idem; CannotApply = relacion!=Applied && miRango<minRank; hasApplied = relacion==Applied.
        private void BindJoinCell(Transform cell, RecoveredGuildRel m, int myRank)
        {
            var g = m.info;
            SetT(cell, "Name", g.guild_name ?? ""); SetT(cell, "Lv", "Lv." + g.level.ToString(CultureInfo.InvariantCulture)); SetT(cell, "Member", g.current_player_count + "/" + g.max_player_count);
            if (g.leader != null) { if (g.leader.guild != null) g.leader.guild = null; if (g.leader.user != null) g.leader.user.guild = null; var ld = cell.Find("Leader"); if (ld != null) BindPlayer(ld, g.leader, false); }
            int perm = g.eligibility != null && g.eligibility.permission_type.HasValue ? g.eligibility.permission_type.Value : 0;
            bool hasMin = g.eligibility != null && g.eligibility.min_rank.HasValue; int minRank = hasMin ? g.eligibility.min_rank.Value : -1;
            var se = frontend.Services != null ? frontend.Services.Season : null; bool s16 = se != null && se.season_id > 15;
            var mp = cell.Find("MinRankParent"); if (mp != null) { mp.gameObject.SetActive(s16 && hasMin); var mi = mp.Find("MinRankIcon"); if (mi != null && hasMin && mi.TryGetComponent<Image>(out var im)) { var sp = GuildRankSprite(minRank); if (sp != null) { im.sprite = sp; im.enabled = true; } } }
            bool applied = m.relation == 1;
            var jb = cell.Find("Join"); if (jb != null) jb.gameObject.SetActive(perm == 1 && minRank <= myRank && !applied);
            var ab = cell.Find("Apply"); if (ab != null) ab.gameObject.SetActive(perm == 0 && minRank <= myRank && !applied);
            var ca = cell.Find("CannotApply"); if (ca != null) ca.gameObject.SetActive(!applied && myRank < minRank);
            var ha = cell.Find("Applied"); if (ha != null) ha.gameObject.SetActive(applied);
            string gid = g.guild_id;
            WireButton(cell, "Apply", () => GuildPostApply(gid, false)); WireButton(cell, "Join", () => GuildPostApply(gid, true));
        }

        // JoinGuildInfoCell.SubmitApply(AndTryEnter): POST guild/apply {client_id, guild_id}. NO se envia (cambia estado de la cuenta); solo se registra el body.
        private void GuildPostApply(string guildId, bool join)
        {
            Debug.Log("[BBPC.Guild] POST guild/apply (dry-run, NO enviado) body={\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"guild_id\":" + RecoveredRenameDialog.Quote(guildId) + "} join=" + join);
        }

        // ---- GuildMainDialog (clan propio): GET guild/detail {guild_id, vtag=""} -> nombre, Lv., descripcion, miembros ----
        private RecoveredGuildDetailData mainData; private List<RecoveredFriendInfo> mainMembers; private int mainShown; private string mainGuildId;
        private IEnumerator ShowMain(string gid)
        {
            mainGuildId = gid; mainData = null; GuildWheel(true);
            string body = null; string simPath = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/guild_detail.json");
            if (dryRunSocial && System.IO.File.Exists(simPath)) { body = System.IO.File.ReadAllText(simPath); Debug.Log("[BBPC.Guild] guild/detail SIMULADO (dry-run, respuesta grabada)"); }
            else yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildDetail, b => body = b, new Dictionary<string, string> { { "guild_id", gid }, { "vtag", "" } });
            GuildWheel(false);
            if (body == null) { Debug.LogWarning("[BBPC.Guild] guild/detail sin respuesta"); yield break; }
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(GuildDir, "guild_detail.json"), body); } catch { }
            try { mainData = RecoveredReadContracts.Data<RecoveredGuildDetailData>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.Guild] guild/detail no parseado: " + e.Message); yield break; }
            if (mainData == null || mainData.info == null) yield break;
            try { BuildMain(); } catch (Exception e) { Debug.LogWarning("[BBPC.Guild] GuildMainDialog fallo: " + e); Kill(ref mainTree); }
        }

        private void BuildMain()
        {
            Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_home/enter");
            mainTree = GuildBuild("GuildMainDialog", 1500);
            var d = mainData; var info = d.info;
            Action close = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Kill(ref mainTree); if (guildHolder != null && outsideTree == null && joinTree == null) { Destroy(guildHolder.gameObject); guildHolder = null; } };
            Wire(mainTree, "ReturnButton", close);
            var pr = mainTree.Find("MoreButton"); if (pr != null) { var rd = pr.transform.Find("RedIconImage"); if (rd != null) rd.gameObject.SetActive(d.pending_count > 0); }
            Wire(mainTree, "MoreButton", () => { Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_home/click_more"); ShowMemberManagement(); });
            Wire(mainTree, "Edit", () => Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_home/click_edit_notice (GuildChangeDescriptionDialog: pendiente de portar)"));
            Wire(mainTree, "CreateGame", () => { Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_home/click_create_game"); ShowCreateGuildGameRoom(mainGuildId, "clan_home"); });
            Wire(mainTree, "JoinGame", () => { Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_home/click_fast_enter_game"); GuildQuickJoin(mainGuildId); });
            Wire(mainTree, "Refresh", () => { Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_home/click_refresh_room_list"); StartCoroutine(RefreshMain()); });
            ApplyMainTexts();
            // RefreshDuty(ToAccessibility): el boton Edit (descripcion) solo para lider/vice (bit 8 de la accesibilidad); sin intro de rol aqui se deja segun guild_duty propio del perfil.
            var me = frontend.Services.Identity != null ? frontend.Services.Identity.Auid : null; int duty = 0;
            if (d.full != null && me != null) foreach (var r in d.full) if (r != null && r.player != null && r.player.user != null && r.player.user.auid == me && r.player.guild != null) duty = r.player.guild.guild_duty;
            var eb = mainTree.Find("Edit"); if (eb != null) eb.SetActive((Acc(myDuty) & 256) != 0); TryLevelUp(d); // RefreshDuty: ToAccessibility bit EditDescription
            var members = new List<RecoveredFriendInfo>(); if (d.full != null) foreach (var r in d.full) if (r != null && r.player != null) { r.player.status = r.status; members.Add(r.player); }
            mainMembers = GuildSort(members); mainShown = 0;
            if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_SIM_GUILD_ROOM") == "1") { string me0 = frontend.Services.Identity != null ? frontend.Services.Identity.Auid : null; foreach (var m0 in mainMembers) if (m0.user != null && m0.user.auid != me0 && m0.game_state != 0) { m0.status = new RecoveredGuildGameStatus { app_location = 5, current_players = 1, max_players = 2, token = "SIM123" }; break; } } // solo Dev: sala de clan simulada para ver JoinGame
            var sr = mainTree.Find("Players") != null ? mainTree.Find("Players").GetComponentInChildren<ScrollRect>(true) : null;
            if (sr != null) { ConfigureScrollRect(sr); sr.onValueChanged.RemoveAllListeners(); sr.onValueChanged.AddListener(_ => { if (sr.verticalNormalizedPosition < .15f && mainShown < mainMembers.Count) AppendMainMembers(sr); }); AppendMainMembers(sr); }
            mainVtag = d.vtag; StartCoroutine(PollMain());
            Debug.Log("[BBPC.Guild] GuildMainDialog abierto: " + info.guild_name + " Lv." + info.level + " miembros=" + mainMembers.Count + " " + info.current_player_count + "/" + info.max_player_count);
        }

        private void ApplyMainTexts()
        {
            var d = mainData; var info = d.info;
            RecoveredRenameDialog.SetText(Tx(mainTree, "Title"), info.guild_name ?? "");
            RecoveredRenameDialog.SetText(Tx(mainTree, "Lv"), "Lv.<color=#F36D33>" + info.level.ToString(CultureInfo.InvariantCulture) + "</color>"); // InitPolling b__19_1
            var desc = mainTree.Find("Desc"); if (desc != null) RecoveredRenameDialog.SetText(desc.transform.Find("Text"), d.desc ?? "");
            RecoveredRenameDialog.SetText(Tx(mainTree, "MembersText"), RecoveredLocalization.Text("vs_clan_main_members", "_$$_ Players").Replace("_$$_", info.current_player_count + "/" + info.max_player_count)); // ShowMemberCount
        }

        // GuildPlayerStatusPollingService.RoomFirstStatusComparer (Ghidra 0x2BB3...; GuildMainDialog/MemberManagement): sala de clan primero (el JSON no trae status de sala: igual para todos), luego el tramo comun
        // con FreeFirstStatusComparer: libres (game_state==1) primero, luego por GameState, offline por active_ts, mejor rango (VSRankModel.IsBetter) y nombre. Ghidra devuelve CompareTo directos; aqui se ordena en el sentido
        // que da "Free first" / mejor rango primero (sentido ascendente/descendente del consumidor NO verificado).
        private static List<RecoveredFriendInfo> GuildSort(List<RecoveredFriendInfo> l)
        {
            var arr = l.ToArray(); var idx = new int[arr.Length]; for (int i = 0; i < idx.Length; i++) idx[i] = i;
            Array.Sort(idx, (a, b) =>
            {
                var x = arr[a]; var y = arr[b];
                int c = (y.game_state == 1 ? 1 : 0).CompareTo(x.game_state == 1 ? 1 : 0); if (c != 0) return c;
                c = y.game_state.CompareTo(x.game_state); if (c != 0) return c;
                if (x.game_state == 0) { c = y.active_ts.CompareTo(x.active_ts); if (c != 0) return c; }
                int rx = x.rank_info != null ? x.rank_info.rank : 0, ry = y.rank_info != null ? y.rank_info.rank : 0;
                c = ry.CompareTo(rx); if (c != 0) return c;
                int lx = x.rank_info != null ? x.rank_info.level : 0, ly = y.rank_info != null ? y.rank_info.level : 0;
                c = ly.CompareTo(lx); if (c != 0) return c;
                int sx = x.rank_info != null ? x.rank_info.star : 0, sy = y.rank_info != null ? y.rank_info.star : 0;
                c = sy.CompareTo(sx); if (c != 0) return c;
                c = string.CompareOrdinal(x.user != null ? x.user.screen_name : "", y.user != null ? y.user.screen_name : ""); if (c != 0) return c;
                return a.CompareTo(b); // estable
            });
            var r = new List<RecoveredFriendInfo>(); foreach (var i in idx) r.Add(arr[i]); return r;
        }

        private static Transform Tx(RecoveredUiTree t, string name) { var g = t != null ? t.Find(name) : null; return g != null ? g.transform : null; }

        // GuildPlayerStatusPollingService (ListDictPollingService): GET guild/detail {guild_id, vtag}; type 1 = Full (replace "full"), 2 = Dynamic ("incremental" por player_id -> OfNewStatus: status, game_state, active_ts del jugador). vtag = respuesta.vtag.
        // Intervalo: 5 s a ritmo fijo (inicio de peticion a inicio): LOG_NET_v3.txt (uploads\logs_frida_v2) GET guild/detail OUT a +46837/51858/56879/61899/66921 ms = 5020 ms con latencia 415-465 ms; vtag enviado = vtag de la respuesta anterior (se repite si no cambia) y respuesta type 2. (Dev: BBPC_GUILD_POLL_SECS).
        private string mainVtag;
        private IEnumerator PollMain()
        {
            float secs = 5f; var es = Debug.isDebugBuild ? Environment.GetEnvironmentVariable("BBPC_GUILD_POLL_SECS") : null; float tmp; if (es != null && float.TryParse(es, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out tmp)) secs = tmp;
            float pollT0 = Time.unscaledTime; string simIncr = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/guild_detail_incr.json");
            while (mainTree != null && mainGuildId != null)
            {
                yield return new WaitForSecondsRealtime(Mathf.Max(0f, secs - (Time.unscaledTime - pollT0)));
                if (mainTree == null) yield break;
                pollT0 = Time.unscaledTime; string body = null;
                if (dryRunSocial) { if (System.IO.File.Exists(simIncr) && Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_SIM_GUILD_POLL") == "1") body = System.IO.File.ReadAllText(simIncr); else continue; }
                else yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildDetail, b => body = b, new Dictionary<string, string> { { "guild_id", mainGuildId }, { "vtag", mainVtag ?? "" } });
                if (body == null || mainTree == null) continue;
                try
                {
                    var d = RecoveredReadContracts.Data<RecoveredGuildDetailData>(body); if (!string.IsNullOrEmpty(d.vtag)) mainVtag = d.vtag;
                    if (d.type == 1 && d.full != null)
                    {
                        var members = new List<RecoveredFriendInfo>(); foreach (var r in d.full) if (r != null && r.player != null) { r.player.status = r.status; members.Add(r.player); }
                        mainData = d; mainMembers = GuildSort(members); Debug.Log("[BBPC.Guild] poll Full vtag=" + d.vtag + " miembros=" + members.Count); ApplyMainTexts(); RebuildMainMembers();
                    }
                    else if (d.type == 2 && d.incremental != null && mainMembers != null)
                    {
                        int n = 0;
                        foreach (var kv in d.incremental)
                        {
                            var m = mainMembers.Find(x => x.user != null && x.user.player_id == kv.Key); if (m == null || kv.Value == null) continue;
                            m.status = kv.Value.status; m.game_state = kv.Value.game_state; m.active_ts = kv.Value.active_ts ?? 0; n++; // OfNewStatus
                        }
                        Debug.Log("[BBPC.Guild] poll Dynamic vtag=" + d.vtag + " actualizados=" + n + "/" + d.incremental.Count); mainMembers = GuildSort(mainMembers); RebuildMainMembers();
                    }
                }
                catch (Exception e) { Debug.LogWarning("[BBPC.Guild] poll: " + e.Message); }
            }
        }
        private void RebuildMainMembers()
        {
            var pl = mainTree != null ? mainTree.Find("Players") : null; var sr = pl != null ? pl.GetComponentInChildren<ScrollRect>(true) : null; if (sr == null) return;
            for (int i = sr.content.childCount - 1; i >= 0; i--) Destroy(sr.content.GetChild(i).gameObject);
            mainShown = 0; AppendMainMembers(sr);
        }

        private IEnumerator RefreshMain()
        {
            if (mainTree == null || mainGuildId == null) yield break;
            string body = null; string simPath = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/guild_detail.json");
            if (dryRunSocial && System.IO.File.Exists(simPath)) body = System.IO.File.ReadAllText(simPath);
            else yield return frontend.Services.FetchObserved(RecoveredReadContracts.GuildDetail, b => body = b, new Dictionary<string, string> { { "guild_id", mainGuildId }, { "vtag", "" } });
            if (body == null || mainTree == null) yield break;
            try { mainData = RecoveredReadContracts.Data<RecoveredGuildDetailData>(body); ApplyMainTexts(); } catch (Exception e) { Debug.LogWarning("[BBPC.Guild] refresh: " + e.Message); }
        }

        // GuildMainPlayerInfoCell.Refresh -> GuildPlayerDetailComponent.Refresh: marcas Leader(10)/ViceLeader(8), icono+NameRank, Status/OfflineStatus (GetGameStateStr), "You"; JoinGame solo con sala de clan (Status no nulo, no en el JSON), InviteGame si libre (game_state 1) y no soy yo.
        private void AppendMainMembers(ScrollRect sr)
        {
            if (mainMembers == null || mainTree == null) return;
            string me = frontend.Services.Identity != null ? frontend.Services.Identity.Auid : null;
            int end = Math.Min(mainMembers.Count, mainShown + Batch);
            for (; mainShown < end; mainShown++)
            {
                var info = mainMembers[mainShown];
                var cell = NewGuildCell("GuildMainPlayerInfoCell", sr.content); if (cell == null) continue;
                var gpi = cell.Find("GuildPlayerInfo"); if (gpi == null) continue;
                var bfi = gpi.Find("BFCover/BFIcon"); if (bfi != null) { var cb = bfi.GetComponent<RecoveredCoverBinding>() ?? bfi.gameObject.AddComponent<RecoveredCoverBinding>(); cb.fitBox = new Vector2(100f, 104f); } // GuildPlayerDetailComponent.referencedSize
                BindPlayer(gpi, info);
                int duty = info.guild != null ? info.guild.guild_duty : (info.user != null && info.user.guild != null ? info.user.guild.guild_duty : 0);
                var lm = gpi.Find("Leader"); if (lm != null) lm.gameObject.SetActive(duty == 10); var vm = gpi.Find("ViceLeader"); if (vm != null) vm.gameObject.SetActive(duty == 8);
                bool isMe = me != null && info.user != null && info.user.auid == me; var ym = gpi.Find("You"); if (ym != null) ym.gameObject.SetActive(isMe);
                bool offline = info.game_state == 0; string txt = GameStateText(info);
                var st = gpi.Find("Status"); if (st != null) { st.gameObject.SetActive(!offline); if (st.TryGetComponent<Text>(out var t1)) t1.text = txt; }
                var so = gpi.Find("OfflineStatus"); if (so != null) { so.gameObject.SetActive(offline); if (so.TryGetComponent<Text>(out var t2)) t2.text = txt; }
                var jg = cell.Find("JoinGame"); if (jg != null) jg.gameObject.SetActive(info.status != null && !isMe); // JoinGame solo con sala de clan (Status no nulo)
                var ig = cell.Find("InviteGame"); if (ig != null) ig.gameObject.SetActive(info.game_state == 1 && !isMe && info.status == null); // en sala de clan: Join en lugar de Invite
                var cap = info; WireButton(cell, "JoinGame", () => GuildJoinGame(cap, mainGuildId, false)); WireButton(cell, "InviteGame", () => { Debug.Log("[BBPC.Guild] Tracker battle_mode/clan_home/click_invite_and_create id=" + PlayerIdOf(cap)); ShowCreateGuildGameRoom(mainGuildId, "invite", cap); });
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
        }
    }
}
