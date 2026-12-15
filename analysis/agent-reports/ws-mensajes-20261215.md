# WS sin manejar: comportamiento original vs port (15-dic-2026)

Fuentes: Ghidra TODO_ordenado (OnlinePreparePresenter, OnlineLoadingPresenter, OnlineVSGameManager.WSOnMessagePrepare, BossFight/WorldBossWSMessageHandler.HandleWSEvent, AppManager._StartSubscribeWSAppFriendEvents, LikeNotificationManager), dump.cs (WSCommonErrorModel/WSErrorAction), logs reales (grep `"type":N` en LogReal606/LogF/LogAll/uploads/logs_frida_v1-2).
Logs: solo aparecen 958 (OUT), 959 (IN, ws#1 token ""), 976 (OUT), 975, 1104. Ninguno de 1011/1021/1031/1033/1035/1043/1044/1046/1080/1081/1101/1111/1120/1190/1220/-1/803/807/945 sale en los logs: su forma es por dump/Ghidra.

Mecanismo clave (sala privada): `OnlinePrepareSendManager.SendMessage` guarda en un dict todo IN con client_id (salvo 1036); espera 5 s; status 1 = quita "esperando", status 2 (timeout) = ShowErrorDialog (`vs_internet_error` para 1020/1030, `vs_start_game_fail` para 1040, `vs_change_rank_fail` para 1100). Los *Fail del servidor traen client_id y solo cierran la espera: sin dialogo. El port no tiene estados de espera (el 1100 solo aplica el rango con el eco), asi que no hay nada que colgar.

| Tipo | Original | Port |
|---|---|---|
| -1 CommonError | sin handler hallado (no aparece en ningun HandleWSEvent ni en logs) | log nada |
| 1011 PlayerJoinFail | Boss/WB/TeamVS: StopCurrentTransition + DismissGameRoom(I18N `vs_game_Interrupted_title`): alerta, ExitGameRoom, ArenaTransition a pestana principal. Sala privada: sin handler | NUEVO Boss (`RecoveredBossFight.DismissRoom`) y WB (`RecoveredWorldBoss.DismissRoom`); TeamVS sin socket vivo (dry-run) |
| 1021/1031 Prepare(Cancel)Fail | solo cierra la espera (ack con client_id) | sin accion (no hay espera) |
| 1033/1035 HostMatchFail | Boss/WB: caso vacio (break) | sin accion |
| 1043/1044 GameStartFail | sala privada: cierra espera del 1040; Boss/WB sin caso | sin accion |
| 1046 PlayerResourceLoadFail | sin handler cliente (solo OUT de BossFightLoadingPresenter) | sin accion |
| 1101 RoomRankChangeFail | cierra espera del 1100 (dialogo solo por timeout) | sin accion |
| 1220 GameEndInLoading | OnlineLoadingPresenter: hasBrokeLoad, cancela carga, ShowRoomDismissTipDialog (`vs_room_dismissed`) -> ExitGameRoom + ArenaTransition | NUEVO `RecoveredRoomBattle.OnRoomEndedInLoading` (tambien 1070 durante carga) |
| 1070 RoomDismiss | Boss/WB: DismissGameRoom(`vs_room_has_left`); sala privada: ShowRoomDismissTipDialog | ya estaba en sala privada; NUEVO en Boss y WB |
| 1111 CommonNotify | OnlineVS: WSClose (cierra WS; WSState=Close -> dialogo interrumpida). Boss/WB: en Prepare return; fuera: WSCommonErrorException(event_detail{err_code,request_type,action,can_retry,msg}) -> action 1 DisconnectAndReturnTab (sale), 2 ReturnToPrepare, + alerta con `msg` del servidor (texto, no clave) | NUEVO sala privada (`OnCommonNotify`: cierra WS + ShowGameInterrupted + salir) y Boss (`RecoveredBossFightBattle.OnCommonNotify`); msg vacio -> `vs_internet_error` (suposicion) |
| 1080/1081 PlayerNetBad/Recover | Boss/WB/TeamVS: flag de red del jugador (2/1) en el modelo; sin UI hallada | sin accion |
| 1190 PlayerRejoin | Prepare: quita estados de espera; Boss/WB: ForceJumpGameLocationIfNeed (solo con flag de reintento) | sin accion |
| 1120 RoomBattling | sin handler cliente | sin accion |
| 1104 RoomDecorSaved | sin handler propio; payload.room.decors lo cubre la ruta generica | ya cubierto |
| 1133 WinGameEffect | solo en DecideFateDialog (efecto de fin) | no portado |
| 975/979/981/970/976 | Summon (ActiveStart/PassiveStart/GlobalWebSocketState); 976 OUT cancel espera | summon real no portado (RecoveredSummon solo invitacion 973) |
| 803 GuildInviteNotification | si CanShowPopup: CreateGuildInvitationMessageDialog | log (dialogo no portado) |
| 807 GuildApplyApproved | si CanShowPopup: alerta TextWithArgs(`vs_clan_message_apply_approved`, guild_name) | NUEVO `RecoveredWsNotices.OnGuildApproved` |
| 939/940/941/943/951/952/954/955 | AppManager/FriendManager | ya portados (RecoveredWebSocket) |
| 945 FriendApplyPass | evento OnReceiveAppFriendApplyPass sin suscriptores | sin accion |
| 956 / 958 / 3022 | 958/3022 OUT (like, emoji); 956 sin handler | sin accion |
| 959 GlobalLikeResponse | LikeNotificationManager: SE_Like_Tap si no soy emisor + ShowLiked(source,target) | NUEVO `RecoveredWsNotices.OnLike` (ignora en partida) |

Pruebas: ver seccion final (rellenada tras la build).

## Pruebas (driver `wsinject <fichero> home|room|boss`, solo Dev)
- 807: alerta "You're approved to join Beat Crew" (captura); 959: toast Liked Alice -> Bob (log [BBPC.Toast]; captura tapada por la alerta 807).
- 1111 sala privada: log "WS de sala cerrado" + "GameInterrupted abierto" (captura tapada por la alerta 807 residual).
- 1220 en carga de sala privada (roombattle idle): dialogo "Room owner left, tap to exit" (captura).
- NO probados (compilan): Boss/WB 1011/1070/1111 (cuenta de prueba sin BF ticket: bossfight/create err_code 6; WB sin partida).
- Falta: 803 dialogo, 1133, summon 975/979/981, TeamVS (sin socket vivo), flag red 1080/1081.

## Parte 2 (15-dic): pendientes y revision de suposiciones
- **803 GuildInviteNotification** (AppManager._StartSubscribeWSAppFriendEvents b__21_?, 0x2C6C1xx): CanShowPopup -> DialogTool.CreateGuildInvitationMessageDialog(payload.invitation{guild,player,ts}) -> Refresh 0x2BC00D8 (NameRankComponent del invitador, I18N `vs_clan_message_invite` con guild_name, GuildName). Confirm = PostProcessInvite(reply 1)+SafeShowGuildDialog; Cancel = reply 2; More = BlockRequestDialog (no portado, oculto). Sin 803 en ningun log. PORTADO: `RecoveredGuildInviteMsg.cs` (escena original GuildInvitationMessageDialog del pack guilddialog, partial de RecoveredFriendsDialog). POST guild/invite/process {client_id,target{guild_id,source_id},reply} solo log (dry-run). Captura OK (texto "You're invited to join N25", nombre y marco del invitador).
- **1133 WinGameEffect**: solo lo usa `DecideFateDialog` (SendEffectRid: OUT 1133 con el rid del efecto; IN 1133 -> finish(rid)+Dismiss). Ningun llamador de `CreateDecideFateDialog` en Ghidra, 0 en logs, prefab `DecideFateDialog` no esta en ningun pack convertido. NO portado (sin prefab ni disparador verificable).
- **1080/1081 PlayerNetBad/Recover**: solo BossFightManager.UpdateCurrentPlayersDataIfNeed (0x438 -> RoomRoleModel.Online=2 Offline, 0x439 -> 1); nada lee ese campo para pintar. El icono de red (HighLatency/Disconnect, PlayerNameRoleComponent.SetNetWorkIcon / VSBattlerInfoText.RefreshNetIcon) sale de LatencyWatcher (UDP NET_INFO), ya portado en 1v1 (RecoveredRoomUdp.SelfNetState/RivalNetState). Sin accion para 1080/1081; icono en Boss/WB/TeamVS (BossFightPlayRoomPresenter.UpdateWeakNetTip) depende de la partida real, no portada.
- **Summon** (logs v2:19292-19365, v4:26950-27000): IN 973 -> OUT 974{type:1} -> IN 975{udp_servers[{host,ip,port}x3]} -> 5 PING UDP por servidor -> OUT 920{udp_info{ip:[rtt x5]}} (ack) -> espera (BeingSummonedPresenter: matchTimeText+cancelButton) -> OUT 976 (cancelar; BeingSummonedSubState.Cancel 0x3d0). 970 = OUT del invocador (ActiveStartState 0x3ca). 979 {ws_url} = GlobalWebSocketState b__1_1 -> ModeSpecificWebSocketState (WS de partida); 981 cierra ese WS. PORTADO `RecoveredSummonFlow.cs`: 975 -> PING UDP reales + OUT 920 (dry-run salvo BBPC_SUMMON_REAL=1, igual que 974); 979/981 solo registro. NO portado: BeingSummonedPresenter (escena de espera sin prefab en los packs), OUT 976/970 (sin UI que los dispare), partida de dios.
- **Suposicion (a) 1111 en sala privada -> GameInterrupted: CORREGIDA.** OnlineVSGameManager.WSOnMessagePrepare (0x26D62EC, case 0x457) solo hace WSClose (y en GodSlaying HandleCommonErrorFromMainThread con event_detail). Suscriptores de WSState.Close: OnlineVSPlayRoomPresenter b__181_0 (ShowGameInterruptedDialog, solo `IsInVSOrOnlineVSPlayRoom`) y OnlineRoomStatePresenter (`vs_online_leaved_game` en la espera de resultado); OnlinePreparePresenter (lobby) NO se suscribe. Port: en lobby/carga cierra el WS sin dialogo; en partida (Playing/Reporting) dialogo GameInterrupted (`RecoveredPrivateRoom.OnCommonNotify`).
- **Suposicion (b) msg vacio -> vs_internet_error: CORREGIDA.** DialogTool.CreateErrorDialog(WSCommonErrorException) (0x2DF3xxx): msg del servidor si no vacio; si no, por err_code: 1 vs_room_has_left, 3 vs_room_not_exist, 4 vs_room_is_playing, 11 vs_start_game_fail, 18 vs_suspension_penalty+mm:ss (no portado, falta extra_info); otro: `vs_network_error` + " code:N". Implementado en `RecoveredWsNotices.CommonErrorText`, usado por `RecoveredBossFightBattle.OnCommonNotify` (BfEvent.err_code nuevo).
- Pruebas (driver wsinject home, Dev): 803 captura OK; 975 -> udp_info real + DRY-RUN 920; 979/981 log; sin excepciones tras mover SendUnverified al hilo principal. NO probado: 1111 en lobby/partida (requiere sala privada), clics Confirm/Cancel del 803 (Wire comun con FriendApply).
