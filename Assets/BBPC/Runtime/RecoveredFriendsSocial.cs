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
        [Serializable] private sealed class EmoRow { public string eid; public EmoCover cover; public int state; public long used_ts; }
        internal sealed class EmojiItem { public string eid; public int state; public long usedTs; public string raw; public SongImage cover; }

        private static List<EmojiItem> emojiItems; private bool emojiLoading;
        private RecoveredUiData toastPack; private RectTransform openPopup;
        private RecoveredUiTree inviteTree; private bool inviteShowing;

        private void InitSocial()
        {
            RecoveredWebSocket.FriendInviteReceived += OnFriendInvite;
            RecoveredWebSocket.PrivateMessageReceived += OnPrivateMessage;
        }
        private void OnDestroySocial()
        {
            RecoveredWebSocket.FriendInviteReceived -= OnFriendInvite;
            RecoveredWebSocket.PrivateMessageReceived -= OnPrivateMessage;
        }

        // ---- celda de amigo: boton de emoji (globo verde) + Invite ----
        private void BindEmoji(Transform cell, RecoveredFriendInfo info, bool idle)
        {
            var ec = cell.Find("StatusButtonElement/EmoticonComponent"); if (ec == null) return;
            ec.gameObject.SetActive(idle);
            var old = ec.Find("DialogImage"); if (old != null) old.gameObject.SetActive(false); // emojiTransformOld (newType=true usa PopupWindow)
            var pw = ec.Find("PopupWindow") as RectTransform;
            if (pw != null)
            {
                pw.localScale = Vector3.zero; // RefreshDrawer(false): DOScale(0)
                if (pw.GetComponent<Canvas>() == null) { var c = pw.gameObject.AddComponent<Canvas>(); c.overrideSorting = true; c.sortingOrder = 45; pw.gameObject.AddComponent<GraphicRaycaster>(); }
            }
            var captured = info;
            WireButton(cell, "StatusButtonElement/EmoticonComponent/EmojiButton", () => ToggleEmoji(pw, captured));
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
                    if (bt.TryGetComponent<Button>(out var btn)) { btn.onClick.RemoveAllListeners(); btn.onClick.AddListener(() => SendEmoji(captured, info)); }
                }
                var tag = cell.transform.Find("TagImage"); if (tag != null) tag.gameObject.SetActive(it.state == 1);
                if (++n % 10 == 0) yield return null;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content as RectTransform);
        }

        // EmojiScrollView.HandleEmojiCellClick -> EmotionNotificationManager.SendPrivateMessage: WS 954 {target_id,type:1,emoticon{...used_ts=ahora},__season_id__}.
        private void SendEmoji(EmojiItem it, RecoveredFriendInfo info)
        {
            var ws = RecoveredWebSocket.Instance; string target = info.user != null ? (info.user.player_id ?? info.user.auid) : null;
            if (openPopup != null) { openPopup.localScale = Vector3.zero; openPopup = null; }
            if (ws == null || string.IsNullOrEmpty(target)) { Debug.LogWarning("[BBPC.Friends] emoji: sin WS o sin player_id"); return; }
            string emo = System.Text.RegularExpressions.Regex.Replace(it.raw, "\"used_ts\"\\s*:\\s*-?\\d+", "\"used_ts\":" + ws.ServerNowMs());
            Debug.Log("[BBPC.Friends] emoji " + it.eid + " -> " + target + " (WS 954)");
            ws.SendPrivateEmoticon(target, emo, 0);
        }

        // ---- boton Invite: WSSendFriendGameInvite(playerId, ReferType.Friend) ----
        private void InviteFriend(Transform cell, RecoveredFriendInfo info)
        {
            var ws = RecoveredWebSocket.Instance; string id = info.user != null ? info.user.player_id : null;
            if (ws == null || string.IsNullOrEmpty(id)) { Debug.LogWarning("[BBPC.Friends] invitar: sin WS o sin player_id"); return; }
            // inviteGameButton -> CreateFriendGameRoomDialog: crea la sala (room/create), entra y SOLO entonces sale el 950 con el token de la sala.
            var room = RecoveredPrivateRoom.Current;
            if (room == null) { Debug.LogWarning("[BBPC.Friends] invitar: sin RecoveredPrivateRoom"); return; }
            room.CreateThen(() =>
            {
                CloseAll(); // CreateFriendGameRoomDialog -> sala: DismissAllDialog, no queda el panel de amigos bajo la sala
                string cid = ws.SendFriendGameInvite(id, 1);
                Debug.Log("[BBPC.Friends] invitacion enviada a " + id + " client_id=" + cid);
                if (cid != null && cell != null) { var ib = cell.Find("StatusButtonElement/StatusCell/InviteButton"); if (ib != null) ib.gameObject.SetActive(false); }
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
            int appLoc = (int)LongOf(restG, "app_location"), refer = (int)LongOf(restG, "refer_type");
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
            if (ws != null) ws.SendFriendInviteReply(inviter, guildId, token, refer, reply);
            if (reply == 1) CloseAll(); // OnApply: JoinOnlineGame(..., onSuccess=DialogManager.DismissAllDialog): no quedan paneles (amigos/busqueda/solicitudes) bajo la sala
            if (reply == 1 && RecoveredPrivateRoom.Current != null) RecoveredPrivateRoom.Current.JoinByToken(token); // aceptar -> room/join
        }
        private void CloseInvite() { Kill(ref inviteTree); if (inviteHolder != null) Destroy(inviteHolder.gameObject); inviteHolder = null; inviteShowing = false; }
        private Transform inviteHolder;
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
        public void TestShowInvite()
        {
            string id = friends.Count > 0 && friends[0].user != null ? friends[0].user.player_id : "TEST", nm = friends.Count > 0 && friends[0].user != null ? friends[0].user.screen_name : "Test";
            OnFriendInvite("{\"player\":{\"user\":{\"player_id\":\"" + id + "\",\"screen_name\":\"" + (nm ?? "").Replace("\"", "") + "\"}},\"app_location\":5,\"game_location\":1,\"token\":\"TESTTOKEN\",\"refer_type\":1}");
        }

        // ---- 955 entrante: EmotionNotificationManager.ShowPrivateMessage -> PrivateMessageManager.ShowPrivateMessage -> PrivateMessageCell (bundle privatemessage, popupTime 5 s). ----
        // El emoji original es un bundle animado (asset.android.url, ShowEmoticonComponent.LoadEmojiObj): aqui se muestra la imagen cover (RecoveredCoverCache); la animacion no esta portada.
        private const string PmPackMd5 = "4ea551499f7bf8931e7d97ce06dccc52"; // privatemessage: PrivateMessageCell
        private RecoveredUiData pmPack; private GameObject pmToast; private RectTransform pmCell;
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
            if (pmToast != null) Destroy(pmToast);
            RecoveredUiTree tree;
            try
            {
                if (pmPack == null) pmPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PmPackMd5 });
                var scene = pmPack != null ? Array.Find(pmPack.scenes, s => s.name == "PrivateMessageCell") : null;
                if (scene == null) { Debug.LogWarning("[BBPC.Friends] PrivateMessageCell ausente: " + RecoveredUiPacks.LastError); yield break; }
                var holder = new GameObject("PrivateMessage", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup)); holder.transform.SetParent(frontend.transform, false);
                var cv = holder.GetComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = frontend.PortraitCamera; cv.planeDistance = 100; cv.overrideSorting = true; cv.sortingOrder = 2100; pmToast = holder;
                var sc = holder.AddComponent<RecoveredCanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(720, 1280); sc.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; sc.matchWidthOrHeight = 0f;
                tree = RecoveredUiBuilder.Build(pmPack, scene, holder.transform, frontend.PortraitCamera);
                pmCell = tree.Find("PrivateMessageCell") != null ? (RectTransform)tree.Find("PrivateMessageCell").transform : null;
                if (pmCell != null) { pmCell.anchorMin = pmCell.anchorMax = new Vector2(.5f, 1f); pmCell.pivot = new Vector2(.5f, .5f); pmCell.localScale = Vector3.one; pmCell.anchoredPosition = new Vector2(0, -325); }
                // reply (EmojiButton del EmoticonComponent) e IgnoreButton visibles como en el original (sin accion: no portadas); se ocultan solo los desplegables.
                foreach (var go in tree.Objects.Values) if (go != null && (go.name == "Partical" || go.name == "FriendButton" || go.name == "SpriteLoadingIndicator" || go.name == "DialogImage" || go.name == "PopupWindow")) go.SetActive(false);
                var nr = tree.Find("Name&Rank"); if (nr != null && nr.transform.parent != null) BindPlayer(nr.transform.parent, who);
                var et = tree.Find("EmojiTransform");
                if (et != null && row.cover != null)
                {
                    var rgo = new GameObject("Emoji", typeof(RectTransform), typeof(RawImage)); rgo.transform.SetParent(et.transform, false);
                    var rr = (RectTransform)rgo.transform; rr.anchorMin = Vector2.zero; rr.anchorMax = Vector2.one; rr.offsetMin = rr.offsetMax = Vector2.zero;
                    var raw = rgo.GetComponent<RawImage>(); var b = rgo.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, new SongImage { urls = row.cover.urls, uri = row.cover.uri }, raw, null, true, true);
                }
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Friends] PrivateMessageCell fallo: " + e); if (pmToast != null) Destroy(pmToast); yield break; }
            Debug.Log("[BBPC.Friends] toast emoji " + row.eid + " de " + (who.user != null ? who.user.player_id : "?"));
            var g = pmToast; var cg = g.GetComponent<CanvasGroup>(); var cell2 = pmCell;
            float t = 0; // BaseToastMessage.ShowPrivateMessageWithTime: entra 112 px en .3 s
            while (g != null && t < .3f) { t += Time.unscaledDeltaTime; cell2.anchoredPosition = new Vector2(0, -325 + 112f * (1f - t / .3f)); yield return null; }
            t = 0; while (g != null && t < 5f) { t += Time.unscaledDeltaTime; yield return null; } // popupTime = 5
            t = 0; while (g != null && t < .3f) { t += Time.unscaledDeltaTime; cg.alpha = 1f - t / .3f; yield return null; }
            if (g != null) Destroy(g);
        }

        // Solo pruebas (driver, Development Build): simula un 955 con un payload real (anonimizado). No envia nada.
        public void TestShowPrivateEmoji()
        {
            OnPrivateMessage("955", "{\"source\":{\"user\":{\"auid\":\"TEST0001\",\"screen_name\":\"Test Friend\",\"player_id\":\"TEST0001\",\"region\":\"pe\",\"rank_info\":{\"rank\":800,\"min_star\":25,\"star\":173,\"bonus_point\":63,\"rank_num\":178}},\"type\":1,\"emoticon\":{\"asset\":{},\"cover\":{\"uri\":\"mtools/beatmusic/image/sticker_amy_love.png\",\"urls\":[\"http://cdn.makeawesomeapps.com/mtools/beatmusic/image/sticker_amy_love.png\"]},\"eid\":\"sticker_amy_love\",\"state\":0,\"used_ts\":1796200142540}}}");
        }
    }
}
