# Carga de bundles UI remotos sin congelar (investigacion, solo lectura)

## 1. Conversion actual (canciones), Assets/BBPC/Runtime, solo lectura
- RecoveredStageContent.Prepare (l.100) es wrapper de PrepareCore (l.118), IEnumerator en hilo principal. Fases via phase(): BundleTransport, ConverterAndActorAssets, ChartTransport, AudioTransport, DecodeAndValidate, UnityAudio. progress 0..1: 0-0.3 conversor, .3 chart, .4 audio, .8 validacion, .9-1 Unity audio.
- RecoveredDynamicRoles.Prepare (l.96): comprueba StageConverter/StagePackWorker.exe; Resources.LoadAsync de fallbacks (yield); luego Task.Run(ConvertWithFallbacks) y bucle while(!task.IsCompleted){cancel?; yield return null;}. El worker NO bloquea el hilo principal; espera por frames.
- Convert (l.~44-60): Process.Start(StagePackWorker.exe, job.json dir schema.bundle), stdout/stderr redirigidos, WaitForExit(100) en bucle, timeout 180 s, Kill si cancelado. Verifica sha256 de files.json y receipt (result.json, source.json).
- Progreso real solo por asset (progress((i+1)/assets.Length), l.143). Durante el Process no hay progreso (stdout se lee al final).
- Cache: BBPC.Content606/packs-v2/<key>. Fuente del conversor: tools/freeplay/StagePackWorker.cs (AssetStudio, mcs 4.5, sin UnityPy).

## 2. Packs ui-v1 (RecoveredUiPacks.cs)
- Formato pack.json = RecoveredUiData: sourceVersion "6.0.6", scenes[] -> objects[] {id,name,active,transformId,parent,children,position,rotation,scale,canvas,button,mask,maskGraphic,scripts[]}; sprites resource "file:<md5>/Sprites/x.png" + sha256 por asset.
- Busqueda: persistentDataPath/BBPC.Content606/ui-v1/<md5>/ y luego StreamingAssets/Recovered606/UiPacks/<md5>/ (ejemplo: 17e5d1f634c07dee77d34ca1d9234abc, a3f146f7f96a1eb225a623130e50849c, e505c3e7ce576a290150bc1bb681040b).
- El script ui_pack_convert.py NO existe en el workspace (find -iname "*ui_pack*" solo devuelve RecoveredUiPacks.cs y los packs). No hay carpeta Tools/. Solo se cita en el comentario de RecoveredUiPacks.cs:11 y en el error "sin convertir (Tools/ui_pack_convert.py)". Python no se usa en runtime.
- RecoveredUiPacks.Load es sincrono (File.ReadAllText + JsonUtility); sprites con Texture2D.LoadImage en hilo principal.

## 3. LoadFromFileAsync directo sobre bundles Android
- El port NO usa AssetBundle en ningun .cs (grep Assets: sin resultados). Ninguna nota de PORTING_NOTES.md intenta cargar un bundle Android en el Player.
- A favor: bundles Android del xapk y CDN son UnityFS formato 8, version 2022.3.62f3 (misma que el Editor). Los death_* ya se abrieron con UnityPy (PORTING_NOTES 2026-11-24) sin error de version.
- Riesgos inferidos de la documentacion del port, NO probados:
  a) MonoBehaviour del juego: el Player no tiene esas clases -> MissingScript; se pierde scripts[] (RectTransform/Image siguen).
  b) Shaders GLES y shaders propios (Unlit/Blooming2D, Custom/SnowOnTexture) -> faltan, materiales rosas (pendiente 3 de CLAUDE.md).
  c) Texturas ETC/ASTC: RecoveredUiPacks.cs:9 afirma que un bundle Android no carga en Player Windows. Es afirmacion del codigo, sin test.
  d) Assets de video (TextAsset mp4) y clips: mismo problema de scripts/shaders.

## 4. Indicador de carga existente
- RecoveredClaimLoading.cs: Begin(transform, camera) devuelve IDisposable (using). Rueda = Mask/Loading con sprite splash_progress (60x60 en (0,-75)), gira -360 deg/s con unscaledDeltaTime (no se para con timeScale 0), contador de referencias.
- Usos: RecoveredHomeDialogs.cs:314/333/502, RecoveredResultPanel.cs:226, RecoveredPeriodicTasks.cs:153, RecoveredDiamondRewardValidation.cs:109, RecoveredHomeClaimsValidation.cs.
- Original (LOADING_SPINNER_NOTES.md): LoadingDialog global (BaseDialog del bundle), sortingOrder 0x7FBB (32699), bloquea clics, rotateVector3 (0,0,-360), duration 1. Sin barra de progreso.
- LoadingIndicator del bundle se oculta en RecoveredLeaderboard.cs:217, RecoveredFrontend.cs:664, RecoveredCatalogView.cs:53, RecoveredLegacyDialog.cs:54.
- El progress de RecoveredStageContent no esta conectado a la rueda de claim.
- Original (LogReal): el LoadingDialog se queda colgado si la CDN falla (BaseDialog.HasDismissed x16000, sin timeout). El port necesita reintentos acotados y boton cancelar.

## 5. Opciones
A. AssetBundle.LoadFromFileAsync directo (Windows, 2022.3.62f3)
- Pros: sin worker ni python; progreso real (request.progress); mismo formato.
- Contras: MissingScript, shaders/texturas Android sin verificar, cero precedente en el port.
- Prueba minima: Editor/Player, LoadFromFileAsync de copia de un bundle S28 (hotfix teamvs/attract), listar GetAllAssetNames y cargar Sprites/RectTransform; contar MissingScript.

B. Worker propio UiPackWorker.exe (zona Claude Code) reusando AssetStudio y el mismo patron que StagePackWorker
- Pros: patron ya probado (Process + Task.Run + sha256 + cache); convierte a pack.json + Sprites/*.png que RecoveredUiPacks ya lee; evita MissingScript y shaders (solo datos).
- Contras: hay que escribir el conversor (ui_pack_convert.py no existe); 70-110 s por primera conversion; exe extra en StreamingAssets.
- Progreso: que el worker imprima progreso por stdout y leerlo en linea.

C. UnityWebRequest async + cache + rueda (solo descarga)
- Quita el bloqueo de descarga (causa del colgado en LogReal). Combinable con A o B. Sin conversion no resuelve el contenido.

## 6. Recomendacion
1. Probar A con un bundle real S28 (corto). Si solo fallan scripts y sprites cargan -> A para UI simple.
2. Si hay shaders/ETC -> B (worker, pack ui-v1 ya soportado por RecoveredUiPacks).
3. En ambos: C para descarga + RecoveredClaimLoading.Begin + timeout y cancelar.

## Zonas
- Solo lectura en RecoveredStageContent/RecoveredDynamicRoles (zona MCP). No se edito nada. RecoveredUiPacks.cs no figura en ninguna zona del CLAUDE.md: confirmar con el usuario antes de tocarlo.
