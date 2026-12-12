# BossFight con Frida V4 (12-dic-2026)
Evidencia: LOG_NET_udp_V4_2.txt (las fotos 05:36-05:42 cuadran con V4_2, t0 05:35:10, no con V4; V4:1917 es solo create+quit a 5 s). Copias en _mcp_data\server_replies\v4_bossfight_*.
## Opcodes (port vs original)
- 1034 RoomMatchCancel: son 2 de BossFight ({battle_id:2}, need_ack, #2523/#2554; ack IN 1034 con room.version + IN 1 request_type 1034) y 3 de TeamVS ({battle_id:0}); el inventario decia "5x BossFight". Portado en RecoveredBossFight (Cancelar de la pantalla de busqueda, Ghidra BossFightLoadingPresenter.CancelMatch 0x2BFAD20: SE_Tap, boton off, texto oculto, indicador, SendCancelMatch).
- 1000 PlayerGameLocationChange: dict de estado + token de sala; game_location 5 al buscar (#1167), 1 al cancelar (#2530), 2 al IN 1040 (#1209), 3 al IN 1042 (#1315), 4 al IN 1131 (#2440). Portado 5 y 1 (RoomSocket.SendLocation); 2/3/4 pertenecen a la partida (no portada).
- 940 RequestAppHint: sin clave payload, need_ack false, justo tras el 930 de TabBattle (-3) (V4 #823/#1989/#2547). Portado en RecoveredWebSocket.SetLocation (resp. 941 ya manejada). Es del WS home, no de BossFight.
- 1131/1040/1042: son de la partida (1040 sala de batalla con token nuevo, 1042 start_ts, 1131 scores/rewards/result/likes): sin portar, ver "Falta".
## Bugs corregidos (con evidencia)
- app_location de BossFight era 5; real 7 (AppLocation.VSBossFight, dump.cs; #1160/#1203).
- 1032: payload real = estado AppManager + udp_info + relics(solo >0) + battle_id y need_ack true (#1160/#2509); el port mandaba {battle_id,udp_info} sin need_ack y sin UI. RoomSocket.Send ahora admite needAck.
- Reward type 4: ruta real POST /beatmusic/battle/reward (no bossfight/reward), resp {"status":1,"data":{"rewards":[{"type":1,"quantity":400}]}} (#2478/#2486); sale sola ~1,3 s tras volver a la sala. Ahora real en build normal (SendVerified), dry-run con driver.
## Politica de red (RecoveredNetPolicy documentado)
1032/1034/1000/reward = SendVerified: REAL por clic en build normal, dry-run bajo -bbpc-driver (ack simulado). RIESGO: un 1032 real puede emparejar con 2 jugadores reales y IN 1040 (partida) no esta portado: usar con cuidado.
## Prueba (Dev build, sala simulada BBPC_BOSS_SIM, pasos nuevos bossmatch/bosscancel)
Logs: 1032 dry-run payload correcto -> pantalla de busqueda montada -> 1034 dry-run {battle_id:1} -> vuelta a Prepare. Capturas: _mcp_data\shots\20261212_075754_*.jpg. Build copiada a Builds\claude-latest. No probe red real.
## Diferencias que siguen (foto 05:42:34 vs captura propia)
- Falta el "?" y el glitch RGB animado y la animacion del YOU (el pack b055f16c no tiene anim.json: clips Matching/Loading sin convertir); el YOU sale a la derecha. Rol propio en MiddleCell/RoleQueue implementado, no visto (la sala simulada no trae jugadores).
- Banda "Using 10 G to summon GOD" y RelicUsageDialog (Use x3 / x10 -> 1032 con relics) sin portar: no hay pack del dialogo.
- Sala simulada muestra "Boss Assault/Wait for xxx" por datos vacios, no es regresion.
## Falta (no portado)
Partida completa: IN 1040 (#1204, 20 KB) -> 1041 progreso (#1212-1304) -> 1042 (#1310) -> UDP -> OUT 1130 (#2402) -> 1132 x2 -> IN 1131 (#2435) -> 1180 (#2469) de vuelta a la sala (battle_id 2). Fotos 05:38:06 (VS loading), 05:38:24 (HUD 3 jugadores + LifeBar), 05:41:56 (6975/6122/5567), 05:42:13 (Clear!), 05:42:18 (BOSS DEFEAT + Reclamar).
