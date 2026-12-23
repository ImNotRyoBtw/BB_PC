# VS 1v1 contra humano en vivo por UDP: original 6.1 frente al port (22-dic-2026)

Solo lectura del juego; no se ha tocado `Assets/` ni `tools/`. Nada de esto está probado en partida: son lecturas de código y de tráfico grabado.

**Cómo leer las citas**
- `6.1 0x…` = VA en `libil2cpp.so` 6.1 (desensamblado propio + `C:\Users\elpri\Downloads\BB_PC\analysis\m0\dumps\6.1`). `6.0.6 0x…` = VA del legible en `C:\Users\elpri\Downloads\TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp`. Los `.c` de `ghidra-6.1` imprimen las llamadas con +0x100000.
- Cuando solo leí la función en 6.0.6 y la doy por válida en 6.1, es porque la comparé byte a byte (enmascarando desplazamientos adrp): `AbsPlayRoomUDPManager`, `OnlineVSUDPClient` y `OnlineVSPlayRoomUDPManager` 157/157 iguales; `LatencyWatcher` y `GlobalMessageHandler` iguales; `OnlineVSPlayRoomPresenter` igual salvo `Awake` e `IsVip`. La comparación no cubre constantes cargadas por adrp. Lo de PK está leído directamente en 6.1.
- `v2:N` = línea N de `C:\Users\elpri\Downloads\BB_PC\uploads\logs_frida_v2\LOG_NET_v2.txt`.
- Líneas del port = commit `370b5e5`. **`RecoveredRoomBattle.cs` y `RecoveredPkSliders.cs` tienen cambios sin commitear de otro agente** (SwitchBF, `VsRoles`): allí las líneas van desplazadas; guiarse por el nombre del método.

## 0. Aviso sobre las fuentes

- **La única partida humana 1v1 en vivo grabada es la de v2: sala privada, 6.0.x.** No hay ningún log de un 1040 de matchmaking 1v1; todo lo de ese caso es *solo código*.
- `LOG_NET_udp_V4.txt` y los de v3 no tienen HIT_ACTIONS (solo PING). En `V4_2` los dos 1040 son BossFight (l. 1204) y 3v3 (l. 2796). En `logs_frida_v2/LOG_NET_v4.txt` es World Boss.
- El hook escribe cada envío dos veces (`(send)` y `-> conectado`): no confundir con el doble envío real, que lleva `abs_id` consecutivo.
- **`IsTransferBySimulation` vale true en TODO el matchmaking, también con rival humano.** `TryTransferBySimulation` (6.1 0x2705390) la pone a 1 al empezar (`sturh` en 0x270560C) y el 1040 solo cambia `TransferState` a 2 (`UpdateTransferBySimulationState` 0x26F70F4). Busqué borrados con cualquier forma de escritura en las clases VS: solo hay dos, al iniciar otra búsqueda (`MatchRivalAsync` 0x2A44DD0) y al abrir una sala (`PrepareRequestGameRoomInfo` 0x26F4370); ninguno durante la partida. Varias ramas de la partida dependen de ella (§5): sala privada y match con humano no se comportan igual.

## 1. Paquetes y campos de HitAction

Parámetros reales: el cliente propone `{mtu 548, redundancy 1, min_duration 10, expire 300, heartbeat 100, ping_interval 5000, batch 5, ack 30}` (v2:788) y adopta los del servidor `{548, 1, 10, 300, 1000, 10000, 5, 50}` (v2:795).

Secuencia (P1 = propio, P2 = rival; tiempo = ts del paquete − start_ts del 1042; los ceros no viajan en protobuf):

```
v2:788   -9645 OUT abs1   KEEP_ALIVE  par{...}
v2:795   -9504 IN  srv    KEEP_ALIVE  par{... hb1000 pint10000 ack50}
v2:800   -9353 IN  abs5   NET_INFO P2 state=1 ping=100     (abs6 = copia)
v2:1157  +6063 OUT abs40  HIT_ACTIONS sin mensajes (SendTestBattleMessages)
v2:1183  +7357 OUT abs44  delay6 {id1 [toque key0 off288]}                     (abs45 = copia)
v2:1189  +7388 OUT abs46  delay10 {id1 ...} {id2 [toque key1 off305]}          (abs47 = copia)
v2:1274  +8591 OUT abs70  {id12 [toque key1 off1523] [GOLPE key1 ts1500 off1524 res5 score5 combo1 ps-1]}
v2:2337 +22389 OUT abs303 {id108 [GOLPE key2 ts15301 off15317 chk1 res5 score420 combo84 ps-1]}
v2:2343 +22450 OUT abs305 {id109 [GOLPE key2 ts15301 off15383 chk2 res5 score425 combo85 ps-1]}
v2:2853 +27824 OUT abs387 {id141 [toque key3 off20753 score525] [GOLPE key3 ts20699 off20754 res5 score530 ps3]}
v2:4683 +47114 OUT abs762 {id300 sync tipo2 fase0 P1=270 P2=270}
v2:4709 +47275 IN  abs621 {id223 sync tipo2 fase0 P2=270 P1=258}
v2:4717 +47304 IN  srv    GLOBAL_MESSAGE id1 tipo3 P2=270 P1=270
v2:7631 +80655 OUT abs1413 {id576 [GOLPE key2 ts73426 off73589 res2(Miss) score1893 combo0 ps-1]}
v2:18316 +213577 OUT abs3434 {id1387 sync tipo1}   (fin de canción)   v2:18325 IN rival {id1138 sync tipo1}
```

Emisión: `AddUDPTouchKeyAction` (6.1 0x3477880) por pulsación, desde `ReceivedTouchesStatusChangedHandler` (6.1 0x2D70D4C); `AddUDPHitNoteAction` (6.1 0x34779D8) por juicio, desde `<InitializeViewModel>b__0` (6.1 0x2D75EFC). Esta última **convierte** la última pulsación pendiente con igual `TsHitOffset` y `Key`; solo si no la hay crea una acción nueva.

Consumo: `DealRemoteHitActions` (6.1 0x2D6E4AC), una vez por fotograma en el hilo principal, y `DealHitNoteAction` (6.1 0x2D73C78).

| Campo | Pulsación (type 0) | Golpe (type 1) | Quién lo usa al recibir |
|---|---|---|---|
| Type | 0 | 1 | Bifurca `DealRemoteHitActions` |
| Key | carril | `model.keyValue` | Efecto de tecla `VSPlayRivalKeyClickEffect(key, vacío)`, búsqueda de nota, animación |
| Ts | 0 | `model.ts` (cabeza de la nota, también en checkpoints) | Caducidad del golpe, búsqueda (Ts, Key) en `visibleNoteDict`, fase PK (`GetIndexByTime`) |
| TsHitOffset | instante | `PlayingTime` del juicio | Caducidad de la pulsación, `note.vsTsHitOffset`, medida de lag |
| HitCheckPoint | 0 | `vsCheckHitCount`; 0 = cabeza, 1..n = checkpoint; 0 en Miss/None | `DealHitActionToHoldNote` (6.1 0x2D74660): 0 → cabeza y `vsTsHitEnd=int.Max`; n → `_holdCheckPointHitResults[n-1]`; Miss → `vsTsHitEnd=TsHitOffset`. Monedas solo con 0 |
| HitResult | 0 | 5/4/3; None y Miss viajan como 2 | `AddRivalResultCount`, combo válido si no es 1/2, animación |
| Score | puntuación actual | ídem tras el juicio | **Solo de la última acción**: `UpdateMatchResult` (6.1 0x2D741C8): marcador, carrera, barra de vida |
| RoleIndex | rol propio | ídem | **Solo de la última acción**: `UpdateRivalRoleIfNeed` (§2) |
| Combo | combo actual | ídem | `DealRivalCombo`, por cada golpe no caducado |
| NoteType | 0 | `effectType` (0 en checkpoints) | No lo lee la recepción 1v1 |
| PhaseScore | 0 | −1 si la nota no es PK; si lo es, acumulado de la fase | `RefreshRivalPkScore` (§3) |

- En v2: OUT 787 pulsaciones + 997 golpes; IN 546 + 997. HitCheckPoint 0..16 (OUT) y 0..20 (IN). RoleIndex y NoteType siempre 0.
- **Caducidad**: `hitActionExpiredDuration` = `UDPParameter.ExpireThreshold` (300 ms), asignada en `Awake` (6.1 0x2D6D5EC, tras `GetUDPParameter`). Pulsación caduca si `playTime − TsHitOffset > 300`; golpe si `playTime − Ts > 300`. Como un checkpoint lleva el `Ts` de la cabeza, los finales de hold largos caducan **siempre** (41 de 327 en v2 con unos 80 ms de retardo). Marcador, rol y lag no caducan: salen de la última acción.
- "Última acción" = la última del mensaje con mayor `Id` recibido (`DealReceiveBattleMessages`, 6.1 0x34770E4).
- La animación del rival (`PlayRoleHitAnim`, 6.1 0x2D740F0) también sale de la última acción; con type 0 se omite si `TransferBySimulation && !SummonGod`, es decir, en matchmaking.
- Ocultar notas por lag (`DealLagForHideNote`, 6.1 0x2D74308): `playTime − TsHitOffset` > 150 ms cinco veces → se ocultan las notas del rival; una buena → vuelven. Configurable por AppConfig `vs_lag_*`.

## 2. RoleIndex y cambio de skin

**Tu suposición es correcta: la skin del rival cambia por el `RoleIndex` que llega por UDP, no por recalcular la nota.**

- `UpdateRivalRoleIfNeed` (6.1 0x2D742B4): compara el índice con el actual, comprueba límites e instancia (`InstantiateBfByIndex(idx, true)` + icono de la barra de vida, o `InstantiateBossByIndex`).
- `TrySwitchRole` (6.1 0x2D9DC6C) solo corre para notas propias: `ViewModelNeedRecord` (6.1 0x2D72D60) sale antes si la celda es CPU. Condiciones: `NoteActionFlag==1`, no Miss y, en hold, solo la cabeza.
- `TrySwitchRivalRoleToCurrent` (contar notas switch) solo lo llama `VSPlayRoomPresenter`: rival grabado o bot, no el humano en vivo.
- **Si se pierde el paquete**: el índice es un estado que va en cada acción, pulsaciones incluidas; la siguiente que llegue lo corrige. Además cada mensaje viaja en hasta 4 datagramas (§4).
- Tráfico: ambos llevaban 3 `battle_bfs` y RoleIndex fue siempre 0. El cambio está demostrado por código, **no por tráfico**.

## 3. Barra PK

Clase `PlayRoomPkPresenter` (6.1). Fases en v2: [20699–39738], [59102–68551], [87898–109199], [131864–141273].

- **Lado propio**: golpes locales. `CalculatePkScore` (0x284465C) suma `resultado − 2` (Perfect 3, Great 2, Good 1).
- **Lado rival**: `PhaseScore` del golpe, como valor absoluto. `RefreshRivalPkScore` (0x284489C) lo asigna a la fase de `Ts`. No interviene `Score`.
- **−1** = nota no PK o sin fase: `RefreshRivalPkScore` ignora todo valor < 0. En v2 no hay ningún −1 dentro de fase ni valores ≠ −1 fuera.
- **Tiempos** (`UpdatePkType`, 0x283DEA8; constantes de `.ctor` 0x283EAC8: 5000 y 2000): prepara en `inicio−5000`; al pasar `fin`, `FinishPk` (0x2847128) espera **300 ms** y llama a `SendPkScore` (0x28449CC, solo si `IsCentralized`); al pasar `fin+2000`, `ExecutePk` (0x28458E0) decide.
- **Quién decide**: `ExecutePk` compara localmente los dos valores guardados. Entre medias `SyncPkScore` (0x2844D48) los ha **sobrescrito** con los `PkResults` del servidor (`GLOBAL_MESSAGE` tipo 3). O sea: manda el servidor si llega antes de `fin+2000`; si no, el cálculo local. No hay espera adicional.
- `IsCentralized` (0x28434D4) = campo `is_centralized` del 1042 (true en v2).
- **Medido en v2**: SYNC propio a +294…+307 ms del fin (v2:4683, 7237, 10467, 12779); respuesta del servidor 141–221 ms después (v2:4717, 7267, 10504, 12805), duplicada y **acumulativa** (repite las fases anteriores; se deduplica por `id`).
- **Por qué existe**: los clientes discrepan. El rival informó 258 y 276 para P1 en las fases 0 y 2, y P1 informó 270 y 303. Simulando la caducidad de 300 ms sobre los golpes OUT con 80–140 ms de retardo salen exactamente 258/144/276/138. El servidor devolvió 270 y 303: parece quedarse con lo que cada uno dice de sí mismo (*inferido de dos casos*).

## 4. Fiabilidad: original y port

| Regla | Original 6.1 | Port (370b5e5) |
|---|---|---|
| Retransmisión por ACK | **No hay.** Los ACK (`AckTotal`, `AckIds`, `Details`) son estadística del KEEP_ALIVE (`GetUDPStats` 0x270F550) | Tampoco; no manda esas estadísticas |
| Doble envío | HIT, SYNC y NET_INFO: 2 datagramas, mismo ts, `abs_id` consecutivo (`Send` 0x272565C) | Igual |
| Redundancia | Como mucho **un** mensaje anterior si `Redundancy>0` (`SendBattleMessages` 0x3478348) | `min(Redundancy, n)`; idéntico con 1 |
| MTU | > 548: quita el mensaje más antiguo (`ResizeUDPPacket` 0x34790DC) | No |
| Ritmo | Hilo propio, `Delay(MinDuration)` = 10 ms (0x48587D8) | Por fotograma, ≥10 ms |
| Recepción | Deduplica por `Id`, **acepta desordenados**, ignora Id 0 | Descarta `Id <= último` (`RecoveredRoomUdp.cs:171`) |
| Token | Descarta si no coincide (`OnReceiveUDPPacket` 0x3476DC8) | No lo comprueba |
| Heartbeat | `Parameter.Heartbeat`: 100 ms hasta la respuesta, luego 1000 (0x27284AC) | Igual |
| Error de socket | Cierra, espera 1 s, reconecta y sigue (`ReconnectIfNeed` 0x2727D08) | Ignora la excepción, no reconecta |
| ExpireThreshold | 300 ms (§1) | No se aplica |
| NET_INFO propio | ICMP; `state=1` si la **media de las 3 últimas** > umbral (0x2CB25FC, cola de 3 en 0x2CB1DF4) | RTT del KEEP_ALIVE; 3 seguidas ≥ umbral |
| Red del rival | `state` recibido, o 1 si pasan > 3000 ms sin NET_INFO (`UpdateOtherNetState` 0x2CB147C) | Solo el `state` recibido |

En v2 no se perdió ni desordenó ningún mensaje (1387 OUT, 1138 IN): el log **no** ejercita la recuperación.

## 5. Desconexión o abandono del rival

**Solo código.** Ningún log local tiene 1050/1060/1080/1081/1220/1221. Los 1070 de `logs_frida_v1` (`LOG_NET2.txt`:2283, 2461) traen `room` y `event_detail` vacíos; no comprobé si coincidían con una partida.

1. **Aviso: WS, no UDP.** Tipos 1050 PlayerExit, 1060 PlayerExit_Timeout, 1080/1081 red mala/recuperada. `UpdateOtherNetState` busca al rival en `CurrentRoomInfo.Players`; si ya no está, su estado es −1 (Disconnect). El silencio UDP solo da "latencia alta", nunca abandono.
2. **Qué se ve** (`UpdateWeakNetTip`, 6.1 0x2D6F2FC): icono de desconexión, combo del rival a 0, texto de abandono en su lado y botón de salir visible mientras la canción no acabe. No hay pausa ni victoria inmediata: **la canción sigue**.
3. **Notas del rival**: en sala privada nadie las juega. **En matchmaking** (`TransferBySimulation`) `ViewModelNeedRecord` (6.1 0x2D72E00–E40) pasa a juzgarlas en local (`VSDealRecord`) y actualiza marcador, carrera y vida. De qué registro salen esos juicios: *sin demostrar*.
4. **Botón de salir** (`<AddQuitActionToVSNetGroup>b__182_0`, 6.1 0x2D75244):
   - Matchmaking (o duelo/invocación): para el audio, oculta las notas y llama a `ProcessToNext`: **reporta el resultado en ese momento**.
   - Sala, anfitrión: diálogo de espera del 1180. Sala, invitado: `ExitPrivateRoom`.
5. **Final normal** (`ProcessToNext`, 6.1 0x2D733D4): SYNC tipo 1, guarda resultado y PK, y `SendBattleResultAsync` (6.1 0x2A1E624): 1130 **cada 1000 ms** hasta su confirmación y luego 1132 **cada 1000 ms** hasta el 1131. No vi límite de intentos. El ganador definitivo lo da el 1131; qué decide el servidor tras un abandono, *sin demostrar*.
6. **Otros cortes**: 1221 → alerta `server_error_invalid_data`, salir y pestaña VS (`InvalidEnd` 0x26F6F78). WS propio cerrado (`WSState 0`) → para el audio y `ShowGameInterruptedDialog` (0x2D750D4).

## 6. Orden WS + UDP (v2, sala privada)

| ms del log | Línea | Evento |
|---|---|---|
| 76453 / 76782 | 744 / 745 | OUT 1040 / IN 1040 (`udp_server`, `ping_config` 1000/100/3000, `pk_phases_v2`) |
| 78074 | 749 | OUT 1150 (IN 79258, 79331) |
| 81105 | 761 | OUT 1041 5 % |
| 83524 | 783 | **UDP conecta**, ya en plena carga |
| 83600–88470 | | OUT 1041 15, 20, 35, 50, 60, 70, 80, 85, 90 |
| 85957 | 857 | IN 1041 del rival al 100 % |
| 89212 / 89697 | 936 / 945 | OUT 1041 100 % (`client_offset`) / IN propio |
| 90446 | 964 | **IN 1042** (ts del servidor 807 ms tras el 100 % propio); `start_ts` = ts + 2996 ms |
| 92980 | 1010 | OUT 1160 (IN rival 93286, propio 93444) |
| start_ts + ~7069 | | segundo 0 de la canción |
| 306783 | 18316 | SYNC tipo 1 |
| 307014, 308093 | 18339 | OUT 1130 y reenvío con el mismo `client_id` |
| 308426 / 308549 | | IN 1130 rival / propio |
| 308625, 309705 | | OUT 1132 y reenvío |
| **310009** | 18429 | **IN 1131** |
| 311733 | | OUT 1170; 1180 después |

Inicio (6.1): `CheckGameSyncStart` (0x2D6ED8C) arranca el audio cuando el reloj sincronizado pasa `CurrentMatchStartTs`. `CalculateTs` (0x26F94F0) suma la cuenta atrás + 16 ms y, si hay efectos de entrada, su duración + 1800 ms. Si el 1042 llega con `start_ts` pasado → diálogo de fallo (`StartGame` 0x270B554).

**Matchmaking con humano (solo código, 6.1)**, para `StartMatch1040`:
- Confirmado: 1040 → `TransferState` 2; `TryLoadAssetsWithProgress` es la misma rutina que en sala, así que envía los mismos 1041 (llamadores 0x2700F48 y 0x270D838); `StartTrackLocation` se activa en la rama del rival humano, tras cargar los roles de ambos (0x2706520; la rama del 1210 sale antes); 1042 → `TransferState` 3, que es lo que espera `TryStartIfTransferToOnline` (0x276AB30): pone al rival al 100 % y entra a la partida.
- Confirmado: al cerrar resultados, `VSPlayRoomEndPresenter.OnDestroy` (0x2787B00) → `ExitGameRoom`. No pedir otra batalla (1180) es correcto.
- Sin demostrar: JSON exacto del 1040, su `battle_id` (el cliente parte de 1 y luego usa el de la sala) y si envía 1170 (el port no lo manda en match).

## 7. Diferencias y correcciones, por gravedad

`RB` = `Assets/BBPC/Runtime/RecoveredRoomBattle.cs`, `UDP` = `Assets/BBPC/Runtime/RecoveredRoomUdp.cs`, `PK` = `Assets/BBPC/Runtime/RecoveredPkSliders.cs`.

| # | Original | Port | Diferencia visible | Corrección propuesta |
|---|---|---|---|---|
| 1 | `HitCheckPoint` en cada checkpoint | No se envía (`RB:457`) | El rival original toma cada checkpoint como cabeza: el hold no se cierra y se repiten monedas | `RB` `OnJudged`: índice de checkpoint 1..n; 0 en cabeza y Miss |
| 2 | SYNC tipo 2 a fin+300 ms; adopta GLOBAL tipo 3 antes de fin+2000 | Ni envía ni aplica (`UDP:182-185` solo registra) | Resultado de fase y `pk_results` del 1130 pueden diferir entre ambos jugadores | `UDP`: `SendSync(tipo, fase, resultados)` con doble envío; evento GLOBAL deduplicado por id. `RB`: guardar en `pkSelf`/`pkRival` (JSON del 1130). **`pkSelf` no llega a la barra**: el lado propio es `ph.selfScore`, que suma `SelfHit`, y `ExecuteRoutine` decide con `Total(ph)`. Hay que fijar además `ph.selfScore` de esa fase (por índice) antes de `ExecuteRoutine` y refrescar, porque `SyncPkScore` sobrescribe **ambos** lados. `PK:149` `Tick`: disparar a +300 ms. Solo si `is_centralized` |
| 3 | `RoleIndex` en toda acción; la última fija la skin | Ni se envía (`RB:433`, `RB:457`) ni se lee (`UDP:172-177`) | Ninguno ve el cambio de skin del otro | Enviar el índice propio; al recibir, fijar el rol por **índice absoluto** (no "siguiente"), con límites. El `SwitchRole`/`vsRival` en curso de otro agente sirve de base |
| 4 | 1130 hasta la confirmación **propia**, luego 1132 hasta el 1131, cada 1 s | Un solo reenvío de cada (`RB:643`, `RB:652`); `OnOtherReport` (`RB:646`) da por confirmado también el 1130 **del rival** | Con pérdida de red se queda esperando el resultado; en v2 el del rival llegó antes que el propio | Filtrar por auid propio y repetir ambos hasta respuesta o salida |
| 5 | Matchmaking: salir tras abandono reporta el resultado | `QuitMatch` (`RB:713`) cierra sin 1130 | Se pierde el resultado de la partida | Con `matchMode`: parar audio y terminar por `Report` |
| 6 | Matchmaking: con el rival caído, sus notas se juzgan en local | `OnRivalLeftInGame` (`RB:723`) solo cambia el HUD | Marcador del rival congelado | Aclarar antes el origen de los juicios (§5.3) |
| 7 | WS cerrado en partida → diálogo de interrupción | Solo lo vigila `RecoveredPrivateRoom.cs:440`; no lo encontré para `matchMode` | En match se seguiría jugando sin aviso | Vigilar el cierre en `RB` con `matchMode`. Ojo: el original solo avisa con `WSState` 0; antes intenta reconectar (estados 4 y 5, `WSOnReconnecting` 0x26F72DC, `WSOnReconnectingTimeout` 0x26F74B4), y `ClosedByRemote` salta a la primera caída |
| 8 | SYNC tipo 1 al terminar | No se envía | Efecto en el servidor desconocido | Enviarlo en `OnEnded` antes del 1130 |
| 9 | Acepta mensajes desordenados; marcador de la última acción del mayor Id | `UDP:171` los descarta; marcador en cada acción (`UDP:174`) | Se pierden golpes si un paquete adelanta a otro más de lo que cubre la redundancia | Conjunto de ids vistos por jugador; estado solo del mayor Id |
| 10 | Reconecta el socket al fallar | `RunRx` (`UDP:100-103`) traga el error | Tras un cambio de red puede no volver el UDP | Recrear `UdpClient` tras 1 s |
| 11 | Caducidad de 300 ms en efectos y juicios | No se aplica | Tras un corte, ráfaga de efectos atrasados | Filtrar al consumir con el tiempo de canción. El original se salta `DealHitNoteAction` **entero**: efecto, juicio, combo, contadores P/G/g/M del rival y `RefreshRivalPkScore`; marcador, rol y lag no. **Solo junto con la 2 o después**: sola empeora el PK del port (258/276 en vez de 270/303, §3) |
| 12 | Rival sin NET_INFO > 3000 ms → icono de latencia | No | Falta el icono | `UDP` `Update`, con `ping_config`: `ahora − última recepción − LastPingTime > 3000` |
| 13 | Pulsación y golpe del mismo instante se funden | Dos acciones | Más tráfico y animación doble posible | Convertir la pendiente en `AddAction` |
| 14 | Ocultar notas del rival con lag > 150 ms ×5 | No localizado | Solo con mala red | Tras 11 |
| 15 | Token validado, MTU, NoteType, estadísticas, media de 3 | No | Sin efecto visible esperado | Baja prioridad |

Orden sugerido: 1, 3 y 4 son pequeños e independientes; luego 2 y 8 juntos (comparten `SendSync`); después 5 y 7. La 11 nunca antes que la 2.

Ya coincide: doble envío, adopción de parámetros, `PhaseScore` −1 fuera de fase, PK del rival por `phase_score`, comparación a fin+2000, 1041/1042/1160 y arranque por `start_ts` + efectos de entrada.

## 8. Sin demostrar

- 1040 de matchmaking real contra humano, y todo abandono: sin tráfico.
- `RoleIndex` ≠ 0 en tráfico real.
- Origen de los juicios del rival caído en matchmaking.
- Criterio exacto con que el servidor consolida `PkResults`, y qué hace con el SYNC tipo 1.
- Las funciones 6.1 iguales byte a byte podrían diferir en constantes cargadas por adrp.

# Parte 2: implementación (22-dic-2026)

Commits: b9aa05a (15 correcciones), baafcc1 (icono de inicio, popups VS, rival local), d11574e (`start_ts` pasado), 497a252 (texto inventado del resultado), 0f886e1 (notas del rival), 11525e7 y 695f1fc (notas falladas y destello de los bordes), 1b166f2 (aro gris fuera de pantalla). Sin partidas ni POST reales.

## P2.1 Las 15 diferencias

| # | Estado | Nota |
|---|---|---|
| 1 | Hecha | `HitCheckPoint` 0 en cabeza, 1..n en checkpoints |
| 2 | Hecha | SYNC de PK a fin+300 ms y GLOBAL tipo 3 aplicado a los dos lados |
| 3 | Hecha | `RoleIndex` enviado y leído como índice absoluto |
| 4 | Hecha | 1130 hasta su confirmación propia, luego 1132 hasta el 1131, cada 1 s |
| 5 | Hecha | salir tras el abandono reporta |
| 6 | Hecha | con el rival caído en matchmaking sus notas cuentan Miss en local (`ViewModelNeedRecord` 0x2D3AEB4) |
| 7 | Hecha | WS perdido en partida → `ShowGameInterruptedDialog`. En sala privada sigue vigilando `RecoveredPrivateRoom` |
| 8 | Hecha | SYNC tipo 1 una vez al terminar |
| 9 | Hecha | ids vistos por jugador; estado solo del mayor id |
| 10 | Hecha | recrea el `UdpClient` |
| 11 | Hecha | caducidad de 300 ms |
| 12 | Hecha | icono de latencia por silencio de NET_INFO |
| 13 | Hecha | pulsación y golpe fundidos |
| 14 | Hecha | notas del rival ocultas (>150 ms ×5) |
| 15 | Parcial | token, MTU, `RecentActionDelay` y media de 3 hechos. `NoteType` y `AckTotal`/`AckIds`/`Details` no: sin evidencia en 1v1 |

El JSON del 1040 de matchmaking contra humano sigue marcado en el código como "INFERIDO, SIN EVIDENCIA". El ping se mide con KEEP_ALIVE y no con ICMP.

## P2.2 Pruebas del punto 1

- Sin Player (`tools/legacy/RoomUdpCheck.cs`): 6485 paquetes reales leídos y reescritos, 0 bytes distintos; 10 SYNC iguales a los reales.
- Rival local (`tools/legacy/vs_human_sim.py`: WS + UDP en 127.0.0.1 con los golpes de LOG_NET_v2), partidas completas con botplay:
  - Red mala (10 % de pérdida, repetidos, desorden, corte de WS, 6 s sin NET_INFO): 304 datagramas perdidos y las 997 acciones llegan; 139 holds y 327 checkpoints sin error; 16 cambios de rol sin error.
  - Abandono a los 60 s: puntuación del rival baja con sus Miss locales, Quit reporta (1130/1132/1131).
  - Puntos PK distintos impuestos por el servidor: `pk_results` del 1130 = decisión con los valores del servidor.
- Sin explicar del todo: en esa partida 39 acciones del rival caducaron (>300 ms) y el 1130 llevó P 958 de 997 con la puntuación correcta. El original también se salta los contadores al caducar.
- Con el PC cargado y capturas, el reloj de canción del port llegó a retrasarse ~4 s; sin capturas, ≤72 ms.

## P2.3 Modos online tras 05934cc (simulador)

BossFight, WorldBoss, Trial y 3v3: sin el icono ▶, se ven los roles, sale READY y la partida arranca. Defecto anterior a ese commit, sin corregir: en Trial, tras un `god_effects` tipo 2 el boss nuevo puede quedar detrás del BF (`ReplaceActor` hereda la posición y ese rol lleva la x en el hijo).

## P2.4 Popup "Winter Celebration"

El original abre los popups de VS al entrar en la pestaña y no mira Record/Season (RankBar d__39 0x27254AC). El port hace lo mismo con la cola de `RecoveredVsPopupQueue`; además espera si ya hay un diálogo de jugador abierto (adaptación del port, sin probar en pantalla).


## P2.5 Notas largas y efectos del rival

Causa del fallo visto: `CPUSingleHoldCell` (resources.assets 5928) trae apagado el Animator de `HeadShapeChangeNode`, y el port lo encendía igual que en la celda del jugador.

| Qué | Original | Port ahora |
|---|---|---|
| Teclas | un disparo gris por golpe válido del rival (cabeza y cada checkpoint): DarkHit + `RivalCllickEffect/<Tecla>/KeyEffect`. Llamadas en 0x2D38ADC (UDP), 0x2D66BD4 (1210), 0x2B280E8 (3v3), 0x2AA06E8 (Trial), 0x2C0E3B0 (BossFight), 0x2A89BB4 (WorldBoss) | igual, en `RecoveredRivalKeys` |
| Lo que no hay | bucle del jugador, juicio, combo ni sonido de golpe | quitado el bucle |
| Línea del hold | se recorta en la tecla con una máscara | igual (stencil) |
| Nota fallada | sigue bajando (0x2D0BAE4, 0x2D0D2CC), también la propia | igual en los dos lados |
| Bordes de pantalla | `VSTouchEffect`: verde por golpe propio, rojo por golpe del rival, 0,3 s (0x276236C, 0x27623DC). El compilador lo dejó en línea en los `_InitializeViewModel_b__*` de cada modo | `RecoveredTouchEffect`; espejo con `SetPlayerPlayType(2)` salvo en BossFight y WorldBoss |
| Notas ocultas por retraso | sin notas del rival no hay efecto de tecla | igual en 1v1 UDP |

En 3v3 el rival que se muestra es el primero de la lista con registro (adaptación del port).

Comparación con la partida real 6.1 (`analysis/phone-6.1-20261222/vs1_1.mp4`, fuera de git): en 0:50 se ven las notas grises translúcidas del rival, el aro gris en sus teclas y el borde rojo a la derecha; en 1:15, el borde verde a la izquierda. Las propias falladas siguen bajando con su línea completa. Faltan en el HUD del port los botones de emoticono y de ojo (`EmoticonPresenters`).

Fallo encontrado al mirar las ráfagas: el aro gris no se veía en ningún modo. El pack no trae el `AspectRatioFitter` de `KeysContainer` (WidthControlsHeight, 0,646875 en level11/19/22/35/36), así que medía 0 de alto y el efecto caía por debajo de la pantalla. Corregido en 1b166f2.

Ráfagas en el Player con la build de 1b166f2 (un fotograma por instante de canción):

- Hold del rival sin tocar nada (k0, 511 ms y 1364 ms): aro gris en su tecla, borde rojo, línea recortada, su rol canta y sin bucle del jugador. El aro deja de repetirse a los 300 ms de la cabeza porque el checkpoint lleva el `Ts` de la cabeza y caduca, como en el original.
- Los dos a la vez (mi hold k2 y el suyo k0): bucle verde solo en mi tecla, aro gris en la suya, borde verde a la izquierda y rojo a la derecha.
- BossFight, WorldBoss, Trial y 3v3: arrancan sin ▶, con roles y efecto gris en la tecla del rival. En los tres modos con el boss a la izquierda el rojo sale a la izquierda.
- Con el PC al 100 % el reloj de audio del port se retrasó hasta 19 s en 160 s (p4b); en las pasadas siguientes, SYNC a fin+272…+325 ms. El rival local tiene `follow=1` para seguir ese reloj.

Sin ver en pantalla (P2.5):

- 6688124: un toque vacío del rival saca el aro pero no el borde rojo (`isEmptyTouch`, 0x2D38ADC). Solo compila; posterior a la build de `claude-latest` (23-dic 02:06).
- Rival grabado (1210) tras 0f886e1: `vs1210` no arrancó en la prueba (exige una sala con botplay antes). Prueba pendiente: `vsmatch sim s29`.
- Hold de los dos en la misma tecla (solo se probó en teclas distintas) y rival que falla o suelta un hold (la grabación no lo tiene a mitad de un hold).
- Notas propias falladas que siguen bajando: vistas en VS; el código es común con freeplay, donde no se probó.
