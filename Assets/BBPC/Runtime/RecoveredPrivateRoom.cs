using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Sala privada del panel VS (VSNormalPanel.<Start>b__14_2 -> DialogTool.CreateChooseRoomDialog; Tracker battle_mode/home/click_private_room).
    // Fuentes (Ghidra): ChooseRoomDialog (createRoomButton -> OnlineGameHelper.CreateOnlineGame(GameStartInfo.Versus.Room) = POST room/create; joinRoomButton -> JoinRoomDialog),
    // JoinRoomDialog (input en MAYUSCULAS, largo = AppConfigManager.RoomIDLength, si no coincide "vs_room_number_invalid"; OnlineGameHelper.JoinPrivateRoom = POST room/join),
    // OnlineGameHelper.DealJoinGameError (err_code 6 vs_room_not_exist, 42 vs_room_has_left, 43 vs_room_full, 44 vs_room_is_playing, otro vs_join_room_fail, red vs_network_error),
    // RoomNumberPresenter (CodeText = id de sala, CopyButton = GUIUtility.systemCopyBuffer, ReturnButton = confirmacion vs_ask_dismiss_room/vs_ask_exit_room y salir),
    // OnlineVSGameManager._TryPost{Create,Join,Exit}GameRoomRequest (bodies). Escena OnlineVSPrepare = level12 de data.unity3d (packs: tools\uipack\level_to_pack.py).
    // Packs: d1e55fba... = lightdialog15 (ChooseRoomDialog, JoinRoomDialog; UiPackWorker); 9a312c6f... = level12 "Main Canvas" + "UI Canvas".
    // No portado: roles 3D/animados en RoleDisplay (RoleComponent), decor animado del bundle (RoomDecorPresenter usa el BgImage authored), emoji, invitar, Custom Room (1102/1103),
    // Edit Team / Entry Effect, cambio de cancion, y empezar partida (UDP): el boton Battle solo registra.
    public sealed class RecoveredPrivateRoom : MonoBehaviour
    {
        public const string ChoosePack = "d1e55fbac22230707a71cb97c6f71451", RoomPack = "9a312c6fd41b529e6d40bc4cdb949bda", ErrorPack = RecoveredErrorDialog.PackMd5;
        private const int RoomIdLength = 6; // AppConfigManager.RoomIDLength (ids observados: 6 caracteres)

        [Serializable] private sealed class Envelope { public int status = 0, err_code = 0; public string message = ""; public RoomData data = null; }
        [Serializable] private sealed class RoomData { public RoomInfo room = null; public SocketInfo socket_info = null; }
        [Serializable] private sealed class RoomInfo { public string id = ""; public int battle_id = 0, stage_type = 0, rank = 0; public string utoken = ""; }
        [Serializable] private sealed class SocketInfo { public string ws_url = ""; public string udp_host = ""; public int udp_port = 0; }
        [Serializable] private sealed class WsEnvelope { public int type = 0; public WsPayload payload = null; }
        [Serializable] private sealed class WsPayload { public WsRoom room = null; }
        [Serializable] private sealed class WsRoom { public WsPlayer[] players = null; }
        [Serializable] private sealed class WsPlayer { public int location = 0, status = 0, duty = 0; public WsUser user = null; }
        [Serializable] private sealed class WsUser { public string auid = "", screen_name = "", player_id = ""; }

        private RecoveredFrontend frontend; private RecoveredUiTree choose, join, scene, hud, confirm; private IDisposable wheel;
        private bool busy, inRoom; private string roomId = ""; private int battleId, roomRank; private RecoveredRoomSocket sock; private InputField codeField;

        public static RecoveredPrivateRoom Current { get; private set; }
        public bool InRoom { get { return inRoom; } }
        private Action onEntered;
        private void Awake() { Current = this; }
        // Invite de amigo (BuddyListCellEventHandler inviteGameButton -> CreateFriendGameRoomDialog = room/create): crea la sala, entra y luego llama onEntered (envio del 950 con el token de la sala).
        public void CreateThen(Action entered) { if (busy || inRoom) { if (inRoom && entered != null) entered(); return; } onEntered = entered; StartCoroutine(Create()); }
        // 951 aceptada: unirse a la sala por su token (room/join).
        public void JoinByToken(string token) { if (!busy && !inRoom) StartCoroutine(Join(token)); }
        public bool IsOpen { get { return choose != null || join != null || scene != null || busy; } }
        public void Initialize(RecoveredFrontend host) { frontend = host; }
        private Transform Parent { get { return frontend.Navigation.Pages[MainPage.Versus].Root.transform; } }

        // ---- ChooseRoomDialog ----
        public void Open()
        {
            if (IsOpen) return;
            Debug.Log("[BBPC.Room] Tracker battle_mode/home/click_private_room");
            choose = BuildDialog(ChoosePack, "ChooseRoomDialog", "Canvas", 50);
            if (choose == null) return;
            Wire(choose, "CloseButton", () => Kill(ref choose));
            Wire(choose, "CreateRoomButton", () => { Debug.Log("[BBPC.Room] Tracker battle_mode/home/click_create_private_room"); StartCoroutine(Create()); });
            Wire(choose, "JoinRoomButton", () => { Debug.Log("[BBPC.Room] Tracker battle_mode/home/click_enter_private_room"); Kill(ref choose); OpenJoin(); });
        }

        private void OpenJoin()
        {
            join = BuildDialog(ChoosePack, "JoinRoomDialog", "Canvas", 50);
            if (join == null) return;
            var inputGo = join.Find("CodeInputField");
            if (inputGo != null)
            {
                var ph = inputGo.transform.Find("Placeholder"); var tx = inputGo.transform.Find("Text");
                codeField = inputGo.GetComponent<InputField>() ?? inputGo.AddComponent<InputField>();
                codeField.targetGraphic = inputGo.GetComponent<Graphic>(); codeField.lineType = InputField.LineType.SingleLine; codeField.characterLimit = RoomIdLength;
                if (tx != null) codeField.textComponent = tx.GetComponent<Text>();
                if (ph != null) codeField.placeholder = ph.GetComponent<Graphic>();
                codeField.onValueChanged.AddListener(v => { var u = v.ToUpperInvariant(); if (u != v) codeField.text = u; }); // JoinRoomDialog.<Awake>b__4_2: ToUpper
            }
            Wire(join, "CleanButton", () => { if (codeField != null) codeField.text = ""; });
            Wire(join, "CloseButton", () => Kill(ref join));
            Wire(join, "JoinRoomButton", () => { if (codeField != null) StartCoroutine(Join(codeField.text)); });
        }

        // ---- red ----
        private IEnumerator Create()
        {
            if (busy) yield break; busy = true; Spin(true);
            var s = frontend.Services; string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + (s.Season != null ? s.Season.season_id : 0) + "}";
            string resp = null; yield return s.PostRoomAction(RecoveredReadContracts.RoomCreate, body, v => resp = v);
            Spin(false); busy = false;
            if (!Accept(resp, true)) yield break;
            Kill(ref choose);
            if (onEntered != null) { var a = onEntered; onEntered = null; a(); }
        }

        private IEnumerator Join(string code)
        {
            if (busy) yield break;
            code = (code ?? "").ToUpperInvariant();
            if (code.Length != RoomIdLength) { ShowError("vs_room_number_invalid", "Invalid room number"); yield break; }
            busy = true; Spin(true);
            var s = frontend.Services; string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + (s.Season != null ? s.Season.season_id : 0) + ",\"room_id\":\"" + code + "\"}";
            string resp = null; yield return s.PostRoomAction(RecoveredReadContracts.RoomJoin, body, v => resp = v);
            Spin(false); busy = false;
            if (!Accept(resp, false)) yield break;
            Debug.Log("[BBPC.Room] Tracker battle_mode/home/enter_private_room_success");
            Kill(ref join);
        }

        // Interpreta la respuesta de create/join. false = error ya mostrado (DealJoinGameError).
        private bool Accept(string resp, bool host)
        {
            Envelope e = null; if (resp != null) { try { e = JsonUtility.FromJson<Envelope>(resp); } catch (Exception ex) { Debug.LogWarning("[BBPC.Room] respuesta ilegible: " + ex.Message); } }
            if (e == null) { ShowError("vs_network_error", "Network error"); return false; }
            if (e.err_code != 0 || e.status != 1 || e.data == null || e.data.room == null || string.IsNullOrEmpty(e.data.room.id))
            {
                string key; string fb;
                switch (e.err_code)
                {
                    case 6: key = "vs_room_not_exist"; fb = "Room does not exist"; break;
                    case 42: key = "vs_room_has_left"; fb = "The room has been dissolved"; break;
                    case 43: key = "vs_room_full"; fb = "The room is full"; break;
                    case 44: key = "vs_room_is_playing"; fb = "The room is playing"; break;
                    default: key = "vs_join_room_fail"; fb = "Failed to join the room"; break;
                }
                Debug.Log("[BBPC.Room] error err_code=" + e.err_code + " status=" + e.status + " -> " + key);
                ShowError(key, fb); return false;
            }
            roomId = e.data.room.id; RecoveredWebSocket.LocationToken = roomId; RecoveredWebSocket.AppLocationValue = 5; RecoveredWebSocket.GameLocationValue = 1; /* CreateClientStatusDict: token de sala; app/game_location observados en sala (LOG_NET:1148) */ battleId = e.data.room.battle_id; roomRank = e.data.room.rank; inRoom = true;
            Debug.Log("[BBPC.Room] sala " + roomId + " battle_id=" + battleId + " rank=" + roomRank + " udp=" + (e.data.socket_info != null ? e.data.socket_info.udp_host + ":" + e.data.socket_info.udp_port : "?") + " host=" + host);
            try { OpenRoom(host, e.data.socket_info); }
            catch (Exception ex) { Debug.LogWarning("[BBPC.Room] pantalla de sala fallo: " + ex); StartCoroutine(Leave()); }
            return true;
        }

        // ---- pantalla de sala (OnlineVSPrepare) ----
        private void OpenRoom(bool host, SocketInfo si)
        {
            scene = BuildDialog(RoomPack, "Main Canvas", "Main Canvas", 45);
            hud = BuildDialog(RoomPack, "UI Canvas", "UI Canvas", 46);
            if (scene == null || hud == null) throw new InvalidOperationException("pack de sala ausente: " + RecoveredUiPacks.LastError);
            SetText(hud, "CodeText", roomId);
            Wire(hud, "ReturnButton", AskLeave);
            Wire(hud, "CopyButton", () => { GUIUtility.systemCopyBuffer = roomId; Debug.Log("[BBPC.Room] copiado " + roomId + " (" + RecoveredLocalization.Text("vs_copied", "Copied") + ")"); });
            Wire(hud, "BattleButton", () => Debug.Log("[BBPC.Room] Battle: empezar partida en sala (UDP) no portado todavia"));
            Wire(hud, "InviteButton", () => Debug.Log("[BBPC.Room] Invite: invitar amigos a la sala (WS 950) lo porta el obrero de amigos; sin accion"));
            Wire(hud, "CustomButton", () => Debug.Log("[BBPC.Room] Custom Room (1102/1103 decoracion) no portado"));
            Wire(hud, "ChangeSongButton", () => Debug.Log("[BBPC.Room] Change song no portado"));
            Wire(hud, "TeamButton", () => Debug.Log("[BBPC.Room] Edit Team (sala) no portado"));
            Wire(hud, "EditEmojiButton", () => Debug.Log("[BBPC.Room] Edit emoji (sala) no portado"));
            Wire(hud, "EntryEffectButton", () => Debug.Log("[BBPC.Room] Entry effect (sala) no portado"));
            // El anfitrion ve BattleButton (Battle!); ReadyButton es del invitado. WaitText ("Wait for xxx") y los popups de emoji los activa el original por estado: sin evidencia, ocultos.
            Show(hud, "ReadyButton", !host); Show(hud, "BattleButton", host); Show(hud, "InviteButton", host); Show(hud, "WaitText", false);
            Show(hud, "ChangeSongButton", host); // SongSelectionPresenter.OnHostChange: changeSongButton activo solo para el anfitrion
            foreach (var n in new[] { "PopupWindow", "DialogImage", "FriendButton" }) HideAll(hud, n);
            foreach (var n in new[] { "LoadingIndicator", "SpriteLoadingIndicator" }) { HideAll(scene, n); HideAll(hud, n); } // roles 3D no portados: sin spinner eterno
            ApplySongRank(roomRank);
            ShowSlots(host, null);
            if (si != null && !string.IsNullOrEmpty(si.ws_url))
            {
                sock = RecoveredRoomSocket.Open(frontend.Services, si.ws_url, roomId, battleId);
                if (sock != null) sock.Received += OnWs;
            }
        }

        // SongSelectionPresenter.OnRankChange: texto GetSongRankI18NText + sprite GetRankSpriteByRank ("RankIcon/9" = RankIcon_9 del port).
        private void ApplySongRank(int rank)
        {
            string key = null; string sprite = null;
            switch (rank) { case 100: key = "rank_bronze"; break; case 200: key = "rank_silver"; break; case 300: key = "rank_gold"; break; case 400: key = "rank_Platinum"; break; }
            string text = key != null ? RecoveredLocalization.Text(key, key) : "";
            if (rank == 600 || rank == 700 || rank == 800) text = RecoveredLocalization.Text("choose_songs_aboverank", "_$$_ and above").Replace("_$$_", RecoveredLocalization.Text("rank_Master", "Master"));
            if (rank == 700) sprite = "RankIcon_8"; else if (rank == 800) sprite = "RankIcon_9"; else if (rank == 600) sprite = "RankIcon_7";
            SetText(hud, "RankText", text);
            var ri = hud.Find("RankImage");
            if (ri != null && ri.TryGetComponent<Image>(out var img))
            {
                var sp = sprite != null ? Resources.Load<Sprite>("Recovered606/Sprites/" + sprite) : null;
                if (sp != null) img.sprite = sp; else if (rank < 600) ri.SetActive(false); // sprites RankIcon/Ranks/* no extraidos
            }
        }

        private void ShowSlots(bool host, WsPlayer[] players)
        {
            string selfAuid = frontend.Services.Identity.Auid;
            WsPlayer p1 = null, p2 = null;
            if (players != null) foreach (var p in players) { if (p == null || p.user == null || string.IsNullOrEmpty(p.user.auid)) continue; if (p.location == 1 || (p1 == null && p.location != 2)) p1 = p; else p2 = p; }
            FillSlot("HostComponent", p1, selfAuid); FillSlot("GuestComponent", p2, selfAuid);
        }

        private void FillSlot(string slot, WsPlayer p, string selfAuid)
        {
            foreach (var go in hud.Objects.Values)
            {
                if (go == null || go.name != slot || go.transform.parent == null || go.transform.parent.name != "BattleState") continue;
                var name = go.transform.Find("NameBoxComponent/NameParent/NameText"); var box = go.transform.Find("NameBoxComponent");
                if (box != null) box.gameObject.SetActive(p != null);
                if (name != null && name.TryGetComponent<Text>(out var t)) t.text = p != null ? p.user.screen_name : "";
                var st = go.transform.Find("StateText"); if (st != null && st.TryGetComponent<Text>(out var s)) s.text = "";
                var fe = go.transform.Find("NameBoxComponent/FriendOrEmoji"); if (fe != null) fe.gameObject.SetActive(p != null);
                var you = scene.Objects.Values; // RoleComponent.isYou (YouImage)
                foreach (var o in you) if (o != null && o.name == "YouImage" && o.transform.parent != null && o.transform.parent.name == slot) o.SetActive(p != null && p.user.auid == selfAuid);
            }
        }

        private void OnWs(string json)
        {
            WsEnvelope w = null; try { w = JsonUtility.FromJson<WsEnvelope>(json); } catch { }
            if (w == null) return;
            if (w.type == 1010 && w.payload != null && w.payload.room != null) { Debug.Log("[BBPC.Room] 1010 PlayerJoin players=" + (w.payload.room.players != null ? w.payload.room.players.Length : 0)); ShowSlots(true, w.payload.room.players); }
            else if (w.type == 1070) { Debug.Log("[BBPC.Room] 1070 RoomDismiss"); StartCoroutine(Leave(false)); }
        }

        // ---- salir ----
        private void AskLeave()
        {
            if (confirm != null) return;
            confirm = BuildDialog(ErrorPack, "BaseDialog", "BaseDialog", 70);
            if (confirm == null) { StartCoroutine(Leave()); return; }
            SetText(confirm, "TitleText", RecoveredLocalization.Text("tips", "Tips"));
            SetText(confirm, "MessageText", RecoveredLocalization.Text("vs_ask_dismiss_room", "Dismiss the room?")); // anfitrion; invitado: vs_ask_exit_room
            SetText(confirm, "DoneText", RecoveredLocalization.Text("ok", "OK")); SetText(confirm, "CancelText", RecoveredLocalization.Text("cancel", "Cancel"));
            Wire(confirm, "CancelButton", () => Kill(ref confirm));
            Wire(confirm, "DoneButton", () => { Kill(ref confirm); StartCoroutine(Leave()); });
        }

        private IEnumerator Leave(bool post = true)
        {
            if (!inRoom) yield break; inRoom = false;
            if (sock != null) { sock.Received -= OnWs; sock.Close(); sock = null; }
            if (post)
            {
                Spin(true);
                string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"room_id\":\"" + roomId + "\",\"is_invite\":false}";
                string resp = null; yield return frontend.Services.PostRoomAction(RecoveredReadContracts.RoomQuit, body, v => resp = v);
                Spin(false);
            }
            Kill(ref scene); Kill(ref hud); roomId = ""; RecoveredWebSocket.LocationToken = ""; RecoveredWebSocket.AppLocationValue = -1; /* LOG_NET:1236: fuera de sala app_location -1 */
        }

        private void OnDestroy() { if (Current == this) Current = null; if (wheel != null) wheel.Dispose(); if (sock != null) sock.Close(); }

        // ---- utilidades de UI ----
        private RecoveredUiTree BuildDialog(string md5, string sceneName, string canvasName, int order)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = md5 });
                if (pack == null) { Debug.LogWarning("[BBPC.Room] " + RecoveredUiPacks.LastError); return null; }
                var sc = Array.Find(pack.scenes, s => s.name == sceneName);
                if (sc == null) { Debug.LogWarning("[BBPC.Room] escena " + sceneName + " ausente"); return null; }
                var tree = RecoveredUiBuilder.Build(pack, sc, Parent, frontend.PortraitCamera);
                tree.Root.transform.SetAsLastSibling();
                var cgo = tree.Find(canvasName);
                if (cgo != null)
                {
                    cgo.transform.SetParent(tree.Root.transform, false);
                    if (cgo.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = order; }
                    var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
                }
                if (sceneName == "ChooseRoomDialog" || sceneName == "JoinRoomDialog") { var authored = tree.Find(sceneName); if (authored != null && authored != tree.Root) authored.SetActive(false); }
                if (sceneName == "BaseDialog") { var cancel = tree.Find("CancelButton"); if (cancel != null) cancel.SetActive(true); var close = tree.Find("CloseButton"); if (close != null) close.SetActive(false); }
                return tree;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Room] BuildDialog " + sceneName + ": " + e); return null; }
        }

        private static void Wire(RecoveredUiTree t, string name, Action a)
        {
            var go = t != null ? t.Find(name) : null;
            if (go != null && go.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => a()); }
            else Debug.LogWarning("[BBPC.Room] boton ausente: " + name);
        }
        private static void SetText(RecoveredUiTree t, string name, string value)
        { var go = t != null ? t.Find(name) : null; if (go != null && go.TryGetComponent<Text>(out var tx)) { tx.supportRichText = false; tx.text = value; } }
        private static void Show(RecoveredUiTree t, string name, bool on) { var go = t != null ? t.Find(name) : null; if (go != null) go.SetActive(on); }
        private static void HideAll(RecoveredUiTree t, string name) { foreach (var go in t.Objects.Values) if (go != null && go.name == name) go.SetActive(false); }
        private void Kill(ref RecoveredUiTree t) { if (t != null && t.Root != null) { t.Root.SetActive(false); Destroy(t.Root); } t = null; }
        private void Spin(bool on)
        {
            if (on && wheel == null) { try { wheel = RecoveredClaimLoading.Begin(Parent, frontend.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.Room] rueda: " + e.Message); } }
            else if (!on && wheel != null) { wheel.Dispose(); wheel = null; }
        }
        private void ShowError(string key, string fallback) { RecoveredErrorDialog.Show(frontend, Parent, key, fallback); }
    }
}
