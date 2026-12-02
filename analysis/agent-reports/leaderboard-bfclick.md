# Leaderboard, bf click, canción gratis y botón Elegir (informe parcial)

Estado: parcial. Verificado: leaderboard (flujo y diferencias). No verificado: bf click (sonido white/black), canción gratis, botón Elegir, fotos Team_edit_y_skin.

## 1. Leaderboard (RankPanel)

Endpoints (original, INDICE_rutas_y_textos.md:110-114):
- GET /beatmusic/leaderboard/challenge -> RankPresenter.GetChallengeModel (VA 0x28D59D0)
- GET /beatmusic/leaderboard/region -> RankPresenter.GetAreaModel (VA 0x28D5AA8)
- GET /beatmusic/leaderboard/world -> RankPresenter.GetWorldModel (VA 0x28D5B80)
- GET /beatmusic/leaderboard/rules?id= -> RankPresenter.GetRuleByID (VA 0x28D4BC4)
- /beatmusic/leaderboard/challenge/prize -> ChallengeRewardDialog (premio)

Campos (dump.cs ~83199-83340):
- ChallengeModel: id, title, items, me, update_time, expiration, timezone, seats (0x44), region_name (0x48), open_condition, prize, section.
- RegionModel: id, title, items, me, update_time, expiration, timezone, seats (0x44 segun uso en RegionList.GetNumberOfCells).
- LeaderModel: auid, avatar, screen_name, score, rank, percent, name_box, guild.

Flujo original:
1. RankPanel.Start (0x28D34F0) enlaza ChallengeButton, RegionButton, IntroduceButton ("?" = reglas).
2. RankPanel.LoadData (0x28D3648) -> _LoadData_d__19. Muestra LoadingMask (DialogTool.CreateLoadingMaskDialog). Pide challenge primero; luego region si regionName != "" (el nombre sale de challenge.region_name); luego world.
3. Durante la carga (foto 11-03-43): burbuja "Clasificación" gris sin "Ends in", sin pestañas, sin celdas, spinner central. Es decir, RegionList y ChallengeList ocultos.
4. Si falla: RankPanel.TryReloadData (0x28D419C) muestra error "loading_fail_retry" con OK.
5. RankPanel.CheckOpen (0x28D36FC): si challenge.open_condition cumple -> SettlementPanel; si no, OpenByGame (rondas/puntos); si ya abierto, ChallengeList.
6. Texto de región en tabs: region_name; si vacío -> I18N "global" (CheckOpen 0x28D36FC lineas 278-286).
7. Tiempo restante: "Ends in N días" (RankPresenter.GetRemainingTimeText 0x28D3DB4).

Fotos (uploads\Leaderboard, 7 capturas):
- Pestañas arriba: "Desafío" | "México" (region_name). Activa en amarillo.
- Sub-pestañas de región: "México" | "Mundo" (AreaButton/GlobalButton).
- Filas: 1-3 con trofeo; 4+ número rosa. Puntos a la derecha. Propia fila en magenta (N25).
- Separador dorado con diamantes "800" entre filas (sección/premio).
- Filas vacías en región: gris, "La posición espera", "------".
- Barra inferior propia: avatar + nombre + "Top 58%" (percent) + puntos.
- "?" arriba derecha = reglas.

Port:
- RecoveredHomeDialogs.cs:290-311 ShowLeaderboard + coroutine Leaderboard: pide challenge, region y world en serie. OK.
- RecoveredLeaderboard.cs:26-84 countdown y BindLeaderboardUnlock. OK.
- RecoveredLeaderboard.cs:221-247 BindLeaderboardControls: deja RegionList activo (SetActive true) durante la carga. DIFERENCIA: el original oculta barras y tabs al cargar.
- RecoveredLeaderboard.cs:254-300 RenderLeaderboard (región): solo pinta items. DIFERENCIA: el original (RegionList.GetNumberOfCells = seats+1, nobodyCellView para plazas libres, footCellView al final, RegionList.c:329-346, 394-495) pinta filas vacías "La posición espera". El port no lo hace.
- RecoveredLeaderboard.cs:85-160 (challenge): usa seats+sections y diamante. Coincide con el original.
- RecoveredLeaderboard.cs:325 "Top _$$_ %" = min(percent+1,99). Sin verificar contra original.
- Gris de burbuja durante carga: no verificado en el port.

## 2. bf click (Skins)

Original:
- Tap en el personaje: CustomBfPanel.__c__DisplayClass50_0::_Start_b__4 (VA 0x28BB7E4; CustomBfPanel.__c__DisplayClass50_0.c:54-120).
  - Tracker "character","bf_animation","tap_bf".
  - Random.Range(0,4) -> BoyAnimator.PlayAniByIndex (0 izq, 1 abajo, 2 arriba, 3 der éxito).
  - Sonido: bfAudios[Random.Range(0,count)] vía SEPlayer.
- bfAudios se llena en CustomBfPanel.Start (CustomBfPanel.c:296-420) desde Singleton<UserProfileManager>.Instance+0x18 -> +0x60 = GameUIConfig.bfClickSound (UI/GameUIConfig.c:82-86, dump 75149). Hay gfAudios para girl.
- Qué elige white/black: NO RESUELTO. Los literales "white" y "black" aparecen en stringliteral.json (líneas 44835, 67443), pero no en el decompilado .c. El ui_config se carga en UserProfileManager.LoadNoteConfig (UserProfileManager.__c__DisplayClass33_0.c:24-40: bundle "GameUIConfig", item "ui_config", base AssetPathCenter+0xd0), llamado desde _FetchUserProfileAsync_d__11 (~línea 257) con perfil+0x38. No he identificado qué campo decide white/black ni la bandera de cuenta nueva.
- Auto-click cada ~5 s: NO VERIFICADO (no busqué timer).

Port:
- RecoveredSkinPreview.cs:99: carpeta = girl ? "GfClick" : "BfClick" (Resources/RecoveredSkins606). Clip aleatorio (consistente con el original).
- RecoveredSkinPreview.cs:13 y 20-27 comentan el mismo flujo.
- grep en Assets/BBPC/Runtime de "ui_config", "white", "black", "isNew", "newAccount": sin resultados. NO encuentro en el código del port la lógica de "cuenta nueva" que describe el usuario. Por tanto no puedo confirmar el forzado; el código no lo muestra.
- Edit Team: NO VERIFICADO si usa el mismo clic.

## 3. Canción gratis

- Original: /beatmusic/stage/free -> FreeSongHelper.<StartAsync>d__25.MoveNext (INDICE_rutas_y_textos.md:130). Decompilado de FreeSongHelper NO abierto.
- Ghidra: SplashPresenter._TryShowMainListAsync_d__11.c y Pages/MainRoom/Popup/Registries/FreeSongRegistry.c existen (listado de búsqueda), sin leer.
- Port: RecoveredFreeSongDialog.cs (94 líneas) y RecoveredHomeDialogs.cs. NO leídos.
- Pendiente: confirmar si el original pide free en Splash y cachea; si el port lo pide al abrir el diálogo.

## 4. Botón Elegir (Skins vs Edit Team)

- Fotos uploads\Team_edit_y_skin (8): NO VISTAS.
- Port: RecoveredSkinsScreen.cs:363 y RecoveredBattleTeamDialog.cs:139 usan sb/selGo para "Elegir"; sprites no verificados.
- Pendiente.

## Plan

Leaderboard:
1. RecoveredLeaderboard.cs BindLeaderboardControls: ocultar RegionList/ChallengeList/ tabs durante la carga, como RankPanel.CheckOpen y el original (fotos 11-03-43).
2. RecoveredLeaderboard.cs RenderLeaderboard: añadir filas vacías hasta seats con "La posición espera" (nobodyCellView) y footer, como RegionList.GetCellView.
3. Verificar "Top N %" y gris de burbuja contra el original.

Bf click:
4. Abrir CustomBfPanel.Start (CustomBfPanel.c:296-420) y localizar el campo del perfil que selecciona GameUIConfig (white/black); buscar bandera de cuenta nueva.
5. Buscar en Ghidra el timer de auto-click ~5 s en CustomBfPanel.Update (CustomBfPanel.c:2611).
6. Comparar con RecoveredSkinPreview.cs:99 y decidir si el port fuerza un clip.

Canción gratis:
7. Leer FreeSongHelper.<StartAsync>d__25 y RecoveredFreeSongDialog.cs; confirmar cuándo se pide /beatmusic/stage/free y si cachea.

Botón Elegir:
8. Ver las 8 fotos Team_edit_y_skin y comparar con el prefab/sprites de RecoveredSkinsScreen.cs:363 y RecoveredBattleTeamDialog.cs:139.
