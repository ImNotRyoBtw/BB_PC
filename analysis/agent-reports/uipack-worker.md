# UiPackWorker + hotfix de temporada (S28)

## Que es
`UiPackWorker.exe <bundle> <outDir> <md5> [raiz...]` convierte un AssetBundle UI Android (con typetrees propios) a un pack `RecoveredUiData` (`pack.json`, `result.json`, `Sprites/*.png`) que `RecoveredUiPacks`/`RecoveredUiBuilder` ya consumen. Sin raices lee `SeasonHotfixSo` (seasonPanelOverride, bossFightPrepareOverride; informa vsPanelBgOverride). No ejecuta scripts del bundle.
Convierte: GameObject/RectTransform/Transform, Canvas (sorting), Image, Text (+LocalizedText key, fuente -> Resources original), RawImage (textura vacia), Button, UIShadow; el resto de MonoBehaviour solo como nombre en `scripts`. Lista Animators/AnimationClips en `result.json.animators` (no los reproduce).

## Compilar
`powershell tools\uipack\build_ui_worker.ps1` (mcs 4.5, sin funciones locales) -> `Assets\StreamingAssets\Recovered606\UiConverter\` (exe, .config con loadFromRemoteSources, x64\Texture2DDecoderNative.dll). Las DLL de AssetStudio se resuelven desde `..\StageConverter` (no se duplican; env BBPC_ASSETSTUDIO_DIR las sobreescribe). Fuente en W\tools\uipack (fuera del repo git; copia en `tools/uipack/` del repo).
Probar fuera de Unity: `UiPackWorker.exe <bundle> <out> <md5>` (S28_config: ~4 s, 16+3 objetos, 6 sprites, 0 warnings; jerarquia/rects/sprites coinciden con season_panel_hierarchy.txt).

## Runtime
`RecoveredSeasonHotfixLoader` (lo crea `RecoveredSeasonPanel.Initialize`): al tener Season + DynamicConfiguration -> `season_hotfix_bundle[season].main` -> UnityWebRequest (30 s) -> Task.Run: md5, escribe .bundle, worker (60 s, cancelable), mueve a `persistent/BBPC.Content606/ui-v1/<md5>/` -> Build del override bajo SeasonPanel (padre de S25), S25 oculto, `RecoveredSeasonPanel.UseOverride` re-engancha los 4 botones. Rueda (`RecoveredClaimLoading`) solo mientras Pending y con el panel VS abierto. Fallo: log `[BBPC.Hotfix]` y queda S25.

## Pendiente
- Animaciones de botones (clips BossFightButton/WorldBossButton/3V3Button en result.json): no hay reproductor reutilizable de AnimationClip para UI (RecoveredSpriteAnimator es de sprites de rol); siguiente paso.
- vsPanelBgOverride (s28_vsbg: 3 SpriteRenderer + Animator eggman, world space) no se construye.
- bossFightPrepareOverride (scene 2 del pack) convertido pero no enganchado; attract/teamvs (otros bundles) no tocados.
- Imagen del boton Holiday (NetImage) y fuente `RemoteFont` no implementados.
