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
    // No portado: seccion de jugadores recientes (FriendsTitleCell/ExpandCell), estado de juego/invitar a batalla por WS (el boton Invite solo hace log), emojis/FriendOrEmoji del NameBox,
    // efectos de particulas del rango, orden FriendGameStateComparer, recorte de celdas (EnhancedScroller): se crean por tandas al desplazar.
    public sealed class RecoveredFriendsDialog : MonoBehaviour
    {
        public const string PackMd5 = "6bc38bc58cc27be19610632cdf0b7ce5";
        private const int Batch = 20;
        private RecoveredFrontend frontend; private RecoveredCoverCache covers; private RecoveredUiData pack;
        private RecoveredUiTree tree, handleTree, searchTree, confirmTree; private bool opening; private IDisposable wheel;
        private RecoveredFriendListData list; private List<RecoveredFriendInfo> friends = new List<RecoveredFriendInfo>(); private int shown;
        public bool IsOpen => tree != null || opening;

        public void Initialize(RecoveredFrontend host) { frontend = host; covers = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>(); }

        public void Open() { if (!IsOpen) StartCoroutine(OpenRoutine()); }

        private IEnumerator OpenRoutine()
        {
            opening = true;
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
            list = data; friends = new List<RecoveredFriendInfo>(data.friends ?? new RecoveredFriendInfo[0]); shown = 0;
            Debug.Log("[BBPC.Friends] friend/list amigos=" + friends.Count + " pendientes=" + data.pending_count + " vtag=" + data.vtag);
            var dot = tree.Find("RedIconImage"); if (dot != null) { dot.SetActive(data.pending_count > 0); var nt = dot.GetComponentInChildren<Text>(true); if (nt != null) nt.text = data.pending_count > 99 ? "99+" : data.pending_count.ToString(); }
            ShowNoFriends(friends.Count == 0);
            BuildRecents();
            AppendFriends();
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
                var r = (RectTransform)root.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0);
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
            sr.horizontal = false; sr.vertical = true; sr.movementType = ScrollRect.MovementType.Clamped;
            if (sr.viewport != null && sr.viewport.GetComponent<Mask>() == null && sr.viewport.GetComponent<RectMask2D>() == null) sr.viewport.gameObject.AddComponent<RectMask2D>();
            var c = sr.content; if (c != null && c.GetComponent<ContentSizeFitter>() == null) { var f = c.gameObject.AddComponent<ContentSizeFitter>(); f.verticalFit = ContentSizeFitter.FitMode.PreferredSize; }
            if (c != null) { c.anchorMin = new Vector2(0, 1); c.anchorMax = Vector2.one; c.pivot = new Vector2(.5f, 1); c.anchoredPosition = Vector2.zero; c.sizeDelta = new Vector2(0, c.sizeDelta.y); }
            return sr;
        }

        // Crea una celda (escena del pack) bajo el contenedor; devuelve su raiz authored.
        private Transform NewCell(string sceneName, Transform content)
        {
            var scene = Array.Find(pack.scenes, s => s.name == sceneName);
            if (scene == null) { Debug.LogWarning("[BBPC.Friends] celda " + sceneName + " ausente"); return null; }
            var ct = RecoveredUiBuilder.Build(pack, scene, content, frontend.PortraitCamera);
            var cell = ct.Find(sceneName); if (cell == null) return null;
            cell.transform.SetParent(content, false);
            UnityEngine.Object.Destroy(ct.Root);
            foreach (var go in ct.Objects.Values) if (go != null && (go.name == "Partical" || go.name == "EmoticonComponent" || go.name == "FriendButton")) go.SetActive(false);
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
                BindPlayer(cell, info);
                var sc = cell.Find("StatusCell"); if (sc != null) sc.gameObject.SetActive(false); // sin modo invitacion (invite=0): ApplyButton/InviteButton no aplican
                var se = cell.Find("StatusButtonElement"); if (se != null) se.gameObject.SetActive(false);
                var s2 = cell.Find("StatusText2"); if (s2 != null) s2.gameObject.SetActive(false);
                var more = cell.Find("MoreButton"); var captured = info;
                if (more != null) WireButton(cell, "MoreButton", () => AskDelete(captured));
                var inv = cell.Find("StatusCell/InviteButton"); if (inv != null) WireButton(cell, "StatusCell/InviteButton", () => Debug.Log("[BBPC.Friends] invitar a batalla (WS) no portado: " + captured.user.player_id));
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
        }

        // BFCoverComponent + NameRankComponent + NameBoxComponent de las celdas (BuddyListCellDisplay / BaseFriendCell).
        private void BindPlayer(Transform cell, RecoveredFriendInfo info)
        {
            var u = info.user; if (u == null) return;
            var icon = cell.Find("BFCover/BFIcon");
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw))
            {
                icon.gameObject.SetActive(true);
                var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; b.Bind(covers, u.avatar ?? (u.bf != null ? u.bf.icon : null), raw, null, true, true);
            }
            var nameText = cell.Find("Name&Rank/NameBoxComponent/NameParent/NameText");
            if (nameText != null && nameText.TryGetComponent<Text>(out var nt)) { nt.text = u.screen_name ?? ""; nt.color = u.name_box != null ? u.name_box.NameColor() : Color.white; } // NameBoxComponent.RefreshBorder: nameText.color = BoxModel.GetColorByText()
            var box = cell.Find("Name&Rank/NameBoxComponent");
            if (box != null && box.TryGetComponent<Image>(out var bi)) { var bb = box.GetComponent<RecoveredCoverBinding>() ?? box.gameObject.AddComponent<RecoveredCoverBinding>(); bb.BindSprite(covers, u.name_box != null ? u.name_box.fore_box : null, bi); }
            // Clan: GuildParent exterior (NameBox por defecto en celdas de amigos).
            var gname = (info.guild != null ? info.guild.guild_name : null) ?? (u.guild != null ? u.guild.guild_name : null);
            var inside = cell.Find("Name&Rank/NameBoxComponent/NameParent/GuildParent/Horizontal"); if (inside != null) inside.gameObject.SetActive(false);
            var outside = cell.Find("Name&Rank/NameBoxComponent/GuildParent/Horizontal");
            if (outside != null) { outside.gameObject.SetActive(!string.IsNullOrEmpty(gname)); var gt = outside.Find("GuildTextOutside"); if (gt != null && gt.TryGetComponent<Text>(out var g)) g.text = gname ?? ""; }
            var rk = cell.Find("Name&Rank/NameBoxComponent/rankingText"); if (rk != null) rk.gameObject.SetActive(false);
            var fe = cell.Find("Name&Rank/NameBoxComponent/FriendOrEmoji"); if (fe != null) fe.gameObject.SetActive(false);
            // RankImageComponent.SetSprite(rank): Image si rank < 800, GodImage si >= 800; sin rank_info se oculta.
            var rg = cell.Find("Name&Rank/RankImageComponent");
            if (rg != null)
            {
                int rank = info.rank_info != null ? info.rank_info.rank : 0, level = info.rank_info != null ? info.rank_info.level : 0;
                var sprite = rank > 0 ? Resources.Load<Sprite>("Recovered606/Sprites/RankIcon_" + RecoveredVsHome.RankIconName(rank, level)) : null;
                rg.gameObject.SetActive(sprite != null);
                if (sprite != null) { var img = rg.GetComponent<Image>(); if (img != null) { img.sprite = sprite; img.enabled = rank < 800; } var god = rg.Find("GodImage"); if (god != null) { god.gameObject.SetActive(rank >= 800); if (rank >= 800) RecoveredSeasonDialog.ApplyGodSprites(god, 0f); } foreach (var nx in rg.GetComponentsInChildren<Text>(true)) if (nx.name == "NumText") nx.gameObject.SetActive(false); }
            }
        }

        // ---- ConfirmDeleteFriendDialog + friend/remove ----
        private void AskDelete(RecoveredFriendInfo info)
        {
            if (confirmTree != null) return;
            try
            {
                confirmTree = BuildDialog(pack, "ConfirmDeleteFriendDialog", frontend.Navigation.Pages[MainPage.Versus].Root.transform, 60);
                var nt = confirmTree.Find("NameText"); if (nt != null && nt.TryGetComponent<Text>(out var t)) t.text = info.user.screen_name ?? "";
                var rank = confirmTree.Find("RankImageComponent"); if (rank != null) rank.SetActive(false);
                var box = confirmTree.Find("NameBoxComponent"); if (box != null && box.TryGetComponent<Image>(out var bi)) { var bb = box.GetComponent<RecoveredCoverBinding>() ?? box.AddComponent<RecoveredCoverBinding>(); bb.BindSprite(covers, info.user.name_box != null ? info.user.name_box.fore_box : null, bi); }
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
            yield return frontend.Services.PostFriendAction(RecoveredReadContracts.FriendRemove, body, r => resp = r);
            if (resp != null) { friends.RemoveAll(f => f.user != null && (f.user.player_id ?? f.user.auid) == id); ReloadFriends(); }
        }

        private void ReloadFriends()
        {
            var sr = ConfigureScroll(tree); if (sr == null) return;
            for (int i = sr.content.childCount - 1; i >= 0; i--) { var c = sr.content.GetChild(i); if (c.name == "BuddyListCell") Destroy(c.gameObject); }
            shown = 0; ShowNoFriends(friends.Count == 0); AppendFriends();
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
                BindPlayer(cell, req.player);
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
            yield return frontend.Services.PostFriendAction(RecoveredReadContracts.FriendProcess, body, r => resp = r);
            if (resp == null) yield break;
            pending.RemoveAll(p => p.player != null && p.player.user != null && ids.Contains(p.player.user.player_id)); RefreshPending();
            if (reply == 1 && tree != null) { RecoveredFriendListData data = null; yield return frontend.Services.FetchFriendList("", d => data = d); if (data != null) { friends = new List<RecoveredFriendInfo>(data.friends ?? new RecoveredFriendInfo[0]); ReloadFriends(); } }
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
                var input = searchTree.Find("InputField") != null ? searchTree.Find("InputField").GetComponent<InputField>() : null;
                Wire(searchTree, "SearchButton", () => { if (input != null && !string.IsNullOrWhiteSpace(input.text)) StartCoroutine(Search(input.text.Trim())); });
                Wire(searchTree, "ClearButton", () => { if (input != null) input.text = ""; });
                Wire(searchTree, "CopyButton", () => { if (me != null) GUIUtility.systemCopyBuffer = me.player_id ?? me.auid; });
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] SearchFriendsDialog fallo: " + e); Kill(ref searchTree); }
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
                BindAddCell(cell, req);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
        }

        // AddFriendCellDisplay: ya amigos -> "already_friends"; solicitud enviada -> "have_applied_friend"; si no boton "apply_friend" (-> friend/apply por clic).
        private void BindAddCell(Transform cell, RecoveredFriendRequest r)
        {
            var se = cell.Find("StatusButtonElement"); if (se != null) se.gameObject.SetActive(false);
            bool friend = r.player.relation == 1, applied = r.state == 1;
            var apply = cell.Find("StatusCell/ApplyButton"); var at = cell.Find("StatusCell/ApplyText");
            if (apply != null) apply.gameObject.SetActive(!friend && !applied);
            if (at != null) { at.gameObject.SetActive(friend || applied); if (at.TryGetComponent<Text>(out var t)) t.text = friend ? RecoveredLocalization.Text("already_friends", "Already friends") : RecoveredLocalization.Text("have_applied_friend", "Applied"); }
            WireButton(cell, "StatusCell/ApplyButton", () => StartCoroutine(Apply(r, cell)));
        }

        // Seccion "recently_player" (FriendsTitleCell + AddFriendCell por cada FriendListRespModel.recent_players que no sea ya amigo), encima de la lista de amigos.
        // No confirmado (la logica generica de BaseFriendsScrollView no esta en el Ghidra legible): limite de filas/plegado con MoreButton/FriendsExpandCell y orden: aqui todas, sin plegar.
        private void BuildRecents()
        {
            var sr = ConfigureScroll(tree); if (sr == null || list == null || list.recent_players == null) return;
            var ids = new HashSet<string>(); foreach (var f in friends) if (f.user != null) ids.Add(f.user.player_id ?? f.user.auid);
            var rows = new List<RecoveredFriendRequest>(); foreach (var r in list.recent_players) if (r != null && r.player != null && r.player.user != null && r.player.relation != 1 && !ids.Contains(r.player.user.player_id ?? r.player.user.auid)) rows.Add(r);
            if (rows.Count == 0) return;
            var title = NewCell("FriendsTitleCell", sr.content);
            if (title != null)
            {
                var tt = title.Find("BgImage/TitleText"); if (tt != null && tt.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("recently_player", "Recent Games");
                var bc = title.Find("ButtonCell"); if (bc != null) bc.gameObject.SetActive(false);
                title.SetSiblingIndex(0);
            }
            int idx = 1;
            foreach (var r in rows) { var cell = NewCell("AddFriendCell", sr.content); if (cell == null) continue; BindPlayer(cell, r.player); BindAddCell(cell, r); cell.SetSiblingIndex(idx++); }
            Debug.Log("[BBPC.Friends] recientes=" + rows.Count);
        }

        // FriendManager.RequestFriendApply(playerID, refer, immediate=false): solo por clic.
        private IEnumerator Apply(RecoveredFriendRequest req, Transform cell)
        {
            string id = req.player.user.player_id; int refer = req.refer > 0 ? req.refer : 4; string resp = null; // 4 = SearchID, 5 = SearchName
            string body = RecoveredReadContracts.FriendApplyBody(RecoveredReadContracts.NewClientId(), id, refer, req.extra);
            yield return frontend.Services.PostFriendAction(RecoveredReadContracts.FriendApply, body, r => resp = r);
            if (resp == null || cell == null) yield break;
            var apply = cell.Find("StatusCell/ApplyButton"); if (apply != null) apply.gameObject.SetActive(false);
            var at = cell.Find("StatusCell/ApplyText"); if (at != null) { at.gameObject.SetActive(true); if (at.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("have_applied_friend", "Applied"); }
        }

        // Prueba autorizada por el usuario (una sola vez): lee friend/pending; si hay EXACTAMENTE 1 y el perfil del port se llama RyoBtw, la acepta (process reply=1) y guarda request/respuesta.
        public IEnumerator TestAcceptSingle()
        {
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
                string dir = Environment.GetEnvironmentVariable("BBPC_REPORT_DIR") ?? @"C:\Users\elpri\Downloads\BB_PC\unity\BB_PC\analysis\agent-reports";
                string esc = resp == null ? "null" : "\"" + resp.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "friend-process-sample.json"), "{\"route\":\"/beatmusic/friend/process\",\"request\":" + body + ",\"response_raw\":" + esc + "}");
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] no se pudo guardar friend-process-sample: " + e.Message); }
        }

        private static void Kill(ref RecoveredUiTree t) { if (t != null && t.Root != null) { t.Root.SetActive(false); Destroy(t.Root); } t = null; }

        public void CloseAll() { Kill(ref confirmTree); Kill(ref searchTree); Kill(ref handleTree); Kill(ref tree); }
        private void OnDestroy() { Wheel(false); }
    }
}
