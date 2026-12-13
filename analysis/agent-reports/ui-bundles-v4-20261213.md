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
