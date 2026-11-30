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
