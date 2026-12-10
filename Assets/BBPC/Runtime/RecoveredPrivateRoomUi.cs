using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // UI de la sala privada (botones, boton de amigo, disco de la cancion). Ghidra: RoomNumberPresenter (Copy), FriendOrEmojiComponent.RefreshMode/RefreshRelation/AddFriend (0x2D887F8),
    // Relation (0 NoRelation, 1 Friend), buttonSprites = [haoyou, jiahaoyou, yishenqing]. CD: CDImage + Animator controller "CDAnimation" (sharedassets12, el mismo controller/clip que SongsLevelBar del ChooseSongsDialog).
    public sealed partial class RecoveredPrivateRoom
    {
        private RecoveredBattleTeamDialog roomTeam; private RecoveredRoomWsPlayer lastP1, lastP2;
        private HashSet<string> friendIds; private readonly HashSet<string> appliedIds = new HashSet<string>(); private bool friendsLoading;

        private void WireRoomButtons()
        {
            // RoomNumberPresenter.CopyButton: GUIUtility.systemCopyBuffer + toast vs_copied.
            Wire(hud, "CopyButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); GUIUtility.systemCopyBuffer = roomId; Debug.Log("[BBPC.Room] copiado " + roomId + " (systemCopyBuffer=" + GUIUtility.systemCopyBuffer + ")"); RecoveredToast.ShowFavoriteTips(frontend, RecoveredLocalization.Text("vs_copied", "Copied")); }); // RoomNumberPresenter._Awake_b__3_1: SE_Tap, copia, CreateFavoriteTipsDialog(vs_copied)
            // Edit Team: el mismo BattleBFTeamEditDialog que el panel VS (solo guarda al pulsar Save dentro del dialogo).
            Wire(hud, "TeamButton", () =>
            {
                if (!isHost && myStatus == 2) { RecoveredToast.ShowFavoriteTips(frontend, RecoveredLocalization.Text("vs_cannot_editing", "Cannot edit while ready")); return; } // PersonalEditorButtons.StartEditor: invitado en Ready -> FavoriteTipsDialog vs_cannot_editing
                if (roomTeam == null) { roomTeam = gameObject.AddComponent<RecoveredBattleTeamDialog>(); roomTeam.Initialize(frontend); roomTeam.OrderOffset = 40; }
                Debug.Log("[BBPC.Room] Edit Team (BattleBFTeamEditDialog)"); roomTeam.Open(); if (roomTeam.IsOpen) OnEditTeamOpened();
            });
            // Entry Effect: EntryEffectShopDialog (mismo dialogo que el panel VS).
            Wire(hud, "EntryEffectButton", () => { Debug.Log("[BBPC.Room] Entry Effect (EntryEffectShopDialog)"); RecoveredEntryEffectDialog.Open(frontend); });
        }

        // ---- emoji recibido (IN 3020): RoleQueue.ShowEmoji -> RoleDecorContainer.ShowEmoji -> ShowEmoticonComponent (bajo HostRoleQueue / GuestRoleQueue del prefab, con BgImage + EmojiTransform + SpriteLoadingIndicator).
        // ShowLoadedEmoji: emoShowTime = 2.0 s (0x40000000), autoHide -> Update resta deltaTime y al llegar a 0 desactiva emojiObj; loadingObject se oculta. El original instancia el prefab animado del bundle asset.android (no portado: aqui se muestra la cover real del emoticono).
        private const float EmojiShowTime = 2f; private readonly Dictionary<string, Coroutine> emojiHide = new Dictionary<string, Coroutine>();
        // El eco real del servidor (log 10-dic) trae payload.room y NO payload.emoticon: el emoticono se busca en cualquier parte del JSON ("emoticon":{...}).
        private static RecoveredRoomWsEmoticon FindEmoticon(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int i = json.IndexOf("\"emoticon\"", StringComparison.Ordinal); if (i < 0) return null; int a = json.IndexOf('{', i); if (a < 0) return null;
            int depth = 0; bool str = false;
            for (int k = a; k < json.Length; k++)
            {
                char c = json[k];
                if (str) { if (c == (char)92) k++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true; else if (c == '{') depth++; else if (c == '}' && --depth == 0) { try { return SongCatalog.Read<RecoveredRoomWsEmoticon>(json.Substring(a, k - a + 1)); } catch (Exception) { return null; } }
            }
            return null;
        }
        private void ShowRoomEmoji(RecoveredRoomWsMsg w, string raw)
        {
            var em = w.payload != null ? w.payload.emoticon : null; if (em == null) em = FindEmoticon(raw); if (em == null || scene == null) { Debug.LogWarning("[BBPC.Room] 3020 sin emoticon legible"); return; }
            string id = !string.IsNullOrEmpty(w.player_id) ? w.player_id : w.auid;
            string queue = SamePlayer(lastP1 != null ? lastP1.user : null, id) || SamePlayer(lastP1 != null ? lastP1.user : null, w.auid) ? "HostRoleQueue" : (SamePlayer(lastP2 != null ? lastP2.user : null, id) || SamePlayer(lastP2 != null ? lastP2.user : null, w.auid) ? "GuestRoleQueue" : null);
            if (queue == null) { Debug.LogWarning("[BBPC.Room] 3020 de un jugador desconocido: " + id); return; }
            GameObject comp = null;
            foreach (var go in scene.Objects.Values) if (go != null && go.name == "ShowEmoticonComponent" && go.transform.parent != null && go.transform.parent.name == queue) { comp = go; break; }
            if (comp == null) { Debug.LogWarning("[BBPC.Room] ShowEmoticonComponent ausente bajo " + queue); return; }
            var et = comp.transform.Find("BgImage/EmojiTransform"); var li = comp.transform.Find("BgImage/SpriteLoadingIndicator");
            if (et == null) return;
            if (li != null) li.gameObject.SetActive(true); // LoadEmojiObj: loadingObject activo hasta ShowLoadedEmoji
            for (int i = et.childCount - 1; i >= 0; i--) Destroy(et.GetChild(i).gameObject); // ShowLoadedEmoji: Destroy(emo) anterior
            comp.SetActive(true); // el prefab real del sticker (bundle android_sticker_*, tamano/escala propios + sonido) se instancia al terminar la descarga/conversion
            if (em.asset != null && em.asset.android != null) StartCoroutine(ShowStickerAsset(et, em.asset.android, comp, queue)); else Debug.LogWarning("[BBPC.Room] 3020 sin asset.android: " + em.eid);
            { var bg = comp.transform.Find("BgImage"); var rr = comp.transform as RectTransform; var cs = new Vector3[4]; if (rr != null) rr.GetWorldCorners(cs); Debug.Log("[BBPC.Room] EmojiDiag activeH=" + comp.activeInHierarchy + " parent=" + comp.transform.parent.name + " parentActiveH=" + comp.transform.parent.gameObject.activeInHierarchy + " corners0=" + cs[0] + " corners2=" + cs[2] + " bgImg=" + (bg != null && bg.TryGetComponent<UnityEngine.UI.Image>(out var bi) ? bi.enabled + "/" + bi.color + "/" + (bi.sprite != null) : "-")); }
            Debug.Log("[BBPC.Room] 3020 emoji " + em.eid + " sobre " + queue + " (" + EmojiShowTime + " s)");
        }
        // ShowLoadedEmoji: emoShowTime (2 s) empieza al mostrar el prefab ya cargado.
        private IEnumerator ShowStickerAsset(Transform et, RemoteSongFile asset, GameObject comp, string queue)
        {
            RecoveredStickerAsset.Sticker st = null; yield return RecoveredStickerAsset.Prepare(asset, r => st = r);
            if (st == null || et == null || comp == null) yield break;
            RecoveredStickerAsset.Show(et, st);
            Coroutine old; if (emojiHide.TryGetValue(queue, out old) && old != null) StopCoroutine(old);
            emojiHide[queue] = StartCoroutine(HideEmojiAfter(comp, queue));
        }
        private IEnumerator HideEmojiAfter(GameObject comp, string queue)
        {
            float t = EmojiShowTime; while (t > 0f) { t -= Time.deltaTime; yield return null; }
            if (comp != null) comp.SetActive(false); emojiHide.Remove(queue);
        }
        // EmoticonComponent.RefreshDrawer/CloseDrawer: DOScale 0.15 s (ease por defecto de DOTween = OutQuad); abierto (T,T,1), cerrado (T,0,1), T = targetScaleNew.
        private Vector3 emojiOpenScale = new Vector3(1.66f, 1.66f, 1f); private readonly Dictionary<RectTransform, Coroutine> emojiTween = new Dictionary<RectTransform, Coroutine>();
        private void TweenEmoji(RectTransform rt, bool open)
        {
            if (rt == null) return; Coroutine c; if (emojiTween.TryGetValue(rt, out c) && c != null) StopCoroutine(c);
            emojiTween[rt] = StartCoroutine(TweenScale(rt, open ? emojiOpenScale : new Vector3(emojiOpenScale.x, 0f, 1f), 0.15f));
        }
        private IEnumerator TweenScale(RectTransform rt, Vector3 to, float dur)
        {
            var from = rt.localScale; float t = 0f;
            while (t < dur && rt != null) { t += Time.unscaledDeltaTime; float u = Mathf.Clamp01(t / dur); u = 1f - (1f - u) * (1f - u); rt.localScale = Vector3.LerpUnclamped(from, to, u); yield return null; }
            if (rt != null) { rt.localScale = to; emojiTween.Remove(rt); }
        }
        // Hook de pruebas (Development Build): simula un IN 3020 del jugador propio con un emoticono real del log (sticker_amy_love). Driver: paso "roomemoji".
        public void DebugSimulateEmoji()
        {
            if (!Debug.isDebugBuild || !inRoom) return;
            string me = frontend.Services.Identity.Auid;
            OnWs("{\"type\":3020,\"auid\":\"" + me + "\",\"payload\":{\"emoticon\":{\"eid\":\"sticker_amy_love\",\"cover\":{\"uri\":\"mtools/beatmusic/image/sticker_amy_love.png\",\"urls\":[\"http://cdn.makeawesomeapps.com/mtools/beatmusic/image/sticker_amy_love.png\"]},\"asset\":{\"android\":{\"url\":\"http://cdn.makeawesomeapps.com/mtools/beatmusic/animation/android_sticker_amy_love_1016\",\"md5\":\"291710a84a8235781f7dcb3c0cddc74a\"}},\"state\":0}}}");
        }

        // Solo pruebas (Development Build): envia de verdad un 3020 (primer emoticono de emoticon/list) a la sala propia para ver el eco real del servidor. Driver: "roomsend".
        public void DebugSendEmoji() { if (Debug.isDebugBuild && inRoom) StartCoroutine(DebugSendEmojiRun()); }
        private IEnumerator DebugSendEmojiRun()
        {
            if (emojiItems == null) { string body = null; yield return frontend.Services.FetchObserved(RecoveredReadContracts.EmoticonList, v => body = v); if (body == null) yield break; emojiItems = RecoveredFriendsDialog.ParseEmojis(body); }
            if (emojiItems.Count > 0) SendEmoji(emojiItems[0]);
        }

        // Disco de Current Songs: CDImage gira con el clip CDAnimation (anim.json del ChooseSongsDialog, mismo controller del level12).
        private void ApplyRoomUi()
        {
            var cd = hud.Find("CDImage"); if (cd == null) return;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = ChoosePack }); var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(ChoosePack));
            if (pack == null || anim == null || anim.animators == null) { Debug.LogWarning("[BBPC.Room] CDAnimation ausente"); return; }
            foreach (var a in anim.animators) if (a.name == "CDImage" && a.controller == "CDAnimation") { RecoveredUiClipPlayer.Attach(cd, anim, a, pack); Debug.Log("[BBPC.Room] CDImage animado"); return; }
            Debug.LogWarning("[BBPC.Room] animator CDAnimation no encontrado");
        }

        private static bool SamePlayer(RecoveredServerUser u, string id) { return u != null && id != null && (u.player_id == id || u.auid == id); }
        private string PlayerKey(RecoveredServerUser u) { return u == null ? null : (!string.IsNullOrEmpty(u.player_id) ? u.player_id : u.auid); }

        private void BindFriendButtons(RecoveredRoomWsPlayer p1, RecoveredRoomWsPlayer p2)
        {
            lastP1 = p1; lastP2 = p2;
            if (friendIds == null && !friendsLoading) StartCoroutine(LoadFriendIds());
            PaintFriend("HostComponent", p1); PaintFriend("GuestComponent", p2);
        }

        private IEnumerator LoadFriendIds()
        {
            friendsLoading = true; RecoveredFriendListData data = null;
            yield return frontend.Services.FetchFriendList("", d => data = d);
            friendsLoading = false; if (data == null) yield break;
            friendIds = new HashSet<string>(); if (data.friends != null) foreach (var f in data.friends) if (f != null && f.user != null) { if (!string.IsNullOrEmpty(f.user.player_id)) friendIds.Add(f.user.player_id); if (!string.IsNullOrEmpty(f.user.auid)) friendIds.Add(f.user.auid); }
            Debug.Log("[BBPC.Room] friend/list ids=" + friendIds.Count);
            if (hud != null) { PaintFriend("HostComponent", lastP1); PaintFriend("GuestComponent", lastP2); }
        }

        // FriendOrEmojiComponent.RefreshRelation: Friend -> boton desactivado + sprite 0 (haoyou); sin relacion -> sprite 1 (jiahaoyou), clic -> sprite 2 (yishenqing) y boton desactivado.
        private void PaintFriend(string slot, RecoveredRoomWsPlayer p)
        {
            if (hud == null || p == null || p.user == null) return;
            foreach (var go in hud.Objects.Values)
            {
                if (go == null || go.name != slot || go.transform.parent == null || go.transform.parent.name != "BattleState") continue;
                var fb = go.transform.Find("NameBoxComponent/FriendOrEmoji/FriendButton"); if (fb == null || !fb.TryGetComponent<Button>(out var btn) || !fb.TryGetComponent<Image>(out var img)) continue;
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RoomPack }); string key = PlayerKey(p.user);
                bool friend = friendIds != null && ((!string.IsNullOrEmpty(p.user.player_id) && friendIds.Contains(p.user.player_id)) || (!string.IsNullOrEmpty(p.user.auid) && friendIds.Contains(p.user.auid)));
                bool clicked = key != null && appliedIds.Contains(key);
                string sn = friend ? "haoyou" : clicked ? "yishenqing" : "jiahaoyou"; var sp = RecoveredUiPacks.Find(pack, sn); if (sp != null) img.sprite = sp;
                btn.enabled = !friend && !clicked; btn.transition = Selectable.Transition.None;
                btn.onClick.RemoveAllListeners(); var pl = p; btn.onClick.AddListener(() => StartCoroutine(ApplyFriend(pl)));
            }
        }

        // AddFriend (clic): Tracker click_add_friend + FriendManager.RequestFriendApply (POST friend/apply, refer 7 = sala) + toast apply_friend_popup. Solo por clic del usuario.
        private IEnumerator ApplyFriend(RecoveredRoomWsPlayer p)
        {
            string id = p.user.player_id; if (string.IsNullOrEmpty(id) || !inRoom) { Debug.LogWarning("[BBPC.Room] friend/apply: sin player_id del jugador"); yield break; }
            var extra = new RecoveredFriendExtra { app_location = 5, game_location = 1, room_id = roomId, battle_id = battleId };
            string body = RecoveredReadContracts.FriendApplyBody(RecoveredReadContracts.NewClientId(), id, 7, extra); string resp = null;
            Debug.Log("[BBPC.Room] POST friend/apply body=" + body);
            yield return frontend.Services.PostFriendAction(RecoveredReadContracts.FriendApply, body, r => resp = r);
            if (resp == null) yield break;
            appliedIds.Add(id); if (hud != null) { PaintFriend("HostComponent", lastP1); PaintFriend("GuestComponent", lastP2); }
            RecoveredToast.ShowFriendInvitation(frontend, p.user, p.guild != null ? p.guild.guild_name : null, p.rank_info, RecoveredLocalization.Text("apply_friend_popup", "You sent _$$_ a friend request")); // ToastMessageManager.ShowFriendInvitationInfo
        }
    }
}
