# Feedback 30-nov (2ª tanda, cuenta real). Fotos: C:\Users\elpri\Downloads\BB_PC\uploads\Comparacion_vip_shop_pass\ (VIP "obtén recompensas", comprar niveles, "?" de la tienda, "activate premium" del VS Pass). Más fotos: uploads\freeplay pass, uploads\Shop.

## Pase freeplay (RecoveredBattlePass*.cs / RecoveredHomeDialogs)
1. El scroll está mal: celdas de tamaño incorrecto, las cabeceras FREE/VIP PASS tapan y deja hacer scroll de más en Extra Rewards.
2. Iconos mal ajustados. Fallen Guy Blue debe llenar la caja hasta los bordes; en el port sale enano y centrado.
3. Falta el accesorio de Dead BF. La revive de Dissolved BF en el original es un rect blanco SIN R; en el port es azul con R y sin icono.
4. Iconos que no cargan: 2 skins S en el nivel 8, accesorios, GF (el rect blanco está bien, pero sin icono), accesorio troll.
5. Las letras de Extra Rewards son raras (fuente).
6. Comprar nivel: hoy sale un PLACEHOLDER. El original muestra el diálogo "Consejos" con el texto "usar * gemas para desbloquear..." (asset original). Tras desbloquear sale una animación parecida a la original, pero al reclamar lo nuevo no sale la animación.
7. Botón VIP "Obtén recompensas" (corona): hoy abre un placeholder hecho por código. Quitarlo y portar el diálogo VIP original (fotos). Mientras no esté portado, que el botón no haga nada (más fiel).
8. Main room: la barra del pase muestra "-" en lugar de los días restantes. Tras jugar sale 0/0 y solo al abrir el pase pasa a 3/5. El original pide el pase durante el splash y tras el report; nunca está vacío. Al abrir el pase se queda vacío unos frames. Confirmar con Ghidra cuándo se refresca.

## VS Pass
9. Al reclamar star boosters sale la animación y queda marcado como reclamado, pero la UI sigue mostrando 0 boosters, incluso tras volver al main room.
10. Recompensa 30 (pase gratis): debería tener un nameframe y está vacía.

## Edit Team
11. temp bf: bien en los primeros frames, pero en el siguiente loop se agranda (¿RecoveredIdleReplay o un re-fit por loop?).
12. Al pulsar varias veces un slot ya elegido (amarillo), los iconos de personaje parpadean.

## Tienda (RecoveredShopScreen / RecoveredShopDialogs)
13. La compra de la tienda NO tiene diálogo de confirmación en el original: solo la animación de regalo. (Ojo: la foto 16 de uploads\Shop sí muestra la confirmación de la compra de un BF en la BF Store. Comprobar en Ghidra qué flujos la usan.)
14. Al tirar no salió ninguna animación.
15. "Comprobar todo" no funciona → NullReferenceException en la consola.
16. "Ends in N Day(s)": en el original es amarillo. En el port hay un rect amarillo estirado que no está en el original, y rects de otros colores en todas las loterías.
17. Joya: cada pack tiene su sprite (más gemas, bolsa, cofre, caja fuerte en el de 60k); el port repite la misma imagen.
18. La fuente del contador 0/10 y 0/50 de giros es distinta a la del original.
19. Botón "?" de la lotería: diálogo de probabilidades con "Instrucción", S 1 %, rare BF 3 %, gemas…, texto "You will get an animation for at most ten draw…" y el aviso "not related to Apple Inc…".

## Usuario: ofrece capturar con Frida los requests de reclamar starkeepers/boosters, skins/accesorios del pase y equipar accesorios.

## Estado tras el obrero freepass2 (commits 20aea33, ae64be0)
- Hecho (8): precarga del pase en el arranque (SplashPresenter.TryShowMainListAsync → RefreshBattlePassData) y refresco al volver del fondo; el report hace SetPoint(resp.point); el diálogo se rellena desde la caché. Barra del main room: "3/5", "Ends in 3 Day(s)".
- Hecho: la animación de la barra solo ocurre al volver al main room (previousPoint estático). Sin probar jugando.
- Hecho (1): padding 87, celda Extra 602, sin scroll de más. (2)/(4): iconos inactivos activados + useAuthoredBox; ya cargan Stare BF y Magic Show BF.
- Hecho (7): SubscribeDialog original (heavydialog4, pack f06789…). Faltan: ocultar Restore, texto legal vacío, precio.
- MAL (6): abre ConfirmPurchaseDialog (banda azul NO/YES); el original es "Consejos" (morado, CANCELAR/ACEPTAR), aún sin localizar.
- Pendiente (3): la revive con rarity 4 sale con R (el original es blanco sin R); el accesorio Dead BF no aparece. (5): fuente del Explain de Extra.

## Estado tienda tras shop2 ("WIP tienda 2")
- 13: confirmación de compra solo en banners y BF Store (Ghidra); quitada en lotería, Legacy y Themed. Sin verificar.
- 14: Legacy y Themed ahora llaman a ShowDrawResult (animación + rejilla). Sin verificar (tirar = POST).
- 15: NRE arreglada (guard en RecoveredCoverBinding). El clic llega a "Comprobar todo", pero BFStoreDialog no se ve.
- 16: "Ends in" blanco + tiempo en #FFCC00 (BFStoreDiscountBar). Los rects de colores de la lotería no están tocados.
- 17: HECHO: sprites de gemas por cantidad (gem_1500…gem_60000).
- 18: CLASH en el contador del NormalSlider (sin captura). 19: ExplainDialog con el texto fijo del prefab (sin captura).
- Iconos del BF Store: cuadros naranja/azul sin imagen.

## Estado shop3 (commits 'tienda 3')
- Driver: paso `scrollshop <0..1>` (ScrollRect que contiene RafflePanel). OK.
- BFStoreDialog: invisible por Canvas hijo con escala 0/rect 0 y raiz sin RectTransform. Arreglado con RecoveredExplainDialog.FitRoot (tambien Explain/Legacy/Themed). Visible, celdas 3 columnas, iconos cargan (BindCover activa el RawImage).
- Loteria: EdgeImage ya no se activa (el original solo hace set_color, GO inactivo). Capturas sin rects estirados.
- "?" (ExplainDialog): ya visible ("Instruccion") pero filas con "0", sin nombre ni icono: falta revisar zone.probabilities / textos.
- Sin verificar: Legacy/Themed tras FitRoot, 0/10 CLASH (se ve distinto al ojo, comparar), "Ends in" amarillo en BF Store OK ("Ends in 5 dias").
