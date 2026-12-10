using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // FriendsButton del panel VS: VSNormalPanel -> DialogTool.CreateFriendsDialog(0) -> FriendsDialog.ShowWithInviteData("tab_battle",0,"",0).
    // Prefabs originales del bundle lightdialog23 (FriendsDialog, HandleFriendsDialog, SearchFriendsDialog, ConfirmDeleteFriendDialog, BuddyListCell, DealFriendCell, AddFriendCell),
    // convertidos con UiPackWorker a UiPacks/6bc38bc5... (BBPC_UI_DEPS=toastmessage para los sprites del CAB comun).
    // Red (FriendManager, Ghidra): GET friend/list?vtag, GET friend/pending, GET friend/search?query (lecturas); POST friend/apply {client_id,player_id,refer,extra,immediate},
    // POST friend/process {client_id,player_ids,reply 1/2}, POST friend/remove {client_id,player_id}: SOLO por clic del usuario, con log del body antes.
    // No portado: seccion de jugadores recientes (FriendsTitleCell/ExpandCell), emojis/FriendOrEmoji del NameBox,
    // efectos de particulas del rango, orden FriendGameStateComparer, recorte de celdas (EnhancedScroller): se crean por tandas al desplazar.
    public sealed partial class RecoveredFriendsDialog : MonoBehaviour
    {
        public const string PackMd5 = "6bc38bc58cc27be19610632cdf0b7ce5";
        private const int Batch = 20;
        private RecoveredFrontend frontend; private RecoveredCoverCache covers; private RecoveredUiData pack;
        private RecoveredUiTree tree, handleTree, searchTree, confirmTree; private bool opening; private IDisposable wheel;
        private RecoveredFriendListData list; private List<RecoveredFriendInfo> friends = new List<RecoveredFriendInfo>(); private int shown;
        public bool IsOpen => tree != null || opening;

        public void Initialize(RecoveredFrontend host) { frontend = host; covers = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>(); InitSocial(); }

        public void Open() { if (!IsOpen) StartCoroutine(OpenRoutine()); }

        private IEnumerator OpenRoutine()
        {
            opening = true; invitedPlayers.Clear(); // FriendsDialog.Start -> FriendsHelper.ClearPlayers (Ghidra FriendsDialog.c)
            var page = frontend.Navigation.Pages[MainPage.Versus];
            try { wheel = RecoveredClaimLoading.Begin(page.Root.transform, frontend.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.Friends] rueda: " + e.Message); }
            yield return null;
            try
            {
                pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                if (pack == null) { Debug.LogWarning("[BBPC.Friends] " + RecoveredUiPacks.LastError); opening = false; Wheel(false); yield break; }
                tree = BuildDialog(pack, "FriendsDialog", page.Root.transform, 41);
                Wire(tree, "CloseButton", CloseAll);
                Wire(tree, "HandleButton", OpenHandle);
                Wire(tree, "AddButton", OpenSearch);
                var nf = tree.Find("NoFriends"); if (nf != null) nf.SetActive(false);
                var red = tree.Find("RedIconImage"); if (red != null) red.SetActive(false);
                ConfigureScroll(tree);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] Open fallo: " + e); CloseAll(); opening = false; Wheel(false); yield break; }
            // FriendsDialog.<Start>b__13_0: FriendManager.RequestFriendList(vtag) (primera carga vtag vacio).
            RecoveredFriendListData data = null; bool done = false;
            yield return frontend.Services.FetchFriendList("", d => { data = d; done = true; });
            Wheel(false); opening = false;
            if (!done || data == null || tree == null) { Debug.LogWarning("[BBPC.Friends] friend/list sin respuesta"); ShowNoFriends(true); yield break; }
            list = data; friends = SortByState(new List<RecoveredFriendInfo>(data.friends ?? new RecoveredFriendInfo[0])); shown = 0;
            Debug.Log("[BBPC.Friends] friend/list amigos=" + friends.Count + " pendientes=" + data.pending_count + " vtag=" + data.vtag);
            var dot = tree.Find("RedIconImage"); if (dot != null) { dot.SetActive(data.pending_count > 0); var nt = dot.GetComponentInChildren<Text>(true); if (nt != null) nt.text = data.pending_count > 99 ? "99+" : data.pending_count.ToString(); }
            if (dryRunSocial) foreach (var f0 in friends) f0.game_state = 1; // dry-run (pruebas): amigos libres para ver Invite/globo de emoji
            ShowNoFriends(friends.Count == 0);
            BuildRecents();
            AppendFriends();
        }

        // FriendManager.FriendGameStateComparer: la tabla de prioridades (UNK_012a5f14) no se pudo leer; orden de la foto: Idle, Playing, Offline (estable).
        private static List<RecoveredFriendInfo> SortByState(List<RecoveredFriendInfo> l)
        {
            var o = new List<RecoveredFriendInfo>(); foreach (int st in new[] { 1, 2, 0 }) foreach (var f in l) if (f.game_state == st || (st == 0 && f.game_state != 1 && f.game_state != 2)) o.Add(f);
            return o;
        }

        private void Wheel(bool on) { if (!on && wheel != null) { wheel.Dispose(); wheel = null; } }

        private void ShowNoFriends(bool on) { if (tree == null) return; var nf = tree.Find("NoFriends"); if (nf != null) nf.SetActive(on); }

        // ---- construccion comun ----
        private RecoveredUiTree BuildDialog(RecoveredUiData data, string sceneName, Transform parent, int sorting)
        {
            var scene = Array.Find(data.scenes, s => s.name == sceneName);
            if (scene == null) throw new InvalidOperationException("escena " + sceneName + " ausente");
            var t = RecoveredUiBuilder.Build(data, scene, parent, frontend.PortraitCamera);
            t.Root.transform.SetAsLastSibling();
            var root = t.Find(sceneName); // objeto authored (rect 0 con Canvas): se estira a pantalla completa como Record/TeamEdit
            if (root != null)
            {
                if (root.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = sorting; }
                var r = root.transform as RectTransform;
                if (r == null) { var cvo = t.Find("Canvas"); if (cvo != null) { if (cvo.TryGetComponent<Canvas>(out var c2)) { c2.overrideSorting = true; c2.sortingOrder = sorting; } r = cvo.transform as RectTransform; } } // FriendGameInviteDialog: la raiz no tiene RectTransform; el Canvas es un hijo
                if (root.transform as RectTransform == null) { var rr0 = root.AddComponent<RectTransform>(); rr0.anchorMin = Vector2.zero; rr0.anchorMax = Vector2.one; rr0.offsetMin = rr0.offsetMax = Vector2.zero; rr0.localScale = Vector3.one; } // raiz authored sin RectTransform (BlockRequestDialog): el Canvas hijo quedaba de tamaño 0 (sin fondo ni Mask)
                if (r != null) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0); }
            }
            foreach (var go in t.Objects.Values) if (go != null && (go.name == "Partical" || go.name == "EmoticonComponent" || go.name == "FriendButton")) go.SetActive(false);
            return t;
        }

        private static void Wire(RecoveredUiTree t, string name, Action click)
        {
            var go = t.Find(name); if (go == null || !go.TryGetComponent<Button>(out var b)) { Debug.LogWarning("[BBPC.Friends] boton " + name + " ausente"); return; }
            b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => click());
        }

        private static void WireButton(Transform root, string path, Action click)
        {
            var tr = root.Find(path); if (tr == null || !tr.TryGetComponent<Button>(out var b)) return;
            b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => click());
        }

        private static ScrollRect ConfigureScroll(RecoveredUiTree t)
        {
            ScrollRect sr = null;
            foreach (var go in t.Objects.Values) if (go != null && go.name == "Scroll View" && go.TryGetComponent<ScrollRect>(out var s)) { sr = s; break; }
            if (sr == null) return null;
            ConfigureScrollRect(sr); return sr;
        }
        private static void ConfigureScrollRect(ScrollRect sr)
        {
            sr.horizontal = false; sr.vertical = true; sr.movementType = ScrollRect.MovementType.Clamped;
            if (sr.viewport != null) { var bgi = sr.viewport.Find("BgImage"); if (bgi != null) bgi.SetAsFirstSibling(); } // Viewport = [Content, BgImage]: BgImage (Image con raycast, ultimo hijo) quedaba ENCIMA de las celdas y se comia los clics (Invite, globo de emoji, ...)
            if (sr.viewport != null && sr.viewport.GetComponent<Mask>() == null && sr.viewport.GetComponent<RectMask2D>() == null) sr.viewport.gameObject.AddComponent<RectMask2D>();
            var c = sr.content; if (c != null && c.GetComponent<ContentSizeFitter>() == null) { var f = c.gameObject.AddComponent<ContentSizeFitter>(); f.verticalFit = ContentSizeFitter.FitMode.PreferredSize; }
            if (c != null && c.TryGetComponent<VerticalLayoutGroup>(out var vlg)) { vlg.childControlWidth = true; vlg.childForceExpandWidth = true; vlg.childControlHeight = false; vlg.childForceExpandHeight = false; }
            if (c != null) { c.anchorMin = new Vector2(0, 1); c.anchorMax = Vector2.one; c.pivot = new Vector2(.5f, 1); c.anchoredPosition = Vector2.zero; c.sizeDelta = new Vector2(0, c.sizeDelta.y); }
        }

        // Crea una celda (escena del pack) bajo el contenedor; devuelve su raiz authored.
        private Transform NewCell(string sceneName, Transform content)
        {
            var scene = Array.Find(pack.scenes, s => s.name == sceneName);
            if (scene == null) { Debug.LogWarning("[BBPC.Friends] celda " + sceneName + " ausente"); return null; }
            var ct = RecoveredUiBuilder.Build(pack, scene, content, frontend.PortraitCamera);
            var cell = ct.Find(sceneName); if (cell == null) return null;
            cell.transform.SetParent(content, false);
            // EnhancedScroller (vertical): la celda ocupa el ancho del scroller (aqui childControlWidth del VerticalLayoutGroup del Content) y conserva su alto; los hijos anclados a la izquierda mantienen su posicion fija (canvas 828x1792 match=1: 9:16 = ~1008 unidades de ancho).
            UnityEngine.Object.Destroy(ct.Root);
            foreach (var go in ct.Objects.Values) if (go != null && (go.name == "Partical" || go.name == "EmoticonComponent" || go.name == "FriendButton") && !(go.name == "EmoticonComponent" && go.transform.parent != null && go.transform.parent.name == "StatusButtonElement")) go.SetActive(false); // EmoticonComponent de la fila de estado = boton de emoji del amigo (BindEmoji)
            return cell.transform;
        }

        // ---- lista de amigos (FriendsScrollView) ----
        private Transform FriendsContent() { var sr = ConfigureScroll(tree); return sr != null ? sr.content : null; }

        private void AppendFriends()
        {
            var sr = ConfigureScroll(tree); if (sr == null) return;
            sr.onValueChanged.RemoveAllListeners();
            sr.onValueChanged.AddListener(_ => { if (sr.verticalNormalizedPosition < .15f && shown < friends.Count) AppendFriends(); });
            int end = Math.Min(friends.Count, shown + Batch);
            for (; shown < end; shown++)
            {
                var info = friends[shown]; var cell = NewCell("BuddyListCell", sr.content); if (cell == null) continue;
                BindPlayer(cell, info); BindBuddyState(cell, info);
                var captured = info;
                WireButton(cell, "MoreButton", () => AskDelete(captured));
                WireButton(cell, "StatusButtonElement/StatusCell/InviteButton", () => InviteFriend(cell, captured));
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
        }

        // BuddyListCellDisplay.RefreshData(playerInfo, hasInvite=false) (Ghidra 0x294F64C): bgSprites[idle->0 amarillo, playing->1 verde, otro->2 gris];
        // texto GetGameStateStr en statusText (activo si no idle) y statusText2 (activo si idle); idle: StatusCell activo y nameRank +25 en Y; ApplyButton oculto, InviteButton activo, MoreButton activo.
        private void BindBuddyState(Transform cell, RecoveredFriendInfo info)
        {
            int gs = info.game_state; bool idle = gs == 1;
            if (cell.TryGetComponent<Image>(out var bg)) { var sp = BgSprite(gs == 1 ? "tiaomu-huang" : gs == 2 ? "tiaomu-lv" : "tiaomu-hui"); if (sp != null) bg.sprite = sp; }
            string txt = GameStateText(info);
            var st = cell.Find("StatusButtonElement/StatusText"); if (st != null) { st.gameObject.SetActive(!idle); if (st.TryGetComponent<Text>(out var t)) t.text = txt; }
            var st2 = cell.Find("StatusText2"); if (st2 != null) { st2.gameObject.SetActive(idle); if (st2.TryGetComponent<Text>(out var t)) t.text = txt; }
            var sc = cell.Find("StatusButtonElement/StatusCell"); if (sc != null) sc.gameObject.SetActive(idle);
            var ap = cell.Find("StatusButtonElement/StatusCell/ApplyButton"); if (ap != null) ap.gameObject.SetActive(false);
            var ib = cell.Find("StatusButtonElement/StatusCell/InviteButton"); if (ib != null) { ib.gameObject.SetActive(true); var it = ib.Find("Text"); if (it != null && it.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("invite_friend", "Invite"); }
            var at = cell.Find("StatusButtonElement/StatusCell/ApplyText"); if (at != null) at.gameObject.SetActive(false);
            var nr = cell.Find("Name&Rank") as RectTransform; if (nr != null) nr.anchoredPosition = new Vector2(nr.anchoredPosition.x, idle ? 25f : 0f);
            var mb = cell.Find("MoreButton"); if (mb != null) mb.gameObject.SetActive(true);
            BindEmoji(cell, info, idle);
        }

        private Sprite BgSprite(string name)
        {
            foreach (var a in pack.assets) if (a.name == name && a.id.StartsWith("Sprite:", StringComparison.Ordinal)) return RecoveredUiBuilder.Asset<Sprite>(pack, a.id);
            return null;
        }

        // PlayerInfoModel.GetGameStateStr: GameState 0 con ActiveTs -> "vs_clan_main_last_online" con TimeHelper.GetRemainingTimeString(now - active_ts); si no FriendsHelper.GetGameStateStr (playing/idle/offline).
        private string GameStateText(RecoveredFriendInfo info)
        {
            if (info.game_state == 0 && info.active_ts > 0)
            {
                var now = frontend.Services.CurrentServerTimestamp; long ms = (now.HasValue ? now.Value : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) - info.active_ts;
                return RecoveredLocalization.Text("vs_clan_main_last_online", "_$$_ ago").Replace("_$$_", RemainingTime(ms));
            }
            return RecoveredLocalization.Text(info.game_state == 2 ? "game_state_playing" : info.game_state == 1 ? "game_state_idle" : "game_state_offline", info.game_state == 2 ? "Gaming" : info.game_state == 1 ? "Free" : "Offline");
        }

        // TimeHelper.GetRemainingTimeString(ms): <1 -> vacio; dias>=2 -> common_end_day; minutos>=90 -> common_end_hour (horas totales); minutos>=1 -> common_end_min; si no common_end_sec.
        private static string RemainingTime(long ms)
        {
            if (ms < 1) return "";
            var ts = TimeSpan.FromMilliseconds(ms); string key, fb; int n;
            if (ts.Days >= 2) { key = "common_end_day"; fb = "_$$_ Day(s)"; n = ts.Days; }
            else if ((int)ts.TotalMinutes >= 90) { key = "common_end_hour"; fb = "_$$_ Hour(s)"; n = (int)ts.TotalHours; }
            else if ((int)ts.TotalMinutes >= 1) { key = "common_end_min"; fb = "_$$_ Min(s)"; n = (int)ts.TotalMinutes; }
            else { key = "common_end_sec"; fb = "_$$_ Sec(s)"; n = (int)ts.TotalSeconds; }
            return RecoveredLocalization.Text(key, fb).Replace("_$$_", n.ToString());
        }

        // FriendsHelper.GetReferStr(FriendRefer): claves friend_refer_*. Arena(3) sin clave propia en la tabla: se usa default_fight (no confirmado).
        private static string ReferText(int refer)
        {
            switch (refer)
            {
                case 1: case 3: return RecoveredLocalization.Text("friend_refer_default_fight", "Online Battle");
                case 2: return RecoveredLocalization.Text("friend_refer_private_room", "Private Room");
                case 4: return RecoveredLocalization.Text("friend_refer_id", "Search ID");
                case 5: return RecoveredLocalization.Text("friend_refer_name", "Search Name");
                case 6: return RecoveredLocalization.Text("friend_refer_boss_fight", "BOSS FIGHT");
                case 7: return RecoveredLocalization.Text("friend_refer_world_boss", "SUPER BOSS");
                case 8: return RecoveredLocalization.Text("friend_refer_3v3", "3V3");
                case 9: return RecoveredLocalization.Text("friend_refer_guild_god_slaying", "Slay God");
                default: return "";
            }
        }

        // BFCoverComponent + NameRankComponent + NameBoxComponent de las celdas (BuddyListCellDisplay / BaseFriendCell).
        private void BindPlayer(Transform cell, RecoveredFriendInfo info, bool guildInside = true)
        {
            var u = info.user; if (u == null) return;
            var icon = cell.Find("BFCover/BFIcon");
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw))
            {
                icon.gameObject.SetActive(true);
                var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; b.Bind(covers, u.avatar ?? (u.bf != null ? u.bf.icon : null), raw, null, true, true);
            }
            // NameBoxComponent compartido: marco (name_box.fore_box + draw_info), color del nombre, clan Inside (guildDisplayType=1 en los NameBox del pack lightdialog23).
            var gname = (info.guild != null ? info.guild.guild_name : null) ?? (u.guild != null ? u.guild.guild_name : null);
            RecoveredNameBox.Bind(cell.Find("Name&Rank/NameBoxComponent"), covers, u.name_box, u.screen_name, gname, guildInside); // DealFriendCell: guildDisplayType=0 (Outside); BuddyListCell/AddFriendCell/dialogos: Inside (1)
            var rk = cell.Find("Name&Rank/NameBoxComponent/rankingText"); if (rk != null) rk.gameObject.SetActive(false);
            var fe = cell.Find("Name&Rank/NameBoxComponent/FriendOrEmoji"); if (fe != null) fe.gameObject.SetActive(false);
            // RankImageComponent.SetSprite(rank): Image si rank < 800, GodImage si >= 800; sin rank_info se oculta.
            var rg = cell.Find("Name&Rank/RankImageComponent");
            if (rg != null) RecoveredNameBox.ApplyRank(rg, info.rank_info != null ? info.rank_info.rank : 0, info.rank_info != null ? info.rank_info.level : 0, info.rank_info != null ? info.rank_info.rank_num : 0);
        }

        // ---- ConfirmDeleteFriendDialog + friend/remove ----
        // SOLO driver (Dev): abre ConfirmDeleteFriendDialog con el primer amigo de la lista.
        public void TestAskDelete() { if (Debug.isDebugBuild && friends != null && friends.Count > 0) AskDelete(friends[0]); }
        private void AskDelete(RecoveredFriendInfo info)
        {
            if (confirmTree != null) return;
            try
            {
                confirmTree = BuildDialog(pack, "ConfirmDeleteFriendDialog", frontend.Navigation.Pages[MainPage.Versus].Root.transform, 60);
                var nt = confirmTree.Find("NameText"); if (nt != null && nt.TryGetComponent<Text>(out var t)) t.text = info.user.screen_name ?? "";
                var rank = confirmTree.Find("RankImageComponent"); if (rank != null) rank.SetActive(false);
                var cbox = confirmTree.Find("NameBoxComponent"); if (cbox != null) RecoveredNameBox.Bind(cbox.transform, covers, info.user.name_box, info.user.screen_name, (info.guild != null ? info.guild.guild_name : null) ?? (info.user.guild != null ? info.user.guild.guild_name : null), true);
                var id = info.user.player_id ?? info.user.auid;
                Wire(confirmTree, "CancelButton", CloseConfirm);
                Wire(confirmTree, "ConfirmButton", () => { CloseConfirm(); StartCoroutine(RemoveFriend(id)); });
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] confirm fallo: " + e); CloseConfirm(); }
        }

        private void CloseConfirm() { Kill(ref confirmTree); }

        private IEnumerator RemoveFriend(string id)
        {
            string body = RecoveredReadContracts.FriendRemoveBody(RecoveredReadContracts.NewClientId(), id); string resp = null;
            if (DryRun("friend/remove " + body)) yield break;
            yield return frontend.Services.PostFriendAction(RecoveredReadContracts.FriendRemove, body, r => resp = r);
            if (resp != null) { friends.RemoveAll(f => f.user != null && (f.user.player_id ?? f.user.auid) == id); ReloadFriends(); }
        }

        // Pruebas automaticas: BBPC_FRIENDS_DRYRUN=1 evita los POST que cambian estado (remove/apply/process); log del body.
        private static bool DryRun(string what)
        {
            bool on = Environment.GetEnvironmentVariable("BBPC_FRIENDS_DRYRUN") == "1";
            Debug.Log("[BBPC.Friends] POST " + what + (on ? " [DRYRUN: no se envia]" : ""));
            return on;
        }

        private void ReloadFriends()
        {
            var sr = ConfigureScroll(tree); if (sr == null) return;
            for (int i = sr.content.childCount - 1; i >= 0; i--) { var c = sr.content.GetChild(i); if (c.name == "BuddyListCell") Destroy(c.gameObject); }
            shown = 0; ShowNoFriends(friends.Count == 0); BuildRecents(); AppendFriends();
        }

        // ---- HandleFriendsDialog (solicitudes pendientes) ----
        private void OpenHandle()
        {
            if (handleTree != null) return;
            try
            {
                handleTree = BuildDialog(pack, "HandleFriendsDialog", frontend.Navigation.Pages[MainPage.Versus].Root.transform, 50);
                Wire(handleTree, "CloseButton", () => Kill(ref handleTree));
                ConfigureScroll(handleTree);
                StartCoroutine(LoadPending());
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] HandleFriendsDialog fallo: " + e); Kill(ref handleTree); }
        }

        // SOLO driver (Dev): HandleFriendsDialog con solicitudes sinteticas (los primeros amigos) para ver celdas/errores sin tocar el servidor.
        public void TestPending()
        {
            if (!Debug.isDebugBuild || handleTree != null) return; if (friends == null) friends = new List<RecoveredFriendInfo>(); if (pack == null) pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            handleTree = BuildDialog(pack, "HandleFriendsDialog", frontend.Navigation.Pages[MainPage.Versus].Root.transform, 50);
            Wire(handleTree, "CloseButton", () => Kill(ref handleTree)); ConfigureScroll(handleTree);
            pending = new List<RecoveredFriendRequest>(); for (int i = 0; i < friends.Count && i < 3; i++) pending.Add(new RecoveredFriendRequest { player = friends[i] });
            var syn = RecoveredReadContracts.ReadFriendList("{\"status\":1,\"data\":{\"friends\":[{\"user\":{\"auid\":\"TEST0001\",\"screen_name\":\"Test Friend\",\"player_id\":\"TEST0001\",\"region\":\"pe\"},\"rank_info\":{\"rank\":800,\"min_star\":25,\"star\":173,\"bonus_point\":63,\"rank_num\":178}}]}}"); if (syn != null && syn.friends != null && syn.friends.Length > 0) pending.Add(new RecoveredFriendRequest { player = syn.friends[0] });
            RefreshPending();
        }
        private List<RecoveredFriendRequest> pending = new List<RecoveredFriendRequest>();
        private IEnumerator LoadPending()
        {
            RecoveredFriendRequest[] data = null; bool done = false;
            yield return frontend.Services.FetchFriendRequests(RecoveredReadContracts.FriendPending, null, d => { data = d; done = true; });
            if (!done || data == null || handleTree == null) { Debug.LogWarning("[BBPC.Friends] friend/pending sin respuesta"); yield break; }
            pending = new List<RecoveredFriendRequest>(data);
            var sb = new System.Text.StringBuilder(); foreach (var r in pending) sb.Append(r.player != null && r.player.user != null ? r.player.user.screen_name + "(" + r.player.user.player_id + ") " : "? ");
            Debug.Log("[BBPC.Friends] friend/pending n=" + pending.Count + ": " + sb);
            RefreshPending();
            // Accept All / Refuse All: process con todos los ids (reply 1 / 2), por clic.
            Wire(handleTree, "ConfirmButton", () => StartCoroutine(Process(pending.ConvertAll(p => p.player.user.player_id), 1)));
            Wire(handleTree, "CancelButton", () => StartCoroutine(Process(pending.ConvertAll(p => p.player.user.player_id), 2)));
        }

        private void RefreshPending()
        {
            if (handleTree == null) return;
            var sr = ConfigureScroll(handleTree); if (sr == null) return;
            for (int i = sr.content.childCount - 1; i >= 0; i--) Destroy(sr.content.GetChild(i).gameObject);
            foreach (var req in pending)
            {
                if (req.player == null || req.player.user == null) continue;
                var cell = NewCell("DealFriendCell", sr.content); if (cell == null) continue;
                BindPlayer(cell, req.player, false);
                var id = req.player.user.player_id;
                var st = cell.Find("StatusText"); if (st != null) st.gameObject.SetActive(false);
                WireButton(cell, "ConsentButton", () => StartCoroutine(Process(new List<string> { id }, 1)));
                WireButton(cell, "RefuseButton", () => StartCoroutine(Process(new List<string> { id }, 2)));
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
        }

        // FriendManager.RequestFriendProcess: reply 1 = aceptar, 2 = rechazar.
        private IEnumerator Process(List<string> ids, int reply)
        {
            if (ids == null || ids.Count == 0) yield break;
            string body = RecoveredReadContracts.FriendProcessBody(RecoveredReadContracts.NewClientId(), ids.ToArray(), reply); string resp = null;
            if (DryRun("friend/process " + body)) yield break;
            yield return frontend.Services.PostFriendAction(RecoveredReadContracts.FriendProcess, body, r => resp = r);
            if (resp == null) yield break;
            pending.RemoveAll(p => p.player != null && p.player.user != null && ids.Contains(p.player.user.player_id)); RefreshPending();
            if (reply == 1 && tree != null) { RecoveredFriendListData data = null; yield return frontend.Services.FetchFriendList("", d => data = d); if (data != null) { friends = SortByState(new List<RecoveredFriendInfo>(data.friends ?? new RecoveredFriendInfo[0])); ReloadFriends(); } }
        }

        // ---- SearchFriendsDialog (friend/search + AddFriendCell) ----
        private void OpenSearch()
        {
            if (searchTree != null) return;
            try
            {
                searchTree = BuildDialog(pack, "SearchFriendsDialog", frontend.Navigation.Pages[MainPage.Versus].Root.transform, 50);
                Wire(searchTree, "CloseButton", () => Kill(ref searchTree));
                ConfigureScroll(searchTree);
                var nr = searchTree.Find("NoResult"); if (nr != null) nr.SetActive(false);
                var idt = searchTree.Find("IDText"); var me = frontend.Account.ServerProfile != null ? frontend.Account.ServerProfile.user : null;
                if (idt != null && idt.TryGetComponent<Text>(out var it)) it.text = me != null ? (me.player_id ?? me.auid) : "";
                var input = MakeInput(searchTree.Find("InputField"));
                Wire(searchTree, "SearchButton", () => { if (input != null && !string.IsNullOrWhiteSpace(input.text)) StartCoroutine(Search(input.text.Trim())); });
                Wire(searchTree, "ClearButton", () => { if (input != null) input.text = ""; });
                Wire(searchTree, "CopyButton", () => { if (me != null) GUIUtility.systemCopyBuffer = me.player_id ?? me.auid; });
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] SearchFriendsDialog fallo: " + e); Kill(ref searchTree); }
        }

        // El pack no instancia el InputField (solo lista el script): igual que RecoveredRenameDialog, se anade y se enlaza a su Text/Placeholder authored.
        private static InputField MakeInput(GameObject go)
        {
            if (go == null) return null;
            var ph = go.transform.Find("Placeholder"); var tx = go.transform.Find("Text");
            if (ph != null) ph.gameObject.SetActive(true);
            var f = go.GetComponent<InputField>() ?? go.AddComponent<InputField>();
            f.targetGraphic = go.GetComponent<Graphic>(); f.lineType = InputField.LineType.SingleLine;
            if (tx != null) f.textComponent = tx.GetComponent<Text>();
            if (ph != null) f.placeholder = ph.GetComponent<Graphic>();
            return f;
        }

        private IEnumerator Search(string text)
        {
            RecoveredFriendRequest[] data = null; bool done = false;
            yield return frontend.Services.FetchFriendRequests(RecoveredReadContracts.FriendSearch, text, d => { data = d; done = true; });
            if (searchTree == null) yield break;
            var sr = ConfigureScroll(searchTree); if (sr == null) yield break;
            for (int i = sr.content.childCount - 1; i >= 0; i--) Destroy(sr.content.GetChild(i).gameObject);
            var nr = searchTree.Find("NoResult"); if (nr != null) nr.SetActive(!done || data == null || data.Length == 0);
            if (!done || data == null) yield break;
            Debug.Log("[BBPC.Friends] friend/search '" + text + "' n=" + data.Length);
            foreach (var req in data)
            {
                if (req.player == null || req.player.user == null) continue;
                var cell = NewCell("AddFriendCell", sr.content); if (cell == null) continue;
                BindPlayer(cell, req.player);
                BindAddCell(cell, req, false);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
        }

        // AddFriendCellDisplay: ya amigos -> "already_friends"; solicitud enviada -> "have_applied_friend"; si no boton "apply_friend" (-> friend/apply por clic).
        // AddFriendCellDisplay.RefreshCellView (0x294DBA0): statusText visible solo con needStatus (recientes) y = FriendsHelper.GetReferStr(refer).
        private void BindAddCell(Transform cell, RecoveredFriendRequest r, bool needStatus)
        {
            var st = cell.Find("StatusButtonElement/StatusText"); if (st != null) { st.gameObject.SetActive(needStatus); if (st.TryGetComponent<Text>(out var stt)) stt.text = ReferText(r.refer); }
            bool friend = r.player.relation == 1, applied = r.state == 1;
            var abt = cell.Find("StatusButtonElement/StatusCell/ApplyButton/Text"); if (abt != null && abt.TryGetComponent<Text>(out var abx)) abx.text = RecoveredLocalization.Text("apply_friend", "Add"); // AddFriendCellDisplay: applyButtonText = apply_friend (invite_friend si hay invitacion)
            var apply = cell.Find("StatusButtonElement/StatusCell/ApplyButton"); var at = cell.Find("StatusButtonElement/StatusCell/ApplyText");
            if (apply != null) apply.gameObject.SetActive(!friend && !applied);
            if (at != null) { at.gameObject.SetActive(friend || applied); if (at.TryGetComponent<Text>(out var t)) t.text = friend ? RecoveredLocalization.Text("already_friends", "Already friends") : RecoveredLocalization.Text("have_applied_friend", "Applied"); }
            WireButton(cell, "StatusButtonElement/StatusCell/ApplyButton", () => StartCoroutine(Apply(r, cell)));
        }

        // Seccion superior: FriendsTitleCell "recently_player" + AddFriendCell (azul) por cada recent_players que no sea ya amigo, y FriendsTitleCell "online_friends" con el numero de amigos con game_state != 0.
        // Foto del original: 2 recientes + chevron (ButtonCell/MoreButton del title de amigos, FriendsTitleCell hasExpand 1 abierto-cerrado, 2 = chevron invertido) que despliega el resto.
        // La logica generica (BaseFriendsScrollView/BaseFriendsExpandCell) no esta en el Ghidra legible: el limite de 2 filas y el orden por estado (idle, playing, offline) salen de la foto, no del codigo.
        private const int RecentLimit = 2; private bool recentsExpanded; private readonly List<GameObject> topCells = new List<GameObject>();
        private void BuildRecents()
        {
            var sr = ConfigureScroll(tree); if (sr == null) return;
            foreach (var g in topCells) if (g != null) { g.SetActive(false); Destroy(g); }
            topCells.Clear();
            var ids = new HashSet<string>(); foreach (var f in friends) if (f.user != null) ids.Add(f.user.player_id ?? f.user.auid);
            var rows = new List<RecoveredFriendRequest>();
            if (list != null && list.recent_players != null) foreach (var r in list.recent_players) if (r != null && r.player != null && r.player.user != null && r.player.relation != 1 && !ids.Contains(r.player.user.player_id ?? r.player.user.auid)) rows.Add(r);
            if (dryRunSocial && rows.Count == 0 && friends.Count > 0) for (int q = 0; q < 4; q++) rows.Add(new RecoveredFriendRequest { player = new RecoveredFriendInfo { user = friends[0].user, rank_info = friends[0].rank_info, guild = friends[0].guild, game_state = q % 2 == 0 ? 1 : 2, active_ts = friends[0].active_ts - q }, refer = 4 }); // SOLO dry-run (pruebas): recientes simulados para ver el chevron de expandir
            rows.Sort((x, y) => y.player.active_ts.CompareTo(x.player.active_ts)); // FriendManager.SortRecentPlayerList: OrderByDescending(player.<campo 0x28>) = active_ts
            int idx = 0;
            if (rows.Count > 0)
            {
                var title = NewCell("FriendsTitleCell", sr.content);
                if (title != null)
                {
                    var tt = title.Find("BgImage/TitleText"); if (tt != null && tt.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("recently_player", "Recently Played With");
                    var bc = title.Find("ButtonCell"); if (bc != null) bc.gameObject.SetActive(false);
                    title.SetSiblingIndex(idx++); topCells.Add(title.gameObject);
                }
                int n = recentsExpanded ? rows.Count : Math.Min(RecentLimit, rows.Count);
                for (int i = 0; i < n; i++) { var cell = NewCell("AddFriendCell", sr.content); if (cell == null) continue; BindPlayer(cell, rows[i].player); BindAddCell(cell, rows[i], true); cell.SetSiblingIndex(idx++); topCells.Add(cell.gameObject); }
            }
            if (friends.Count > 0 || rows.Count > RecentLimit)
            {
                var title = NewCell("FriendsTitleCell", sr.content);
                if (title != null)
                {
                    int online = 0; foreach (var f in friends) if (f.game_state != 0) online++;
                    var tt = title.Find("BgImage/TitleText"); if (tt != null && tt.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("online_friends", "Online friend(s): ") + online;
                    bool expandable = rows.Count > RecentLimit;
                    if (expandable)
                    {
                        // Celda con boton de expandir: ButtonCell (828x52 autorado) arriba y BgImage (828x52 autorado) debajo; solo valores del prefab (el alto exacto de GetCellViewSize
                        // vive en BaseFriendsScrollView generico, sin simbolos en el Ghidra legible: resultado sin confirmar contra el original).
                        var troot = (RectTransform)title; var bcr = title.Find("ButtonCell") as RectTransform; var bgr = title.Find("BgImage") as RectTransform;
                        float bh = bcr != null ? bcr.sizeDelta.y : 52f, gh = bgr != null ? bgr.sizeDelta.y : 52f;
                        troot.sizeDelta = new Vector2(troot.sizeDelta.x, bh + gh);
                        if (bcr != null) { bcr.anchorMin = bcr.anchorMax = new Vector2(0f, 1f); bcr.pivot = new Vector2(.5f, .5f); bcr.anchoredPosition = new Vector2(bcr.sizeDelta.x * .5f, -bh * .5f); }
                        if (bgr != null) { bgr.anchorMin = bgr.anchorMax = new Vector2(0f, 1f); bgr.pivot = new Vector2(0f, 1f); bgr.anchoredPosition = new Vector2(0f, -bh); }
                    }
                    var bc = title.Find("ButtonCell"); if (bc != null) { bc.gameObject.SetActive(expandable); var mb = bc.Find("MoreButton"); if (mb != null) mb.localScale = new Vector3(1, recentsExpanded ? -1 : 1, 1); } // RefreshButtonUI: hasExpand 2 -> scale (1,-1,1)
                    if (expandable) WireButton(title, "ButtonCell/MoreButton", () => { recentsExpanded = !recentsExpanded; BuildRecents(); LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content); });
                    title.SetSiblingIndex(idx++); topCells.Add(title.gameObject);
                }
            }
            Debug.Log("[BBPC.Friends] recientes=" + rows.Count + " (recent_players del servidor=" + (list != null && list.recent_players != null ? list.recent_players.Length : -1) + ", ya amigos filtrados) expandido=" + recentsExpanded);
        }

        // FriendManager.RequestFriendApply(playerID, refer, immediate=false): solo por clic.
        private IEnumerator Apply(RecoveredFriendRequest req, Transform cell)
        {
            string id = req.player.user.player_id; int refer = req.refer > 0 ? req.refer : 4; string resp = null; // 4 = SearchID, 5 = SearchName
            string body = RecoveredReadContracts.FriendApplyBody(RecoveredReadContracts.NewClientId(), id, refer, req.extra);
            if (DryRun("friend/apply " + body)) yield break;
            yield return frontend.Services.PostFriendAction(RecoveredReadContracts.FriendApply, body, r => resp = r);
            if (resp != null) RecoveredToast.ShowFriendInvitation(frontend, req.player.user, (req.player.guild != null ? req.player.guild.guild_name : null) ?? (req.player.user.guild != null ? req.player.user.guild.guild_name : null), req.player.rank_info, RecoveredLocalization.Text("apply_friend_popup", "You sent _$$_ a friend request")); // ToastMessageManager.ShowFriendInvitationInfo
            if (resp == null || cell == null) yield break;
            var apply = cell.Find("StatusButtonElement/StatusCell/ApplyButton"); if (apply != null) apply.gameObject.SetActive(false);
            var at = cell.Find("StatusButtonElement/StatusCell/ApplyText"); if (at != null) { at.gameObject.SetActive(true); if (at.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("have_applied_friend", "Applied"); }
        }

        // Prueba autorizada por el usuario (una sola vez): lee friend/pending; si hay EXACTAMENTE 1 y el perfil del port se llama RyoBtw, la acepta (process reply=1) y guarda request/respuesta.
        public IEnumerator TestAcceptSingle()
        {
            if (!Debug.isDebugBuild) yield break;
            var me = frontend.Account.Profile != null ? frontend.Account.Profile.screen_name : null;
            RecoveredFriendRequest[] data = null; bool done = false;
            yield return frontend.Services.FetchFriendRequests(RecoveredReadContracts.FriendPending, null, d => { data = d; done = true; });
            var sb = new System.Text.StringBuilder(); if (data != null) foreach (var r in data) sb.Append(r.player != null && r.player.user != null ? r.player.user.screen_name + "(" + r.player.user.player_id + ") " : "? ");
            Debug.Log("[BBPC.Friends] TEST pending me=" + me + " n=" + (data != null ? data.Length : -1) + ": " + sb);
            if (!done || data == null || data.Length != 1 || me != "RyoBtw" || data[0].player == null || data[0].player.user == null) { Debug.Log("[BBPC.Friends] TEST no se acepta (requiere exactamente 1 pendiente y perfil RyoBtw)"); yield break; }
            string id = data[0].player.user.player_id, body = RecoveredReadContracts.FriendProcessBody(RecoveredReadContracts.NewClientId(), new[] { id }, 1), resp = null;
            yield return frontend.Services.PostFriendAction(RecoveredReadContracts.FriendProcess, body, r => resp = r);
            try
            {
                string dir = Environment.GetEnvironmentVariable("BBPC_REPORT_DIR") ?? Application.persistentDataPath;
                string esc = resp == null ? "null" : "\"" + resp.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "friend-process-sample.json"), "{\"route\":\"/beatmusic/friend/process\",\"request\":" + body + ",\"response_raw\":" + esc + "}");
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] no se pudo guardar friend-process-sample: " + e.Message); }
        }

        private static void Kill(ref RecoveredUiTree t) { if (t != null && t.Root != null) { t.Root.SetActive(false); Destroy(t.Root); } t = null; }

        public void CloseAll() { CloseCreateRoom(); CloseInvitation(); Kill(ref confirmTree); Kill(ref searchTree); Kill(ref handleTree); Kill(ref tree); }
        private void OnDestroy() { Wheel(false); OnDestroySocial(); }
    }
}
