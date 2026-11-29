# Cuenta nueva: descargas CDN del juego original (uploads/prueba.7z)

Extraido en: C:\Users\elpri\Downloads\BB_PC\analysis\prueba-cuenta-nueva\prueba\
Fuentes: log606cuentaexistente.txt (3973 lineas, cuenta nueva segun nota del usuario) y LogReal606.txt (9844 lineas, cuenta principal). Son hooks BBPC-V4 (eventos http-send / method-enter). Tiempos relativos al primer evento del log (+0 s).
Limitacion: el log NO trae tamanos ni md5 de los bundles (solo URL, id y cuerpo JSON en chars). Los sufijos hex de los nombres (p.ej. _572752e70c) no son md5 verificado.

## 1. Secuencia de arranque (cuenta nueva, log606cuentaexistente)
- +0 s API: common/init/config, app_config/advertise, common/time/sync, POST common/push/token
- +2 s app_config, app_config/dynamic (29445 chars)
- +3 s user/wealth, stage/free, task/battle, shop/goods (TIENDA), task/period/list, user/profile/v2
- +7 s adventure/info; +11 s user/box/list; +12 s role/own (ROLES)
- +14 s gamepad/list (APPEARANCE); +14 s battle/season (VS); +15 s guild/intro; +17 s stage/list, story/list; +18 s common/prompt; +26 s favorite/list; +32 s stage/info; +33 s POST service/log/event
- Descargas CDN: 63 http-send en total, 37 URLs CDN unicas (todas GET).

## 2. Bundles y recursos CDN (base http://cdn.makeawesomeapps.com/mtools/beatmusic/)
Grupo UI/diálogos (RemoteBundleRequest):
- +5.5 s ui/android_s16roledialogremote_exhibition_1022 (sin extension)
- +6.3 s ui/android_ui_config_white_2026052919 (cuenta nueva)
- +16.0 s ui/android_S28_config_572752e70c.assetbundle, ui/android_S28_config_attract_2a803361cb.assetbundle, ui/android_S28_config_teamvs_c3c6ba9df4.assetbundle
- Otros UI vistos solo en LogReal606 (cuenta principal): S28RoleDialogRemote_01c7b820b0, S28BossClearDialogRemote_b6ac5dcaab, Halloween26EventDialog_73e4e7ff50, Halloween26BossClearDialog_8499fb5ce7, Halloween_0769cd9a31, Halloween_VSBG_1078ea4349, S28_SeasonIntroduction{DialogBackground,PageTitle,PageHeroImage,PageNameBox}Preset_*, agoti_cover_efc1a40879, voidMatt_cover_e505c3e7ce, Agoti_0ec3728c6e.
- ui_config_black_2026052919: NO aparece en log606cuentaexistente (0 hits); SI en LogReal606 (6 hits, primera en +0.6 s desde su arranque). La nota del usuario dice que la cuenta nueva baja black: el log no lo confirma. Revisar cual log es la cuenta nueva.
- Season/Halloween/School/BloodMoon/BeachParty/PirateBash: en log606cuentaexistente aparecen solo en listas (lineas 200-208, dentro del JSON de app_config/dynamic), no como http-send. Es catalogo, no descarga.

Grupo roles/skins (SimpleAssetBundleManager.Download / role/*.png via UDID/CommonParams):
- +28.7 s role/cover_slaughtermidnight1030.png, role/boss_corrupted_mordecai.png, role/cover_bossneo-red.png, role/worldboss-matt.png, role/BF_N_aside__0.png (+30.1 s)
- +30.3 s role/android_bf_aux_ski-sport; +31.8 s role/android_0609_death_dusktilldawn; +33.0 s role/android_gf_i_redeye1008 (SimpleAssetBundleManager.SimpleDownload)
- Ruta: "role" = 81 URLs unicas en LogReal606 (mas que cualquier otro grupo).

Note style / note effect (RemoteBundleRequest -> AssetUtils.LoadBundleAsync/DownloadAsync):
- +33.2 s resource/android_keyboard_note_bai_0528
- +33.6 s resource/android_keyboard_effect_bai_0528
- Clases de carga en el indice: PlayRoom.Appearance.GamePadResourceManager._LoadNoteConfig_d__4, _LoadEffectConfig_d__5, _LoadConfig_d__2/_d__3 (GamePadResourceManager.c).

Gamepad / appearance:
- API gamepad/list (+14 s). Los iconos resource/*_iconO.png / *_iconG.png (stickman, nonsense, kapi, jerry, impostor, etc.) son de los gamepads listados; los pide la cadena UDIDManager/URLHelper.CommonParams (sin caller claro, stack truncado a 6 frames).
- Clases: PlayRoom.Appearance.GamePadAppearanceManager (GetInfoAsync, ShowListDialogAsync), GamePadListButton.RequestAndShowGamePadList, GamePadListDialog, GamePadApperanceInfos.

Resources sueltos (RemoteBundleRequest / SimpleDownload):
- resource/android_defeatnew_fix3 (+9.3 s), resource/Android_run (+34.8 s, via POST), otros bundles de resource/android_* (delusion, yourmom, nyan...) en LogReal606.

Beatmaps (BeatmapResourceManager.FetchBPMDAsync/FetchBPMAsync):
- beatmap/7mria7SkGh7vcxztqdh92cEWt30U6LhrOFnLhPZSBVCk3.bpmd (+9.3 s); beatmap/paPik8SPzTgPS41t8Et49TLVteaSOds1jFg9FQmSY8uk6F9ZiLWsxzcmpFXQhqQfpQSeBtKx.bpm (+9.3 s)
- beatmap/YansZwsxXspeix9CkrivbuwWUqMFjEFpkhKvTwpSbGUXL.bpm (+34.9 s); beatmap/pabsLNsrQs4zt4YC8as48fL8UEDhj4F16hg1F6Vh7O.bpmd (+34.9 s)

Imagenes UI (image/*.png): s3_master.png (+13 s), boss0_n_gotosleep__11, boss0_n_aichmophobia__0, Garcello_song1__0, Hex_all_xmas, boss2_n_porcelain__0, huggy_playtime__0, Bob_song3_hell__20 (+23-29 s) = fotos de stage/boss.

Temporada/hotfix: S28 config (+16 s), s16roledialogremote_exhibition (+5.5 s), defeatnew_fix3 (+9.3 s).

## 3. Cruce con el port (grep en Assets/BBPC/Runtime y analysis/agent-reports)
- Ya existe: RecoveredReadContracts.cs:137 (endpoint GamepadList "/beatmusic/gamepad/list"); RecoveredBattleTeamDialog.cs:10-44 (BattleBFTeamEditDialog: escena de UiPack 8cc8a349..., log [BBPC.TeamEdit]); RecoveredNoteEffects.cs (efectos de nota, sin bundle keyboard_note/effect); RecoveredCoverCache.cs (cover de roles/stages).
- No encontrado en Runtime: keyboard_note_bai_0528, keyboard_effect_bai_0528, ui_config_white/black, S28_config*, s16roledialogremote, SimpleAssetBundleManager, RemoteBundleRequest. Esto indica que el port no descarga estos bundles de estilo/config (usa packs locales).
- Reports que ya tocan temporada/UI: analysis/agent-reports/season-panel-network.md, season-panel-decomp.md, season-response-schema.txt, versus-panel-buttons.md, uipack-worker.md.

## 4. Puntos de atencion
- Edit Team / BattleBFTeamEditDialog: en esta captura no aparece bundle propio de Edit Team; el mas cercano es ui/android_S28_config_teamvs (+16 s) y la escena viene de UiPack en el port. Pendiente confirmar si el original pide algo extra al abrir Edit Team (no capturado).
- Roles en idle: solo se capturaron role/cover_*.png y 3 role/android_* (SimpleDownload) en el arranque; no hay evidencia de roles en idle extra.
- Tienda: shop/goods (+3 s) sin bundle propio en esta captura.
- VS: battle/season (+14 s) + config_teamvs (+16 s) + s16roledialogremote (+5.5 s).
- Nota: la version del juego de estos logs es 6.0.6 (catalogo S28/season 28).
