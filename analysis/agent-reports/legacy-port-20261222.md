# Modo Legacy (temporada 29, season_theme 6) — 22-dic-2026

Direcciones = VA de la 6.1 (Ghidra = VA + 0x100000). Decompilado nuevo: `analysis/m0/ghidra-6.1/noreturn-20261222/` (163 funciones, 0 fallos; `_work/` trae scripts y objetivos).

## F0 — ¿existe un LegacyResolutionConfig / NPCAsset S29 real sin jugar? No se encontró
Se descomprimió cada bundle UnityFS y se buscaron `legacy_resolution_config`, `LegacyResolution`, `legacyResolutionConfig`, `collectionAction`, `normalAction`, `NPCBundleConfig`, `S29SceneEffects`.

| Fuente | Bundles | Resultado |
|---|---|---|
| APK 6.1 (`..._6.1_APKPure.xapk`) | 75 | En `data.unity3d` está el MonoScript `LegacyResolutionConfig` (globalgamemanagers.assets 3001) y también `LegacyResolutionValidation` (3128), pero **ninguna instancia**: de 31016 MonoBehaviour revisados por `m_Script`, solo hay HugeKillConfig y S12MidEffectConfig antiguos (1511 apuntan a un script que no resolví) |
| 121 url/md5 android de los `*_s29.json` de Sim (GET, 153 MB) | 113 | Sin coincidencias. Los otros 8 ficheros son cartas y audio cifrados (.bpm/.bpma/.bpmd) |
| Caché local (`transport`, `ui-v1`…) | 139 | Solo 2 NPC antiguos (`NPCBundleConfig`); ninguna config Legacy |
| Bundles de la partida real (roles, `bg_s29_castle`, `tomjerry1`…) | 7 | Sin coincidencias |
| Logs de `uploads` | — | Solo S28: `resolution_strategy` 0; `npcs` s28_3v3_metalsonic/sonic |

Buscador validado con un NPC y un win_animation de S28 conocidos: los nombres de campo salen porque los bundles llevan typetree.

## F1 / F2 — hecho (`Assets/BBPC/Runtime/RecoveredLegacyRules.cs`)
DTO tolerantes a ausentes y reglas puras: ResolveSlots 0x26D1C6C, IsNpc/IsField/GetNpc 0x26D1BEC/BFC/C10, ActionsFor 0x26D1E9C (MoveNext 0x26D2200), AddField 0x26D1F88 (3v3), LegacyNpcPlayback.Resolve/Level 0x2829298/0x28291E8, GetLegacySingingLevel 0x2A59774, GetAttack 0x2A68F98, IsLegacyMixSeason 0x2A3FDB0, JudgeTimedHit 0x2A27794, GetSelfResult 0x2A71D48.
Tabla pendiente HitAfterDelta **0x2D3878C** (6.1): nota 3 → 150, nota 5 → 75, resto → 100. Igual que la 6.0.6 que ya usa el port.
Comprobación: `tools/legacy/run_rules_check.ps1` → 56 casos, 0 fallos. Son casos derivados a mano del decompilado, no datos del servidor.
Los "tiempo agotado" salían de 4 funciones noreturn sin marcar (0x2557CF4, 0x2557CFC, 0x2557BC0, 0x2558090); marcadas, se decompilan las 11 que faltaban.

## F3 — diseño por clase (1v1 salvo indicación)
Cadena original: `PlayRoomPkPresenter.ExecutePk` (0x28458E0) calcula resultado propio (2 gana / 1 empata / 0 pierde) por puntos de la fase → si IsLegacyMixSeason: `VSLegacyController.StopLegacySettlement(resultado, info, playNpc)` y termina (no pasa por ShowEffectByWorldFaction).

| Clase original | Qué hace | Dónde iría en el port | Dato que falta |
|---|---|---|---|
| `StopLegacySettlement` | Busca el WinAsset por la url de `win_animation` y toma `legacyResolutionConfig` (+0x40); lanza DismissTossing con la resolución como callback | `RecoveredRoomBattle`, donde hoy se llama a PkSliders | WinAsset S29 |
| `DismissTossing` (0x282D730) | Trigger win/lose/draw del animator de la barra; espera máx(0, duración−500) ms (o 1000), ejecuta el callback, otros 500 ms | `RecoveredPkSliders` | pk_bar S29 |
| callback b__0 (0x282C6B4) | Empate o config null: nada. Slot extra solo si el `effect` del rol ganador tiene season_id == temporada actual. Recorre ActionsFor | Bucle sobre `LegacyResolutionConfig.ActionsFor` (ya escrito) | config |
| acción Npc (1) | `LegacyNpcPlayback.Resolve` → PrepareLegacyNpc (0x2839C78) → RunLegacySongAndExit (0x283C990): enlaza la voz, animación, MoveToWinner, canta, ShowExitEffectAndExit | Clase nueva sobre el NPC de RoomBattle | bundle `npcs[].animation` (NPCAsset) |
| acción Background (3) | `LegacyBackgroundObservation.Play` (0x2807994): instancia `config+0x90` bajo `S29SceneEffects`; vive duración/1000 s + `EffectTimeHelper`[+4]; uno solo a la vez | Clase nueva | prefab en el win_animation |
| acción Execution (4) | `LegacyExecutionCore.Play` (0x2808A9C): S12MidEffectConfig o HugeKillConfig (otra clase = excepción); BeginRoleExecution, oculta el rol o anima entrada, golpea a la víctima, espera y restaura solo si el número de ejecución sigue vigente | Efectos de rol existentes | config + animación |
| acción Defense (5) | `PlayDefenseEffectWithBpmIfNeed`; playType 1 = Tom | Escudo existente | config |
| 3v3 | `TeamMidEffectController.PlayLegacyResolution` (0x281F408): por cada ganador ActionsFor con campos compartidos (AddField), así NPC y fondo salen una vez | `RecoveredTeamVsBattle` | `npcs[]` + win_animation 3v3 |

No se ha escrito presentación sin asset: sería inventarla.

## Partida real (VS 1v1, cuenta invitada, 22-dic)
- **Emparejamientos concedidos por el servidor: 1 de 2** (un solo GET `battle/match/v2`, 15:06). El port lo descartó como "ilegible" por un fallo suyo (abajo). Tras corregirlo se retomó **ese mismo** `match_id` a las 15:16 (`BBPC_VS_RESUME`), sin pedir otro. Se jugó con botplay.
- Respuesta: `type 0` (`VSMatchType.Simulation`), rival ficticio `FAKEU…`, rango propio 100 nivel 3, canción lQQ/Odm, `bg_s29_castle`. **Sin `pk_phases_v2`, sin `npcs`, sin `win_animation`**: no aporta datos Legacy.
- Enviado: `match/action` (EnterVS), `battle/report` y `battle/process/report`. Los dos reportes, http 200. Resultado: victoria 2000.
- **Dato incorrecto enviado**: el reporte llevó `rival_score` 0 (y rival_perfect/great/good/miss 0) porque el port aún no puntuaba a rivales ficticios. Con el arreglo serían **1557** (rectificado en la Parte 2; antes ponía 1780). El ganador no cambia.
- Recursos: no gastó nada. El servidor dio 20 diamantes, 3 puntos, 1 reliquia y 1 objeto de tipo 15.
- **La 2ª no se jugó.** Las muestras con fases PK que hay son todas de rango 700-800 y esta cuenta está en 100. Nada en el código ni en los datos hace esperar PK en ese rango; que la causa sea el rango es una deducción, no está confirmado.
- Guardado y saneado en `Sim/`: `ws_1210_s29`, `process_resource_v2_s29`, `battle_match_v2_s29`, `battle_report_reply_s29`. Uso: `vsmatch sim s29`. `ws_1210_s29` es el `data` real de match/v2 envuelto como 1210, no un 1210 recibido.

## Fallos del port encontrados y corregidos (afectan a todas las temporadas)
1. **Ninguna 1v1 real podía empezar**: el DTO de `match/v2` era `[Serializable]`, y DataContractJsonSerializer exige entonces todos los campos. Comprobado con la respuesta type 0 de hoy y con una type 1 de `uploads`: antes excepción, ahora se leen. (`RecoveredVsMatch.cs`)
2. **`type 0` sin portar**: `DealMatchInfo` (6.0.6 0x2A117A4) solo va al WS con type 1; con type 0 usa el rival que ya viene en la respuesta.
3. **Puntuación del rival grabado**: no contaba los checkpoints de los hold ni juzgaba registros sin `hit_result`. Reglas: ComputeHitResult 0x29F5C74, CombineRecordToBeatMap 0x29F5808, VSCellStateController.DealHoldCellModelHit, margen 60 ms 0x2D0E7BC. Con la partida real de `uploads` (match 6b13…): antes 3126, ahora **4954 = rival_score real**. En el recuento, rival_good da 3 y el log 1 (perfect 694, great 4, miss 2 coinciden).
4. **Puntos PK propios en el borde de la fase**: contaba el instante del golpe; el original marca la nota (PreparePkAction, cell+0x5F; juicio 0x2D66BD4). Jugador perfecto: antes 87/210/234, ahora 90/213/237, el máximo de cada fase. También en 3v3.
   El lado del rival tenía el mismo error de borde: su último golpe dependía del fotograma de cierre (la fase 2 salía 234 o 237 según la pasada). Ahora, al cerrar la fase, entran todos sus golpes (`RecoveredPkSliders.Settle`).
5. Tras una partida, `RecoveredVsMatch.Current` quedaba ocupado y el botón Battle no abría otra. Y el resultado no mostraba Great/Bad del rival.

`RecoveredBossAssault.cs:19-23` tenía el mismo patrón `[Serializable]` del punto 1: resuelto en la Parte 2. El banner de Home puede abrirse encima si se pulsa Battle nada más arrancar (`RecoveredBannerDialog.cs:130` no mira `RecoveredVsMatch.Current`).

## Grabación pasiva (F4)
`RecoveredLegacyRecorder.cs`: solo con theme 6, WS entrantes de sala/match y las respuestas de la partida, a `server_replies/legacy_s29_*.json`; tope 12 por tipo, 80 en total. Sirve en cualquier cuenta: **una sola 1v1 o 3v3 desde una cuenta de rango alto con este port dejaría grabado lo que falta**. Sin probar con WS real: 1040, 1131 y 1210 (la partida de hoy no abrió WS). `StartMatch1040` (rival humano) está escrito por analogía con las salas y tampoco se ha probado.

## Pruebas
Build final (commit 37ab161), Player en vertical, sin red en los simuladores:
- `vsmatch sim 1` (S28, con PK): fases 90-90, 213-209, 237-237 → empate/gana/empate, igual que los `pk_results` reales de esa partida (1/2/1 con 90/213/237, `uploads/Logs_frida_v3/LOG_NET_uddp.txt:1178`); rival 4954. Efecto de victoria visible en captura (`20261222_174333_*`, build anterior al último ajuste).
- `vsmatch sim s29` (partida real de hoy): llega a resultados, 2000 vs 1780 (valor erróneo: el correcto es 1557, ver Parte 2), con Great/Bad del rival (`20261222_173927_*`, misma salvedad).
- `teamvs sim29` (theme 6, 3v3): llega a resultados sin excepciones; fases 804-827 y 706-714 → pierde las dos. Compatible con el `result` 0/0 que envió el cliente real (`uploads/Logs_frida_V4/LOG_NET_udp_V4_2.txt:3805`), pero sin comprobar nota a nota en esa pasada (hecho en la Parte 2): aquí el jugador propio es botplay y sus puntos (el real envió 282/240) no son los mismos. Captura `20261222_180018_1`.
- `vssim` (el simulador antiguo, rival inventado) no se pasó: se usó `vsmatch sim`, que recorre el flujo real de 1v1.
- Con theme 6 y sin config, la partida no muestra efecto Legacy: el original tampoco hace nada si la config es null.
- *(Resuelto en la Parte 2)* Los rivales y aliados de 3v3 siguen filtrándose por instante de golpe y no por nota (`RecoveredTeamVsBattle.cs:143-146`); ese registro no trae `ts` en todas las acciones.

# Parte 2 (22-dic, tarde): VS 1v1 con roles, fondos, SwitchBF, matchmaking y etiquetas

Sin partidas reales: todo con repeticiones grabadas y un servidor WS/UDP local. La 2ª partida autorizada sigue sin gastar.

## Rectificaciones de la Parte 1
- El `rival_score` de la partida real de hoy es **1557**, no 1780. Los 1780 salían de contar mal el registro grabado.
- "Los puntos PK de 3v3 se filtran por instante de golpe" ya no aplica: van por nota, con el divisor de su lado (370b5e5). Con `teamvs sim29` las fases quedan 804-830 y 705-720.

## Puntos 1-5
1. **`[Serializable]` + DataContractJsonSerializer**: `tools/legacy/DtoScan.cs` (+ `run_dto_scan.ps1`) recorre los DTO. Corregidos BossAssault, EntryEffectDialog y RenameDialog. Queda Trial (archivo de otro obrero): poner `[System.Runtime.Serialization.OptionalField]` en `trial_id,status,target,finish,end_ts,remaining_rewards` y `type,quantity`, `RecoveredTrial.cs:16-17`.
2. **PK 3v3 por nota**: `RecoveredTeamVsBattle.cs`.
3. **Reporte 1v1** con los datos del rival (1557 en la repetición de hoy).
4. **Banner de Home durante el emparejamiento: sin aplicar**, porque el archivo es de otro obrero y no lo ha vuelto a commitear. Parche: `RecoveredBannerDialog.cs:130`, añadir a la condición del `while`: `|| RecoveredVsMatch.Current != null || RecoveredVsMatching.Current != null`.
5. **1040 de match** (rival humano) en la misma escena. El rival humano en vivo está en `vs-humano-udp-20261222.md`.

## A. Rol rival encimado
El port reutilizaba la presentación de Freeplay (BF y Boss del stage). Ahora hay un montaje VS como el original: un contenedor por lado con rol, efectos y plataforma (`RecoveredRolePresentation.BeginVsRoles/SetVsRole`). `play_type` 1 = propio a la derecha (BF); 2 = propio a la izquierda (Boss), reflejado. La nota anima el rol de su lado. Los efectos de entrada y de victoria cuelgan del contenedor.

## B. `switches[]` en 1v1
`RecoveredVsTour.cs`: transición original `TransitionEffect` (pack `57bc4c36…`), 2 s, con el cambio de fondo a 1 s. La usan 1v1 (1210 y 1040) y 3v3. Solo actúa con el tema de S28 (`VSGameManager.IsSeason22`), como el original; con S29 en curso no cambia de fondo aunque llegaran `switches`, y el 1210 de S29 no los trae. Para verlo hoy: `BBPC_FORCE_THEME=2` (solo Development Build).
**Visto en marcha solo con el 1210 de S28 y el tema forzado.** En 1040 y 3v3 está conectado, pero las pruebas corrieron con el tema S29 y no lo ejecutaron. Los fondos se bajan en la carga.
En la repetición de S28: 41559 → fallguy, 70412 → neonpassage, 100235 → happy.

## C. Qué se baja en la carga VS
Comprobado con el tamaño leído por `bundle.fetch` y la caché: S29 148877 B y S28 367813 B son los `vs_asset`. Las respuestas VS grabadas ni siquiera traen `asset`; si vinieran los dos, `vs_asset` tiene prioridad (GameConfigure.get_CurrentAsset 0x2CC8E74).

| Camino | Escenario | Audio y chart | Roles | Fondos `switches` | Fases PK |
|---|---|---|---|---|---|
| match/v2 con type 0 (S29) | `vs_asset` | sí | 1 + 1 | no trae | no trae |
| 1210 por WS (S28 `ws_1210_1`) | `vs_asset` | sí | 1 + 3 | 3 | 3 barras + 3 efectos |
| 1040 de sala/match | `vs_asset` | sí | 1 + 1 | 4 en la muestra; no bajados en la prueba (tema S29) | 4 + 4 en la muestra |
| 3v3 (1040 de equipo) | `vs_asset` | sí | todos + 2 npcs | 2; no usados en la prueba (tema S29) | 2 + 2 |
| `vssim` (por defecto) | igual que type 0: 1210 grabado de S29 | sí | 1 + 1 | no | no |

- El original baja además `vs_end_asset` durante la carga (AssetUtils._VSLoadStageAssetsAsync 0x29C001C). El port **no**: no tiene quien lo use (sería `RecoveredVsResult`, de otro obrero).
- `arrow` y `click_effect` del 1210 no se bajan: las notas usan el perfil propio del port.
- `vssim song [1|2]` conserva el simulador antiguo, con el escenario de Freeplay.

## D. Nota SwitchBF
Sale solo si ese jugador tiene más de un rol. Al acertarla rota al siguiente rol del equipo. En la repetición de S28 el rival (3 roles) cambia 7 veces entre 33,9 y 134,8 s; el jugador, con 1 rol, no tiene ninguna. Marcador y PK no varían.
Falta en BossFight y WorldBoss: el port aún no monta ahí los roles de los jugadores con cambio.

## E. Etiqueta YOU / rival
Ensamblador de `VSBattlerInfoText` (el Ghidra pierde argumentos):
- `ResetPosition` 0x2A1FA64 guarda la posición de mundo: pivote del rol y borde superior del sprite + ortho/5·0,4. Solo al montar un rol y al acabar el intercambio de lados.
- `LateUpdate` 0x2A1FD44 + `GetPositionWithCamera` 0x2A1FCA0: cada frame coloca `(x/(ortho/5), y)`, con el ortho actual de Main Camera. La `y` no se divide.
- **`bfObject` nunca se asigna**: `SetName` no lo escribe y no está serializado. La rama que seguiría al rol no se ejecuta.
- UICamera es hija de Main Camera (level11 y level22): el HUD sigue a la cámara al moverse, pero no al hacer zoom.

Port: `RecoveredVsHud.PlaceInfos` guarda el mundo y `LateUpdate` (orden 100, tras la cámara) proyecta, sin asignar memoria. 3v3 (`NameRankInfo` 0x2B082DC, sin dividir por ortho): igual, en `RecoveredTeamVsRoles.cs`. WorldBoss usa la misma clase y tenía el mismo fallo: corregido en `RecoveredWorldBossRoles.cs` (level19 solo tiene Main Camera: sigue movimiento y zoom). En 3v3 y WorldBoss las placas salen en su sitio, pero **no se ha visto una captura con la cámara desplazada**; en 1v1 sí.
Con S28 (ortho 6,5) la fórmula del original deja la etiqueta unos 25-30 px (de 444) hacia el centro respecto al rol. Se ha dejado así por fidelidad; **no hay captura real de una partida S28 para confirmarlo**. En S29 (ortho 5) queda encima.
Emoticonos: cuelgan del rol en el original. Solo Trial los reproyecta en `Update` (`RecoveredTrialBattle.cs:118-122`, de otro obrero): van un frame por detrás de la cámara.

## F. Botón Quit espejado
En el prefab, `QuitButton` y su `Text` llevan ya escala -1 (se anulan). `OnlineVSNetGroup.SetPlayerPlayType` (0x26BF840), con PlayType 2: `Reversible` (-1,1,1), `LagText` (-1,1,1) y `QuitButtonText` a **(1,1,1)**. El port solo invertía `Reversible`. Los textos de abandono y los iconos de red están fuera de `Reversible` y no se tocan.
Además el texto de abandono decía "You have left the room": el original deja el del prefab, "Has left the game".

## G. Barras PK de S28
El port no elige ninguna por su cuenta: la barra sale solo del `pk_bar` (md5) de cada fase del mensaje. No hay `PkBars` en StreamingAssets. Las capturas con "Grand Dash" son de partidas grabadas de S28; la repetición de S29 no trae fases y no muestra barra.
Si falta `pk_bar` o falla su descarga, el original no cambia nada (`RefreshSliderUI` 0x28109F8 sale si la config es null): queda la barra anterior de esa partida o, en la primera fase, la del prefab, titulada "Grand Horizon" (una temporada vieja). El port hace lo mismo. Barra real de S29: sigue sin haber ninguna.

## Matchmaking 1v1 por WS
Orden del original y ahora del port: GET match/v2 → WS → 920 → 930 → 1210 → el cliente cierra el WS y oculta Cancelar → `delay` → `match/action` → revelación → `process/resource/v2` → carga.
Antes difería: el WS seguía abierto, `match/action` salía antes de tiempo y no había reconexión ni límite de espera.
Probado con `tools/legacy/match_ws_sim.py` (`vsmatch simws s29`, solo 127.0.0.1):
- normal: 1210 a 7,0 s; el cliente cierra 11 ms después; action a 12,0 s; process a 14,8 s; partida.
- corte tras el 920: reconecta en 1 s con `match_elapsed` acumulado y llega a la partida.
- Cancelar: cierra el WS y anula el emparejamiento (en simulación, sin enviar el POST).
- sin 1210: al vencer el límite (12 s en la prueba) cancela. El aviso se abre en la página VS; la prueba arrancó desde Home y **no se vio en captura**.

## Roles invisibles en la pantalla de carga VS
Regresión del 9-dic (cc2c82c): los packs sin orden de `SortingGroup` creaban el grupo con orden 0, detrás del fondo. Puestos los valores de level7 (20 y 15, entre Canvas10 y Canvas30). Otros packs antiguos tienen el mismo hueco (p. ej. `TrialLevelCellView/RoleQueue`): convendría regenerarlos con UiPackWorker.

## Espera del inicio con roles equivocados
Entre la carga y el primer compás la partida online mostraba el BF y el Boss del stage: `RecoveredPlayRoom` solo redibujaba el escenario con la canción en marcha, y quedaba la imagen de la apertura. Tampoco se veían los efectos de entrada. Ahora, en modo VS, también se dibuja en la espera y la cuenta atrás. Se quita ahí el icono ▶, que es de Freeplay (level11 no lo tiene) en 1v1 y 3v3.

## Sin probar o pendiente
- El dibujo en vivo durante la espera (05934cc) afecta a todos los modos online. Visto en 1v1 y 3v3; **BossFight, WorldBoss y Trial no se han vuelto a probar** con ese cambio, y en ellos el icono ▶ puede seguir saliendo.
- Zoom de cámara de un efecto de entrada durante la espera: sin probar (la muestra no hace zoom); un ambient de cámara en ts 0 podría pisarlo.
- Contra el servidor real: 920 repetido al reconectar, espera de 180 s, 1040 de match, 1220.
- Hijos `accessory` de roles con tag Parkour (`SetFlying`): el conversor no exporta los tags.
- Rival humano por UDP (incluido su SwitchBF), SwitchBF en BossFight/WorldBoss, `vs_end_asset`.
- Trial: `ReplaceActor` hereda la posición del stage; puede tener el mismo encimado que A.
- Aviso de tiempo agotado: existe, sin captura.

## Capturas (`_mcp_data/shots`)
S29 `20261222_193304_*`, `195007_*` (carga con roles y resultado) · S28 `193738_*` (cámara, intercambio de lados) y `195629_*` (fondos) · S28 con tema S29 `195214_*` (cámara desplazada, cambio de rol) · 3v3 `200109_*` · 1040 `200553_*` (Quit espejado, antes) · Quit a la izquierda `201257_*` y a la derecha `201435_*` · WorldBoss `201653_*` · espera del inicio: antes `201435_4..6`, después `202043_1..3`; 3v3 `202402_*`.
