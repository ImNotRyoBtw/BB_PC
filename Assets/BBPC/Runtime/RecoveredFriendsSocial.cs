using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Parte "social" de la lista de amigos (WS): selector de emojis del amigo (EmoticonComponent/EmojiScrollView/EmoticonUseCell),
    // invitacion 950, invitacion recibida 951 (FriendGameInviteDialog) y respuesta 952, mensajes privados 954/955 entrantes (solo log).
    // Ghidra: BuddyListCellEventHandler (inviteGameButton -> CreateFriendGameRoomDialog; applyButton -> SendInvite -> FriendManager.WSSendFriendGameInvite),
    // EmoticonComponent.RefreshBuddyEmojiButton (modo 2, newType) + EmojiScrollView.HandleEmojiCellClick -> EmotionNotificationManager.SendPrivateMessage (WS 954),
    // AppManager.ShowGameInviteIfNeed -> DialogTool.CreateFriendGameInviteDialog; FriendGameInviteDialog.OnApply/OnCancel -> FriendManager.WSSendFriendInviteReply (952, reply 1/2).
    public sealed partial class RecoveredFriendsDialog
    {
        private const string ToastPackMd5 = "0a2378bc443c3786e119719266020a93"; // toastmessage: EmoticonUseCell
        [Serializable] private sealed class EmoCover { public string[] urls; public string uri; }
        [Serializable] private sealed class EmoUrl { public string url, md5; }
        [Serializable] private sealed class EmoAsset { public EmoUrl android; }
        [Serializable] private sealed class EmoRow { public string eid; public EmoCover cover; public EmoAsset asset; public int state; public long used_ts; }
        internal sealed class EmojiItem { public string eid; public int state; public long usedTs; public string raw; public SongImage cover; }

        private static List<EmojiItem> emojiItems; private bool emojiLoading;
        private RecoveredUiData toastPack; private RectTransform openPopup;
        private RecoveredUiTree inviteTree; private bool inviteShowing;

        private void InitSocial()
        {
            RecoveredWebSocket.FriendInviteReceived += OnFriendInvite;
            RecoveredWebSocket.FriendApplyReceived += OnFriendApplyWs;
            RecoveredWebSocket.GuildInviteReceived += OnGuildInviteWs;
            RecoveredWebSocket.PrivateMessageReceived += OnPrivateMessage;
        }
        private void OnDestroySocial()
        {
            RecoveredWebSocket.FriendInviteReceived -= OnFriendInvite;
            RecoveredWebSocket.FriendApplyReceived -= OnFriendApplyWs;
            RecoveredWebSocket.GuildInviteReceived -= OnGuildInviteWs;
            RecoveredWebSocket.PrivateMessageReceived -= OnPrivateMessage;
        }

        // ---- celda de amigo: boton de emoji (globo verde) + Invite ----
        private void BindEmoji(Transform cell, RecoveredFriendInfo info, bool idle)
        {
            var ec = cell.Find("StatusButtonElement/EmoticonComponent"); if (ec == null) return;
            ec.gameObject.SetActive(idle);
            var pw = PreparePopup(ec, invHolder != null && cell.IsChildOf(invHolder) ? 1501 : 45); // el PopupWindow lleva su propio Canvas: debe quedar por encima del dialogo que lo contiene (GameInvitationDialog = 1500)
            var captured = info;
            WireButton(cell, "StatusButtonElement/EmoticonComponent/EmojiButton", () => ToggleEmoji(pw, captured));
        }

        // EmoticonComponent: DialogImage (old) oculto, PopupWindow (new) a escala 0 con su propio Canvas para recibir clics.
        private static RectTransform PreparePopup(Transform ec, int sorting)
        {
            var old = ec.Find("DialogImage"); if (old != null) old.gameObject.SetActive(false); // emojiTransformOld (newType=true usa PopupWindow)
            var pw = ec.Find("PopupWindow") as RectTransform;
            if (pw != null)
            {
                pw.localScale = Vector3.zero; // RefreshDrawer(false): DOScale(0)
                if (pw.GetComponent<Canvas>() == null) { var c = pw.gameObject.AddComponent<Canvas>(); c.overrideSorting = true; c.sortingOrder = sorting; pw.gameObject.AddComponent<GraphicRaycaster>(); }
            }
            return pw;
        }

        private void ToggleEmoji(RectTransform popup, RecoveredFriendInfo info)
        {
            if (popup == null) return;
            bool wasOpen = popup.localScale.x > 0.01f;
            if (openPopup != null) openPopup.localScale = Vector3.zero;
            openPopup = null;
            if (wasOpen) return;
            StartCoroutine(OpenEmoji(popup, info));
        }

        private IEnumerator OpenEmoji(RectTransform popup, RecoveredFriendInfo info)
        {
            if (emojiItems == null)
            {
                if (emojiLoading) yield break;
                emojiLoading = true; string body = null;
                yield return frontend.Services.FetchObserved(RecoveredReadContracts.EmoticonList, b => body = b);
                emojiLoading = false;
                if (body == null) { Debug.LogWarning("[BBPC.Friends] emoticon/list sin respuesta"); yield break; }
                emojiItems = ParseEmojis(body);
                Debug.Log("[BBPC.Friends] emoticon/list items=" + emojiItems.Count);
            }
            if (popup == null) yield break;
            Transform content = null; foreach (var t in popup.GetComponentsInChildren<Transform>(true)) if (t.name == "Content") { content = t; break; }
            if (content == null) { Debug.LogWarning("[BBPC.Friends] PopupWindow sin Content"); yield break; }
            if (content.childCount == 0) yield return FillEmoji(popup, content, info);
            if (popup == null) yield break;
            popup.localScale = new Vector3(1.66f, 1.66f, 1f); openPopup = popup; // RefreshDrawer(true): DOScale(targetScaleNew = 1,66 (0x3fd47ae1), igual al PopupWindow del BuddyListCell original)
        }

        // emoticon/list: {"status":1,"data":{"items":[{eid,cover{urls,uri},asset,state,used_ts}...]}}. CurrentEmoticonListForUse: sin ocultos (state 2), fijados (1) primero, luego orden del servidor.
        internal static List<EmojiItem> ParseEmojis(string body)
        {
            var res = new List<EmojiItem>(); int i = body.IndexOf("\"items\"", StringComparison.Ordinal); if (i < 0) return res;
            i = body.IndexOf('[', i); if (i < 0) return res;
            int depth = 0, start = -1; bool str = false;
            for (int k = i + 1; k < body.Length; k++)
            {
                char c = body[k];
                if (str) { if (c == '\\') k++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true;
                else if (c == '{') { if (depth++ == 0) start = k; }
                else if (c == '}') { if (--depth == 0 && start >= 0) { AddEmoji(res, body.Substring(start, k - start + 1)); start = -1; } }
                else if (c == ']' && depth == 0) break;
            }
            return res.Where(e => e.state != 2).OrderBy(e => e.state == 1 ? 0 : 1).ToList();
        }
        private static void AddEmoji(List<EmojiItem> res, string raw)
        {
            try
            {
                var r = JsonUtility.FromJson<EmoRow>(raw); if (r == null || string.IsNullOrEmpty(r.eid)) return;
                var cv = r.cover != null ? new SongImage { urls = r.cover.urls, uri = r.cover.uri } : null;
                res.Add(new EmojiItem { eid = r.eid, state = r.state, usedTs = r.used_ts, raw = raw, cover = cv });
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] emoticono ilegible: " + e.Message); }
        }

        private IEnumerator FillEmoji(RectTransform popup, Transform content, RecoveredFriendInfo info)
        {
            if (toastPack == null) toastPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = ToastPackMd5 });
            var scene = toastPack != null ? Array.Find(toastPack.scenes, s => s.name == "EmoticonUseCell") : null;
            if (scene == null) { Debug.LogWarning("[BBPC.Friends] EmoticonUseCell ausente: " + RecoveredUiPacks.LastError); yield break; }
            if (content.TryGetComponent<HorizontalLayoutGroup>(out var hl)) { hl.childControlWidth = false; hl.childControlHeight = false; hl.childForceExpandWidth = false; }
            if (content.GetComponent<ContentSizeFitter>() == null) { var f = content.gameObject.AddComponent<ContentSizeFitter>(); f.horizontalFit = ContentSizeFitter.FitMode.PreferredSize; }
            var sr = popup.GetComponentInChildren<ScrollRect>(true);
            if (sr != null) { sr.horizontal = true; sr.vertical = false; sr.movementType = ScrollRect.MovementType.Clamped; if (sr.content == null) sr.content = content as RectTransform; }
            int n = 0;
            foreach (var it in emojiItems)
            {
                if (content == null) yield break;
                var ct = RecoveredUiBuilder.Build(toastPack, scene, content, frontend.PortraitCamera);
                var cell = ct.Find("EmoticonUseCell"); if (cell == null) { UnityEngine.Object.Destroy(ct.Root); continue; }
                cell.transform.SetParent(content, false); UnityEngine.Object.Destroy(ct.Root);
                var le = cell.GetComponent<LayoutElement>() ?? cell.AddComponent<LayoutElement>(); le.preferredWidth = 132; le.preferredHeight = 132;
                var bt = cell.transform.Find("Button");
                if (bt != null)
                {
                    if (bt.TryGetComponent<RawImage>(out var raw) && it.cover != null)
                    { var b = bt.GetComponent<RecoveredCoverBinding>() ?? bt.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, it.cover, raw, null, true, true); }
                    var captured = it;
                    if (bt.TryGetComponent<Button>(out var btn)) { btn.interactable = true; btn.transition = Selectable.Transition.None; btn.onClick.RemoveAllListeners(); btn.onClick.AddListener(() => SendEmoji(captured, info)); }
                }
                var tag = cell.transform.Find("TagImage"); if (tag != null) tag.gameObject.SetActive(it.state == 1);
                if (++n % 10 == 0) yield return null;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content as RectTransform);
        }

        // EmojiScrollView.HandleEmojiCellClick -> EmotionNotificationManager.SendPrivateMessage: WS 954 {target_id,type:1,emoticon{...used_ts=ahora},__season_id__}.
        private readonly Dictionary<RectTransform, string> emojiReply = new Dictionary<RectTransform, string>();
        private readonly Dictionary<RectTransform, PmState> emojiOwner = new Dictionary<RectTransform, PmState>();
        // Solo pruebas (driver "dryrun"): no envia 950/954/956 reales (invitar, responder emoji, ignorar).
        internal static bool dryRunSocial;
        public static void SetDryRun(bool on) { dryRunSocial = on; }
        private void SendEmoji(EmojiItem it, RecoveredFriendInfo info)
        {
            Debug.Log("[BBPC.Friends] click emoji " + it.eid);
            var ws = RecoveredWebSocket.Instance; string target = info.user != null ? (info.user.player_id ?? info.user.auid) : null;
            string rid = null; PmState owner = null;
            if (openPopup != null) { emojiReply.TryGetValue(openPopup, out rid); emojiOwner.TryGetValue(openPopup, out owner); openPopup.localScale = Vector3.zero; openPopup = null; }
            if (owner != null) owner.Resume(); // StatusReset(false): ResetInvoke(true)
            if (ws == null || string.IsNullOrEmpty(target)) { Debug.LogWarning("[BBPC.Friends] emoji: sin WS o sin player_id"); return; }
            string emo = System.Text.RegularExpressions.Regex.Replace(it.raw, "\"used_ts\"\\s*:\\s*-?\\d+", "\"used_ts\":" + ws.ServerNowMs());
            Debug.Log("[BBPC.Friends] emoji " + it.eid + " -> " + target + " reply_client_id=" + (rid ?? "") + ((dryRunSocial || !RecoveredNetPolicy.SendVerified("BBPC_SOCIAL_REAL")) ? " (dry-run, WS 954 no enviado)" : " (WS 954)"));
            if (!dryRunSocial && RecoveredNetPolicy.SendVerified("BBPC_SOCIAL_REAL")) ws.SendPrivateEmoticon(target, emo, 0, rid);
            // SendPrivateMessage -> ShowPrivateReplyMessage -> PrivateMessageManager.ShowReplyMessage (ReplyMessageCell)
            EmoRow row = null; try { row = JsonUtility.FromJson<EmoRow>(emo); } catch { }
            if (row != null) StartCoroutine(ShowToast(true, info, row, null));
        }

        // ---- boton Invite (inviteGameButton): BuddyListCellEventHandler.<Awake>b__6_2 -> Tracker click_invite_and_create -> CreateFriendGameRoomDialog.Refresh(player, Friend) ----
        private RecoveredUiTree createTree; private Transform createHolder;
        // SOLO driver (Dev): abre CreateFriendGameRoomDialog con el primer amigo.
        public void TestInviteFirst() { if (Debug.isDebugBuild && friends != null && friends.Count > 0) InviteFriend(null, friends[0]); }
        private void InviteFriend(Transform cell, RecoveredFriendInfo info)
        {
            Debug.Log("[BBPC.Friends] Tracker battle_mode/friend_manage/click_invite_and_create");
            if (createTree != null) return;
            try
            {
                var gp = RecoveredUiPacks.Load(new RemoteSongFile { md5 = GuildDialogMd5 });
                if (gp == null) { Debug.LogWarning("[BBPC.Friends] CreateFriendGameRoomDialog: " + RecoveredUiPacks.LastError); return; }
                createHolder = Overlay("CreateFriendGameRoom", 1500);
                createTree = BuildDialog(gp, "CreateFriendGameRoomDialog", createHolder, 1500);
                EnsureRaycasters(createHolder);
                foreach (var go in createTree.Objects.Values) if (go != null && (go.name == "Partical" || go.name == "EmoticonComponent" || go.name == "FriendButton")) go.SetActive(false);
                // BaseCreateGameDialog.Refresh: titulo create_game_with_invite_title, inviteParent activo con BFCover + NameRank del invitado.
                // Titulo: en la foto original (con invitado) sale "Create Game" (create_game_title).
                var title = createTree.Find("title"); if (title != null && title.TryGetComponent<Text>(out var tt)) tt.text = RecoveredLocalization.Text("create_game_title", "Create Game");
                var nrt = createTree.Find("Name&Rank"); var ip = createTree.Find("InviteParent"); if (ip != null) ip.SetActive(info != null);
                if (info != null && nrt != null && nrt.transform.parent != null) { var bfi0 = nrt.transform.parent.Find("BFCover/BFIcon"); if (bfi0 != null) { var cb0 = bfi0.GetComponent<RecoveredCoverBinding>() ?? bfi0.gameObject.AddComponent<RecoveredCoverBinding>(); cb0.fitBox = new Vector2(100f, 104f); } BindPlayer(nrt.transform.parent, info); var rk = nrt.transform.Find("NameBoxComponent/rankingText"); if (rk != null) rk.gameObject.SetActive(false); } // BFCover + NameRank bajo BG
                Wire(createTree, "Close", CloseCreateRoom);
                // Boss Fight: BossFightButtonStateSelector.GetPeriodState (season boss_fight_entry) + GuildPeriodicButtonStyle: abierto = sprite normal; si no, notOpenedSprite (button02, gris) + texto + vs_clan_create_game_not_opened.
                var bf = createTree.Find("Bossfight"); bool bossOpen = frontend.Services.GetPeriodState(SeasonButton.BossFight).State == PeriodState.Opening;
                Debug.Log("[BBPC.Friends] CreateFriendGameRoomDialog: BossFight periodo=" + frontend.Services.GetPeriodState(SeasonButton.BossFight).State);
                Wire(createTree, "Bossfight", () =>
                {
                    Debug.Log("[BBPC.Friends] Tracker battle_mode/friend_manage/create_game_click_boss_fight abierto=" + bossOpen);
                    if (!bossOpen) return; // boton en estado "no abierto": el original no hace nada
                    var wsb = RecoveredWebSocket.Instance; string idb = info != null && info.user != null ? info.user.player_id : null; CloseAll();
                    Debug.Log("[BBPC.Friends] POST bossfight/create (crear sala de jefe + invitar) invitado=" + idb);
                    RecoveredBossFight.Open(frontend, () => { if (wsb != null && !string.IsNullOrEmpty(idb)) { string cidb = wsb.SendFriendGameInvite(idb, 1); Debug.Log("[BBPC.Friends] invitacion de boss enviada a " + idb + " client_id=" + cidb); } }); // CreateWithInvitationHandler.GetInviteRequest -> WSSendFriendGameInvite(refer Friend)
                });
                if (bf != null && !bossOpen)
                {
                    foreach (var a2 in gp.assets) if (a2.name == "button02" && bf.TryGetComponent<Image>(out var bfi)) { var sp = RecoveredUiBuilder.Asset<Sprite>(gp, a2.id); if (sp != null) bfi.sprite = sp; break; }
                    var bft = bf.transform.Find("Text"); if (bft != null && bft.TryGetComponent<Text>(out var bftt)) bftt.text = bftt.text + RecoveredLocalization.Text("vs_clan_create_game_not_opened", "(Closed)");
                }
                // CreateFriendGameRoomDialog.<Start>b__5_1: Room (room/create) + WithInvitationHandler: tras entrar, 950 con el token de la sala.
                Wire(createTree, "PrivateRoom", () => CreateRoomAndInvite(info));
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] CreateFriendGameRoomDialog fallo: " + e); CloseCreateRoom(); }
        }

        private void CloseCreateRoom() { Kill(ref createTree); if (createHolder != null) Destroy(createHolder.gameObject); createHolder = null; }

        private void CreateRoomAndInvite(RecoveredFriendInfo info)
        {
            Debug.Log("[BBPC.Friends] Tracker battle_mode/friend_manage/create_game_click_private_room");
            var ws = RecoveredWebSocket.Instance; string id = info != null && info.user != null ? info.user.player_id : null;
            if (ws == null || string.IsNullOrEmpty(id)) { Debug.LogWarning("[BBPC.Friends] invitar: sin WS o sin player_id"); return; }
            var room = RecoveredPrivateRoom.Current;
            if (room == null) { Debug.LogWarning("[BBPC.Friends] invitar: sin RecoveredPrivateRoom"); return; }
            Debug.Log("[BBPC.Friends] POST room/create (crear sala + invitar) body=<ver RecoveredPrivateRoom.Create> invitado=" + id);
            room.CreateThen(() =>
            {
                CloseAll(); // DismissAllDialog: no queda el panel de amigos bajo la sala
                string cid = ws.SendFriendGameInvite(id, 1);
                Debug.Log("[BBPC.Friends] invitacion enviada a " + id + " client_id=" + cid);
            });
        }

        // ---- 951: FriendGameInviteDialog ----
        private void OnFriendInvite(string payload)
        {
            if (inviteShowing) { Debug.Log("[BBPC.Friends] 951 ignorada: ya hay una invitacion abierta"); return; }
            // AppManager.ShowGameInviteIfNeed (Ghidra 0x2C6BBC0): solo se muestra con CurrentAppLocation < 1 (pestañas del menu) o 5 sala privada, 7 boss fight, 8 world boss, 9 3v3, 12 guild god slaying (y sin BlockFriendInvite).
            int loc = RecoveredWebSocket.AppLocationValue;
            if (!(loc < 1 || loc == 5 || loc == 7 || loc == 8 || loc == 9 || loc == 12)) { Debug.Log("[BBPC.Friends] 951 ignorada: app_location actual=" + loc + " no admite invitaciones (como el original)"); return; }
            StartCoroutine(ShowInvite(payload));
        }

        private static string ObjectOf(string json, string key, out string rest)
        {
            rest = json; int i = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal); if (i < 0) return null;
            int a = json.IndexOf('{', i); if (a < 0) return null;
            int depth = 0; bool str = false;
            for (int k = a; k < json.Length; k++)
            {
                char c = json[k];
                if (str) { if (c == '\\') k++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true; else if (c == '{') depth++; else if (c == '}' && --depth == 0) { rest = json.Remove(i, k + 1 - i); return json.Substring(a, k - a + 1); }
            }
            return null;
        }

        private IEnumerator ShowInvite(string payload)
        {
            inviteShowing = true;
            string rest, restG; string player = ObjectOf(payload, "player", out rest); string guild = ObjectOf(rest, "guild", out restG);
            RecoveredFriendInfo who = null;
            if (player != null) { try { var d = RecoveredReadContracts.ReadFriendList("{\"status\":1,\"data\":{\"friends\":[" + player + "]}}"); if (d != null && d.friends != null && d.friends.Length > 0) who = d.friends[0]; } catch (Exception e) { Debug.LogWarning("[BBPC.Friends] 951 player ilegible: " + e.Message); } }
            string token = RecoveredWebSocket.StrField(restG, "token") ?? "", guildId = guild != null ? RecoveredWebSocket.StrField(guild, "guild_id") : null;
            int appLoc = (int)LongOf(restG, "app_location"); inviteAppLoc = appLoc; int refer = (int)LongOf(restG, "refer_type");
            string inviter = who != null && who.user != null ? who.user.player_id : null;
            if (string.IsNullOrEmpty(inviter)) { Debug.LogWarning("[BBPC.Friends] 951 sin player.player_id; ignorada"); inviteShowing = false; yield break; }
            try
            {
                if (pack == null) pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                if (pack == null) { Debug.LogWarning("[BBPC.Friends] " + RecoveredUiPacks.LastError); inviteShowing = false; yield break; }
                // Overlay propio sobre toda la UI (el original usa DialogManager): no depende de la pagina VS activa ni de la skin del Season panel.
                inviteHolder = Overlay("FriendGameInvite", 2090);
                inviteTree = BuildDialog(pack, "FriendGameInviteDialog", inviteHolder, 2090);
                foreach (var go in inviteTree.Objects.Values) if (go != null && (go.name == "Partical" || go.name == "EmoticonComponent" || go.name == "FriendButton")) go.SetActive(false);
                var nr = inviteTree.Find("Name&Rank"); if (nr != null && nr.transform.parent != null) BindPlayer(nr.transform.parent, who);
                var mt = inviteTree.Find("MessageText"); if (mt != null && mt.TryGetComponent<Text>(out var t)) t.text = RecoveredLocalization.Text("friend_invite_inquiry", "Accept Invitation to join the _$$_").Replace("_$$_", LocationText(appLoc));
                string tk = token, gid = guildId; int rf = refer;
                Wire(inviteTree, "ConfirmButton", () => ReplyInvite(inviter, gid, tk, rf, 1));
                Wire(inviteTree, "CancelButton", () => ReplyInvite(inviter, gid, tk, rf, 2));
                var more = inviteTree.Find("MoreButton"); if (more != null) more.SetActive(false); // BasePlayerMessageDialog.moreButton (perfil/ignorar): no portado
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] FriendGameInviteDialog fallo: " + e); CloseInvite(); yield break; }
            Debug.Log("[BBPC.Friends] invitacion 951 de " + inviter + " app_location=" + appLoc + " paginaActiva=" + frontend.Navigation.Pages[MainPage.Versus].Root.activeInHierarchy);
        }

        // BasePlayerMessageDialog.GetLocationStr: 5 sala privada, 7 boss fight, 8 world boss, 9 3v3, 12 guild god slaying.
        private static string LocationText(int loc)
        {
            switch (loc)
            {
                case 5: return RecoveredLocalization.Text("friend_refer_private_room", "Private Room");
                case 7: return RecoveredLocalization.Text("friend_refer_boss_fight", "BOSS FIGHT");
                case 8: return RecoveredLocalization.Text("friend_refer_world_boss", "SUPER BOSS");
                case 9: return RecoveredLocalization.Text("friend_refer_3v3", "3V3");
                case 12: return RecoveredLocalization.Text("friend_refer_guild_god_slaying", "Slay God");
                default: return "";
            }
        }
        private static long LongOf(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json ?? "", "\"" + key + "\"\\s*:\\s*(-?\\d+)"); long v; return m.Success && long.TryParse(m.Groups[1].Value, out v) ? v : 0;
        }

        private void ReplyInvite(string inviter, string guildId, string token, int refer, int reply)
        {
            var ws = RecoveredWebSocket.Instance; CloseInvite();
            if (dryRunSocial || !RecoveredNetPolicy.SendVerified("BBPC_SOCIAL_REAL")) { Debug.Log("[BBPC.Friends] 952 reply=" + reply + " (dry-run, no enviada)"); ws = null; }
            if (ws != null) ws.SendFriendInviteReply(inviter, guildId, token, refer, reply);
            if (reply == 1) CloseAll(); // OnApply: JoinOnlineGame(..., onSuccess=DialogManager.DismissAllDialog): no quedan paneles (amigos/busqueda/solicitudes) bajo la sala
            if (reply == 1 && inviteAppLoc == 7)
            { // JoinOnlineGameImpl -> JoinBossFight: POST bossfight/join (cambia estado: solo con BBPC_BOSS_MATCH_REAL=1)
                if (RecoveredNetPolicy.SendUnverified("BBPC_BOSS_MATCH_REAL")) RecoveredBossFight.OpenJoin(frontend, token);
                else Debug.Log("[BBPC.Friends] aceptar invitacion BossFight: POST bossfight/join room_id=" + token + " (dry-run, no enviado)");
            }
            else if (reply == 1 && RecoveredPrivateRoom.Current != null) RecoveredPrivateRoom.Current.JoinByToken(token); // aceptar -> room/join
        }
        private void CloseInvite() { Kill(ref inviteTree); if (inviteHolder != null) Destroy(inviteHolder.gameObject); inviteHolder = null; inviteShowing = false; }
        private Transform inviteHolder; private int inviteAppLoc;
        // Canvas de pantalla completa (ScreenSpaceCamera, 828x1792 match 1 como las paginas) por encima de la UI del port.
        private Transform Overlay(string name, int sorting)
        {
            var h = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(RecoveredCanvasScaler), typeof(GraphicRaycaster)); h.transform.SetParent(frontend.transform, false);
            var cv = h.GetComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = frontend.PortraitCamera; cv.planeDistance = 100; cv.overrideSorting = true; cv.sortingOrder = sorting;
            var sc = h.GetComponent<RecoveredCanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(828, 1792); sc.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; sc.matchWidthOrHeight = 1f;
            return h.transform;
        }

        // Solo pruebas (driver): abre el selector de emojis de la primera celda (fuerza el boton aunque el amigo no este Free) y muestra una invitacion simulada. No envia nada.
        public IEnumerator TestOpenEmoji()
        {
            if (tree == null) yield break;
            RectTransform pw = null; RecoveredFriendInfo info = friends.Count > 0 ? friends[0] : null;
            var fc = FriendsContent(); if (fc == null) yield break;
            foreach (var tr in fc.GetComponentsInChildren<Transform>(true)) if (tr.name == "EmoticonComponent" && tr.parent != null && tr.parent.name == "StatusButtonElement") { tr.gameObject.SetActive(true); pw = tr.Find("PopupWindow") as RectTransform; break; }
            if (pw == null || info == null) { Debug.Log("[BBPC.Friends] test emoji: sin celda"); yield break; }
            yield return OpenEmoji(pw, info);
        }
        public void TestFriendToast() { var f = friends.Count > 0 ? friends[0] : null; if (f != null) RecoveredToast.ShowFriendInvitation(frontend, f.user, f.guild != null ? f.guild.guild_name : null, f.rank_info, RecoveredLocalization.Text("apply_friend_popup", "You sent _$$_ a friend request")); }
        public void TestShowInvite()
        {
            string id = friends.Count > 0 && friends[0].user != null ? friends[0].user.player_id : "TEST", nm = friends.Count > 0 && friends[0].user != null ? friends[0].user.screen_name : "Test";
            OnFriendInvite("{\"player\":{\"user\":{\"player_id\":\"" + id + "\",\"screen_name\":\"" + (nm ?? "").Replace("\"", "") + "\"}},\"app_location\":5,\"game_location\":1,\"token\":\"TESTTOKEN\",\"refer_type\":1}");
        }

        // ---- 955 entrante: EmotionNotificationManager.ShowPrivateMessage -> PrivateMessageManager.ShowPrivateMessage -> PrivateMessageCell (bundle privatemessage, popupTime 5 s). ----
        // El emoji original es un bundle animado (asset.android.url, ShowEmoticonComponent.LoadEmojiObj): aqui se muestra la imagen cover (RecoveredCoverCache); la animacion no esta portada.
        private const string PmPackMd5 = "4ea551499f7bf8931e7d97ce06dccc52"; // privatemessage: PrivateMessageCell, ReplyMessageCell
        private RecoveredUiData pmPack; private Transform pmHolder, pmToastParent;
        private static readonly HashSet<string> ignoreList = new HashSet<string>(); // EmotionNotificationManager.IgnoreList
        internal sealed class PmState { public bool paused, restart; public void Pause() { paused = true; } public void Resume() { paused = false; restart = true; } }

        private void OnPrivateMessage(string type, string payload)
        {
            string rest; var src = ObjectOf(payload, "source", out rest);
            if (src == null) { Debug.Log("[BBPC.Friends] mensaje privado " + type + " sin source"); return; }
            Debug.Log("[BBPC.Friends] mensaje privado " + type + " de " + (RecoveredWebSocket.StrField(src, "player_id") ?? "?") + " eid=" + (RecoveredWebSocket.StrField(src, "eid") ?? "?"));
            if (type == "955") StartCoroutine(ShowPrivateEmoji(src, rest));
        }

        private IEnumerator ShowPrivateEmoji(string src, string payloadRest)
        {
            // PrivateMessageModel: {source{user{...}}, type, reply_client_id, emoticon{...}, token}: el emoticon es hermano de source (no esta dentro del user).
            string r1, r2; string user = ObjectOf(src, "user", out r1), emo = ObjectOf(payloadRest ?? "", "emoticon", out r2) ?? ObjectOf(r1, "emoticon", out r2);
            if (user == null || emo == null) { Debug.LogWarning("[BBPC.Friends] 955 sin user/emoticon"); yield break; }
            RecoveredFriendInfo who = null; EmoRow row = null;
            try
            {
                var d = RecoveredReadContracts.ReadFriendList("{\"status\":1,\"data\":{\"friends\":[{\"user\":" + user + "}]}}"); if (d != null && d.friends != null && d.friends.Length > 0) who = d.friends[0];
                row = JsonUtility.FromJson<EmoRow>(emo);
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] 955 ilegible: " + e.Message); yield break; }
            if (who == null || row == null) yield break;
            // rank_info llega dentro del user del mensaje privado (muestra real: foto original con icono de rango 178 a la izquierda del marco); ReadFriendList solo lo lee hermano de user.
            if (who.rank_info == null) { try { string rr; var rk = ObjectOf(user, "rank_info", out rr) ?? ObjectOf(src, "rank_info", out rr); if (rk != null) who.rank_info = JsonUtility.FromJson<RecoveredFriendRank>(rk); } catch (Exception) { } }
            string pid = who.user != null ? who.user.player_id : null;
            if (pid != null && ignoreList.Contains(pid)) { Debug.Log("[BBPC.Friends] 955 de " + pid + " ignorado (IgnoreList)"); yield break; }
            string replyId = RecoveredWebSocket.StrField(payloadRest ?? "", "reply_client_id");
            yield return ShowToast(false, who, row, replyId);
        }

        // PrivateMessageParent (privatemessage_assets, typetree): Canvas 828x1792 match 1; PopupTransfrom anchors (0,0)-(1,0) pos (0,800) size (0,1300) pivot (.5,0);
        // Viewport (Mask) estirado; ToastParent anchors (0,0)-(1,0) size (0,618) pivot 0, VerticalLayoutGroup (padding top/bottom 25, spacing 40, UpperCenter, control width, force expand width).
        private Transform ToastParent()
        {
            if (pmToastParent != null) return pmToastParent;
            pmHolder = Overlay("PrivateMessage", 2100);
            var pop = new GameObject("PopupTransfrom", typeof(RectTransform)); pop.transform.SetParent(pmHolder, false);
            var pr = (RectTransform)pop.transform; pr.anchorMin = new Vector2(0, 0); pr.anchorMax = new Vector2(1, 0); pr.pivot = new Vector2(.5f, 0); pr.anchoredPosition = new Vector2(0, 800); pr.sizeDelta = new Vector2(0, 1300);
            var vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)); vp.transform.SetParent(pop.transform, false);
            var vr = (RectTransform)vp.transform; vr.anchorMin = Vector2.zero; vr.anchorMax = Vector2.one; vr.offsetMin = vr.offsetMax = Vector2.zero; vr.pivot = new Vector2(0, 1);
            var tp = new GameObject("ToastParent", typeof(RectTransform), typeof(VerticalLayoutGroup)); tp.transform.SetParent(vp.transform, false);
            var tr = (RectTransform)tp.transform; tr.anchorMin = new Vector2(0, 0); tr.anchorMax = new Vector2(1, 0); tr.pivot = new Vector2(0, 0); tr.anchoredPosition = Vector2.zero; tr.sizeDelta = new Vector2(0, 618);
            var v = tp.GetComponent<VerticalLayoutGroup>(); v.padding = new RectOffset(0, 0, 25, 25); v.spacing = 40; v.childAlignment = TextAnchor.UpperCenter;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false; v.childControlWidth = true; v.childControlHeight = false; v.childScaleWidth = false; v.childScaleHeight = false;
            pmToastParent = tp.transform; return pmToastParent;
        }

        private static float OutCubic(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); } // DOTween Ease 9

        private IEnumerator ApplySticker(Transform et, RemoteSongFile asset)
        {
            RecoveredStickerAsset.Sticker st = null; yield return RecoveredStickerAsset.Prepare(asset, r => st = r);
            if (st == null || et == null) yield break;
            RecoveredStickerAsset.Show(et, st);
        }

        // reply=false: PrivateMessageCell (toast recibido con Reply/Ignore); reply=true: ReplyMessageCell (confirmacion del emoji enviado).
        private IEnumerator ShowToast(bool reply, RecoveredFriendInfo who, EmoRow row, string replyId)
        {
            string sceneName = reply ? "ReplyMessageCell" : "PrivateMessageCell";
            GameObject cellGo; PmState st = new PmState();
            try
            {
                if (pmPack == null) pmPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PmPackMd5 });
                var scene = pmPack != null ? Array.Find(pmPack.scenes, sc => sc.name == sceneName) : null;
                if (scene == null) { Debug.LogWarning("[BBPC.Friends] " + sceneName + " ausente: " + RecoveredUiPacks.LastError); yield break; }
                var tree = RecoveredUiBuilder.Build(pmPack, scene, ToastParent(), frontend.PortraitCamera);
                var cellObj = tree.Find(sceneName); if (cellObj == null) { Destroy(tree.Root); yield break; }
                cellObj.transform.SetParent(ToastParent(), false); if (tree.Root != cellObj) Destroy(tree.Root);
                cellGo = cellObj;
                // oculta lo que el original esconde por defecto (efectos de rango, FriendButton, carga, selector viejo); el selector nuevo se cierra a escala 0
                foreach (var tf in cellGo.GetComponentsInChildren<Transform>(true)) { var n = tf.name; if (n == "Partical" || n == "FriendButton" || n == "DialogImage") tf.gameObject.SetActive(false); }
                var nr = cellGo.transform.Find("DialogBg/UserInfo/BgImage/Name&Rank"); if (nr == null) foreach (var tf in cellGo.GetComponentsInChildren<Transform>(true)) if (tf.name == "Name&Rank") { nr = tf; break; }
                if (nr != null && nr.parent != null) BindPlayer(nr.parent, who);
                Transform et = null; foreach (var tf in cellGo.GetComponentsInChildren<Transform>(true)) if (tf.name == "EmojiTransform") { et = tf; break; }
                if (et != null && row.asset != null && row.asset.android != null) StartCoroutine(ApplySticker(et, new RemoteSongFile { url = row.asset.android.url, md5 = row.asset.android.md5 })); // ShowLoadedEmoji: prefab real del bundle android_sticker_* + sonido
                if (!reply)
                {
                    foreach (var tf in cellGo.GetComponentsInChildren<Transform>(true)) // el EmoticonComponent de la celda (hijo directo, mode 2): selector de respuesta
                        if (tf.name == "EmoticonComponent" && tf.parent != null && tf.parent.name == "DialogBg")
                        {
                            var pw = PreparePopup(tf, 2101); if (pw == null) break;
                            emojiReply[pw] = replyId; emojiOwner[pw] = st;
                            var eb = tf.Find("EmojiButton"); var who2 = who;
                            if (eb != null && eb.TryGetComponent<Button>(out var ebtn)) { ebtn.interactable = true; ebtn.transition = Selectable.Transition.None; ebtn.onClick.RemoveAllListeners(); ebtn.onClick.AddListener(() => { bool wasOpen = pw.localScale.x > .01f; ToggleEmoji(pw, who2); if (wasOpen) st.Resume(); else st.Pause(); }); }
                            break;
                        }
                    Transform ib = null; foreach (var tf in cellGo.GetComponentsInChildren<Transform>(true)) if (tf.name == "IgnoreButton") { ib = tf; break; } var who3 = who;
                    if (ib != null && ib.TryGetComponent<Button>(out var ibtn)) { ibtn.interactable = true; ibtn.transition = Selectable.Transition.None; ibtn.onClick.RemoveAllListeners(); ibtn.onClick.AddListener(() => { st.Pause(); OpenBlockDialog(who3, st); }); } // _Start_b__12_0: CreateBlockRequestDialog + SetPrivateMessage; ResetInvoke(false)
                }
                if (cellGo.GetComponent<CanvasGroup>() == null) { var ncg = cellGo.AddComponent<CanvasGroup>(); ncg.blocksRaycasts = !reply; } // ReplyMessageCell: blocksRaycasts=false en el prefab
                var rt0 = (RectTransform)cellGo.transform; rt0.sizeDelta = Vector2.zero; // BaseToastMessage.Init: sizeDelta = (0,0)
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] " + sceneName + " fallo: " + e); yield break; }
            Debug.Log("[BBPC.Friends] toast " + (reply ? "respuesta " : "emoji ") + row.eid + " de " + (who.user != null ? who.user.player_id : "?"));
            var rt = (RectTransform)cellGo.transform; var cg = cellGo.GetComponent<CanvasGroup>(); var bg = cellGo.GetComponent<Image>();
            float t = 0; // ShowPrivateMessageWithTime: DOSizeDelta((0,112), .3 s, OutCubic)
            while (cellGo != null && t < .3f) { t += Time.unscaledDeltaTime; rt.sizeDelta = new Vector2(rt.sizeDelta.x, 112f * OutCubic(t / .3f)); yield return null; }
            if (cellGo == null) yield break;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, 112f);
            t = 0; // Invoke("Dismiss", popupTime = 5); ResetInvoke(false/true) lo pausa/reinicia
            while (cellGo != null && t < 5f) { if (st.restart) { st.restart = false; t = 0; } if (!st.paused) t += Time.unscaledDeltaTime; yield return null; }
            if (cellGo == null) yield break;
            t = 0; Color c0 = bg != null ? bg.color : Color.white; // Dismiss: DOFade(0, .4, OutCubic) + bgImage DOColor(1,1,1,0)
            while (cellGo != null && t < .4f) { t += Time.unscaledDeltaTime; cg.alpha = 1f - OutCubic(t / .4f); yield return null; }
            if (cellGo != null) Destroy(cellGo);
        }

        // ---- BlockRequestDialog (lightdialog23): PrivateMessageCell.ignoreButton -> DialogTool.CreateBlockRequestDialog + SetPrivateMessage ----
        private RecoveredUiTree blockTree; private Transform blockHolder;
        private void OpenBlockDialog(RecoveredFriendInfo who, PmState st)
        {
            if (blockTree != null) { st.Resume(); return; }
            try
            {
                if (pack == null) pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                blockHolder = Overlay("BlockRequest", 2200);
                blockTree = BuildDialog(pack, "BlockRequestDialog", blockHolder, 2200);
                EnsureRaycasters(blockHolder);
                string nm = who.user != null ? who.user.screen_name ?? "" : "", pid = who.user != null ? who.user.player_id : null;
                SetTxt(blockTree, "TextSB", RecoveredLocalization.Text("ignore_sb_private_message", "Block messages from _$$_").Replace("_$$_", nm)); // SetPrivateMessage
                SetTxt(blockTree, "TipsText", RecoveredLocalization.Text("ignore_private_message", "Block messages"));
                SetTxt(blockTree, "Text15", RecoveredLocalization.Text("ignore_15_minutes_private_message", "Block all messages within <color='#FF7800'>15 mins</color>"));
                Wire(blockTree, "IgnoreButton", () => DoIgnore(pid, 1, st));    // _Start_b__11_0: Tracker ignore, SendPrivateMessageIgnore(id, 2, 1, 1)
                Wire(blockTree, "ignore15Button", () => DoIgnore(pid, 2, st));  // _Start_b__11_1 (blockType 1): Tracker block_all, SendPrivateMessageIgnore(id, 2, 2, 1)
                Wire(blockTree, "CloseButton", CloseBlock); // Ghidra: solo ignore/ignore15 invocan messageDismissAction
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] BlockRequestDialog fallo: " + e); CloseBlock(); st.Resume(); }
        }
        private static void SetTxt(RecoveredUiTree t, string name, string text) { var go = t.Find(name); if (go != null && go.TryGetComponent<Text>(out var tx)) tx.text = text; }
        private void DoIgnore(string pid, int action, PmState st)
        {
            var ws = RecoveredWebSocket.Instance;
            if (!string.IsNullOrEmpty(pid))
            {
                if (action == 1) ignoreList.Add(pid); // SendPrivateMessageIgnore: IgnoreType 2 + IgnoreAction 1 -> IgnoreList.Add
                Debug.Log("[BBPC.Friends] ignorar mensajes de " + pid + " action_type=" + action + (dryRunSocial ? " (dry-run, WS 956 no enviado)" : " (WS 956)"));
                if (!dryRunSocial && ws != null) ws.SendPrivateIgnore(pid, 2, action);
            }
            CloseBlock(); st.Resume(); // messageDismissAction (_Start_b__12_1): ResetInvoke(true) + dismiss del dialogo
        }
        private void CloseBlock() { Kill(ref blockTree); if (blockHolder != null) Destroy(blockHolder.gameObject); blockHolder = null; }

        // Solo pruebas (driver, Development Build): simula un 955 con un payload real (anonimizado). No envia nada.
        public void TestShowPrivateEmoji()
        {
            string tnb = ""; try { var tp = System.IO.Path.Combine(Application.persistentDataPath, "test_namebox.json"); if (System.IO.File.Exists(tp)) tnb = ",\"name_box\":" + System.IO.File.ReadAllText(tp); } catch (Exception) { }
            OnPrivateMessage("955", "{\"source\":{\"user\":{\"auid\":\"TEST0001\",\"screen_name\":\"Test Friend\",\"player_id\":\"TEST0001\",\"region\":\"pe\"" + tnb + ",\"rank_info\":{\"rank\":800,\"min_star\":25,\"star\":173,\"bonus_point\":63,\"rank_num\":178}},\"type\":1,\"emoticon\":{\"asset\":{\"android\":{\"url\":\"http://cdn.makeawesomeapps.com/mtools/beatmusic/animation/android_sticker_amy_love_1016\",\"md5\":\"291710a84a8235781f7dcb3c0cddc74a\"}},\"cover\":{\"uri\":\"mtools/beatmusic/image/sticker_amy_love.png\",\"urls\":[\"http://cdn.makeawesomeapps.com/mtools/beatmusic/image/sticker_amy_love.png\"]},\"eid\":\"sticker_amy_love\",\"state\":0,\"used_ts\":1796200142540}}}");
        }
    }
}
