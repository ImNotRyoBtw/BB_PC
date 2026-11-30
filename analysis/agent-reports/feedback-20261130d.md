# Feedback 30-nov (4ª tanda)
Fotos nuevas en C:\Users\elpri\Downloads\BB_PC\uploads\: Team_edit_y_skin (8), Leaderboard (7), Free Song (3), Skin_Name_change_and_Season buttons (8).
AUTORIZACIÓN DEL USUARIO: arreglar el CONVERSOR de roles "definitivamente", aunque sea zona MCP (StagePackWorker.cs, RecoveredDynamicRoles.cs, RecoveredRolePlayer.cs…), siempre que sea sin chocar y documentando cada cambio para la sesión MCP en analysis/agent-reports/mcp_aaa.txt.

## Conversor de roles / skins
1. Skin reclamada: el original es un pájaro rojo pequeño que flota arriba y abajo; en el port se ve grande y estática.
2. Al equiparse la skin bugeada, la skin queda INVISIBLE.
3. temp bf se agranda en la animación "bf click" de Skins. Los bundles de skin traen Transform (escala/estiramiento), AnimationClips, Animator, partículas… y el port los ignora o los hardcodea.
4. Edit Team: A BF aparece encima de temp BF al entrar después de pasar por Skins y Season (rol que se queda cargado).

## Skins / Edit Team
5. El botón "Elegir" es distinto en Skins y en Edit Team (ver fotos Team_edit_y_skin).
6. Cambiar nombre: todavía no deja cambiarlo y no suena SE al pulsarlo.
7. "bf click": el original lo repite solo cada ~5 s; su sonido es distinto según cuenta nueva o antigua. El port fuerza el de cuenta nueva y debe usar el de cuenta ANTIGUA. Llevarlo también a Edit Team.

## Canción gratis
8. El diálogo se queda vacío unos frames: el original carga stage/free en el arranque (confirmar) y lo cachea.
9. SE: en el original suenan 'Ahora no' y la X, y Obtener&Jugar con OTRO sonido (probablemente el mismo de pulsar Jugar en freeplay; comprobar si el port ya lo tiene).

## Tienda
10. Legacy: una skin S muestra los iconos S y R pegados.
11. "?": la fila Rare BF 3 % sale con nombre e icono de temp bf. El original pone "Rare BF" con su icono propio. Además, los saltos de línea del texto difieren.
12. Al entrar a la tienda, los BF tickets salen "-" y vuelven al valor real en el main room.
13. Tienda BF: celdas más separadas que en el original. La fuente de los diamantes es dudosa.
14. Tienda vacía unos frames al entrar (¿caché de la request?). El super bundle muestra un loading indicator en el original.

## Leaderboard (auditar)
15. Durante la carga, el original no muestra celdas, ni barras de desafío y región, y el globo va sin texto. El port sí enseña las barras. El original pone el nombre del país ("México"), no "región".

## Estado shop5 (puntos 10-14)
- 10: premium legacy tenia 2 RarityIcon por slot (uno inactivo bajo BFCoverBack, otro activo authored con "R"); ahora se aplica RecoveredRarity estricto a ambos conservando su activo (RecoveredShopScreen.BindLegacyPanel). Sin verificar en captura.
- 11: ProbabilitiesModel trae title+cover propios (verificado en shop_goods: "Rare BF", "GF", "Accessories", "BF Revivir"); la fila usa title+cover (sin rareza) y el type 5 usa decor.icon/title en BFCover (el original usa DecorCover con sprite de ubicacion: no portado). Contratos: RecoveredProbability.title/cover y RecoveredRewardModel.decor. Sin verificar en captura (no se llego a abrir el "?"). Saltos de linea del texto: no tocado.
- 12: la pagina Shop tiene su propio CountText (prefab "-") que la barra no refrescaba; RefreshWealthTexts lo rellena (SetOpen y Populate). En captura la barra muestra 4 tickets.
- 13: grid BF: spacing (4,0), padding (18,18,0,0) = HLG de BFStoreRowCell (filas contiguas de 407). Fuente de diamantes NO investigada.
- 14: cache de /shop/goods sin caducidad (antes 60 s), precarga en Initialize, Populate conserva scroll al refrescar, LoadingIndicator de pagina si existe (log "[BBPC.Shop] page LoadingIndicator=True"). La captura 1ª mostro las muestras del prefab vacias con la carga a medias (antes de la precarga). La precarga con pagina inactiva NO se ha probado (lock ocupado por otro obreo).

## Aclaración tienda (usuario, tras shop5)
El original NO precarga la tienda en el arranque. La pide UNA vez al entrar por primera vez. Mientras carga muestra la silueta ya construida (el layout de la página con sus celdas) más el loading indicator unos frames. Después la deja cacheada: al salir y volver no recarga.
Foto: la más reciente en uploads\Shop. shop5 añadió una precarga en Initialize: hay que revertirla y cargar al entrar. Antes el port mostraba la página vacía tipo placeholder.

## uiconfig (obrero) - estado
- Hecho (commit d66080e): RecoveredUiConfig.cs (variante por user_skin md5/url; dev: env BBPC_UI_SKIN=white|black o PlayerPrefs BBPC.UiSkinOverride; sin toggle UI en ajustes), clips extraidos offline (UnityPy) a Assets/BBPC/Resources/RecoveredUiConfig/{white,black}/{bf,gf,se}+manifest.json (bf 8, gf 4, matchAudio, 12 seReplacements por variante). DIFERENCIA: original baja el bundle ui_config en runtime.
- Skins: tap usa clip aleatorio de la variante (default black si no hay perfil); auto cada 4.78 s sin sonido (rama boy); idle replay ya era 0.5 s. Edit Team hereda (mismo RecoveredSkinPreview).
- SoundManager: seReplacements de la variante antes de RecoveredSE/.
- Free song: precarga tras Services.Finished (FetchFreeStage), cache en memoria, gate now<FreeExpiration, 3 intentos con 8 s; unlock fuerza refresh. X y Ahora no = SE_Tap; Obtener&Jugar = SE_Confirm via PrepareRemoteStageFlow (Ghidra DealCellSelected b__0 Play(1)).
- Pendiente: Resources/RecoveredSkins606/{BfClick,GfClick} (antiguos) ya sin uso.

## Verificación carga tienda (Ghidra)
Fuente: `TODO_ordenado\TODO\1_GHIDRA_legible_Assembly-CSharp` (grep/offset).
1. Quién pide `/beatmusic/shop/goods`: `ShopManager.RefreshShopConfig` (ShopManager.c:363, VA 0x28E786C; MoveNext `ShopManager._RefreshShopConfig_d__23.c:150`, VA 0x28EE444). Lo llama `ShopManager.TryInitShopConfig` (ShopManager.c:357, VA 0x28E77D4) desde `SplashPresenter._TryShowMainListAsync_d__11.MoveNext` (VA 0x2CE346C, `NMNH/Game/SplashPresenter._TryShowMainListAsync_d__11.c:1492`), sin if visible justo antes. Ruta alternativa: `ShopManager.LoadShop` (ShopManager.c:417, VA 0x28E7940) desde `ShopPanel.LoadData` y desde el confirm de compra. => La afirmación "no pide goods en el arranque" queda REFUTADA: el original sí lo pide en splash (main list), sin esperar a entrar a la tienda. Pendiente de confirmar: el if previo en el flujo de splash.
2. Caché/condición: no hay caché con caducidad en RefreshShopConfig; sólo registra `LastRefreshTime` (+0x18, `_RefreshShopConfig_d__23.c:136`) y añade `refresh_ts` si `sourceExpiration` tiene valor (líneas 141-149). La decisión de recargar está en `ShopPanel.RefreshDialog` (ShopPanel.c:509, VA 0x28EFD10): recarga si `ShopManager.NeedRefresh` (+0x10, línea 540), si `now - LastRefreshTime > 43200000` ms = 12 h (línea 549-550), o por auto-refresh con `EarliestRefreshTime`/`lastRefreshDiffTs` (líneas 555-576); y si `IsRefreshingConfig` (+0x30) es false (línea 653).
3. Durante la carga: `ShopPanel.LoadData` (ShopPanel.c:735, VA 0x28F055C; MoveNext `_LoadData_d__44.c:81`, VA 0x28F6670) crea un `DialogTool.CreateLoadingMaskDialog` guardado en `ShopPanel+0x28` (loadingDialog), salvo si ya `IsRefreshingConfig`. Luego `LoadShop` (línea 97) y `RefreshDialog` (línea 195). El decompilado no muestra creación de celdas antes de los datos; la "silueta" no se puede confirmar desde Ghidra.
4. Otras recargas: (a) compra de banner: `ShopPanel.__c__DisplayClass69_0.__PurchaseBanner_g__Confirm_1_d.MoveNext` (VA 0x28F5824) llama `ShopManager.LoadShop(0,0,0)` (línea 190); (b) `ShopPanel._Start_b__39_1` (VA 0x28F3748, ShopPanel.c:3319) llama `RefreshDialog(this,0)`, disparado por evento de bus (tipo exacto no identificado); (c) `NeedRefresh` lo pone `ShopModels.GetRewardModel.set_NeedRefresh` (VA 0x27D1CA0). No encontré recarga por segundo plano ni por cambio de día (sólo el umbral de 12 h).
5. Port: `RecoveredShopScreen.cs:73` (Initialize) hace `StartCoroutine(Load())` si `!loadedOnce` (añadido en ea96de8). Fiel en que el original sí pide al arrancar, pero en el momento equivocado (Splash, no Initialize de la página) y sin las reglas de `NeedRefresh`/12 h. Además `loadedOnce` nunca expira (el original recarga tras 12 h). Recomendación: quitar la precarga de Initialize y reproducir RefreshDialog (NeedRefresh, 12 h, IsRefreshingConfig) con la petición en splash si se quiere fidelidad total; la decisión final es del usuario.
### Decisión del coordinador (tras la verificación)
- MANTENER la petición de goods en el arranque: el original la hace en Splash (TryInitShopConfig).
- AÑADIR al abrir la tienda: LoadingMaskDialog mientras LoadShop construye la página (es lo que el usuario ve como "silueta + loading").
- Recarga solo si NeedRefresh, si pasaron más de 12 h desde LastRefreshTime, por EarliestRefreshTime, o tras comprar un banner. Hoy loadedOnce no caduca nunca.

## Estado roleconv (obrero, 30-nov) - ver detalle en mcp_aaa.txt
- 1 Pajaro invisible: InstantiateRole cae a bf_play_ugoku/bf_play_giant_ugoku (igual que OwnRolesManager._LoadPrefabAsync, Ghidra). Prueba driver: bf_s28_bird instancia (altura 1.26 u). Falta ver en Skins/Edit Team (los callers piden "bf_play").
- 2 Vuelo: en la ruta UI (RecoveredRolePlayer) las curvas de la raiz ya se muestreaban; traza [BBPC.RoleTrace] pos.y 0.16 / -0.18 / 0.03 con periodo 3 s. En RolePresentation (otros ambient) la raiz va como "passive" y se muestrea (l.56-66): sin cambios ahi.
- 3/4 Escala: Play ya no repone escala/pos de toda la subtree; solo los grupos animados por transform. Escala fijada por FitHeight se mantiene 6 s (traza). Quitado el parche LateUpdate de IdleReplay. Tamano del pajaro: la escala del hijo (-0.44) se respeta; quien lo agranda es el llamador (VsHome FitHeight a DefaultHeight; ShowCore de SkinPreview ajusta a 'target'): NO verificado si el original normaliza (RoleQueue.NormalizeHeight); dueños de esos archivos.
- 5 Conversor: attr 2 (quaternion) exportado como m_LocalRotation.xyzw (antes lanzaba NotSupported y fallaba el pack); curvas de path sin resolver en result.json "discardedCurves". converterVersion NO subido (deliberado: el runtime exige ==2 y los packs convertidos nunca tuvieron attr 2).
- 6 Edit Team: causa probable en RecoveredSkinPreview (no tocado): todas las instancias comparten un world en (50000,50000) layer 30 y cada una tiene su camara; si el preview de Skins no se Hide()-a al salir, su world sigue vivo y la camara de Edit Team lo ve. Arreglo sugerido: offset de world unico por instancia y Hide() en OnDisable/cierre de Skins.
- Pruebas: (b) rol pajaro + temp bf con driver OK (trazas); (a) 6qbg/j0Ab botplay entra a PlayRoom, captura a 30 s con combo 172 (gameplay corre). No probado: Skins/Edit Team con clics, ni comparacion con fotos Team_edit_y_skin. Incidente: otra sesion lanzo BB_PC.exe/reconstruyo bbpc_mcp\build (sin driver) con mi lock puesto y me borro un Player.log; repeti.

## Estado leaderboard (obrero leaderboard)
- Punto 15 hecho en RecoveredLeaderboard.cs (commit WIP): carga = solo globo gris + spinner (RegionList, "?" y RestText ocultos); region_name (fallback area.region_name, luego "global"); region con filas "La posicion espera" (ranking_noplayer) hasta seats y FootCellView (time_lastreset) al final, alturas 143/80.
- Verificado en captura: carga identica a la foto 11-03-43. Sin ver: pestanas/filas vacias/footer (el dialogo ChallengeRewardDialog tapa la pantalla; dos pruebas fueron pisadas por otra sesion que usa el mismo drv/lock).
- Sin cambiar (sin evidencia): "Top N %" (loc es "Top _$$_%", coincide con foto), prize dialog sigue sin reclamar.
