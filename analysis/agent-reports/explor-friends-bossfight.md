# Friends / BossFight / Clan (explorador, transcrito por el jefe, 1-dic)

## Friends (VS panel)
- VSNormalPanel.__c__DisplayClass14_0._Start_b__3:
  - Tracker battle_mode/friend_manage/enter.
  - DialogTool.CreateFriendsDialog(0) (0x2CEE6D8, DialogManager.GetDialog<FriendsDialog>).
  - FriendsDialog.ShowWithInviteData("tab_battle",0,"",0).
- Diálogos hermanos: HandleFriendsDialog 0x2CEE434, SearchFriendsDialog 0x2CEE500.
- Bundle de FriendsDialog: NO ENCONTRADO por nombre. Buscar el MonoBehaviour FriendsDialog con UnityPy en dialog_assets_all_* / basedialog / lightdialogN / heavydialogN.
- Endpoints (Manager/FriendManager.c):
  - list (0x29940E8): {vtag}.
  - search (0x299420C): {text}.
  - pending (0x2994330): sin body.
  - apply (0x2994444): {client_id, player_id, refer, extra{app_location, game_location, room_id, battle_id}, immediate}.
  - remove (d__20) y process (d__22).
  - Respuesta Response<T>: FriendListRespModel, FriendRequestModel[], PlayerInfoModel. Sin ejemplos en los logs.
- WS: type 941 {"payload":{"pending_friend_ts":...}} (HTTP_BB.txt:160). Invitación a juego por WS: _WSSendFriendGameInvite_d__25 y _WSSendFriendInviteReply_d__27.

## SeasonPanel (botones)
- BossFight (0x2905240 / MoveNext 0x2905368): GameStartInfo.BossFight.Room(seasonId) → OnlineGameHelper.CreateOnlineGame. Partida ONLINE (no portada).
- WorldBoss: DialogTool.CreateWorldBossDisplayDialog → Init. Endpoints /beatmusic/battle/worldboss/{join,match,quit,leaderboard,leaderboard/guild}.
- Holiday: DialogBase.GetMainDialog + EntryPageIndex.
- TeamVS: LoadTeamVSAsync + ShowPrepareWithLoading; /beatmusic/battle/teamvs/create.
- Sala y partida: /beatmusic/battle/room/config, /beatmusic/battle/match/action.

## Clan
- GuildManager.SafeShowGuildDialog (0x2BB10BC) → ShowGuildDialog + GetIntroWithRetry.
- Bundle: guilddialog_assets_all_b0e20404523d34863f22dab5efa1ec46.bundle.
- Endpoints /beatmusic/guild/{intro, detail, profile, create, disband, quit, search, recommend, apply, apply/pending, apply/process, invite, invite/pending, invite/process, member/designate, member/remove}.
- /guild/intro aparece 6 veces en LogReal606.

## Datos del usuario (1-dic)
- BossFight: al pulsar hace POST battle/bossfight/create si esta abierto (segun ts).
- WorldBoss: abre dialogo con el boss actual + boton leaderboard worldboss/superboss; el boton/dialogo solo aparece si el worldboss esta abierto (ts de /season).
- Respuesta real de friend/list: uploads/example_friend_list*. El headless (probe) sirve para consultar lecturas (friend search, leaderboards).
