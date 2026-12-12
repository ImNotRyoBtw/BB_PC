# Re-verificacion contra fotos del original (uploads\ordenadas) - por tandas
Metodo: foto del original (720x1280, 29-nov, cuenta Monika895803) vs captura propia del port (_mcp_data\shots, 444x960 vertical) en el mismo estado. Las fotos son de otra cuenta/fecha: se separan diferencias de ESTADO (datos de cuenta/servidor) de diferencias de PREFAB/LOGICA. Regla: solo se corrige con evidencia (prefab/Ghidra), nunca midiendo sobre la foto. Escala: el CanvasScaler (ref 828x1792, match=altura) explica que los dialogos ocupen 80% del ancho en 9:16 y 97% en 9:19.5; no es una diferencia.

## Tanda 1: vs-panel (05-11) y clan (05-16, 05-19, 05-22)
Capturas del port: 20261207_234750_1 (VS), _2 (menu Clan), _3 (Join Clan), _4 (Received Invitations).
- VS home: mismos elementos y posiciones relativas (RECOMPENSA, Mi Record, barra de rango con 3 estrellas, ?, Boss Fight, 3v3, boton dorado, Entry Effect, Friends, Edit Team, nombre, Batalla en linea, Clan, Private Room, barra inferior). Sin diferencias de prefab.
  Diferencias de ESTADO (no son bugs): cabecera "Claim Reward" (foto, rojo) vs "Ends in 9 Day(s)" (port: la cuenta del port no tiene reclamo); temporizadores ("Close in 19 Hour(s)" vs "Open in 3 Day(s)"); cohete x0 vs x2; boton derecho "Grand Dash 0/11" (foto, 29-nov) vs "Companions 3/8" (port: el hotfix S28 de la config dinamica cambio el texto del RoleCollectionButton; el port lo toma de la config actual); BF por defecto vs Red as BF; mini icono de estrella x2 a la izquierda de Boss Fight solo en el port (inventario de la cuenta).
- Menu Clan (OutsideGuildOperationDialog): titulo, 3 botones (rosa/morado/verde) y X identicos.
- Join Clan: cabecera roja con cinta, buscador "Search Name", "Available/Active Clan" + refresco, filas con nombre/Lv./n-max/MIN/icono, boton Join/Apply: identico. El contenido difiere por datos del servidor (el port recibio 3 clanes, la foto 5+).
- Received Invitations: cinta, X, "Delete All": identico; el port muestra 1 invitacion real (N25), la foto ninguna.
- Correcciones aplicadas: ninguna (no hay evidencia de diferencia de prefab).
## Tanda 2: recompensas-rango (06-04, 06-08, 05-58, 05-08), Star Booster (06-35), VS pass, edit-team (05-35, 05-39, 05-31), skins/Entry Effect (05-54), grand-dash (06-22)
Capturas del port: 20261207_235609_1/_2 (SeasonDialog rango + Collections), 20261208_000550_1/_2 (Star Booster + SeasonDialog), 20261208_001950_1..3 (Team), 20261208_102103_1..3 (Grand Dash, Entry Effect).
- Icono de estrella "x2" a la izquierda de Boss Fight (solo en el port): CONFIRMADO como estado, no bug. Ghidra DefendCardPresenter.InitCard(count): texto "x"+count y el nodo defendCard se activa solo si count>0 (RankHelper/RankBar.shieldCount = tarjetas Starkeeper/escudo). La cuenta del port tiene 2; la de la foto 0 (la foto 06-13 de VS Pass muestra "Starkeeper*2" sin reclamar).
- Star Booster (06-35): dialogo identico (titulo, texto, NO rojo / YES verde, franja azul 40-60% de alto en ambos).
- SeasonDialog rango (06-04): estructura identica (cinta roja, pestanas, filas con icono de rango + nombre + premio). DIFERENCIA CORREGIDA: en las filas con BF de premio (Oro IV, Platino IV, Diamante IV) el arte del BF y el icono de anillo desbordaban la caja de la portada (fitBox 210x210). Ghidra RewardDisplayCell.RefreshUI llama BFCoverComponent.UpdateRole(120, 120, ...) (0x42f00000): fitBox = 120. Verificado en captura 20261208_000550_2 (Jason as BF dentro de su caja). (RecoveredSeasonDialog.cs)
- Collections (06-08): identico en estructura (barras 0/80, 0/60, ...), premio dentro de la caja.
- Edit Team (05-35/05-39/05-31): estructura identica (Team, ?, vista previa, filtro, pestanas No.1/2/3, tarjetas con No.N y check). Diferencias de ESTADO: la cuenta del port tiene mas BFs, el filtro muestra "Default" (RarityOrder es estatico, la foto estaba en "All"), boton PINNED (funcion mas nueva), BF en uso Red. DIFERENCIA (texto): el port mostraba "EN USO"/"ELEGIR" en mayusculas fijas (RecoveredSkinsScreen.cs: literales) mientras la tabla de localizacion trae Inuse_bf = "En uso", Choose_bf = "Elegir" y las fotos 05-35/05-54 muestran "En uso"/"Elegir". Corregido a RecoveredLocalization (Inuse_bf/Choose_bf). Verificado en Entry Effect (captura 20261208_102103_3: "En uso"); el "EN USO" del Team salia del mismo literal o de la fuente gruesa de Sort/Select (RecoveredBattleTeamDialog.cs:91, decision del 30-nov): pendiente de recaptura del Team con el build corregido.
- Entry Effect (05-54): DIFERENCIA CORREGIDA: el titulo de la pestana azul ("Entry Effect") salia en blanco. La tabla trae entry_effect_shop = "" (vacio) y el codigo usaba esa clave; la foto muestra "Entry Effect" = clave entry_effect. (RecoveredEntryEffectDialog.cs). Verificado en captura 20261208_105732_1 (titulo "Entry Effect" visible).
- Grand Dash (06-22 / pantalla de Companions): estructura identica (titulo, mosaico N/11, lista de tareas con flecha). El mosaico en el port esta iluminado porque la cuenta tiene 1/11 (la foto 0/11, siluetas). DIFERENCIA CORREGIDA: los BF EX (3V3 Battle, rarity_v2 30 + ex_level 1) mostraban el icono "S5/SS" en vez del icono arcoiris "EX1". Ghidra RoleModel.get_RarityV2 (0x28B363C): con EXLevel devuelve 100+EXLevel (ex1..ex6); sin EXLevel rarity_v2 si < 100, si no 30. RecoveredRarity.V2/StrictV2 no miraban ex_level: corregido. Pendiente de recaptura.
- VS Pass (06-13): sin captura propia en esta tanda (paso openpass disponible), pendiente. team-vs-3v3 (06-44): pantalla TeamVS no portada (sin equivalente en el port).
- Fuera de fotos: el popup "God Trial" de Trial (otro agente) se ve con los iconos de recompensa encima del texto "Fight the ... of ..." (captura 20261208_101339_1): posible solape de layout, sin foto para comparar.
## Tanda 3 (pasos de driver nuevos: grand, team, stickers, clancreate, nopopup)
Capturas: 20261208_112058_1 (Grand Dash), 20261208_124106_1 (Team), 20261208_115223_1 (stickers), 20261208_115851_1 (Create a Clan), 20261208_123259_1 (Shop), 20261208_114600_1 (pase de batalla).
- Rareza EX1 CONFIRMADA: Grand Dash muestra el icono arcoiris "EX1" en las filas 3V3 Battle (como la foto 06-22).
- "EN USO" del Team CORREGIDO: la causa era la fuente gruesa chatlong aplicada a Sort/Select en RecoveredBattleTeamDialog (decision del 30-nov), que solo tiene mayusculas ("EN USO", "DEFAULT"). Las fotos 05-35/05-39 muestran "En uso"/"All" con minusculas (fuente Clash). Desactivada: ahora "En uso" y "Default" mixtos (captura 20261208_124106_1).
- Create a Clan (05-26): identico (titulo, caja de nombre, "Up to 10 characters", Method/Minimum Rank con desplegables, boton rosa 1000 Create, pastilla de gemas arriba a la izquierda).
- Tienda/stickers (06-01): estructura igual (My Stickers + fila de stickers + pastilla de gemas, banner de bundle, Sticker Store con rejilla 4 columnas, precios 500/200). DIFERENCIA SIN RESOLVER: la foto muestra los precios (tachado + actual) DENTRO de la esquina inferior derecha del banner y los puntos de pagina abajo en el centro; en el port salen por debajo del marco y los puntos a la izquierda. El alto del banner se fija por AspectRatioFitter 828:440 (RecoveredPrivateRoomEmoji.cs) pero la foto sugiere un banner mas bajo (~w/2.5 incluyendo cinta); sin los valores del prefab (typetree de EmoticonShopDialog/BannerCell) no se corrige.
- Shop principal (foto 25時 00-04-13 vs 20261208_123259_1): misma estructura (pastilla de gemas + ticket, SUPER PAQUETE con cinta del nombre, "Ends in N Day(s)", precios dentro del banner abajo a la derecha, SORTEO, VS Legacy). Contenido distinto (otro paquete/fecha).
- VS home de Friends_y_namebox (03-58-24, cuenta Nightcord): mismos elementos; la cuenta del port no tiene nameframe ni clan (nombre simple), y no muestra Super Boss (world boss cerrado).
- VS Pass (06-13): el paso openpass del driver abre el "Battle Pass" (otro feature, captura 20261208_114600_1), no el "VS Pass" de la foto; el VS Pass se abre desde VSPassBar y los clics por coordenadas no lo abrieron. Pendiente de un paso que llame al dialogo directo.
- Observaciones del entorno: en las sesiones de captura aparece el popup/pagina "God Trial" (zona Trial) encima de lo demas; el paso nopopup cierra popups de la cola.
## Pendiente en siguientes tandas
VS Pass (3 fotos), banner de stickers (valores del prefab), Private_room_y_emoji, Leaderboard, mi record, Team_edit_y_skin, Free Song/Freeplay, Stickers, Skin_Name_change_and_Season buttons, Comparacion_vip_shop_pass, Test_private_room.

## Tanda 4 (VS Pass, Leaderboard, Stickers)
- Pasos de driver `vspass` y `leaderboard` (RecoveredTestDriver.cs); `inspect` imprime fuente/size/estilo.
- VS Pass (foto 06-15): estructura igual (cabecera, Activate Premium x0, barra de nivel, Free/Premium con tick/candado, popup LVS:Fuzz as BF). Recompensas concretas (Star Booster, +50) = estado de cuenta. Fotos 06-13 y 06-17 sin comparar.
- Textos de celda en "mayuscula": typetree declara chatlong-zrro3 (TitleText/RoleName); el port carga la TTF original (resources.assets_912), de diseno en mayusculas (a y A de igual altura). Strings en mixto en en/es.json; titulos de rol vienen del servidor. Sin cambio.
- Leaderboard (Clasificacion): sin diferencias de layout (tabs Desafio/Mexico, filas, fila propia magenta, separador de recompensa 300).
- Stickers: puntos de pagina centrados (IndexTableManager.ChangeLayoutGroup: childAlignment=4, childControlWidth=false) -> commit.
- PENDIENTE (aparcado) banner de stickers: en el port GiftBagBanner mide 828x714 en vez de 828x440; precios y puntos quedan bajo el marco (foto: dentro, abajo a la derecha). Prefab BannerCell: Background estirado sin ARF, precios anclados abajo-derecha dentro de la celda; GiftBagBanner tiene AspectRatioFitter modo 3 (ratio 1.8818) + MagneticScrollRect (elementsSize 828x440, resize FitToViewport). Intento con Bind(true,false) + VLG de Scaled sin force-expand + Shop flexible rompio el layout (Shop se comia el alto): revertido. Hay que replicar como el original dimensiona el banner (ARF + MagneticScrollRect), no con LayoutGroup manual.
- Comparacion_vip_shop_pass (02-19-29): popup "Instruccion" de probabilidades del draw (porcentajes 1/3/5/5/10%) = datos del servidor; sin comparacion de layout hecha.
- Sin comparar aun: Team_edit_y_skin, Freeplay/Free Song, mi record, Skin_Name_change_and_Season buttons, Test_private_room, Private_room_y_emoji.

## Tanda 5 (Team, Skins, Rename, Private room, Stickers) - capturas del port vs fotos
- Team (10-39-13..): cabecera Team/?, boton Elegir/EN USO, tabs No.1/2/3, orden y PIN/HIDE: misma estructura. Foto muestra Elegir y PIN+HIDE (rol no en uso); el port muestra EN USO y PINNED (rol en uso) = estado.
- Skins (Skin_Name_change 09-30-54): tabs BF/GF/REVIVIR BF, EN USO, PINNED, barra de nombre con N25: igual de estructura. Dialog Instruccion (animacion BF) y menu "Cambio" (Nombre / Marco de nombre) con "Cambiar marco de nombre": NO comparados (el paso openrename del driver abre directo "Cambia tu nombre" tras elegir Nombre; el menu Cambio y la lista de marcos no se han capturado).
- Marca "T" (arriba-izquierda de cada celda): en las fotos aparece en todas las celdas; en el port solo en algunas. Condicion de visibilidad sin verificar en Ghidra (BFCoverComponent.UpdateRole / StateSetButtons); puede ser estado (roles fijados).
- Private room (Test_private_room): estructura igual (Room Number/Copy, Current Songs, Entry Effect, Edit Team, YOU, boton Battle/Ready). Diferencias de contenido: decor de fondo (foto Nightcord at 25:00, port fondo azul oscuro) y rol de la cuenta; Ready/Battle depende de host vs invitado. Sin cambios.
- Stickers: ver tanda 4 (banner aparcado). Precios y puntos siguen bajo el marco.
- `freesong` no abrio pantalla alguna en esta ejecucion (queda en el home): paso de driver por revisar. Freeplay/Free Song/mi record/Comparacion_vip_shop_pass restantes: sin comparar.

## Tanda 6 (Freeplay, mi record, Team T, VS Pass 06-13/17)
- Marca "T" de celdas (Team/Skins): TeamIconButton.RefreshStateType (Ghidra): stateIcon visible si state != 0 (Pinned=1 -> sprite 0 "T", Hidden=2 -> sprite 1); el state viene de CustomBfModel. El port aplica la misma logica; en las fotos todos los roles estan fijados = estado de cuenta. Sin cambios.
- VS Pass 06-13/06-17: misma estructura; en foto sin reclamar (RECLAMAR) y en port reclamado (tick); popup STAR BOOSTER / GET STARS FASTER de la 06-17 no reproducido.
- Freeplay (home): cabecera FREEPLAY/STORY MODE, tabs TODO/NUEVA/FAVORITOS/..., filas JUGAR/VERSIONES con dificultad y estrella: misma estructura que la foto. Diferencias de contenido (iconos ADS vs FREE, progreso "n/9") = estado.
- Mi record (RecordDialog): titulo "Temporada N-nombre", avatar, caja de nombre, Juegos/Victorias/Derrotas, "Rango mas alto", X: coincide con la foto; "Divinity revealed to 2" y marco/N25 son estado.
- `freesong` (ShowFreeStage) no abre dialogo en la cuenta de pruebas (FreePolicyProgressive/RecommendDialog segun politica); Free Song y menu Cambio / marcos de nombre sin capturar.
- Build no copiada a Builds\claude-latest (lock ocupado).

## Tanda 7 (Free Song, Cambio, marcos, Instruccion Skins)
- Free Song no salia: stage/free devuelve data={} para la cuenta de pruebas (sin etapa hoy) = estado de servidor. Simulado en Dev (paso `freesongsim SID 0|1`, RecoveredServiceClient.SimFreeSong solo isDebugBuild) con Go To Sleep (nXD2).
- Estado Current (Obtener&Jugar): coincide con la foto. Estado Next ("Vuelve pronto"): foto con textos vacios y "?" grande; el port mostraba titulo/artista/dificultad y no pintaba el "?". Ghidra RecommendDialog.RefreshUI (rama Next): difficultText/songNAmeText/artistNameText = "" y nextObject activo. El "?" es el Texture2D original "wenhao" (RawImage; el conversor no exporta texturas de RawImage): exportado a UiPacks/c2896.../Textures/wenhao.png y cargado en Bind. Corregido.
- Cambio (ChooseChangeDialog): coincide con la foto (titulo Cambio, Nombre, Marco de nombre, X). Instruccion de Skins: coincide (titulo, texto, ACEPTAR).
- Marcos de nombre (RecoveredNameFrameDialog): la lista del port muestra una fila "Sin Marco" recortada por la izquierda; la foto muestra 3 filas (Sin Marco, Funkin' Black Friday...). Marcos propios = estado de cuenta; el recorte izquierdo de la fila no esta verificado.

## Tanda 8-10 (Free Song, RawImage, marcos, Shop)
- UiPackWorker (tools\uipack, fuera del repo) ahora exporta RawImage.m_Texture (Texture2D del bundle) a Textures/*.png + asset type Texture2D; builder: RecoveredUiPacks.LoadTexture. Auditoria de packs: solo c2896 (wenhao, empty_image), 387e8c (empty 1x1 transparente) y 906990 (bf01, escena no exportada) tienen RawImage con textura. c2896 regenerado (? de Free Song, commit 21b8890); 387e8c no se aplico (placeholder transparente, la captura de stickers salio descolocada).
- Marcos de nombre: la fila quedaba recortada porque el builder envolvia el prefab BorderButton (anclas 0, pivote .5, 348x74) en un wrapper y la rejilla colocaba el wrapper; ahora UseAuthoredLayoutRoot. Verificado en captura (SIN MARCO completo con check).
- Banner de stickers (aparcado): MagneticScrollRect.ResizeElements (FitToViewport) = celdas ancla 0-1, sizeDelta 0; GiftBagBanner tiene AspectRatioFitter modo 3 = FitInParent (mayor rect 1.8818 centrado en Banner). El alto de Banner sale del VLG de Scaled (My + Banner + Shop minHeight 500). Dejar el ARF sin estirado manual hizo desaparecer el banner (Banner sin alto del VLG en el port). Falta replicar el alto de Banner del VLG.
- Shop (24 fotos): estructura igual (SUPER PAQUETE, SORTEO, VS Legacy/Racers, Premium Legacy, draw Guitar Stickman con ? y HAZ UN DRAW, TIENDA BF con 30% OFF, JOYA). Diferencias = estado: porcentaje 0% vs 20%, "Ends in 0 minutos" vs 6 dias, silueta de bf no poseidos, precios IAP JOYA ("$69.00" en la foto, "-" en el port sin tienda). Popups (probabilidades, revelado de draw, confirmacion de compra) de las fotos no capturados en el port.

## Tanda 11 (envoltorios Build en layouts + popups Shop)
- Auditoria de envoltorios: escenas cuyo root es un rect de punto (anclas 0, pivote .5, tamano fijo) = 24 candidatas (BorderButton, WeeklyBossCell, Buddy/AddFriend/DealFriend/Guild*Cell, TrialReward*, PrivateMessage/ReplyMessageCell, DecorationPriceCell, PoolGlPanel, RewardBar, KeepsakeRewardBar, ...). Todas extraen la celda authored (ct.Find(scene)+SetParent, UseAuthoredLayoutRoot o estiran el hijo en Trial); BorderButton era la unica que usaba el wrapper. Sin otras correcciones.
- Popups Shop (capturas del port, VS Legacy / Premium Legacy / confirmacion de compra BF): estructura igual a las fotos (titulo con logo, X, "All", Draw once / Draw 10 Times con precio, barra de progreso, "Usando N Diamantes para comprar X?" NO/YES con fondo atenuado). Diferencias de estado: porcentajes y "0/10" vs "10/10 All BFs have been unlocked!".
- Revelado de draw (Continuar) no capturado: requiere un draw real (no se hace en dry-run).

## Tanda 12 (cierre de uploads)
- Comparacion_vip_shop_pass 02-19-29 (popup INSTRUCCION): el "?" del RafflePanel del port abre el popup INSTRUCCION con lista de probabilidades (icono, nombre, %): coincide con la foto (titulo, X, filas con % en verde, scroll). Nombres/valores = datos del servidor.
- Friends_y_namebox: el dialogo Friends del port (titulo, X, "Online friend(s): N", Friend Requests / Add Friends) coincide en estructura; contenido de la lista = cuenta. El popup de invitacion de sala del port ("Accept Invitation to join the Private Room") no aparece en estas fotos (las fotos muestran Create Game / Delete friend / Add Friends / Friend Requests).
- Private_room_y_emoji: sala privada con emoji (burbuja con corazon rosa) y Battle!!/Waiting another player: coincide; los pasos del editor de decor (Back/Front/Effect), Choose songs y la pantalla VS/gameplay no se recapturaron en esta tanda.
- Revelado de draw (Continuar con premio): no capturado; los pasos disponibles (themeddraw, shopclick RafflePanel) no lo disparan (shopclick abre el "?" de probabilidades; themeddraw no tiene panel activo en la cuenta de pruebas).
- Carpetas sin comparacion completa: Private_room_y_emoji (decor, Choose songs, VS), Friends_y_namebox (Create Game, Delete friend, Add Friends, Friend Requests), freeplay pass (2), Comparacion_vip_shop_pass (5 de 6). Logs_frida_* son logs, no fotos.

## Tanda 13 (cierre de carpetas con pasos de driver por nombre)
- Pasos nuevos: `raffledraw 1|10` (pulsa ButtonsContainer/1Button|10Button; con BBPC_DRYRUN_LOTTERY=<lottery_x10_response_body.json> sin POST), `roomdecor`, `roomsongs` (RecoveredPrivateRoom.DebugOpenDecor/DebugOpenSongs, solo Dev). Friends: `clickname HandleButton` (Friend Requests) y `clickname AddButton`.
- Revelado de draw (Comparacion_vip_shop_pass / Shop): capturado con la respuesta grabada; fondo oscuro, caja, premio con "50", Saltar, Continuar: coincide con las fotos (premio 50/100 de diamante).
- Friends_y_namebox: Friend Requests (cinta, X, panel blanco, Delete All / Accept All) y Add Friends (Your ID, Search ID, lupa) coinciden con las fotos. Create Game / Delete friend no recapturados.
- Private_room_y_emoji: editor de decor (pestanas Back/Front/Effect, items poseido/Comprar con precio) coincide; "Choose songs": `roomsongs` no abrio el dialogo en la sala creada (OpenSongPicker); sin capturar. VS: `roombattle left` muestra el aviso CONSEJOS "Other player left" (simulacion del lado anfitrion); las fotos muestran el aviso del lado invitado ("Room owner has left"); la pantalla VS/gameplay no se capturo.
- freeplay pass (Battle Pass): cabecera BATTLE PASS + Ends in, OBTEN RECOMPENSAS, FREE / VIP PASS, EXTRA REWARD, RECLAMADAS 0/10, CERRAR: coincide.

## Tanda 14 y RESUMEN FINAL de la reverificacion
Cierre de tanda 14:
- Choose songs: no abria porque el pack d1e55fba solo tenia convertida WaitForResultDialog (log "escena ChooseSongsDialog ausente"). Regenerado con ChooseSongsDialog y SongsLevelBar (WaitForResultDialog identica). Captura: lista Bronce..Crown con check, X, titulo: coincide con la foto (el rotulo "Crown Mic/Mix" del ultimo item viene de localizacion/servidor).
- Create Game (CreateFriendGameRoomDialog via `friendcreate`): Invite + nombre, Boss Fight (Closed), Private Room: coincide con la foto.
- Delete friend (`frienddelete`): "Delete friend?" con caja de nombre, Cancelar/Aceptar: coincide.
- Pantalla VS de sala (`vs1040`): YOU / VS / Official, barras, tarjeta de cancion: coincide con las fotos.
- Pasos de driver nuevos: frienddelete, friendcreate, raffledraw, roomdecor, roomsongs, vspass, leaderboard, freesongsim, openchoose, openframes, skinsinfo.

RESUMEN FINAL
- Coincide (estructura/layout; las diferencias son estado de cuenta/servidor): Team/Skins, VS Pass, Leaderboard, Freeplay, Free Song (ambos estados), mi record, Cambio / Instruccion / marcos, Private room (HUD, decor, Choose songs, emoji, VS), Friends (lista, Requests, Add, Create Game, Delete), Battle Pass, Shop (estructura y popups, revelado de draw, confirmacion de compra), Stickers (excepto banner).
- Corregido en la reverificacion: fitBox 120 de RewardDisplayCell; En uso/Elegir; titulo Entry Effect; rareza EX (V2 con ex_level); fuente del Team; "?" y textos vacios de Free Song (estado Next) + exportador de RawImage.m_Texture en UiPackWorker; fila de marcos de nombre (wrapper); puntos de pagina de stickers centrados; pack de Choose songs regenerado; Index Table de stickers.
- Queda: (1) banner de stickers (alto de Banner via VLG de Scaled + AspectRatioFitter FitInParent; precios/puntos bajo el marco); (2) marca T/estado pinned en celdas = estado, sin accion; (3) pack 387e8c sin textura "empty" (placeholder transparente, no aplicado); (4) fotos con solo comparacion estructural (sin medir) y diferencias de contenido que dependen del servidor (probabilidades, tiempos, IAP).

## Tanda 15 (banner de stickers resuelto)
- Causa raiz: UiPackWorker no exportaba AspectRatioFitter (aspect) -> GiftBagBanner quedaba de tamano 0 y por eso habia que estirarlo a mano (alto 714). Ahora el worker exporta aspect{mode,ratio,enabled} (GiftBagBanner: mode 3 FitInParent, ratio 1.8818); pack 387e8c regenerado (tambien Textures/empty). Se quita el estirado manual: Banner recibe 1/3 del sobrante del VLG de Scaled (force expand; Shop minHeight 500; verificado con inspect: My y Banner 421 unidades, Shop 921) y el ARF centra el mayor rect 1.8818 dentro (792x421).
- Captura: precios (2400 tachado / 1500) abajo a la derecha y puntos de pagina abajo-centro quedan dentro del arte, como en la foto. La captura se hizo durante el auto-avance del carrusel (desplazamiento horizontal transitorio).
- Crown Mic: rank_Crown = "Crown Mic" en en/es.json y en la foto original: sin discrepancia (la 7a fila Master es solo scroll/seleccion de la cuenta).
- Estado: se elimino el log de depuracion del banner tras la ultima prueba; la recompilacion final de verificacion fue interrumpida por falta de memoria (solo borra una corrutina y su llamada). Build sin copiar (lock de otro agente).

## Tanda 16 (11-dic, build %TEMP%\bbpc_mcp\build 23:03, capturas verticales; sin cambios de codigo)
| Pantalla | Foto original | Captura | Diferencia | Estado |
|---|---|---|---|---|
| Home (Freeplay) | - | home0/home | Dialogo de misiones (Check In/Daily/Weekly) se abre solo al inicio y bloquea; lista, cabecera y dock OK | ok |
| VS (panel temporada) | Skin_Name_change.../093151 | shot VS | Foto antigua: Super Boss, Summon; port: Boss Fight, 3v3, Companions 3/8, sin Super Boss/Summon, boton Clan a la izquierda; dependen de estado/evento de la cuenta | verificado vs Ghidra: Super Boss y Summon exigen rango>=min_rank (300); cuenta de prueba rank=100 => ocultos igual que el original; ver vs-botones-20261212.md |
| Season intro | - (sin foto) | seasonintro | "Temporada 28 / Grand Dash / Iniciar" sin foto con la que comparar | sin foto |
| Tienda (6 posiciones) | Shop/* | s_shop0-5 | Misma estructura (SUPER PAQUETE, SORTEO, VS/Premium Legacy, draws, REVIVIR BF, TIENDA BF 30% OFF, JOYA); difiere % / "Ends in 0 minutos" / IAP "-" = estado | ok |
| Skins | Team_edit_y_skin, Skin_Name_change/093054 | s_skins, s_skinsinfo | Sin etiqueta de clan sobre el nombre ni "ORDENAR POR TIEMPO" (port: "DEFAULT"); INSTRUCCION identico | estado/pendiente menor |
| Amigos | Friends_y_namebox | g_friends | Port: "Online friend(s): 0" y 1 amigo; sin seccion "Recently Played With"; Delete friend? coincide | estado |
| Entry Effect | Entry Effect/* | g_ee | Falta el rol del usuario (preview en RoleDecorContainer) y boton "Elegir"; ya documentado (RoleAssets, zona MCP) | pendiente |
| Stickers | Stickers/* | h_stickers | Estructura y banner OK; falta barra de scroll lateral violeta de la tienda; precios/poseido = estado | pendiente menor |
| Pase Freeplay | freeplay pass | c_pass | BATTLE PASS, Ends in, FREE/VIP, CERRAR coincide | ok |
| Pase VS | Comparacion_vip_shop_pass | f_vspass2 | Aparece el tip "Get Premium Ticket by VIP" al abrir (como original en estado sin VIP); recompensas de rango (f_vspass) OK | ok |
| Misiones | - | c_tasks | Check In con Dia 1-7 coincide con el diseno | ok |
| Ajustes | - | - | No pulsado (engranaje altera PlayerPrefs) | no probado |
Nota driver: `openfriends/stickers/eebtn` solo actuan en la pagina VS (click 130 925 antes); `vspass` solo tras abrir el panel de recompensa (60 105). Los dialogos apilados bloquean el resto (cerrar misiones: 405 158).

### Tanda 17 (12-dic): arreglos de la tanda 16 (capturas _mcp_data/shots/20261212_002055_*.jpg, _000121_3.jpg)
- Entry Effect: causa = el preview solo instanciaba el rol cuando habia efecto reproduciendose, y HasPrefab (bundles de stage) nunca era true para roles dinamicos. Arreglo: RecoveredEntryEffectPreview.ShowRoleOnly (rol del usuario sin efecto, como RoleDecorContainer.LoadRoleWithDecor en Start de EntryEffectShopDialog), BF equipado = Profile.bf en ServerRoles.bfs (como Skins) y HasRolePrefab/InstantiateRole. Captura: Temp BF rosa en el preview. "Elegir" ya existia (ChooseButton visible solo si el seleccionado != en uso; con "quitar" en uso sale "En uso"; no capturado con otro seleccionado).
- Skins: "DEFAULT" no era bug: OwnRolesHelper.RarityOrder es PlayerPrefNormalInt "OwnRolesManager.Sort.Use.Rarity" (persistente); el port lo guardaba solo en memoria -> ahora PlayerPrefs (la foto tenia modo "tiempo" elegido). Clan: RefreshNameZone ya pasa user.guild.guild_name; la cuenta de prueba no tiene clan (estado), no verificable.
- Stickers: la barra es un Slider hermano de ShopScrollView manejado por FixSizedScrollerSlider (0x295DC64), no un Scrollbar; el port lo ocultaba. Ahora RecoveredScrollerSlider (visible si contenido > viewport; value = 1 - verticalNormalizedPosition y viceversa). Captura: barra violeta presente.

### Tanda 18 (12-dic): Ajustes
| Pantalla | Foto original | Captura | Diferencia | Estado |
|---|---|---|---|---|
| Ajustes | - (sin foto) | 20261212_064840_1..4, 20261212_065639_2 | Estructura del prefab original, toggles guardan key_setting_*_off y restauran; version corregida a 'Versión 6.0.6'; Notification clave BBPC.* (original sin localizar) | ok sin foto; ver ajustes-20261212.md |
