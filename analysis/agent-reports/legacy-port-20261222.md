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
- **Dato incorrecto enviado**: el reporte llevó `rival_score` 0 (y rival_perfect/great/good/miss 0) porque el port aún no puntuaba a rivales ficticios. Con el arreglo serían 1780. El ganador no cambia.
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

Pendiente, fuera de este encargo: `RecoveredBossAssault.cs:19-23` tiene el mismo patrón `[Serializable]` del punto 1. El banner de Home puede abrirse encima si se pulsa Battle nada más arrancar (`RecoveredBannerDialog.cs:130` no mira `RecoveredVsMatch.Current`).

## Grabación pasiva (F4)
`RecoveredLegacyRecorder.cs`: solo con theme 6, WS entrantes de sala/match y las respuestas de la partida, a `server_replies/legacy_s29_*.json`; tope 12 por tipo, 80 en total. Sirve en cualquier cuenta: **una sola 1v1 o 3v3 desde una cuenta de rango alto con este port dejaría grabado lo que falta**. Sin probar con WS real: 1040, 1131 y 1210 (la partida de hoy no abrió WS). `StartMatch1040` (rival humano) está escrito por analogía con las salas y tampoco se ha probado.

## Pruebas
Build final (commit 37ab161), Player en vertical, sin red en los simuladores:
- `vsmatch sim 1` (S28, con PK): fases 90-90, 213-209, 237-237 → empate/gana/empate, igual que los `pk_results` reales de esa partida (1/2/1 con 90/213/237, `uploads/Logs_frida_v3/LOG_NET_uddp.txt:1178`); rival 4954. Efecto de victoria visible en captura (`20261222_174333_*`, build anterior al último ajuste).
- `vsmatch sim s29` (partida real de hoy): llega a resultados, 2000 vs 1780, con Great/Bad del rival (`20261222_173927_*`, misma salvedad).
- `teamvs sim29` (theme 6, 3v3): llega a resultados sin excepciones; fases 804-827 y 706-714 → pierde las dos. Compatible con el `result` 0/0 que envió el cliente real (`uploads/Logs_frida_V4/LOG_NET_udp_V4_2.txt:3805`), pero no es prueba concluyente: aquí el jugador propio es botplay y sus puntos (el real envió 282/240) no son los mismos. Captura `20261222_180018_1`.
- `vssim` (el simulador antiguo, rival inventado) no se pasó: se usó `vsmatch sim`, que recorre el flujo real de 1v1.
- Con theme 6 y sin config, la partida no muestra efecto Legacy: el original tampoco hace nada si la config es null.
- Los rivales y aliados de 3v3 siguen filtrándose por instante de golpe y no por nota (`RecoveredTeamVsBattle.cs:143-146`); ese registro no trae `ts` en todas las acciones.
