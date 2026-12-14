# BossFight real (13-dic) - ruta WS real de la partida

Evidencia: uploads\Logs_frida_V4\LOG_NET_udp_V4_2.txt (#1204 IN 1040 ... #2470 IN 1180). Solo se simulo con BBPC_BOSS_SIM; NO se lanzo 1032 real.

## Hallazgos del log (cambian el encargo)
- BossFight NO usa UDP de golpes: el IN 1040 no trae udp_server (solo ping_config{ip,interval}); los paquetes UDP de 64 B (08 00 4e ae ... 'X') son ICMP echo a ping_config.ip cada 1 s (LatencyWatcher). Los otros 2 jugadores son registros (hit_type 1) bajados con GET battle/process/resource/v2?season_id&process_ids=a,b (#1251). Por eso NO hay phase_score ni pk_results (eso es de sala privada/1v1).
- El token del envelope WS cambia: tras IN 1040 todos los OUT (1000, 1041, 930, 1130, 1132, 1180) llevan token = room.id del 1040 (sala de batalla, b4MKNYC); con IN 1180 vuelve la sala de espera (b7X4G3E).

## Ruta real implementada (solo con BBPC_BOSS_MATCH_REAL=1 en Development Build)
1032 (ya estaba) -> IN 1 ack -> busqueda -> IN 1040 -> RealStart: token = sala de batalla, OUT 1000 loc 2 (+930 home), GET process/resource/v2 en paralelo, carga con OUT 1041 {loading_progress,battle_id} cada +5 %, OUT 1041 100 con client_offset y need_ack, espera IN 1042 (timeout 90 s), OUT 1000 loc 3, partida (misma de la sim) -> OUT 1130 need_ack (payload copiado de #2402: pass/total/combo 0, play_type 0, battle.result 0, room{room_id,battle_id,duty}, rank_info 4 campos, max_rank_info 6, c_count) -> ack IN 1 -> OUT 1132 + reenvio a 3 s -> IN 1131 (timeout 60 s) -> OUT 1000 loc 4 -> RoomEnd -> OK -> OUT 1180 need_ack -> IN 1180 -> token de espera -> Prepare (+ recompensa por battle/reward como antes).
Salidas de error (sin cuelgue): 1221, WS cerrado, carga fallida/>240 s, sin 1042/1131/1180 en el plazo, 1040 sin jugador propio, jugador cierra la partida -> RealAbort: restaura token, OUT 1000 loc 1 y vuelve a Prepare.
Archivos: RecoveredBossFightBattle.cs (modo real), RecoveredBossFight.cs (despacho IN 1040/1180/1042/1131/1221, RealAbort/RealNext; ya no pisa lastPlayers con salas de otro id), RecoveredRoomSocket.cs (SetRoomToken).
Con el flag apagado: 1032/1034 siguen en dry-run (SendUnverified), nunca llega IN 1040; la sim (BBPC_BOSS_SIM) no cambia (todas las ramas nuevas cuelgan de `real`).

## No portado / riesgos (honesto)
- POST battle/process/report (#2441, gzip 16 KB, tras el 1131): no se envia (cuerpo gzip no decodificado aqui); el servidor da el resultado y recompensa por el 1130, pero no queda tu registro para que otros lo repitan.
- Emojis en partida (3020) y el ICMP de latencia: no enviados.
- Si abandonas la cancion a medias, se vuelve a Prepare sin informar al servidor (no hay captura de ese OUT): puede quedar la sala de batalla colgada hasta timeout del servidor.
- Rival "bolas moradas", animaciones de carga, ShowSummonReward (reward type 12): igual que en la sim.
- Todo lo de la fase real (1041/1130/1132/1180 reales) NO esta verificado contra el servidor: la validacion es la prueba del usuario.

## Instrucciones para el usuario (PowerShell)
```
cd C:\Users\elpri\Downloads\BB_PC\Builds\claude-latest
$env:BBPC_BOSS_MATCH_REAL = "1"
.\BB_PC.exe
```
(Es una Development Build: sin eso el flag no actua. BBPC_BOSS_REWARD_REAL no hace falta: sin -bbpc-driver la recompensa ya es real.) Entrar a VS > BossFight, pulsar Battle; esperar emparejamiento con 2 jugadores reales (~3 min en el log) y jugar.
Si falla, Player.log en %USERPROFILE%\AppData\LocalLow\DefaultCompany\BB_PC\Player.log; buscar `[BBPC.Boss]`, `[BBPC.BossBattle]` (REAL ...), `[BBPC.RoomWS]` ("OUT descartado" = WS cerrado) y `REAL abortada: <motivo>`. Mensajes WS crudos en el mismo directorio: bossfight_ws.log.

## 3v3 (TeamVs): PENDIENTE, sin evidencia
En V4/V4_2 solo hay teamvs/match + 1032 + 1034 (cancelaciones), nunca un IN 1040 de 3v3; uploads\3v3 son solo fotos. No hay contrato real de la partida 3v3 (UDP si/no, 1130, 1131), asi que no se implementa sin inventar. Hoy: RecoveredTeamVsMatch/Battle siguen en dry-run (sim). Necesario: una captura Frida de una 3v3 completa (1040 -> 1131).

## Parte 2 (13-dic noche): invitaciones BossFight
- 950 (invitar): con BBPC_BOSS_MATCH_REAL=1 ya NO es dry-run (RecoveredBossFight -> OpenGameInvitation(dry=!flag)); formato = SendFriendGameInvite (player_id, app_location 7, game_location, token = room.id, refer_type 1), el mismo que el 950 grabado de sala privada (LOG_NET v1: no hay 950 de BossFight grabado; sin flag sigue dry-run).
- Aceptar 951 con app_location=7 (el IN llegaba: Player.log "951 invitacion recibida app_location=7"): antes enviaba 952 y luego llamaba room/join de SALA PRIVADA (equivocado). Ahora, con el flag, POST bossfight/join {client_id, season_id, room_id=token} (Ghidra BossFightManager.TryPostJoinGameRoomRequest 0x29886F4) y monta Prepare con la respuesta igual que create (RecoveredBossFight.OpenJoin). Sin flag: log dry-run. El 952 se sigue enviando como antes.
- No verificado: is_invite del quit tras unirse (se deja false), marco de dificultad (ver abajo).
- Marco "Insane" vs "Nightmare": no localizado. El stage del boss llega con difficulty=5, difficulty_v2=7 y el port usa v2 -> dif=7 (Nightmare) en HUD y DifficultyText; Ghidra StageMetaModel.CurrentDifficulty coincide. En loading (BossInfoComponent) el original solo pone texto/sombra, sin marco; el BorderImage solo existe en RoomEnd (animator Omega). Falta saber en que pantalla lo ve el usuario.

## Parte 3 - primera partida real (entrega 1)
- Score: original BossFightMatchResult.AddPlayerScore (0x2C01E78) acumula con suelo 0 y techo maxScore (miss SI resta, pero nunca baja de 0). Aplicado en HUD (propio y registros) y en el 1130 (score = acumulado propio, no la formula lineal).
- process/resource/v2: el servidor devuelve {"processes":...} sin status; RecoveredServiceClient.Get lo rechazaba (status 0). Ahora se acepta para esa ruta. Compañeros = registros reproducidos; no se espera UDP/score de nadie.
- Abort: ahora cierra el PlayRoom (ReturnToMenu) antes de volver a Prepare. Foco: SetVsMode(true) ya desactiva la pausa por foco.
- Pendiente (entrega 2): YOU verde, badge 1, plataformas, skins dobles en Prepare, emoticonos.
