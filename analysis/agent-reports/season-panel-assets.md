# SeasonPanel: localizacion del prefab original y sprites

## Resultado
- El prefab original del panel VS/SeasonPanel NO esta en el export AssetRipper. Sus 0 prefabs/escenas con SeasonPanel, TeamVSButton, WorldBossButton, BossFightButton, HolidayButton o PeriodicUpdateHandler (Glob y Grep sobre ExportedProject, sin coincidencias).
- El export solo contiene prefabs de stages de canciones (p.ej. Assets\a_prefabs\2025.8.6\supersaiyan0806\*.prefab: bg0/bg1/bg2_o, boss0-3, gf*). No es UI de MainRoom.
- Tampoco hay ningun .prefab/.png con esos nombres en analysis\ (Glob **/*eason*, **/*Versus*: solo capturas versus-16x9/9x16.png y season_19.json / season_271.json en analysis\logreal606).

## Clases del dump (6.0.6, analysis\m0\dumps\6.0.6\dump.cs)
- ISeasonPanelComponent: dump.cs:22941 (interfaz)
- LuckyWheelButton : ISeasonPanelComponent: dump.cs:22972
- RoleCollectionButton : ISeasonPanelComponent: dump.cs:23062
- SeasonPanelContainer : MonoBehaviour: dump.cs:23125 (campo seasonPanelComponents, List<ISeasonPanelComponent>, 0x30)
- SeasonPanelSelector : MonoBehaviour: dump.cs:23206 (containerForSeason SerializableDictionary<int, SeasonPanelContainer>, Selected, UnlockCollectionRole)
- TaskCenterButton : ISeasonPanelComponent: dump.cs:23324
- SeasonPanelPresenter : MonoBehaviour: dump.cs:25983
- NO aparecen en dump.cs: TeamVSButton, WorldBossButton, BossFightButton, HolidayButton, PeriodicUpdateHandler. Los botones 3V3/TeamVS, BossFight, WorldBoss y Holiday no son clases propias con esos nombres; hay que confirmar en el typetree del bundle de UI.

## Como el port recrea UI
- RecoveredUiPacks.cs (clase static RecoveredUiPacks, linea 15): busca el pack en `<persistent>/BBPC.Content606/ui-v1/<md5>/` (generado por Tools/ui_pack_convert.py) y luego en `StreamingAssets/Recovered606/UiPacks/<md5>/` (FindDirectory, linea 34). Metodos: LoadSprite(UiAsset) (linea 58), Find(RecoveredUiData, name) (linea 80).
- RecoveredUiData.cs: modelo serializado del layout original: RecoveredUiData {scenes, row, assets, filterStyle}, UiScene {name, objects}, UiObject (con Image/Text/RawImage/Layout/Canvas/Scroll/Slider...), UiAsset {id, name, type, resource, sha256, ppu, border, pivot}.
- RecoveredUiBuilder.cs: RecoveredUiBuilder.Build(RecoveredUiData, UiScene, Transform parent, Camera) (linea 45) y UseAuthoredLayoutRoot (linea 39). Devuelve RecoveredUiTree con Find(name).
- Falta: no encontre en el codigo ni en el export que pack md5 corresponde a MainRoom/SeasonPanel. Hay que buscar en `StreamingAssets\Recovered606\UiPacks\` o `%USERPROFILE%\AppData\LocalLow\DefaultCompany\BB_PC\BBPC.Content606\ui-v1\` qué md5 contiene el panel.

## Boton VS en el menu principal (codigo actual)
- RecoveredFrontend.cs:120 y :192: MainPage.Versus figura en el orden de paginas (Shop, Versus, Character, Adventure, Home).
- RecoveredNavigation.cs:40: lista requiresModel incluye ".SeasonPanelPresenter" (junto a NameBoxComponent, FriendOrEmojiComponent, RankBar, LoadingIndicator).

## BBPC_HERRAMIENTAS_ASSETS.md
- Pipeline de export de packs: AssetStudio (base de produccion), AssetRipper 2.0.0 (solo experimento v4.18), AssetsTools.NET (contraste). Muestras en analysis\integration-v418\samples\<SID>\.
- No hay una seccion especifica de UI packs/prefabs del MainRoom en ese documento; la extraccion de UI esta en tools\ui_pack_convert.py (referencia desde RecoveredUiPacks.cs).

## Siguientes pasos sugeridos
1. Localizar el md5 del pack de UI de MainRoom (grep "SeasonPanel" en `ui-v1\*\*.json` o en el `RecoveredUiData` serializado de StreamingAssets\Recovered606\UiPacks).
2. Si no existe, extraer el bundle de UI de MainRoom desde BBPC.Content606\transport\<md5> (copia) con UnityPy y volcar el typetree de GameObjects con nombre SeasonPanel*.

## Ampliacion: fuentes de la UI de MainRoom
- analysis\home-ui606: recovery\inputs solo tiene 6 bundles (unitybuiltinshaders, font_assets_all, heavydialog3, lessuseddialog, lightdialog8, toastmessage). No hay SeasonPanel. Scripts: recover_home_dialogs.py, recover_periodic_fields.py (usa recovery\inputs\*.bundle y analysis\p2\inputs\data.unity3d), home-ui606\generated\RecoverHome.cs. typetree\ solo tiene compare_hier.py, inspect_node.py, layout.py.
- analysis\p2\inputs: data.unity3d y source-base.apk. Grep "SeasonPanel" en analysis *.json/*.md: p2-navigation\navigation-graphs.json, m0\dumps\6.0.6\script.json, symbols.json, m1\linkage\linkage.json, p2\object-index.json, p2-navigation\recovery-errors.json, integration-v418\history-source-il-diff.json (solo son nombres de clase/grafo, no prefab).
- XAPK Beat+Battle+Full+Mod+Fight_6.0.6_APKPure.xapk: com.happy.game.beat.music.fight.android.apk (215 MB) + config.arm64_v8a.apk (36 MB) + manifest.json. El APK principal tiene 72 bundles en assets/aa/Android/. Extraidos (copias) a scratchpad\bund\assets\aa\Android\.
- UnityPy (pip install UnityPy) sobre copias: bossassaultdialog_assets_all_632a485d216bde7bf3b6f38523019fd2.bundle (3.8 MB) contiene GameObjects VS, SeasonReward, BossDisplayCell, CellBoss, MileStoneBossAssault, BossTransform, BossAssaultDialog. worldfactiondialog_assets_all_4c22dfe3ef59b478ac2f181992987f54.bundle (180 KB): VSBG, WorldFactionBar, texturas vsback/vsprogress. seasonintroductionpresetshared_assets_all_ab45d97be11860767b4e29af8ffd1496.bundle (8.3 MB): texturas bossfight_s11_trickyLeft/Up/down__N (sin GameObject SeasonPanel).
- defaultlocalgroup_assets_all_714da434d7acffb2e98120efd31b6340.bundle y dialog_assets_all_5d6a7e2be9710b6c0e3d2fa7d657939c.bundle: 0 coincidencias para seasonpanel|teamvs|worldboss|bossfight|holiday|periodicupdate|mainroom|season.
- Conclusion: el GameObject SeasonPanel no esta en ninguno de los bundles revisados. Candidatos sin revisar: los 70 restantes de assets/aa/Android/ (p.ej. navigation/main room, lightdialog*, heavydialog*). Script de escaneo: scratchpad\scan_bundle.py (python scan_bundle.py <bundle> "<regex>").

## Escaneo completo de bundles del APK (72 de assets/aa/Android + assets/bin/Data)
- Script: scratchpad\scan_all.py (python -I con site-packages de usuario en argv). Copias en scratchpad\scan_all\files.
- assets/bin/Data del APK: NO contiene level*/sharedassets*/globalgamemanagers; solo Managed\ (global-metadata.dat, Resources), ScriptingAssets.json, boot.config. Son il2cpp; no hay escenas ahi.
- Coincidencias (GO o MonoBehaviour con SeasonPanel|TeamVS|WorldBoss|BossFightButton|Holiday|PeriodicUpdate|PeriodicGameMode): 6 de 72 bundles.
  - lightdialog29_assets_all_a330a658d7f544f812fb621367613a78.bundle: 14 (WorldBossDisplayDialog, GuildWorldBossPrepareDisplayDialog, WorldBossGuildLeaderboardItemCell, NoWorldBossKeyConfirmationDialog)
  - guilddialog_assets_all_b0e20404523d34863f22dab5efa1ec46.bundle: 9 (BossFightButtonStateSelector, GuildWorldBossButtonStateSelector, ChooseGuildTeamVSFactionDialog)
  - otherdialog_assets_all_b64add856e54e0417b375a1a30b1b377.bundle: 9 (DebugVSGameRoomWorldBossPanel, Worldboss)
  - lightdialog11_assets_all_52ed5bcde4f4f4f8f0b145b36d639066.bundle: 3 (TeamVSPrepareRewardDialog, TeamVSPrepareRewardPresenter)
  - summondialog_assets_all_d652b8af23c107ef70acee1af7e9fd8f.bundle: 2 (SummonIntroductionDialogForTeamVS)
  - bossassaultdialog_assets_all_632a485d216bde7bf3b6f38523019fd2.bundle: 1 (HolidaySpriteReplacer)
- Ningun GameObject llamado SeasonPanel* ni SeasonPanelContainer/Selector/Presenter en los 72 bundles. Por tanto no se genero analysis\agent-reports\season-panel-hierarchy.txt (no hay raiz que volcar).
- Conclusion: el panel "VS" de MainRoom no esta como SeasonPanel en el APK. Sus equivalentes son los dialogos TeamVS/WorldBoss/BossFight de arriba (dialogos de modo, no el panel de temporada). Si se quiere el panel original, habria que extraerlo de los bundles de la app de la version del servidor o de un bundle de MainRoom que no sea assets/aa/Android (p.ej. los de la otra variante/config.arm64_v8a.apk, aun sin revisar).
