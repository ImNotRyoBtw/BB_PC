# Skins: carga bajo demanda (icono de celda, bundle de animación) — BB_PC
Fuente: Ghidra `TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp` (direcciones VA de los comentarios). Verificado por grep; lo no verificado se marca.

## 1. Icono de skin en celda (BFIcon sobre rect de rareza)
- Celda: `Pages.MainRoom.IconButton::RefreshIconButton` 0x28C22B0 → `BFCoverComponent::UpdateRole` 0x2C36790 / 0x2C36B24 (tamaño 0x43820000=260 x 0x43660000=230 en IconButton; 260x270 en BFCoverNetImage).
- Imagen de red: `_global/BFCoverNetImage::LoadWithIndicator` 0x2AF4170 (`_global/BFCoverNetImage.c`):
  1. `ShowLoading` 0x2AF54D0 (activa `indicator`, LoadingIndicator del propio cover).
  2. `BFCoverComponent::UpdateQualityIcon` (rareza).
  3. Si `CoverModel.URL(model.+0x28)` no vacía → `Wing.Tools.UWebCache.Texture2DRequest(url, key, "GET")` + `RequestEventHanlder` (lambda `BFCoverComponent.<>c__DisplayClass26_0::LoadTexture` 0x2C3638C).
  4. Si la URL es nula → clave `"__DEFAULT_NULL__"` y no hay descarga.
  5. Si el cover ya tiene la misma URL/rareza → reutiliza, no redescarga (compara `_lastKey` en `this+0x58`, `this+0x60`).
- Caché: `Wing.Tools.UWebCache` (`DiskCacher` + `MemoryCacher`, `HitStatistics`). Nombre de fichero: `DiskCacher.GetFilename(key)` 0x… (`Wing/Tools/UWebCache/DiskCacher.c:478`) = `_cacheDir + key` (sin extensión). La clave sale de `Request.get_Key` (`Request.c:178`, 0x27B31FC) y `KeyGeneratePatten`; **no verificado** si es MD5 de la URL (existe `Utils.StringMD5` 0x27B53E4 y `Utils.GetFileHash`, pero no vi la llamada en `Request`).
- Reciclaje de celdas: `TripletCellView.Refresh` (0x…, `Pages/MainRoom/TripletCellView.c`) y `IconButton.RefreshCellView` 0x28C228C; no hay cancelación explícita de la descarga al reciclar en lo que leí (**no verificado**; `DiskCacher.Stop(key)` 0x… existe).
- Visibilidad "solo celdas visibles": lo decide EnhancedScroller (GetCellView/NumberOfCells en `CustomBfPanel` 2743–2882); el panel no precarga.

## 2. Bundle de animación al seleccionar skin
- Entrada UI: `CustomBfPanel.OnSelectButtonClick` 0x28BA36C (async), `OnChoice` 0x28B8408 → `PlaySelected` 0x28B84CC / `SetSelected` 0x28B8898 (SetSelected sólo cambia sprites/visibilidad, NO carga bundles).
- Carga de rol: `CustomBfPanel.LoadRoleWithDecor` 0x28B915C → `RoleDecorContainer.LoadRoleWithDecor(RoleModel, decorDict, AniTypes)` 0x2D70D8C / `LoadRole` 0x2D715F0 (async `_LoadRole_d__9`) → `RoleDecorRolePart.LoadRole` 0x263CDDC (`_global/RoleDecorRolePart.c:32`).
- Parte: `RoleDecorBasePart.Load` 0x26322E4 → `_Load_d__35` (muestra `LoadingIndicator.ShowWithPlay` 0x268C670, oculta `HideWithPause` 0x268C6A0, `ResizeIfNeed`, `UpdateContentSpriteOrder`).
- Descarga real: `RoleDecorRolePart._LoadContent_d__11` → `OwnRolesManager.LoadPrefabAsync(RoleModel, AniTypes, throwDownloadException, asDecor, timeOut=30, skipUnloading, ct)` 0x277F744 → `_LoadPrefabAsync_d__85` → `SimpleAssetBundleManager.LoadAssetFromBundle` ×11 (`_global/OwnRolesManager._LoadPrefabAsync_d__85.c`).
- Bundle: `SimpleAssetBundleManager.Download(url, filePath, timeout, verifyMD5, validMD5, IProgress<float>, ct)` 0x2641C58; `SimpleDownload` 0x2641AF0; `IsAssetOK(path, md5)` 0x26422D0 (File.Exists + `Helper.GetMD5HashFromFile`); `GetAssetFilePath(url)` 0x26421A4 = `cacheDir + "/" + MD5Helper.GetMD5Hash(url)`; locks `LockFile/IsFileLocked/WaitFileUnlock`; limpieza `TryClean`/`CleanIfFree*` 0x2642850–0x2642D9C.
- Estado idle del prefab: nombres de estado buscados en `_LoadPrefabAsync`: `bf_play`, `bf_play_ugoku`, `bf_play_giant`, `bf_death`, `gf_play`… (idle exacto **no verificado**).
- Escala: `RoleQueue.NormalizeHeight(int instanceID, float referencedSize)` 0x2AF9020 (`_global/RoleQueue.c:662`); no confirmé la constante de altura en la llamada.
- Fallo: `throwDownloadException` / `DownloadException` (LoadPrefabAsync); en `SimpleAssetBundleManager._Download` se loguea "data md5 is not valid" y "DownloadHandlerFile not Done".
- Caché de bundles en disco: sí (`GetCacheFiles` 0x2643134, `IsAssetExists`, limpieza por espacio libre).

## 3. ¿Cancela o reutiliza al pulsar otra skin rápido?
- Sí cancela: `RoleDecorBasePart.CancelLoad` 0x2632520 (cancela `LoadingCTS`), llamado desde `RoleDecorContainer.UpdateRoleFromPrefab` 0x2D69E60 y `CancelLoadRole` 0x2D71EBC / `CancelAll` 0x2D71E84.
- Reutiliza: `BFCoverNetImage` compara la última clave y no redescarga si coincide; el bundle ya en disco se reutiliza (`IsAssetOK` antes de bajar).

## 4. RoleQueue del VS y tienda
- `RoleQueue` (0x2AF836C–0x2AF8B60) NO carga bundles: `RefreshAnimators(List<GameObject> roles, ActType, fly, rise, accessory)` 0x2AF8374 recibe GameObjects ya creados y `AddAnimatorByObject` los instancia. Quien los carga (`ArenaDynamicBFGroup.LoadRoles` 0x29B74A8, `Manager/Component/ArenaDynamicBFGroup.c`) usa `RoleDecorContainer.LoadRoleWithDecor` (mismo camino). **Parcial**: no leí `ArenaDynamicBFGroup.LoadRoles` en detalle.
- Tienda (`BF_TICKET_LOTTERY`, `LotteryCentralDisplay.LoadRoleFinishAction` 0x292D8F0): usa el mismo `RoleDecorContainer`.

## Confirma / refuta lo observado
- (1) Confirmado parcialmente: descarga de icono por celda con caché de disco UWebCache; clave exacta no verificada.
- (2) Confirmado el flujo (LoadingIndicator en el contenedor del rol, no en el icono; caché de bundles en disco). La posición/escala exacta del indicador y el estado idle: no verificados.
- (3) Cancelación por CancelLoad: confirmada.
- (4) RoleQueue no descarga; usa el mismo RoleDecorContainer.

## Datos para la API MCP
- Entrada: rid (RoleModel.Key.RID) → url+md5 del bundle de animación (`OwnRoleAssetsModel`); para icono, URL de `CoverModel.URL`.
- Salida: GameObject del prefab (`Instantiate` en `RoleDecorRolePart.LoadContent`), Animator (`RoleDecorBasePart.ContentAnimator`), altura normalizada (`RoleQueue.NormalizeHeight`).
- Progreso: `IProgress<float>` de `SimpleAssetBundleManager.Download`.
- Errores: `DownloadException` (timeout 30 s, md5 inválido); cancelación por CancellationToken.
