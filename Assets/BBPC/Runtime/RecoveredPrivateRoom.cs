using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Mensajes WS de la sala (SongCatalog.Read: DataContractJson, ignora campos desconocidos). Evidencia: LOG_NET_v2.txt:355 (1010), :525 (1100); explor-ws.md "Frida v2" seccion 4.
    public sealed class RecoveredRoomWsMsg { public int type; public string auid, player_id; public RecoveredRoomWsPayload payload; }
    public sealed class RecoveredRoomWsAsset { public RemoteSongFile android; }
    public sealed class RecoveredRoomWsEmoticon { public string eid; public SongImage cover; public RecoveredRoomWsAsset asset; }
    public sealed class RecoveredRoomWsPayload { public RecoveredRoomWsRoom room; public RecoveredRoomWsEmoticon emoticon; }
    public sealed class RecoveredRoomWsRoom { public string id; public int battle_id, stage_type, rank; public RecoveredRoomWsPlayer[] players; public RecoveredRoomWsDecor[] decors; }
    public sealed class RecoveredRoomWsDecor { public string did, title; public int type, depth; public RemoteSongFile animation; }
    public sealed class RecoveredRoomWsPlayer { public int location, status, duty; public RecoveredServerUser user; public RecoveredFriendGuild guild; public RecoveredFriendRank rank_info; }

    // Sala privada del panel VS (VSNormalPanel.<Start>b__14_2 -> DialogTool.CreateChooseRoomDialog; Tracker battle_mode/home/click_private_room).
    // Fuentes (Ghidra): ChooseRoomDialog (createRoomButton -> OnlineGameHelper.CreateOnlineGame(GameStartInfo.Versus.Room) = POST room/create; joinRoomButton -> JoinRoomDialog),
    // JoinRoomDialog (input en MAYUSCULAS, largo = AppConfigManager.RoomIDLength, si no coincide "vs_room_number_invalid"; OnlineGameHelper.JoinPrivateRoom = POST room/join),
    // OnlineGameHelper.DealJoinGameError (err_code 6 vs_room_not_exist, 42 vs_room_has_left, 43 vs_room_full, 44 vs_room_is_playing, otro vs_join_room_fail, red vs_network_error),
    // RoomNumberPresenter (CodeText = id de sala, CopyButton = GUIUtility.systemCopyBuffer, ReturnButton = confirmacion vs_ask_dismiss_room/vs_ask_exit_room y salir),
    // OnlineVSGameManager._TryPost{Create,Join,Exit}GameRoomRequest (bodies). Escena OnlineVSPrepare = level12 de data.unity3d (packs: tools\uipack\level_to_pack.py).
    // Packs: d1e55fba... = lightdialog15 (ChooseRoomDialog, JoinRoomDialog; UiPackWorker); 9a312c6f... = level12 "Main Canvas" + "UI Canvas".
    // No portado: roles 3D/animados en RoleDisplay (RoleComponent), decor animado del bundle (RoomDecorPresenter usa el BgImage authored), emoji, invitar, Custom Room (1102/1103),
    // Edit Team / Entry Effect, cambio de cancion, y empezar partida (UDP): el boton Battle solo registra.
    public sealed partial class RecoveredPrivateRoom : MonoBehaviour
    {
        public const string ChoosePack = "d1e55fbac22230707a71cb97c6f71451", RoomPack = "9a312c6fd41b529e6d40bc4cdb949bda", ErrorPack = RecoveredErrorDialog.PackMd5;
        // Main Canvas original = sortingOrder 0, UI Canvas = 99 y los actores (SortingGroup 3..5) quedan entre ambos: se conserva la separacion (escena 40, actores 43..45, HUD 46).
        private const int SceneOrder = 40, HudOrder = 46;
        private const int RoomIdLength = 6; // AppConfigManager.RoomIDLength (ids observados: 6 caracteres)

        [Serializable] private sealed class Envelope { public int status = 0, err_code = 0; public string message = ""; public RoomData data = null; }
        [Serializable] private sealed class RoomData { public RoomInfo room = null; public SocketInfo socket_info = null; }
        [Serializable] private sealed class RoomInfo { public string id = ""; public int battle_id = 0, stage_type = 0, rank = 0; public string utoken = ""; }
        [Serializable] private sealed class SocketInfo { public string ws_url = ""; public string udp_host = ""; public int udp_port = 0; }

        private RecoveredFrontend frontend; private RecoveredUiTree choose, join, scene, hud, confirm; private IDisposable wheel;
        private RecoveredRoomBattle battle; public bool InBattle { get { return battle != null && battle.Active; } }
        // Prueba de conexion UDP (driver `udpprobe`): abre RecoveredRoomUdp contra el servidor de la sala 8 s, manda una pulsacion cruda y cierra; solo logs [BBPC.RoomUdp].
        private string probeHost = ""; private int probePort;
        public void DebugUdpProbe() { if (sock == null || string.IsNullOrEmpty(probeHost) || string.IsNullOrEmpty(sock.PlayerId)) { Debug.Log("[BBPC.RoomUdp] probe: sin sala/player_id"); return; } StartCoroutine(UdpProbe()); }
        private IEnumerator UdpProbe()
        {
            var u = RecoveredRoomUdp.Open(() => frontend.Services.CurrentServerTimestamp ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), probeHost, probePort, roomId + "_" + battleId, sock.PlayerId, 1000, 100);
            yield return new WaitForSecondsRealtime(1.5f); u.AddAction(new RoomUdpHitAction { Key = 1, TsHitOffset = 1234, Score = 10, Combo = 1 });
            yield return new WaitForSecondsRealtime(6f); Debug.Log("[BBPC.RoomUdp] probe fin ping=" + u.Ping + "ms"); u.Close();
        }
        private void EnsureBattle() { if (battle != null || sock == null) return; battle = RecoveredRoomBattle.Create(frontend, sock, roomId, battleId); battle.Finished += () => { var fb = battle; bool fail = fb != null && fb.FailExit; battle = null; if (!inRoom) { if (fail) fb.CleanupNow(); return; } if (fail) RecoveredArenaTransition.Play(frontend, Parent, () => { fb.CleanupNow(); if (inRoom) StartCoroutine(Leave(true)); }); else StartCoroutine(Leave(true)); }; battle.ReturnedToRoom += OnNextBattle; } // Finished = partida abortada / 1180 no llego: sale de la sala
        // IN 1180 propio tras la partida (OnlineVSPlayerResultManager.GoToNextBattle): la sala sigue con battle_id+1 y utoken nuevo; se vuelve a mostrar la sala y su estado (players de la room).
        private void OnNextBattle(string json)
        {
            battle = null; if (!inRoom) return; RecoveredRoomWsMsg w = null; try { w = SongCatalog.Read<RecoveredRoomWsMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.Room] 1180 ilegible: " + e.Message); }
            var room = w != null && w.payload != null ? w.payload.room : null; if (room != null && room.battle_id > 0) battleId = room.battle_id;
            RecoveredWebSocket.SetLocation(5, 1, roomId); SetBattleVisible(true);
            if (room != null) { if (room.decors != null) { roomDecors = room.decors; OnRoomDecors(); } if (room.rank != 0) { roomRank = room.rank; ApplySongRank(roomRank); } if (room.players != null && hud != null) ShowSlots(isHost, room.players); }
            Debug.Log("[BBPC.Room] de vuelta en la sala " + roomId + " battle_id=" + battleId);
        }
        // battle.room.decors del OUT 1130: {"<depth>":"<did>"} (OnlineVSRoomModel.GetRoomDecors; LOG_NET_v2:18339 {"3":"bg_bonedoggle"}).
        public string RoomDecorsJson() { var sb = new System.Text.StringBuilder("{"); bool first = true; if (roomDecors != null) foreach (var d in roomDecors) { if (d == null || string.IsNullOrEmpty(d.did)) continue; if (!first) sb.Append(','); first = false; sb.Append('"').Append(d.depth).Append("\":\"").Append(d.did).Append('"'); } return sb.Append('}').ToString(); }
        public void SetBattleVisible(bool v) { if (scene != null) scene.Root.SetActive(v); if (hud != null) hud.Root.SetActive(v); }
        private bool busy, inRoom, isHost; private string roomId = ""; private int battleId, roomRank; private RecoveredUiTree songs; private int picked; private RecoveredCoverCache covers; private RecoveredRoomSocket sock; private InputField codeField;

        public static RecoveredPrivateRoom Current { get; private set; }
        public bool InRoom { get { return inRoom; } }
        public bool Engaged { get { return inRoom || busy; } }
        private Action onEntered;
        private void Awake() { Current = this; }
        // Invite de amigo (BuddyListCellEventHandler inviteGameButton -> CreateFriendGameRoomDialog = room/create): crea la sala, entra y luego llama onEntered (envio del 950 con el token de la sala).
        public string GuildId; // sala de clan (GameStartInfo.Versus.GuildRoom): room/create con guild_id
        public void CreateThen(Action entered) { if (busy || inRoom) { if (inRoom && entered != null) entered(); return; } onEntered = entered; StartCoroutine(Create()); }
        // 951 aceptada: unirse a la sala por su token (room/join).
        public void JoinByToken(string token) { if (!busy) { busy = true; StartCoroutine(JoinInvited(token)); } }
        // FriendGameInviteDialog.OnApply: OnlineGameHelper.TryExitCurrentRoom antes de JoinOnlineGame (si ya hay sala, se sale primero).
        private IEnumerator JoinInvited(string token) { EnsureVsPage(); if (inRoom) yield return Leave(true); busy = false; yield return Join(token); } // busy=true sincrono en JoinByToken evita dos Join; se libera justo antes de Join (que lo retoma sin yield)
        public bool IsOpen { get { return choose != null || join != null || scene != null || busy; } }
        public void Initialize(RecoveredFrontend host) { frontend = host; }
        // La sala/dialogos cuelgan de la pagina VS: si esta inactiva (invitacion aceptada desde MainRoom/otra pestana) los StartCoroutine de ArenaTransition fallan ("arena transition is inactive") y nada se ve.
        private void EnsureVsPage() { var pr = frontend.Navigation.Pages[MainPage.Versus].Root; if (!pr.activeInHierarchy) { RecoveredSeasonPanel.QuietOpen = true; try { frontend.Navigation.Select(MainPage.Versus); } finally { RecoveredSeasonPanel.QuietOpen = false; } } }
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
            if (busy) yield break; busy = true; EnsureVsPage(); Spin(true);
            var s = frontend.Services; string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"season_id\":" + (s.Season != null ? s.Season.season_id : 0) + (string.IsNullOrEmpty(GuildId) ? "" : ",\"guild_id\":" + RecoveredRenameDialog.Quote(GuildId)) + "}"; GuildId = null; // OnlineVSGameManager.TryPostCreateGameRoomRequest: guild_id solo en salas de clan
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
            busy = true; EnsureVsPage(); Spin(true);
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
            roomId = e.data.room.id; RecoveredWebSocket.SetLocation(5, 1, roomId); /* AppLocation.VSPrivateRoom + GameLocation.Prepare con token de sala (log real 930: 5/1/token) */ battleId = e.data.room.battle_id; roomRank = e.data.room.rank; inRoom = true;
            Debug.Log("[BBPC.Room] sala " + roomId + " battle_id=" + battleId + " rank=" + roomRank + " udp=" + (e.data.socket_info != null ? e.data.socket_info.udp_host + ":" + e.data.socket_info.udp_port : "?") + " host=" + host);
            var sinfo = e.data.socket_info; // CreateArenaTransitionDialog: la sala se abre cuando la mascara FIGHT llega a escala 0
            RecoveredArenaTransition.Play(frontend, Parent, () => { try { OpenRoom(host, sinfo); } catch (Exception ex) { Debug.LogWarning("[BBPC.Room] pantalla de sala fallo: " + ex); StartCoroutine(Leave()); } });
            return true;
        }

        // ---- pantalla de sala (OnlineVSPrepare) ----
        private void OpenRoom(bool host, SocketInfo si)
        {
            isHost = host; covers = frontend.GetComponent<RecoveredCoverCache>() ?? frontend.gameObject.AddComponent<RecoveredCoverCache>();
            scene = BuildDialog(RoomPack, "Main Canvas", "Main Canvas", SceneOrder);
            hud = BuildDialog(RoomPack, "UI Canvas", "UI Canvas", HudOrder);
            if (scene == null || hud == null) throw new InvalidOperationException("pack de sala ausente: " + RecoveredUiPacks.LastError);
            foreach (var o in hud.Objects.Values) if (o != null && o.name == "FriendOrEmoji" && o.TryGetComponent<Canvas>(out var fc) && fc.overrideSorting) fc.sortingOrder = HudOrder + 2; // 101 original = UI Canvas 99 + 2
            SetText(hud, "CodeText", roomId);
            Wire(hud, "ReturnButton", AskLeave);
            WireRoomButtons(); // Copy / Edit Team / Entry Effect (RecoveredPrivateRoomUi.cs)
            Wire(hud, "BattleButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); EnsureBattle(); if (battle != null && battle.State == RecoveredRoomBattle.Stage.Idle) { battle.HostStart(); BeginWait(1040); } }); // OnlinePrepareManager: 1040 RoomHostStart (RecoveredRoomBattle.cs)
            Wire(hud, "ReadyButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (sock != null) { BeginWait(1020); Debug.Log("[BBPC.Room] OUT 1036 status 2 (Ready) udp_info=" + sock.UdpInfoJson); sock.Send(1036, "{\"battle_id\":" + battleId + ",\"status\":2" + (string.IsNullOrEmpty(sock.UdpInfoJson) ? "" : ",\"udp_info\":" + sock.UdpInfoJson) + "}"); } }); // invitado: LOG_NET_v2:603
            Wire(hud, "CancelButton", () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Debug.Log("[BBPC.Room] guest_click_cancel_ready"); BeginWait(1030); SendPlayerState(1); }); // BattleStatePresenter.<Awake>b__13_3: SendPlayerStateChange(1)
            Wire(hud, "InviteButton", () => { var fdi = FindObjectOfType<RecoveredFriendsDialog>(); if (fdi != null) fdi.OpenGameInvitation(); else Debug.LogWarning("[BBPC.Room] Invite: sin RecoveredFriendsDialog"); }); // GameInvitationDialog (RecoveredFriendsInvite.cs)
            Wire(hud, "CustomButton", OpenDecor);
            Wire(hud, "ChangeSongButton", OpenSongPicker); // SongSelectionPresenter.<Awake>b__5_0: Tracker host_click_change_songs + CreateChooseSongsDialog
            Wire(hud, "EditEmojiButton", OpenEmojiEditor); // EditEmoticonDialog/EmoticonShopDialog (RecoveredPrivateRoomEmoji.cs)
            // El anfitrion ve BattleButton (Battle!); ReadyButton es del invitado. WaitText ("Wait for xxx") y los popups de emoji los activa el original por estado: sin evidencia, ocultos.
            Show(hud, "ReadyButton", !host); Show(hud, "BattleButton", host); Show(hud, "WaitText", false);
            Show(hud, "ChangeSongButton", host); // SongSelectionPresenter.OnHostChange: changeSongButton activo solo para el anfitrion
            foreach (var n in new[] { "PopupWindow", "DialogImage" }) HideAll(hud, n); // se reactivan solo bajo el EmoticonComponent propio (BindSelfEmoji)
            HideAll(scene, "ShowEmoticonComponent"); // burbuja de emoji (RoleQueue.ShowEmoji): solo aparece al recibir un emoji; hasta entonces oculta
            foreach (var n in new[] { "LoadingIndicator", "SpriteLoadingIndicator" }) { HideAll(scene, n); HideAll(hud, n); } // spinner de rol: se oculta, los roles se cargan en RefreshRoles
            ApplySongRank(roomRank); ApplyRoomUi();
            ShowSlots(host, null);
            if (si != null && !string.IsNullOrEmpty(si.ws_url))
            {
                probeHost = si.udp_host; probePort = si.udp_port;
                sock = RecoveredRoomSocket.Open(frontend.Services, si.ws_url, roomId, battleId, si.udp_host, si.udp_port);
                if (sock != null) { sock.Received += OnWs; StartCoroutine(WatchSocket(sock)); }
            }
        }

        // SongSelectionPresenter.OnRankChange: texto GetSongRankI18NText + sprite GetRankSpriteByRank ("RankIcon/9" = RankIcon_9 del port).
        private void ApplySongRank(int rank)
        {
            string key = null; string sprite = null;
            switch (rank) { case 100: key = "rank_bronze"; break; case 200: key = "rank_silver"; break; case 300: key = "rank_gold"; break; case 400: key = "rank_Platinum"; break; case 500: key = "rank_Diamond"; break; case 550: key = "rank_Crown"; break; }
            string text = key != null ? RecoveredLocalization.Text(key, key) : "";
            if (rank == 600 || rank == 700 || rank == 800) text = RecoveredLocalization.Text("choose_songs_aboverank", "_$$_ and above").Replace("_$$_", RecoveredLocalization.Text("rank_Master", "Master"));
            // SongSelectionPresenter.OnRankChange (0x...OnRankChange; OnlinePreparePresenter igual): if (rank >= 700) rank = 600 antes de GetRankSpriteByRank -> 700/800 usan el sprite Master (bug 21).
            { int spr = rank >= 700 ? 600 : rank; int ri0 = Array.IndexOf(PickRanks, spr); if (ri0 >= 0) sprite = "RankMic_" + PickNames[ri0]; } // RankIconHelper.GetRankSpriteByRank: RankIcon/Ranks/<Nombre> (recursos originales extraidos)
            SetText(hud, "RankText", text); var rtx = hud.Find("RankText"); if (rtx != null && rtx.TryGetComponent<Text>(out var rtc)) rtc.color = RankColor(rank >= 700 ? 600 : rank); // GetTextColorByRank
            var ri = hud.Find("RankImage");
            if (ri != null && ri.TryGetComponent<Image>(out var img))
            {
                var sp = sprite != null ? Resources.Load<Sprite>("Recovered606/Sprites/" + sprite) : null;
                if (sp != null) img.sprite = sp; else ri.SetActive(false);
            }
        }

        // ---- jugadores (1010 PlayerJoin / 1140 estado de sala): HostComponent = duty 1 (lider), GuestComponent = el otro ----
        private readonly List<GameObject>[] actors = { new List<GameObject>(), new List<GameObject>() }; private readonly int[] roleGen = new int[2]; private readonly string[] roleSig = { null, null };

        private void ShowSlots(bool host, RecoveredRoomWsPlayer[] players)
        {
            string selfAuid = frontend.Services.Identity.Auid;
            RecoveredRoomWsPlayer p1 = null, p2 = null;
            if (players != null) foreach (var p in players) { if (p == null || p.user == null || string.IsNullOrEmpty(p.user.auid)) continue; if (p.duty == 1 || (p1 == null && p.duty != 2)) p1 = p; else p2 = p; }
            FillSlot("HostComponent", p1, selfAuid); FillSlot("GuestComponent", p2, selfAuid);
            RefreshRoles(0, p1); RefreshRoles(1, p2);
            BindFriendButtons(p1, p2);
            // BattleStatePresenter.OnHostChange (Ghidra 0x2A4C398): v = estado del invitado (0 sin invitado, 1 no listo, 2 listo, 3 editando).
            // anfitrion: InviteButton activo si v==0; BattleButton.enabled = v==2 y sprite stateSprite[v!=2] (anniukaishi / anniuhui gris); WaitText activo si v!=2 con GetWaitText(v).
            int v = guestState = p2 == null ? 0 : p2.status;
            Show(hud, "InviteButton", isHost && v == 0);
            if (!isHost) ApplyGuestReady(v); // BattleStatePresenter.OnGuestStateChange (Ghidra): ReadyButton activo si v!=0; Image/Button apagados si v==2; CancelButton (hijo) activo si v==2; texto is_ready/ready
            var bb = hud.Find("BattleButton");
            if (bb != null)
            {
                if (bb.TryGetComponent<Button>(out var bbtn)) bbtn.enabled = v == 2;
                if (bb.TryGetComponent<Image>(out var bi)) { var sp = RecoveredUiPacks.Find(RecoveredUiPacks.Load(new RemoteSongFile { md5 = RoomPack }), v == 2 ? "anniukaishi" : "anniuhui"); if (sp != null) bi.sprite = sp; }
            }
            Show(hud, "WaitText", isHost && v != 2);
            string wait = v == 0 || p2 == null || p2.user == null ? RecoveredLocalization.Text("vs_online_wating_another_player", "Waiting another player") : RecoveredLocalization.Text("vs_online_waiting_ready", "Waiting for _$$_").Replace("_$$_", p2.user.screen_name ?? "");
            SetText(hud, "WaitText", wait);
        }

        private void FillSlot(string slot, RecoveredRoomWsPlayer p, string selfAuid)
        {
            bool hostSlot = slot == "HostComponent";
            foreach (var go in hud.Objects.Values)
            {
                if (go == null || go.name != slot || go.transform.parent == null || go.transform.parent.name != "BattleState") continue;
                var box = go.transform.Find("NameBoxComponent");
                if (box != null)
                {
                    box.gameObject.SetActive(p != null);
                    if (p != null)
                    {
                        string guild = p.user.guild != null && !string.IsNullOrEmpty(p.user.guild.guild_name) ? p.user.guild.guild_name : (p.guild != null ? p.guild.guild_name : null);
                        RecoveredNameBox.Bind(box, covers, p.user.name_box, p.user.screen_name, guild, false); // clan fuera del marco (foto original: banner N25 sobre el nameframe)
                    }
                }
                // RoleComponent.RefreshState: OnlinePrepareManager.GetStateText (0 awaits, 1 not_ready, 2 ready verde, 3 editing); el lider muestra "Team Leader" (bossfight_host).
                var st = go.transform.Find("StateText");
                if (st != null && st.TryGetComponent<Text>(out var s))
                {
                    // FightPlayerInfo.RefreshState (0x2C336F4): lider = bossfight_host (editing si 3), color intacto; invitado = GetStateText(estado) en verde (0.02,0.84,0.11) si Ready, si no negro.
                    int stt = p == null ? 0 : p.status;
                    if (hostSlot) s.text = stt == 3 ? RecoveredLocalization.Text("vs_player_editing", "Editing") : RecoveredLocalization.Text("bossfight_host", "Team Leader");
                    else { s.text = stt == 0 ? RecoveredLocalization.Text("vs_online_awaits", "Awaits") : stt == 2 ? RecoveredLocalization.Text("vs_online_ready", "Ready") : stt == 3 ? RecoveredLocalization.Text("vs_player_editing", "Editing") : RecoveredLocalization.Text("vs_online_not_ready", "Not Ready"); s.color = stt == 2 ? new Color(0.02f, 0.84f, 0.11f, 1f) : new Color(0f, 0f, 0f, 1f); }
                }
                // FriendOrEmojiComponent.RefreshMode (0x2D887F8): FriendButton solo si no es uno mismo; el propio muestra EmoticonComponent (RefreshData modo 1, selector PopupWindow, envio WS 3020).
                bool self = p != null && p.user != null && p.user.auid == selfAuid;
                var fe = go.transform.Find("NameBoxComponent/FriendOrEmoji"); if (fe != null) { fe.gameObject.SetActive(p != null); var fb = fe.Find("FriendButton"); if (fb != null) fb.gameObject.SetActive(!self); var em = fe.Find("EmoticonComponent"); if (em != null) { em.gameObject.SetActive(self); if (self) BindSelfEmoji(em); } }
                foreach (var o in scene.Objects.Values) if (o != null && o.name == "YouImage" && o.transform.parent != null && o.transform.parent.name == slot) o.SetActive(p != null && p.user.auid == selfAuid);
            }
        }

        // RoleComponent.RefreshIsYou (Ghidra 0x26BFEF8): isYou en (x del tag = 1er BoyAnimator, bounds.center.y + bounds.extents.y + 0.35, z) del primer SpriteRenderer activo del rol.
        // 0.35 son unidades de mundo de la camara original (ortho 5, lienzo 1792); el port usa ortho PortraitCamera (1 unidad = 1 de lienzo) -> escala ortho/5.
        private void PlaceYou(int idx)
        {
            if (actors[idx].Count == 0 || actors[idx][0] == null || scene == null) return;
            string slot = idx == 0 ? "HostComponent" : "GuestComponent"; var tag = actors[idx][0];
            // RoleQueue.AddAnimatorByObject (0x2AF8B60): si el nombre contiene "_ugoku" el BoyAnimator (= tag de GetTagObject 0x2AF8A38) va en GetChild(0), no en la raiz.
            if (tag.name.Contains("_ugoku") && tag.transform.childCount > 0) tag = tag.transform.GetChild(0).gameObject;
            var sr = tag.GetComponentInChildren<SpriteRenderer>(); if (sr == null) return;
            foreach (var o in scene.Objects.Values)
            {
                if (o == null || o.name != "YouImage" || o.transform.parent == null || o.transform.parent.name != slot || !o.activeSelf) continue;
                var b = sr.bounds; var tp = tag.transform.position; float k = frontend.PortraitCamera.orthographicSize / 5f;
                o.transform.position = new Vector3(tp.x, b.center.y + b.extents.y + 0.35f * k, tp.z);
                if (Debug.isDebugBuild) Debug.Log("[BBPC.Room] YouImage " + slot + " x=" + tp.x + " sprX=" + b.center.x + " tag=" + tag.name + " y=" + o.transform.position.y + " (top sprite=" + (b.center.y + b.extents.y) + ")");
            }
        }

        // ---- selector de emojis del jugador propio (EmoticonComponent newType: PopupWindow + EmojiScrollView; EmojiScrollView.HandleEmojiCellClick modo 1 -> EmoticonManager.SendEmoticon = WS 3020) ----
        private static List<RecoveredFriendsDialog.EmojiItem> emojiItems; private bool emojiLoading; private RectTransform emojiPopup; private readonly HashSet<int> emojiBound = new HashSet<int>(); private RecoveredUiData toastPack;
        private void BindSelfEmoji(Transform ec)
        {
            if (!emojiBound.Add(ec.GetInstanceID())) return;
            var old = ec.Find("DialogImage"); if (old != null) old.gameObject.SetActive(false); // emojiTransformOld: newType=true usa PopupWindow
            var pw = ec.Find("PopupWindow") as RectTransform; if (pw != null) { pw.gameObject.SetActive(true); emojiOpenScale = pw.localScale; pw.localScale = new Vector3(emojiOpenScale.x, 0f, 1f); } // RefreshDrawer(false): escala (targetScaleNew,0,1); targetScaleNew = escala authored del prefab (1.66)
            var bt = ec.Find("EmojiButton");
            if (bt != null && bt.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); ToggleEmoji(pw); }); } // EmoticonComponent <Start>b__14_0: SE_Tap + RefreshDrawer
        }
        private void ToggleEmoji(RectTransform popup)
        {
            if (popup == null) return;
            bool wasOpen = popup.localScale.y > 0.01f;
            if (emojiPopup != null) TweenEmoji(emojiPopup, false);
            emojiPopup = null;
            if (wasOpen) TweenEmoji(popup, false);
            if (!wasOpen) StartCoroutine(OpenEmoji(popup));
        }
        private IEnumerator OpenEmoji(RectTransform popup)
        {
            if (emojiItems == null)
            {
                if (emojiLoading) yield break;
                emojiLoading = true; string body = null;
                yield return frontend.Services.FetchObserved(RecoveredReadContracts.EmoticonList, v => body = v);
                emojiLoading = false;
                if (body == null) { Debug.LogWarning("[BBPC.Room] emoticon/list sin respuesta"); yield break; }
                emojiItems = RecoveredFriendsDialog.ParseEmojis(body); Debug.Log("[BBPC.Room] emoticon/list items=" + emojiItems.Count);
            }
            if (popup == null) yield break;
            Transform content = null; foreach (var t in popup.GetComponentsInChildren<Transform>(true)) if (t.name == "Content") { content = t; break; }
            if (content == null) { Debug.LogWarning("[BBPC.Room] PopupWindow sin Content"); yield break; }
            if (content.childCount == 0) yield return FillEmoji(popup, content);
            if (popup == null) yield break;
            TweenEmoji(popup, true); emojiPopup = popup; // RefreshDrawer(true): DOScale(targetScaleNew,targetScaleNew,1) 0.15 s
            Debug.Log("[BBPC.Room] selector de emojis abierto (celdas=" + content.childCount + ")");
        }
        private IEnumerator FillEmoji(RectTransform popup, Transform content)
        {
            if (toastPack == null) toastPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = "0a2378bc443c3786e119719266020a93" }); // toastmessage: EmoticonUseCell
            var sc = toastPack != null ? Array.Find(toastPack.scenes, x => x.name == "EmoticonUseCell") : null;
            if (sc == null) { Debug.LogWarning("[BBPC.Room] EmoticonUseCell ausente: " + RecoveredUiPacks.LastError); yield break; }
            if (content.TryGetComponent<HorizontalLayoutGroup>(out var hl)) { hl.childControlWidth = false; hl.childControlHeight = false; hl.childForceExpandWidth = false; }
            if (content.GetComponent<ContentSizeFitter>() == null) { var f = content.gameObject.AddComponent<ContentSizeFitter>(); f.horizontalFit = ContentSizeFitter.FitMode.PreferredSize; }
            var sr = popup.GetComponentInChildren<ScrollRect>(true);
            if (sr != null) { sr.horizontal = true; sr.vertical = false; sr.movementType = ScrollRect.MovementType.Clamped; if (sr.content == null) sr.content = content as RectTransform; }
            int n = 0;
            foreach (var it in emojiItems)
            {
                if (content == null) yield break;
                var ct = RecoveredUiBuilder.Build(toastPack, sc, content, frontend.PortraitCamera);
                var cell = ct.Find("EmoticonUseCell"); if (cell == null) { Destroy(ct.Root); continue; }
                cell.transform.SetParent(content, false); Destroy(ct.Root);
                var le = cell.GetComponent<LayoutElement>() ?? cell.AddComponent<LayoutElement>(); le.preferredWidth = 132; le.preferredHeight = 132;
                var bt = cell.transform.Find("Button");
                if (bt != null)
                {
                    if (bt.TryGetComponent<RawImage>(out var raw) && it.cover != null) { var cb = bt.GetComponent<RecoveredCoverBinding>() ?? bt.gameObject.AddComponent<RecoveredCoverBinding>(); cb.Bind(covers, it.cover, raw, null, true, true); }
                    var captured = it;
                    if (bt.TryGetComponent<Button>(out var btn)) { btn.interactable = true; btn.onClick.RemoveAllListeners(); btn.onClick.AddListener(() => SendEmoji(captured)); }
                }
                var tag = cell.transform.Find("TagImage"); if (tag != null) tag.gameObject.SetActive(it.state == 1);
                if (++n % 10 == 0) yield return null;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content as RectTransform);
        }
        // EmoticonManager.SendEmoticon (0x277127C): WSPayloadClientEmoticonEventModel {emoticon, battle_id, play_mode = AppLocation.VSPrivateRoom (5), location = GameLocation.Prepare (1)}, tipo 0xBCC = 3020 (log real LOG_NET_v2:515).
        // SOLO por clic del usuario en una celda.
        private void SendEmoji(RecoveredFriendsDialog.EmojiItem it)
        {
            if (emojiPopup != null) { TweenEmoji(emojiPopup, false); emojiPopup = null; }
            if (sock == null || !inRoom) { Debug.LogWarning("[BBPC.Room] emoji: sin WS de sala"); return; }
            if (!RecoveredNetPolicy.SendVerified("BBPC_SOCIAL_REAL")) { Debug.Log("[BBPC.Room] WS 3020 SendEmoticon " + it.eid + " (dry-run, no enviado)"); return; }
            Debug.Log("[BBPC.Room] WS 3020 SendEmoticon " + it.eid + " battle_id=" + battleId);
            sock.Send(3020, "{\"emoticon\":" + it.raw + ",\"battle_id\":" + battleId + ",\"play_mode\":5,\"location\":1}");
        }

        // RoleQueue (igual que RecoveredVsHome.LoadRoles): battle_bfs no nulos (max 3) -> Single/Couple/Triple; sin lista, el BF equipado; slot 0 vacio = BF por defecto.
        private void RefreshRoles(int idx, RecoveredRoomWsPlayer p)
        {
            string sig = null; var rids = new List<RecoveredServerRole>();
            if (p != null && p.user != null)
            {
                var u = p.user;
                if (u.battle_bfs != null) for (int bi = 0; bi < u.battle_bfs.Length && rids.Count < 3; bi++) { var r = u.battle_bfs[bi]; if (r != null && !string.IsNullOrEmpty(r.rid)) rids.Add(r); else if (bi == 0) rids.Add(null); }
                if (rids.Count == 0) rids.Add(u.bf != null && !string.IsNullOrEmpty(u.bf.rid) ? u.bf : null);
                var sb = new System.Text.StringBuilder(u.auid); foreach (var r in rids) sb.Append('|').Append(r != null ? r.rid + (r.animation != null ? r.animation.md5 : "") : "-");
                sig = sb.ToString();
            }
            if (sig == roleSig[idx]) return;
            roleSig[idx] = sig; roleGen[idx]++; Debug.Log("[BBPC.Room] RefreshRoles slot " + idx + " sig=" + sig);
            foreach (var a in actors[idx]) if (a != null) Destroy(a);
            actors[idx].Clear();
            string qn = idx == 0 ? "HostRoleQueue" : "GuestRoleQueue"; Transform q = null;
            foreach (var go in scene.Objects.Values) if (go != null && go.name == qn) { q = go.transform; break; }
            if (q == null) return;
            foreach (Transform t in q) if (t.name == "Single" || t.name == "Couple" || t.name == "Triple") t.gameObject.SetActive(false);
            if (p == null) return;
            StartCoroutine(LoadRoles(idx, q, rids, roleGen[idx]));
        }

        private IEnumerator LoadRoles(int idx, Transform queue, List<RecoveredServerRole> roles, int gen)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            int n = Math.Min(roles.Count, 3);
            string gname = n == 1 ? "Single" : n == 2 ? "Couple" : "Triple"; Transform group = null;
            foreach (Transform t in queue) if (t.name == "Single" || t.name == "Couple" || t.name == "Triple") { bool on = t.name == gname; t.gameObject.SetActive(on); if (on) group = t; }
            if (group == null) yield break;
            string[] names = n == 1 ? new[] { "SingleMiddle" } : n == 2 ? new[] { "CoupleLeft", "CoupleRight" } : new[] { "TripleMiddle", "TripleLeft", "TripleRight" };
            int[] orders = n == 1 ? new[] { 5 } : n == 2 ? new[] { 5, 4 } : new[] { 5, 4, 3 };
            var req = Resources.LoadAsync<GameObject>(RecoveredRoleAssets.PrefabResource(RecoveredSkinPreview.DefaultBfBundle, "BF_Default")); yield return req;
            for (int i = 0; i < n && gen == roleGen[idx]; i++)
            {
                var slot = group.Find(names[i]); if (slot == null) continue;
                slot.localScale = Vector3.one * 145f; // escala del slot original (igual que VsHome)
                var sg = slot.GetComponent<SortingGroup>() ?? slot.gameObject.AddComponent<SortingGroup>(); sg.sortingOrder = SceneOrder + orders[i];
                var role = roles[i]; GameObject actor = null;
                if (role != null && role.animation != null && !string.IsNullOrEmpty(role.animation.md5) && role.rid != "__DEFAULT_BF__")
                {
                    string err = null; yield return RecoveredDynamicRoles.PrepareRole(role.rid, role.animation.url, role.animation.md5, null, e => err = e, () => this == null || gen != roleGen[idx], "BF");
                    if (gen != roleGen[idx]) yield break;
                    if (err != null) { Debug.LogWarning("[BBPC.Room] rol " + role.rid + " no cargado: " + err); continue; }
                    actor = RecoveredDynamicRoles.InstantiateRole(role.animation.md5, "bf_play", slot);
                    if (actor == null) { Debug.LogWarning("[BBPC.Room] rol " + role.rid + " sin prefab bf_play"); continue; }
                    SetLayer(actor, slot.gameObject.layer); var rp = RecoveredRolePlayer.Attach(actor); RecoveredIdleReplay.Attach(actor, rp);
                }
                else
                {
                    var prefab = req.asset as GameObject; if (prefab == null) { Debug.LogWarning("[BBPC.Room] sin prefab BF_Default"); continue; }
                    actor = Instantiate(prefab, slot, false); SetLayer(actor, slot.gameObject.layer); actor.AddComponent<RecoveredVsHome.IdleKeeper>();
                }
                actors[idx].Add(actor);
                yield return null;
            }
            if (gen == roleGen[idx]) { yield return null; yield return null; PlaceYou(idx); }
            Debug.Log("[BBPC.Room] roles " + (idx == 0 ? "host" : "guest") + " " + gname + " ms=" + (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000 / System.Diagnostics.Stopwatch.Frequency);
        }
        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform t in go.transform) SetLayer(t.gameObject, layer); }

        // WS de sala caido sin que el cliente lo cierre (el servidor lo corta): ya no hay sala; el original vuelve fuera. Antes el port seguia "en la sala" sin socket (emoji 3020 y 1100 se descartaban en silencio).
        private IEnumerator WatchSocket(RecoveredRoomSocket s)
        {
            while (s != null && inRoom && sock == s) { if (s.ClosedByRemote) { Debug.Log("[BBPC.Room] WS de sala cerrado por el servidor: dialogo de partida interrumpida"); RecoveredOnlineAlert.ShowGameInterrupted(frontend, () => StartCoroutine(Leave(false))); yield break; } yield return new WaitForSecondsRealtime(0.5f); }
        }

        private void OnWs(string json)
        {
            RecoveredRoomWsMsg w = null; try { w = SongCatalog.Read<RecoveredRoomWsMsg>(json); } catch (Exception e) { Debug.LogWarning("[BBPC.Room] WS ilegible: " + e.Message); }
            if (w == null) return;
            if (w.type == 3020 && battle != null && battle.Active) { battle.OnWs(w.type, json); return; } // en partida/resultado la burbuja va sobre los roles de la partida
            if (w.type == 3020 && inRoom && hud != null) { ShowRoomEmoji(w, json); } // IN 3020: burbuja ShowEmoticonComponent sobre quien lo envia (RoleQueue.ShowEmoji, needAutoHide=false->true en sala)
            if (w.type == 1040 || w.type == 1041 || w.type == 1110 || w.type == 1042 || w.type == 1130 || w.type == 1131 || w.type == 1170 || w.type == 1180 || w.type == 1220 || w.type == 1221) { if (w.type == 1040) { EndWait(1040); EnsureBattle(); } if (battle != null) battle.OnWs(w.type, json); return; }
            if ((w.type == 1050 || w.type == 1060) && battle != null && battle.Active) battle.OnWs(w.type, json); // PlayerExit durante la carga VS: OnlineLoadingPresenter (vs_return_by_player_exit)
            if (w.type == 1070 && battle != null && (battle.State == RecoveredRoomBattle.Stage.Loading || battle.State == RecoveredRoomBattle.Stage.Ready)) { battle.OnWs(1070, json); return; } // durante la carga: OnlineLoadingPresenter lo trata como 1220
            if (w.type == 1036) { EndWait(1020); EndWait(1030); } else if (w.type == 1100) EndWait(1100);
            if (w.type == 1111) { OnCommonNotify(json); return; }
            if (w.type == 1070) { Debug.Log("[BBPC.Room] 1070 RoomDismiss"); ShowRoomDismissed(); return; }
            var room = w.payload != null ? w.payload.room : null;
            if (room == null || !inRoom || hud == null) return;
            if (room.decors != null) { roomDecors = room.decors; OnRoomDecors(); }
            if (w.type == 1010 || w.type == 1140 || w.type == 1100 || w.type == 1036 || w.type == 1050 || w.type == 1060 || w.type == 1090 || w.type == 1107) // 1050/1060 PlayerExit(_Timeout): payload.room trae los jugadores que quedan
            {
                if (room.rank != 0 && room.rank != roomRank) { Debug.Log("[BBPC.Room] " + w.type + " rank " + roomRank + " -> " + room.rank); roomRank = room.rank; ApplySongRank(roomRank); }
                if (room.players != null) { int cnt = 0; foreach (var pl in room.players) if (pl != null && pl.user != null) cnt++; if (w.type == 1010) Debug.Log("[BBPC.Room] 1010 PlayerJoin players=" + cnt + (room.decors != null && room.decors.Length > 0 ? " decor=" + room.decors[0].did : "")); ShowSlots(isHost, room.players); }
            }
        }

        // ---- ChooseSongsDialog (boton Cambio, solo anfitrion): lista Bronze..Master (RankHelper), SongsLevelBar por fila; al cerrar, si cambio -> OnlinePrepareSendManager.ChangeRank = WS 1100 {battle_id, rank, status:0} (log real LOG_NET_v2:523/531) ----
        private static readonly int[] PickRanks = { 100, 200, 300, 400, 500, 550, 600 };
        private static readonly string[] PickNames = { "Bronze", "Silver", "Gold", "Platinum", "Diamond", "Crown", "Master" };
        // RankIconHelper.GetTextColorByRank (0x272EDA8): RGB completos leidos del desensamblado (literales de libil2cpp), A=1.
        private static Color RankColor(int rank)
        {
            switch (rank) { case 100: return new Color(.48f, .25f, .2f); case 200: return new Color(.58f, .62f, .65f); case 300: return new Color(.71f, .49f, .09f); case 400: return new Color(.78f, .73f, .82f); case 500: return new Color(.13f, .78f, 1f); case 550: return new Color(.9f, 0f, .7f); case 600: case 700: case 800: return new Color(1f, .18f, .2f); default: return Color.black; }
        }

        private void OpenSongPicker()
        {
            if (songs != null || !isHost) return;
            Debug.Log("[BBPC.Room] Tracker battle_mode/private_room/host_click_change_songs");
            songs = BuildDialog(ChoosePack, "ChooseSongsDialog", "ChooseSongsDialog", 55);
            if (songs == null) return;
            picked = roomRank >= 600 ? 600 : roomRank;
            SetText(songs, "TitleText", RecoveredLocalization.Text("vs_online_choose_songs", "Choose songs"));
            Wire(songs, "CloseButton", CloseSongPicker);
            var content = songs.Find("Content"); var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = ChoosePack });
            var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "SongsLevelBar") : null;
            if (content == null || sc == null) { Debug.LogWarning("[BBPC.Room] SongsLevelBar ausente"); return; }
            var rows = new List<GameObject>(); var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(ChoosePack)); // CDAnimation (anim.json del prefab)
            for (int i = 0; i < PickRanks.Length; i++)
            {
                var rt = RecoveredUiBuilder.Build(pack, sc, content.transform, frontend.PortraitCamera); var row = rt.Find("SongsLevelBar");
                row.transform.SetParent(content.transform, false); Destroy(rt.Root);
                var le = row.AddComponent<LayoutElement>(); le.preferredHeight = 93f; le.preferredWidth = 556f;
                int rank = PickRanks[i]; rows.Add(row);
                if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject cd; if (rt.Objects.TryGetValue(a.owner, out cd) && cd != null) RecoveredUiClipPlayer.Attach(cd, anim, a, pack); }
                var ch = row.transform.Find("ChoiceButton"); if (ch != null && ch.TryGetComponent<Button>(out var b)) { b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { picked = rank; Debug.Log("[BBPC.Room] picker fila " + rank); RefreshPicker(rows); }); } // el builder crea los Button con interactable=false (Wire lo activa; aqui faltaba)
            }
            var cr = (RectTransform)content.transform; cr.sizeDelta = new Vector2(cr.sizeDelta.x, PickRanks.Length * 119f + 15f); // ChooseSongsDialog.RefreshData (0x26C0A4C): count*119 + 15 (el 119 incluye el spacing tras la ultima fila)
            RefreshPicker(rows);
        }

        // SongsLevelBar.Refresh(thisRank, selectedRank): texto GetSongRankI18NText + color, icono, choiceButton / getImage / bgSprites[selected ? 0 : 1].
        private void RefreshPicker(List<GameObject> rows)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = ChoosePack }); var onBg = RecoveredUiPacks.Find(pack, "xuanqukutiaomu2"); var offBg = RecoveredUiPacks.Find(pack, "xuanqukutiaomu");
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i]; int rank = PickRanks[i]; bool sel = rank == picked;
                var txt = row.transform.Find("RankNameText"); if (txt != null && txt.TryGetComponent<Text>(out var t)) { t.supportRichText = false; t.text = RankText(rank); t.color = RankColor(rank); }
                var ic = row.transform.Find("RankImage"); if (ic != null && ic.TryGetComponent<Image>(out var im)) { var sp = Resources.Load<Sprite>("Recovered606/Sprites/RankMic_" + PickNames[i]); if (sp != null) im.sprite = sp; }
                if (row.TryGetComponent<Image>(out var bg)) bg.sprite = sel ? onBg : offBg;
                var cdp = row.transform.Find("CDImage"); if (cdp != null && cdp.TryGetComponent<RecoveredUiClipPlayer>(out var cp)) cp.enabled = sel; // SongsLevelBar.Refresh: cdAnimator.enabled = (thisRank == selectedRank)
                var gi = row.transform.Find("GetImage"); if (gi != null) gi.gameObject.SetActive(sel);
                var ch = row.transform.Find("ChoiceButton"); if (ch != null) ch.gameObject.SetActive(!sel);
            }
        }

        private static string RankText(int rank)
        {
            string key = null; switch (rank) { case 100: key = "rank_bronze"; break; case 200: key = "rank_silver"; break; case 300: key = "rank_gold"; break; case 400: key = "rank_Platinum"; break; case 500: key = "rank_Diamond"; break; case 550: key = "rank_Crown"; break; }
            if (key != null) return RecoveredLocalization.Text(key, key);
            return RecoveredLocalization.Text("choose_songs_aboverank", "_$$_ and above").Replace("_$$_", RecoveredLocalization.Text("rank_Master", "Master"));
        }

        private void CloseSongPicker()
        {
            int cur = roomRank >= 600 ? 600 : roomRank;
            Kill(ref songs);
            if (picked == cur || !inRoom || sock == null) return;
            Debug.Log("[BBPC.Room] 1100 ChangeRank " + roomRank + " -> " + picked + " (OnlinePrepareSendManager.ChangeRank)");
            sock.Send(1100, "{\"battle_id\":" + battleId + ",\"rank\":" + picked + ",\"status\":0}"); BeginWait(1100);
        }

        // Dialogo de un solo boton sobre la pantalla de carga VS (OnlineVsDialogHelper.ShowErrorDialog / ShowLoadAssetsFailDialog): texto i18n + OK.
        public void ShowBattleNotice(string key, string fallback, Action ok)
        {
            RecoveredOnlineAlert.Ask(frontend, null, key, fallback, ok, false); // OnlineVsDialogHelper.ShowErrorDialog 0x26C3938
        }

        // Solo pruebas del driver (roomteam / roomrivalleft / roomfail).
        public void DebugClickTeam() { var go = hud != null ? hud.Find("TeamButton") : null; if (go != null && go.TryGetComponent<Button>(out var b)) b.onClick.Invoke(); else Debug.LogWarning("[BBPC.Room] debug: sin TeamButton"); }
        public void DriverWs(string json) { if (Debug.isDebugBuild) OnWs(json); } // paso wsinject del driver (solo Dev)
        public void DebugBattle(string what) { EnsureBattle(); if (battle != null) battle.DebugSim(what); }

        // ---- salir ----
        // OnlineRoomStatePresenter.Start b__1_1: ExitGameRoom + ArenaTransitionDialog.Init(ShowMainList): la salida de sala pasa por la transicion Arena (el cambio de pantalla ocurre en el callback intermedio).
        public void LeaveWithArena(bool post) { RecoveredArenaTransition.Play(frontend, Parent, () => StartCoroutine(Leave(post))); }
        private void AskLeave()
        {
            // RoomNumberPresenter.<Awake>b__3_0 0x2A53554: el invitado que ya dio Ready no puede salir (aviso); anfitrion con invitado = DissolutionInquiry (con titulo); el resto = ExitInquiry
            RecoveredSoundManager.PlayOneShot("SE_Tap"); if (confirm != null && confirm.Root != null && confirm.Root.activeSelf) return;
            if (!isHost && guestState == 2) { RecoveredToast.ShowFavoriteTips(frontend, RecoveredLocalization.Text("vs_cannot_exit_room", "Can't leave when you are Ready")); return; }
            bool dissolve = isHost && guestState != 0;
            confirm = RecoveredOnlineAlert.Ask(frontend, dissolve ? "vs_exit_room" : null, dissolve ? "vs_ask_dismiss_room" : "vs_ask_exit_room", "Leave this room?", () => LeaveWithArena(true), true);
        }


        private void ApplyGuestReady(int v)
        {
            myStatus = v;
            var rb = hud.Find("ReadyButton"); if (rb == null) return;
            rb.SetActive(v != 0);
            if (rb.TryGetComponent<Button>(out var b)) b.enabled = v != 2;
            if (rb.TryGetComponent<Image>(out var im)) im.enabled = v != 2;
            var cb = hud.Find("CancelButton"); if (cb != null) cb.SetActive(v == 2);
            SetText(hud, "ReadyText", RecoveredLocalization.Text(v == 2 ? "vs_online_is_ready" : "vs_online_ready", v == 2 ? "Ready" : "I'm Ready!"));
        }
        private int myStatus = 1, guestState;
        // OnlinePrepareSendManager (_SendMessage_d__6 0x26F5974, _SendPlayerStateChange_d__10 0x26F603C, _ChangeRank_d__5 0x26F5260) + OnlinePreparePresenter.DealMessageAction 0x2A4E298: tras pulsar, el boton se bloquea y enseña su
        // LoadingIndicator en vez del texto hasta que contesta el servidor; a los 5 s sin respuesta, dialogo de error (Ready 1020 / Cancel 1030: vs_internet_error; Battle 1040: vs_start_game_fail; cancion 1100: vs_change_rank_fail).
        private readonly Dictionary<int, Coroutine> waits = new Dictionary<int, Coroutine>();
        private void BeginWait(int type) { if (hud == null || sock == null || !inRoom) return; EndWait(type); SetWaiting(type, true); waits[type] = StartCoroutine(WaitReply(type)); }
        private void EndWait(int type) { Coroutine c; if (!waits.TryGetValue(type, out c)) return; waits.Remove(type); if (c != null) StopCoroutine(c); SetWaiting(type, false); }
        private IEnumerator WaitReply(int type)
        {
            yield return new WaitForSecondsRealtime(5f); waits.Remove(type); if (!inRoom || hud == null) yield break; SetWaiting(type, false);
            if (battle != null && battle.Active) yield break;
            string key = type == 1040 ? "vs_start_game_fail" : type == 1100 ? "vs_change_rank_fail" : "vs_internet_error"; Debug.LogWarning("[BBPC.Room] sin respuesta a " + type + " en 5 s"); ShowBattleNotice(key, "An Internet error occured", null);
        }
        private void SetWaiting(int type, bool on)
        {
            var go = hud != null ? hud.Find(type == 1020 ? "ReadyButton" : type == 1030 ? "CancelButton" : type == 1040 ? "BattleButton" : "ChangeSongButton") : null; if (go == null) return;
            var ld = go.transform.Find("LoadingIndicator"); if (ld != null) ld.gameObject.SetActive(on);
            string text = type == 1020 ? "ReadyText" : type == 1040 ? "BattleText" : type == 1100 ? "Text" : null; var tx = text != null ? go.transform.Find(text) : null; if (tx != null) tx.gameObject.SetActive(!on);
            if (go.TryGetComponent<Button>(out var b)) b.enabled = !on && (type != 1020 || guestState != 2) && (type != 1040 || guestState == 2);
        }
        // OnlinePrepareSendManager.SendPlayerStateChange: WS 1036 {battle_id,status[,udp_info]} (1 no listo, 2 listo, 3 editando; LOG_NET_v2).
        public void SendPlayerState(int status)
        {
            if (sock == null || !inRoom) return;
            Debug.Log("[BBPC.Room] OUT 1036 status " + status);
            sock.Send(1036, "{\"battle_id\":" + battleId + ",\"status\":" + status + (status == 2 && !string.IsNullOrEmpty(sock.UdpInfoJson) ? ",\"udp_info\":" + sock.UdpInfoJson : "") + "}");
        }
        // PersonalEditorButtons.StartEditor -> status 3; FinishEditor -> host ? 2 : 1. Tambien refresca el rol/skin del rival (el servidor reenvia el user en el eco).
        public void OnEditTeamOpened() { SendPlayerState(3); StartCoroutine(WatchTeamClose()); }
        private IEnumerator WatchTeamClose()
        {
            yield return null; while (roomTeam != null && roomTeam.IsOpen && inRoom) yield return null;
            if (inRoom) SendPlayerState(isHost ? 2 : 1);
        }

        // IN 1111 CommonNotify: OnlineVSGameManager.WSOnMessagePrepare (0x26D62EC, case 0x457) llama a WSClose (cierra el WS, WSState = Close) y solo en GodSlaying usa event_detail (HandleCommonErrorFromMainThread).
        // Ghidra: los unicos suscriptores de WSState.Close son OnlineVSPlayRoomPresenter (b__181_0 0x2E3xxxx: ShowGameInterruptedDialog, solo IsInVSOrOnlineVSPlayRoom) y OnlineRoomStatePresenter (espera de resultado);
        // OnlinePreparePresenter (lobby de sala privada) NO se suscribe: en el lobby el WS se cierra sin dialogo (las acciones siguientes caducarian a los 5 s con vs_internet_error; el port no tiene esas esperas y las descarta).
        private void OnCommonNotify(string json)
        {
            if (!inRoom) return;
            bool playing = battle != null && (battle.State == RecoveredRoomBattle.Stage.Playing || battle.State == RecoveredRoomBattle.Stage.Reporting);
            Debug.LogWarning("[BBPC.Room] IN 1111 CommonNotify: WS de sala cerrado (" + (playing ? "en partida: dialogo de partida interrumpida" : "lobby/carga: sin dialogo, como el original") + ")");
            if (sock != null) { sock.Received -= OnWs; sock.Close(); sock = null; }
            if (playing) RecoveredOnlineAlert.ShowGameInterrupted(frontend, () => StartCoroutine(Leave(false)));
        }

        // OnlineVsDialogHelper.ShowRoomDismissTipDialog (IN 1070): "vs_room_dismissed" + OK -> ExitPrivateRoom.
        private void ShowRoomDismissed()
        {
            if (!inRoom) return; inRoom = false;
            if (sock != null) { sock.Received -= OnWs; sock.Close(); sock = null; }
            Kill(ref confirm);
            confirm = RecoveredOnlineAlert.Ask(frontend, null, "vs_room_dismissed", "Room owner left, tap to exit", () => { inRoom = true; LeaveWithArena(false); }, false);
        }

        private IEnumerator Leave(bool post = true)
        {
            if (!inRoom) yield break; inRoom = false; foreach (var c in waits.Values) if (c != null) StopCoroutine(c); waits.Clear();
            if (sock != null) { sock.Received -= OnWs; sock.Close(); sock = null; }
            if (post)
            {
                Spin(true);
                string body = "{\"client_id\":\"" + RecoveredReadContracts.NewClientId() + "\",\"room_id\":\"" + roomId + "\",\"is_invite\":false}";
                string resp = null; yield return frontend.Services.PostRoomAction(RecoveredReadContracts.RoomQuit, body, v => resp = v);
                Spin(false);
            }
            Kill(ref songs); Kill(ref decor); for (int k = 0; k < 2; k++) { roleGen[k]++; roleSig[k] = null; foreach (var ac in actors[k]) if (ac != null) Destroy(ac); actors[k].Clear(); } Kill(ref scene); Kill(ref hud); roomId = ""; RecoveredWebSocket.SetLocation(RecoveredWebSocket.TabAppLocation, 1, ""); /* fuera de sala vuelve a la pestana (VS = -3) */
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
        private void ShowError(string key, string fallback) { EnsureVsPage(); RecoveredErrorDialog.Show(frontend, Parent, key, fallback); }
    }
}
