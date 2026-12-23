# HitTips y caja sorpresa del PK (22-dic-2026)

Direcciones: VA. `6.0.6` = Ghidra legible de Assembly-CSharp; `6.1` = `analysis/m0/ghidra-6.1`.

## 1. HitTips ("Hit it! / Don't Hit!")

### Original
- Clase `PlayRoom.NoteUI.TipsMask`: `ReSetTipsUI` (6.0.6 0x2845330) pone `hitTips.sprite = SceneConfig.tipsIcon` (+0x68) del ui_config activo; si es nulo queda el sprite del prefab ("yd"). No mira play_type, bando, rol ni perfil: **el panel es igual en los dos lados**.
- Jerarquía `MainCanvas/UI/TipsMask`: velo negro alfa 0,298 a pantalla completa; `HitTips` en (0,350) 828x369; `CountDownImage` en (0,-168,8) 757x364; `CustomTips` apagado.

| Modo | Escena | Nodo en el prefab | Se oculta en |
|---|---|---|---|
| VS 1v1 | level11 | encendido | `DismissCountDownPanel` 0x2D38070 |
| 3v3 | level22 | encendido | 0x2B22198 |
| BossFight | level15 | encendido | 0x2C07E48 |
| WorldBoss | level19 | **apagado**; lo enciende el callback de los efectos de entrada (0x2A8A024) | 0x2A835A0 |
| Trial challenge | level36 | encendido | 0x2A9D4F4 |
| TrialPlayRoom | level35 | **no tiene HitTips** | 0x2AA3E70 |

- Dura desde que se entra a la sala hasta que arranca la partida (`start_ts + 4 periodos + 16 ms`). Desaparece de golpe, sin animación.
- Con efectos de entrada se apaga al empezar (`CheckGameSyncStart` 0x2D3653C) y el callback lo vuelve a encender si la partida no ha empezado (0x2D3D0DC).
- `ChangeCountDownImage` 0x2D38968 → `CountDownContainer.GetSprite` 0x284247C: índice 0 y 1 = READY, 2 = SET, 3 = GO.

### Port
- `Assets/BBPC/Runtime/RecoveredHitTips.cs` (nuevo). Una llamada `Attach` en `RecoveredVsHud.Build` (1v1 y Trial challenge), `RecoveredTeamVsBattle.AttachSession`, `RecoveredBossFightBattle` y `RecoveredWorldBossBattle`.
- `UiConfig/{white,black}/tips.png`: `tipsIcon` exportado de los dos bundles ui_config (white "Prompt" 828x368, black "yd" 828x372).
- READY/SET/GO de las salas online pasa a salir en su sitio (y = -168,8) en vez del de la sala offline (y = 284), que se pisaría con el panel. Reloj y sonidos no cambian.
- **Cuenta atrás mezclada ("PREPARE" y luego "SET / GO"), corregido.** Venía de mis builds de prueba con 9f2152b (antes de ese commit el port ocultaba `UI/TipsMask` entero en todos los modos, y la `claude-latest` de las 20:46 no lo lleva). Esa versión dejaba el sprite del prefab (el PREPARE de la variante black) durante la espera y pasaba a la lista white al empezar a contar. Según Ghidra 6.0.6 y el prefab, el original tampoco toca la imagen hasta `CountDownStartTs` (`currentCountdownIndex` = -1), así que la espera enseñaría PREPARE. No está observado: en la partida real 6.1 ya se ve READY desde el fundido. El port enseña en la espera el elemento 1 de la variante activa.
- `GetSprite` 0x284247C es un `switch`: 0 y 1 → `lista[1]`, 2 → `lista[2]`, 3 → `lista[3]`, otro → `lista[0]` (vacío). `ChangeCountDownImage` solo asigna el sprite: no llama a `SetNativeSize`, y `CountDownImage` trae `preserveAspect` = false con 757x364. Por eso el GO! de white (500x384) sale ensanchado, también en la partida real.
- La lista se carga entera de una sola variante (como `ReSetUIConfig` 0x284222C) y se fija al montar el HUD. La imagen de la sala offline se mantiene apagada en cada fotograma, también al encadenar partidas.
- Las PNG black `cd_1..3` estaban recortadas (603x190, 526x254, 475x190) y la `Image` de 757x364 las estiraba. Regeneradas con su rect original de 756x364. También las usa freeplay.
- **Fundido del HUD tras los efectos de entrada.** `SetCanvasEnable(true)` (1v1 0x2D37F5C, 3v3 0x2B1FDAC), si `mainCanvas` estaba apagado, pone `CanvasGroup.alpha` = 0 y hace `DOFade(1, 0,5 s)`. `MainCanvas` trae `CanvasGroup` en level8, level11 y level22. Portado en `RecoveredHitTips.FadeIn`. En 3v3 ahora se apaga el canvas entero, como en `Start` 0x2B1F5AC, y no solo el panel.
- Difiere: en BossFight y WorldBoss el port no reproduce efectos de entrada.

## 2. Caja sorpresa del PK

### Original: la hipótesis se corrige en parte
- El objeto es `PkDisplayConfig {Animator displayAnimator, long displayTs}` y viene en `SliderUIInfoConfig.PkConfig` (+0x28) **dentro del bundle `pk_bar` de cada fase** (6.1 `InitSettlementConfig` 0x282BD20).
- `box_id` no dibuja nada (modelo, ToString, informes). `keepsake_id` solo lo usa `PrizeBoxPanel` (`ShowPrizeBox` 0x282A030), otro sistema limitado a las temporadas de índice 18/19 (`get_PrizeWheelMode` 0x2829BB0). El icono que sale al abrirse va dentro del prefab y sus clips: ningún código lo asigna.
- Aparece en `PlayRoomPkPresenter._FinishPk_d__17` (6.1 0x2847128), en cuanto pasa el fin de la fase, según el tema de la temporada:

| Tema | Función (VS / Team) | Qué usa |
|---|---|---|
| 6 (LegacyMix, S29) | `StartLegacySettlement` 0x282C14C / 0x281EC78 | solo `PkConfig`; nulo → nada |
| 5 (S25) | `StartSettlementEffect` 0x282BD40 / 0x281E1C8 | `PkConfig` o la moneda `s25Display` del APK |
| 4 (S24) | `StartCoinTossing` 0x282B70C / 0x281DADC | `HugeKillConfigs.displayConfig` |
| 0/1/3 | `StartSettlementEffectWithoutDefault` 0x282C3A0 / 0x281EEE0 | solo `PkConfig` |
| **2 (S28)** | ninguna | **no hay caja**; además los 5 pk_bar de S28 traen `PkConfig` nulo |

- Se resuelve en `ExecutePk` (fin + 2000 ms) con `DismissTossing` (VS 0x282BC14 / MoveNext 0x282D730; Team 0x281DFA8): trigger Fail → derecha ? RIGHT : LEFT; Win → derecha ? LEFT : RIGHT; resto UP. Espera 1000 ms (tema 6) o `max(0, displayTs-500)`, lanza el efecto del ganador sin esperarlo y a los 500 ms destruye el objeto. Sin objeto, el efecto sale al instante.
- Se instancia en `LegacyController/DisplayParent`, objeto de mundo en (0,0,0) escala 1.

### Port
- `Assets/BBPC/Runtime/RecoveredPkTossing.cs` (nuevo): elección por tema, aparición, triggers, tiempos y destrucción.
- `RecoveredPkSliders.cs`: `Prepare` en PreparePk, `Show` en FinishPk y `Dismiss` antes del efecto del ganador. Vale para 1v1 y 3v3. Sin caja no añade ni un fotograma de espera.
- `RecoveredEntryEffectPlayer.cs`: `Hold` y `SetTrigger` (transiciones del estado actual y de AnyState, exit time). Sin mezcla entre estados: cambio en seco.
- `tools/freeplay/EntryEffectWorker.cs` (fuera de git; el .exe sí está): el modo `pkbar` exporta `PkConfig` a `display/`. Si esa parte falla, la barra se convierte igual. Modo nuevo `pkdisplay` para la moneda del APK. La caché de barras pasa a `-v2`; las `-v1` siguen en disco. `StagePackWorker` no se toca, así que los packs de canciones siguen valiendo.
- `EntryEffects/pk_display_s25`: moneda original (sharedassets8 #513, displayTs 1500), por defecto solo en el tema 5.

### Fallo del conversor corregido de paso
En Unity 2022.3 el `curveCount` de los clips lleva también `discreteCurveCount` en los 16 bits altos. AssetStudio lo lee como un solo número y las curvas constantes se perdían (la alfa de la moneda salía a 0). Corregido en `EntryEffectWorker`. Las 18 conversiones cacheadas de entry-effects que tienen bundle dan un `ee.json` idéntico (salvo el campo nuevo `anyState`). Hay 9 `ee.json` ya hechos con curvas vacías (`entry_right`: `_Color` / `_BloomingColor`); no se han regenerado. `StagePackWorker` no se ha revisado para este fallo.

## 3. Pruebas en el Player (simulador; sin partidas ni POST)

Capturas en `_mcp_data/shots/20261222_*`. "Moneda" = `BBPC_PK_TOSS_TEST=1` (solo Development Build): usa la moneda original de S25 para ejercitar el motor. **No es la caja de S29.**

| Prueba | Capturas | Qué se ve |
|---|---|---|
| 1v1 S28, derecha, normal | `212618_1..8` | Panel con SET y GO, fuera al arrancar. PK sin caja |
| 1v1 S28, derecha, moneda (empate) | `213212_1..8` | READY, GO; la moneda sale al acabar la fase con la barra aún puesta, gira, trigger UP, se desvanece y desaparece |
| 1v1 S28, izquierda, moneda (empate) | `213622_1..8` | Mismo panel; mismo ciclo |
| 1v1 S28, derecha, moneda (derrota) | `215230_1..8` | Trigger RIGHT; el efecto sobre el rol propio empieza 1 s después; objeto destruido |
| 3v3 sim29, derecha, normal (tema 6) | `213939_1..8` | Panel; se oculta en los efectos de entrada y vuelve. Barra sin `PkConfig`: no hay caja y el efecto sale al instante |
| 3v3 sim29, izquierda, moneda (derrota) | `214240_1..8` | Trigger LEFT, efecto 1 s después sobre los 3 roles propios |
| BossFight sim | `220134_1..3` | Panel y READY, fuera al arrancar. Los botones de emoji quedan por encima, como en el orden del prefab |
| WorldBoss sim | `214642_1..3` | Panel solo en la cuenta atrás |
| Trial sim | `214859_1..3` | READY, GO, fuera al arrancar |

- La sala 3v3 simulada trae barras de S28 aunque la temporada sea S29. El lado izquierdo de 3v3 se probó invirtiendo las facciones del JSON en la copia de la build de prueba (restaurado después).
- No probado: resultado Win con moneda, efectos de entrada en 1v1, y la caja contra el servidor.

### Cuenta atrás tras la corrección (una sola variante)

| Prueba | Capturas | Qué se ve |
|---|---|---|
| 1v1 white | `222437_1..6` | READY, SET, GO, fuera |
| 1v1 black | `222653_1..6` | PREPARE, HOLD, START, fuera |
| BossFight white / black | `222914_1..7` / `223130_1..7` | READY, SET, GO / PREPARE, HOLD, START |
| 3v3 white | `223407_1..7` | READY, SET, GO |
| WorldBoss black | `223617_1..6` | PREPARE, HOLD, START |
| Trial black | `223840_1..6` | PREPARE, HOLD, START |

- En todas, el log `[BBPC.HitTips] cuenta N variante=...` da una sola variante y pinta el elemento 1 antes de hacer visible el panel.
- La foto de la espera en BossFight y 3v3 cayó aún en la pantalla de carga: la imagen de la espera es la del 23-dic (`061511` y `061816`, sección 4).
- Sin probar: 3v3 black, WorldBoss y Trial white, dos partidas seguidas y freeplay con las PNG black nuevas.

## 4. Pruebas con la caja real de S29 (23-dic)

Los dos `pk_bar` de S29 salen de la caché del juego 6.1 en el teléfono (`analysis/phone-6.1-20261222/bundles/vs/pkslider`). El conversor los pasa sin avisos: `PkConfig` con `displayTs` 1500, 4 clips (`chest_idle/left/right/up`) y triggers LEFT, RIGHT y UP. La sesión de Legacy los empaquetó en `PkBars/`. **Son simulaciones, no partidas con el servidor.** Capturas en `_mcp_data/shots/20261223_*`.

| Prueba | Capturas | Qué se ve |
|---|---|---|
| 1v1 `s29pka`, izquierda, pierde | `054637_1..8` | Cofre gris pequeño, crece, las barras se van, se abre con la silueta de borde morado, y 1 s después entra el ataque |
| 1v1 `s29pkb`, derecha, gana | `054934_1..8` | Igual con el cofre morado; trigger LEFT y ataque al rival |
| 1v1 `s29pkc`, pierde las dos fases | `060617_*` | Segunda fase: cofre morado, silueta, fondo de caras rosas. Las fotos de la primera se sobrescribieron; el log muestra el ciclo completo y ese tramo lo cubre `054637` |
| 3v3 sim29, derecha, pierde | `060026_1..8` | HUD apagado en las entradas, fundido, READY y GO; cofre gris y efecto en los 3 roles propios |
| Evento de Navidad, 1v1 | `061110_1..7` | Copo en el contador, en las notas con premio y en la fila del resultado |

Comparado con la partida real (`vs1_1.mp4`, 67 a 72 s y 117 a 122 s). Son **estimaciones a ojo sobre los cuadros**; ningún valor del port sale del video (tiempos de Ghidra, tamaño y posición del prefab):

| | Real | Port |
|---|---|---|
| Aparición antes de irse las barras | ~2 s | 2 s |
| Centro del cofre sobre el centro de la pantalla | ~0,09 anchos | ~0,09 anchos |
| Ancho del cofre estirado | ~0,3 anchos | ~0,3 anchos |
| De la apertura al ataque | ~1,2 s | 1 s + carga del efecto |

- El video también mostró que las cuatro teclas se apagan y vuelven con el HUD. En el port cuelgan de la sala offline (`NodesContainer`); ahora siguen el mismo fundido (`RecoveredHitTips.HideKeys` / `FadeIn`).
- Si la partida arranca antes de que acabe el efecto de entrada, el original fuerza `SetCanvasEnable(true)` (`isGaming` = 1 en `Update` 0x2D3653C y `CheckGameSyncStart` 0x2D36EE0). En 1v1 el port no lo hacía y podía empezar sin HUD ni teclas; añadido en `TurnOff`/`TurnOn`. **Solo compilado:** no está en la `claude-latest` de las 06:12 ni visto en el Player.

| Entrada, fundido y cuenta atrás | Capturas | Qué se ve |
|---|---|---|
| 1v1 (efecto de entrada añadido al rival en la simulación) | `061511_1..7` | La pantalla de carga tapa casi toda la entrada; HUD y teclas a media opacidad, READY en la espera, GO y fuera |
| 3v3 sim29 | `061816_1..8` | Entrada sin HUD ni teclas, fundido, READY, SET, y después el cofre gris |

## 5. Qué falta
- Ver la caja en una partida real de S29 desde el port: ahí el `pk_bar` llega por url y md5 del servidor, y se descarga y convierte en el momento.
- S24 (`HugeKillConfigs.displayConfig`) no está portado.
- Sin probar: 3v3 black, WorldBoss y Trial white, dos partidas seguidas, freeplay con las PNG black nuevas, y empate con el cofre de S29.
