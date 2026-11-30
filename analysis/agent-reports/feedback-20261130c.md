# Feedback 30-nov (3ª tanda, el usuario se fue a dormir: "hagan todos los pendientes")
Fotos: uploads\Freeplay (buscador + categorías), uploads\shop_goods.txt (respuesta real de /shop/goods, ¡no leer entero!), uploads\Shop, uploads\Comparacion_vip_shop_pass, uploads\freeplay pass, uploads\ordenadas. Respuesta de /season: C:\Users\elpri\Downloads\BB_PC\seasonnn_R.txt (solo grep).
Nota: el original del usuario tiene una textura retocada (fondo morado de freeplay); el resto vale como referencia. Su móvil: 720x1280, 320 dpi.

## A. VS lobby / VS Pass (RecoveredVsHome, RecoveredVsPass*)
A1. La carta del Starkeeper en el lobby sale debajo del botón Boss Fight (un trozo tapado). Revisar posición y orden.
A2. VS Pass: la barra de comprar nivel con gemas sale demasiado abajo (hay sombra antes del número 500).
A3. "Activate premium" del VS Pass: en el original lleva al diálogo VIP pass (Subscribe, con brillo arriba y la X arriba a la izquierda), no al VipTip.
A4. Key reward: el original dice "LV5: Fuzz as BF"; el port solo "Fuzz as BF".
A5. Paper BF (lv10) sale con rect azul y R; el original lleva rect blanco sin R (regla rarity_v2 estricta, como el pase freeplay).
A6. El icono de la skin sale mal posicionado. Investigar head_icon / icon / head_icon_dark y decor_info {loc: mflag, anchor} de role en /season (¿el original posiciona según eso?).

## B. Pase freeplay / VIP
B1. Botón SUBSCRIBE: le falta la animación de pulso (crece y encoge).
B2. Texto bajo SUBSCRIBE: "3 días gratis, después <amarillo>$119.00</amarillo>/1 semana" (precio local del IAP). Sin IAP: ¿qué muestra el original?
B3. Al reclamar en el pase freeplay sigue sin salir la animación de recompensa (GetRewardDialog).
B4. La corona del main room (bajo la rueda de ajustes) debe abrir el diálogo VIP; hoy no hace nada.
B5. No se pudo comparar el loading indicator tras comprar nivel.

## C. Main room / lista de canciones
C1. Buscador:
  - Original: al pulsar, el campo de texto se desliza desde la derecha hasta su sitio, y la lupa se encoge y vuelve a crecer convertida en X.
  - Port: aparece de golpe.
  - La caja blanca del input tiene píxeles transparentes y se ve el morado de detrás.
C2. Pestañas de categoría (TODO, NUEVA, FAVORITOS, artistas…): en el original el texto se ajusta a un área simétrica e igual para todas; el port lo estira.
C3. SE al pulsar las pestañas de filtro y el buscador (faltan).
C4. Geometría de la barra superior (diamantes, tickets): en el original hay más espacio rosa entre la barra y el techo. Comparar las posiciones con las fotos.
C5. Auditar "canción gratis diaria" (free song / stage free): tamaño, posición, funcionamiento y código, contra el original.

## D. Tienda
D1. "Ends in" sobre los PNG de los súper bundles: sigue todo en blanco (los días deben ir en amarillo).
D2. Tienda BF (Comprobar todo):
  - La fuente es incorrecta y los saltos de línea difieren.
  - El original OCULTA la barra de navegación inferior mientras está abierta.
  - Al hacer scroll los iconos no cargan (rect amarillo/azul vacío).
  - Las gemas cambian de fuente.
D3. Al usar BF draw ticket, el botón cambia a AMARILLO en el original; en el port queda azul.
D4. Diálogo "?" de probabilidades: blanco, con 1 rect amarillo y 1 azul sin icono, todo 0, sin scroll. Además no se puede SALIR del diálogo.
D5. Auditoría de fidelidad completa usando uploads\shop_goods.txt (qué falta por portar).

## E. Skins
E1. Los iconos de las skins R del usuario no cargan.
E2. Las pestañas usan sprites viejos (deben ser amarillo para la actual y cyan para las demás, como se hizo en Edit Team).
E3. Falta cambiar nombre.
E4. Falta el diálogo para cambiar de nameframe.

## F. Sonido
F1. SE en el resto de pantallas (pestañas de filtro, buscador, navegación…), según las llamadas a SoundManager.Play en Ghidra.

## Estado skins2 (E1-E4 + "?") - obrero skins2
- NO COMPILADO NI PROBADO: el lock bbpc_build.lock lo tenia `vsvip` durante toda mi sesion; no compile ni lance el juego. Codigo sin verificar (puede tener errores de compilacion).
- E1: RecoveredVisibleBind.Defer ahora hace host.SetActive(true) (BFIcon viene inactivo en TripleCell de skins.json).
- E2: pestanas con sprites del pack 8cc8 (biqoqian1-xz / biaoqian1-wxz / biaoqian2-xz / -wxz); Role y Revive = A, Gf = B (supuesto, igual que Edit Team; A/B por boton no verificado en el MonoBehaviour).
- E3/E4: RecoveredRenameDialog.cs (Choose/ChangeName) y RecoveredNameFrameDialog.cs; packs UiPackWorker 0cda37e7 (ChangeNameDialog) y 16abc1e3 (ChooseChangeDialog, ChangeBorderDialog, BorderButton). Endpoint POST /beatmusic/user/profile/v2 (nombre type 0 {screen_name,diamond,client_id}; marco type 1 {box_id,client_id}); lista GET /beatmusic/user/box/list ({items}). El marco se aplica al CERRAR si cambio la seleccion. Anadidos RecoveredServiceClient.GetUserBoxes/PostProfileChange y Profile en IsAllowedWrite. Log [BBPC.Profile] POST ... body= antes de cada POST; BBPC_DRYRUN_TEAM=1 los omite.
- "?": RecoveredSkinsScreen.OpenIntro (BaseDialog via RecoveredTipsDialog, titulo percentage_notify, texto bf_/gf_/bf_revive_introduction).
- Pendiente: compilar, verificar posiciones (UserNameZone, ChangeNameButton), mapeo de textos de resultado de marco, draw_info del marco, color del nombre, tabla de resultados UpdateProfileResult (inferida).
- Commit: 5f9acb1.

## Estado obrero vsvip (A1-A5, B1-B4)
- A3 hecho: PremiumPassBtn y Confirm del VipTip -> RecoveredBattlePassVipDialog.Open (SubscribeDialog; Ghidra VSPassDialog.ShowVipDialog -> ShowBuyPassDialog("vip_pass") -> CreateVIPDialog). Capturado: X izq., luz arriba.
- B4 hecho: VipButton (RecoveredFrontend.ShowVipStatus) abre el mismo dialogo (HomePageTopView lambda -> CreateVIPDialog "game_end_jump"). Sin capturar.
- A4: "LV{0}:{1}" (VSPassDialog 0x273.., BattlePassKeyRewardView) -> "LV5:Fuzz as BF" (formato original sin espacio). Capturado.
- A5: strict en key reward (celdas ya lo eran via BindContainer). Sin comprobar Paper BF lv10 en captura.
- A1: RankBar.SetAsLastSibling si star_shield>0 (carta sobre Boss Fight); captura: carta x2 entera sobre el boton.
- A2: RecoveredBattlePassBuyBar usaba TopPadding=87 del pase freeplay; VS pass pasa 0. NO verificado (el driver `scroll` no movio la lista).
- B1: RecoveredSubscribePulse (DOScale 0.9<->1.0, 0.52 s, loop, unscaled; Ghidra SubscribeDialog.Start). No hay Animator en el prefab salvo "light". Sin comprobar visualmente.
- B2: el original deja TryVipText="" si IAPManager no esta inicializado: ya es asi (sin precio inventado).
- B3: log real previo: POST battle/reward -> result=null (sin GetRewardDialog). Causa no determinada: anadido log "[BBPC.Pass] reward response=" (RecoveredServiceClient) y parser tolerante a {rewards:[..]} (RecoveredReadContracts). Falta reclamar uno real y leer el log; rewardpreview no probado.
- A6: fillAuthored opt-in en RecoveredCoverBinding (RecoveredCoverCache.cs): textura estirada al rect authored de BFIcon (200x200, uv 0..1, centrado en el pack del VS pass). Activado en celdas Role del pase y key reward del VS pass. Tienda/Skins pueden usar `binding.fillAuthored=true; useAuthoredBox=true` si su original rellena. Sin captura de comparacion.
- Tag backup/pre-vsvip-20261130; commits WIP; build copiada a Builds\claude-latest.

## Estado obrero mainroom (30-nov) - commit 20b8ec2, tag backup/pre-mainroom-20261130
No probado en el Player: el lock de build lo tuvo vsvip/shop4 ~45 min. El BB_PC.exe de 09:29 se compilo despues de mis ediciones (compila), pero no he visto capturas.
- C1 buscador: animacion portada de HomePageTopView 0x2D907D8/0x2D8FA70 (coroutines): lupa 1->0.1 InQuad 0.113 s, X 0.1->1 InQuad 0.113 s; input X 500->0 y sizeDelta -500->-60 en 0.24 s InOutQuad (ease sacado del enum: 5=InQuad, 7=InOutQuad); cierre inverso; SE_Tap en ambos.
- Caja blanca: en el typetree el padre (FilterContainer, transform 184) solo tiene RectTransform: NO hay Mask ni RectMask2D, y SearchMaskImage esta inactivo en freeplay (StoryModeController). El morado es el fondo retocado detras de los ~10 px transparentes del sprite sousuokuang; no se replica ningun recorte. Si sigue molestando, hay que ver una foto del original con el buscador abierto.
- C2 pestanas: celda 150x80 (spacing 0, padding 13), Image 176x80 con offsets {(0,8),(0,0)} por paridad, sprites upChoice/downChoice/upNormal/downNormal por paridad y seleccion, Text con bestFit 27-42 del prefab (ya no max(176,pref+44)).
- C3 SE: FilterView.ButtonClick (MoveNext 0x287DC18) llama SoundManager.Play(0)=SE_Tap solo si el filtro es distinto del actual; implementado igual. TabGroup.ShowTab sin SE.
- C4 barra superior: la diferencia viene de Screen.safeArea (MainViewController.Awake 0x285C654: outSideTop-30 si >30 desplaza HomePageTopView). El movil de la foto tiene notch; en PC safeArea=0, no se replica. CanvasScaler real: 828x1792, match=1 (altura).
- C5 free song: CanShowFreeDialog portado (flag launch_daily_song_window, Restriction.unlock_type==2 y unlock_status false, politica progresiva, NextNeedShowTimestamp pref FREE_SONGS_LAST_SHOWN_TIMESTAMP < hora servidor), auto-popup una vez por sesion en MainRoom (no en el test driver) y guarda expiration al mostrarlo. Obtener&Jugar = anuncio recompensado (DealADRewarded 0x2D9FDCC): sin accion y log [BBPC.FreeSong].
- Pendiente free song: con free_song_policy=0 (cuenta real) el original usa RecommendDialog.prefab (bundle dialog), no ProgressiveFreeSongDialog; falta convertirlo con UiPackWorker. Tampoco se pinta el estado (progreso/contador) de RefreshUI.

## Estado shop4 (obrero, 30-nov)
- D4 Explain: HECHO y visto. Causas: Button del builder con interactable=false (no cerraba), rutas de sprites del json ("Explain/..." inexistente -> banner/close nulos), TitleText con raycast que tapaba la X, NameText duplicado (se tomaba el de NameBoxComponent oculto -> "0"), BFCover/BFIcon inactivos en el prefab. Ahora: filas en orden de lista, probability+"%" si no hay display, rareza estricta, sizeDelta.y=count*160+630 (scroll funciona). Pendiente: filas de decor (type 5) vacias: RecoveredRewardModel no tiene campo decor (RecoveredReadContracts.cs, no mio); el Mask no oscurece el fondo (sin investigar).
- D2 BF: fuentes corregidas en bfstore.json (CLASH; DiamondsText=FORTE; el json traia Arial por error) y en explain json; barra de nav oculta al abrir y restaurada al cerrar (visto); covers por RecoveredVisibleBind + reintento a los 35 s (a verificar: en la ultima captura aun hay rects vacios abajo). Ajuste de icono: Ghidra (BFCoverComponent LoadTexture b__0) hace ajuste uniforme, NO relleno: no se cambio. Saltos de linea: el texto "descuento" aun envuelve distinto (no resuelto).
- D3: costText usa colorTicket (1,.82,.078) / colorDiamond (.204,.851,1) del prefab; visto amarillo el "1" en pantalla.
- D1: banner RemainTime = ends_in + "  <size=26><color=#FFCC00>t</color></size>" (ShopBannerCell); visto en amarillo.
- Sin hacer: ad_interval/boton anuncio, desc de zonas, pid_wins, rotate.all_rewards.

## Estado obrero freesong (30-nov) - tag backup/pre-freesong-20261130
- A: free_song_policy!=1 -> RecommendDialog (bundle lightdialog3 c2896daa, NO "dialog"; convertido con UiPackWorker a UiPacks/c2896daa..., raices RecommendDialog + ProgressiveFreeSongDialog). RecoveredFreeSongDialog.cs (Build/Bind); HomeDialogs.ShowFreeStage elige segun politica. Policy 1 sigue con el path JSON antiguo (sin tocar, no probado).
- B: RecommendDialog.RefreshUI 0x2D9EEA0 usa DifficultyStyleConfig.GetStyle: texto+color+sombra, BorderImage.sprite del estilo (mismo mapeo que RecoveredDifficultyStyles de la lista). Antes solo cambiaba el texto, de ahi "rect de una, texto de otra". Animator del marco no portado. La "estrella" de la foto es FavoritesButton (gris/amarilla: shoucangw/shoucangl del MonoBehaviour; shoucangl anadida al pack.json a mano desde el bundle).
- Estado unlocked (status && type==2): Next + PlaySoon + cuenta atras HH:MM:SS (Update 0x2D9F330). No probado.
- C: con el dialogo nuevo, 540x960 -> 1280x720 -> 540x960 mantiene posiciones y textos (capturas en _mcp_data\shots\20261130_095315_*, 100924_*). No reproduje el fallo con el dialogo viejo (Progressive desde JSON); causa no determinada, no se toco RecoveredUiBuilder.
- D: fotos en uploads\Free Song (2). Capturas coinciden en layout (titulo, marco, tira, boton, "Ahora no", X). Difieren: cuenta de test (cancion/dificultad distintas), dificultad en ingles "Ultimate" (original "Experto" en es: mapeo de la lista, no tocado), marco rosa por estilo Ultimate.
- Paso driver `freesong`. Obtener&Jugar sin accion (anuncio recompensado) salvo FreeUnlockStatus. Build copiada a claude-latest.

## freesong2 (obrero)
- Obtener&Jugar bloqueada: POST /beatmusic/stage/unlocking {"reason":"daily_free","sid"} (Dictionary->POSTRequest, sin client_id; OK = HTTP200; fallo = aviso loading_fail_retry_later) -> refresca stage/free -> SelectFreeStage (flujo normal). Ruta en IsAllowedWrite. BBPC_DRYRUN_TEAM=1 lo omite con log. Probado en dryrun: entra a PlayRoom.
- Etiqueta dificultad: clave/mapeo correctos (Experto=difficulty_expert); la cuenta tiene otra cancion (Ultimate real). StageMetaModel.Difficulty = JSON difficulty_v2 solo; el port lee difficulty_v2 igual (clamp 1..8). Sin fallback a difficulty.
- Pendiente: estado desbloqueado (Next/cuenta atras) existe en codigo pero no se vio en captura (cuenta bloqueada).

## Nuevas fotos (usuario, 30-nov tarde)
- uploads\Skin_Name_change_and_Season\: apartado de skins, su "?", diálogos de cambiar nombre y /season de una cuenta Beat God, que muestra más botones según el rango; el original lee rank 100-800 de /season. Ojo: el usuario tiene fondos retocados.
- uploads\Free Song\: diálogo con contador y el botón gris "Vuelve pronto". Al tocarlo se oscurece (¿transición ColorTint del Button?).

## iconfit (obrero)
fillAuthored quitado; fitBox=(wi,hi) del caller original en pase, VS Pass key, tienda BFStoreCell, Skins/Team, Season, GetReward. Captura openpass: Fallen Guy Blue llena la celda (roza bordes). Sin capturar: VS Pass, tienda, Skins (el clic a tienda fallo). Tabla en role-icon-layout.md sec. 5.
