# Bundles UI de CDN en logs Frida V4 (13-dic-2026)
Hallazgo clave: las URLs `cdn.../beatmusic/ui/android_*.assetbundle` aparecen SOLO en la respuesta de GET /app_config/dynamic (V4 linea 61, 2729, 2881; V4_2 linea 53): 51 android (+51 ios) = catalogo, no descargas. Fuera de esas lineas no hay rastro de descarga (md5 buscado): "descarga no observable en V4". `S8RoleDialogRemote_Exhibition` sale en shop/goods (V4:138). Corrige el "102 bundles / 4 repeticiones" del resumen (son re-peticiones del config).

| Clave del config | Bundles | Port |
|---|---|---|
| season_hotfix_bundle[27/28].main/attract/teamvs | S27/S28_config, _attract, _teamvs | (a) RecoveredSeasonHotfixLoader/TeamVs |
| season_guides.*.remote_prefab_override / remote_background_prefab_override | S27/S28_SeasonIntroduction* Preset | (a) RecoveredSeasonIntroduction (Remote(...)) |
| collection_info.<id>.remote_prefab | S27/S28 RoleDialogRemote, *BossClearDialog(Remote) (S27,S28,School26,BloodMoon26,Halloween24/26,BlackFriday26) | (a) RecoveredRoleCollectDialog / RecoveredBossFight (por config; solo faltaba el grep por nombre) |
| holiday_activity.main_window / popup_window | *EventDialog, *PopupDialog (5 eventos) | (a) RecoveredHolidayEvent (popup solo Holiday) |
| holiday_background_replacement.background_prefab_pack | BeachParty/PirateBash/Halloween/BloodMoon/BlackFriday _VSBG | (b) -> PORTADO ahora |
| holiday_background_replacement.background_pack | BlackFriday_85a... etc. (4 sprites bossfight_*) | (b) no portado (HolidaySpriteReplacer, bossfight) |
| holiday_activity.playroom_config | *26Config (PlayRoomConfig: coin light/dark sprite + audio, VSPlayRoomCoinManager) | (c) el port no tiene monedas VS |

## Cambio
- Original: VSPanelBgPresident.TryReplaceForHolidayIfValid -> GetHolidayBGInfo -> HolidayHelper.GetVSDynamicBackground (id = actividad de la season); SetBG pone el prefab y apaga la imagen.
- `RecoveredHolidayVsBackground.cs` (nuevo, agregado en RecoveredSeasonPanel.Initialize): con Season.activity_id vigente lee el config, Ensure(pack, "bg:<name>") y monta con RecoveredVsBackground.Attach (ahora destruye el fondo previo de season). UiPackWorker (tools\uipack, compilado) acepta raiz `bg:` (va a bgs[] y scenes[]).
- Prueba: BBPC_SIM_HOLIDAY=blackfriday_2026 (hoy no hay evento vigente en el servidor; sin la variable no cambia nada). Captura `_mcp_data\shots\20261213_011221_2.jpg`: la VS pasa del fondo S28 (escalera Sonic) al de Black Friday (puestos, sol, animado).
- Diferencias/no verificado: no comparado contra foto original de ese fondo; escala/orden como el vsbg de S28 (camara 896/5); animaciones no vistas en movimiento; el log [BBPC.HolidayBg] no salio en Player.log (efecto si visible). background_pack (bossfight) y playroom_config pendientes.
- Build copiada a Builds\claude-latest. Commits: 5a2b308 (WIP) + final.

## Tanda 2 (13-dic, background_pack / playroom_config / log)
- Paso 0: UiPackWorker.cs de tools\ (raiz) era superset de la copia versionada (solo faltaba la raiz `bg:`); sincronizado, exe recompilado, commit 8bc6c3f.
- background_pack (HolidaySpriteReplacer, Ghidra 0x293DD70/0x293DEE0): Control -> HolidayHelper.SpriteTools.LoadSprites (bundle del evento activo, LoadAllAssets<Sprite>, claves = enum HolidaySprites en minusculas) -> TryReplaceImmediately: Image.sprite = sprite y color blanco. Mapeo del prefab BossFightPrepare (typetree x.txt): key1 TOP_BG->BgImage, 2 BOTTOM_BG->Stage, 3 CENTER_BAR->NameImage, 4 LIGHT_EFFECT->BgLightImage. No portados: VS_PANEL_BG (key0) y TEAMVS_BANNER (key5 -> Banner de TeamVS).
- Port: `RecoveredHolidaySprites.cs` (nuevo; Load/Replace) + `RecoveredBossFight.HolidaySpritesRoutine` (al abrir Prepare) + UiPackWorker raiz `sprites:all` (exporta todos los Sprite, escena vacia). Bundle android_BlackFriday_85a3... = 4 sprites (828x1792 x3 + 297x297).
- Prueba: BBPC_SIM_HOLIDAY=blackfriday_2026 BBPC_BOSS_SIM=1; log `[BBPC.HolidaySprites] ... sprites=4` + 4 reemplazos; captura `_mcp_data\shots\20261213_013507_1.jpg`: sala boss con fondo Black Friday (rebajas, banner "Black Friday", luz). La primera conversion tarda >12 s. No comparado con foto original.
- playroom_config (*26Config = bundle con MonoBehaviour PlayRoomConfig: lightSprite `coin`, darkSprite `coin-h`, audioClip `SE`): lo usa VSPlayRoomCoinManager.InitActiveData(GetPlayRoomConfig(activityID)). "Monedas de VS" = Race Coin / Coin Frenzy: monedas sobre notas en partida VS (1v1, team, boss, GodSlay) con puntuacion y Fever (ReportFeverResult). activityID = VSActivityModel de la partida (VSGameManager+0x48+0xd8+0x18); NoActivity() si vacio. Los datos (VSRaceCoinModel: NoteConfigs, Fevers por activityID, CheckOffset) salen de GameConfigure.RaceCoinModel del stage (VSRaceCoinManager.DownLoadBundle/LoadBeatMap), no de /app_config ni de la red grabada (sin rastro en V4). Solo con evento VS activo; no existen en VS normal.
- NO portado: requiere extraer RaceCoinModel de los bundles de stage (StagePackWorker = zona MCP) + presenters CoinFrenzy/VSScoreChange.
- Log [BBPC.HolidayBg]: si sale, pero en %TEMP%\bbpc_mcp\Player.log (bbpc_cli test usa ese log; el de LocalLow es del juego lanzado a mano). Verificado: `[BBPC.HolidayBg] fondo de evento blackfriday_2026 -> BlackFriday_VSBG`.
- Build copiada a Builds\claude-latest. PORTING_NOTES.md (_mcp_data esta en .gitignore): nota añadida abajo.
