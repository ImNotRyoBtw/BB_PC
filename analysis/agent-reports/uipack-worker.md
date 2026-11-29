# UiPackWorker + hotfix de temporada (S28)

## Que es
`UiPackWorker.exe <bundle> <outDir> <md5> [raiz...]` convierte un AssetBundle UI Android (con typetrees propios) a un pack `RecoveredUiData` (`pack.json`, `result.json`, `Sprites/*.png`) que `RecoveredUiPacks`/`RecoveredUiBuilder` ya consumen. Sin raices lee `SeasonHotfixSo` (seasonPanelOverride, bossFightPrepareOverride; informa vsPanelBgOverride). No ejecuta scripts del bundle.
Convierte: GameObject/RectTransform/Transform, Canvas (sorting), Image, Text (+LocalizedText key, fuente -> Resources original), RawImage (textura vacia), Button, UIShadow; el resto de MonoBehaviour solo como nombre en `scripts`. Lista Animators/AnimationClips en `result.json.animators`. Ademas escribe `anim.json` (ver Animaciones).

## Compilar
`powershell tools\uipack\build_ui_worker.ps1` (mcs 4.5, sin funciones locales) -> `Assets\StreamingAssets\Recovered606\UiConverter\` (exe, .config con loadFromRemoteSources, x64\Texture2DDecoderNative.dll). Las DLL de AssetStudio se resuelven desde `..\StageConverter` (no se duplican; env BBPC_ASSETSTUDIO_DIR las sobreescribe). Fuente en W\tools\uipack (fuera del repo git; copia en `tools/uipack/` del repo).
Probar fuera de Unity: `UiPackWorker.exe <bundle> <out> <md5>` (S28_config: ~4 s, 16+3 objetos, 6 sprites, 0 warnings; jerarquia/rects/sprites coinciden con season_panel_hierarchy.txt).

## Runtime
`RecoveredSeasonHotfixLoader` (lo crea `RecoveredSeasonPanel.Initialize`): al tener Season + DynamicConfiguration -> `season_hotfix_bundle[season].main` -> UnityWebRequest (30 s) -> Task.Run: md5, escribe .bundle, worker (60 s, cancelable), mueve a `persistent/BBPC.Content606/ui-v1/<md5>/` -> Build del override bajo SeasonPanel (padre de S25), S25 oculto, `RecoveredSeasonPanel.UseOverride` re-engancha los 4 botones. Rueda (`RecoveredClaimLoading`) solo mientras Pending y con el panel VS abierto. Fallo: log `[BBPC.Hotfix]` y queda S25.

## Animaciones (anim.json)
Worker: por cada Animator exporta el controller (capa 0: estados, clip, velocidad, transiciones) y cada AnimationClip: Streamed (claves Hermite value/inSlope/outSlope; pendiente infinita = escalon), Dense (muestras por frame -> interpolacion lineal; layout `sample[frame*curveCount+curve]`, t = beginTime+frame/rate) y Constant. Propiedades: Transform (pos/escala/euler/quat), RectTransform (anchored/size/pivot), color/alpha/enabled/fill/flip/m_IsActive por CRC32 del nombre, y curvas de sprite (Image/SpriteRenderer m_Sprite). Formato struct-of-arrays para JsonUtility. Binding sin mapa = warning (no aborta). Tambien `bgs[]`: arbol de `s28_vsbg` (SpriteRenderer: sprite, color, flip, sortingOrder, Animator `eggman`).
Hallazgos S28: los 3 clips de botones (BossFightButton 0.8 s, WorldBossButton 1.0 s, 3V3Button 0.9 s, 10 fps, loop) son solo curvas de sprite de la Image (path vacio, 6/10/9 claves), sin Dense. `eggman` (30 s, 60 fps, Streamed: posicion, escala de zuanshi, alpha, flipX, sprite) -> transicion sin condiciones, exit 1.0, a `eggman_mirrored` y vuelta.
Runtime `RecoveredUiClipPlayer.cs`: Animator minimo (estado por defecto, velocidad, wrap de loop, transiciones sin condicion con exit time, reinicio en OnEnable). Las transiciones condicionales se ignoran. `RecoveredVsBackground`: instancia el prefab bajo la camara UI (x 896/5; el prefab esta hecho para camara ortografica 5), sortingOrder = canvas de la pagina - 20 + orden original, y se activa/desactiva con el objeto `BackGround` (OnEnable/OnDisable de VSPanelBgPresident); la Image BackGround queda sin sprite y transparente como SetBG con prefab.
Packs en persistent sin `anim.json` (worker antiguo) se borran y reconvierten.

## Holiday (RecoveredSeasonPanel.ApplyHoliday)
Como HolidayDisplayButtonStyle.HandleResult: Opening -> modelo `holiday_activity[activity_id]`, Incoming -> `next_activity_id`; Title.text = entry_title, Title.color = entry_title_color (si no parsea, negro); Button.enabled = Opening, tinte 0.5 gris (closedTint del prefab) si no esta abierto; imagen = `entry_cover` via RecoveredCoverBinding/RecoveredCoverCache (async, cache en disco, solo si cambia la URL). Sin actividad el boton sigue oculto (PeriodState NoIncoming). Aun no verificado en Player: no hay holiday activa en la cuenta de prueba.

## Pendiente
- bossFightPrepareOverride (scene 2 del pack) convertido pero no enganchado; attract/teamvs (otros bundles) no tocados.
- Indicador de carga del boton Holiday (LoadingIndicator rota 360 grados/s en el original) queda estatico; fuente `RemoteFont` no implementada.
- Transiciones condicionales de Animator y vsPanelBgOverride por rank (solo clave 0/minima).

## Dependencias de scripts (BBPC_UI_DEPS)
Bundles UI cuyos MonoBehaviour apuntan a MonoScript externos (p.ej. heavydialog7) salen con scripts "?" y 0 sprites. Variable de entorno `BBPC_UI_DEPS` = rutas de bundles separadas por `;` que se cargan junto al principal (heavydialog7: `toastmessage_assets_all_0a2378bc...`, CAB-0f1722...). Ejemplo: `UiPackWorker.exe heavydialog7_*.bundle out 33fcd04f... SeasonDialogWithKeepSake RewardBar KeepsakeRewardBar` -> 23 sprites. `build_ui_worker.ps1` solo compila bien desde W\tools\uipack (desde el repo crea un `unity\` anidado).
