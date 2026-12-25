# Explorador WS (conexion persistente) - BB_PC / Beat Battle 6.0.6
Fuentes: Ghidra TODO_ordenado/TODO/1_GHIDRA_legible_Assembly-CSharp (G), dump.cs analysis/m0/dumps/6.0.6, HTTP_BB.txt, LogReal606.txt, LogAll.txt, stringliteral.json.

## 1. URL y handshake
- CONFIRMADO: Manager/AppWSManager.c:73 ConnectServer(): AUID = NMNH.Game.UDIDManager::AUID. URL = AppConfigManager.GetWebSocketConfig().url (campo 0x20); si vacia, ABManager::WebSocketHost() + "/ws/home" (AppWSManager.c:103-107).
- CONFIRMADO: Model/AppWebSocketConfig.c:100 tambien concatena "/ws/home".
- CONFIRMADO literal (uso runtime no verificado): stringliteral.json:67711 "wss://api.makeawesomeapps.com".
- CONFIRMADO: stringliteral.json:26823 "Only Uris starting with ws:// or wss:// are supported".
- CONFIRMADO: WSConnect(wsUrl, ct) (AppWSManager.c:220) crea AppWebSocket y suscribe Open/Send/Message/Reconnecting/ReconnectingTimeout/Close/Error.
- Auth/headers/query: NO ENCONTRADO. El token va en el cuerpo JSON (campo token, vacio en los logs).
- Claves de reconexion (valores NO ENCONTRADOS): ws_reconnect_max_count, ws_reconnect_min_interval (stringliteral.json:67699/67703), app_ws_retry_interval (43571).
- CONFIRMADO dump.cs:43883 enum WSState: Close=0, Connecting=1, Confirming=2, Available=3, Reconnecting=4, Reconnecting_Timeout=5.

## 2. Formato de mensaje
- CONFIRMADO sample IN (HTTP_BB.txt:160, recortado, sin credenciales): {"token":"","type":941,"auid":"<AUID>","ts":1792032991097,"client_id":"<id>","payload":{"pending_friend_ts":...}}
- Salida: WebSocketHelper.CreateWSMessageClientModel(auid, type, _, payload, _, _) (AppWSManager.c:403/436/923). Log: [WS-OUT] Type=<nombre> Token=null AUID=... Ts=... JMS=null
- Entrada: WSMessageServerModel por Newtonsoft (AppWSManager.c:872 WSOnMessagePrepare), tipo en campo 0x38.
- Enum WSMessageType (dump.cs:36754-36852): CommonAck=1, CloseAPPWithAlert=99, SyncTime=910, PingUpload=920, GetClientStatus=930, ServerPostAppHint=939, RequestAppHint=940, AppHint=941, FriendApply=943, FriendApplyPass=945, FriendSendGameInvite=950, FriendReceiveGameInvite=951, FriendSendGameInviteReply=952, PlayerReceiveUDPPingRequest=975, RoomHostMatch=1032, RoomDismiss=1070, SendEmoticon=3020, SendLike=3022.

### Tabla de types vistos en logs
| Dir | Type | Nombre | Evidencia |
|---|---|---|---|
| OUT | 930 | GetClientStatus | [WS-OUT] Type=GetClientStatus ... (6 lineas, HTTP_BB.txt:62,142,162,168,171,192) |
| OUT | 940 | RequestAppHint | HTTP_BB.txt:157 |
| IN | 941 | AppHint | HTTP_BB.txt:160 (payload pending_friend_ts) |
- NO ENCONTRADO en logs: 950/951/952, 3020, 920, 910, 99, 1032+. Las 2 lineas de LogReal606 y LogAll son falsos positivos (JSON de cancion con "yid":"qWS-...").

## 3. Heartbeat / keepalive
- CONFIRMADO server-driven: WSOnMessagePrepare (AppWSManager.c:872-928): si llega type 930 el cliente responde CreateClientStatusDict() con type 930 (linea 923). Los OUT GetClientStatus del log son esas respuestas.
- CONFIRMADO: WSOnOpen (AppWSManager.c:749) envia 930 al abrir si estado==Available(3).
- CONFIRMADO: AppWSManager.c:807 envia 930 cuando el socket esta en estado 3 (disparador exacto NO ENCONTRADO; posible timer/Rx).
- Intervalo de ping periodico: NO ENCONTRADO (solo System.Threading.Timer::Dispose en ReconnectIfNeed, AppWSManager.c:1165).
- Reconexion: WSOnClose (AppWSManager.c:1044), WSOnReconnecting (953), WSOnReconnectingTimeout (970) -> WaitReconnectUntilSuccess (1015, UniTaskVoid); ReconnectIfNeed (1115). Tiempos: NO ENCONTRADO (valores de config).
- Cierre forzado: type 99 -> InterruptReconnectAndClose + evento al bus (AppWSManager.c:893-900).
- PingUpload 920 y SyncTime 910 los envian BossFightManager (BossFightManager.c:7661, 0x38e) y WorldBossManager, no AppWSManager.

## 4. Emoji a amigo / emoticon
- CONFIRMADO: EmoticonManager::SendEmoticon(EmoticonInfoModel) (_global/EmoticonManager.c:1307, VA 0x277127C) -> LogEmoticonSend -> WebSocketHelper::GetWSCommonMessageSenderFromCurrentAppLocation -> payload WSPayloadClientEmoticonEventModel (dump.cs:148852).
- Campos JSON: emoticon (EmoticonInfoModel), battle_id (int), app_location, game_location, guild_id; hereda refer_type de WSBaseMessageWithRefer.
- Type: SendEmoticon = 3020 (dump.cs:36852).
- Recepcion de 3020: NO ENCONTRADO handler de entrada en Ghidra.

## 5. Invitacion de amigo a partida
- CONFIRMADO send: FriendManager.WSSendFriendGameInvite(playerID, ReferType, ct) (Manager/FriendManager._WSSendFriendGameInvite_d__25.c:98) -> AppWSManager.WSSendMessageWithWaitResp(type 0x3b6 = 950, payload WSPayloadClientFriendEventModel, needAck=1).
- Payload: player_id, refer_type (Friend=1, RecentPlayers=2, Guild=3), app_location, game_location, token, extra, __season_id__ (dump.cs:148563 y siguientes).
- CONFIRMADO reply: FriendManager.WSSendFriendInviteReply(invite, reply) (Manager/FriendManager._WSSendFriendInviteReply_d__27.c:129) -> type 0x3b8 = 952, needAck=1. FriendReply: Accept=1, Reject=2, Ignore=3, IgnoreWithTime=4 (dump.cs:148831). ReferType de invite+0x10, default 1 si 0.
- Guild: WSSendGuildGameInvite (Manager/FriendManager.c:1162, _d__26) existe; type NO ENCONTRADO en este pase.
- Recepcion 951 FriendReceiveGameInvite (dump.cs:36774): modelo AppFriendGameInviteModel (_global/AppFriendGameInviteModel.c). Handler de entrada: NO ENCONTRADO explicito (FriendManager.c solo tiene WSSubscribeFriendApplyEvent, linea 1014).

## 6. Private room
- CONFIRMADO HTTP (INDICE_rutas_y_textos.md:51-53, Ghidra):
  - POST /beatmusic/battle/room/create -> _global/OnlineVSGameManager._TryPostCreateGameRoomRequest_d__154.c:78 (NetworkHelper.TryPostRequestAsync<OnlineVSJoinResponseModel>).
  - POST /beatmusic/battle/room/join -> _global/OnlineVSGameManager._TryPostJoinGameRoomRequest_d__155.c:73.
  - POST /beatmusic/battle/room/quit -> _global/OnlineVSGameManager._TryPostExitGameRoomRequest_d__156.c:69.
  - /beatmusic/battle/room/config -> Manager/DecorManager._GetRoomConfigAsync_d__40.c:88 y _PostRoomConfigAsync_d__39.c:138 (decoracion, no privada).
- CONFIRMADO: VersusBattle/Online/Scripts/Helper/OnlineGameHelper._JoinPrivateRoom_d__16 (VA 0x2B96578) llama OnlineVSGameManager.TryJoinGameRoomAsync y luego SceneHelper.ShowOnlinePrepareRoom.
- Body de create/join (is_private, room_number...): NO ENCONTRADO (no leido en este pase).
- Muestra real de room/create|join|quit: NO ENCONTRADA en HTTP_BB.txt, LogReal606.txt ni LogAll.txt (0 coincidencias).
- WS de sala (solo tipos): RoomHostMatch 1032, PlayerJoin 1010, PlayerPrepare 1020, PlayerExit 1050, RoomDismiss 1070, RoomRolesChange 1107.

## Pendiente
- URL WS real en runtime: NO ENCONTRADO.
- Timer de keepalive: leer AppWSManager.c:1115-1170 y clase AppWebSocket.
- Handler de entrada 951 y 3020: buscar en WebSocketHelper y EmoticonManager.

## Toomuch.txt (log real WS)

Fuente: `C:\Users\elpri\Downloads\Toomuch.txt` (462 líneas). Enum: `dump.cs` líneas 36754-36852 (`WSMessageType`). Redactados token, auid, player_id, client_id y ws_id.

**1. Secuencia temporal (ts en ms, deltas calculados)**
- L2-L3: GetClientStatus (OUT) con Token=null, dos veces (ts ...400157 y ...401141, d=984 ms).
- L14: PingUpload (OUT) con ts ...402275, antes de cualquier IN.
- L17: IN 920 (ts ...402117), payload `{"room":{},"event_detail":{}}`.
- L19: IN 930 (ts ...406906), payload `{"server_id":0}`.
- L21: OUT GetClientStatus (ts ...407221), 315 ms después del 930.
- L24: IN 1040 RoomHostStart (ts ...410886), payload con room completo (~15 KB).
- L33: IN 930 (ts ...411906, `server_id":1`), d=5000 ms desde el 930 anterior.
- L35: OUT GetClientStatus (ts ...412222), 316 ms después.
- L38: OUT PlayerEnterLoading (ts ...413947).
- L41: IN 1150 PlayerEnterLoading (ts ...413816).
- L43-L63: 11 IN 1041 ResourceLoadUpdate de otro auid (ts ...414120 a ...415131); deltas de 10-560 ms.
- L65/L67: IN 930 (...416906) y OUT GetClientStatus (...417221). Cada 930 va seguido de GetClientStatus a ~300 ms.
- L70-L147: 11 OUT ResourceLoadUpdate (...418366 a ...420697) mezclados con OUT SyncTime (L73-L91: 5 envíos, cada ~100 ms).
- L87-L98: IN 910 SyncTime x5 (ts ...418410 a ...418718). Payload `{}`.
- L156: IN 1042 GameWillStart (ts ...421014).
- L163: OUT PlayerEnterPlayRoom (...422417). L169: IN 1160 PlayerEnterPlayRoom (...422272).
- L336: OUT GameResultReport (...573304). L345/L347: IN 1130 x2 (...573083, ...573157).
- L349/L354: OUT RequestGameResult (...573566, ...574570). L352: IN 939 ServerPostAppHint (...574057), payload `{"has_pending_periodic_task_reward":true}`.
- L357: IN 1131 GameResult (...574422). L364: OUT PlayerEnterPlayRoomResult (...576094). L367: IN 1170 (...575945).
- L379: IN 1050 PlayerExit (...586241), payload con `player_id` del que sale.
- L420-L452: ciclo 930/GetClientStatus cada 5000 ms (ts ...626906, ...631906, ...636906, ...641906). Cada GetClientStatus de respuesta llega ~250-310 ms después.

**Respuesta a la pregunta de pings:** el servidor envía 930 cada 5000 ms con `server_id` (0 o 1). El cliente responde con GetClientStatus. No hay 930 que envíe el cliente; el cliente no manda 930 periódicos. Los PingUpload (920) y SyncTime (910) son los del propio cliente y servidor respectivamente. Ver L14/L17.

**2. Tipos (dirección, enum, ejemplo)**
- OUT GetClientStatus = 930 (sentido cliente). Ej. L21: `Type=GetClientStatus Token="<redacted>" AUID="<redacted>" Ts=1789349407221 JMS=null`. Payload `System.Collections.Generic.Dictionary` (no se ve contenido, solo tipo, L15).
- IN 930 GetClientStatus (servidor). Ej. L19: `{"token":"<redacted>","auid":"<redacted>","player_id":"<redacted>","type":930,"ts":1789349406906,"payload":{"server_id":0}}`.
- OUT PingUpload = 920. Ej. L14 (sin payload expandido, L15 Dictionary). IN 920 PingUpload. Ej. L17: `{"token":"","type":920,"auid":"<redacted>","ts":1789349402117,"payload":{"room":{},"event_detail":{}},"client_id":"<redacted>"}`.
- IN 910 SyncTime. Ej. L87: `{"token":"<redacted>","auid":"<redacted>","player_id":"<redacted>","type":910,"ts":1789349418410,"payload":{},"client_id":"<redacted>"}`.
- OUT SyncTime = 910 (L73, L76, L81, L84, L91). Payload WSPayloadClientRoomEventModel (L74 no lo expande la línea de log).
- IN 939 ServerPostAppHint. Ej. L352: payload `{"has_pending_periodic_task_reward":true}`.
- IN 1040 RoomHostStart. Ej. L24: `{"token":"<redacted>","type":1040,"auid":"<redacted>","player_id":"<redacted>","ts":1789349410886,"payload":{"room":{"id":"mMWDRE7","battle_id":1,"utoken":"mMWDRE7_1","stage_type":0,"rank":0,"players":[{"location":2,"status":2,...}]}}}`. Payload de 14954 caracteres (sala con players).
- IN 1041 ResourceLoadUpdate. Ej. L43: mismo room; contiene `loading_progress` (valor 5 en el ejemplo, L43). 22 mensajes; en los del otro auid (a17673...) L43-L63.
- OUT ResourceLoadUpdate (1041). 11 envíos (L70-L147). Payload WSPayloadClientRoomEventModel.
- IN 1042 GameWillStart. L156, payload con room (mismo esquema, 11414 caracteres).
- IN 1050 PlayerExit. L379, `"player_id":"P0000040"` (es un jugador, no el propio auid), payload de 7836 caracteres.
- IN 1130 GameResultReport (L345, L347). Tamaño 12772 caracteres.
- OUT GameResultReport = 1130. L336, WSPayloadClientRoomEventModel.
- OUT RequestGameResult = 1132 (L349, L354). IN 1131 GameResult (L357) con `"result":{"aid":"nnz",...}`, `score`, `result`.
- IN 1150 PlayerEnterLoading (L41). OUT PlayerEnterLoading (L38).
- IN 1160 PlayerEnterPlayRoom (L169), OUT PlayerEnterPlayRoom (L163).
- IN 1170 PlayerEnterPlayRoomResult (L367), OUT PlayerEnterPlayRoomResult (L364).
- Todas las IN de sala llevan el mismo `room` completo (~11-15 KB), con `players[].location`, `status`, `latency_type`, `relics`, `stage_info.stage` (aid/sid/cover).

**3. URL, query y cabeceras**
- REST (no WS): `https://api.makeawesomeapps.com/beatmusic/battle/match/v2?appid=com.happy.game.beat.music.fight.android&appname=beatmusic&v=7.7.7&langes=es-MX&phonetype=android&model=samsung+SM-A346M&device_type=android&osn=Android+OS`. Respuesta REST-IN en L12 con `ws_url`.
- WS: `wss://api.makeawesomeapps.com/ws/room?ws_id=<redacted>&type=match&room_type=match` (L12, campo `ws_url` de REST-IN). También `udp_hosts":["la1.udp.makeawesomeapps.com"]`.
- No hay cabeceras de handshake en el log (ni Authorization ni User-Agent). Solo aparecen los campos JSON.
- Otros REST en la sesión: `/battle/match/action` (tras L24), `/battle/season` (última línea), `/mailbox/mail` (`{"mails":[]}`), `/role/collection`.

**4. Salas, partida y emojis**
- Salas: flujo host-match de 1040 (RoomHostStart) a 1042 (GameWillStart) con `battle_id":1` y `utoken":"<redacted>_1"`. Luego 1150/1041/910 (carga y sincronía), 1160/1170 (PlayRoom), 1130/1131 (resultado), 1050 (salida de un jugador, L379).
- Partida: `stage_type":0`, `rank":0`, `rank_info` con `rank`/`rank_num` (500). `loading_progress":5` (L43).
- Emojis: no hay mensajes 3020 (SendEmoticon) ni 3022 en el log. La palabra "emoticon" aparece solo en la línea 463 (`grep`), dentro del texto de otro tipo de línea, no en un WS. No está confirmado el contenido.
- No hay 1046 (PlayerResourceLoadFail), 1081 ni 1080. No hay 1220/1221.

## LOG_NET (Frida 2-dic)

Fuentes: uploads/LOG_NET.txt (1402 lineas), LOG_NET2.txt (2514), LOG_NET3.txt (510), LOG_NET4.txt (398). Hook: uploads/net_full_logger.js. Redactados: token, auid, client_id, room, player_id, target_id, cookies.

### Causa probable del offline
- El WS /ws/home no se mantiene. Solo 7 WS-CONNECT a /ws/home en las 4 capturas. Hay 234 WS-ERROR "remote party closed the WebSocket connection without completing the close handshake" (86/83/36/29 por archivo).
- Patron: el socket cae 3-10 ms despues de cada envio. Ej.: GetClientStatus 930 en LOG_NET.txt:97, error en :99 (+9 ms). PM 954 en :1003, error en :1005. SyncTime 910 en :1156, error en :1160. Tras cada caida: WS-STATE AppWebSocket -> WSReconnecting (6 veces), reconexion 5-10 s despues.
- Keepalive 930: 94 envios WS-OUT, solo 41 respuestas WS-IN con type 930 (ej. LOG_NET.txt:312, len=96). El servidor a veces contesta, pero la sesion se corta al enviar.
- Sin /ws/home el servidor no puede empujar 951/952 ni 955. Por eso el amigo ve OFFLINE.
- Hook: net_full_logger.js:236-246 (hookOne) siempre ejecuta callOrig tras el before, y el before va en try/catch. Es solo logging: no hay return, replace ni bloqueo. Los [ERR] "WebSocket.SendAsync#1 before: TypeError: cannot read property class of null" (226 en total) son fallos del logger; el envio sigue (WS-OUT aparece y el frame sale). Conclusion: el hook NO bloquea ni altera mensajes; no se demuestra que sea la causa, pero mete ruido en cada envio. Para aislarlo, capturar sin hook.
- Hipotesis no verificada: cierre TCP sin close frame del servidor o proxy, o frame saliente invalido. Los logs no lo distinguen.

### 1. Types WS (conteo aproximado, grep "type":N en lineas WS-IN/WS-OUT)
Nombres segun WSMessageType (analysis\m0\dumps\6.0.6\dump.cs:36754-36852; SendEmoticon=3020 en dump.cs:36852).

| type | nombre | dir | conteo | evidencia |
|---|---|---|---|---|
| 930 | GetClientStatus | OUT 94 / IN 41 | keepalive | LOG_NET.txt:97, :312 |
| 910 | SyncTime | OUT 25 | sala | LOG_NET.txt:1156 |
| 939 | ServerPostAppHint | IN 5 | | LOG_NET.txt:248 |
| 940 | RequestAppHint | OUT 6 | | |
| 950 | FriendSendGameInvite | OUT 23 | invitacion | LOG_NET.txt:1152 |
| 951/952 | FriendReceiveGameInvite / Reply | IN 0 | no llegan | |
| 954 | PrivateMessage | OUT 30 | emojis (sticker) | LOG_NET.txt:1003 |
| 955 | PrivateMessageResponse | IN 0 | | |
| 1010 | PlayerJoin | IN 5 | | |
| 1070 | RoomDismiss | IN 3 | | |
| 1102/1103 | RoomDecorating/Decorated | OUT 3/3 | | |
| 1104 | RoomDecorSaved | IN 7 | | |
| 1140 | PlayerEnterPrepare | OUT 46 | | LOG_NET.txt:1181 |
| 1 | CommonAck | IN 39 | | LOG_NET.txt:1145 |
| 0, 2 | sin nombre en el enum WS (probablemente campos de payload o UDP_TYPES) | IN 24/12 | no concluyente | |
| 3020 SendEmoticon | | 0 | no aparece en ningun log | |
| 3022 | | 0 | no aparece | |
Ausentes: 1046, 1080, 1081, 1220, 1221.

### 2. Emoji (no es 3020: viaja como PrivateMessage 954 con payload emoticon)
Envio LOG_NET.txt:1003 (WS-OUT ws#1, len=689), sanitizado:
{"client_id":"<redacted>","auid":"<redacted>","ts":1796197839653,"type":954,"payload":{"target_id":"<redacted>","type":1,"emoticon":{"eid":"sticker_jerry_6","cover":{"uri":"mtools/beatmusic/image/sticker_jerry6.png","urls":["http://cdn.makeawesomeapps.com/mtools/beatmusic/image/sticker_jerry6.png"]},"state":0,"asset":{"android":{"url":"http://cdn.makeawesomeapps.com/mtools/beatmusic/animation/android_sticker_jerry6","md5":"634178a558783c82784c141c48063014"},"iphone":{"url":".../ios_sticker_jerry6","md5":"3f75155fd5793d9594d6e532369aaa23"}},"used_ts":1796197839640},"__season_id__":0},"need_ack":false}
- Otro envio: LOG_NET.txt:1008 (eid sticker_pinkie_5, state 1). Total 30 envios 954.
- Respuesta 955 o ACK: ninguna en WS-IN. El socket cae en :1005 (+3 ms).
- Lista de emoticonos: GET /beatmusic/emoticon/list (15 veces); POST /beatmusic/emoticon/sync (5; LOG_NET.txt:1231 out, :1233 in).

### 3. Invitacion (950/951/952)
- Envio real LOG_NET.txt:1152 (WS-OUT ws#1, len=224), sanitizado:
{"client_id":"<redacted>","auid":"<redacted>","ts":1796197894398,"type":950,"payload":{"player_id":"<redacted>","app_location":5,"game_location":1,"token":"<redacted>","refer_type":1},"need_ack":true}
- Se repite 23 veces (LOG_NET.txt:1258, :1265...), siempre need_ack true.
- Respuesta: ninguna. No hay 951, 952 ni CommonAck tras el 950. Cada envio cae con WS-ERROR en pocos ms. No hay error HTTP ni WS explicito.
- Razon probable: el envio sale por un socket que se cae; el servidor no confirma y el amigo no recibe 951 porque su home tambien estaba caido (OFFLINE).

### 4. Private Room
Los bodies POST no se decodifican (body=(NativeArray<byte>, sin decodificar), ej. LOG_NET.txt:1139): no hay bodies de request. Si hay query y respuestas.
- POST /beatmusic/battle/room/create: LOG_NET.txt:1139 (OUT) / :1140 (IN, len=858):
{"status":1,"data":{"room":{"id":"<room>","battle_id":1,"utoken":"<room>_1","stage_type":1,"rank":800,"players":[null,null],"decors":[{"did":"bg_bonedoggle","type":1,"locations":[{"location":5,"anchor":[0.5,0.5]}],"title":"Snowfield","depth":3,"icon":{...},"animation":{"url":"http://cdn.makeawesomeapps.com/mtools/beatmusic/animation/android_bg_room_bonedoggle_fix2","md5":"615972d38f64ca2ec168aeb1a6d81b4a"}}]},"socket_info":{"udp_host":"la1.udp.makeawesomeapps.com","udp_port":5566,"sync_timeout":3000,"udp_server":{"host":"la1.udp.makeawesomeapps.com","ip":"<ip>","port":5566},"ws_url":"wss://api.makeawesomeapps.com/ws/room?ws_id=<room>_<auid>&room_type=private&type=private"}}}
- GET /beatmusic/battle/room/config?room_id=<room>: LOG_NET.txt:1184 (OUT) / :1185 (IN, len=13776): lista de decors (ptype, decor.did p.ej. effect_rain2, locations, title, anchor).
- POST /beatmusic/battle/room/config: 7 veces (LOG_NET2.txt:2144, 2179, 2219, 2222, 2250, 2263, 2270). Respuesta no revisada en detalle.
- POST /beatmusic/battle/room/join: LOG_NET2.txt:2066 (OUT) / :2067 (IN): {"status":1,"err_code":42,"message":"La sala se ha disuelto"}. Solo 2 joins.
- POST /beatmusic/battle/room/quit: LOG_NET.txt:1232 / :1234: {"status":1,"data":{}}. 2 quits (LOG_NET2.txt:2286/2287).
- WS sala: wss://api.makeawesomeapps.com/ws/room?ws_id=<room>_<auid>&room_type=private&type=private&appid=... (LOG_NET.txt:1142-1143; LOG_NET2.txt:2073 ws#2; :2280 ws#3).
- Secuencia ws#2 (LOG_NET.txt:1145-1239): IN 1 (ack) -> OUT 910 SyncTime x5 (cada uno con WS-ERROR) -> OUT 1140 -> OUT 1102 -> IN 930 -> OUT 930 -> OUT 1140 -> OUT 1103 -> OUT 1140 -> WS-CLOSE :1239 (+658 ms). Mismo patron en LOG_NET2.txt:2076-2180.
- ws#3/ws#4 de sala: "Unable to connect to the remote server" (LOG_NET.txt:1345, code 1006), luego reconexion.

### 5. Handshake /ws/home (nombres de parametros, sin valores)
wss://api.makeawesomeapps.com/ws/home? (LOG_NET.txt:88-89) con: appid, appname, v, langes, phonetype, model, device_type, osn, osv, channel, build, resolution, install_id, afuid, aasqid, idfa, lts, vip, ts, auid, unique_device_id, jms, ab_flag, extra_blood, API_HOST, WEBSOCKET_HOST, fast_ad_disable, waterfall_ad_delay, launch_daily_song_window, configuration_minimum_fetch_interval, dense_enable, dense_default, open_ad_enable, open_ad_min_launch_count, open_ad_min_install_duration, open_ad_min_show_interval, open_ad_min_back_duration, open_ad_max_wait_duration, play_touch_style, free_song_policy, can_buy_pass, ac, timezone.
Cabeceras del handshake no se loguean (solo WS-NEW/WS-CONNECT). Las cabeceras HTTP llevan cookie de sesion (no copiada). Los ws de sala anaden ws_id, room_type, type.

### 6. Endpoints HTTP fuera de docs/network-contracts.md
network-contracts.md tiene 40 lineas y no cubre room, emoticon, friend, etc.; casi todo lo siguiente es nuevo para ese doc (dominio api.makeawesomeapps.com).
- Sala: POST /beatmusic/battle/room/create, /join, /config, /quit; GET /beatmusic/battle/room/config.
- Social: GET /beatmusic/friend/list, /friend/pending, /friend/search; POST /beatmusic/friend/apply, /favorite/add, /favorite/delete; GET /beatmusic/guild/detail, /guild/intro.
- Emoticonos: GET /beatmusic/emoticon/list; POST /beatmusic/emoticon/sync.
- Battle/season/mailbox: GET /beatmusic/battle/season, /battle/mailbox/mail, /battle/worldboss/leaderboard, /battle/worldboss/leaderboard/guild, /task/battle, /task/period/list; POST /beatmusic/battle/item/operation, /battle/reward, /task/battle/exchange, /task/battle/reward, /task/period/reward, /result/report, /result/reward.
- Usuario/tienda/roles/stages: GET /beatmusic/user/wealth, /user/profile/v2, /user/box/list, /adventure/info, /gamepad/list, /shop/goods, /role/collection, /role/own, /stage/free, /stage/info, /stage/list, /story/list; POST /beatmusic/role/action, /role/config, /shop/goods/lottery, /shop/goods/purchase, /stage/unlocking.
- Comunes: GET /app_config, /app_config/advertise, /app_config/dynamic, /common/init/config, /common/prompt, /common/time/sync; POST /common/push/token, /service/log/event.
- CDN (no API): GET cdn.makeawesomeapps.com/mtools/beatmusic/role/*.png.

Limitaciones: sin bodies POST (NativeArray sin decodificar), sin cabeceras del handshake WS, UDP no revisado en esta seccion. Lista completa de rutas: 63 URL distintas (sort -u de HTTP-OUT).

## Frida v2 (2-dic)
Fuente: uploads/logs_frida_v2/LOG_NET_v2.txt (15 MB), LOG_NET_v3.txt (10.5 MB), LOG_NET_v4.txt (12.7 MB). Hook: tools/frida/net_full_logger_v2.js. Redactado: token, utoken, auid, client_id, player_id, cookies, ids de dispositivo.

### 1. Recuento de etiquetas (v2 / v3 / v4)
- UDP-WIRE-OUT 8569 / 436 / 15927; UDP-WIRE-IN 3677 / 20 / 1988; UDP-OUT-WIRE 3449 / 0 / 7036; UDP-IN 2737 / 0 / 0.
- WS-OUT 175 / 74 / 245; WS-IN 193 / 55 / 194; WS-MODEL-OUT 175 / 74 / 392.
- HTTP-OUT 180 / 310 / 563; HTTP-IN 65 / 109 / 126; HTTP-IN-BIN 86 / 157 / 360; HTTP-CODE 98 / 162 / 406; HTTP-RESP-HDR 43 / 53 / 600.
- WS-STATE 6 / 16 / 16; WS-NEW 2 / 5 / 4; WS-CONNECT 2 / 5 / 4; WS-CLOSE 1 / 4 / 4; WS-CLOSE-REQ 1 / 4 / 4.
- HOOK-FAIL 1 en las tres (FILE_LOG: No such file, linea 2): el log de fichero no se escribe, solo consola. HOOK 43 en cada una.
- WS-ERROR: v1 tenia 234 (caida 3-10 ms tras cada envio). En v2 y v4 hay 0. En v3 hay 1 (LOG_NET_v3.txt:800, ws#2 "Unable to connect to the remote server", cierre 1006 en :801, al conectar ws/room type=match). Ya no cae la sesion al enviar.
- HTTP-ERR: 2 en v4 (LOG_NET_v4.txt:26852 y :26884, "Request aborted" en un PNG de rol de CDN). No es API.

### 2. Bodies HTTP (POST; body inline en la linea HTTP-OUT como body=(len=N) {...})
Query comun omitida (appid, v=7.7.7, device, install_id, afuid, ts, auid...). Todos los POST llevan client_id en el body.
- POST /beatmusic/battle/room/create (v2:316, v3:1272): body {"client_id":<redacted>,"season_id":28} (len=63). Respuesta (v3:1273, len=858): {"status":1,"data":{"room":{"id":"GUYKV6","battle_id":1,"utoken":"<redacted>_1","stage_type":1,"rank":800,"players":[null,null],"decors":[{"did":"bg_bonedoggle","type":1,"locations":[{"location":5,"anchor":[0.5,0.5]}],"title":"Snowfield","depth":3,"icon":{...},"animation":{"url":".../animation/android_bg_room_bonedoggle_fix2","md5":"..."}}]},"socket_info":{"udp_host":"la1.udp.makeawesomeapps.com","udp_port":5566,"sync_timeout":3000,"udp_server":{"host":"la1.udp.makeawesomeapps.com","ip":"165.154.135.58","port":5566},"ws_url":"wss://api.makeawesomeapps.com/ws/room?..."}}}
- POST /beatmusic/battle/room/config (v2:557, :560): body {"client_id":<redacted>,"type":0,"dids":["bg_timorous"],"room_id":"JKNTDC"}; luego dids:["bg_bonedoggle"]. Respuesta {"status":1,"data":{"result":0}}. Cambia la decoracion (fondo) de la sala; type 0 = decor.
- POST /beatmusic/battle/room/quit (v2:19286, v3:1327): body {"client_id":..,"room_id":"GUYKV6","is_invite":false}. Respuesta {"status":1,"data":{}}.
- POST /beatmusic/battle/match/action (v3:797, :848, :999): body {"client_id":..,"type":2,"action_type":1,"room_id":null}. Respuesta {"status":1,"data":{}}.
- GET /beatmusic/battle/match/v2 (v3:777, :823, :914; v4:27025): sin body. Emparejamiento publico.
- POST /beatmusic/battle/worldboss/match (v2:45): body no extraido en este resumen.
- POST /beatmusic/friend/apply (v4:24540): body {"client_id":..,"player_id":<redacted>,"refer":7,"extra":{"app_location":8,"game_location":4,"room_id":"wgFJ6KXC","battle_id":1},"immediate":true}. Respuesta {"status":1,"data":{}}.
- POST /beatmusic/emoticon/sync (8 veces: v2:695, :18451, :19285, :19500; v3:1326; v4:24550): body {"client_id":..,"items":[{"eid":"sticker_redim_3","cover":{"uri":"mtools/beatmusic/image/sticker_redimpostor_3.png","urls":[...]},"state":1,"asset":{"android":{"url":"...animation/android_...","md5":".."},"iphone":{...}}}]}. Respuesta {"status":1,"data":{}}.
- GET /beatmusic/emoticon/list (26), GET /beatmusic/friend/list (19, se repite cada ~5 s en v3:600..1529).
- Otros POST: /service/log/event (12), /beatmusic/role/config (4), /beatmusic/user/profile/v2 (4), /common/push/token (3).

### 3. Invitacion (950)
- OUT WS-OUT ws#1 v2:504 (t=31572 ms): {"client_id":..,"auid":..,"ts":1796199637321,"type":950,"payload":{"player_id":<redacted>,"app_location":5,"game_location":1,"token":<redacted>,"refer_type":1},"need_ack":true}. Repetido en v3:1298.
- Respuesta inmediata: WS-IN ws#1 v2:505 {"token":"","type":1,...,"payload":{"request_type":950}}: es el ACK generico (type 1) que referencia 950. Igual en v3:1300.
- NO aparece 951 ni 952 en ninguna de las 3 capturas (grep "type":951|952 = 0). Tras el ACK siguen HTTP GET friend/list y WS-OUT 910 (SyncTime). El 951 lo recibe el otro jugador, que no esta en este hook.

### 4. Sala privada (ws/room) y partida
- URL privada (v3:1277): wss://api.makeawesomeapps.com/ws/room?ws_id=<redacted>&room_type=private&type=private&appid=...; publica: ...ws/room?ws_id=<redacted>&type=match&room_type=match&... (v2:780, v3:826, v3:917).
- Secuencia observada en sala JKNTDC (v2:402-870). IN = servidor, OUT = cliente:
  - IN 1140: estado completo de sala (payload.room con players[]: location, status, duty, user; 4-15 KB). OUT 1140 (v2:401): payload {"battle_id":1,"extra":{"sync_time":..,"sync_time_success":true},"status":0}.
  - IN 1010, IN 3020 (emoticon de otro jugador, payload.room + emoticon), IN 1036 (status por jugador).
  - OUT 1036 (v2:603): {"battle_id":1,"status":2,"udp_info":{"107.150.101.51":[108,149,154,100,89]}}; luego status 3 (v2:609). Aviso de UDP y de listo.
  - OUT 1100 {"battle_id":1,"rank":550|600,"status":0}; OUT 1102 y 1103 {"battle_id":1,"status":0}. IN 1100/1102/1103/1104/1107 = rank y estado del rival.
  - IN 1040 (v2:745, 17 KB): stage_info {"stage":{"aid":"8rZ","sid":"wab","cover":{...}}} = carga de la cancion.
  - OUT 1150 (v2:749) {"battle_id":1,"extra":{"sync_time":..,"sync_time_success":true},"status":0}; IN 1150 con stage_info (v2:755).
  - OUT 1041 {"battle_id":1,"loading_progress":5|15|20|35|50|60|70|80|85,"status":0} (v2:761..896). IN 1041 del rival con el mismo campo.
  - IN 1130/1131 (v2:18376..18429). OUT 1130 (v2:18339, len=1588): {"battle_id":1,"result":{"client_id":..,"sid":"wab","aid":"8rZ","progress":100,"score":4972,"full_score":5000,"interrupt_score":4972.461,...}}. IN 1131 (v4:23909): event_detail.scores[] {score, perfect, great, good, miss, rank, player_id}.
  - OUT 958 {"target_id":"<redacted>","sub_ids":["P0000003","<redacted>"]} seguido de IN 959 con payload.source.user (v2:18472-18474, v4:24508+). No clasificado con seguridad.
  - Partida publica: OUT 920 {"udp_info":{"165.154.135.58":[75,83,84,100,84]},"match_elapsed":1638} (v3:846); IN 920 {"room":{},"event_detail":{}} (v3:847). Fin: OUT 974 {"payload":{"type":3},"need_ack":true} (v3:1420).
- Inicio de partida: IN 1040 -> OUT 1150 -> IN 1150 -> OUT 1041 (progreso de carga) -> IN 1036 status 3 -> juego por UDP -> OUT 1130 -> IN 1131.

### 5. UDP
- Hosts: udp_hosts ["la1.udp.makeawesomeapps.com"], udp_port 5566, udp_timeout 200, sync_timeout 3000 (room/create). IPs: 165.154.135.58 (udp_server), 107.150.101.51 (UDP-NEW, v4), 152.32.145.144, 152.32.205.160, 118.194.228.110 (udp_info de OUT 920, v2:19359, :19436). Puerto siempre 5566.
- Datagrama: sin cabecera de longitud, cuerpo tipo protobuf (varint/len-delimited). Decodificado a mano (inferencia, sin .proto):
  - OUT wire 21 B, PING (UDP-WIRE-OUT fd=158, v3:47): 08 01 | 20 02 | 28 b9e4a5afa334 | 52 08 <playerId>. Campo1=AbsId 1, campo4=Type 2 (PING), campo5=ts, campo10=playerId. IN eco identico (UDP-WIRE-IN fd=158 <- 165.154.135.58:5566, v3:52). 08 02 20 02... = AbsId 2 (v3:53, v3:59).
  - OUT wire 54 B (UDP-OUT-WIRE, v2:187): 08 01 | 12 0a "wgFJ6KXC_1" | 28 d4b2a8afa334 | 32 13 08 a4 04 10 01 18 0a 20 ac 02 28 64 30 88 27 38 05 40 1e 3a 00 | 52 08 <playerId>. Campo2=Token "<sala>_1", campo6=mensaje anidado (posible accion/HIT), campo10=playerId. v2:197 = AbsId 2, mismo cuerpo.
  - IN managed (UDP-IN, v2:801): UDPPacket{AbsId=5, Token="JKNTDC_1", Type=6, Ts=..., ...} -> type 6 = NET_INFO (etiqueta del hook; UDP_TYPES: 0 KEEP_ALIVE, 1 HIT_ACTIONS, 2 PING, 3 SCORE_SYNC, 4 COIN_SYNC, 5 GLOBAL_MESSAGE_SYNC, 6 NET_INFO).
  - Correlacion: el wire no trae el tipo managed; UDP-OUT managed = 0 en las 3 capturas. Tamanos frecuentes: 36 B (386 veces, async=1), 72 B (296), 110 B (290), 58 B (190). Familias de paquete de partida sin decodificar del todo.

### 6. Emoji (954 / 955)
- OUT WS-OUT ws#1 (v2:19481, :19483, :19487, :19494), len=708: {"client_id":..,"auid":..,"ts":1796200134406,"type":954,"payload":{"target_id":"<redacted>","type":1,"emoticon":{"eid":"sticker_amy_love","cover":{"uri":"mtools/beatmusic/image/sticker_amy_love.png","urls":[...]},"state":0,"asset":{"android":{"url":"http://cdn.../animation/android_sticker_amy_love_1016","md5":"291710a8..."},"iphone":{"url":"...ios_sticker_amy_love_1016","md5":"e2d092db..."}},"used_ts":1796200134405},"__season_id__":0},"need_ack":false}. type 1 = privado (target = jugador).
- IN 955 (v2:19488, :19491), len=5279: {"token":"","type":955,"auid":..,"client_id":..,"payload":{"source":{"user":{"auid":..,"screen_name":"<redacted>","player_id":..,"region":"pe","battle_bfs":[{"rid":"bf_s12_knife_jerry","type":0,"rarity":5,"title":"Jerry as BF",...}],...}},...}}. Los campos exactos del emoticon en el 955 no se extrajeron completos.
- Emoticon en sala (3020): OUT v2:515 (len=717); IN 3020 con payload.room (9.9 KB) y player_id del emisor (v2:516). Eids vistos: sticker_amy_love, sticker_jerry_6, sticker_redimpostor_3, sticker_pinkie_5.

### 7. Pantallas: app_location / game_location / is_ad_showing (extra pedido)
Enum en dump.cs 6.0.6 (C:\Users\elpri\Downloads\BB_PC\analysis\m0\dumps\6.0.6\dump.cs:173658 AppLocation; :173683 GameLocation):
- AppLocation: TabCustom=-5, TabShop=-4, TabBattle=-3, TabAdventure=-2, TabMain=-1, MainFree=1, MainStory=2, Adventure=3, VSBattle=4, VSPrivateRoom=5, VSArena=6, VSBossFight=7, VSWorldBoss=8, TeamVS=9, RoleChallenge=10, BeingSummoned=11, GuildGodSlaying=12, Trial=13.
- GameLocation: Prepare=1, Loading=2, PlayRoom=3, PlayRoomResult=4, Match=5.
Valores vistos (conteo v2+v3+v4; via = mensaje que lo llevaba; pantalla = inferida):

| app | game | ad | veces | via | pantalla (inferida) |
|---|---|---|---|---|---|
| 1 MainFree | 3 PlayRoom | false | 7 | 930 | menu free, jugando |
| 1 MainFree | 4 Result | true | 5 | 930 | resultado con anuncio |
| 1 MainFree | 2 Loading | false | 2 | 930 | carga |
| 4 VSBattle | 1 Prepare / 2 Loading / 3 PlayRoom | false | 4 / 25 / 4 | 930 | VS batalla |
| 5 VSPrivateRoom | 1 Prepare | false | 17 | 930, 950 | sala privada, preparacion (la invitacion 950 va con app5/game1) |
| 5 VSPrivateRoom | 2 Loading | false | 4 | 930 | sala privada, carga |
| 5 VSPrivateRoom | 3 PlayRoom | false | 48 | 930 | sala privada, partida |
| 5 VSPrivateRoom | 4 Result | true / false | 18 / 4 | 930 | sala privada, resultado |
| 8 VSWorldBoss | 1 / 2 / 3 / 4 / 5 Match | false | 4 / 4 / 86 / 5 / 8 | 930, 1000, 1032 | worldboss/match (mayoria de v2) |
| 11 BeingSummoned | 1 Prepare | false | 5 | 930 | invocacion |
| 12 GuildGodSlaying | 1 Prepare | false | 7 (+4 via 1036) | 930, 1036 | guild god slaying |
| 13 Trial | 1 / 2 / 3 / 4 | false | 4 / 1 / 4 / 2 | 930 | prueba |

- is_ad_showing: true solo en game 4 Result (app 1 y app 5) y 5/4; en el resto false. El campo aparece en 930 (317 false, 25 true) y no en 1000/1032/1036.
- Invitacion (950) va con app 5 / game 1 (sala privada preparacion). friend/apply (HTTP) lleva app 8 / game 4 en el body.
- Limite: la asignacion pantalla <-> valor es inferencia de correlacion temporal, no verificada en Ghidra (BaseWebSocket / GetClientStatus). Para el port hay que confirmarla en la capa de envio.

### Pendientes / limites
- Sin 951/952 en las capturas: el receptor de la invitacion no esta en este hook.
- UDP decodificado a mano; falta el .proto (UDPPacket en dump.cs 6.0.6).
- HOOK-FAIL FILE_LOG en las 3 capturas: el log de fichero del hook no funciona; se analizo sobre la salida de consola.

## Índice de lo grabado en logs_frida_v2 (usuario, 2-dic)
Contenido de LOG_NET_v2/v3/v4 según el usuario, para explorar más adelante:
- **Partidas y modos:** worldboss/superboss (también el worldboss de clan) y batalla en línea (el emparejamiento rápido usa sobre todo replays de jugadores).
- **Pantallas:** leaderboard y misiones.
- **Cambios de perfil:** accesorio, nombre, nameframe y entry effect.
- **Clan:** creación de una sala de "god slay".
- **Sala privada:** cambio de skin dentro de la sala.
3v3 y BossFight estaban cerrados, así que no hay datos de esos modos.
