# Bugs reportados por el usuario — 9-dic-2026 (build claude-latest 13:45)

## A. Sala privada / amigos (obrero A)
1. Invitación a sala privada recibida en MainRoom: aparece, pero al aceptar → consola "arena transition is inactive" y no entra.
2. En Season panel (página VS) aceptar invitación no hace nada y el popup se va.
3. Botón de Private Room: posiblemente tampoco funciona (verificar).
4. Invitar desde lista de amigos: el otro (original) acepta y le sale "room owner left"; el port vuelve al lobby al instante (ni se ve la sala).
5. Emojis recibidos: el LoadingIndicator "cargando" no gira; el nameframe mal puesto en ese mismo diálogo.
6. Click en Pending friends → muchos errores rojos en consola.
7. La cuenta del port sale "GAMING" en la lista de amigos aunque no esté en partida.

## B. Página VS
8. Iconos 3v3 y Boss: falta variante gris/cerrada cuando está pendiente de abrir (el texto "open in 44 hours" sí sale). Investigar Ghidra/typetree. **[HECHO en codigo (obreroB): PeriodicGameModeButtonStyle (Ghidra 0x2907F50): Incoming = tinte closedTint 0.5 (3V3, Boss); IncomingNextSeason = unknownFightSprite (Boss BOSSfightrukou-tongyong; 3V3 null = oculto). RecoveredSeasonPanel.cs. Captura: 3V3/Boss oscurecidos con "Open in 44 Hour(s)"; pendiente confirmacion del usuario]**
9. Falta botón SuperBoss/WorldBoss. **[obreroC: el boton existe; sin ventana abierta es correcto que se oculte. Click: SE_Tap + RecoveredWorldBoss.Open solo si world_boss_entry != null (WorldBossButtonEventHandler 0x29097D8, no comprueba Opening). Paso de driver `wbwin` (solo driver) inyecta ventana abierta+rango; pendiente confirmacion usuario]**

## C. Tienda
10. Hay lotteries con nombres que no deberían tener (pista del usuario). **[obreroC: RafflePanel.RefreshUI 0x28E3E6C: titulo = zone.title (JSON `title`, p.ej. 'More as BF'); si vacio, primer premio con rarity_v2 20/30 -> role.title o I18N SBF. Antes el port mostraba el titulo del primer rol. JSON real en _mcp_data/server_replies/shop_lottery_real.json (del LogReal606 de la tienda real); pendiente confirmacion. obreroD: capturada tienda real (esperar >=240 s: antes 'Tienda sin datos' era abrir antes de identidad/hora; RetryPreload ya reintenta) - 'More as BF', 'Orange Boy BF', 'Guitar Stickman BF' = zone.title]**
11. Ruleta EX Matt: falta Matt animado encima (hueco vacío). **[obreroC: el cover_res_pack tiene SpriteRenderer+Animator(BoyAnimator, 29 clips) y 13 ParticleSystem. UiPackWorker no exportaba SpriteRenderer en escenas UI: ahora emite renderer/sortingGroup; builder crea SpriteRenderer/SortingGroup; shop adjunta RecoveredUiClipPlayer (idle en bucle). Particulas: sin runtime, no portadas. obreroD: el pack e505c3e7 de StreamingAssets era el viejo sin SpriteRenderer/anim.json y tapaba la reconversion: lo quite del repo (copia en BB_PC\_backup_uipacks), se reconvierte desde CDN a ui-v1; captura: Matt oscuro + 2 personajes laterales visibles, idle animado (cambia entre capturas), recortado por el scroll y detras del boton Get; ver _mcp_data\shots61209_225832_3/4 y 230656_2. Pendiente comprobar con el original]**
12. "Cosas incoherentes" en la tienda: auditar contra original.

## D. Pases / misiones
13. (obreroC: paso driver `passredsim`) Falta puntito rojo de "algo por reclamar" en Freeplay Pass (¿y VS Pass?). **[PENDIENTE: el punto ya existe (RecoveredBattlePassBar ClaimTip = BattlePassAnimBar.redIcon; RecoveredVsPassBar ClaimTip); sin evidencia en Ghidra de otro punto en las paginas de pase. Falta foto del original donde aparece. obreroD: CAUSA REAL = RecoveredBattlePassBar activaba ClaimTip (contenedor) pero BattlePassAnimBar.redIcon (typetree level3, MonoBehaviour pid 330 -> GO 61) es el hijo RedIcon, inactivo en el prefab; corregido a ClaimTip/RedIcon. Capturas: Freeplay 231712_1 (punto rojo junto a 'Claim Reward'), VS Pass 230656_4 (punto rojo). Pendiente confirmacion]**
14. Misiones: posible bug al reclamar día 7. **[PENDIENTE: revisados RecoveredSignIn/ClaimPeriod, sin fallo concreto; hace falta sintoma exacto/log]**

## E. Free song / canciones
15. Free song sin arreglar. Canción diaria gratis: contador y geometría OK; botón "vuelve pronto" en el original se oscurece al pulsar (sin acción); en el port no se oscurece. Verificar flujo claim = stage free original. **[HECHO en codigo: PlaySoonButton interactable (ColorTint pressed 0.784 del prefab); no verificable con clic sintetico instantaneo. Flujo claim (PostFreeUnlock + FetchFreeStage) coincide con lo anotado de Ghidra 0x2D9FDCC, no re-verificado]**
16. Canciones "hardcodeadas" como Elastic Destruction → NullReference al iniciar. **[HECHO (causa hallada): RecoveredCatalogView.cs:147 boton AD de fila variante llamaba Populate(row,item) sin variant -> row.Find("SongText") null (NRE). Ahora Populate(row,item,variant). Via driver K2M/23z entra a PlayRoom sin NRE (el fallo es del clic AD en la UI)]**

## F. Entry effect
17. Elegir uno bloqueado (VIP) en el original abre VIP dialog (el port tiene VipDialog que no hace nada, como premium en VS pass): enlazarlo. **[HECHO: BuyVIPButton abre RecoveredBattlePassVipDialog (captura: VIP Pass)]**
18. Pulsar de nuevo el mismo slot: original reinicia la animación de preview + SE; port no. **[HECHO en codigo: OnCell reinicia el preview y suena SE_Tap (cell b__22_0); no verificado visualmente]**
19. Botón Default / ordenar por: original alterna Default ↔ ordenar por rareza; port no hace nada. **[HECHO: alterna Default/rareza (OrderByDescending rarity estable), reconstruye filas; captura muestra "Ordenar por rareza" y S antes que R]**

## Después
Seguir porteando. BossFight abre en ~44 h (usuario lo loggeará).

## Explorador (tienda/WorldBoss) — pistas para el próximo obrero
- 10: RecoveredShopScreen.cs:817-834 pone title = role.title del premio. Original (RafflePanel.RefreshUI 0x28E3E6C): LotteryModelV2.Title (+0x30), si vacío ProbabilitiesModel.Title (+0x28), si vacío I18N "SBF". RecoveredRaffleZone (ReadContracts.cs:103) no tiene title. ThemedDialog.cs:99/:159 usa role.title ?? rid (rid crudo). Falta JSON real con el campo title (GET de shop real permitido).
- 11: Matt viene del prefab zone.cover_res_pack (RecoveredShopScreen.cs:785-797); el pack solo exporta lo estático. Listar hijos del prefab con UnityPy para ver si es Animator/partículas/Spine.
- 9: WorldBossButton existe (RecoveredSeasonPanel.cs:15, lógica RecoveredSeason.cs:84-95 = GetPeriodState 0x2909D40). Se oculta si rango < min_rank o no hay world boss vigente → puede ser correcto. El click no comprueba Opening (SeasonPanel.cs:50), revisar contra WorldBossButtonEventHandler.

## Estado seccion A (obreroA, 9-dic noche; sin verificar por el usuario)
- 1/2/4/7: HECHO en codigo (commit 9a26b56 + posteriores). Causa: pagina VS inactiva -> ArenaTransition sin corrutina -> inRoom=true sin pantalla (952 aceptado sin room/join, create saltado y 950 con token viejo, ubicacion 930 atascada en app 5). EnsureVsPage + guard ArenaTransition + JoinInvited. Captura: crear sala desde pestana Home muestra la sala. Pendiente: ruta freeplay de 930 (app=1/game=4) no verificada.
- 3: HECHO (pack d1e55fba habia perdido ChooseRoomDialog/JoinRoomDialog por reconversion parcial; regenerado con las 5 escenas). 5: spinner (.LoadingIndicator en UiBuilder) HECHO; nameframe del dialogo: PENDIENTE (typetree guildDisplayType=1 coincide, sin diferencia hallada). 6: PENDIENTE (sin traza; paso driver friendpending para repro).

## G. Sala privada en partida (usuario 10-dic)
20. Al aceptar invitación: la página Season se recarga y sale el popup "complete the worldwide and climb the ranks…" (SeasonDescription) encima de la sala privada.
21. Icono de rango "maestro del ritmo" muestra el de legendary (solo en salas donde el port NO es owner; en sala creada por el port sale bien).
22. Etiqueta "YOU" en medio en vez de sobre el personaje propio.
23. Emojis en sala: no sale el globo al mandar uno.
24. Al iniciar no sale la animación de "fight".
25. Pantalla de carga: skins placeholder; fondo en movimiento sin las plataformas de los personajes.
26. En sala en línea el jugador MUERE (no debería), puntos -11 (no puede bajar de 0), barra de vida sin iconos, congelado al morir.
27. Nameframe toast: foto del original ya subida en C:\Users\elpri\Downloads\BB_PC\uploads (Private_room_y_emoji / Friends_y_namebox / Test_private_room).
- Pending friends: ya no salen errores rojos (sin confirmar).

## Estado G 20/21/22/23/27 (obreroF, 10-dic; sin verificar por el usuario)
- 20: RecoveredVsPopupQueue no abre SeasonDescription/Holiday/WorldBoss si RecoveredPrivateRoom.Engaged (busy||inRoom) (espera 1 frame tras Offer). Sin probar con invitacion real (requiere 2.a cuenta).
- 21: SongSelectionPresenter.OnRankChange / OnlinePreparePresenter: rank>=700 -> 600 antes de GetRankSpriteByRank (Ghidra). Corregido ApplySongRank; no probado con sala ajena de rango>=700.
- 22: YouImage x = bounds.center.x del sprite (el transform del tag del port no coincide con el sprite, YouDiag). Captura en sala propia. Pantalla de carga (YouImage de RecoveredVsLoading) NO tocada (obreroG).
- 23: el eco real 3020 trae el emoticon en payload.event_detail.emoticon (no payload.emoticon): FindEmoticon. Paso driver roomsend (envio real a sala propia).
- 27: rank_info venia dentro de user en el 955 y no se leia: icono de rango en el toast. Marco/BgImage del toast: sin diferencia hallada en typetree (BgImage es padre de Name&Rank).

## Estado seccion G 24-26 (obreroG, 10-dic; SIN compilar ni probar: el lock de build lo tuvo obreroF >50 min; sin verificar por el usuario)
- 26: commits 5592f1a + e1adf62. Puntos: vsScore clamp 0..dificultad*1000 (VSAddPlayerScore 0x2CF8D3C). Muerte: Session.NoDeath en AttachSession (VSDealRecord 0x2CF855C no toca Blood). Iconos: RecoveredVsHud.SetHeadIcons (BFHeadIcon/BossHeadIcon = VSLifeBar.BFImage/BossImage; head_icon del primer rol). Falta: icono por defecto "VersusBattle/DefaultPlayerHeadIcon" (no encontrado en el export).
- 24: RunMatch (IN 1042) lanza RecoveredArenaTransition (OnlineLoadingPresenter.EnterPlayRoom 0x26EB7B4, mid b__19_0 0x26EC358). Sin verificar.
- 25: NO resuelto. En Ghidra (RoleQueue/OnlineVSLoadEffect/RoleRankInfo) y en el pack de level10 (Canvas20 LeftCell) no hay plataforma; no hay URL de plataforma en LOG_NET. Pendiente de pista (RankEffectController ya portado).
- PKSlider: solo aparece con pk_phases del 1210 (matchmaking); en 1040 de sala no. No portado en salas.
