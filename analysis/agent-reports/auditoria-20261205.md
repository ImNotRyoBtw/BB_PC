# Auditoria 1 a 1 (obrero auditor, 5-6 dic)
Capturas del port: _mcp_data\shots\20261206_014101_* (landscape/ASPECT, VS/rename), 20261206_072530_* (vertical 444x960: lb1-3, skin, rename, team, pass). Cuenta de prueba distinta a la de las fotos (sin nameframes, sin clan, sin free song hoy), asi que datos no comparables; solo estructura.

| Foto / pantalla | Diferencias vistas | Estado |
|---|---|---|
| Free Song (ProgressiveFreeSongDialog) | Franja titulo: el port ponia sprite=null+negro 0.6 (medido de foto). Original: BG sprite songback (negro alpha 201/255). | Corregido (RecoveredHomeDialogs.ShowFreeStage). RecommendDialog: sin dialogo en el port (sin etapa gratis hoy), no verificable. |
| Freeplay | Estructura igual (cabecera gemas/ticket, FREEPLAY, STORY MODE, tabs, filas, barra). Port: boton ADS rojo y banner "Ends in 4 Day(s)" en vez de Claim Reward (estado de cuenta); icono de la 5a pestana = auriculares (foto: carita) - depende del rol equipado, sin verificar. | Sin diferencias de layout |
| Leaderboard | Cabecera, tabs Desafio/pais, filas con puntos, fila propia magenta y separador de recompensa 300 presentes. Port abre ya desplazado a la fila propia (37); fotos solo muestran el tope: no verificado si el original salta a la fila propia. Nameframes: ninguna fila visible tenia box propio (cuenta/ranking sin ellos); no pude reproducir el fallo de carga. | Pendiente verificar scroll inicial (Ghidra) |
| Skin / nombre | Cambia tu nombre: titulo, 1000 gemas, Cancelar/CONFIRM presentes (CONFIRM resuelto). Port: barra de nombre simple (cuenta sin nameframe/clan); faltan los 3 botones "+" verdes (slots de equipo) de la foto: probable dependencia de cuenta, no verificado. Error de consola "Coroutine couldn't be started because 'BBPCAnimatedPreview' is inactive". | Error corregido (guard en RecoveredSkinPreview.LoadRole), sin compilar/probar |
| Season panel / Mi record | Dialogo Temporada: titulo, rol, nombre, estadisticas, "Rango mas alto". Titulo en port "Temporada 28-Grand Dash" envuelto por ancho de pantalla distinto; sin clan/nameframe por cuenta. | Estructura igual |
| Team edit | openteam no mostro el dialogo en 072530_6 (solo skin tab + consola de error). Falta verificar con foto Team. | Pendiente |
| Pase freeplay / VIP | Battle Pass: Ends in, BATTLE PASS, OBTEN RECOMPENSAS, barra de nivel, Free/VIP Pass, filas 1-3, boton 250 gemas, CERRAR. Mismas piezas que la foto. | Sin diferencias de layout |

## Pendientes antiguos
- bf click: hecho (Tap pone actionTimer=0).
- Rename CONFIRM: visible en captura. Hecho.
- Lottery RewardAnimationDialog: zona tienda, no tocado.
- Particulas de rango, revive, nameframes del leaderboard: no verificados (necesitan cuenta con esos datos / partida).

## Segunda tanda (6-dic, build con --rebuild, capturas 20261206_074302_*)
- Compila (sin CS errors). Skins/Team: ya no sale "Coroutine couldn't be started ... BBPCAnimatedPreview" (guard LoadRole verificado en captura 1 y 3).
- Leaderboard salta a fila propia: FIEL. Ghidra ChallengeList (0x29D1xxx): ReloadData(f) con f=(rank-1)/(seats+1) si rank>5, 1.0 si seats-rank<6, 0 si no. El port ya lo replica (RecoveredLeaderboard l.138).
- Botones "+" de Skins = RoleDecor (CustomBfPanel.decorButtons, RefreshAnimationList 0x28B8A78): visibles solo si AppConfigManager.DecorEnable() && pestana BF (type 0) && BF no por defecto; hijos 0/1/2 activos segun role.decor tiene clave 2/7/9 (DecorLocation). El port NO porta DecorativePanel (RecoveredBattleTeamDialog.cs lo declara no portado). Gap real = feature Decor, no un ajuste.
- Icono 5a pestana: el port usa el sprite del prefab de navegacion 6.0.6 (comentario en RecoveredNavigation.cs: las fotos son de 6.0.2, otro icono). Diferencia de version, no bug.
- Team: `openteam` del driver no abre el dialogo desde la pestana Skins; desde VS > Edit Team (click) si abre (captura 3). Comparado con foto: faltan botones PIN/HIDE y "Ordenar por tiempo" ya existe como DEFAULT; boton "Elegir" aparece solo si el rol mostrado no es el equipado (aqui esta equipado => EN USO). Pin/Hide: declarado no portado en RecoveredBattleTeamDialog.cs.
- Revive (captura 6, morir con botplay off): "Reiniciar?" + corazon roto + "Revive gratis" + Cerrar. Pausa tras revivir implementada (RecoveredPlayRoom l.93, ShowPauseNode). No hay foto del original para comparar; audio PlayerDeath sin recurso.
- NO verificado: Free Song RecommendDialog (la cuenta no tiene etapa gratis hoy; FetchFreeStage devuelve null y el port no muestra dialogo vacio), particulas de rango (cuenta en Bronce), nameframes del leaderboard (ninguna fila con box).

## Tercera tanda (6-dic, build con --rebuild; capturas 20261206_104432_*, 110553_*, 112946_*)
- "+" de Skins (RecoveredSkinsScreen): DecorButtons del prefab navigation.json activo si config decor_enable && pestana BF && BF no por defecto; hijos Top/Left/Right segun role.decor_info claves 2/7/9 (CustomBfPanel.RefreshAnimationList). Visibles en captura 104432_4. Sin accion (log): DecorativePanel (editor de decors, endpoints role_decor/info|anchor) NO portado; sin captura de red real para esos endpoints (0 hits en LogReal606/LOG_NET).
- Team (RecoveredBattleTeamDialog): StateSetButtons PIN/HIDE activados (StateSetButtons.Refresh: ocultos para BF por defecto; HIDE oculto si el rol esta en un slot; POST role/action via ArrangeRole, DRYRUN con BBPC_DRYRUN_TEAM=1) + StateIconImage topicon/hideicon en celdas. Verificado en 112946_3: icono pin en Red as BF y boton PINNED. El POST no se ejercito (regla: sin POST reales).
- Driver: `openteam` ahora selecciona la pagina VS antes de abrir (abre desde cualquier pagina).
- Leaderboard nameframes: scroll a la fila 27 (110553_2) muestra marco propio (coolkiddKJ) cargado; otras filas no traen name_box. Sin fallo reproducido.
- Particulas de rango: lista de recompensas capturada (112946_5). Brillos de Platino/Diamante/Crown/Maestro visibles; aun se ven destellos fuera del dialogo (sobre la barra inferior) pese a RectMask2D anadido al Viewport (log "[BBPC.RankFx] RectMask2D anadido a Viewport"): clipping NO resuelto, probable que el halo del ultimo row (fuera del viewport) no pase por el CanvasRenderer clippeado. Escala/mapeo frente a feedback punto 6 sin comparar con foto original (no hay foto de rank rewards en las carpetas asignadas).

## Cuarta tanda (6-dic) - SIN COMPILAR (lock ocupado >1 h por wb4/wb5)
- Particulas de rango, recorte: RectMask2D no recorta el CanvasRenderer horneado y el viewport original usa Mask (stencil). UIParticle (Coffee) es MaskableGraphic: StencilMaterial.Add exige propiedades _Stencil* en el shader y Legacy Particles/Additive no las tiene (el halo no se recortaba). Nuevo shader Resources/Shaders/BBPCParticleAdditiveUI.shader (mismo blend SrcAlpha One y 2*vertex*_TintColor*tex + props de stencil de UI/Default); RecoveredParticleBuilder.MakeMaterial lo usa; RectMask2D solo si no hay Mask/RectMask2D ancestro. Por verificar en captura (lista de rangos, scroll).
- VsLoading ya llama a ApplyRankEffect (RecoveredVsLoading l.125, zona sala); verificar con driver `vsload 2` tras compilar.
- Pendiente 1 antiguo (VS Pass "comprar niveles"): ya portado (RecoveredVsPassDialog.ShowBuyExpDialog, use_diamonds_levelup, y RecoveredBattlePassDialog l.70); no hay placeholder.
- Pendiente 3 ("Comprobar todo" = clave i18n all_view, catalogo de skins en tienda): zona tienda, no tocado.

## Quinta tanda (6-dic, compilado; capturas 20261206_140754_*, 141329_*)
- Recorte de particulas: con el shader BBPC/ParticleAdditiveUI (stencil) los destellos ya NO escapan del Viewport en la lista de recompensas de rango (140754_2; antes 112946_5 mostraba destellos sobre la barra inferior). Halos de Platino/Diamante/Crown/Maestro siguen visibles dentro del viewport. Escala/mapeo vs punto 6: sin foto original de rank rewards; no comparado.
- VsLoading con rank simulado (`vsload 2`, 140754_4): halos de rango visibles alrededor de los dos emblemas (RecoveredVsLoading l.125).
- "Comprobar todo" (BFStoreDialog, tienda BF): abre desde `clickbtn BFStoreCheckAllButton`, titulo "Tienda BF", barra SALE 30% OFF, celdas con icono y precio, scroll sin rects vacios (141329_3 y _5); sin barra de navegacion. Diferencias vs foto 25時_2026-11-30-00-05-46: las celdas de la foto muestran "poseido" (cuenta que ya los posee); "Ends in 0 minutos" en el port viene del expiration del descuento de la cuenta (DiscountRemaining sigue Ghidra BFStoreDiscountBar.UpdateRemainTime). No se aprecian rects azules/amarillos vacios tras el fix de RecoveredCoverBinding.
