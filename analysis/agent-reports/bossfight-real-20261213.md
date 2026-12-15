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

## Parte 4 - visual de la partida + cambios de prioridad (SIN compilar/probar la 2a tanda)
- Hecho en codigo (1a tanda compilo OK; 2a tanda NO compilada: la build fallo con "script class layout incompatible", otra Unity.exe abierta): YOU verde (Color 0,1,0,1; resto blanco, PlayerScoreCell.RefreshName 0x2C30AE8); medalla de rango escala 1/0,9/0,8 (NameRankInfo.RefreshRank 0x2B07D9C); skins dobles: se limpian hijos con SpriteRenderer de la ranura antes de instanciar (RecoveredBossFight.LoadRoles).
- Jugador propio duplicado: causa real = la sala 1040 trae 2 jugadores con hit_type 2 (RyoBtw y Senpai436017) y el ultimo ganaba (self#1 = otro). Ahora se identifica por auid (RecoveredBossFightBattle.Setup).
- Pausa online: Pause() no hace nada en VsMode, boton oculto (Overlays.NoPause); clics muertos al minimizar: WindowsLaneInput.OnApplicationFocus ponia Reading=false y nunca volvia; con KeepReadingOnFocus (SetVsMode) se restaura.
- FIGHT: ArenaTransition ya estaba en entrada y tras 1131; anadido al StartMatch (Matching->Loading, Ghidra WSMessageHandler.StartMatch 0x2C139D8) y a la salida (Leave, BossFightManager.DisconnectAndReturnTab 0x2975214).
- Emoticonos: el original usa newType=1 (ctor) = PopupWindow con DOScale Y 0->1.66 y pivote (0.5,-0.1), Angle abajo: abre hacia arriba. Sin evidencia de apertura lateral; sin cambio. Plataformas: RoleDecorContainer.CheckSkateboardActive solo en IsInOnlineVSPlayMode/IsInTeamVSMode: no BossFight; sin cambio.
- 1221: 1130 nuestro 936 B vs real 954 B, misma estructura de campos; sin diferencia estructural. El 1130 de run2 reportaba score=151 con 555 miss (sin botplay) y self erroneo (Senpai). Pendiente de probar real (NO ejecutado: bloqueado por permisos; se anadio log del cuerpo completo del 1130). Driver: pasos bossopen / bossclick <Boton>.

## Parte 5 - sala con invitacion (port invitado / host)
- Diagnostico (run2 bossfight_ws.log/Player.log): bA3NTDY ERA la sala del movil (ws 409: movil duty1; 416: 1032 del movil). El join (SetRoomToken) iba bien y el servidor acepto el 1036 status 2 del port (ws 415). Causa real: Player.log 7989 "IN 1040 recibido con el flag apagado: ignorado" -> el invitado no tenia matchReal y nunca entraba; los 1036 siguientes dan "game status wrong" y el 1111 "opponent left". b47EUMX es la sala propia del port tras el quit (14809/14995).
- IN 1036 no trae players (solo event_detail.status + auid/player_id): el port no actualizaba el estado -> boton "Ready"/"not ready" congelados. Ahora OnWs actualiza el slot y refresca (RecoveredBossFight.cs).
- Battle: faltaba el sprite de estado (Ghidra RefreshButton(host,ready) 0x26C8CAC: stateSprite[ready?0:1]); ahora anniukaishi/anniuhui (anniuhui del pack de sala privada, por analogia con BattleStatePresenter, no verificado en typetree).
- Amigo: relation==1 (Relation.Friend, FriendOrEmojiComponent.RefreshRelation 0x2D88950) -> boton desactivado + sprite haoyou (el original NO lo oculta); si no, jiahaoyou.
- Invitado + IN 1040: monta ShowMatching + RealStart sin pulsar Battle (joinRoom!=null). Pasos Dev nuevos: bossws, bossguest.
- NO verificado: la prueba con bossopen cayo en el dialogo "Bosses This Week" (falta clic en Aceptar), sin capturas utiles; ultimo edit (PaintFriend/DriverGuest/bossguest) sin compilar. Pendiente: el original quiza muestre Matching al invitado con IN 1032.

## Parte 6 - partidas reales (13-dic noche, build f33e336, BBPC_BOSS_MATCH_REAL=1, botplay)
- Driver: `bossopen; bossclick CloseButton` (cierra "Bosses This Week"; el boton se llama CloseButton) y `bossmatch` (BattleButton no se encuentra por nombre con el dialogo diario encima; bossmatch llama StartMatch). Ojo: al arrancar hay un BossRewardDialog con "Reclamar" pendiente (no pulsado).
- Partida 1 (stage Newsensical, bM9Q/ZR6z): 1040 -> 1041 -> 1042 -> 1130 (score 7000/7000, 840 perfect) -> ack -> 1132 -> IN 1131 (scores=3 rewards=3 result=2) -> RoomEnd montada, capturas: Clear!, RyoBtw 1o en verde, 7000, recompensas 50+30 gemas + reliquia. SIN 1221.
- Partida 2 (KB8O/OrLa): 1130 enviado y ack OK, pero NO llego IN 1131 en 60 s -> abort. Solo llego un IN 1050 con players[0]=null (el otro humano de la sala salio); sospecha: el servidor no cierra con un rival ausente. El original envia 1132 y reenvia a ~3 s (#2406/#2430); el port reenvia una vez. No verificado que reenviar cada 3 s lo arregle.
- Partida 3: carga fallida (conversion del stage NYOOOM: AnimatorOverrideController sin adaptador; zona MCP conversor). La 4a no se lanzo (bloqueada por permisos).
- NO verificado: OK en RoomEnd -> 1180 -> vuelta a sala (el driver no llego a pulsar OKButton en una partida con 1131); clics tras perder foco (sin prueba; solo codigo).
- Logs: archive\bossreal_20261213\run4 (Player.log, solo la carga fallida). Los logs de las partidas 1-2 se sobrescribieron al relanzar; los datos arriba salen de lo observado.

## Parte 7 - 15 dic (sim BBPC_BOSS_SIM=1 + Ghidra/log V4_2)
- 1) OK en RoomEnd -> OUT 1180 -> vuelta a Prepare: verificado en SIM (driver bossclick OKButton tras IN 1131; log "[BBPC.Boss] vuelta a Prepare tras la partida battle_id=2"; captura _mcp_data\shots\20261215_025110_4 = sala Prepare). El flujo real (RecoveredBossFightBattle.FinishEnd -> RecoveredBossFight.RealNext) usa el mismo camino; no se probo contra el servidor. Log real V4_2: OUT 1180 {battle_id:1} need_ack (#2469) -> IN 1 ack + IN 1180 con room nueva (id b7X4G3E, battle_id 2, players [null,yo,..]) (#2470) -> 930/910 con el token nuevo; el port ya hace SetRoomToken(room.id nueva).
- 2) 1132: el log real muestra el MISMO client_id enviado a t y t+3,0 s (#2406/#2430 y #3809/#3829 en otra partida); el IN 1131 llega ~0,4 s despues del reenvio en ambos casos. Ghidra: BossFightPlayerResultManager.StartReportResult envia 1130 (await ack) y luego UNA vez SendGameResultRequest(needAck=false); no hay bucle ahi ni en BaseWebSocket/BossFightWebSocket.TrySend (el reenvio no esta en Assembly-CSharp visible: capa de transporte). Sin evidencia de mas de un reenvio ni del timeout: el port ahora reenvia cada 3 s hasta IN 1131 (tope 60 s) en vez de 1 vez (RecoveredBossFightBattle.ReportReal). NO verificado que arregle el caso "compañero humano salio" (IN 1050 players[0]=null); en BossFightWSMessageHandler.HandleWSEvent (0x2C12F60) no hay caso 1050 (solo 1032/1034/1036/1040/1041/1042/1131..); el original tambien depende del servidor.
- 3) Brillo Crown: causa = escala. RankEffectController se creaba con la escala del UIParticle de VersusPanel (150). Typetree (data.unity3d level14/16/17, UIParticle.m_Scale3D): en TODAS las celdas BossFight (CorruptInfoCell*, PlayerResult*/UserInfo level16) RankEffectController = 80 y god Partical = 100. Ahora ApplyRankEffect(..., 80f) en RecoveredBossFight (sala), RecoveredBossFightBattle.FillCell (carga) y RecoveredBossFightRoomEnd. Log "[BBPC.RankFx] build effects/2 ... escala=80". Mismo error probable en WorldBoss/TeamVs/VsLoading (usan 150 por defecto; level7/9/10 = 80/100): no tocado. ApplyGodParticles (rank>=800) no se llama en BossFight (no portado).
- 4) Foco: WindowsLaneInput.KeepReadingOnFocus ya estaba (SetVsMode). Prueba real con pasos nuevos del driver `minrestore` (user32 ShowWindow minimizar/restaurar la ventana propia) y `lanestate`: ANTES del arreglo, tras minimizar/restaurar en partida SIM: Reading=True -> Reading=False (Keep=True): BUG REAL, clics muertos. Causa NO confirmada (el log nuevo muestra un solo focus=false por ciclo). Cambio en WindowsLaneInput.OnApplicationFocus (marca lost solo si Reading; limpia al volver) + log [BBPC.Input] focus=. Tras el cambio, 2 ciclos minimizar/restaurar: Reading=True (driver.log 02:56). Clics reales sobre carriles no probados (solo estado Reading). Captura carga _mcp_data\shots61215_025731_1 (BBPC_FORCE_RANK=550; el brillo Crown no se ve claramente en ella: verificacion visual de la escala 80 PENDIENTE; solo el log escala=80).

## Parte 8 - 15 dic (1050 durante la partida + escala RankChange/MasterChange)
- IN 1050 = WSMessageType.PlayerExit (dump.cs:36811). BossFightWSMessageHandler.HandleWSEvent (0x2C12F60) NO tiene caso 0x41a (solo 0x3f3/3fc/406/408/40a/410-412/42e/457/46b/4a6/4c5); ningun otro archivo BossFight referencia 1050/0x41a (si lo hacen OnlineLoadingPresenter, OnlinePreparePresenter, WorldBoss, TeamVS). Conclusion: en BossFight el original IGNORA el 1050 en partida.
- Reporte (BossFightPlayerResultManager.ReportResult 0x2C02FB4): ShowWaitingResultDialog("vs_online_waiting_battle_result") (WaitForResultDialog) ANTES de StartReportResult; sin timeout ni sustitucion por replay. Boton cancel (RefreshButton a los 10 s): b__14_0 0x2C03134 = Tracker play_end_wait_cancel, cancela WSSendCTS, BossFightManager.ExitGameRoom, ChangeLocation(-1) + ArenaTransition a la pestana de batalla.
- Port (RecoveredBossFightBattle): log + ignora 1050 (tambien en sim; RecoveredBossFight.OnWs ya reenvia a Current); muestra WaitForResultDialog al reportar (RecoveredWaitForResultDialog.Show con callback onCancel) y se descarta en ShowEnd/End; ReportReal ya no aborta a los 60 s (reenvia 1132 cada 3 s hasta 1131; solo WS cerrado o cancel => Abort, que cierra PlayRoom y vuelve a Prepare). Sim: BBPC_BOSS_SIM_HOLD=1 espera sin 1131 (prueba).
- Escala RankChange/MasterChange (typetree heavydialog5 39519b47 / lightdialog20 b46fb1ed, UIParticle.m_Scale3D): RankEffectController = 500 en ambos; god Partical de MasterChange = 350. Aplicado 500f (antes 150 por defecto). Partical god en MasterChange no se llama (ApplyGodParticles no portado).
