# VS rango alto y PlaySoon (solo lectura)

## 1. Panel VS con rango alto (Beat God)
- Foto: `uploads/Skin_Name_change_and_Season buttons/Screenshot_20261130_093151.jpg`. Muestra Boss Fight (Open in 4 Day(s)), Super Boss (Open in 8 Hour(s)), Grand Dash 7/11, Entry Effect, Friends, Edit Team, Summon, Clan, Private Room. Rango con icono de halo (GodImage, rank >= 800).
- Solo WorldBoss depende del rango: `WorldBossButtonStateSelector.GetPeriodState` (VA 0x2909D40, `Pages/MainRoom/SeasonPanel/WorldBossButtonStateSelector.c:63` usa `VSRankModel.GetRank`). Si `rank < cur.MinRank` devuelve DEFAULT = NoIncoming (boton oculto).
- Port: `RecoveredSeason.cs:61` (`playerRank`), `:93-94` (`min_rank`), `:31` (parseo `world_boss_entry.min_rank`). Replicado.
- Rango 100-800 no decide BossFight, TeamVS ni Holiday: solo usan timestamps/season_id (`RecoveredSeason.cs:65-80`; Ghidra `BasePeriodDisplayButtonStateSelector.c`).
- El rango solo pinta RankBar: `RecoveredVsHome.cs:84-106` (GodImage si rank >= 800, `:106`). `entries[]` no aparece en el port como lista de modos.
- Ghidra `_global/VSNormalPanel._LoadData_d__17.c:201-218` (MoveNext VA 0x2750C3C): un bool de +0x79 controla SetActive de un GameObject; otro SetActive = `GuildManager const(0xb8) <= VSGameManager.CurrentSeasonID`. NO verificado en el port (`RecoveredVsHome.cs:132-143` solo maneja PrivateRoom y RedIconImage). Falta identificar el objeto.
- No verificado: Grand Dash, Entry Effect y Friends no están en `RecoveredSeasonPanel.cs:14-15` (Names: 3V3/BossFight/WorldBoss/HolidayEntry). Supongo que son botones estáticos de navigation.json; no lo comprobé.

## 2. Botón gris "VUELVE PRONTO" (Free Song)
- Foto: `uploads/Free Song/25時_2026-11-30-09-36-36.jpg` (contador 09:23:23, botón gris, "Ahora no" debajo).
- `UiPacks/c2896daa.../pack.json`: `PlaySoonButton` tiene `"button":true`, image color [1,1,1,1], sprite `annh_-2659822508786712242`. No exporta el componente Button (ni transition, ni colors, ni interactable).
- Port `RecoveredUiBuilder.cs:92`: fuerza `interactable=false` y `transition=None`. `:97` asigna targetGraphic. Resultado: sin tinte al pulsar y sin gris propio (sprite blanco).
- Ghidra: no encuentro el string "PlaySoon" en `1_GHIDRA_legible_Assembly-CSharp` (grep). Por eso no sé si el original usa ColorTint (pressedColor) o SpriteSwap.
- Conclusión: el oscurecimiento viene del Button original (probablemente ColorTint pressedColor/disabledColor), pero no está confirmado. Para confirmarlo hay que leer el typetree del Button del prefab en el bundle (UnityPy, sobre copia).

## Qué cambiar
- Leer typetree del Button de PlaySoonButton (m_Transition, m_Colors, m_Interactable) desde copia del bundle del Free Song antes de tocar nada.
- `RecoveredUiBuilder.cs:92/97`: si el original usa ColorTint, aplicar transition/colors reales en vez de forzar None; interactable según el original.
- Exportar transition/colors del Button en el conversor (pack.json). Eso es zona de la sesión MCP (StagePackWorker.cs): pedir permiso al usuario.
- Confirmar en navigation.json que Grand Dash/Entry Effect/Friends son estáticos y no dependen de rango.
- Identificar el objeto del bool +0x79 y la condición GuildManager 0xb8 vs CurrentSeasonID en `VSNormalPanel._LoadData` y compararlo con el port.
