# SeasonPanel: typetree real (UnityPy + TypeTreeGeneratorAPI)

Salida: C:\Users\elpri\Downloads\BB_PC\analysis\typetree_api\  (scripts\, bundles\ (CDN S28 descargados SIN proxy, HTTP 200), il2cpp\ (libil2cpp.so + global-metadata.dat), data\ (data.unity3d del APK), out\)

## Hallazgo clave
El prefab BASE esta en el APK: assets/bin/Data/data.unity3d (escenas/sharedassets; el informe previo no lo miro) -> sharedassets3.assets, raiz GameObject `VersusPanel` (MainVersusCanvas/NormalPanel/{UserInfo,RankBar,BattleParent,VSBottom,RecordButton,RewardButton,VSPassBar,SeasonPanel,FriendsButton,DetailButton}, PreSeasonRankPanel, ComeSoonPanel, SHStartPanel, NeedPlayPanel, ErrorPanel).
SeasonPanel (SeasonPanelSelector+SeasonPanelPresenter) trae un container S25 por defecto (containerForSeason {25: S25}) con BossFightButton, RoleCollectionButton, HolidayEntryButton, WorldBossButton, 3V3Button; `overrideContainer` = RectTransform SeasonPanel donde se instancia el override remoto.
S28_config (SeasonHotfixSo): seasonPanelOverride = S28_VS_Remote (SeasonPanelContainer con los mismos 5 botones, anchors/pos propios + PeriodicUpdateHandler), bossFightPrepareOverride = S28_BOSSFIGHT_Remote (CollectButton/BossClearButton), vsPanelBgOverride{0: prefab s28_vsbg (3 SpriteRenderer)}, keepsakeOverride {s28_blackimpostor,geometry,knux,mariomadness,sans -> Sprite}, worldFactionRankBannerOverride vacio.
S28_config_attract: attractEffectOverride = S28_ATTRACT (21 lineas). S28_config_teamvs: teamVSAppearanceOverrides {0 PREPARE, 1 LOADING, 2 END}_Remote + teamVSUIConfigOverride 28_TEAMVS (Background, Header, Factions 0/1 con iconos y showcases) + KeepsakeConfig.

## Archivos (out\)
- base_seasonpanel.txt (968 l): jerarquia completa VersusPanel (RectTransform anchors/size/pos/pivot, componentes y campos MonoBehaviour, Image.sprite, Text.m_Text/font, LocalizedText.key). sprites_base\ (58 PNG + sprites.json con rect/pivot/border/ppu).
- season_panel_hierarchy.txt (146 l): S28_config (s28_vsbg, S28_VS_Remote, S28_BOSSFIGHT_Remote + SO). sprites\ (22).
- hier_attract.txt, hier_teamvs.txt (3796 l), hier_halloween_vsbg.txt, hier_s28_roledialog.txt + sprites_<x>\ cada uno con sprites.json.
- survey.txt: MonoBehaviours por bundle. Nombres de PNG: <sprite>__<pathid hex>.png (hay varios sprites llamados "1").
Bundles bajados (bundles\): S28_config, _attract, _teamvs, Halloween_VSBG, Halloween, Halloween26EventDialog, S28RoleDialogRemote (md5 no verificado: el md5 de app_config/dynamic no se capturo; los hash cortos coinciden con el nombre).
Nota: S28 bundles son Unity 2022.3.62f3 (Halloween_VSBG/Halloween 2020.3.28f1). UI de bundles con Text legacy (fuente "CLASH FONT_CN_REGULAR FINAL"), no TMP.

## Re-ejecutar (python -I, cwd = typetree_api)
- Bundle remoto: `python -I scripts\dump_hier.py bundles\<x>.assetbundle out\h.txt out\sprites_x`
- Base: `set SF=sharedassets3.assets & set ROOTS=^(VersusPanel)$ & python -I scripts\dump_hier.py data\assets\bin\Data\data.unity3d out\base_seasonpanel.txt out\sprites_base`
- Buscar GOs por nombre en escenas: `python -I scripts\scan_levels.py "<regex>"`; en bundles: scripts\scan.py <dir> <regex>.
- Gotcha: UnityPy 1.25 pasa m_AssemblyName con ".dll" y TypeTreeGeneratorAPI solo lo acepta sin ".dll": parche en scripts\common.py (gen). Dependencias: pip --user UnityPy 1.25, TypeTreeGeneratorAPI 0.0.10. Scripts de MonoBehaviour de escenas viven en globalgamemanagers.assets (fileID 1); dump_hier los resuelve a mano.
Pendiente: otros niveles de data.unity3d (level3 = escena MainRoom, enlaces de escena) no volcados; MainVersusCanvas->canvas/escala no revisada; Animator controllers de botones no exportados.
