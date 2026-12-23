using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    public sealed class VsLike { public int delay; public string from, to; }
    public sealed class VsReportData { public int? gain_diamond, relics; public float[] multiple_factors; public RecoveredTaskReward[] extra_rewards; public VsLike[] likes; public int fever_hit; }
    public sealed class VsReportReply { public int status; public VsReportData data; }

    // Lo que la pantalla de resultado 1v1 necesita de la partida para enviar algo. send == null: repeticion o simulacion (no hay WS de partida; el original tampoco envia: EmoticonManager 0x277127C exige WS).
    public sealed class VsSocialContext
    {
        public string selfAuid, roomToken; public int appLocation = 4, battleId = -1; public bool dryRun, realOnline; public Action<int, string> send; public VsLike[] likes;
    }

    // Parte social de VersusPlayRoomEnd (level9): FavoritesButton, LikeButton del rival, FriendOrEmojiComponent (emoji propio / boton de amigo del rival), avisos de "me gusta" y emoticonos sobre los roles.
    //  - VSPlayRoomEndPresenter: FavoritesButton.Init(matchInfo, inner=true, location=3); NameBoxComponent.RefreshFriendOrEmoji(isSelf, user, relation, "end_page"); DealDummyLikes con los likes del reporte.
    //  - EmojiEndRoomPresenters.Start b__0 0x2D8310C: SE_Like_Tap, SendLike(target, [propio, rival si la partida es online real]) = WS de app 958, sprite "yidianzan" y boton apagado. El aviso sale con el eco 959.
    //  - FriendOrEmojiComponent.Awake b__9_0 0x2D88DD4: SE_Tap, POST friend/apply {refer segun AppLocation (tabla 0x11A6190: 4->1, 5->2), immediate:true}, boton apagado, sprite "yishenqing" y aviso "apply_friend_popup" sin esperar la respuesta.
    public sealed class RecoveredVsSocial : MonoBehaviour
    {
        public static RecoveredVsSocial Current; // con el resultado en pantalla los 959 se muestran (LikeNotificationManager.BlockLike)
        private RecoveredFrontend fe; private VsSocialContext cx; private VsSideResult own, rival; private RecoveredBattleEmoji emoji; private readonly Dictionary<string, GameObject> bubbles = new Dictionary<string, GameObject>();

        private const string FriendPack = "0a2378bc443c3786e119719266020a93";
        private static Sprite Sprite9(string n) { var p = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredVsResult.Pack }); return p != null ? RecoveredUiPacks.Find(p, n) : null; } // lightSprite/darkSprite de FavoritesButton (sharedassets9:31/27)
        private static Sprite Spr(string n) { var p = RecoveredUiPacks.Load(new RemoteSongFile { md5 = FriendPack }); var s = p != null ? RecoveredUiPacks.Find(p, n) : null; if (s == null) Debug.LogWarning("[BBPC.VsSocial] sprite ausente: " + n); return s; }
        private static string Q(string v) { return v == null ? "null" : "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        private bool CanSend { get { return cx != null && !cx.dryRun && RecoveredNetPolicy.SendVerified("BBPC_SOCIAL_REAL"); } }

        public static RecoveredVsSocial Attach(RecoveredFrontend fe, Transform root, SongMetadata song, VsSideResult own, VsSideResult rival, VsSocialContext cx)
        {
            var s = root.gameObject.AddComponent<RecoveredVsSocial>(); s.fe = fe; s.cx = cx ?? new VsSocialContext { dryRun = true }; s.own = own; s.rival = rival; Current = s;
            try { s.Favorite(root.Find("Content/SongInfo/FavoritesButton"), song); } catch (Exception e) { Debug.LogWarning("[BBPC.VsSocial] favorito: " + e.Message); }
            try { s.Plates(root); } catch (Exception e) { Debug.LogWarning("[BBPC.VsSocial] placas: " + e.Message); }
            if (s.cx.likes != null) foreach (var l in s.cx.likes) if (l != null) s.StartCoroutine(s.LikeAfter(l));
            return s;
        }
        private void OnDestroy() { if (Current == this) Current = null; }

        // ---- FavoritesButton: ChangeUI 0x2D858A8 (estrella llena/vacia), clic 0x2D85D1C (SE_Tap, boton apagado hasta la respuesta), ShowFinishDialog 0x2D85AD0 (favorites_added / favorites_removed / vs_network_error en FavoriteTipsDialog).
        private void Favorite(Transform t, SongMetadata song)
        {
            if (t == null) return; if (song == null || string.IsNullOrEmpty(song.sid)) { t.gameObject.SetActive(false); return; }
            t.gameObject.SetActive(true); var img = t.Find("FavoriteImageImage") != null ? t.Find("FavoriteImageImage").GetComponent<Image>() : null; var b = t.GetComponent<Button>(); bool on = fe.FullCatalog != null && fe.FullCatalog.IsFavorite(song);
            Action paint = () => { if (img != null) { var sp = Sprite9(on ? "shoucangl" : "shoucangw"); if (sp != null) img.sprite = sp; } };
            paint(); if (b == null) return; b.interactable = true; b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() =>
            {
                if (!b.enabled) return; b.enabled = false; RecoveredSoundManager.PlayOneShot("SE_Tap"); bool add = !on;
                Action<bool> done = ok => { if (ok) on = add; if (this == null) return; paint(); b.enabled = true; RecoveredToast.ShowFavoriteTips(fe, ok ? (add ? RecoveredLocalization.Text("favorites_added", "Added to favorites") : RecoveredLocalization.Text("favorites_removed", "Removed from favorites")) : RecoveredLocalization.Text("vs_network_error", "Network error")); };
                if (!CanSend) { Debug.Log("[BBPC.VsSocial] POST favorite/" + (add ? "add" : "delete") + " sid=" + song.sid + " (dry-run, no enviado)"); done(true); return; }
                fe.StartCoroutine(fe.Services.SetFavorite(song.sid, add, done));
            });
        }

        // ---- placas ----
        private static Transform ActivePlate(Transform side)
        {
            foreach (var n in new[] { "RightTextBgImage/NameBoxComponentR", "LeftTextBgImage/NameBoxComponentL" }) { var t = side != null ? side.Find("RoleRankInfo/" + n) : null; if (t != null && t.gameObject.activeInHierarchy) return t; }
            return null;
        }
        private void Plates(Transform root)
        {
            var c = root.Find("Content/Reversible/Content"); if (c == null) return; Transform po = c.Find("PlayerResult"), pr = c.Find("RivalResult");
            string rid = Auid(rival) ?? "rival"; Bubble(po, cx.selfAuid ?? "self"); Bubble(pr, rid);
            var op = ActivePlate(po); var of = op != null ? op.Find("FriendOrEmoji") : null;
            if (of != null)
            {
                of.gameObject.SetActive(true); Show(of.Find("FriendButton"), false); Show(of.Find("EmoticonComponent"), true);
                // SetEmojiMirror no interviene aqui: EmoticonComponent.RefreshData(modo 1, "end_page", tipo 1).
                emoji = RecoveredBattleEmoji.Attach(fe, of, null, cx.selfAuid ?? "self", cx.appLocation, "BBPC.VsSocial"); emoji.BubbleOf = a => { GameObject g; return bubbles.TryGetValue(a, out g) ? g : null; }; emoji.OnSend = SendEmoticon;
            }
            else Debug.LogWarning("[BBPC.VsSocial] placa propia sin FriendOrEmoji");
            var rp = ActivePlate(pr); var rf = rp != null ? rp.Find("FriendOrEmoji") : null; var ru = rival.player != null ? rival.player.user : null;
            if (rf != null && ru != null) { rf.gameObject.SetActive(true); Show(rf.Find("EmoticonComponent"), false); Friend(rf.Find("FriendButton")); } else if (rf != null) rf.gameObject.SetActive(false);
            Like(pr != null ? pr.Find("RoleRankInfo/LeftTextBgImage/LikeButton") : null);
            Debug.Log("[BBPC.VsSocial] placas: propia=" + (op != null ? op.name : "-") + " rival=" + (rp != null ? rp.name : "-") + " relacion=" + (rival.player != null ? rival.player.relation : 0) + " likes=" + (cx.likes != null ? cx.likes.Length : 0) + " envio=" + CanSend);
        }
        private static void Show(Transform t, bool on) { if (t != null) t.gameObject.SetActive(on); }
        private static string Auid(VsSideResult s) { return s != null && s.player != null && s.player.user != null ? s.player.user.auid : null; }
        private static string Pid(VsSideResult s) { return s != null && s.player != null ? s.player.RealPlayerId : null; }

        // RoleQueue.ShowEmoji: ShowEmoticonComponent del propio prefab, uno por lado.
        private void Bubble(Transform side, string auid) { var b = side != null ? side.Find("RoleRankInfo/RoleQueue/ShowEmoticonComponent") : null; if (b == null) return; b.gameObject.SetActive(false); bubbles[auid] = b.gameObject; }

        private void SendEmoticon(string eid, string raw)
        {
            string body = "{\"emoticon\":" + raw + ",\"battle_id\":" + cx.battleId + ",\"play_mode\":" + cx.appLocation + ",\"location\":4}"; // GameLocation.PlayRoomResult
            if (cx.send == null || !CanSend) { Debug.Log("[BBPC.VsSocial] WS 3020 " + eid + (cx.send == null ? " no enviado: la partida no tiene WS" : " (dry-run, no enviado)")); return; }
            Debug.Log("[BBPC.VsSocial] WS 3020 " + eid + " location=4"); cx.send(3020, body);
        }
        // IN 3020 con el resultado en pantalla (BossFight/VS EmojiEndRoomPresenters: el silencio de la partida se mantiene).
        public void Receive(string auid, string raw) { if (emoji != null && raw != null) emoji.Receive(auid, raw); }

        // ---- amigo ----
        private void Friend(Transform t)
        {
            if (t == null) return; t.gameObject.SetActive(true); var img = t.GetComponent<Image>(); var b = t.GetComponent<Button>(); int rel = rival.player.relation;
            var sp = Spr(rel == 1 ? "haoyou" : "jiahaoyou"); if (img != null && sp != null) img.sprite = sp; if (b == null) return; b.interactable = true; b.transition = Selectable.Transition.None; b.enabled = rel != 1; b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() =>
            {
                RecoveredSoundManager.PlayOneShot("SE_Tap"); string pid = Pid(rival); if (string.IsNullOrEmpty(pid)) { Debug.LogWarning("[BBPC.VsSocial] friend/apply: rival sin player_id"); return; }
                string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"player_id\":" + Q(pid) + ",\"refer\":" + (cx.appLocation == 5 ? 2 : 1) + ",\"extra\":{\"app_location\":" + cx.appLocation + ",\"game_location\":4,\"room_id\":" + Q(cx.roomToken) + ",\"battle_id\":" + cx.battleId + "},\"immediate\":true}";
                if (CanSend) { Debug.Log("[BBPC.VsSocial] POST friend/apply refer=" + (cx.appLocation == 5 ? 2 : 1)); fe.StartCoroutine(fe.Services.PostFriendAction(RecoveredReadContracts.FriendApply, body, r => Debug.Log("[BBPC.VsSocial] friend/apply " + (r != null ? "ok" : "sin respuesta")))); }
                else Debug.Log("[BBPC.VsSocial] POST friend/apply (dry-run, no enviado) len=" + body.Length);
                b.enabled = false; var s2 = Spr("yishenqing"); if (img != null && s2 != null) img.sprite = s2; var u = rival.player.user; var rk = rival.player.rank_info;
                RecoveredToast.ShowFriendInvitation(fe, u, u.guild != null ? u.guild.guild_name : null, rk != null ? new RecoveredFriendRank { rank = rk.rank, min_star = rk.min_star, level = rk.level, star = rk.star, bonus_point = rk.bonus_point, rank_num = rk.rank_num } : null, RecoveredLocalization.Text("apply_friend_popup", "You sent _$$_ a friend request"));
            });
        }

        // ---- me gusta ----
        private void Like(Transform t)
        {
            if (t == null) return; t.gameObject.SetActive(true); var img = t.GetComponent<Image>(); var b = t.GetComponent<Button>(); if (b == null) return; b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() =>
            {
                RecoveredSoundManager.PlayOneShot("SE_Like_Tap"); string target = Pid(rival), self = SelfPid();
                if (!string.IsNullOrEmpty(target))
                {
                    var sb = new StringBuilder("{\"target_id\":").Append(Q(target)).Append(",\"token\":").Append(Q(cx.roomToken)).Append(",\"sub_ids\":[").Append(Q(self ?? "")); if (cx.realOnline) sb.Append(',').Append(Q(target)); sb.Append("]}");
                    var ws = RecoveredWebSocket.Instance;
                    if (CanSend && ws != null) ws.SendLike(sb.ToString()); else Debug.Log("[BBPC.VsSocial] WS 958 me gusta (dry-run, no enviado) sub_ids=" + (cx.realOnline ? 2 : 1));
                }
                var s2 = Spr("yidianzan"); if (img != null && s2 != null) img.sprite = s2; b.enabled = false;
            });
        }
        private string SelfPid() { var u = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null; return u != null && !string.IsNullOrEmpty(u.player_id) ? u.player_id : (own.player != null && own.player.user != null ? own.player.user.player_id : null); }

        // VSPlayRoomEndPresenter.DealDummyLike d__47 0x2767EFC: espera delay ms -> LikeNotificationManager.ShowLikeDialogIfReady(from, to).
        private IEnumerator LikeAfter(VsLike l)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(0, l.delay) / 1000f);
            string sp = SelfPid(), rp = Pid(rival); RecoveredBattlePlayer a = l.from == rp ? rival.player : l.from == sp ? own.player : null, b = l.to == rp ? rival.player : l.to == sp ? own.player : null;
            if (a == null || b == null) { Debug.Log("[BBPC.VsSocial] me gusta entre jugadores desconocidos: se ignora (ShowLikeDialog exige ambos perfiles)"); yield break; }
            if (a != own.player) RecoveredSoundManager.PlayOneShot("SE_Like_Tap");
            RecoveredToast.ShowLiked(fe, a.user, a.rank_info, b.user, b.rank_info, own.player != null && own.player.user != null ? own.player.user.auid : null);
        }

        // ---- VSResultComponent.UpdateScores 0x27671E4 / ShowByNumber 0x2769CF0: con victoria o derrota ajustada se ven puntos (1 decimal, redondeo al par) y lo no obtenido, en vez de porcentajes.
        // GetUserOneComboHitScore(5/4/3/2) = one * 1 / 0,75 / 0,5 / -1; el fallo es lo que falta para cuadrar la puntuacion, entre one*(-miss) y 0.
        public static string[] ByNumber(VsSideResult s)
        {
            int hits = s.perfect + s.great + s.good + s.miss; if (s.totalCombo <= 0 || s.fullScore <= 0 || s.totalCombo < hits) return null;
            float one = (float)s.fullScore / s.totalCombo; Func<float, float> r1 = v => (float)Math.Round(v * 10f, MidpointRounding.ToEven) / 10f; Func<float, string> f = v => v.ToString(CultureInfo.InvariantCulture);
            string not = f(r1(one * (s.totalCombo - hits))); if (hits == 0) return new[] { "0", "0", "0", "0", not };
            float p = r1(one * s.perfect), g = r1(one * 0.75f * s.great), b = r1(one * 0.5f * s.good), m = r1(s.score - p - g - b); m = Mathf.Clamp(m, r1(-one * s.miss), 0f); if (m == 0f) m = 0f;
            return new[] { f(p), f(g), f(b), f(m), not };
        }
    }
}
