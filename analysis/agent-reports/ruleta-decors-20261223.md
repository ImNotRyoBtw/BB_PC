# Ruleta de eventos, Summon, godentry y decoraciones de rol (23-dic-2026)

Nada declarado como aprobado: falta que el usuario lo vea en el Player. Todas las pruebas son simuladas o de solo lectura; ningún POST que cambie estado.

## 1. Ruleta tipo 1/3: centro y filtro gris

**Qué hay en el original**
- El recuadro crema con el "?" es el estado sin celda elegida: `RefreshData` (0x2689930) llama a `SetHaloPos(-1)` y este a `InitShowReward` (0x2689F38). No faltaba nada ahí.
- Al elegir una celda de rol, `ShowRewardByModel` (0x268A054) pinta el rol vivo: `RoleDecorContainer` → `RoleDisplayCamera` (ortográfica, 2,0) → `RenderTexture` 318x328 → `RawImage` `PreviewImage/RoleDisplay`. Las vistas 2 y 5 del `RewardDisplay` "Roulette" son null.
- Filtro gris: `S8HolidayDrawButton.SetFinished` (0x2941F2C) → `SetGrayOn` (0x2942150); lo quitan `ClearState` (0x2941DB8) y `OnDisable` (0x2941D70). Es `BlackAndWhite.OnRenderImage` (0x26BC98C) con `PostEffect/BlackWhite`: gris (0,2125 / 0,7154 / 0,0721) dentro de `GrayEffectRect`, sin tocar `GrayEffectIngoreRect`.

**Qué se ha portado**
- `RecoveredHolidayEvent.cs`: rol animado del centro (`ShowCenterRole`) con cámara, textura, escala y altura máxima leídas del pack; filtro gris (`RefreshGray`), que se apaga al salir de la página.
- `BBPCBlackWhiteRect.shader`: misma fórmula. Diferencia: el original es un efecto de cámara; aquí es una capa entre el diálogo y los avisos.
- `RecoveredDynamicRoles.cs`: si quien preparaba un rol lo cancelaba (al girar la ruleta), el que esperaba recibía "Role preparation failed" y el centro quedaba vacío. Ahora lo retoma.
- Driver: `holidaycell N` elige una celda sin tirar.

**Visto:** centro con dos roles distintos, y celdas en gris con las 10 ganadas y el artículo repetible en color. El "invalid text!" del título viene del servidor.

El premio de tipo 5 (decoración) en el centro está en el punto 4.

El gris se apaga al pasar a Tasks (visto).

## 2. Menús frente a las capturas 6.1

| Menú | Diferencia | Evidencia | Estado |
|---|---|---|---|
| Summon | Premios pequeños y diálogo 20 px más bajo | `rewardDisplayPrefab` = `SummonIntroductionDialogReward`, 123,85x93 con icono 66,3 / 58; el port usaba `TrialRewardSmall` (32 de alto) | Corregido: mismas medidas y posiciones que la captura |
| Summon | Use x3 y Use x10 en color sin reliquias suficientes | `SummonIntroductionDialogBase.<Refresh>b__21_0` (0x2B85468): `notEnoughRelicSprite` = `button03` y botón desactivado | Corregido |
| Summon | "Slay God" en una línea; en el móvil, en dos | Mismo prefab, texto y tamaño; el ajuste automático queda justo en el límite del hueco (150) | Sin tocar: depende de la resolución |
| Sala Boss | Tras el jefe se transparentaba el panel VS | `level13` Main Camera: color sólido (0,0,0). En el port la sala cuelga de la página VS | Corregido (fondo negro bajo `Main Canvas`); visto en 20261223_154607_1 |
| Sala Boss | "Corruption 12/18" frente a "BOSSES 0/18", tres jugadores frente a uno, otro jefe | Datos de la simulación grabada (S28, sala de 3) | No comparable: hace falta la sala de un jugador |
| Sala Boss | Mancha morada con orejas blancas sobre "Edit Team" | Es `bf_ex_glitchedfinn`, tercer rol del jugador simulado de la derecha: su bundle trae ese portal morado | No es un fallo de la sala |
| Bosses This Week | Solo cambian los jefes de la semana | Rotación del servidor | Sin tocar |

Sin comparar: el estado de la sala con un solo jugador (YOU y los dos huecos "+"), porque la simulación siempre trae tres.

## 3. `EntryEffects/godentry`: malla propia g1/g2

- El conversor (`tools/freeplay/EntryEffectWorker.cs`, las dos copias iguales) exporta ahora `meshData` (vértices, submallas, normales, uv, colores) cuando el MeshFilter usa una malla del propio bundle. En godentry son g1 (22 vértices) y g2 (20), en 8 nodos.
- `RecoveredEntryEffectPlayer.OwnMesh` la reconstruye.
- Sus materiales usan `Particles/Standard Unlit`, que no entra en la build (ningún material del proyecto lo referencia) y caían al material por defecto. Nuevo `Assets/BBPC/Resources/Shaders/BBPCParticlesStandardUnlit.shader`.
- Visto en la prueba 20261223_153130 (6 y 7): anillo, plumas y los rayos de luz empezando a salir. En 20261223_161436_4 a 7 (lanzado con `eeplay` sobre un 1v1 simulado), los rayos ya con intensidad y translúcidos, sin manchas opacas. No visto: como efecto de entrada real al empezar una partida, ni comparado con el original.

## 4. Decoraciones de rol en partida

**Dónde las muestra el original.** 1v1 (`VSRoleAnimationPresenter.UpdateDecorAsset` 0x2D69F2C) y Trial, solo el rol propio (`TrialAnimationPresenter.UpdateDecorAsset` 0x2A98664 sale si playType != 1). También en la canción normal con el BF equipado (`GameRoleAnimationPresenter.InstantiateBfByIndex` 0x2D0EC3C). **En 3v3 no (contradice el encargo)**: ninguna clase de `TeamVS*` llama a `UpdateDecorFromPrefabWithAnchors` ni a `LoadRoleWithDecor`; el encargo lo daba por hecho.

**Evidencia usada**
- Datos: `decor_info` con claves 2, 7 y 9. Decoración normal: su bundle, prefab `Decor`. GF como decoración: bundle de `as_decor_info`, prefab `gf_play`.
- Se bajaron 14 bundles reales del CDN (13 decoraciones y 1 GF): todas las decoraciones son SpriteRenderer + Animator con `Idle` y `PlayWithBpm = true`, clip sin bucle.
- Jerarquía (typetree `level11`, `level36`): `Content > {Role, Decors > CenterTop (2, orden -120), LeftBottom (7, -110), RightBottom (9, 160)}`.
- Posición (0x26348FC): pivote del rol + ancla del rol + ancla de la decoración, z = 0.
- Espejo con el rol en el lado Boss (0x2D6AB2C). En la carrera lleva la escala y posición del rol (`RaceComponent.resetTrans[1]`).
- Animación al ritmo del idle del rol (0x2D6BA78). Apagadas al entrar (0x2D691FC); se encienden con el HUD (0x2D37F5C).
- Todo depende de `decor_enable`.
- 3v3 en 6.1: en dump.cs los cargadores siguen solo en `VSRoleAsset(s)` y `TrialRoleAsset`; `TeamVSRoleAssets` no tiene ninguno. No hay decompilado 6.1 de esas clases para ver las llamadas.
- Etiqueta del jugador: con decoración arriba se coloca sobre su borde superior (`VSBattlerInfoText.ResetPosition` 0x2A1FA64 + `GetTopDecorPosition` 0x2D72F0C).
- Se encienden al empezar la cuenta atrás (`CurrentMatchStartTs`, 0x2D36EE0).

**Código**
- `Assets/BBPC/Runtime/RecoveredRoleDecors.cs` (nuevo): carga y calcula anclas.
- `RecoveredRolePresentation.cs`: `SetVsDecors`, `ShowVsDecors`, espejo, carrera e idle.
- `RecoveredRoomBattle.cs` y `RecoveredTrialBattle.cs`: carga, cambio de rol y encendido.
- `RecoveredReadContracts.cs`: `animation`, `locations` y `as_decor_info`. `RecoveredDynamicRoles.cs`: límite de la caché de roles de 24 a 36.
- Ruleta, premio de tipo 5: decoración sobre `BF_Default` con las anclas de `DisplayBfModel` (ctor 0x2780F38); lugar 9 si admite derecha, 7 si izquierda, si no 2 (`RecoveredHolidayEvent.ShowCenterDecor`, `RecoveredSkinPreview.ShowDecor`).
- Pruebas: `BBPC_SIM_DECOR=1` pone en la simulación tres decoraciones reales (`Sim/role_decors_sim.json`); `holidaydecor N` enseña una de Navidad en el centro.

**Visto**
- 1v1 simulado (20261223_155335_4 a 7): GF, Amy y Mini Ghost en los dos lados, espejados en el izquierdo. GF y Amy detrás del rol; el fantasma, delante.
- Trial (20261223_155946_5 a 7): solo en el rol propio; el del creador, sin decoraciones.
- Etiqueta del jugador por encima de la GF en los dos lados (20261223_161920_4 y 5).
- **Diferencia con el original en el 1v1:** allí se cargan antes de empezar. Aquí convertir cada una por primera vez tarda 3-6 s y bloquearía la carga frente al reloj del servidor, así que van en segundo plano con prioridad baja. Con la caché vacía la carga siguió en 2,7 s y las decoraciones aparecieron entre los segundos 9 y 18 de la canción (un tirón de 107 ms en ese tramo del log). Ya convertidas están desde la cuenta atrás (sección 5).

- Centro de la ruleta (20261223_160447_1 a 5) con decoraciones reales de `christmaseve_2026`: globo y perro dormido, bien. "Standing Dog" no se ve: su ancla en el lugar 9 (1,73 + 0,62 = 2,35) cae fuera de la cámara (medio ancho 1,70). Sale de los datos del servidor con la misma fórmula que las otras dos; sin captura del original para confirmarlo.
- Las ruletas grabadas no traen premios de tipo 5: solo se ha visto con el comando de prueba.

**No visto:** encendido tras un efecto de entrada, cambio de rol a mitad de canción, temporada de carrera, y una partida real con decoraciones equipadas de verdad. Las posiciones no se han podido comparar con una captura del original: no hay ninguna con decoraciones.

**Sin portar**
- Los efectos que apagan decoraciones (`MidEffectController` d__20/22/24, `KillEffectPresenter`, `VSRoleFateEffectPresenter`, Tom & Jerry) no existen en el port para 1v1. El que sí existe (`GeneralKillEffectByMidConfig`) no las apaga en el original, así que siguen visibles. En Trial, `GodKillEffect` apaga las del creador, que no lleva.
- Editor de equipo: `RecoveredRoleDecors.Prepare` ya sirve para cargarlas; falta colocarlas en esa vista. El menú de decoraciones está en la sección 5.

## 5. Segunda tanda: el resto de pantallas

**Sala privada y sala Boss: el original no carga decoraciones de rol, no hay nada que portar** (leído en el decompilado 6.0.6, sin captura del juego original).
- `RoleQueue`, `FightPlayerInfo*`, `PlayerInfoCell*`, `RoleComponent`, `RoleDisplayPresenter*`, `PlayerResultComponent*`, `OnlineVSLoadEffect*` y `CorruptInfoCell*` no mencionan "Decor": reciben solo los prefabs de rol (`RoleDisplayPresenter.LoadAssets` 0x2A516DC).
- `RoomDecorPresenter`, en la sala privada, es la decoración de la sala, otro sistema.
- `BossDisplayCell.RefreshBossCell` 0x2C31F24 llama a `LoadRoleWithDecor` con el diccionario a null, y con null `LoadDecors` solo limpia.
- `ArenaDynamicBFGroup.LoadRoles` 0x29B74A8 crea los roles solo con la ruta del bundle.

**`OperationCanceledException` en la consola: causa y arreglo**
- Causa: al cancelar una conversión, `ConvertRole` lanza esa excepción y `RecoveredDynamicRoles.PrepareCore` la registraba siempre como error, aunque cancelar fuera lo pedido. En la tanda de las 16:14 la provocaba `LoadVsDecors`, que cancelaba al empezar la canción y perdía la conversión.
- 960bf80 quitó solo ese caso (el 1v1 ya no cancela a medias). Cambiar de celda en la ruleta o salir de una pantalla la habría seguido sacando.
- Ahora una cancelación pedida deja una línea normal (`conversion cancelada`); los demás fallos se siguen registrando como error.
- Forzado en 20261223_164022: dos roles fuera de la caché y cuatro cambios de celda seguidos en la ruleta. Tres conversiones canceladas a medias, 0 `OperationCanceledException` en el log, y el rol elegido al final se convirtió y se vio en el centro.

**Canción normal: el original sí las muestra, con el BF equipado**
- `LoadingPresenter._StartLoadPlayRoom_d__20` carga el BF equipado (`TryLoadSelectedPrefabAsync`) y sus decoraciones (`PlayRoomDecorAsset.LoadPrefabs`). Adventure hace lo mismo (d__24).
- `GameRoleAnimationPresenter.InstantiateBfByIndex` 0x2D0EC3C: si la canción trae `asset_flag & 1` (`SupportCustomBF`) y el BF equipado no es el de por defecto, sustituye al de la canción en todos los `bf_index`. En el catálogo local lo traen 2607 de 3332 canciones.
- Van quietas: `SetDecorAnimEnabled(false)` 0x2D72708 apaga su `Animator`.
- El port no usaba el BF equipado en canción normal; hubo que portar eso primero.

Código: `RecoveredRoleDecors.PrepareOwnBf` (carga), `RecoveredRolePresentation.SetOwnBf` (colocación), `RecoveredFrontend.PrepareRemoteStageFlow(..., ownBf)`, `RecoveredPlayRoom.OwnBf` y las tres llamadas de `RecoveredAdventure.cs`. Si el rol no carga, queda el BF de la canción y un aviso en el log.

- **Visto** (20261223_164022_2 a 4, canción 5Q71/Vpo8): BF "Old Movie" con GF, Amy y fantasma, quietas, colocadas como en el 1v1. El rol y las decoraciones son simulados (`BBPC_SIM_DECOR=1`, `Sim/own_bf_sim.json`, solo en Development Build).
- **Visto con el BF equipado real de la cuenta** (20261223_170456, 3BR/wKr, "Temp BF", sin decoraciones): sustituye al de la canción y sigue tras el cambio de fondo y GF.
- **Visto en Adventure** (20261223_170710_2, capítulo 1, sección 3, con el rol simulado): el mismo BF con sus decoraciones.
- Repetir canción perdía el BF equipado (el botón preparaba la canción sin él); corregido. **Visto** en 20261223_171334_2 con el paso de prueba `replay`, que llama a lo mismo que el botón sin acabar la canción.
- **(sin probar)** Un cambio de `bf_index` comprobado, y decoraciones equipadas de verdad. Sin captura del original para comparar posiciones.
- La primera vez que se usa un rol, su conversión alarga la carga.
- **Sin portar:** el GF equipado (`SupportCustomGF`, `InstantiateGfByIndex` 0x2D0F56C).

**1v1 y Trial con la caché llena**
- 1v1 simulado (20261223_164545): las seis decoraciones ya están en "READY?", 0,6 s después del aviso de inicio, y siguen al acabar la cuenta atrás. Se cargaron antes de que empezara la partida.
- Trial (20261223_164724_2 y 3): "YOU" queda por encima de la GF del rol propio. El creador no lleva decoraciones y su nombre queda sobre su rol.

**Menú de decoraciones de Skins (solo lectura y dibujo)**
- Original: `DecorativePanel` (0x2C3DD3C a 0x2C40A98) dentro de `CustomBfPanel`, `DecorButton`, `DecorTripletCellView` y `DecorHelper.GetCellStateByModel` 0x2DA67C8. El panel ya venía en `navigation.json`; la fila de celdas se ha sacado con `UiPackWorker` del mismo bundle que el editor de equipo y se ha añadido al pack `8cc8a349...`.
- Código: `RecoveredDecorPanel.cs` (nuevo), `RecoveredSkinsScreen.cs` (los tres botones lo abren) y `RecoveredSkinPreview.cs` (el rol de la vista previa ya lleva sus decoraciones).
- Tocar una celda cambia solo la vista previa; al cerrar vuelve lo equipado. "Elegir" en una celda hace lo mismo y avisa de que equipar no está disponible: no envía nada.
- **Visto** (20261223_165618 y 20261223_170033, con el rol y las decoraciones simulados): abrir en los tres lugares, marco del lugar abierto, lista, cambio de vista previa, quitar la decoración, cerrar, y salir y volver a entrar en la pantalla. Estados de celda vistos: disponible, en vista previa, en uso, en uso en otro lugar, no disponible y "Using GF".
- **Visto con toques por coordenadas** (20261223_171826): el botón izquierdo abre el panel, una celda cambia la vista previa, "Elegir" saca el aviso, el orden cambia la lista y el botón rojo cierra. El editor de equipo, que usa el mismo pack, sigue abriendo.
- **(sin probar)** Una cuenta con decoraciones propias.
- El botón de la primera fila queda algo tapado por la segunda. Son las medidas del prefab; no hay captura del original para compararlo.
- **Sin portar:** equipar (`_OnUseClick_d__37` 0x2C410C8 → `UserProfileManager.UpdateBFAsync`), la etiqueta NEW y las decoraciones del editor de equipo (tipos GF y Ornament).
- **Corregido: elegir un BF ya no manda `"decors":{}`.** El original reenvía las decoraciones puestas (`ConvertBFToPostInfo` 0x28B3D30) y el port mandaba siempre vacío, con lo que podía quitarlas en el servidor. Ahora `RecoveredBfOperation` y el guardado de equipo comparten `RecoveredRolePostInfo.Append`, y `Services.BfDecorSource` da el rol con lo puesto. Comprobado fuera de Unity con cinco cuerpos (BF con y sin decoraciones, GF, Revive, equipo). No se ha enviado ningún POST. Diferencia: se mandan las puestas, no las de la vista previa, porque equipar decoraciones sigue sin portar. GF y Revive siguen con `{}`, sin contrastar con `UpdateGFAsync`/`UpdateReviveAsync`.

**Comprobaciones finales (23-dic, 17:35)**
- "Elegir" un BF propio en el Player, con `BBPC_DRYRUN_TEAM=1` (escribe el cuerpo en el log y no envía): cuerpo correcto con dos roles propios sin decoraciones, 0 excepciones. El caso con decoraciones solo se ha comprobado fuera de Unity.
- Referencias en YouTube: `A6BWvx4ZK1A` (pantalla de skins, botones "+" sin decoraciones puestas), `IooPIo-BCAA` (editor de equipo, los mismos "+" y botón verde), `wbTSOMRLTmo` (3v3: ningún rol con decoraciones en los 7 fotogramas mirados, coherente con el decompilado). No apareció ningún vídeo con decoraciones puestas, así que sus posiciones siguen sin comparar.
- Los "+" dependen del rol: el servidor da lugares a `bf_temp` (2, 7, 9) y `boss_huggywuggy` (7, 9), y ninguno a `bf_s28_bird`.
- `bbpc_cli.py build` borra la build temporal al terminar; para entregarla hay que usar `test ... --rebuild`.
