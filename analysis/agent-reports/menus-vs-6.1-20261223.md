# Menús del port frente al juego original 6.1 (23-dic-2026)

Referencia: capturas del móvil en `analysis\phone-6.1-20261222` (cuenta real: no se copian ni se cita el apodo).
Port: capturas verticales 9:16 (`BBPC_SHOT_ASPECT=1`) de la misma build. Solo navegación: no se pulsó comprar, reclamar, intercambiar, invocar ni guardar.
Se descartaron las diferencias de cuenta, idioma y contenido rotativo.

## Diferencias

| Menú | Diferencia | Evidencia | Estado |
|---|---|---|---|
| Inicio | Filas pegadas | EnhancedScroller de `SonglistScrollView` (level3): spacing 20, padding inferior 40 | Corregido (`RecoveredCatalogLayout`, también Story) |
| Inicio | Faltaban los tres iconos de progreso | `SongCellView.RefreshStars` 0x286CDEC; `mainProgressTexB` del ui_config y `progress_icon` | Corregido |
| Inicio | Texto "VERSIONES" inventado; el botón AD no salía en canciones con versiones | `SongCellView.RefreshUI` 0x286CA48, `LocalizedText` "play" | Corregido: JUGAR o AD JUGAR; con versiones abre su lista |
| Inicio | Icono AD viejo | Prefab 6.1: `AD-NEW` | Corregido |
| Barra inferior | Icono de Skins de otra variante | `GameUIConfig.navigationBar` (0x20), `NewNavigationBarController.Awake` | Corregido |
| VS | Iconos de Friends y Edit Team de otra variante | `GameUIConfig` 0x28/0x30, `PersonalEditorButtons` | Corregido |
| VS | Legacy II sin descripción ni conteo propios | `RoleCollectionButton`, `collection_info.description` | Corregido (`BindButtonLabel`) |
| Recompensa, Mi récord, "?" | Chispas azules gigantes por encima | Las dibuja `UIParticle`; el port además creaba el sistema en espacio de mundo | Corregido (`RecoveredUiBuilder`) |
| Recompensa, Mi récord, "?" | La nieve brilla en naranja sobre el fondo oscurecido | GraphicsSettings original: `useHDR=false` en los tres niveles | HDR desactivado en todas las cámaras (`RecoveredNoHdr`) |
| "?" de VS | Faltaban personaje, marco y nombre | `SeasonDisplayDialog.RefreshData` 0x273C1A4 y `RefreshReward` 0x273C554 (`highlight`) | Corregido |
| "?" de VS | Barra de scroll siempre visible y formato del tiempo | `FixSizedScrollerSlider` | Corregido |
| Legacy II | Siluetas y casillas descolocadas | `RoleExhibitionCell.cellSprite` [0] tiene, [1] no tiene | Corregido |
| Team | Barra de scroll siempre visible | `RoleCellSlider` 0x28C2988: solo si no cabe, se oculta a los 2 s | Corregido |
| Team | Botón PINNED con chincheta | `StateSetButtons.Refresh` 0x28B731C: `topbutton02` | Corregido |
| Team, ayuda | Personajes pequeños | `BFIcon` del prefab: 256x245 en (1,8, 30) | Corregido |
| Entry Effect | Mostraba otro rol | Usa `UserModel.BattleBFs[0]` (0x48) | Corregido |
| Entry Effect | Barra de scroll siempre visible | `FixSizedScrollerSlider` | Corregido |
| 3v3 | Premios de equipo sin marco | `BFCoverPresenter` (withQuality=1, useBG=1), `referencedSize` 200x200 | Corregido |
| 3v3 | Los tres premios semanales con el mismo diamante y punto siempre visible | `TaskMileStone.Refresh` 0x28E2A3C: `diamondSpriteByIndex` zs/zz/zd, `obtainedObjects` | Corregido |
| 3v3 | Tiempo sin color | `TeamVSPreparePresenter`: `#FC7828` | Corregido |
| Tienda | Sorteo sin personajes | `RectTransformSpriteScaler` 6.1 0x298F9E4; la posición guardada tiene z=-16128 | Corregido (conversor y `RecoveredSpriteScaler`) |
| Tienda | Paneles de sorteo bajos | `ShopPanel.LotteryArea.CalculatePartHeight` 6.1 0x34F5F74 | Corregido; se recalcula si cambia el ancho |
| Tienda | "Get" tapado por los personajes | `ThemedLotteryPanel/Image/Canvas`: overrideSorting, orden 10 | Corregido |
| Tienda | Puntos del carrusel | `IndexTableManager`: base blanca e indicador rosa | Corregido |
| Tienda | Tiempo sin color | `ThemedLotteryExteriorDisplay.RefreshUI` 0x28DA338: `#FF771C` | Corregido |

## Sin corregir

- **Desplazamiento superior** en Inicio, Tienda, Entry Effect y 3v3 (22 a 40 px): es la zona segura del móvil (`Screen.safeArea`); en Windows no existe.
- **Iconos ADS, FREE y clasificación** en Inicio: el móvil no los muestra; no encontré qué condición los oculta.
- **Botones "+" de decoración** en Team: dependen del editor de decoraciones, que no está portado.
- **Icono de pase** (`GameUIConfig.battlePassIcon`): no localicé el nodo que lo usa.

## No comparado

- **Summon** (13): el botón no aparece con el rango de la cuenta del port. No se forzó.
- **Sala de Boss Fight** (09, 09b, 09c): solo se abrió la lista de jefes en simulación (`BBPC_BOSS_SIM=1`).
- **Skins**: no hay captura de referencia; su botón PINNED usa otro código y no se tocó.

## Comprobación

Capturas comparadas lado a lado con la build del 23-dic: Inicio, Tienda, VS, Recompensa, Mi récord, "?", Legacy II, Team y su ayuda, Entry Effect, 3v3 y lista de jefes. "?", Legacy II, Entry Effect y 3v3 se vieron en la primera build; Recompensa, Mi récord, Team y jefes en la segunda; Tienda e Inicio en la última. No hay excepciones de Unity en los Player.log ni se vio ningún POST de cambio de estado.
Hicieron falta tres compilaciones válidas (más una fallida por un campo inexistente): la segunda por el HDR y el ancho de la tienda, vistos en las primeras capturas; la tercera por el orden de "Get".

## Riesgos

- `RecoveredNoHdr` afecta a todas las cámaras, también en partida: los brillos aditivos quedan limitados como en el móvil. No se probó una canción con este cambio.
- Los packs de tienda con `RectTransformSpriteScaler` se vuelven a convertir una vez (marca `scaler.v1`).
- La build copiada a `Builds\claude-latest` (23-dic, 12:36) se compiló mientras otra sesión editaba archivos de partida, sala privada, audio y Navidad. Incluye esos cambios sin commit, que aquí no se revisaron.
- Los packs locales de 3v3 (`7e4a…93`, `7e4a…97`) y `b055…` usan `RectTransformSpriteScaler` y no se reconvirtieron: siguen como antes.
- Sin comparar: sala de Boss Fight (09b/09c), porque otra sesión tuvo el candado durante más de 20 minutos y no se pudo abrir el juego, y Summon.
- Sin repetir con el HDR apagado: "?", Legacy II, Entry Effect y 3v3 (se vieron en la primera build). No se probó ninguna canción.
- Sin pulsar en una captura: el botón AD de canciones con versiones. Por código, `RecoveredCatalogView.Select` abre el diálogo de versiones antes de cualquier otra comprobación.
- Sin ver en captura: el contador "suma/total" de las canciones desbloqueadas con versiones.
