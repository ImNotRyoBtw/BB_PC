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
