# Auditoria 2 de tienda (shop_goods vs port vs Ghidra) — 2026-11-30
Solo lectura. Fuentes: uploads\shop_goods.txt (89 KB, 1 linea), RecoveredShop*/RecoveredExplainDialog/RecoveredReadContracts, Ghidra _global\ExplainDialog.c, GlPanel.c, RafflePanelButton.c, BFStoreDialog.c, DialogTool.c.

## 1. Esquema de shop_goods (data.*)
- lottery_zone_v2[5]: id, type, pop_type, ad_interval, expiration(ms), progresses[{guarantee,progress,status,icon}], payments[{guess,ptype,quantity}], probabilities[{pid,pos,probability,display_probability,cover,title?,rewards[{type,role|quantity}]}], config{bg_color,edge_color,title_color}, can_use_bf_ticket. Original: LotteryModelV2 (0x58 Probabilities, 0x70 CanUseBFTicket, 0xA0 DisplayProbabilityUp).
- banners[3]: id,type,title,background,expiration,s_ts,enable,review_enable,role_goods_list. Banner = escaparate del Super Paquete.
- themed_lottery_zone[1]: + desc, resource_pack, cover_res_pack, pid_wins{pid:{count,max}} (contador de victorias por rol).
- vs_legacy_zone[1] y vs_legacy_premium_zone[1]: + rotate{rotate_id,expiration,all_rewards,wins,display_rewards}, can_use_bf_ticket, last_ad_ts, display_probability_up, probability_up_style.
- bf_store.role_goods_list[31]: {role{rid,title,rarity,rarity_v2,icon,head_icon(_dark),animation,decor_info,ex_roles}, original_price, discount_price, owned}. bf_store.discount NO viene en esta respuesta (sale de /goods/discount).
- diamond_zone[6]: {id, ptype, product_id, quantity} (SKUs de gemas).

## 2. Campos ignorados o mal usados por el port
- ad_interval y last_ad_ts: 0 lecturas en el port. Original: RafflePanel.RefreshAdButton (RafflePanel.c:250) depende de ello. Sin boton de anuncio real.
- desc (themed y VS): 0 lecturas. Texto de cabecera sin portar.
- probabilities[].probability (int): el port lo parsea (RecoveredReadContracts.cs:82) y no lo usa. Original GlPanel.Refresh (GlPanel.c:16-80): si display_probability esta vacio, muestra probability+"%".
- probabilities: el port ordena por pos (RecoveredExplainDialog.cs:44); el original no ordena en RefreshList (ExplainDialog.c:25-92), usa el orden de la lista.
- review_enable (banners): parseado, sin uso (RecoveredReadContracts.cs:87).
- Color del coste BF: RecoveredShopScreen.cs:628-631 solo alterna objetos Diamond/Ticket; no aplica colorTicket. Ver seccion 4.
- Logica de ticket SI coincide: can_use && tickets >= guess (RecoveredShopScreen.cs:628) = Ghidra Start (RafflePanelButton.c, CombineLatest + predicado p.guess <= n, y b & c).

## 3. Diálogo "?" (ExplainDialog)
- Origen de filas: zone.probabilities (ExplainDialog.RefreshList, ExplainDialog.c:25). Por cada ProbabilitiesModel se instancia GlPanel (prefab) bajo this->trans y GlPanel.Refresh(model).
- GlPanel.Refresh (GlPanel.c:16): GlText = display_probability (o probability+"%"); cover = model+0x20; reward = rewards[0]; titulo = model+0x28. Icono y rareza salen de rewards[0].role.icon y rarity_v2.
- Altura: trans.sizeDelta.y = count*160 + 630 (ExplainDialog.c:RefreshList, 0xA0 y 0x276). Esto es el scroll.
- Texto fijo: expTextObj se pone al final y activo (ExplainDialog.c:~80). Su clave de localizacion no se recupero (RecoveredExplainDialog.cs:10).
- Port: RecoveredExplainDialog.cs:41 busca el primer Transform llamado "Content" del prefab (puede no ser el contenedor real). Nunca asigna sizeDelta: sin altura no hay scroll. Lineas 43-44: sin probabilities sale sin filas; ordena por pos.
- Port: Close (RecoveredExplainDialog.cs:41,47) enlaza un Transform "Close" tambien tomado por nombre (primero encontrado); Close() desactiva y destruye Root (linea 63). Hipotesis: el boton enlazado no es el real o el Root queda sin raycast. No verificado en runtime.
- Port pinta 0 y rects vacios: causa no confirmada sin ejecutar. Candidatos: filas creadas sin altura (sizeDelta), GlText vacio cuando display_probability llega y el fallback no existe, y rects de icono sin binding (RecoveredCoverBinding solo si role.icon != null).

## 4. BF draw ticket (boton amarillo)
- Ghidra RafflePanelButton.Start (_global\RafflePanelButton.c:109+): CombineLatest(UserInfo.Instance+0x38 = contador de tickets, paymentModel) con predicado p.guess <= n; luego CombineLatest(canPay, CanUseBFTicket) con b & c -> UseBFTicket.
- RafflePanelButton.ConvertToTicketIfValid (c:379): si UseBFTicket, pago ptype=5, quantity=guess.
- RefreshUseType (c:289-370): si useBFTicket, costText color = colorTicket (campo 0x50, RGBA float) ; si no, colorDiamond (0x40). Luego diamondImage SetActive(!ticket) y ticketImage SetActive(ticket) (c:359-363). No hay cambio de sprite: el amarillo es el color del texto del coste.
- Port: solo alterna Diamond/Ticket (RecoveredShopScreen.cs:628-631). Falta aplicar colorTicket/colorDiamond al costText. Valores RGBA de colorTicket no estan en Ghidra: sacar del prefab RafflePanelButton (typetree).

## 5. Tienda BF (Comprobar todo)
- Fuentes: DialogTool.ShowBFStoreDialog (_global\DialogTool.c:7842) -> DialogManager.GetDialog<BFStoreDialog>. Prefab BFStoreDialog con EnhancedScroller bfSaleScroller (0xA8) y bfStoreRowCellPrefab (0x78) (BFStoreDialog.c:Awake/Start). Bundle: heavydialog10 segun el port (RecoveredShopScreen.cs:21, por confirmar).
- Ocultar barra de navegacion: foto uploads\Shop\25時_2026-11-30-00-05-43.jpg muestra la tienda BF a pantalla completa, con flecha de volver arriba a la derecha y sin barra inferior (la foto 00-04-13 si la muestra en la tienda normal). No encontre en Ghidra la llamada que la oculta; probablemente el dialogo cubre la barra. No verificado.
- Icono de descuento: BFStoreDiscountBar.HideContent (BFStoreDialog.c:405) y precio (int)((off*-0.01f+1)*original).
- Fuente: el original usa fuente propia en titulo/precios/gemas; el port usa otra (feedback D2). Falta mapear la fuente del prefab (typetree).

## 6. Faltantes priorizados
1. Explain: altura del contenedor (count*160+630) y scroll (ExplainDialog.c RefreshList).
2. Explain: Close real (enlace por nombre en RecoveredExplainDialog.cs:41,47).
3. Explain: fallback probability+"%" y orden de lista (GlPanel.c:16; ExplainDialog.c).
4. Explain: GlPanel del original (icono, rareza, titulo model+0x28).
5. Explain: expTextObj con texto fijo (clave no recuperada).
6. Ticket: color del costText con colorTicket/colorDiamond (RafflePanelButton.c:341-356).
7. BF store: ocultar barra de navegacion mientras esta abierta (foto 00-05-43).
8. BF store: fuente de titulo/precios/gemas y saltos de linea (prefab BFStoreDialog).
9. BF store: iconos que no cargan al hacer scroll (EnhancedScroller, bfStoreRowCellPrefab).
10. ad_interval/last_ad_ts: boton de anuncio (RafflePanel.c:250 RefreshAdButton).
11. desc de themed/VS (cabecera de la zona).
12. bf_store.discount ausente aqui: flujo /goods/discount y BFStoreDiscountBar (BFStoreDialog.c:405).
13. pid_wins (contador de victorias) en la zona tematica: revisar uso.
14. rotate.all_rewards / display_rewards de VS Legacy (AllBFDisplay).
15. review_enable de banners (uso no localizado).

Limitaciones: no se ejecuto Unity ni el Player; las causas del port (0, rects vacios, cierre) son hipotesis de lectura de codigo. No se leyeron los 6 fotos completas; solo 3 (00-04-13, Comparacion 01-47-56, 00-05-43).
