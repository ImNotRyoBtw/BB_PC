# Auditoría main room: buscador, pestañas, SE, barra superior, free song

Parcial. Verificado = leído en Ghidra/dump/ui.json/PNG. NO VERIFICADO = pendiente.

## 1. Buscador (animación)
- Click lupa: `HomePageTopView::_Start_b__29_1` (VA 0x2D907D8, _global/HomePageTopView.c:1646-1770). SE `SE_Tap` (SEPlayer.PlayOneShot), Tracker `open_search_bar`.
- Secuencia: searchButton DOScale 1→0.1 en 0.113 s (0x3de76c8b) → SetActive(searchButton,0) → closeButton localScale 1 y DOScale 0.1→1 en 0.113 s → SetActive(input,1).
- Input inicial: anchoredPosition (500,-4) (0x43fa0000, 0xc0800000), sizeDelta (-500,76). Tween: DOLocalMoveX→0 y DOSizeDelta→(-60,76), duración 0.24 s (0x3e75c28f).
- Cierre: `HomePageTopView::SearchCloseButtonClicked` (VA 0x2D8FA70, línea 697). SE_Tap, input.text="", closeButton scale 1, searchButton SetActive(0). Tween de cierre parcialmente leído (DOScale 0.113 s); ease y orden exacto NO VERIFICADO.
- Ease: no visible en el decompilado (argumento de SetEase perdido). NO VERIFICADO.
- Port: `RecoveredCatalogView.cs:218-228` (BindSearch) sólo hace SetActive instantáneo. No hay DOTween, ni escala, ni slide. Falta todo el tween y el SE_Tap en búsqueda.

## 2. Caja blanca del input
- InputField Image = sprite `sharedassets3.assets:691` ("sousuokuang", 724x72, border 0, ppu 100, Image type 0 Simple). Fuente: ui.json (level3:85, rect [0,0.5,1,0.5,0,-4,0,76]).
- PNG `Assets/BBPC/Resources/Recovered606/Sprites/sharedassets3.assets_691.png` (verificado con decoder propio): alpha 0 en x≤5 y en la fila superior 0–1; primer píxel opaco hacia x≈10. Hay ~10 px transparentes a la izquierda y ~2 arriba. Ese es el morado que se ve.
- En el original el morado no aparece: probablemente un padre con mask (level3:184 "SearchBar", no exportado en ui.json) o el SearchMaskImage (level3:17, sprite resources.assets:1536 "dibu1", inactivo). NO VERIFICADO: no tengo el prefab completo. Hipótesis: mask/recorte del padre, no 9-slice.

## 3. Pestañas de categoría
- Original: `UI/EnhanceScroll/FilterCellView.c` (Refresh VA 0x285C2C0, RefreshBg 0x285C41C). Usa text.set (Text virtual), sprite up/down por paridad de index (Choice vs Normal), y `offsets[index mod n]` para desplazar. No hay ContentSizeFitter ni LayoutElement en el código. Ancho: en `FilterView.GetCellViewSize` (0x287D584) lee el RectTransform del prefab (ancho fijo del prefab). bestFit: NO VERIFICADO.
- Port: `RecoveredCatalogView.cs:232-256`: ancho = max(176, preferredWidth+44), alto 80, sprite siempre upChoice/upNormal (sin alternancia up/down ni offsets). Por eso se estira y no es igual en todas.
- Original sí mantiene el área fija por pestaña; el port usa ancho por texto. Corregir a ancho fijo del prefab + bestFit por área fija (NO VERIFICADO el valor del prefab).
- ui.json no contiene el prefab de la celda (FilterButton level3:74, 100x100 solo como plantilla).

## 4. SE
- Buscar (click lupa, cerrar búsqueda): SE_Tap. Ghidra `HomePageTopView` 0x2D907D8 y 0x2D8FA70.
- Pestañas (FilterView.ButtonClick VA 0x287D7B8): NO VERIFICADO el SE exacto (sólo vi llamada a SongsManager.Instance y cambio de filtro).
- TabGroup.ShowTab (VA 0x295FC6C): sólo SetActive, sin SE.
- Jugar: `FreeplayAnimation`/StoryMode no revisado; port usa SE_Confirm en `RecoveredFrontend.cs:633` (SoundType.Play).
- Story/free cambio de modo: StoryModeController SoundManager.Play(7) (0x285A528 línea 452) — NO aplicable al buscador.

## 5. Barra superior (diamantes/tickets)
- NO VERIFICADO. Sin el prefab ni dump del canvas. Hay CanvasScaler `mainCanvasScaler` en MainViewController (dump línea 76030) pero no leí su match. Revisar en typetree del bundle de MainRoom.

## 5b. Free song (flujo)
- Endpoint: GET `/beatmusic/stage/free` (string en FreeSongHelper._LoadFreeModel_d__23; port: `RecoveredReadContracts.cs:137` ya lo tiene; respuesta `{stage:{sid,aid,cover,difficulty}}` según el port).
- `FreeSongHelper.StartAsync` (0x2D9D248) → LoadFreeModel (0x2D9CE38 / 0x2D9CEF4).
- Visibilidad: `FreeSongHelper.CanShowFreeDialog` (0x2D9D320): ABManager key `launch_daily_song_window`, AppConfigManager flag, IsFreePlayModelReady, IsProgressive (type==2), NextNeedShowTimestamp vs TimeCorrectionManager.CurrentServerTimestamp.
- `FreeSongRegistry.ShouldShow` (0x2913130): requiere BeginnerGuiderHelper.Showed, luego CanShowFreeDialog.
- Dialog: `ProgressiveFreeSongDialog` (RefreshUI, AutoClose); PlayerPrefs `FREE_SONGS_LAST_SHOWN_TIMESTAMP`, `last_request_time`.
- Anuncio/botón: NO VERIFICADO (no leí ProgressiveFreeSongDialog completo).
- Port: `RecoveredHomeDialogs.cs:533` abre el prefab original y `RecoveredHomeDialogs.cs:556` lo enlaza; `RecoveredServiceClient.cs:124` pide `launch_daily_song_window`. Lógica de cuándo mostrar: NO VERIFICADO contra CanShowFreeDialog.

## Plan para obrero (máx 10)
1. Buscador: en BindSearch (RecoveredCatalogView.cs:218) sustituir SetActive instantáneo por secuencia: lupa DOScale 1→0.1 (0.113 s) → input DOLocalMoveX 500→0 y sizeDelta -500→-60 (0.24 s) → cierre inverso. Ease: confirmar antes.
2. Usar SE_Tap (RecoveredSoundManager.PlayOneShot("SE_Tap")) al abrir y cerrar búsqueda.
3. Input: revisar padre con mask (level3:184) en el bundle; si recorta, aplicar RectMask2D/Mask igual; si no, no dibujar el área transparente.
4. Pestañas: usar sprites up/down por paridad y offsets (FilterCellView), no solo upChoice.
5. Pestañas: ancho fijo del prefab de celda (no preferredWidth+44); bestFit común para todas.
6. Verificar SE de pestañas en FilterView.ButtonClick (0x287D7B8) antes de añadir sonido.
7. Barra superior: extraer typetree de MainRoom (anchors, CanvasScaler) y comparar con 720x1280.
8. Free song: comparar RecoveredHomeDialogs/ServiceClient con CanShowFreeDialog (0x2D9D320) paso a paso.
9. Leer ProgressiveFreeSongDialog (dump 88630) para botón y anuncio.
10. Probar en build; no declarar PASS sin verificación del usuario.
